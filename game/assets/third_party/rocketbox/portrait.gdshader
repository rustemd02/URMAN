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
    vec3 tone = texture(portrait, UV2, liner ? -.74 : 0.).rgb;
    if (liner) {
        // Retain small freckles and the fine colour transitions around
        // the mouth as the portrait passes through its mip levels.
        vec3 soft_tone = texture(portrait, UV2, 1.65).rgb;
        tone = max(vec3(0.),tone+.38*(tone-soft_tone));
        base *= mix(vec3(1.),vec3(.78,.74,.83),smoothstep(.6,1.,COLOR.b));
    }
    float eye = COLOR.g;
    vec3 iris = mix(base * vec3(.68, .69, .69), vec3(.062, .034, .017),
                    .48 * (1.0 - smoothstep(.045, .28, base.g)));
    ALBEDO = mix(mix(base, tone, COLOR.r*strength), iris, eye);
    ROUGHNESS = mix(.76, .39, eye);
    SPECULAR = mix(.16, .23, eye);
    if (liner && eye < .5 && COLOR.b > .5) {
        // Registered coordinates in millimetres. Draw only on the skin
        // above the lash margin, leaving the articulated globe untouched.
        vec2 point = (UV2 * 1254.0 - vec2(639., 550.)) * vec2(.17318, -.17318);
        float x = abs(point.x);
        // The portrait's lower midline sits nine texels to the right of
        // the eye midpoint. Match the registration in rocket_faces.
        float lip_x = abs(point.x - 1.56);
        vec2 around_nose = (point - vec2(1.25,-40.))/vec2(17.,10.);
        vec2 glabella = point / vec2(17.,24.);
        float nose = exp(-dot(around_nose,around_nose));
        float bridge = exp(-dot(glabella,glabella));
        // Treat the registered skin as albedo. Retain the fine freckles
        // and lip pigment, avoid doubling the occlusion under the nose.
        ALBEDO = mix(ALBEDO, vec3(.52,.265,.19), .055*bridge+.095*nose);
        // Shadow follows the deforming skin. Actual mascara and the edge
        // of the liner are separate geometry bound to the moving rim.
        float span = smoothstep(14.,21.,x)*(1.-smoothstep(44.,54.,x));
        float wing = smoothstep(24.,45.,x);
        float arc = max(0.,1.-pow(abs(x-31.)/13.,2.));
        float height = point.y - (3.9*arc + .075*(x-31.) - .65);
        float upper = smoothstep(-1.3,1.3,point.y);
        float socket = span*(1.-smoothstep(3.,9.,height))*upper;
        vec3 lid = mix(vec3(.48,.23,.157),vec3(.243,.093,.069),.21+.53*wing);
        ALBEDO = mix(ALBEDO, lid, socket*.83);
        float fold = exp(-pow(abs(height-4.1)/.73,2.))*span;
        float root = exp(-pow(abs(height-.21)/1.62,2.))*span;
        float smoke = span * exp(-pow(abs(height-.55)/(2.3+2.25*wing),2.))*(.32+.68*wing);
        ALBEDO = mix(ALBEDO,vec3(.014,.006,.017),.86*smoke);
        ALBEDO *= 1.-.48*fold-.69*root;
        float lip = exp(-pow(abs(point.y+71.)/7.8,2.)-pow(lip_x/21.,4.));
        float sheen = max(.58*max(nose,bridge),lip);
        ROUGHNESS = mix(ROUGHNESS, .63-.18*sheen, COLOR.r);
        SPECULAR = mix(SPECULAR, .245+.065*sheen, COLOR.r);
        // Keep definition in the arch when the eye passes into shadow.
        float brow = span*exp(-pow(abs(point.y-12.-wing*4.)/4.5,2.));
        ALBEDO *= 1.-.11*brow*(1.-smoothstep(.085,.21,ALBEDO.g));
        float below = point.y + 2.45 + 2.45*arc - .10*(x-31.);
        float rim = span*exp(-pow(abs(below)/.94,2.))*(1.-upper);
        ALBEDO = mix(ALBEDO,vec3(.057,.017,.027),(.28+.40*wing)*rim);
        ALBEDO *= 1.-.54*span*exp(-pow(abs(below+1.)/3.,2.))*(.48+.52*wing);
        vec2 inner = vec2((x-18.9)/2.6,(point.y+2.9)/1.95);
        ALBEDO = mix(ALBEDO,vec3(.29,.084,.058),.57*exp(-dot(inner,inner)));
        vec2 corner = (vec2(lip_x,point.y)-vec2(23.,-71.))/vec2(8.,7.);
        float matte = exp(-dot(corner,corner));
        ROUGHNESS = mix(ROUGHNESS,.76,matte);
        SPECULAR = mix(SPECULAR,.11,matte);
        // Compensate for the broad frontal fill of the portrait.
        ALBEDO *= mix(vec3(1.),vec3(.731,.746,.748),COLOR.r);
    }
    // The F07 teeth and oral cavity share a chart inside the lip loops.
    // Attenuate direct light here even with scene shadows disabled.
    if (liner && eye < .5 && COLOR.b < .5) {
        vec3 enamel = base*vec3(.32,.276,.265);
        vec3 tissue = vec3(.048,.011,.011)+base*vec3(.192,.133,.154);
        ALBEDO = mix(enamel,tissue,smoothstep(.075,.2,COLOR.b));
    }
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
        vec3 hazel = mix(vec3(.142,.090,.037), vec3(.086,.111,.094),
                         smoothstep(.34,.72,r)) * (1. + thread);
        hazel *= 1. + .14 * smoothstep(.05,.70,p.y/6.05);
        vec3 limbus = mix(hazel,vec3(.014,.013,.010),
                         .84*smoothstep(.76-aa*.5,.974+aa*.35,r));
        // Fine radial pigment from the lower half of the same reference
        // iris. Leave the photographed catchlights outside the sample.
        vec2 field = normalize(vec2(p.x,abs(p.y)+.01));
        vec2 pigment_uv = (vec2(818.,548.) + field*min(.94,r)*32.)/1254.;
        hazel = textureLod(portrait,pigment_uv,0.).rgb;
        limbus = mix(limbus,hazel,.79*(1.-smoothstep(.76,1.,r))*(1.-smoothstep(.08,.2,aa)));
        vec3 disc = mix(vec3(.004,.003,.002),limbus*vec3(.82,.88,.94),smoothstep(.275-aa,.34+aa,r));
        // The source iris contains painted highlights, so only retain
        // some of the texture on the white, beyond the limbus.
        vec3 white = mix(vec3(.345,.295,.258),base*vec3(.51,.475,.455),
                         .52*smoothstep(1.05,1.52,r));
        float corner = smoothstep(6.7,12.,abs(p.x));
        white *= 1.-.29*smoothstep(2.4,5.1,abs(p.y)+.033*p.x*p.x);
        white = mix(white,vec3(.29,.142,.112),.64*corner);
        float shade = 1. - .54*(1.-smoothstep(-3.2,2.55,p.y));
        vec3 globe = mix(disc,.71*white,smoothstep(.897-aa,1.099+aa,r)) * shade;

        // Tiny softbox catchlight in camera space. Albedo, not emission,
        // so the highlight stays subordinate to the scene lighting.
        vec3 h = normalize(VIEW + normalize(vec3(-.21,.057,.978)));
        float glint = length((normalize(NORMAL) - h)*vec3(.84,1.3,1.));
        float soft = .016 + .36*aa;
        float reflection = 1.-smoothstep(.046-soft,.046+soft,glint);
        // A faint second reflection from the frontal fill survives when
        // the key grazes the upper lid as she glances toward the listener.
        float fill = length((p-vec2(.65,-1.62))*vec2(.84,1.3));
        float radius = clamp(aa*6.,.15,.85);
        reflection = (.16*reflection+.18*(1.-smoothstep(.59-radius,.59+radius,fill)))
                    * (1.-smoothstep(.12,.23,aa));
        ALBEDO = mix(globe,vec3(.90,.92,.89),reflection);
        ROUGHNESS = .225;
        SPECULAR = .21;
    }
}
