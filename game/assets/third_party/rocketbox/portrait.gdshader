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
    // Estimate microrelief in screen-space from the fine diffuse map.
    // The gradient and its contrast fade as the projected face recedes.
    float fine = 0.;
    if (liner) {
        // Retain small freckles and the fine colour transitions around
        // the mouth as the portrait passes through its mip levels.
        vec3 soft_tone = texture(portrait, UV2, 1.65).rgb;
        fine = dot(tone-soft_tone,vec3(.35,.52,.13));
        tone = max(vec3(0.),tone+.71*(tone-soft_tone));
        base *= mix(vec3(.79,.76,.93),vec3(.55,.54,.67),smoothstep(.6,1.,COLOR.b));
        // The old stud is baked into the lobe on the F07 diffuse map.
        float stain = smoothstep(.10,.24,base.r-2.4*base.g)*(1.-smoothstep(.0,.1,COLOR.r));
        base = mix(base,vec3(.31,.125,.082),stain);
    }
    vec2 gradient = vec2(dFdx(fine),dFdy(fine));
    float skin_detail = 1.-smoothstep(.0012,.0048,length(fwidth(UV2)));
    float eye = COLOR.g;
    vec3 iris = mix(base * vec3(.68, .69, .69), vec3(.062, .034, .017),
                    .48 * (1.0 - smoothstep(.045, .28, base.g)));
    ALBEDO = mix(mix(base, tone, COLOR.r*(liner ? .985 : strength)), iris, eye);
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
        // A registered eyelid chart carries real pigment through blinks.
        // Leave the narrow moist line between the lashes and the globe.
        float span = smoothstep(15.,20.,x)*(1.-smoothstep(42.,51.,x));
        float wing = smoothstep(29.,47.,x);
        // The narrow lash ribbons supply the eyelashes themselves. Soften
        // the scanned lash tips that would otherwise stretch over a blink.
        float lid = span*smoothstep(-.8,2.4,point.y)*(1.-smoothstep(6.,10.,point.y));
        ALBEDO = mix(ALBEDO, mix(vec3(.29,.144,.123),vec3(.09,.039,.049),wing),.61*lid);
        float kohl = exp(-pow(abs(point.y-5.3+.012*(x-31.)*(x-31.))/1.85,2.));
        ALBEDO *= 1.-.56*span*kohl;
        float tail = smoothstep(43.,49.,x)*(1.-smoothstep(54.,65.,x));
        // Remove the trace of the photographed wing under the mobile one.
        float ink = 1.-smoothstep(.026,.20,tone.r);
        ALBEDO = mix(ALBEDO,vec3(.31,.15,.13),(.68+.30*ink)*tail*exp(-pow(abs(point.y)/8.2,2.)));
        // The socket mask excludes the iris but also cuts through the
        // inner canthus. Restore the pigment up to the moving tear rim.
        vec2 duct = (vec2(x,point.y)-vec2(16.1,-3.6))/vec2(3.1,2.2);
        float moist = exp(-dot(duct,duct));
        ALBEDO = mix(ALBEDO,tone*.73,moist*(1.-COLOR.r));
        ALBEDO *= 1.-.22*moist;
        float below = point.y + 7.0 - .008*(x-31.)*(x-31.) - .045*(x-31.);
        float water = exp(-pow(abs(below-.14)/.49,2.))*span;
        float lash = exp(-pow(abs(below+.74)/1.04,2.))*span;
        float shadow = exp(-pow(abs(below+2.)/4.15,2.))*span;
        ALBEDO *= 1.-.27*lash-.18*shadow;
        ALBEDO = mix(ALBEDO, vec3(.33,.145,.119),water*.36);
        float lip = exp(-pow(abs(point.y+71.)/8.6,2.)-pow(lip_x/21.,4.));
        float fold = exp(-pow(abs(point.y+83.)/3.6,2.)-pow(lip_x/15.,2.));
        ALBEDO *= 1.-.13*lip-.18*fold;
        float sheen = max(.58*max(nose,bridge),lip);
        ROUGHNESS = mix(ROUGHNESS, .60-.18*sheen, COLOR.r);
        SPECULAR = mix(SPECULAR, .255+.065*sheen, COLOR.r);
        ROUGHNESS = mix(ROUGHNESS,.25,max(water,moist));
        SPECULAR = mix(SPECULAR,.36,max(water,moist));
        vec2 corner = (vec2(lip_x,point.y)-vec2(23.,-71.))/vec2(8.,7.);
        float matte = exp(-dot(corner,corner));
        ROUGHNESS = mix(ROUGHNESS,.76,matte);
        SPECULAR = mix(SPECULAR,.11,matte);
        float texture_weight = skin_detail*COLOR.r*(1.-max(shadow,water));
        vec2 slope = clamp(gradient*1.93,vec2(-.085),vec2(.085));
        NORMAL = normalize(NORMAL+vec3(-slope.x,slope.y,0.)*texture_weight*.67);
        ROUGHNESS = clamp(ROUGHNESS-fine*texture_weight,.29,.8);
        // The reference fill falls off before the cheek turns away.
        // Follow the narrowing jaw in the registered portrait to avoid
        // baking a second shadow on the side lit by the village sky.
        float contour = 55.-28.*smoothstep(42.,100.,-point.y);
        float side = smoothstep(contour-17.,contour,x)
                   * (1.-smoothstep(-25.,-7.,point.y))*smoothstep(-106.,-86.,point.y);
        vec3 exposure = mix(vec3(.66,.636,.642),vec3(.99,.97,.96),side);
        ALBEDO *= mix(vec3(1.),exposure,COLOR.r);
        // At the silhouette use the original F07 UVs to soften the
        // warm strip between the sideburn and outer cheek.
        float temple_u = abs(UV.x-.5);
        float temple = smoothstep(.107,.164,temple_u)*(1.-smoothstep(.194,.23,temple_u))
                     * smoothstep(.258,.318,UV.y)*(1.-smoothstep(.394,.45,UV.y))
                     * smoothstep(.043,.185,ALBEDO.r);
        ALBEDO *= mix(vec3(1.),vec3(.85,.948,1.101),temple);
    }
    // The F07 teeth and oral cavity share a chart inside the lip loops.
    // Attenuate direct light here even with scene shadows disabled.
    if (liner && eye < .5 && COLOR.b < .5) {
        vec3 enamel = base*vec3(.32,.276,.265);
        vec3 tissue = vec3(.048,.011,.011)+base*vec3(.192,.133,.154);
        ALBEDO = mix(enamel,tissue,smoothstep(.075,.2,COLOR.b));
    }
    SSS_STRENGTH = (liner ? .076 : .055) * (1.0-eye);
    // UV2 is in anatomical millimetres on both globes.
    vec2 p = (UV2 - vec2(.5)) * 36.;
    vec2 dx = dFdx(p), dy = dFdy(p);
    float pixel = clamp(max(length(dx),length(dy)),.075,2.4);
    if (liner && eye > .5) {
        float side = COLOR.b > .2 ? 1. : -1.;
        vec2 center = vec2(638.5 + 177.5*side, 548.5);
        // Keep the pupil a little below the upper lid. The outer iris
        // recedes into the limbus, its visible diameter is about 12 mm.
        // Correct the divergence of the scanned neutral and converge on
        // the listener for close dialogue (31 mm half-spacing per eye).
        float inward = .50 + clamp(.455/max(length(VERTEX),.6),.05,.75);
        vec2 q = p - vec2(-side*inward,-.14);
        float radius = length(q);
        float detail = 1.-smoothstep(.55,1.9,pixel);
        float lod = clamp(log2(pixel*5.55)-.95,0.,2.);
        // Read each iris from the uncovered half of the same portrait.
        // Mirroring only the pigment keeps the original lashes, specular
        // reflection and lid occlusion out of the animated cornea.
        vec2 field = vec2(q.x,abs(q.y));
        vec2 atlas = center + field * (5.55*min(1.,5.73/max(.01,radius)));
        vec3 pigment = textureLod(portrait,atlas/1254.,lod).rgb;
        vec3 local = textureLod(portrait,atlas/1254.,lod+1.25).rgb;
        pigment = max(vec3(.006),pigment+.53*detail*(pigment-local));
        // Amber collarette, then a cooler grey-green outer stroma.
        float amber = 1.-smoothstep(2.15,3.8,radius);
        pigment *= mix(vec3(.85,.96,1.06),vec3(.77,.74,.73),amber);
        float rim = smoothstep(4.5,5.86,radius);
        pigment = mix(pigment,vec3(.014,.011,.014),.46*rim);
        float aperture = smoothstep(1.16-.49*pixel,1.62+.49*pixel,radius);
        vec3 disc = mix(vec3(.0015,.001,.002),pigment,aperture);
        // The narrow exposed strip either side of the iris supplies
        // scleral colour and capillaries. Avoid sampling the painted lids.
        vec2 scleral_uv = center + vec2(sign(q.x)*clamp(abs(q.x)*5.5,38.,56.),
                                       clamp(q.y*2.7+6.,1.,15.));
        vec3 white = textureLod(portrait,scleral_uv/1254.,lod).rgb;
        white = mix(vec3(.217,.196,.205),white,.48);
        float corner = smoothstep(7.,12.,abs(p.x));
        white = mix(white,vec3(.20,.093,.081),.72*corner);
        float limbus = smoothstep(5.72-.55*pixel,6.27+.55*pixel,radius);
        // Curved contact shadow under the upper lashes and lower tear rim.
        float arch = p.y + .078*p.x*side - .026*p.x*p.x;
        float lid_light = smoothstep(-1.9,3.8,arch);
        float lower = smoothstep(3.,6.,p.y+.024*p.x*p.x);
        vec3 globe = mix(disc,.95*white,limbus);
        globe *= mix(.23,1.,lid_light)*(1.-.23*lower);
        // A broad faint sky reflection and a broken, narrow catchlight.
        // View-space corneal curvature moves the highlight as she turns.
        vec3 half_dir = normalize(VIEW + normalize(vec3(-.092,.108,.99)));
        vec2 offset = (normalize(NORMAL)-half_dir).xy*vec2(12.,-12.);
        vec2 spec = mix(offset,q+vec2(.15,1.03),.73);
        float sky = exp(-dot(spec*vec2(.27,.56),spec*vec2(.27,.56)));
        float spot = length((spec-vec2(.48,0.))*vec2(.96,1.25));
        float fill = length((spec+vec2(.67,.08))*vec2(1.15,1.55));
        float feather = .48*pixel;
        float glint = .48*(1.-smoothstep(.45-feather,.61+feather,spot))
                     +.28*(1.-smoothstep(.31-feather,.48+feather,fill));
        float reflection = (.015*sky*mix(.17,1.,aperture)+(.38+.04*side)*glint*detail)*(1.-limbus);
        ALBEDO = mix(globe,vec3(.77,.85,1.),reflection);
        ROUGHNESS = mix(.255,.35,limbus);
        SPECULAR = mix(.10,.12,limbus);
    }
}
