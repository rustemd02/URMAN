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
    if (liner && eye < .5 && COLOR.b > .5) {
        // Registered coordinates in millimetres. Draw only on the skin
        // above the lash margin, leaving the articulated globe untouched.
        vec2 point = (UV2 * 1254.0 - vec2(655., 531.)) * vec2(.19255, -.19255);
        float x = abs(point.x);
        vec2 around_nose = (point - vec2(.5,-40.))/vec2(17.,10.);
        vec2 glabella = point / vec2(17.,24.);
        float nose = exp(-dot(around_nose,around_nose));
        float bridge = exp(-dot(glabella,glabella));
        ALBEDO = mix(ALBEDO, vec3(.56,.28,.189), .26*bridge+.31*nose);
        vec2 outer_lip = (vec2(x,point.y)-vec2(28.,-62.))/vec2(7.5,6.);
        ALBEDO = mix(ALBEDO, vec3(.56,.28,.189), .47*exp(-dot(outer_lip,outer_lip)));
        // Shadow follows the deforming skin. Actual mascara and the edge
        // of the liner are separate geometry bound to the moving rim.
        float span = smoothstep(15.,22.,x)*(1.-smoothstep(41.,51.,x));
        float wing = smoothstep(24.,45.,x);
        float arc = max(0.,1.-pow(abs(x-31.)/13.,2.));
        float height = point.y - (3.9*arc + .075*(x-31.) - .65);
        float upper = smoothstep(-1.3,1.3,point.y);
        float socket = span*(1.-smoothstep(3.,9.,height))*upper;
        vec3 lid = mix(vec3(.48,.23,.157),vec3(.243,.093,.069),.21+.53*wing);
        ALBEDO = mix(ALBEDO, lid, socket*.83);
        float fold = exp(-pow(abs(height-3.85)/.91,2.))*span;
        float root = exp(-pow(abs(height-.21)/1.62,2.))*span;
        float smoke = span * exp(-pow(abs(height-1.)/3.,2.))*(.36+.64*wing);
        ALBEDO *= 1.-.27*fold-.66*root;
        ALBEDO = mix(ALBEDO,vec3(.027,.009,.021),.70*smoke);
        float lip = exp(-pow(abs(point.y+69.)/6.5,2.)-pow(x/21.,4.));
        ALBEDO *= mix(vec3(1.),vec3(.92,.67,.842),lip);
        // Keep definition in the arch when the eye passes into shadow.
        float brow = span*exp(-pow(abs(point.y-12.-wing*4.)/4.5,2.));
        ALBEDO *= 1.-.29*brow*(1.-smoothstep(.085,.21,ALBEDO.g));
        float below = point.y + 2.45 + 2.45*arc - .10*(x-31.);
        float rim = span*exp(-pow(abs(below)/.94,2.))*(1.-upper);
        ALBEDO = mix(ALBEDO,vec3(.243,.083,.061),.35*rim);
        vec2 inner = vec2((x-18.9)/2.6,(point.y+2.9)/1.95);
        ALBEDO = mix(ALBEDO,vec3(.29,.084,.058),.57*exp(-dot(inner,inner)));
        vec2 ala = vec2((abs(point.x-.55)-9.2)/3.7,(point.y+48.4)/1.6);
        ALBEDO *= 1.-.44*exp(-dot(ala,ala));
    }
    // The F07 teeth and oral cavity share a chart inside the lip loops.
    // Attenuate direct light here even with scene shadows disabled.
    if (liner && eye < .5 && COLOR.b < .5) {
        vec3 enamel = base*vec3(.32,.276,.265);
        vec3 tissue = vec3(.048,.011,.011)+base*vec3(.192,.133,.154);
        ALBEDO = mix(enamel,tissue,smoothstep(.075,.2,COLOR.b));
    }
    ROUGHNESS = mix(.76, .39, eye);
    SPECULAR = mix(.16, .23, eye);
    SSS_STRENGTH = .055 * (1.0-eye);
    // F07. Only globe vertices carry a second chart in neutral eye space.
    // A six-millimetre radius matches the first edge loop around each pupil.
    vec2 p = (UV2 - vec2(.5)) * 36.;
    float r = length(p) / 6.34;
    float aa = clamp(.5 * fwidth(r), .025, .24);
    if (liner && eye > .5) {
        float phi = atan(p.y, p.x + 0.00001);
        float thread = .16 * sin(18.*phi + 1.3*sin(7.*phi + 4.*r))
                       + .095 * sin(41.*phi + 2.4*sin(13.*phi - 3.*r));
        // Retire high frequencies as the eye becomes small in the frame.
        thread *= 1. - smoothstep(.032,.118,aa);
        vec3 hazel = mix(vec3(.086,.045,.013), vec3(.046,.047,.025),
                         smoothstep(.34,.72,r)) * (1. + thread);
        hazel *= 1. + .14 * smoothstep(.05,.70,p.y/6.05);
        vec3 limbus = mix(hazel,vec3(.014,.010,.006),
                         .84*smoothstep(.76-aa*.5,.974+aa*.35,r));
        // Fine radial pigment from the lower half of the same reference
        // iris. Leave the photographed catchlights outside the sample.
        vec2 field = normalize(vec2(p.x,abs(p.y)+.01));
        vec2 pigment_uv = (vec2(815.,525.) + field*min(.94,r)*29.)/1254.;
        hazel = textureLod(portrait,pigment_uv,0.).rgb;
        limbus = mix(limbus,hazel,.52*(1.-smoothstep(.76,1.,r))*(1.-smoothstep(.08,.2,aa)));
        vec3 disc = mix(vec3(.004,.003,.002),limbus,smoothstep(.415-aa,.47+aa,r));
        // The source iris contains painted highlights, so only retain
        // some of the texture on the white, beyond the limbus.
        vec3 white = mix(vec3(.345,.295,.258),base*vec3(.51,.475,.455),
                         .52*smoothstep(1.05,1.52,r));
        float corner = smoothstep(6.7,12.,abs(p.x));
        white *= 1.-.29*smoothstep(2.4,5.1,abs(p.y)+.033*p.x*p.x);
        white = mix(white,vec3(.29,.142,.112),.64*corner);
        float shade = 1. - .54*(1.-smoothstep(-3.2,2.55,p.y));
        vec3 globe = mix(disc,white,smoothstep(.897-aa,1.099+aa,r)) * shade;

        // Tiny softbox catchlight in camera space. Albedo, not emission,
        // so the highlight stays subordinate to the scene lighting.
        vec3 h = normalize(VIEW + normalize(vec3(-.23,-.025,.97)));
        float glint = length(normalize(NORMAL) - h);
        float soft = .016 + .36*aa;
        float reflection = 1.-smoothstep(.067-soft,.067+soft,glint);
        reflection *= .405 * (1.-smoothstep(.12,.23,aa));
        ALBEDO = mix(globe,vec3(.90,.92,.89),reflection);
        ROUGHNESS = .225;
        SPECULAR = .34;
    }
}
