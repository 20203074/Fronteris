shader_type spatial;
render_mode depth_prepass_alpha, cull_disabled, specular_disabled;

// Fronteris HD-2D Pixel Sprite Spatial Shader (Godot 4.8 Forward+)
// - Works across FullSheetAnims (horizontal strip + optional normal map), PartRig (ViewportTexture), and LegacySheet
// - Prevents Golden Hour highlight washout via soft-knee diffuse compression while keeping Night lantern glow vivid
// - Protects crisp 1px dark outlines from lifting to washed-out grey/orange under strong sunlight
// - Preserves real-time 3D shadow casting via ALPHA_SCISSOR_THRESHOLD = 0.5 and supports 1-2f hit/cast flashes

uniform sampler2D albedo_tex : source_color, filter_nearest, repeat_disable;
uniform sampler2D normal_tex : hint_normal, filter_nearest, repeat_disable;
uniform bool use_normal_map = false;
uniform float normal_strength : hint_range(0.0, 2.5) = 1.45;

// Synced from Hd2dPlayerController (Sprite3D already encodes frame/flip in mesh UV;
// set use_shader_atlas_uv = true only if used on a raw QuadMesh without Sprite3D UV slicing)
uniform int hframes = 1;
uniform int vframes = 1;
uniform int frame_index = 0;
uniform bool flip_h = false;
uniform bool use_shader_atlas_uv = false;

// Golden Hour anti-washout highlight compression
uniform float light_energy_scale : hint_range(0.2, 2.0) = 0.92;
uniform float diffuse_soft_knee : hint_range(0.25, 1.2) = 0.56;
uniform float diffuse_max_clamp : hint_range(0.50, 1.50) = 0.92;
uniform float highlight_albedo_guard : hint_range(0.65, 1.0) = 0.92;

// Crisp 1px dark outline contrast preservation
uniform float outline_luma_threshold : hint_range(0.03, 0.30) = 0.14;
uniform float outline_darkness_scale : hint_range(0.45, 1.0) = 0.72;
uniform float outline_light_damp : hint_range(0.10, 1.0) = 0.32;

// Hit / skill cast 1-2 frame flash
uniform float hit_flash_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec4 hit_flash_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);

// Crowd Control visual state tint (Stagger / Stun / Freeze — default 0.0 preserves untouched sprites 100%)
uniform float cc_desaturate : hint_range(0.0, 1.0) = 0.0;
uniform float cc_tint_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec4 cc_tint_color : source_color = vec4(0.86, 0.78, 0.62, 1.0);

varying float v_outline_mask;

vec2 resolve_sprite_uv(vec2 base_uv) {
	if (!use_shader_atlas_uv) {
		return base_uv;
	}
	int cols = max(1, hframes);
	int rows = max(1, vframes);
	int idx = clamp(frame_index, 0, cols * rows - 1);
	int col = idx % cols;
	int row = idx / cols;
	vec2 local_uv = base_uv;
	if (flip_h) {
		local_uv.x = 1.0 - local_uv.x;
	}
	return vec2((float(col) + local_uv.x) / float(cols), (float(row) + local_uv.y) / float(rows));
}

void fragment() {
	vec2 uv = resolve_sprite_uv(UV);
	vec4 tex = texture(albedo_tex, uv);

	ALPHA = tex.a;
	ALPHA_SCISSOR_THRESHOLD = 0.5;

	// Identify crisp dark pixel outlines in linear space so strong sunlight/ambient won't wash them out
	float lin_luma = dot(tex.rgb, vec3(0.2126, 0.7152, 0.0722));
	float outline_mask = smoothstep(outline_luma_threshold, outline_luma_threshold * 0.20, lin_luma);
	v_outline_mask = outline_mask;

	// Gently guard extreme highlights (blonde hair / white armor) and preserve rich dark ink outlines
	vec3 base_rgb = tex.rgb * mix(highlight_albedo_guard, outline_darkness_scale, outline_mask);
	if (cc_desaturate > 0.001 || cc_tint_amount > 0.001) {
		float cc_luma = dot(base_rgb, vec3(0.299, 0.587, 0.114));
		vec3 desat_rgb = mix(base_rgb, vec3(cc_luma * 0.84), cc_desaturate * (1.0 - outline_mask * 0.7));
		base_rgb = mix(desat_rgb, cc_tint_color.rgb * mix(0.68, 1.0, cc_luma), cc_tint_amount * (1.0 - outline_mask * 0.7));
	}
	base_rgb = mix(base_rgb, hit_flash_color.rgb, hit_flash_amount * 0.85);

	ALBEDO = base_rgb;
	ROUGHNESS = 0.86;
	METALLIC = 0.0;
	SPECULAR = 0.0;

	if (use_normal_map) {
		vec3 n_map = texture(normal_tex, uv).rgb;
		if (flip_h) {
			n_map.r = 1.0 - n_map.r;
		}
		NORMAL_MAP = n_map;
		NORMAL_MAP_DEPTH = normal_strength;
	}

	if (hit_flash_amount > 0.001) {
		EMISSION = hit_flash_color.rgb * hit_flash_amount * 1.15;
	}
}

void light() {
	// Sharper directional Lambert when tangent-space normal_map is active so side lanterns pop clearly in 3D!
	float ndotl_raw = dot(NORMAL, LIGHT);
	float ndotl = use_normal_map
		? clamp(ndotl_raw * 0.88 + 0.12, 0.0, 1.0)
		: clamp(ndotl_raw * 0.72 + 0.28, 0.0, 1.0);
	if (ndotl_raw <= -0.12) {
		ndotl = 0.0;
	}

	// Dampen lighting lift on dark 1px outline pixels so character silhouettes stay razor-sharp
	float outline_factor = mix(1.0, outline_light_damp, v_outline_mask);

	// Standard PBR diffuse energy (divide by PI to match Godot Forward+ energy scale)
	vec3 contrib = (LIGHT_COLOR / PI) * ATTENUATION * ndotl * light_energy_scale * outline_factor;

	// Soft-knee highlight compression on accumulated DIFFUSE_LIGHT:
	// - Linear below diffuse_soft_knee (preserves warm Twilight Night lantern illumination)
	// - Smoothly compresses toward diffuse_max_clamp when Golden Hour sun + lantern overlap
	vec3 raw_total = DIFFUSE_LIGHT + contrib;
	float knee = diffuse_soft_knee;
	float ceiling = max(knee + 0.05, diffuse_max_clamp);
	vec3 excess = max(raw_total - vec3(knee), vec3(0.0));
	vec3 compressed = vec3(knee) + (ceiling - knee) * (excess / (excess + vec3(ceiling - knee)));

	DIFFUSE_LIGHT = min(raw_total, compressed);
}
