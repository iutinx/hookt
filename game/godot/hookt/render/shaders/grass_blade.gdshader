shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never;

// Velvety dark-emerald swaying grass blades matching the reference meadow look:
//  - Short, fine, subtly curved tapered blades (rich forest green, dark at root -> soft emerald tip)
//  - Coherent wind wave sweeping across the meadow + bends away from player_pos
//  - Smooth organic fadeout patches (INSTANCE_CUSTOM.w) so blades gracefully thin out
//    to reveal the underlying ASCII ground characters in natural clearings without looking bald.
// INSTANCE_CUSTOM: x = phase (0..1), y = blade length, z = curve lean (-1..1), w = patch opacity (0..1)

uniform float wind_strength = 1.0;
uniform float day_factor = 0.0; // 0 = night, 1 = day
uniform vec3 fire_pos = vec3(-3.0, 0.8, 4.0);
uniform float fire_flicker = 1.0;
uniform vec3 player_pos = vec3(999.0, 0.0, 999.0);

varying vec4 v_color;

void vertex() {
	float tip = 1.0 - UV.y; // 0 at base, 1 at tip

	vec3 base_world = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float phase = INSTANCE_CUSTOM.x * 6.28318;
	float blade_len = INSTANCE_CUSTOM.y;
	float natural_lean = INSTANCE_CUSTOM.z;
	float patch_alpha = INSTANCE_CUSTOM.w;

	// Coherent rolling wind wave + subtle natural blade curve.
	float wind = (sin(TIME * 1.55 + base_world.x * 0.65 + base_world.z * 0.35 + phase * 0.35) * 0.55
				+ sin(TIME * 0.8 - base_world.x * 0.28 + base_world.z * 0.52) * 0.75)
				* wind_strength * 0.20 * blade_len;
	float curve = (natural_lean * 0.14 * blade_len) + wind;

	// Bend gently away from player when walking through the meadow.
	vec2 to_blade = base_world.xz - player_pos.xz;
	float dist = length(to_blade);
	vec2 push = vec2(0.0);
	if (dist < 1.65 && dist > 0.001) {
		push = normalize(to_blade) * (1.0 - dist / 1.65) * 0.45 * blade_len;
	}

	vec3 cam_right = normalize(INV_VIEW_MATRIX[0].xyz);
	float half_w = VERTEX.x * (1.0 - tip * 0.78); // crisp fine point at tip
	float h = tip * blade_len;

	vec3 local_pos = cam_right * half_w
		+ vec3(0.0, h, 0.0)
		+ cam_right * (curve * tip * tip)
		+ vec3(push.x, -length(push) * 0.30, push.y) * (tip * tip);

	vec4 world_pos = vec4(base_world + local_pos, 1.0);
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * world_pos;

	// Rich velvety dark-emerald shading: deep dark base -> soft muted green tip.
	vec3 base_col = COLOR.rgb * mix(0.58, 0.92, day_factor);
	vec3 d = base_world - fire_pos;
	float f = fire_flicker * exp(-dot(d, d) / 22.0) * mix(1.0, 0.22, day_factor);
	vec3 fire_tint = vec3(1.0, 0.56, 0.18);
	vec3 lit = mix(base_col, base_col * 1.30 + fire_tint * 0.75, clamp(f * 0.85, 0.0, 1.0));
	lit *= mix(0.42, 1.12, tip);

	v_color = vec4(lit, patch_alpha * mix(0.92, 0.86, day_factor));
}

void fragment() {
	ALBEDO = v_color.rgb;
	ALPHA = v_color.a;
}
