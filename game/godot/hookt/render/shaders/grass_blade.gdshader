shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never;

// Free-glyph ASCII grass tufts rendered at full resolution on the FX layer.
// Samples grass characters from glyph_atlas.png (row 6: .,'";vwW), sways with wind,
// bends away from player_pos, warms near campfire, and softly varies in patches.
// INSTANCE_CUSTOM: x = phase (0..1), y = scale, z = glyph col (1..9), w = patch opacity (0..1)

uniform sampler2D atlas : filter_linear_mipmap, repeat_disable;
uniform int atlas_cols = 16;
uniform int atlas_rows = 9;
uniform float wind_strength = 1.0;
uniform float day_factor = 0.0; // 0 = night, 1 = day
uniform vec3 fire_pos = vec3(-3.0, 0.8, 4.0);
uniform float fire_flicker = 1.0;
uniform vec3 player_pos = vec3(999.0, 0.0, 999.0);

varying vec4 v_color;
varying vec2 v_uv;

void vertex() {
	// QuadMesh has UV.y = 0 at top, 1 at bottom.
	float tip = 1.0 - UV.y;

	vec3 base_world = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float phase = INSTANCE_CUSTOM.x * 6.28318;
	float tuft_scale = INSTANCE_CUSTOM.y;
	float col = INSTANCE_CUSTOM.z;
	float patch_alpha = INSTANCE_CUSTOM.w;

	v_uv = vec2((col + UV.x) / float(atlas_cols), (6.0 + UV.y) / float(atlas_rows));

	// Coherent wind field shearing the top of each ASCII grass glyph.
	float sway = (sin(TIME * 1.7 + base_world.x * 0.75 + phase) * 0.45
				+ sin(TIME * 0.75 - base_world.x * 0.32 + base_world.z * 0.45) * 0.85)
				* wind_strength * 0.22 * tuft_scale;

	// Bend away from player when nearby.
	vec2 to_tuft = base_world.xz - player_pos.xz;
	float dist = length(to_tuft);
	vec2 push = vec2(0.0);
	if (dist < 1.8 && dist > 0.001) {
		push = normalize(to_tuft) * (1.0 - dist / 1.8) * 0.48 * tuft_scale;
	}

	// Billboard character quad anchored at base (local y = 0).
	vec3 cam_right = normalize(INV_VIEW_MATRIX[0].xyz);
	vec3 cam_up = normalize(INV_VIEW_MATRIX[1].xyz);
	float half_w = VERTEX.x * tuft_scale;
	float h = tip * tuft_scale * 0.85;

	vec3 local_pos = cam_right * half_w
		+ cam_up * h
		+ cam_right * (sway * tip)
		+ vec3(push.x, -length(push) * 0.25, push.y) * tip;

	vec4 world_pos = vec4(base_world + local_pos, 1.0);
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * world_pos;

	// Lighting: ambient night/day (controlled in daylight so grass stays rich & crisp) + campfire falloff.
	vec3 base_col = COLOR.rgb * mix(0.50, 0.78, day_factor);
	vec3 d = base_world - fire_pos;
	float f = fire_flicker * exp(-dot(d, d) / 22.0) * mix(1.0, 0.25, day_factor);
	vec3 fire_tint = vec3(1.0, 0.58, 0.18);
	vec3 lit = mix(base_col, base_col * 1.35 + fire_tint * 0.82, clamp(f * 0.9, 0.0, 1.0));
	lit *= mix(0.80, 1.08, tip);

	v_color = vec4(lit, patch_alpha * mix(1.0, 0.78, day_factor));
}

void fragment() {
	float cov = texture(atlas, v_uv).r;
	if (cov < 0.08) {
		discard;
	}
	ALBEDO = v_color.rgb;
	ALPHA = cov * v_color.a;
}
