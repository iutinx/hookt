shader_type spatial;
render_mode diffuse_lambert, specular_disabled, cull_back;

// Clean 3D surface shader for editor-editable terrain & props:
//  - Renders rich organic surface variation, wet shoreline darkening, and real Godot 3D shadows
//    & point lights so the full-screen upright ASCII filter (ascii_screen_filter.gdshader)
//    produces crisp, high-contrast ASCII art with zero double-ASCII muddying.

uniform sampler2D atlas : filter_linear_mipmap, repeat_disable;
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform bool has_albedo_tex = false;

uniform vec3 base_color : source_color = vec3(0.55, 0.50, 0.40);
uniform bool use_vertex_color = false;
uniform int material_row = 1;
uniform int ramp_len = 10;
uniform float ascii_density = 3.2;
uniform bool use_local_space = false;
uniform float emission_strength = 0.0;
uniform float water_y = -0.5;
uniform bool enable_wet_shore = false;
uniform float noise_strength = 0.14;

varying vec3 v_world_pos;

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

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec3 col = use_vertex_color ? COLOR.rgb : (has_albedo_tex ? texture(albedo_tex, UV).rgb * base_color : base_color);

	// Organic surface variation so large terrain areas produce varied ASCII glyphs.
	if (noise_strength > 0.001) {
		float n = vnoise(v_world_pos.xz * 0.45) * 0.65 + vnoise(v_world_pos.xz * 1.35) * 0.35;
		col *= 1.0 + (n * 2.0 - 1.0) * noise_strength;
	}
	if (enable_wet_shore) {
		float wet = 1.0 - smoothstep(0.0, 0.48, v_world_pos.y - water_y);
		col *= mix(1.0, 0.62, wet);
	}

	ALBEDO = col;
	ROUGHNESS = 1.0;

	if (emission_strength > 0.001) {
		EMISSION = col * emission_strength;
	}
}
