shader_type spatial;
render_mode cull_disabled, diffuse_burley;

// U labels the width and kind of a ribbon. V follows its sweep. Keep the
// base opaque under the loose edges, including at a small screen size.
void fragment() {
    float band = floor((UV.x + .5) * .5) * 2.;
    float u = UV.x - band;
    float v = UV.y;
    float frequency = band < 1. ? 98. : (band < 3. ? 34. : 11.);
    float x = u * frequency + .53 * sin(7.*v + u*2.7) + .09*sin(17.*v+u*5.);
    float aa = fwidth(x);
    float strand = sin(6.283*x+.84*sin(4.21*x))*(1.-smoothstep(.19,.62,aa));
    float lock = sin(1.34*x+1.6*sin(.27*x))*(1.-smoothstep(.77,2.1,aa));
    float wave = sin(8.*v+u*.48)*sin(2.4*v+1.1*u);
    float curl = sin(.54*x+sin(11.*v))*(1.-smoothstep(1.,3.,aa));
    float fiber = 1. + .37*strand + .276*lock + .106*wave + .175*curl;
    vec3 tint = mix(COLOR.rgb, vec3(dot(COLOR.rgb,vec3(.29,.60,.11))),.16);
    ALBEDO = tint * vec3(.303,.338,.441) * fiber;
    ROUGHNESS = .57 + .05*strand - .07*wave;
    SPECULAR = .106;
    RIM = .072;
    RIM_TINT = .81;
    float edge = min(u,1.-u) + .024*strand + .026*lock;
    ALPHA = abs(band-6.) < .1 ? smoothstep(.025,.16,edge) : 1.;
    ALPHA_SCISSOR_THRESHOLD = .53;
}
