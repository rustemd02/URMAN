shader_type spatial;
render_mode cull_disabled, diffuse_burley;
uniform sampler2D roots : source_color, filter_linear_mipmap_anisotropic, repeat_disable;

// U labels the width and kind of a ribbon. V follows its sweep. Keep the
// base opaque under the loose edges, including at a small screen size.
void fragment() {
    float band = floor((UV.x + .5) * .5) * 2.;
    float u = UV.x - band;
    float v = UV.y;
    float plait = step(1.,band)*(1.-step(3.,band));
    float frequency = band < 1. ? 168. : (band < 3. ? 87. : 17.);
    float x = u * frequency + .53 * sin(7.*v + u*2.7) + .09*sin(17.*v+u*5.);
    // Break the specular streak on the curved underlayer into small
    // crossing groups instead of highlighting the full ribbon width.
    x += .39*sin(13.*v+u*42.) + .18*sin(16.*v-u*71.);
    // V traverses the full 50 cm braid. Break up the long parallel
    // grooves as each small group changes direction at a crossing.
    x += plait*(1.9*sin(46.*v+18.*u)+.72*sin(79.*v-56.*u));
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
    ALBEDO = tint * vec3(.102,.131,.185) * max(.11, fiber);
    // UV2 stays on the head through the idle, speaking and walking clips.
    // Keep fine crossing strands and the split roots from the portrait
    // while letting the scene supply the broad directional highlight.
    // Continue the short sampled swatch over the comb without a hard
    // horizontal edge where it runs off the top of the original photo.
    vec2 sample_uv = vec2(UV2.x,abs(UV2.y)+.001);
    // Unwrap a clean patch above the left temple along each twist.
    // Reflect the patch at its ends so the fibres meet without seams.
    vec2 sweep = vec2(5.6*v+.17*sin(5.*u),1.85*u+.04*sin(25.*v+7.*u));
    vec2 patch_uv = abs(2.*fract(sweep)-1.);
    vec2 swatch = vec2(473.-215.*patch_uv.x, 6.+79.*patch_uv.y+78.*patch_uv.x);
    sample_uv = mix(sample_uv,swatch/1254.,plait);
    vec3 shaft = texture(roots, sample_uv, -.55).rgb;
    vec3 broad = texture(roots, sample_uv, 1.64).rgb;
    float part = 1.-smoothstep(.007,.032,abs(UV2.x-.4968));
    float crown = COLOR.a*smoothstep(-.105,-.027,UV2.y)*step(.001,UV2.x)*(1.-plait);
    vec3 dye = max(vec3(.0009), shaft+.43*(shaft-broad));
    dye = min(dye, mix(vec3(.042,.03,.023),vec3(.21,.127,.095),part));
    ALBEDO = mix(ALBEDO, dye*(.74+.095*fiber), crown*mix(.88,.985,part));
    // A broad glint rolls across individual turns and splits into
    // finer reflections along the shaft on approach.
    float grain = plait * clamp((shaft.r-broad.r)/max(.004,broad.r),-.79,1.35);
    ALBEDO *= 1.+.63*grain;
    float bend = sin(113.*v+2.*curl+sin(28.*u+14.*v));
    ROUGHNESS = .47 + .074*strand - .04*wave + .046*lock + .047*thread + .038*plait*bend;
    SPECULAR = (.071 + .025*lock + .026*strand + .015*plait*bend)*(1.+.58*grain);
    SPECULAR *= 1.-.49*crown;
    ANISOTROPY = .56;
    ANISOTROPY_FLOW = normalize(vec2(.12*curl+.08*strand,1.));
    RIM = .072;
    RIM_TINT = .81;
    float edge = min(u,1.-u) + .024*strand + .026*lock;
    float loose = (band > 3. && band < 7.) ? 1. : 0.;
    float width = mix(.16,.29,smoothstep(.55,1.,v));
    // Alternate small groups of shafts with fine gaps on the free ends.
    float taper = smoothstep(.01,width,edge+.064*curl+.105*strand+.058*thread);
    ALPHA = mix(1.,taper,loose);
    // The scalp already carries the same roots. Let the luminous spaces
    // between fibres reveal it locally along the forehead.
    float line = smoothstep(.079,.12,sample_uv.y)*(1.-part);
    ALPHA *= 1.-crown*line*smoothstep(.018,.069,shaft.r+.018*strand);
    ALPHA_SCISSOR_THRESHOLD = .53;
}
