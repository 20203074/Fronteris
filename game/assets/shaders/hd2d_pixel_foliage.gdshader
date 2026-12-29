shader_type spatial;
render_mode depth_prepass_alpha, cull_disabled, specular_disabled;

// Fronteris HD-2D Stepped Pixel Foliage Shader v2 (Godot 4.8 Forward+)
// - 8fps stepped pixel wind sway pinned at bottom roots (UV.y = 1.0)
// - Optional tangent-space normal_tex for high-detail trees & shrubs
// - ALPHA_SCISSOR_THRESHOLD = 0.5 for crisp 3D shadows & DoF depth

uniform sampler2D albedo_tex : source_color, filter_nearest, repeat_disable;
uniform sampler2D normal_tex : hint_normal, filter_nearest, repeat_disable;
uniform bool use_normal_map = false;
uniform float normal_strength : hint_range(0.0, 2.0) = 1.0;

uniform vec4 tint_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float wind_fps : hint_range(2.0, 16.0) = 8.0;
uniform float wind_amplitude : hint_range(0.0, 0.25) = 0.055;
uniform float wind_speed : hint_range(0.2, 6.0) = 2.1;

void vertex() {
	vec3 wp = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float stepped_t = floor(TIME * wind_fps) / wind_fps;
	float phase = wp.x * 1.37 + wp.z * 0.91;
	float weight = clamp(1.0 - UV.y, 0.0, 1.0);
	float sway = sin(stepped_t * wind_speed + phase) * wind_amplitude * weight * weight;
	VERTEX.x += round(sway * 64.0) / 64.0;
}

void fragment() {
	vec4 tex = texture(albedo_tex, UV);
	ALPHA = tex.a;
	ALPHA_SCISSOR_THRESHOLD = 0.5;
	ALBEDO = tex.rgb * tint_color.rgb * 0.94;
	ROUGHNESS = 0.90;
	METALLIC = 0.0;
	SPECULAR = 0.0;

	if (use_normal_map) {
		NORMAL_MAP = texture(normal_tex, UV).rgb;
		NORMAL_MAP_DEPTH = normal_strength;
	}
}

void light() {
	float ndotl = clamp(dot(NORMAL, LIGHT) * 0.78 + 0.22, 0.0, 1.0);
	vec3 contrib = (LIGHT_COLOR / PI) * ATTENUATION * ndotl * 0.88;
	vec3 raw_total = DIFFUSE_LIGHT + contrib;
	float knee = 0.55;
	float ceiling = 0.94;
	vec3 excess = max(raw_total - vec3(knee), vec3(0.0));
	vec3 compressed = vec3(knee) + (ceiling - knee) * (excess / (excess + vec3(ceiling - knee)));
	DIFFUSE_LIGHT = min(raw_total, compressed);
}
