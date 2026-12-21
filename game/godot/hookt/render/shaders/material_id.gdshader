shader_type spatial;
render_mode unshaded, cull_back, shadows_disabled, fog_disabled;

// ID pass: mirrors of world meshes render only their material id, read by the glyph shader.
uniform int material_id = 0;

void fragment() {
	ALBEDO = vec3(float(material_id) / 15.0);
}
