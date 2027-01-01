shader_type spatial;
uniform vec3 sea_deep : source_color = vec3(0.1, 0.25, 0.4);
uniform vec3 sea_shallow : source_color = vec3(0.15, 0.41, 0.53);
uniform vec3 ground_low : source_color = vec3(0.4, 0.42, 0.29);
uniform vec3 ground_high : source_color = vec3(0.6, 0.53, 0.42);
uniform vec3 ice : source_color = vec3(0.88, 0.92, 0.95);
uniform vec3 rim : source_color = vec3(0.35, 0.58, 0.8);
uniform float clouds = 0.75;
varying vec3 p;
float hash(vec3 v) { v = fract(v * 0.3183099 + 0.1); v *= 17.0; return fract(v.x * v.y * v.z * (v.x + v.y + v.z)); }
float noise(vec3 x) {
	vec3 i = floor(x), f = fract(x);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash(i), hash(i + vec3(1,0,0)), f.x), mix(hash(i + vec3(0,1,0)), hash(i + vec3(1,1,0)), f.x), f.y),
		mix(mix(hash(i + vec3(0,0,1)), hash(i + vec3(1,0,1)), f.x), mix(hash(i + vec3(0,1,1)), hash(i + vec3(1,1,1)), f.x), f.y), f.z);
}
float fbm(vec3 x) { float a = 0.5, s = 0.0; for (int i = 0; i < 5; i++) { s += a * noise(x); x = x * 2.03 + 7.1; a *= 0.5; } return s; }
void vertex() { p = normalize(VERTEX); }
void fragment() {
	float h = fbm(p * 2.6 + fbm(p * 5.0) * 0.6);
	float land = smoothstep(0.55, 0.59, h);
	vec3 sea = mix(sea_deep, sea_shallow, smoothstep(0.35, 0.56, h));
	vec3 ground = mix(ground_low, ground_high, smoothstep(0.58, 0.75, h));
	vec3 col = mix(sea, ground, land);
	col = mix(col, ice, smoothstep(0.97, 1.02, abs(p.y) + h * 0.12));
	float cloud = smoothstep(0.52, 0.75, fbm(p * vec3(3.0, 5.0, 3.0) + vec3(TIME * 0.006, 0.0, 3.0)));
	ALBEDO = mix(col, vec3(0.6), cloud * clouds);
	ROUGHNESS = mix(0.45, 0.95, max(land, cloud));
	float edge = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
	EMISSION = rim * edge * 0.5;
}
