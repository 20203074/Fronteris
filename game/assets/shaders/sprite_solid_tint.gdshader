shader_type spatial;
render_mode unshaded, cull_disabled, blend_mix;

uniform sampler2D albedo_tex : source_color, filter_nearest;
uniform vec4 tint_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float emission_boost : hint_range(0.5, 4.0) = 1.6;

void fragment() {
	// Godot Sprite3D already supplies exact FrameCoords & FlipH atlas coordinates in UV!
	vec4 tex = texture(albedo_tex, UV);
	if (tex.a < 0.5) {
		discard;
	}
	ALBEDO = tint_color.rgb * emission_boost;
	ALPHA = tint_color.a;
}
