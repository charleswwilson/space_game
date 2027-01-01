shader_type spatial;
render_mode blend_add, unshaded, cull_front, depth_draw_never, shadows_disabled;
uniform vec3 tint = vec3(0.18, 0.45, 0.9);
void fragment() {
	float d = clamp(dot(-NORMAL, VIEW), 0.0, 1.0);
	ALBEDO = tint;
	ALPHA = pow(d, 2.2) * 1.1;
}
