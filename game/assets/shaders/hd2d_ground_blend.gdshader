shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

// Fronteris HD-2D 4-Layer Pixel Ground Blend Shader v3 (Godot 4.8 Forward+)
// - All 4 layers sample external PNGs with filter_nearest, repeat_enable (100% PNG hot-swap)
// - Organic low-frequency pixel-clump boundary transitions (ZERO gritty 4x4 Bayer checkerboard noise!)
// - Automatic recessed river/lakebed stone & damp shoreline transition when terrain height drops below y = -0.04m

uniform sampler2D tex_cobble : source_color, filter_nearest, repeat_enable;
uniform sampler2D norm_cobble : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D rough_cobble : filter_nearest, repeat_enable;

uniform sampler2D tex_dirt : source_color, filter_nearest, repeat_enable;
uniform sampler2D norm_dirt : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D rough_dirt : filter_nearest, repeat_enable;

uniform sampler2D tex_grass : source_color, filter_nearest, repeat_enable;
uniform sampler2D norm_grass : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D rough_grass : filter_nearest, repeat_enable;

uniform sampler2D tex_mossy : source_color, filter_nearest, repeat_enable;
uniform sampler2D norm_mossy : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D rough_mossy : filter_nearest, repeat_enable;

uniform bool use_splat_map = false;
uniform sampler2D splat_map : filter_linear, repeat_disable;
uniform vec2 world_bounds_min = vec2(-8.0, -6.0);
uniform vec2 world_bounds_size = vec2(16.0, 12.0);

uniform vec4 default_weights = vec4(0.82, 0.08, 0.0, 0.10);
uniform float tile_world_scale : hint_range(0.25, 4.0) = 0.80;
uniform float normal_depth : hint_range(0.0, 2.0) = 1.15;
uniform float pixel_dither_scale : hint_range(6.0, 64.0) = 12.0;
uniform float edge_sharpness : hint_range(0.03, 0.35) = 0.09;

varying vec3 v_world_pos;

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

// Smooth 2D value noise evaluated on a snapped world pixel grid -> clean organic pixel clusters!
float value_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 tile_uv = v_world_pos.xz * tile_world_scale;
	// Snap world XZ onto crisp pixel cluster grid (12 px/m -> organic 2-3px clumps, zero sand speckle!)
	vec2 q_xz = floor(v_world_pos.xz * pixel_dither_scale) / pixel_dither_scale;

	vec4 w = default_weights;
	if (use_splat_map) {
		vec2 suv = clamp((q_xz - world_bounds_min) / max(world_bounds_size, vec2(0.01)), vec2(0.0), vec2(1.0));
		w = texture(splat_map, suv);
	} else {
		float patch_n = value_noise(q_xz * 0.65) * 0.65 + value_noise(q_xz * 1.45) * 0.35;
		float edge_dist = abs(v_world_pos.x) / 7.5 + abs(v_world_pos.z) / 5.5;
		float moss_amt = smoothstep(0.55, 1.15, edge_dist + patch_n * 0.40);
		float dirt_amt = smoothstep(0.62, 0.90, value_noise(q_xz * 0.45 + vec2(3.1, 7.7)));
		w = vec4(1.0 - moss_amt * 0.72 - dirt_amt * 0.35, dirt_amt * 0.55, 0.0, moss_amt * 0.82);
	}

	// Automatic pebble/gravel streambed & sloped bank bias whenever terrain is carved below y = -0.02m!
	float basin_t = smoothstep(-0.01, -0.18, v_world_pos.y);
	if (basin_t > 0.001) {
		// Sloped bank transitions through dirt/gravel into cobble/mossy pebbles underwater
		float deep_bed_t = smoothstep(-0.09, -0.24, v_world_pos.y);
		vec4 bed_w = mix(vec4(0.32, 0.48, 0.0, 0.20), vec4(0.62, 0.14, 0.0, 0.24), deep_bed_t);
		w = mix(w, bed_w, basin_t);
	}

	vec3 alb0 = texture(tex_cobble, tile_uv).rgb;
	vec3 alb1 = texture(tex_dirt, tile_uv).rgb;
	vec3 alb2 = texture(tex_grass, tile_uv).rgb;
	vec3 alb3 = texture(tex_mossy, tile_uv).rgb;

	vec3 n0 = texture(norm_cobble, tile_uv).rgb;
	vec3 n1 = texture(norm_dirt, tile_uv).rgb;
	vec3 n2 = texture(norm_grass, tile_uv).rgb;
	vec3 n3 = texture(norm_mossy, tile_uv).rgb;

	float r0 = texture(rough_cobble, tile_uv).r;
	float r1 = texture(rough_dirt, tile_uv).r;
	float r2 = texture(rough_grass, tile_uv).r;
	float r3 = texture(rough_mossy, tile_uv).r;

	// Clean low-frequency organic pixel cluster modulation (replaces noisy 4x4 Bayer checkerboard!)
	float n_cluster = (value_noise(q_xz * 2.2) * 0.65 + value_noise(q_xz * 4.8) * 0.35) - 0.5;
	float border_n = n_cluster * edge_sharpness * 2.2;

	// Gentle height relief so cobble/grass tufts interlock cleanly in contiguous patches
	float h0 = dot(alb0, vec3(0.3, 0.59, 0.11)) * 0.12;
	float h1 = dot(alb1, vec3(0.3, 0.59, 0.11)) * 0.08;
	float h2 = dot(alb2, vec3(0.3, 0.59, 0.11)) * 0.10;
	float h3 = dot(alb3, vec3(0.3, 0.59, 0.11)) * 0.12;

	float s0 = w.r + h0 + border_n * 0.75;
	float s1 = w.g + h1 - border_n * 0.85;
	float s2 = w.b + h2 + border_n * 0.90;
	float s3 = w.a + h3 - border_n * 0.70;

	vec3 final_alb = alb0;
	vec3 final_nrm = n0;
	float final_rgh = r0;
	float best = s0;

	if (s1 > best) { best = s1; final_alb = alb1; final_nrm = n1; final_rgh = r1; }
	if (s2 > best) { best = s2; final_alb = alb2; final_nrm = n2; final_rgh = r2; }
	if (s3 > best) { best = s3; final_alb = alb3; final_nrm = n3; final_rgh = r3; }

	// Subtle macro ground color variation + natural damp darkened bank margin near water level
	float macro_v = (value_noise(q_xz * 0.38) - 0.5) * 0.07;
	float wet_band = smoothstep(0.02, -0.08, v_world_pos.y) * (1.0 - smoothstep(-0.22, -0.34, v_world_pos.y) * 0.25);
	vec3 lit_alb = final_alb * (1.0 + macro_v) * mix(1.0, 0.76, wet_band);

	ALBEDO = clamp(lit_alb, vec3(0.0), vec3(1.0));
	NORMAL_MAP = final_nrm;
	NORMAL_MAP_DEPTH = normal_depth;
	ROUGHNESS = clamp(mix(final_rgh, 0.32, wet_band * 0.65), 0.28, 0.96);
	METALLIC = 0.0;
}
