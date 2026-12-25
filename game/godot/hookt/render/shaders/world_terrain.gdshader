shader_type spatial;
render_mode diffuse_lambert, specular_disabled;

// Organic terrain surface shader: blends subtle world-space procedural texture variation,
// wet shoreline darkening near water_y, and gentle slope contrast so large sculpted
// islands produce rich, varied ASCII glyph textures instead of flat uniform fills.

uniform float water_y = -0.5;
uniform float noise_strength = 0.16;

varying vec3 v_world_pos;
varying vec3 v_world_normal;
varying vec3 v_color;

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
	v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	v_color = COLOR.rgb;
}

void fragment() {
	vec2 wp = v_world_pos.xz;
	float n1 = vnoise(wp * 0.42);
	float n2 = vnoise(wp * 1.15 + vec2(7.3, -4.1));
	float pat = (n1 * 0.65 + n2 * 0.35) * 2.0 - 1.0;

	vec3 col = v_color * (1.0 + pat * noise_strength);

	// Wet shoreline darkening right near water level.
	float above_water = v_world_pos.y - water_y;
	float wet = 1.0 - smoothstep(0.0, 0.45, above_water);
	col *= mix(1.0, 0.72, wet);

	// Subtle slope shading so cliff faces and hills show natural depth.
	float slope = clamp(1.0 - v_world_normal.y, 0.0, 1.0);
	col *= mix(1.0, 0.84, slope * 0.7);

	ALBEDO = clamp(col, vec3(0.0), vec3(1.0));
	ROUGHNESS = 1.0;
}
