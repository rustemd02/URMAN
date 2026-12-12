shader_type spatial;
render_mode diffuse_burley, cull_disabled;
uniform sampler2D skin_map : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D portrait : source_color, filter_linear_mipmap_anisotropic;
uniform float strength = 0.92;
uniform bool liner = false;

void fragment() {
    vec3 base = texture(skin_map, UV).rgb;
    // UV2 is registered in the neutral pose. Skinning and facial
    // displacements move the colour samples with the actual face.
    vec3 tone = texture(portrait, UV2).rgb;
    float eye = COLOR.g;
    vec3 iris = mix(base * vec3(.68, .69, .69), vec3(.062, .034, .017),
                    .48 * (1.0 - smoothstep(.045, .28, base.g)));
    ALBEDO = mix(mix(base, tone, COLOR.r*strength), iris, eye);
    if (liner && eye < .5 && COLOR.r > .01) {
        // Registered coordinates in millimetres. Draw only on the skin
        // above the lash margin, leaving the articulated globe untouched.
        vec2 point = (UV2 * 1254.0 - vec2(655., 531.)) * vec2(.19255, -.19255);
        float x = abs(point.x);
        float t = clamp((x - 18.) / 26., 0., 1.);
        float lid = -1.6 + 4.95 * sin(t * 3.141593);
        float wing = clamp((x - 41.) / 15., 0., 1.);
        float d = point.y - (lid + .7 + wing * (6. + 2. * wing));
        float w = (.58 + 1.45*t) * (1.-.94*wing);
        float coverage = smoothstep(17.,27.,x) * (1.-smoothstep(54.,57.,x));
        float kohl = (1.-smoothstep(w-.42,w+.44,abs(d))) * coverage;
        float smoke = coverage * exp(-pow(abs(d-2.) / 6.6, 2.));
        ALBEDO = mix(ALBEDO, vec3(.035,.013,.010), .41 * smoke);
        ALBEDO = mix(ALBEDO, vec3(.008,.003,.003), .88 * kohl);
    }
    ROUGHNESS = mix(.76, .39, eye);
    SPECULAR = mix(.16, .23, eye);
    SSS_STRENGTH = .055 * (1.0-eye);
}
