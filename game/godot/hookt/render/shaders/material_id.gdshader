shader_type spatial;
render_mode unshaded, cull_back, shadows_disabled, fog_disabled;

// ID pass: mirrors of world meshes render:
//   R = material id (0..15 / 15.0)
//   G = normalized linear view-space depth (for silhouette / ledge outlines)
//   B = view-space upward normal (for top-vs-side creases on docks & cliffs)
uniform int material_id = 0;

void fragment() {
	float mat = float(material_id) / 15.0;
	float depth = clamp((-VERTEX.z - 25.0) / 70.0, 0.0, 1.0);
	float up = clamp(NORMAL.y * 0.5 + 0.5, 0.0, 1.0);
	ALBEDO = vec3(mat, depth, up);
}
