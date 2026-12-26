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
uniform float outline_strength = 0.6;
uniform float highlight_boost = 0.38;
uniform float day_factor = 0.0; // 0 = night, 1 = day (drives auto-exposure & contrast)
uniform vec3 bg_color : source_color = vec3(0.02, 0.03, 0.07);
uniform bool transparent_bg = false;
uniform float global_alpha = 1.0;
uniform int debug_view = 0; // 0 glyphs, 1 material ids, 2 raw scene

vec3 scene_at(sampler2D tex, vec2 cell, vec2 off) {
	return texture(tex, (cell + off) / total_cells).rgb;
}

float srgb_to_linear(float v) {
	return v <= 0.04045 ? v / 12.92 : pow((v + 0.055) / 1.055, 2.4);
}

vec3 sample_id(vec2 cell) {
	vec3 raw = texture(id_tex, (cell + 0.5) / total_cells).rgb;
	return vec3(srgb_to_linear(raw.r), srgb_to_linear(raw.g), srgb_to_linear(raw.b));
}

int decode_mat(float r) {
	return clamp(int(round(r * 15.0)), 0, 15);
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

	vec3 idc = sample_id(cell);
	int mat = decode_mat(idc.r);
	if (transparent_bg && mat == 0) {
		discard;
	}
	float depth = idc.g;
	float up_n = idc.b;

	// 4-neighbor edge detection for depth silhouettes, dock/ledge creases, and player halo.
	vec3 id_l = sample_id(cell + vec2(-1.0, 0.0));
	vec3 id_r = sample_id(cell + vec2( 1.0, 0.0));
	vec3 id_u = sample_id(cell + vec2( 0.0, -1.0));
	vec3 id_d = sample_id(cell + vec2( 0.0,  1.0));

	int ml = decode_mat(id_l.r);
	int mr = decode_mat(id_r.r);
	int mu = decode_mat(id_u.r);
	int md = decode_mat(id_d.r);

	// Foreground depth drop-off (this cell is noticeably closer to camera than a neighbor).
	float max_drop = max(max(id_l.g - depth, id_r.g - depth), max(id_u.g - depth, id_d.g - depth));
	// Background side of a drop-off (a neighbor is noticeably closer than this cell).
	float max_behind = max(max(depth - id_l.g, depth - id_r.g), max(depth - id_u.g, depth - id_d.g));
	float depth_edge = smoothstep(0.018, 0.045, max_drop);
	float behind_shadow = smoothstep(0.022, 0.055, max_behind);

	// Normal crease (e.g., flat top of dock/cliff meeting vertical side face) on non-water surfaces.
	float max_up_diff = max(max(abs(up_n - id_l.b), abs(up_n - id_r.b)), max(abs(up_n - id_u.b), abs(up_n - id_d.b)));
	float crease_edge = (mat != 0 && mat != 3 && mat != 2) ? smoothstep(0.18, 0.42, max_up_diff) * 0.65 : 0.0;

	// Solid-to-water boundary highlight (dock edges, shoreline rocks, piers).
	bool adj_water = (ml == 3 || mr == 3 || mu == 3 || md == 3);
	float shore_edge = (mat == 5 || mat == 1) && adj_water ? 0.75 : 0.0;

	// Material-boundary separation (e.g. wood dock vs sand, stone path vs grass, sand vs grass).
	bool diff_mat = (ml != mat && ml != 0) || (mr != mat && mr != 0) || (mu != mat && mu != 0) || (md != mat && md != 0);
	float mat_seam = (mat != 0 && mat != 3 && diff_mat) ? 0.22 : 0.0;

	// Character (mat 8) silhouette contrast: lift player glyphs + subtle dark halo on adjacent cells.
	bool is_char = (mat == 8);
	bool adj_char = !is_char && (ml == 8 || mr == 8 || mu == 8 || md == 8);

	float edge = clamp(max(depth_edge, max(crease_edge, shore_edge)), 0.0, 1.0);

	float lum = dot(c, vec3(0.299, 0.587, 0.114));
	float h = hash(cell + cell_origin);
	// Day/night auto-exposure + soft highlight shoulder so sunlit surfaces stay in the rich mid-range
	// instead of clipping to solid white '@'/'W'/'!' glyphs.
	float exposure = mix(1.0, 0.82, day_factor);
	float raw_b = lum * gains[mat] * exposure * (1.0 + jitter[mat] * (h - 0.5) * 2.0);
	float shoulder = mix(0.12, 0.28, day_factor);
	float b = clamp(raw_b / (1.0 + raw_b * shoulder), 0.0, 1.0);
	if (is_char) {
		b = clamp(b + highlight_boost * 0.35, 0.0, 1.0);
	}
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

	float boost = mix(color_boost, 1.32, day_factor);
	vec3 tint = clamp(c * boost / max(lum, 0.10) * b, vec3(0.0), vec3(1.12));
	float opacity = min_opacity[mat] + (1.0 - min_opacity[mat]) * b;

	if (outline_strength > 0.001) {
		if (mat != 0 && mat != 3) {
			tint *= 1.0 + edge * outline_strength * mix(0.55, 0.38, day_factor);
			opacity = mix(opacity, 1.0, edge * outline_strength * 0.40);
		}
		if (behind_shadow > 0.01 && !is_char) {
			tint *= 1.0 - behind_shadow * outline_strength * 0.42;
		} else if (mat_seam > 0.01 && edge < 0.2 && !is_char) {
			tint *= 1.0 - mat_seam * outline_strength * 0.55;
		}
		if (is_char) {
			tint = clamp(tint * (1.0 + highlight_boost * 0.40), vec3(0.0), vec3(1.15));
			opacity = max(opacity, 0.94);
		} else if (adj_char) {
			tint *= 1.0 - outline_strength * 0.62;
		}
	}

	vec3 col = mix(bg_color, tint, cov * opacity);

	if (debug_view == 1) {
		col = mat == 0 ? vec3(0.0) : id_color(mat);
	} else if (debug_view == 2) {
		col = scene_at(TEXTURE, cell, vec2(0.5));
	}
	COLOR = vec4(col, transparent_bg ? global_alpha : 1.0);
}
