shader_type spatial;
render_mode cull_disabled, diffuse_burley;
uniform sampler2D jersey : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D prints : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform vec3 dye : source_color;
uniform vec2 tile;
uniform bool fleece;
uniform bool printed;

void fragment() {
    // All coordinates are bound to cloth vertices, including the print.
    // Sharper ribbing on the folded hems, broad changes in the fleece.
    float fold = fleece ? COLOR.g : COLOR.g / .171;
    float base = fleece ? 1. : clamp(texture(jersey,UV).g * 3.75, .24, 1.42);
    vec2 weave = (fleece ? UV : UV * 1.56) * vec2(365.,270.);
    vec2 coverage = 1.-smoothstep(vec2(.18),vec2(.62),fwidth(weave));
    float yarn = dot(sin(weave*6.283),coverage*vec2(.038,.027));
    // Bound broad folds to metres of cloth so they stay in place as the
    // elbow flexes. Keep the centre chest clear of the hem gathers.
    if (fleece) {
        float hem = 1.-smoothstep(.97,1.14,-UV.y);
        float thread = sin(73.*UV.y+3.1*sin(17.*UV.x)) + .44*sin(119.*UV.y-22.*UV.x);
        fold *= 1.+.046*thread*hem+.019*sin(41.*UV.x-9.*UV.y);
    }
    vec3 surface = dye;
    if (printed) {
        vec2 st = (UV2-.5) * (fleece ? 1.22 : 1.16) + vec2(.482,.431);
        vec2 cell = (clamp(st,vec2(.012),vec2(.988)) + tile) / vec2(3.,2.);
        vec4 ink = texture(prints,cell,-.58);
        float mask = smoothstep(.5,.91,COLOR.a) * ink.a;
        surface = mix(surface, ink.rgb, mask*.964);
    }
    ALBEDO = surface * fold * (1.+yarn) * mix(1.,base,.77);
    ROUGHNESS = .87;
    SPECULAR = .155;
}
