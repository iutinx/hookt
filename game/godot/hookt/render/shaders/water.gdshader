shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back;

// Animated water shader for the ASCII renderer.
// Wave crests, shoreline foam, and specular glints modulate brightness and hue
// so the grid glyph pass turns them into moving '~', '≈', and '=' characters.

uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;

uniform vec3 deep_color : source_color = vec3(0.04, 0.14, 0.25);
uniform vec3 shallow_color : source_color = vec3(0.08, 0.26, 0.38);
uniform vec3 crest_color : source_color = vec3(0.22, 0.45, 0.62);
uniform vec3 foam_color : source_color = vec3(0.65, 0.80, 0.90);

uniform float wave_speed = 1.1;
uniform float wave_scale = 0.55;
uniform float foam_width = 0.9;
uniform float wind_strength = 1.0;

varying vec3 world_pos;

float wave_height(vec2 p, float t) {
	float w1 = sin(p.x * 1.1 + p.y * 0.6 + t * 1.4);
	float w2 = sin(p.x * -0.7 + p.y * 1.3 + t * 1.9 + 1.7);
	float w3 = sin((p.x + p.y) * 2.1 - t * 2.3 + sin(p.x * 0.5) * 1.5);
	return (w1 * 0.45 + w2 * 0.35 + w3 * 0.20);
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

	// Wave normal perturbation for moonlight / campfire specular glints.
	vec3 world_n = normalize(vec3((h - hx) * 1.6, 1.0, (h - hz) * 1.6));
	NORMAL = normalize((VIEW_MATRIX * vec4(world_n, 0.0)).xyz);

	// Shoreline depth from depth buffer (works with reverse-Z orthographic projection).
	float raw_depth = texture(depth_tex, SCREEN_UV).r;
	vec4 view_pos = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw_depth, 1.0);
	view_pos.xyz /= view_pos.w;
	float depth_diff = max(0.0, VERTEX.z - view_pos.z);

	// Animated shoreline lapping.
	float lap = foam_width + sin(t * 2.2 + world_pos.x * 0.9 - world_pos.z * 0.7) * 0.22;
	float shallow = 1.0 - smoothstep(0.0, foam_width * 3.2, depth_diff);
	float foam = 1.0 - smoothstep(0.0, lap, depth_diff);
	foam *= smoothstep(0.05, 0.35, sin(depth_diff * 7.0 - t * 2.8) * 0.5 + 0.5 + foam * 0.7);

	// Combine deep, shallow, wave crests, and shoreline foam.
	float crest = smoothstep(0.15, 0.85, h * 0.5 + 0.5);
	vec3 col = mix(deep_color, shallow_color, shallow);
	col = mix(col, crest_color, crest * 0.65);
	col = mix(col, foam_color, foam * 0.85);

	ALBEDO = col;
	ROUGHNESS = mix(0.22, 0.85, foam);
	SPECULAR = 0.85;
	EMISSION = crest_color * (crest * 0.18) + foam_color * (foam * 0.30);
	ALPHA = 1.0;
}
