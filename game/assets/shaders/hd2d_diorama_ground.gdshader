shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back;

// Fronteris HD-2D Diorama 4-Layer World-Space Pixel Ground Shader
// (Cobblestone Plaza / Warm Dirt Lanes / Muted Olive Grass / Submerged Riverbed Pebbles)
// References 100% external textures under res://assets/textures/diorama/ for instant hot-swap.

uniform sampler2D cobble_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D cobble_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D cobble_rough : filter_nearest, repeat_enable;

uniform sampler2D dirt_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D dirt_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D dirt_rough : filter_nearest, repeat_enable;

uniform sampler2D grass_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D grass_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D grass_rough : filter_nearest, repeat_enable;

uniform sampler2D bed_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D bed_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D bed_rough : filter_nearest, repeat_enable;

uniform float tile_per_meter = 0.85;
uniform float normal_depth : hint_range(0.0, 2.0) = 1.15;

varying vec3 v_world_pos;

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 34.5);
	return fract(p.x * p.y);
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 wp = v_world_pos.xz;
	vec2 uv = wp * tile_per_meter;

	// Stepped pixel noise breaks up smooth boundaries into charming HD-2D pixel transitions
	vec2 qcell = floor(wp * 14.0);
	float dither = (hash21(qcell) - 0.5) * 0.24;

	// Match exact S-curve stream center: z_stream(x) = 4.35 - 0.85 * sin(x * 0.34)
	float sc_z = 4.35 - 0.85 * sin(wp.x * 0.34);
	float shw = 1.38 + 0.16 * cos(wp.x * 0.50);
	float d_stream = abs(wp.y - sc_z);

	// 1. Submerged mossy river pebbles inside sunken streambed
	float bed_w = smoothstep(shw + 0.35, shw - 0.15, d_stream) * smoothstep(-0.15, -0.45, v_world_pos.y);

	// 2. Cobblestone plaza, north-south bridge avenue, and upper Guild terrace courtyard
	float plaza_d = length(vec2(wp.x * 0.62, (wp.y - 0.35) * 0.88));
	float w_plaza = clamp(1.0 - max(0.0, plaza_d - 2.35) / 1.55, 0.0, 1.0);
	float w_bridge_lane = clamp(1.0 - max(0.0, abs(wp.x) - 1.18) / 0.85, 0.0, 1.0)
		* step(-3.6, wp.y) * step(wp.y, 8.2);
	float terrace_d = length(vec2((wp.x - 0.1) * 0.52, (wp.y + 4.1) * 0.95));
	float w_terrace = clamp(1.0 - max(0.0, terrace_d - 2.2) / 1.4, 0.0, 1.0) * step(wp.y, -2.3);
	float cob_w = max(max(w_plaza, w_bridge_lane), w_terrace * 0.92);

	// 3. Warm compacted dirt footpath framing cobbles, tavern & market edge
	float dirt_ring = clamp(1.0 - max(0.0, plaza_d - 3.6) / 1.9, 0.0, 1.0) * (1.0 - cob_w);
	float dirt_w = clamp(dirt_ring * 0.85 + smoothstep(shw + 0.75, shw + 0.10, d_stream) * 0.45, 0.0, 1.0);

	// 4. Deep muted Octopath olive grass on outer banks, terrace borders & hillside
	float grass_w = max(0.02, 1.0 - clamp(cob_w + dirt_w, 0.0, 1.0));

	cob_w = max(0.0, cob_w + dither) * (1.0 - bed_w);
	dirt_w = max(0.0, dirt_w + dither * 0.6) * (1.0 - bed_w);
	grass_w = max(0.0, grass_w - dither * 0.8) * (1.0 - bed_w);
	float total_w = max(0.001, cob_w + dirt_w + grass_w + bed_w);
	cob_w /= total_w; dirt_w /= total_w; grass_w /= total_w; bed_w /= total_w;

	vec3 c_alb = texture(cobble_albedo, uv).rgb;
	vec3 d_alb = texture(dirt_albedo, uv).rgb;
	vec3 g_alb = texture(grass_albedo, uv).rgb;
	vec3 b_alb = texture(bed_albedo, uv * 1.15).rgb;

	vec3 c_nrm = texture(cobble_normal, uv).rgb;
	vec3 d_nrm = texture(dirt_normal, uv).rgb;
	vec3 g_nrm = texture(grass_normal, uv).rgb;
	vec3 b_nrm = texture(bed_normal, uv * 1.15).rgb;

	float c_rgh = texture(cobble_rough, uv).r;
	float d_rgh = texture(dirt_rough, uv).r;
	float g_rgh = texture(grass_rough, uv).r;
	float b_rgh = texture(bed_rough, uv * 1.15).r;

	// Subtle macro-scale tonal variation so the 20m ground reads painterly, never tiled
	float macro = 0.90 + 0.14 * sin(wp.x * 0.44 + cos(wp.y * 0.39));

	ALBEDO = (c_alb * cob_w + d_alb * dirt_w + g_alb * grass_w + b_alb * bed_w) * macro;
	NORMAL_MAP = c_nrm * cob_w + d_nrm * dirt_w + g_nrm * grass_w + b_nrm * bed_w;
	NORMAL_MAP_DEPTH = normal_depth;
	ROUGHNESS = clamp(c_rgh * cob_w + d_rgh * dirt_w + g_rgh * grass_w + b_rgh * bed_w, 0.52, 0.97);
	METALLIC = 0.0;
}
