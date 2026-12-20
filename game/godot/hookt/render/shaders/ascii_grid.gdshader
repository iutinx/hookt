shader_type canvas_item;
render_mode unshaded;

// Grid glyph pass: each character cell samples the low-res scene, picks a
// glyph from the atlas by brightness, and tints it with the scene colour.

uniform sampler2D atlas : filter_linear_mipmap, repeat_disable;
uniform int glyph_count = 26;
uniform vec2 grid = vec2(160.0, 45.0);   // columns, rows
uniform float gain = 2.4;                // brightness boost into the ramp
uniform float color_boost = 1.5;
uniform float min_opacity = 0.35;
uniform vec3 bg_color : source_color = vec3(0.02, 0.03, 0.07);

vec3 scene_at(sampler2D tex, vec2 cell, vec2 off) {
	return texture(tex, (cell + off) / grid).rgb;
}

void fragment() {
	vec2 g = UV * grid;
	vec2 cell = floor(g);
	vec2 local = fract(g);

	// 4-tap average inside the cell for stable, anti-aliased sampling.
	vec3 c = (scene_at(TEXTURE, cell, vec2(0.25, 0.25)) + scene_at(TEXTURE, cell, vec2(0.75, 0.25))
			+ scene_at(TEXTURE, cell, vec2(0.25, 0.75)) + scene_at(TEXTURE, cell, vec2(0.75, 0.75))) * 0.25;

	float lum = dot(c, vec3(0.299, 0.587, 0.114));
	float b = clamp(lum * gain, 0.0, 1.0);
	int idx = int(floor(b * float(glyph_count - 1) + 0.5));

	vec2 auv = vec2((float(idx) + local.x) / float(glyph_count), local.y);
	float cov = textureLod(atlas, auv, 0.0).r;

	vec3 tint = c * color_boost / max(lum, 0.08) * b;       // keep hue, scale by brightness
	float opacity = min_opacity + (1.0 - min_opacity) * b;
	COLOR = vec4(mix(bg_color, tint, cov * opacity), 1.0);
}
