shader_type spatial;
render_mode unshaded, cull_back, depth_draw_opaque;

// Cinder Vigil (keeper.js) inspired 3D Character Textile Shader:
//  - Renders rich procedural textile micro-detail directly in object space:
//      0 = Pleated slate-blue robe (folds, ridges, recessed valleys, embroidered gold hem)
//      1 = Woven straw kasa hat (concentric rings, radial bamboo ribs, bright woven lip)
//      2 = Warm crimson-amber silk shawl / sash
//      3 = Warm bamboo / brass fishing rod & reel
//  - Feeds CharView -> char_ascii_2d.gdshader (micro-ASCII 4x7 cells with dark ink backing).

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform bool has_albedo_tex = false;

uniform vec3 base_color : source_color = vec3(0.75, 0.72, 0.68);
uniform int cloth_style = 0; // 0=robe, 1=straw_hat, 2=silk_shawl, 3=brass_rod
uniform float emission_boost = 0.0;
uniform float rim_strength = 0.85;
uniform float day_factor = 0.0;
uniform vec3 fire_pos = vec3(-3.5, 1.0, 4.5);
uniform float fire_flicker = 1.0;

// Smooth procedural cloth/stride vertex animation
uniform bool procedural_deform = false;
uniform float char_height = 1.85;
uniform float walk_cycle = 0.0;
uniform float walk_blend = 0.0;
uniform float body_lean = 0.0;
uniform float breath_phase = 0.0;

varying vec3 v_world_pos;
varying vec3 v_world_normal;
varying vec3 v_local_pos;

float hash2(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p.yx + 19.19);
	return fract((p.x + p.y) * p.x);
}

void vertex() {
	vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);

	if (procedural_deform) {
		vec3 origin = MODEL_MATRIX[3].xyz;
		vec3 rel = wp - origin;
		float h = clamp(rel.y / max(char_height, 0.5), 0.0, 1.0);

		vec3 c_right = normalize(MODEL_MATRIX[0].xyz);
		vec3 c_fwd = normalize(MODEL_MATRIX[2].xyz);
		float side = dot(rel, c_right);

		float hem_mask = 1.0 - smoothstep(0.06, 0.52, h);
		float leg_side = clamp(side * 4.5, -1.0, 1.0);
		float stride = sin(walk_cycle) * leg_side * walk_blend;
		float flutter = sin(breath_phase * 1.4 + side * 6.0 + rel.z * 5.0) * (0.020 + 0.042 * walk_blend);
		wp += c_fwd * (stride * 0.13 * hem_mask - walk_blend * 0.16 * hem_mask)
			+ c_right * (flutter * hem_mask);

		float bob = abs(sin(walk_cycle)) * 0.042 * walk_blend + sin(breath_phase) * 0.013 * h;
		float sway = sin(walk_cycle) * 0.028 * walk_blend * smoothstep(0.3, 0.9, h);
		wp += vec3(0.0, bob, 0.0) + c_right * sway;
		wp += c_fwd * (body_lean * h * h * 0.30);
	}

	v_world_pos = wp;
	v_world_normal = wn;
	v_local_pos = VERTEX;
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(wp, 1.0);
}

void fragment() {
	vec3 n = normalize(v_world_normal);
	float ang = atan(v_local_pos.z, v_local_pos.x);
	float rad = length(v_local_pos.xz);
	float h = clamp(v_local_pos.y / max(char_height, 0.5), 0.0, 1.0);

	// Directional key light matching keeper.js moonlit/sunlit contrast.
	vec3 light_dir = normalize(mix(vec3(-0.52, 0.65, 0.55), vec3(0.42, 0.78, 0.46), day_factor));
	float ndl = max(dot(n, light_dir), 0.0);

	// Procedural woven fabric / pleat / straw detail + object-locked weave noise (keeper.js style).
	float weave_noise = (hash2(floor(vec2(ang * 14.0, v_local_pos.y * 22.0 + rad * 18.0))) - 0.5) * 0.16;
	float detail = 0.0;
	vec3 lo_col = base_color * 0.18;
	vec3 hi_col = base_color * 1.25;

	if (cloth_style == 0) {
		// Pleated slate-blue robe: deep recessed valleys, lit ridges, embroidered pale-gold hem.
		lo_col = vec3(0.08, 0.11, 0.17);
		hi_col = vec3(0.74, 0.83, 0.86);
		float fold = cos(ang * 9.0 + sin(h * 5.0) * 0.8);
		float ridge = pow(max(0.0, sin(h * 34.0 + cos(ang - 0.6) * 1.2 + fold * 1.1)), 2.5);
		float hem_trim = smoothstep(0.16, 0.07, h) * smoothstep(0.01, 0.06, h);
		detail = fold * 0.22 + ridge * 0.20 + hem_trim * 0.25;
		if (hem_trim > 0.35) {
			hi_col = mix(hi_col, vec3(0.86, 0.70, 0.48), hem_trim * 0.85);
		}
	} else if (cloth_style == 1) {
		// Woven straw kasa hat: radial ribs + concentric rings + crisp bright rim lip.
		lo_col = vec3(0.14, 0.13, 0.13);
		hi_col = vec3(0.96, 0.93, 0.86);
		float ribs = cos(ang * 34.0 + rad * 4.0) * 0.18;
		float rings = cos(rad * 42.0) * 0.14;
		float lip = smoothstep(0.46, 0.56, rad) * 0.34;
		detail = ribs + rings + lip;
	} else if (cloth_style == 2) {
		// Warm crimson-amber silk shawl / sash.
		lo_col = vec3(0.21, 0.12, 0.14);
		hi_col = vec3(0.92, 0.66, 0.47);
		detail = cos(ang * 6.0 + h * 18.0) * 0.18;
	} else {
		// Warm bamboo / brass rod & reel.
		lo_col = vec3(0.23, 0.15, 0.12);
		hi_col = vec3(1.0, 0.78, 0.46);
		detail = cos(v_local_pos.y * 24.0) * 0.12 + 0.22;
	}

	if (has_albedo_tex) {
		vec3 tex_c = texture(albedo_tex, UV).rgb * base_color;
		lo_col = tex_c * 0.22;
		hi_col = tex_c * 1.35;
	}

	// Fresnel rim contour (moonlit edge highlight on hat brim, cloak shoulders, and rod).
	vec3 view_n = normalize(NORMAL);
	float fresnel = pow(1.0 - clamp(dot(view_n, vec3(0.0, 0.0, 1.0)), 0.0, 1.0), 2.3);

	float shade = clamp(0.18 + ndl * mix(0.68, 0.78, day_factor) + detail + fresnel * rim_strength * 0.42 + weave_noise + emission_boost * 0.30, 0.0, 1.0);
	vec3 col = mix(lo_col, hi_col, shade);

	// Warm campfire radial glow when standing near a fire at night.
	vec3 df = v_world_pos - fire_pos;
	float f_att = fire_flicker * exp(-dot(df, df) / 26.0) * mix(1.0, 0.22, day_factor);
	col += vec3(0.95, 0.55, 0.22) * f_att * (0.28 + 0.45 * shade);

	ALBEDO = clamp(col, vec3(0.0), vec3(1.15));
}
