shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled;

// Fronteris HD-2D Layered Pixel Leaf-Cluster Card Shader (Phase 1 Visual Fix #3)
// Wraps around 3D sculpted tree cores to replace angular low-poly edges with soft painterly pixel foliage.

uniform sampler2D leaf_albedo : source_color, filter_nearest, repeat_disable;
uniform sampler2D leaf_normal : hint_normal, filter_nearest, repeat_disable;
uniform float sway_amp : hint_range(0.0, 0.15) = 0.045;
uniform float sway_fps : hint_range(4.0, 16.0) = 8.0;
uniform vec4 tip_emission : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform float tip_emission_energy : hint_range(0.0, 2.0) = 0.0;

void vertex() {
	float t = floor(TIME * sway_fps) / sway_fps;
	vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float wave = sin(t * 2.1 + wp.x * 0.95 + wp.z * 0.85 + wp.y * 0.40);
	float tip = 1.0 - UV.y;
	VERTEX.x += wave * sway_amp * tip;
	VERTEX.z += cos(t * 1.7 + wp.z * 0.9) * sway_amp * 0.65 * tip;
}

void fragment() {
	vec4 tex = texture(leaf_albedo, UV);
	if (tex.a < 0.5) {
		discard;
	}
	ALBEDO = tex.rgb;
	NORMAL_MAP = texture(leaf_normal, UV).rgb;
	NORMAL_MAP_DEPTH = 0.75;
	ROUGHNESS = 0.88;
	METALLIC = 0.0;
	BACKLIGHT = tex.rgb * 0.28;
	if (tip_emission_energy > 0.001) {
		float luma = dot(tex.rgb, vec3(0.299, 0.587, 0.114));
		EMISSION = tip_emission.rgb * tip_emission_energy * smoothstep(0.36, 0.68, luma);
	}
}
