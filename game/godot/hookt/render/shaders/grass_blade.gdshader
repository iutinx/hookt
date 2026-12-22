shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_opaque;

// Free-glyph grass blades rendered at full resolution on the FX layer.
// Sway driven by a global wind field; bends away from player_pos; warmed by campfire.

uniform float wind_strength = 1.0;
uniform float day_factor = 0.0; // 0 = night, 1 = day
uniform vec3 fire_pos = vec3(-3.0, 0.8, 4.0);
uniform float fire_flicker = 1.0;
uniform vec3 player_pos = vec3(999.0, 0.0, 999.0);

varying vec3 v_color;
varying float v_tip;

void vertex() {
	// QuadMesh has UV.y = 0 at top, 1 at bottom. Shift so base is at local y = 0.
	float tip = 1.0 - UV.y;
	v_tip = tip;

	vec3 base_world = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float phase = INSTANCE_CUSTOM.x * 6.28318;
	float blade_len = INSTANCE_CUSTOM.y;

	// Global coherent wind field (matching prototype feel).
	float sway = (sin(TIME * 1.6 + base_world.x * 0.75 + phase) * 0.5
				+ sin(TIME * 0.7 - base_world.x * 0.32 + base_world.z * 0.45) * 0.85)
				* wind_strength * 0.24 * blade_len;

	// Bend away from player when nearby.
	vec2 to_blade = base_world.xz - player_pos.xz;
	float dist = length(to_blade);
	vec2 push = vec2(0.0);
	if (dist < 1.8 && dist > 0.001) {
		push = normalize(to_blade) * (1.0 - dist / 1.8) * 0.55 * blade_len;
	}

	// Billboard width along camera right axis, height along world up.
	vec3 cam_right = normalize(INV_VIEW_MATRIX[0].xyz);
	float half_w = VERTEX.x * (1.0 - tip * 0.65); // taper toward the tip
	float h = tip * blade_len;

	vec3 local_pos = cam_right * half_w
		+ vec3(0.0, h, 0.0)
		+ cam_right * (sway * tip * tip)
		+ vec3(push.x, -length(push) * 0.35, push.y) * (tip * tip);

	vec4 world_pos = vec4(base_world + local_pos, 1.0);
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * world_pos;

	// Lighting: ambient night/day + warm campfire radial falloff.
	vec3 base_col = COLOR.rgb * mix(0.45, 1.05, day_factor);
	vec3 d = base_world - fire_pos;
	float f = fire_flicker * exp(-dot(d, d) / 20.0) * mix(1.0, 0.35, day_factor);
	vec3 fire_tint = vec3(1.0, 0.58, 0.18);
	v_color = mix(base_col, base_col * 1.35 + fire_tint * 0.85, clamp(f * 0.9, 0.0, 1.0));
	// Slightly brighten tips so blades read against the grid grass below.
	v_color *= mix(0.60, 1.15, tip);
}

void fragment() {
	ALBEDO = v_color;
	ALPHA = 0.92;
}
