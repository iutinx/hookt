shader_type canvas_item;
render_mode unshaded;

// Grid glyph pass. Each character cell:
//  1. averages the low-res lit scene (TEXTURE) inside the cell,
//  2. reads the material id from the ID pass,
//  3. picks a glyph from that material's ramp by brightness,
//  4. tints it with the scene colour.
// The scene is rendered with a 1-cell margin and a grid-snapped camera;
// cell_offset shifts the grid by the sub-cell remainder for smooth scrolling.

uniform sampler2D atlas : filter_linear_mipmap, repeat_disable;
uniform sampler2D id_tex : filter_nearest, repeat_disable;
uniform int atlas_cols = 16;
uniform int atlas_rows = 9;
uniform vec2 view_cells = vec2(160.0, 45.0);
uniform vec2 total_cells = vec2(162.0, 47.0);
uniform vec2 cell_offset = vec2(0.0);
uniform vec2 cell_origin = vec2(0.0); // world-lattice index of the top-left rendered cell
uniform float jitter[16];
uniform float gains[16];
uniform float min_opacity[16];
uniform int ramp_len[16];
uniform float color_boost = 1.5;
uniform vec3 bg_color : source_color = vec3(0.02, 0.03, 0.07);
uniform int debug_view = 0; // 0 glyphs, 1 material ids, 2 raw scene

vec3 scene_at(sampler2D tex, vec2 cell, vec2 off) {
	return texture(tex, (cell + off) / total_cells).rgb;
}

float srgb_to_linear(float v) {
	return v <= 0.04045 ? v / 12.92 : pow((v + 0.055) / 1.055, 2.4);
}

vec3 id_color(int id) {
	return vec3(fract(float(id) * 0.37), fract(float(id) * 0.61 + 0.2), fract(float(id) * 0.83 + 0.5));
}

float hash(vec2 p) {
	p = fract(p * vec2(0.1031, 0.1030));
	p += dot(p, p.yx + 33.33);
	return fract((p.x + p.y) * p.x);
}

void fragment() {
	vec2 g = UV * view_cells + vec2(1.0) + cell_offset;
	vec2 cell = floor(g);
	vec2 local = fract(g);

	vec3 c = (scene_at(TEXTURE, cell, vec2(0.25, 0.25)) + scene_at(TEXTURE, cell, vec2(0.75, 0.25))
			+ scene_at(TEXTURE, cell, vec2(0.25, 0.75)) + scene_at(TEXTURE, cell, vec2(0.75, 0.75))) * 0.25;

	float idv = texture(id_tex, (cell + 0.5) / total_cells).r;
	int mat = clamp(int(round(srgb_to_linear(idv) * 15.0)), 0, 15);

	float lum = dot(c, vec3(0.299, 0.587, 0.114));
	float h = hash(cell + cell_origin);
	float b = clamp(lum * gains[mat] * (1.0 + jitter[mat] * (h - 0.5) * 2.0), 0.0, 1.0);
	int len = max(ramp_len[mat], 2);
	float fidx = b * float(len - 1);
	// Subtle leaf rustle for foliage (mat 2), matching the prototype.
	if (mat == 2) {
		fidx += sin(TIME * 1.7 + h * 40.0) * 1.1;
	}
	int idx = clamp(int(floor(fidx + 0.5)), 0, len - 1);

	vec2 auv = vec2((float(idx) + local.x) / float(atlas_cols), (float(mat) + local.y) / float(atlas_rows));
	vec2 scale = vec2(float(atlas_cols), float(atlas_rows));
	float cov = textureGrad(atlas, auv, dFdx(g) / scale, dFdy(g) / scale).r;

	vec3 tint = c * color_boost / max(lum, 0.08) * b;
	float opacity = min_opacity[mat] + (1.0 - min_opacity[mat]) * b;
	vec3 col = mix(bg_color, tint, cov * opacity);

	if (debug_view == 1) {
		col = mat == 0 ? vec3(0.0) : id_color(mat);
	} else if (debug_view == 2) {
		col = scene_at(TEXTURE, cell, vec2(0.5));
	}
	COLOR = vec4(col, 1.0);
}
