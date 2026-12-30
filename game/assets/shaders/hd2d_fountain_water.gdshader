shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, specular_schlick_ggx;

// Crisp HD-2D pixel-quantized turquoise fountain water shader:
// - stream_mode = false: shimmering concentric basin water ripples + white foam edge highlights
// - stream_mode = true:  downward-scrolling translucent water cascade streams with sparkling white streaks
uniform bool stream_mode = false;
uniform vec4 deep_color : source_color = vec4(0.14, 0.56, 0.72, 0.88);
uniform vec4 shallow_color : source_color = vec4(0.36, 0.84, 0.94, 0.92);
uniform vec4 foam_color : source_color = vec4(0.92, 0.98, 1.0, 0.96);
uniform float flow_speed : hint_range(0.1, 6.0) = 1.65;
uniform float pixel_density : hint_range(8.0, 96.0) = 28.0;

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

void fragment() {
    float t_step = floor(TIME * 8.0) / 8.0; // Crisp 8fps HD-2D stepped motion!

    if (stream_mode) {
        vec2 uv = floor(UV * vec2(10.0, 24.0)) / vec2(10.0, 24.0);
        float scroll_y = uv.y - t_step * flow_speed;
        float streak = sin(uv.x * 22.0 + sin(scroll_y * 10.0)) * 0.5 + 0.5;
        float drop = hash21(floor(vec2(uv.x * 10.0, scroll_y * 14.0)));
        float foam = step(0.74, drop) * 0.75 + step(0.84, streak) * 0.45;
        float edge_fade = smoothstep(0.0, 0.16, UV.x) * smoothstep(1.0, 0.84, UV.x);
        vec3 col = mix(shallow_color.rgb, foam_color.rgb, clamp(foam, 0.0, 1.0));
        ALBEDO = col;
        EMISSION = col * 0.34;
        ROUGHNESS = 0.18;
        ALPHA = clamp((0.68 + foam * 0.25) * edge_fade, 0.0, 0.92);
    } else {
        vec2 puv = floor(UV * pixel_density) / pixel_density;
        vec2 centered = puv - vec2(0.5);
        float r = length(centered) * 2.0;
        float ring = sin(r * 18.0 - t_step * flow_speed * 4.2) * 0.5 + 0.5;
        float sparkle = step(0.89, hash21(floor(puv * pixel_density + floor(t_step * 5.0))));
        float edge_foam = smoothstep(0.76, 0.96, r) * 0.55;
        float center_foam = (1.0 - smoothstep(0.08, 0.34, r)) * 0.50;
        float foam_mask = clamp(step(0.82, ring) * 0.35 + edge_foam + center_foam + sparkle * 0.65, 0.0, 1.0);
        vec3 col = mix(deep_color.rgb, shallow_color.rgb, clamp(0.45 + ring * 0.45, 0.0, 1.0));
        col = mix(col, foam_color.rgb, foam_mask);
        ALBEDO = col;
        EMISSION = col * 0.24;
        ROUGHNESS = 0.12;
        SPECULAR = 0.75;
        ALPHA = 0.90;
    }
}
