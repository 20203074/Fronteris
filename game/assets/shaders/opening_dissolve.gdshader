shader_type canvas_item;

// 0.0 = 완전히 투명(밝은 화면), 1.0 = 완전히 불투명(어두운 일식 화면)
uniform float progress : hint_range(0.0, 1.0) = 0.0;
uniform float edge_softness : hint_range(0.01, 0.4) = 0.14;
uniform vec4 edge_glow_color : source_color = vec4(1.0, 0.32, 0.18, 1.0);
uniform float glow_strength : hint_range(0.0, 2.0) = 0.7;

float hash(vec2 p) {
	uvec2 q = uvec2(ivec2(floor(p + 0.5)) + ivec2(1024));
	q = q * 1664525u + 1013904223u;
	q.x += q.y * 1664525u;
	q.y += q.x * 1664525u;
	q = q ^ (q >> 16u);
	q.x += q.y * 1664525u;
	return float(q.x & 0x00FFFFFFu) / float(0x01000000u);
}

float value_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(hash(i + vec2(0.0, 0.0)), hash(i + vec2(1.0, 0.0)), u.x),
		mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x),
		u.y
	);
}

void fragment() {
	vec4 tex = texture(TEXTURE, UV);

	// 우측 상단(일식 위치)에서 시작해 좌측 하단으로 퍼지는 방향성 마스크
	float dist_from_eclipse = distance(UV, vec2(0.85, 0.15)) / 1.25;
	float n = value_noise(UV * 10.0) * 0.18 + value_noise(UV * 24.0) * 0.07;
	float mask = clamp(dist_from_eclipse * 0.78 + n, 0.0, 1.0);

	float threshold = progress * (1.0 + edge_softness);
	float reveal = 1.0 - smoothstep(threshold - edge_softness, threshold, mask);

	// 침식 경계면에 은은한 붉은 발광 추가
	float edge = reveal * (1.0 - reveal) * 4.0;
	vec3 final_rgb = tex.rgb + edge_glow_color.rgb * edge * glow_strength;

	COLOR = vec4(final_rgb, tex.a * reveal);
}
