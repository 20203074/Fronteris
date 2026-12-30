shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, unshaded;

// Subtle vertical-fading cyan-jade aura for idle Active Waystones so the monumental
// World Tree trunk & roots behind the plaza remain completely clear and readable.
uniform vec4 aura_color : source_color = vec4(0.32, 0.84, 1.0, 1.0);
uniform float base_alpha : hint_range(0.0, 1.0) = 0.22;
uniform float glow_strength : hint_range(0.0, 5.0) = 1.65;

void fragment() {
    // Cylinder UV.y goes 0 at top -> 1 at bottom in Godot CylinderMesh (or vice versa; fade smoothly at both ends and heavily at top!)
    float from_bottom = clamp(UV.y, 0.0, 1.0);
    // Soft bell that peaks near base (from_bottom ~ 0.85) and vanishes completely toward top (from_bottom -> 0.0)
    float top_fade = smoothstep(0.02, 0.82, from_bottom);
    float bottom_soft = smoothstep(1.0, 0.88, from_bottom);
    float edge_fresnel = pow(1.0 - abs(dot(NORMAL, VIEW)), 1.35);
    float pulse = 0.88 + 0.12 * sin(TIME * 2.4 + UV.y * 8.0);
    float alpha = base_alpha * top_fade * bottom_soft * (0.45 + 0.55 * edge_fresnel) * pulse;
    ALBEDO = aura_color.rgb * glow_strength;
    ALPHA = clamp(alpha, 0.0, 0.65);
}
