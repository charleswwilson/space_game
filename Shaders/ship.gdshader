shader_type spatial;
// Vertex colour: rgb is the hull, alpha marks team-coloured panels. UV.x marks engines.
varying vec3 team;
varying float flash;
void vertex() { team = INSTANCE_CUSTOM.rgb; flash = INSTANCE_CUSTOM.a; }
void fragment() {
	ALBEDO = mix(COLOR.rgb, team, COLOR.a);
	METALLIC = 0.35;
	ROUGHNESS = 0.55;
	float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
	EMISSION = team * (COLOR.a * 0.35 + rim * 0.35) + mix(team, vec3(1.0), 0.2) * UV.x * 3.5 + vec3(1.0, 0.85, 0.6) * flash * 0.25;
}
