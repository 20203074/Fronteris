shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back;

// Fronteris HD-2D Diorama Benchmark Stream Water Shader (Octopath Traveler 0 / Elliot style)
// - Reveals sculpted submerged mossy pebbles via depth absorption + subtle pixel refraction
// - Clean Fresnel-only planar reflections (warm windows & lanterns shimmer softly at night)
// - Fine crisp stepped water glints (ZERO giant HDR bokeh polka-dots!)

uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform sampler2D screen_tex : hint_screen_texture, filter_nearest;
uniform sampler2D reflection_tex : source_color, filter_nearest, repeat_disable;
uniform bool use_planar_reflection = true;

uniform int shape_mode = 0;
uniform vec2 flow_velocity = vec2(1.25, 0.0);
uniform float stream_half_width : hint_range(0.5, 4.0) = 1.48;
uniform float stream_meander_amp : hint_range(0.0, 2.5) = 0.85;
uniform float stream_meander_freq : hint_range(0.1, 1.0) = 0.34;
uniform float stream_center_x = 0.0;

uniform vec4 shallow_color : source_color = vec4(0.12, 0.44, 0.48, 0.72);
uniform vec4 deep_color : source_color = vec4(0.03, 0.14, 0.25, 0.92);
uniform vec4 foam_color : source_color = vec4(0.84, 0.91, 0.94, 1.0);
uniform vec4 sky_reflect_color : source_color = vec4(0.30, 0.44, 0.56, 1.0);

uniform float pixel_density : hint_range(8.0, 48.0) = 26.0;
uniform float wave_fps : hint_range(4.0, 16.0) = 10.0;
uniform float reflection_strength : hint_range(0.0, 0.45) = 0.30;
uniform float refract_strength : hint_range(0.0, 0.03) = 0.006;

varying vec3 v_world_pos;

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 34.5);
	return fract(p.x * p.y);
}

float pixel_wave(vec2 pos, float t) {
	vec2 p1 = floor((pos - flow_velocity * t) * pixel_density);
	vec2 p2 = floor((pos - flow_velocity * t * 0.56 + vec2(t * 0.34, -t * 0.26)) * (pixel_density * 0.64));
	float w1 = sin(p1.x * 0.42 + p1.y * 0.28);
	float w2 = cos(p2.x * 0.32 - p2.y * 0.40);
	return (w1 + w2) * 0.5;
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float t = floor(TIME * wave_fps) / wave_fps;

	float edge_dist = 1.0 - abs(UV.x * 2.0 - 1.0);
	if (shape_mode == 1) {
		edge_dist = clamp(UV.y, 0.0, 1.0);
	} else if (shape_mode == 2) {
		edge_dist = clamp(min(min(UV.x, 1.0 - UV.x), min(UV.y, 1.0 - UV.y)) * 3.0, 0.0, 1.0);
	}

	float w_c = pixel_wave(v_world_pos.xz, t);
	float w_x = pixel_wave(v_world_pos.xz + vec2(1.0 / pixel_density, 0.0), t);
	float w_z = pixel_wave(v_world_pos.xz + vec2(0.0, 1.0 / pixel_density), t);
	vec2 slope = vec2(w_x - w_c, w_z - w_c) * 0.38;

	// Beer-Lambert depth against submerged pebble streambed
	float raw_depth = texture(depth_tex, SCREEN_UV).r;
	vec4 upos = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw_depth, 1.0);
	vec3 bg_view_pos = upos.xyz / max(abs(upos.w), 0.0001) * sign(upos.w);
	float geom_depth = clamp(VERTEX.z - bg_view_pos.z, 0.0, 2.2);
	float effective_depth = max(geom_depth, edge_dist * 0.28);

	// Gently refracted underwater pebbles & mossy stone bank view
	vec2 q_refract = floor(slope * refract_strength * 220.0) / 220.0;
	vec2 bg_uv = clamp(SCREEN_UV + q_refract * smoothstep(0.02, 0.20, effective_depth), vec2(0.002), vec2(0.998));
	vec3 bg_rgb = texture(screen_tex, bg_uv).rgb;

	float caustic = step(0.58, pixel_wave(v_world_pos.xz * 1.45, t * 0.85)) * smoothstep(0.65, 0.06, effective_depth);
	vec3 submerged_rgb = bg_rgb * mix(vec3(0.84, 0.96, 0.96), vec3(0.32, 0.58, 0.68), clamp(effective_depth * 1.45, 0.0, 1.0))
		+ vec3(0.06, 0.14, 0.15) * caustic;

	float absorption = 1.0 - exp(-effective_depth * 2.15);
	float depth_t = clamp(effective_depth * 1.55, 0.0, 1.0);
	vec3 water_tint = mix(shallow_color.rgb, deep_color.rgb, depth_t);
	vec3 body_rgb = mix(submerged_rgb, water_tint, clamp(absorption * 0.72 + 0.14, 0.14, 0.82));

	// Delicate thin flowing current streaks along S-curve stream
	float flow_speed = length(flow_velocity);
	float streak_mask = 0.0;
	if (flow_speed > 0.35) {
		vec2 fdir = flow_velocity / flow_speed;
		vec2 fperp = vec2(-fdir.y, fdir.x);
		float along = dot(v_world_pos.xz, fdir) - flow_speed * t;
		float across = dot(v_world_pos.xz, fperp);
		float lane = floor(across * 14.0);
		float lane_off = hash21(vec2(lane, 17.3)) * 8.0;
		float seg = fract((along + lane_off) * 0.58);
		float seg_id = floor((along + lane_off) * 0.58);
		float lane_active = step(0.66, hash21(vec2(lane, seg_id)));
		float thin_line = step(0.40, fract(across * 14.0)) * step(fract(across * 14.0), 0.52);
		float dash_len = step(0.20, seg) * step(seg, 0.44);
		streak_mask = lane_active * thin_line * dash_len * smoothstep(0.12, 0.32, edge_dist);
	}

	// Subtle Fresnel Planar Reflection (warm tavern/lantern windows glow cleanly on water!)
	float ndotv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
	float fresnel = pow(1.0 - ndotv, 2.4);
	vec3 refl_rgb = sky_reflect_color.rgb * 0.48;
	float warm_glow_mask = 0.0;
	if (use_planar_reflection) {
		vec2 q_distort = floor((slope * 0.022 + vec2(w_c * 0.005, 0.0)) * 200.0) / 200.0;
		vec2 r_uv = clamp(vec2(SCREEN_UV.x, 1.0 - SCREEN_UV.y) + q_distort, vec2(0.004), vec2(0.996));
		vec3 raw_refl = texture(reflection_tex, r_uv).rgb;
		float luma = dot(raw_refl, vec3(0.299, 0.587, 0.114));
		float warmth = max(0.0, raw_refl.r - raw_refl.b);
		warm_glow_mask = smoothstep(0.24, 0.68, warmth) * smoothstep(0.22, 0.80, luma);
		float clamp_cap = mix(0.52, 0.90, warm_glow_mask);
		refl_rgb = raw_refl * (clamp_cap / max(luma, clamp_cap));
	}

	float max_refl = clamp(reflection_strength, 0.18, 0.36);
	float refl_blend = use_planar_reflection
		? clamp(mix(0.16, max_refl, fresnel + warm_glow_mask * 0.40) * smoothstep(0.04, 0.22, edge_dist), 0.0, 0.38)
		: clamp(fresnel * 0.22, 0.0, 0.22);
	vec3 final_rgb = mix(body_rgb, refl_rgb, refl_blend);

	// Thin crisp shoreline lap + fine subtle pixel sun glints (ZERO bokeh dots!)
	float shore_lap = sin(t * 3.0 + v_world_pos.z * 2.5 + v_world_pos.x * 2.0) * 0.012;
	float edge_foam = step(edge_dist, 0.042 + shore_lap) * smoothstep(0.0, 0.022, edge_dist + 0.01);

	vec2 spark_cell = floor((v_world_pos.xz - flow_velocity * t * 0.36) * 24.0);
	float sparkle = step(0.986, hash21(spark_cell + vec2(floor(t * 4.0) * 0.17, 0.0))) * step(0.28, w_c) * smoothstep(0.12, 0.30, edge_dist);

	float total_foam = clamp(edge_foam * 0.28 + streak_mask * 0.26 + sparkle * 0.32, 0.0, 0.54);
	final_rgb = mix(final_rgb, foam_color.rgb, total_foam);

	ALBEDO = final_rgb;
	ROUGHNESS = mix(0.16, 0.46, total_foam);
	METALLIC = 0.04;
	SPECULAR = 0.52;
	NORMAL_MAP = vec3(clamp(slope.x * 0.45 + 0.5, 0.0, 1.0), clamp(slope.y * 0.45 + 0.5, 0.0, 1.0), 1.0);
	NORMAL_MAP_DEPTH = 0.48;
	// Warm building/lantern reflection glow ONLY — subtle glint without HDR bloom blowout!
	EMISSION = refl_rgb * (warm_glow_mask * 0.24) + foam_color.rgb * (sparkle * 0.08 + streak_mask * 0.04);
	ALPHA = clamp(smoothstep(0.0, 0.05, edge_dist) * mix(0.80, 0.96, clamp(absorption + total_foam * 0.35, 0.0, 1.0)), 0.0, 0.96);
}
