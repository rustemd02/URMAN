shader_type spatial;
#include "crush.gdshaderinc"
#include "mounts.gdshaderinc"
#include "sheet.gdshaderinc"
uniform sampler2D wear : filter_linear, repeat_disable, hint_default_black;
uniform sampler2D grain : filter_linear_mipmap, repeat_enable;
uniform vec3 origin;
uniform sampler2D abrasion : source_color, filter_linear_mipmap,repeat_disable;
uniform vec4 cuts[4];
uniform vec3 pigment : source_color;
uniform float metal;
uniform float finish;
uniform bool enamel;
uniform bool winter_hood = false;
uniform int mounting;
uniform float mud;
uniform float wet;
varying vec3 pos;
varying float winter_hood_top;

// Left is local -X. Both channels are independent normalized bend amounts.
// For unmodified rev 6 trim, mounting==2 also matches BabayFront but that
// surface has no geometry in these bounds. Test the original pos before warp.
uniform vec2 mirror_drop = vec2(0.0);
uniform sampler2D ride_rear : filter_linear, repeat_disable, hint_default_black;
varying vec3 wing_glass;

bool wing_mirror(vec3 p) {
    float x = abs(p.x);
    return x > .818 && p.y > 1.130 && p.y < 1.314 &&
        p.z > -.460 && p.z < -.302 && (x > .839 || p.y > 1.152);
}

void fold_mirror(inout vec3 v, inout vec3 n, vec3 base) {
    vec3 rest = v + base;
    float s = sign(rest.x);
    vec3 pivot = vec3(s*.830, 1.138, -.450);
    vec3 arm = rest-pivot;
    float weight = smoothstep(.014,.047,length(arm));
    float amount = clamp(s < 0.0 ? mirror_drop.x : mirror_drop.y,0.,1.);
    float a = -s * 1.04 * amount;
    float b = .65 * amount;
    mat3 droop = mat3(vec3(cos(a),sin(a),0.),vec3(-sin(a),cos(a),0.),vec3(0.,0.,1.));
    mat3 twist = mat3(vec3(1.,0.,0.),vec3(0.,cos(b),sin(b)),vec3(0.,-sin(b),cos(b)));
    mat3 pose = twist * droop;
    vec3 shift = vec3(0.);
    if (crush_phase >= 0.) shift = shift_at(pivot);
    vec3 rigid = pivot + shift + pose * arm - base;
    vec3 facing = pose * n;
    if (weight < 1.) warp_metal(v,n,base);
    v = mix(v,rigid,weight);
    n = normalize(mix(n,facing,weight));
}

// Four faces in one fixed strip, expressed in the closed car's local space.
// Coordinates stay attached to the bonnet and hatch when they swing open.
vec2 sheet(vec3 p) {
    bool end = abs(p.z - .05) > abs(p.x)*2.12;
    float x = end ? (p.z < 0. ? 8. : 10.) + clamp(p.x+1.,.01,1.99) :
                    (p.x < 0. ? 0. : 4.) + clamp(p.z+2.,.01,3.99);
    return vec2(x/12., clamp((p.y-.2)/1.5,0.,1.));
}
void vertex(){
    pos = VERTEX+origin;
    float d = textureLod(wear,sheet(pos),0.).g;
    bool plate=mounting==1 && abs(pos.x)<.275 && abs(pos.z)>1.874 && abs(pos.y-(pos.z<0.?.537:.707))<.067;
    bool beam=mounting==2 && (pos.z< -1.60 || pos.z>1.71) && abs(pos.y-.537)<.069;
    float side=sign(pos.x);
    fold_stress=0.;
    wing_glass=vec3(0.);
    if(mounting==2 && wing_mirror(pos)){
        // The two panes have different pitch and roll in NivaTrim. Work on
        // their original flat faces so the rim and stalk keep their finish.
        vec3 centre = side<0. ? vec3(-.95604,1.20222,-.32555) : vec3(.93141,1.25920,-.34214);
        vec3 axis = side<0. ? vec3(.16251,-.16071,.97353) : vec3(-.20120,.05680,.97790);
        vec3 offset = pos-centre;
        if(abs(dot(offset,axis))<.0004 && dot(NORMAL,axis)>.999){
            vec3 up = side<0. ? vec3(-.17692,.96593,.18888) : vec3(-.02608,.99765,-.06333);
            wing_glass=vec3(dot(offset,cross(up,axis)),dot(offset,up),1.);
            // Slightly convex silver, rotated with the housing on impact.
            NORMAL=normalize(axis+offset*.67);
        }
        fold_mirror(VERTEX,NORMAL,origin);
    }else if(origin.z< -1.60 && enamel && crush_phase>=0.) {
        fold_stress=bonnet(VERTEX,NORMAL,origin);
    }else if(plate || beam) {
        bumper_mount(VERTEX,NORMAL,plate);
    }else if(crush_phase>=0. && pos.z< -1.60 && abs(pos.x)>.445 && pos.y>.62){
        vec3 centre = pos.y>.899 ? vec3(.620*side,.978,-1.69) : vec3(.623*side,.784,-1.736);
        vec3 rel=abs(pos-centre);
        float distance_to_mount=length(vec3(rel.x,rel.y,rel.z*.47));
        float fit=1.-smoothstep(.087,.166,distance_to_mount);
        if(centre.y>.9)fit=1.-smoothstep(1.,1.4,max(rel.x/.122,max(rel.y/.064,rel.z/.07)));
        if(fit>0.)lamp_mount(VERTEX,NORMAL,origin,centre,fit);
        else warp_metal(VERTEX,NORMAL,origin);
    }else{
        warp_metal(VERTEX,NORMAL,origin);
        VERTEX -= NORMAL*d*.009;
    }
    winter_hood_top = winter_hood ? smoothstep(.44,.84,NORMAL.y) : 0.;
}
void fragment(){
    // Do not render a badge suspended across a failed centre section.
    if(crush_phase>=0. && abs(pos.x)<.045 && pos.z< -1.799 && abs(pos.y-.783)<.055){
        if(shift_at(vec3(0.,.783,-1.788)).z>.217)discard;
    }
    vec2 uv = sheet(pos);
    vec2 scar = texture(wear,uv).rg;
    vec2 plane = vec2(pos.x+pos.z,pos.y+.41*pos.z);
    vec3 n = texture(grain,plane*1.83).rgb;
    float arch = min(abs(pos.z-1.10),abs(pos.z+1.18));
    float spray = 1.-smoothstep(.26,.65,arch);
    float speck = texture(grain,plane*vec2(.32,.52)).r;
    float belt = 1.-smoothstep(.30,.65+mud*(.29+spray*.20),pos.y+(speck-.5)*.24);
    float dust = clamp(.015*n.r+mud*belt*(.38+.52*speck)+mud*.24*spray*step(.87,n.r),0.,.92);
    vec3 base = pigment*(.94+n.r*.12);
    base = mix(base,vec3(.117,.079,.049),dust);
    float damage = 0.;
    vec3 exposed = vec3(.32);
    if(cuts[0].w>0.0){
        for(int i=0;i<4;i++){
            vec4 cut = cuts[i];
            if(cut.w<=0.) break;
            vec2 relative = (uv-cut.xy)*vec2(12.,1.5);
            vec2 st = relative/cut.zw;
            st.y += st.x*(fract(cut.y*51.)-.5)*.24;
            st += vec2(.23,.48);
            if(all(greaterThan(st,vec2(0.))) && all(lessThan(st,vec2(1.)))){
                vec4 ink = textureGrad(abrasion,st,dFdx(uv)*vec2(12.,1.5)/cut.zw,dFdy(uv)*vec2(12.,1.5)/cut.zw);
                if(ink.a>damage){
                    damage = ink.a;
                    exposed = ink.rgb;
                }
            }
        }
    }
    vec2 grit = texture(grain,plane*vec2(3.2,12.)).rg;
    float cut_through = smoothstep(.19,.62,scar.r+grit.r*.19);
    float primer = smoothstep(.12,.31,scar.r)*(.23+.63*grit.y);
    base = mix(base,vec3(.38,.31,.26),primer*.52);
    base = mix(base,vec3(.085,.074,.063),cut_through);
    ALBEDO = mix(base,exposed,damage*.95);
    float strip = max(damage,cut_through);
    if(fold_stress>.075 && enamel){
        // Fine zinc chips where paint can no longer span a sharp bend.
        vec2 debris=texture(grain,pos.xz*1.6).rg;
        float kink=smoothstep(.15,.55,fold_stress);
        float loss=smoothstep(.88,1.08,min(fold_stress,.92)*.55+.58*debris.x+.13*debris.y);
        ALBEDO=mix(ALBEDO,vec3(.16,.12,.10),.3*kink);
        ALBEDO=mix(ALBEDO,vec3(.30,.26,.23)*(.38+debris.y),loss);
        strip=max(strip,loss);
    }
    METALLIC = mix(metal*(1.-dust),.79,strip);
    ROUGHNESS = clamp(finish-wet*.14+(n.g-.5)*.11+dust*.63+scar.r*.61+damage*.25,.14,.95);
    if(enamel){
        CLEARCOAT = .73*(1.-strip)*(1.-dust)*(1.-primer);
        CLEARCOAT_ROUGHNESS = .205 + .10*n.b;
    }
    if(winter_hood){
        // The separate NivaHood mesh spans x ±.852 m and car-space z
        // -1.735..-.703 m. Frost gathers at the perimeter and cowl; the warm
        // centre stays lacquered. The existing enamel grain breaks it into
        // soft, partly thawed patches without a second texture or overlay.
        float side_edge = smoothstep(.68,.84,abs(pos.x));
        float nose_edge = 1.-smoothstep(-1.735,-1.55,pos.z);
        float cowl_edge = .58*smoothstep(-.88,-.70,pos.z);
        float edge = max(side_edge,max(nose_edge,cowl_edge));
        float breakup = textureLod(grain,plane*vec2(.24,.38)+vec2(.37,.11),3.).r;
        float frost = edge*winter_hood_top*smoothstep(.34,.68,breakup)*.68;
        ALBEDO = mix(ALBEDO,vec3(.68,.72,.75),frost*.55);
        ROUGHNESS = mix(ROUGHNESS,.86,frost);
        CLEARCOAT *= 1.-frost*.88;
        CLEARCOAT_ROUGHNESS = mix(CLEARCOAT_ROUGHNESS,.58,frost);
    }
    vec2 slope = vec2(dFdx(scar.g),dFdy(scar.g))/max(vec2(length(dFdx(pos)),length(dFdy(pos))),vec2(.0001));
    vec2 ripple = (n.rg-.5)*.046 + (grit-.5)*strip*.35;
    vec3 facing=normalize(cross(dFdx(VERTEX),dFdy(VERTEX)));
    if(dot(facing,NORMAL)<0.)facing=-facing;
    RADIANCE=vec4(0.);
    if(wing_glass.z>.999){
        vec2 corner=max(abs(wing_glass.xy)-vec2(.078,.030),vec2(0.));
        float pane=(1.-smoothstep(.010,.012,length(corner)))*(1.-strip)*(1.-dust);
        ALBEDO=mix(ALBEDO,vec3(.69,.77,.79),pane);
        METALLIC=mix(METALLIC,.97,pane);
        ROUGHNESS=mix(ROUGHNESS,.09+.05*dust,pane);
        ripple*=1.-pane;
        if(textureSize(ride_rear,0).x>8){
            // Share the aft lens, converging the two convex views 18 m back.
            // Its right is car -X. Both pane axes increase towards car +X, +Y.
            vec2 aim=vec2(.26*sign(pos.x),-.055)+wing_glass.xy*4.25;
            vec3 ray=pos+vec3(aim,1.)*18.-vec3(0.,1.36,2.45);
            float depth=.99863*ray.z-.05234*ray.y;
            vec2 plane_uv=vec2(ray.x,.99863*ray.y+.05234*ray.z);
            vec2 rear_uv=.5-plane_uv*vec2(.4502,1.2005)/depth;
            // Replace sky radiance only. Keep the silver, dirt and sun glint.
            vec3 rgb=texture(ride_rear,rear_uv).rgb;
            RADIANCE=vec4(rgb*rgb,.88*pane);
        }
    }
    NORMAL=normalize(mix(NORMAL,facing,smoothstep(.026,.55,fold_stress)*.68)
        +vec3(ripple+clamp(slope*.042,vec2(-.55),vec2(.55)),0.));
}
