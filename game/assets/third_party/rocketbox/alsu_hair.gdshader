shader_type spatial;
render_mode cull_disabled, diffuse_burley;

// U labels the width and kind of a ribbon. V follows its sweep. Keep the
// base opaque under the loose edges, including at a small screen size.
void fragment() {
    float band = floor((UV.x + .5) * .5) * 2.;
    float u = UV.x - band;
    float v = UV.y;
    float frequency = band < 1. ? 168. : (band < 3. ? 52. : 17.);
    float x = u * frequency + .53 * sin(7.*v + u*2.7) + .09*sin(17.*v+u*5.);
    // Break the specular streak on the curved underlayer into small
    // crossing groups instead of highlighting the full ribbon width.
    x += .39*sin(13.*v+u*42.) + .18*sin(16.*v-u*71.);
    float aa = fwidth(x);
    float strand = sin(6.283*x+.84*sin(4.21*x))*(1.-smoothstep(.19,.62,aa));
    float lock = sin(1.34*x+1.6*sin(.27*x))*(1.-smoothstep(.77,2.1,aa));
    float wave = sin(8.*v+u*.48)*sin(2.4*v+1.1*u);
    float curl = sin(.54*x+sin(11.*v))*(1.-smoothstep(1.,3.,aa));
    // Narrow, differently curved fibres break up the reflection on each
    // card. Retire the fine variation once the camera moves away.
    float thread = sin(11.57*x + 1.25*sin(3.43*x+5.*v))*(1.-smoothstep(.085,.38,aa));
    float fiber = 1. + .39*strand + .23*lock + .121*wave + .14*curl + .17*thread;
    vec3 tint = mix(COLOR.rgb, vec3(dot(COLOR.rgb,vec3(.29,.60,.11))),.16);
    ALBEDO = tint * vec3(.099,.139,.217) * fiber;
    ROUGHNESS = .51 + .083*strand - .04*wave + .043*lock + .047*thread;
    SPECULAR = .069 + .032*lock + .027*strand;
    ANISOTROPY = .48;
    ANISOTROPY_FLOW = vec2(0.,1.);
    RIM = .072;
    RIM_TINT = .81;
    float edge = min(u,1.-u) + .024*strand + .026*lock;
    float loose = (band > 3. && band < 7.) ? 1. : 0.;
    float width = mix(.16,.29,smoothstep(.55,1.,v));
    // Alternate small groups of shafts with fine gaps on the free ends.
    float taper = smoothstep(.01,width,edge+.064*curl+.105*strand+.058*thread);
    ALPHA = mix(1.,taper,loose);
    ALPHA_SCISSOR_THRESHOLD = .53;
}
