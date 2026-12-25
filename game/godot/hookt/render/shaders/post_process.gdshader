shader_type canvas_item;
render_mode unshaded;

// Lightweight post-processing: soft bloom around bright glyphs/sparks + radial vignette.

uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap, repeat_disable;
uniform float bloom_threshold = 0.58;
uniform float bloom_strength = 0.45;
uniform float vignette_strength = 0.55;
uniform float day_factor = 0.0; // 0 = night, 1 = day (selective daytime bloom)

vec3 bright(vec3 c, float thresh) {
	float l = dot(c, vec3(0.299, 0.587, 0.114));
	return c * smoothstep(thresh, thresh + 0.28, l);
}

void fragment() {
	vec3 base = texture(screen_tex, SCREEN_UV).rgb;
	vec2 px = SCREEN_PIXEL_SIZE * 3.2;

	// Raise bloom threshold in daylight so fire, lanterns, and glints bloom without hazing terrain.
	float thresh = mix(bloom_threshold, 0.86, day_factor);
	float b_str = bloom_strength * mix(1.0, 0.42, day_factor);
	float v_str = vignette_strength * mix(1.0, 0.52, day_factor);

	// 8-tap radial soft bloom (2 rings) for warm fire glow and bright glyph halos.
	vec3 glow = vec3(0.0);
	glow += bright(texture(screen_tex, SCREEN_UV + vec2( px.x,  0.0)).rgb, thresh);
	glow += bright(texture(screen_tex, SCREEN_UV + vec2(-px.x,  0.0)).rgb, thresh);
	glow += bright(texture(screen_tex, SCREEN_UV + vec2( 0.0,  px.y)).rgb, thresh);
	glow += bright(texture(screen_tex, SCREEN_UV + vec2( 0.0, -px.y)).rgb, thresh);
	vec2 d = px * 1.8;
	glow += bright(texture(screen_tex, SCREEN_UV + vec2( d.x,  d.y)).rgb, thresh) * 0.7;
	glow += bright(texture(screen_tex, SCREEN_UV + vec2(-d.x,  d.y)).rgb, thresh) * 0.7;
	glow += bright(texture(screen_tex, SCREEN_UV + vec2( d.x, -d.y)).rgb, thresh) * 0.7;
	glow += bright(texture(screen_tex, SCREEN_UV + vec2(-d.x, -d.y)).rgb, thresh) * 0.7;
	glow /= 6.8;

	vec3 col = base + glow * b_str;

	// Radial vignette matching the prototype mood (lighter in daytime for clarity).
	vec2 centered = SCREEN_UV - vec2(0.5);
	float vig = 1.0 - smoothstep(0.34, 0.88, length(centered * vec2(1.1, 1.0))) * v_str;
	col *= vig;

	COLOR = vec4(col, 1.0);
}
