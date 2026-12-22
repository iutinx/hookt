shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never;

// Renders a single glyph from glyph_atlas.png on a 3D quad (used for sparks & water splashes).
// INSTANCE_CUSTOM.x = column index, INSTANCE_CUSTOM.y = row index, INSTANCE_CUSTOM.z = billboard (1=yes, 0=flat).

uniform sampler2D atlas : filter_linear_mipmap, repeat_disable;
uniform int atlas_cols = 16;
uniform int atlas_rows = 9;

varying vec4 v_col;
varying vec2 v_uv;

void vertex() {
	v_col = COLOR;
	float col = INSTANCE_CUSTOM.x;
	float row = INSTANCE_CUSTOM.y;
	v_uv = vec2((col + UV.x) / float(atlas_cols), (row + UV.y) / float(atlas_rows));

	if (INSTANCE_CUSTOM.z > 0.5) {
		// Camera-facing billboard keeping instance scale.
		vec3 origin = MODEL_MATRIX[3].xyz;
		float sx = length(MODEL_MATRIX[0].xyz);
		float sy = length(MODEL_MATRIX[1].xyz);
		vec3 right = normalize(INV_VIEW_MATRIX[0].xyz);
		vec3 up = normalize(INV_VIEW_MATRIX[1].xyz);
		vec3 wp = origin + right * (VERTEX.x * sx) + up * (VERTEX.y * sy);
		POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(wp, 1.0);
	}
}

void fragment() {
	float cov = texture(atlas, v_uv).r;
	if (cov < 0.05) {
		discard;
	}
	ALBEDO = v_col.rgb;
	ALPHA = cov * v_col.a;
}
