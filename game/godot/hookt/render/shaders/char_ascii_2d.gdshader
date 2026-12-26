shader_type canvas_item;
render_mode unshaded;

// Cinder Vigil (keeper.js) 2D Micro-Grid ASCII pass for the hero character & fishing rod.
//  - Renders crisp 4x7 px micro-ASCII characters with dark ink cell backing (#08070a -> #1b1a1d)
//    so the traveler cleanly masks the coarser 8x16 terrain glyphs behind them.
//  - Adds silhouette rim lift (like keeper.js depth edge +0.18) and varied woven glyph selection.

uniform sampler2D atlas : filter_linear_mipmap, repeat_disable;
uniform vec2 char_cells = vec2(288.0, 92.0);
uniform float color_boost = 1.32;

float hash2(vec2 p) {
	p = fract(p * vec2(0.1031, 0.1030));
	p += dot(p, p.yx + 33.33);
	return fract((p.x + p.y) * p.x);
}

vec4 tap(sampler2D tex, vec2 cell, vec2 off) {
	return texture(tex, (cell + off) / char_cells);
}

void fragment() {
	vec2 g = UV * char_cells;
	vec2 cell = floor(g);
	vec2 local = fract(g);

	// 4-tap supersample + max-alpha so thin diagonal features (fishing rod) remain continuous.
	vec4 t0 = tap(TEXTURE, cell, vec2(0.25, 0.25));
	vec4 t1 = tap(TEXTURE, cell, vec2(0.75, 0.25));
	vec4 t2 = tap(TEXTURE, cell, vec2(0.25, 0.75));
	vec4 t3 = tap(TEXTURE, cell, vec2(0.75, 0.75));
	vec4 s = (t0 + t1 + t2 + t3) * 0.25;
	float max_a = max(max(t0.a, t1.a), max(t2.a, t3.a));
	float cov_a = max(s.a, max_a * 0.72);

	if (cov_a < 0.08) {
		discard;
	}

	// Detect silhouette edge (neighboring transparent cell) for crisp Cinder Vigil rim lift!
	float al = tap(TEXTURE, cell + vec2(-1.0, 0.0), vec2(0.5)).a;
	float au = tap(TEXTURE, cell + vec2( 0.0,-1.0), vec2(0.5)).a;
	float ar = tap(TEXTURE, cell + vec2( 1.0, 0.0), vec2(0.5)).a;
	float ad = tap(TEXTURE, cell + vec2( 0.0, 1.0), vec2(0.5)).a;
	float rim = (al < 0.2 || au < 0.2) ? 0.18 : ((ar < 0.2 || ad < 0.2) ? 0.08 : 0.0);

	// Un-premultiply color on thin edges (fishing rod & hat brim).
	vec3 c = s.rgb / max(s.a, 0.16);
	float lum = dot(c, vec3(0.299, 0.587, 0.114));
	float n = hash2(cell);
	// Preserve deep shadow folds (. : ; - = + *) vs bright sunlit ridges (o 0 # M & @) like keeper.js!
	float l = clamp(lum * 0.92 + rim * 0.70 + (n - 0.5) * 0.14, 0.04, 1.0);

	// Keeper-style rich 16-char ramp: " .:-=+*xoO0#M&@$"
	int idx = clamp(int(floor(clamp(0.05 + l * 0.84 + n * 0.12, 0.0, 0.999) * 14.0 + 1.0)), 1, 15);
	vec2 auv = vec2((float(idx) + local.x) / 16.0, local.y / 9.0);
	float cov = smoothstep(0.16, 0.54, texture(atlas, auv).r);

	// Dark solid cell backing (matching keeper.js: rgb(8+21*l, 6+21*l, 8+21*l)) cleanly masks terrain!
	vec3 cell_bg = vec3(0.028, 0.024, 0.034) + vec3(0.062) * l;
	// Preserve distinct garment hues (slate-blue robe, warm straw hat, crimson-amber shawl, bamboo rod).
	vec3 ink_col = clamp(c * (0.95 + 0.35 * l) + c * (rim * 0.42), vec3(0.0), vec3(1.12));

	vec3 out_col = mix(cell_bg, ink_col, cov);
	float out_alpha = smoothstep(0.08, 0.30, cov_a);
	COLOR = vec4(out_col, out_alpha);
}
