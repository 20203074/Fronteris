shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back;

// Fronteris HD-2D Crystal Translucent Water & Subtle Planar Reflection Shader v3 (Godot 4.8 Forward+)
// - Real depth absorption from DEPTH_TEXTURE & SCREEN_TEXTURE refraction: shallow shoreline reveals
//   submerged pebble streambed/lakebed in crisp turquoise-emerald; center deepens into rich sapphire-navy.
// - Subtle Fresnel-only planar reflection (18~34% max) with soft-knee sky highlight clamping so bright
//   daytime sky NEVER turns water into a white icy mirror, while night lanterns/windows shimmer warmly.
// - Smooth curved polygon geometry (no harsh sawtooth discard!) with thin delicate pixel ripples & glints.

uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform sampler2D screen_tex : hint_screen_texture, filter_nearest;
uniform sampler2D reflection_tex : source_color, filter_nearest, repeat_disable;
uniform bool use_planar_reflection = false;

uniform int shape_mode = 2; // 0=stream ribbon, 1=organic lake polygon, 2=stone canal
uniform vec2 flow_velocity = vec2(0.0, 1.8);
uniform float stream_half_width : hint_range(0.5, 4.0) = 1.55;
uniform float stream_meander_amp : hint_range(0.0, 2.5) = 1.15;
uniform float stream_meander_freq : hint_range(0.1, 1.0) = 0.36;
uniform float stream_center_x = 6.4;

uniform vec4 shallow_color : source_color = vec4(0.10, 0.64, 0.66, 0.76);
uniform vec4 deep_color : source_color = vec4(0.03, 0.18, 0.34, 0.94);
uniform vec4 foam_color : source_color = vec4(0.86, 0.95, 0.98, 1.0);
uniform vec4 sky_reflect_color : source_color = vec4(0.28, 0.50, 0.66, 1.0);

uniform float pixel_density : hint_range(8.0, 48.0) = 22.0;
uniform float wave_fps : hint_range(4.0, 16.0) = 10.0;
uniform float reflection_strength : hint_range(0.0, 0.45) = 0.30;
uniform float refract_strength : hint_range(0.0, 0.03) = 0.007;

varying vec3 v_world_pos;

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 34.5);
	return fract(p.x * p.y);
}

float pixel_wave(vec2 pos, float t) {
	vec2 p1 = floor((pos - flow_velocity * t) * pixel_density);
	vec2 p2 = floor((pos - flow_velocity * t * 0.58 + vec2(t * 0.36, -t * 0.28)) * (pixel_density * 0.62));
	float w1 = sin(p1.x * 0.46 + p1.y * 0.26);
	float w2 = cos(p2.x * 0.34 - p2.y * 0.42);
	return (w1 + w2) * 0.5;
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float t = floor(TIME * wave_fps) / wave_fps;

	// Edge distance from curved mesh UV:
	// - shape_mode 0 (curved ribbon): UV.x = 0..1 across width (0 and 1 are banks, 0.5 is center)
	// - shape_mode 1 (organic lake polygon): UV.y = 0 at shoreline edge, 1 at deep center
	// - shape_mode 2 (stone canal): distance to rectangular stone curb
	float edge_dist = 1.0;
	if (shape_mode == 0) {
		edge_dist = 1.0 - abs(UV.x * 2.0 - 1.0);
	} else if (shape_mode == 1) {
		edge_dist = clamp(UV.y, 0.0, 1.0);
	} else {
		edge_dist = clamp(min(min(UV.x, 1.0 - UV.x), min(UV.y, 1.0 - UV.y)) * 3.0, 0.0, 1.0);
	}

	// Pixel-stepped flowing ripples & normal slope
	float w_c = pixel_wave(v_world_pos.xz, t);
	float w_x = pixel_wave(v_world_pos.xz + vec2(1.0 / pixel_density, 0.0), t);
	float w_z = pixel_wave(v_world_pos.xz + vec2(0.0, 1.0 / pixel_density), t);
	vec2 slope = vec2(w_x - w_c, w_z - w_c) * 0.42;

	// True Beer-Lambert depth calculation against recessed streambed/lakebed behind water
	float raw_depth = texture(depth_tex, SCREEN_UV).r;
	vec4 upos = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw_depth, 1.0);
	vec3 bg_view_pos = upos.xyz / max(abs(upos.w), 0.0001) * sign(upos.w);
	float geom_depth = clamp(VERTEX.z - bg_view_pos.z, 0.0, 2.5);
	float effective_depth = max(geom_depth, edge_dist * 0.32);

	// Gently refracted screen sample revealing real underwater cobble/pebbles & pier pilings!
	vec2 q_refract = floor(slope * refract_strength * 220.0) / 220.0;
	vec2 bg_uv = clamp(SCREEN_UV + q_refract * smoothstep(0.02, 0.20, effective_depth), vec2(0.002), vec2(0.998));
	vec3 bg_rgb = texture(screen_tex, bg_uv).rgb;

	// Subtle underwater pebble caustics (stepped pixel shimmer on submerged stones)
	float caustic = step(0.54, pixel_wave(v_world_pos.xz * 1.35, t * 0.85)) * smoothstep(0.55, 0.05, effective_depth);
	vec3 submerged_rgb = bg_rgb * mix(vec3(0.82, 0.98, 0.98), vec3(0.30, 0.62, 0.72), clamp(effective_depth * 1.5, 0.0, 1.0))
		+ vec3(0.08, 0.18, 0.19) * caustic;

	// Depth absorption: crystal turquoise shallow -> rich deep navy center
	float absorption = 1.0 - exp(-effective_depth * 2.45);
	float depth_t = clamp(effective_depth * 1.75, 0.0, 1.0);
	vec3 water_tint = mix(shallow_color.rgb, deep_color.rgb, depth_t);
	vec3 body_rgb = mix(submerged_rgb, water_tint, clamp(absorption * 0.82 + 0.16, 0.16, 0.88));

	// Delicate thin pixel ripple crests
	float ripple_hi = step(0.56, w_c) * 0.10;
	body_rgb += vec3(0.08, 0.24, 0.30) * ripple_hi;

	// Thin translucent flowing current streaks (clean, never chunky white bands!)
	float flow_speed = length(flow_velocity);
	float streak_mask = 0.0;
	if (flow_speed > 0.35) {
		vec2 fdir = flow_velocity / flow_speed;
		vec2 fperp = vec2(-fdir.y, fdir.x);
		float along = dot(v_world_pos.xz, fdir) - flow_speed * t;
		float across = dot(v_world_pos.xz, fperp);
		float lane = floor(across * 11.0);
		float lane_off = hash21(vec2(lane, 17.3)) * 8.0;
		float seg = fract((along + lane_off) * 0.52);
		float seg_id = floor((along + lane_off) * 0.52);
		float lane_active = step(0.62, hash21(vec2(lane, seg_id)));
		float thin_line = step(0.38, fract(across * 11.0)) * step(fract(across * 11.0), 0.52);
		float dash_len = step(0.18, seg) * step(seg, 0.44);
		streak_mask = lane_active * thin_line * dash_len * smoothstep(0.10, 0.30, edge_dist);
	}

	// Subtle Fresnel-only Planar Reflection (20~35% max, with bright sky soft-clamped against icy white blowout!)
	float ndotv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
	float fresnel = pow(1.0 - ndotv, 2.6);
	vec3 refl_rgb = sky_reflect_color.rgb * 0.52;
	float warm_glow_mask = 0.0;
	if (use_planar_reflection) {
		vec2 q_distort = floor((slope * 0.026 + vec2(w_c * 0.006, 0.0)) * 180.0) / 180.0;
		vec2 r_uv = clamp(vec2(SCREEN_UV.x, 1.0 - SCREEN_UV.y) + q_distort, vec2(0.004), vec2(0.996));
		vec3 raw_refl = texture(reflection_tex, r_uv).rgb;
		// Soft-knee clamp bright sky whites while keeping warm golden lantern/window highlights vivid!
		float luma = dot(raw_refl, vec3(0.299, 0.587, 0.114));
		float warmth = max(0.0, raw_refl.r - raw_refl.b);
		warm_glow_mask = smoothstep(0.28, 0.72, warmth) * smoothstep(0.25, 0.85, luma);
		float clamp_cap = mix(0.54, 0.92, warm_glow_mask);
		vec3 compressed = raw_refl * (clamp_cap / max(luma, clamp_cap));
		refl_rgb = compressed;
	}

	float max_refl = clamp(reflection_strength, 0.18, 0.35);
	float refl_blend = use_planar_reflection
		? clamp(mix(0.14, max_refl, fresnel + warm_glow_mask * 0.35) * smoothstep(0.04, 0.24, edge_dist), 0.0, 0.35)
		: clamp(fresnel * 0.24, 0.0, 0.24);
	vec3 final_rgb = mix(body_rgb, refl_rgb, refl_blend);

	// Thin delicate shoreline lap foam + crisp water-glint sparkles
	float shore_lap = sin(t * 3.4 + v_world_pos.z * 2.5 + v_world_pos.x * 2.0) * 0.014;
	float edge_foam = step(edge_dist, 0.048 + shore_lap) * smoothstep(0.0, 0.025, edge_dist + 0.01);

	vec2 spark_cell = floor((v_world_pos.xz - flow_velocity * t * 0.42) * 10.5);
	float sparkle = step(0.958, hash21(spark_cell + vec2(floor(t * 4.0) * 0.13, 0.0))) * step(0.22, w_c) * smoothstep(0.08, 0.25, edge_dist);

	float total_foam = clamp(edge_foam * 0.34 + streak_mask * 0.30 + sparkle * 0.68, 0.0, 0.72);
	final_rgb = mix(final_rgb, foam_color.rgb, total_foam);

	ALBEDO = final_rgb;
	ROUGHNESS = mix(0.14, 0.48, total_foam);
	METALLIC = 0.04;
	SPECULAR = 0.62;
	NORMAL_MAP = vec3(clamp(slope.x * 0.48 + 0.5, 0.0, 1.0), clamp(slope.y * 0.48 + 0.5, 0.0, 1.0), 1.0);
	NORMAL_MAP_DEPTH = 0.55;
	// Zero white sky emission blowout — emit only warm lantern reflections & fine sun glints!
	EMISSION = refl_rgb * (warm_glow_mask * 0.26) + foam_color.rgb * (sparkle * 0.32 + streak_mask * 0.08);
	ALPHA = clamp(smoothstep(0.0, 0.06, edge_dist) * mix(0.84, 0.98, clamp(absorption + total_foam * 0.4, 0.0, 1.0)), 0.0, 0.98);
}
