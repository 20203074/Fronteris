shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back;

// Fronteris Concentric 3-Ring World Ground Shader (Ring 0 Capital -> Ring 1 East -> Ring 2 North Uncharted)
// Visualizes the Traveler Trace Gradient: 100% paved stone in Capital -> fading road in East -> 0% artificial road in North Canyon!

uniform int region_mode = 0; // 0=Capital, 1=East Frontier, 2=North Uncharted Canyon
uniform sampler2D cobble_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D cobble_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D cobble_rough : filter_nearest, repeat_enable;

uniform sampler2D dirt_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D dirt_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D dirt_rough : filter_nearest, repeat_enable;

uniform sampler2D grass_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D grass_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D grass_rough : filter_nearest, repeat_enable;

uniform sampler2D rock_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D rock_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D rock_rough : filter_nearest, repeat_enable;

uniform sampler2D bed_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D bed_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D bed_rough : filter_nearest, repeat_enable;

uniform float tile_per_meter = 0.80;
uniform float normal_depth : hint_range(0.0, 2.0) = 0.82;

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
	float dither = (hash21(floor(wp * 12.0)) - 0.5) * 0.22;

	float cob_w = 0.0;
	float dirt_w = 0.0;
	float grass_w = 0.0;
	float rock_w = 0.0;
	float bed_w = 0.0;

	if (region_mode == 0) {
		// RING 0: World Tree Capital (100% refined paved grand circular plaza + 4 cardinal boulevards + south canal + World Tree sanctuary)
		float r_center = length(wp - vec2(0.0, 0.5));
		float plaza = smoothstep(10.5, 7.2, r_center);
		float axis_ew = smoothstep(3.4, 2.0, abs(wp.y - 0.5)) * step(-25.0, wp.x) * step(wp.x, 25.0);
		float axis_ns = smoothstep(3.6, 2.2, abs(wp.x)) * step(-18.0, wp.y) * step(wp.y, 18.0);
		float north_terrace = smoothstep(10.5, 6.5, length(vec2(wp.x * 0.72, wp.y + 10.2))) * step(wp.y, -5.5);
		float canal_z = 11.4 - 0.7 * sin(wp.x * 0.20);
		float d_canal = abs(wp.y - canal_z);
		bed_w = smoothstep(2.4, 1.7, d_canal) * smoothstep(-0.18, -0.45, v_world_pos.y);

		cob_w = clamp(max(max(plaza, max(axis_ew, axis_ns)), north_terrace), 0.0, 1.0);
		dirt_w = clamp((smoothstep(14.5, 9.5, r_center) - cob_w) * 0.65, 0.0, 1.0);
		rock_w = smoothstep(16.5, 22.0, abs(wp.x)) * 0.35 + smoothstep(-13.5, -18.0, wp.y) * 0.55;
		grass_w = max(0.04, 1.0 - clamp(cob_w + dirt_w + rock_w, 0.0, 1.0));
	} else if (region_mode == 1) {
		// RING 1: East Frontier (Traveler trace fades West->East: paved road at coach stop x<-10 -> dirt trail x=-10..+8 -> wild grass & mist cliff x>+12!)
		float road_y = 0.6 + 1.4 * sin(wp.x * 0.16);
		float d_road = abs(wp.y - road_y);
		float west_trace = smoothstep(-2.0, -14.0, wp.x);
		float mid_trace = smoothstep(12.5, 2.0, wp.x);
		cob_w = smoothstep(2.6, 1.4, d_road) * west_trace;
		// Stone pad around existing Blue Waystone at (4.0, -3.5)
		cob_w = max(cob_w, smoothstep(3.2, 2.0, length(wp - vec2(4.0, -3.5))) * 0.92);
		dirt_w = smoothstep(2.9, 1.5, d_road) * mid_trace * (1.0 - cob_w * 0.75);
		// Winding north-south stream crossing near x = -2.5
		float sx = -2.5 + 1.4 * sin(wp.y * 0.24);
		bed_w = smoothstep(2.1, 1.4, abs(wp.x - sx)) * smoothstep(-0.15, -0.45, v_world_pos.y);
		// Rocky World Boundary escarpment at far East (x > 16) and north rim
		rock_w = smoothstep(14.5, 21.0, wp.x) * 0.72 + smoothstep(-11.0, -16.0, wp.y) * 0.55;
		grass_w = max(0.05, 1.0 - clamp(cob_w + dirt_w + rock_w, 0.0, 1.0));
	} else {
		// RING 2: North Uncharted Canyon (ZERO artificial cobble road! Only worn dirt right at cable-car landing z>9, then pure wild rock, moss & ancient altar dais!)
		float south_trace = smoothstep(6.5, 12.0, wp.y) * smoothstep(5.2, 2.2, abs(wp.x));
		float altar_ring = smoothstep(4.2, 2.8, length(wp - vec2(0.0, -13.2))) * 0.85;
		cob_w = altar_ring; // Ancient weathered sanctuary stone ONLY on northern altar dais
		dirt_w = clamp(south_trace * 0.75 + smoothstep(3.4, 1.2, abs(wp.x + 1.8 * sin(wp.y * 0.22))) * 0.28, 0.0, 0.75);
		float gorge_w = smoothstep(6.0, 15.0, abs(wp.x));
		float slope_r = smoothstep(0.6, 2.1, v_world_pos.y) * 0.55;
		rock_w = clamp(gorge_w * 0.82 + slope_r + 0.18, 0.0, 0.92);
		grass_w = max(0.05, 1.0 - clamp(cob_w + dirt_w + rock_w, 0.0, 1.0));
		bed_w = smoothstep(-0.20, -0.55, v_world_pos.y) * 0.75;
	}

	cob_w = max(0.0, cob_w + dither) * (1.0 - bed_w);
	dirt_w = max(0.0, dirt_w + dither * 0.65) * (1.0 - bed_w);
	grass_w = max(0.0, grass_w - dither * 0.65) * (1.0 - bed_w);
	rock_w = max(0.0, rock_w + dither * 0.5) * (1.0 - bed_w);
	float s = max(0.001, cob_w + dirt_w + grass_w + rock_w + bed_w);
	cob_w /= s; dirt_w /= s; grass_w /= s; rock_w /= s; bed_w /= s;

	vec3 alb = texture(cobble_albedo, uv).rgb * cob_w
		+ texture(dirt_albedo, uv).rgb * dirt_w
		+ texture(grass_albedo, uv).rgb * grass_w
		+ texture(rock_albedo, uv * 0.75).rgb * rock_w
		+ texture(bed_albedo, uv * 1.15).rgb * bed_w;

	vec3 nrm = texture(cobble_normal, uv).rgb * cob_w
		+ texture(dirt_normal, uv).rgb * dirt_w
		+ texture(grass_normal, uv).rgb * grass_w
		+ texture(rock_normal, uv * 0.75).rgb * rock_w
		+ texture(bed_normal, uv * 1.15).rgb * bed_w;

	float rgh = texture(cobble_rough, uv).r * cob_w
		+ texture(dirt_rough, uv).r * dirt_w
		+ texture(grass_rough, uv).r * grass_w
		+ texture(rock_rough, uv * 0.75).r * rock_w
		+ texture(bed_rough, uv * 1.15).r * bed_w;

	float macro = 0.92 + 0.10 * sin(wp.x * 0.24 + cos(wp.y * 0.21));
	ALBEDO = alb * macro;
	NORMAL_MAP = nrm;
	NORMAL_MAP_DEPTH = normal_depth;
	ROUGHNESS = clamp(rgh, 0.58, 0.97);
	METALLIC = 0.0;
}
