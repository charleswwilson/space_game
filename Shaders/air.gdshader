shader_type spatial;
render_mode blend_add, unshaded, cull_front, depth_draw_never, shadows_disabled;
void fragment() {
	float d = clamp(dot(-NORMAL, VIEW), 0.0, 1.0);
	ALBEDO = vec3(0.18, 0.45, 0.9);
	ALPHA = pow(d, 2.2) * 1.1;
}
