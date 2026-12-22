shader_type canvas_item;
render_mode unshaded;

// Lightweight post-processing: soft bloom around bright glyphs/sparks + radial vignette.

uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap, repeat_disable;
uniform float bloom_threshold = 0.55;
uniform float bloom_strength = 0.45;
uniform float vignette_strength = 0.55;

vec3 bright(vec3 c) {
	float l = dot(c, vec3(0.299, 0.587, 0.114));
	return c * smoothstep(bloom_threshold, bloom_threshold + 0.35, l);
}

void fragment() {
	vec3 base = texture(screen_tex, SCREEN_UV).rgb;
	vec2 px = SCREEN_PIXEL_SIZE * 3.5;

	// 8-tap radial soft bloom (2 rings) for warm fire glow and bright glyph halos.
	vec3 glow = vec3(0.0);
	glow += bright(texture(screen_tex, SCREEN_UV + vec2( px.x,  0.0)).rgb);
	glow += bright(texture(screen_tex, SCREEN_UV + vec2(-px.x,  0.0)).rgb);
	glow += bright(texture(screen_tex, SCREEN_UV + vec2( 0.0,  px.y)).rgb);
	glow += bright(texture(screen_tex, SCREEN_UV + vec2( 0.0, -px.y)).rgb);
	vec2 d = px * 1.8;
	glow += bright(texture(screen_tex, SCREEN_UV + vec2( d.x,  d.y)).rgb) * 0.7;
	glow += bright(texture(screen_tex, SCREEN_UV + vec2(-d.x,  d.y)).rgb) * 0.7;
	glow += bright(texture(screen_tex, SCREEN_UV + vec2( d.x, -d.y)).rgb) * 0.7;
	glow += bright(texture(screen_tex, SCREEN_UV + vec2(-d.x, -d.y)).rgb) * 0.7;
	glow /= 6.8;

	vec3 col = base + glow * bloom_strength;

	// Radial vignette matching the prototype mood.
	vec2 centered = SCREEN_UV - vec2(0.5);
	float vig = 1.0 - smoothstep(0.32, 0.85, length(centered * vec2(1.1, 1.0))) * vignette_strength;
	col *= vig;

	COLOR = vec4(col, 1.0);
}
