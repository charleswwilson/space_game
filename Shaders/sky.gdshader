shader_type sky;
float hash(vec3 v) { v = fract(v * vec3(0.1031, 0.1030, 0.0973)); v += dot(v, v.yxz + 33.33); return fract((v.x + v.y) * v.z); }
float noise(vec3 x) {
	vec3 i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash(i), hash(i + vec3(1,0,0)), f.x), mix(hash(i + vec3(0,1,0)), hash(i + vec3(1,1,0)), f.x), f.y),
		mix(mix(hash(i + vec3(0,0,1)), hash(i + vec3(1,0,1)), f.x), mix(hash(i + vec3(0,1,1)), hash(i + vec3(1,1,1)), f.x), f.y), f.z);
}
float fbm(vec3 x) { float a = 0.5, s = 0.0; for (int i = 0; i < 4; i++) { s += a * noise(x); x = x * 2.1 + 3.7; a *= 0.5; } return s; }
float stars(vec3 d, float scale, float keep) {
	vec3 c = floor(d * scale);
	vec3 o = vec3(hash(c), hash(c + 11.0), hash(c + 23.0)) * 0.6 + 0.2;
	float r = length(d * scale - c - o);
	return step(keep, hash(c + 41.0)) * smoothstep(0.16, 0.0, r) * (0.3 + 0.7 * hash(c + 57.0));
}
void sky() {
	vec3 d = EYEDIR;
	float n = fbm(d * 2.2 + 4.0);
	float m = fbm(d * 3.5 - 2.0);
	vec3 col = vec3(0.004, 0.006, 0.014);
	col += vec3(0.03, 0.05, 0.13) * smoothstep(0.42, 0.85, n);
	col += vec3(0.10, 0.03, 0.08) * smoothstep(0.5, 0.9, m) * 0.7;
	col += vec3(0.8, 0.88, 1.0) * (stars(d, 110.0, 0.93) + stars(d, 60.0, 0.965) * 1.5);
	COLOR = col;
}
