shader_type spatial;
render_mode cull_disabled, diffuse_burley;

// U=0..1 for the liner, 2..3 for upper and 4..5 for lower lashes.
// The projected width of a hair depends on FOV and render scale as
// much as on distance. Retain the continuous liner at every scale.
void fragment() {
    float clip_w = PROJECTION_MATRIX[2][3]*VERTEX.z + PROJECTION_MATRIX[3][3];
    float pixels = .0005 * VIEWPORT_SIZE.y * abs(PROJECTION_MATRIX[1][1])
                 / max(.05, abs(clip_w));
    float tip = clamp(UV.x - (UV.x < 3.5 ? 2. : 4.), 0., 1.);
    float opacity = 1.;
    if (UV.x > 1.5) {
        float shaft = smoothstep(.91, 2.85, pixels);
        float lower = step(3.5, UV.x);
        opacity = shaft * (1.-.23*lower) * (1.-.57*tip*tip);
        if (opacity < .01) { discard; }
    }
    ALBEDO = COLOR.rgb;
    ROUGHNESS = .78;
    SPECULAR = .12;
    ALPHA = opacity;
}
