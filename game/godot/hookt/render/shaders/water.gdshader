shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back;

// Deep ink-dark glossy water shader feeding the full-screen upright ASCII filter:
//  - Ink-dark navy base with crisp pale blue-white shoreline foam, silver ripple glints,
//    and meandering current veins that the ASCII filter quantizes into crisp ~ - = . * characters.

uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform sampler2D atlas : filter_linear_mipmap, repeat_disable;

uniform vec3 deep_color : source_color = vec3(0.010, 0.018, 0.036);
uniform vec3 shallow_color : source_color = vec3(0.022, 0.044, 0.078);
uniform vec3 crest_color : source_color = vec3(0.54, 0.68, 0.84);
uniform vec3 foam_color : source_color = vec3(0.76, 0.88, 0.98);

uniform float wave_speed = 1.05;
uniform float wave_scale = 0.62;
uniform float foam_width = 0.78;
uniform float wind_strength = 1.0;

varying vec3 world_pos;

float hash2(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p.yx + 19.19);
	return fract((p.x + p.y) * p.x);
}

float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(hash2(i + vec2(0.0, 0.0)), hash2(i + vec2(1.0, 0.0)), u.x),
		mix(hash2(i + vec2(0.0, 1.0)), hash2(i + vec2(1.0, 1.0)), u.x),
		u.y);
}

float wave_height(vec2 p, float t) {
	float w1 = sin(p.x * 0.85 + p.y * 1.45 + t * 1.4);
	float w2 = sin(p.x * -0.55 + p.y * 2.10 + t * 1.85 + 1.6);
	float w3 = sin((p.x * 0.6 + p.y * 1.8) * 1.9 - t * 2.2 + vnoise(p * 0.7) * 2.4);
	return (w1 * 0.42 + w2 * 0.36 + w3 * 0.22);
}

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float t = TIME * wave_speed * max(wind_strength, 0.2);
	vec2 p = world_pos.xz * wave_scale;

	float h = wave_height(p, t);
	float eps = 0.12;
	float hx = wave_height(p + vec2(eps, 0.0), t);
	float hz = wave_height(p + vec2(0.0, eps), t);

	vec3 world_n = normalize(vec3((h - hx) * 1.6, 1.0, (h - hz) * 1.6));
	NORMAL = normalize((VIEW_MATRIX * vec4(world_n, 0.0)).xyz);

	float raw_depth = texture(depth_tex, SCREEN_UV).r;
	vec4 view_pos = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw_depth, 1.0);
	view_pos.xyz /= view_pos.w;
	float depth_diff = max(0.0, VERTEX.z - view_pos.z);

	float n_warp = vnoise(world_pos.xz * 0.55 - vec2(t * 0.32, t * 0.22));
	float lap = foam_width * (0.72 + 0.52 * n_warp) + sin(t * 2.0 + world_pos.x * 0.8 - world_pos.z * 0.6) * 0.16;
	float shallow = 1.0 - smoothstep(0.0, foam_width * 2.8, depth_diff);
	float shore_band = 1.0 - smoothstep(0.0, lap, depth_diff);
	float foam_ridge = smoothstep(0.48, 0.84, sin(depth_diff * 6.2 - t * 2.5 + n_warp * 3.5) * 0.5 + 0.5);
	float foam = shore_band * (0.42 + 0.58 * foam_ridge);

	float shimmer_n = vnoise(vec2(p.x * 0.9 - t * 0.42, p.y * 2.5 + t * 0.50));
	float crest = smoothstep(0.60, 0.90, (h * 0.5 + 0.5) * (0.65 + 0.55 * shimmer_n));

	float vein_field = vnoise(world_pos.xz * 0.28 + vec2(t * 0.16, -t * 0.12) + vec2(n_warp * 1.5, -n_warp * 1.1));
	float vein = smoothstep(0.46, 0.50, vein_field) * (1.0 - smoothstep(0.50, 0.54, vein_field)) * 0.55;

	vec3 col = mix(deep_color, shallow_color, shallow);
	col = mix(col, crest_color, crest * 0.52);
	col = mix(col, foam_color, clamp(foam * 0.88 + vein * 0.75, 0.0, 1.0));

	ALBEDO = col;
	ROUGHNESS = mix(0.20, 0.85, foam);
	SPECULAR = 0.88;
	EMISSION = crest_color * (crest * 0.22) + foam_color * (foam * 0.30 + vein * 0.35);
	ALPHA = 1.0;
}
