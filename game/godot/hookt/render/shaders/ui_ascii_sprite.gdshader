shader_type canvas_item;
render_mode unshaded;

// Applies live ASCII glyph rendering over any 2D fish, rod, or bait illustration/model texture.
// Supports normal colored ASCII mode and dark silhouette mode (for undiscovered Bestiary / hooked fish).

uniform sampler2D atlas : filter_linear_mipmap, repeat_disable;
uniform int atlas_cols = 16;
uniform int atlas_rows = 9;
uniform vec2 grid_cells = vec2(20.0, 10.0);
uniform int ramp_row = 0;       // row 0: " .:-=+*xoO0#M&@$"
uniform int ramp_len = 16;
uniform bool silhouette_mode = false;
uniform vec3 silhouette_color : source_color = vec3(0.08, 0.13, 0.21);
uniform vec3 tint_color : source_color = vec3(1.0, 1.0, 1.0);
uniform float color_boost = 1.25;

void fragment() {
	vec2 g = UV * grid_cells;
	vec2 cell = floor(g);
	vec2 local = fract(g);

	vec2 sample_uv = (cell + 0.5) / grid_cells;
	vec4 src = texture(TEXTURE, sample_uv);
	if (src.a < 0.12) {
		discard;
	}

	float lum = dot(src.rgb, vec3(0.299, 0.587, 0.114));
	float b = clamp(lum * 1.15, 0.18, 1.0);
	int idx = clamp(int(floor(b * float(ramp_len - 1) + 0.5)), 1, ramp_len - 1);

	vec2 auv = vec2((float(idx) + local.x) / float(atlas_cols), (float(ramp_row) + local.y) / float(atlas_rows));
	float cov = texture(atlas, auv).r;

	if (silhouette_mode) {
		// Dark filled silhouette with subtle ASCII texture so shape is unmistakable.
		vec3 col = silhouette_color * (0.75 + 0.45 * cov);
		COLOR = vec4(col, src.a * 0.94);
	} else {
		// Rich painted illustration underneath + crisp ASCII glyph shading over it.
		vec3 base = src.rgb * tint_color;
		vec3 glyph_col = clamp(base * color_boost, vec3(0.0), vec3(1.15));
		vec3 final_col = mix(base * 0.38, glyph_col, cov);
		COLOR = vec4(final_col, src.a);
	}
}
