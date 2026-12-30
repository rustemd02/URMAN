shader_type spatial;
render_mode cull_disabled,blend_mix,depth_draw_never,specular_schlick_ggx;
#include "crush.gdshaderinc"
uniform sampler2D grain : filter_linear_mipmap,repeat_enable;
uniform vec3 origin;
// Windshield, tailgate, two doors, two rear quarters. xy hit, z severity, w roll.
uniform vec4 panes[6];
uniform vec4 climate; // condensation, road film, wipe radius fraction, washer
instance uniform float morning_ice = 0.;
uniform float fracture_phase : hint_range(0.,1.) = 1.;
uniform int fracture_mask = 63;
varying vec3 local;
varying vec3 world_n;
varying float axial;

void vertex(){
    local = VERTEX+origin;
    axial = abs(NORMAL.z);
    warp_metal(VERTEX,NORMAL,origin);
    world_n = MODEL_NORMAL_MATRIX*NORMAL;
}

// Unpolarised air / soda-lime glass / air, n = 1.52. Keep probe and light
// evaluation in Godot so the highlights also work on moving and open panels.
float reflectance(float ci) {
    float ct = sqrt(1.-(1.-ci*ci)/2.3104);
    float rs = (ci-1.52*ct)/(ci+1.52*ct);
    float rp = (1.52*ci-ct)/(1.52*ci+ct);
    float f = .5*(rs*rs+rp*rp);
    return 2.*f/(1.+f);
}

// Signed distances to the actual tapered outlines, in closed-car metres.
// The quarter light and the front corner have different, nonvertical seals.
float seal_distance(int panel,vec2 p) {
    float x = abs(p.x);
    float y = p.y;
    if(panel==0) {
        float sill = 1.194-.026*smoothstep(.43,.64,x);
        float side = .671-.17*(y-1.19)-.038*smoothstep(1.55,1.59,y);
        return min(side-x,min(y-sill,1.606-y-.015*smoothstep(.02,.53,x))*1.295);
    }
    if(panel==1) {
        return min(.523-.12*(y-1.27)-x,1.25*min(y-1.253,1.506-y));
    }
    if(panel<4) {
        float pillar = max(-.394,-.394+.736*(y-1.20));
        return min(min(.435+.032*(y-1.2)-p.x,(p.x-pillar)*.817),
                   min(y-1.146,1.581-y-.098*max(-p.x,0.)));
    }
    float back = min(1.393,1.393-.29*(y-1.18))-.067*smoothstep(1.50,1.56,y);
    return min(min(p.x-.542,back-p.x),min(y-1.129-.014*smoothstep(.93,1.13,1.74-p.x),
               1.578-y-.04*smoothstep(.95,1.25,p.x)));
}
vec2 seed2(vec2 p) {
    vec3 n=fract(vec3(p.xyx)*vec3(.1031,.11369,.13787));
    n+=dot(n,n.yzx+19.19);
    return fract((n.xx+n.yz)*n.zy);
}
// Two nearest grains of safety glass. The seed belongs to the cell, so
// highlights stay fixed to a fragment when the player moves around the car.
vec3 granulate(vec2 p) {
    vec2 g=floor(p);
    vec2 f=fract(p);
    float one=8.,two=8.;
    vec2 id=vec2(0.);
    for(int y=-1;y<2;y++){
        for(int x=-1;x<2;x++){
            vec2 k=vec2(float(x),float(y));
            vec2 d=k+.07+.86*seed2(g+k)-f;
            float v=dot(d,d);
            if(v<one){two=one;one=v;id=g+k;}
            else if(v<two)two=v;
        }
    }
    return vec3(sqrt(two)-sqrt(one),seed2(id+vec2(.4,.1)));
}

// A branch is a thin interrupted groove between two exact junctions in metres.
// x: reflected lip, y: dark line seen against a bright sky. Pixel footprint
// keeps fine branches present even when the windscreen is only 200 pixels high.
vec2 split_line(vec2 p, vec2 a, vec2 b, vec2 bow, float seed, float growth,
                float thickness, float px) {
    if(growth<=0.)return vec2(0.);
    vec2 axis=b-a;
    float len=max(.001,length(axis));
    vec2 t=axis/len;
    vec2 v=p-a;
    float along=dot(v,t);
    float stop=min(growth,1.)*len;
    if(along < -px || along > stop+px)return vec2(0.);
    float d=dot(v,vec2(-t.y,t.x));
    if(abs(d)>max(abs(bow.x),abs(bow.y))+.015+px*2.)return vec2(0.);
    float u=clamp(along/len,0.,1.);
    float arch=4.*u*(1.-u);
    vec3 knots=textureLod(grain,vec2(seed,along*.123),0.).rgb;
    vec2 fine=textureLod(grain,vec2(along*.69,seed+.21),0.).rg;
    float meander=mix(bow.x,bow.y,u) + (knots.r-.5)*min(.013,len*.076)
                   +(fine.r-.5)*.0029;
    d-=arch*meander;
    float width=thickness*(.70+.54*knots.g)*(.96-.32*u);
    float strength=1.-smoothstep(stop-.009,stop+.001,along);
    float aa=max(px,.00022);
    float w=max(.42*aa,width*.52);
    float shadow=1.-smoothstep(.0,w+aa*.65,abs(d+.35*w));
    float light=1.-smoothstep(.0,w+aa*.57,abs(d-.90*w));
    float spark=light*(.48+.52*fine.y);
    return vec2(spark,shadow)*strength*clamp(.47+width/aa,.54,1.);
}

// Laminated windscreen under frame torsion. Separate crack initiators at
// cowl and pillar; forks start at actual bends on the parent line.
vec2 rail_damage(vec2 plane,vec4 hit,float phase,float px) {
    float mirror_x=hit.x>0.?-1.:1.;
    vec2 p=vec2(plane.x*mirror_x,(plane.y-1.194)*1.295);
    float s=-abs(hit.x);
    float k=hit.w*.055;
    float strain=clamp(hit.z,0.,1.);
    float length_now=phase*(.12+1.01*strain);
    vec2 a=vec2(s,-.045);
    vec2 b=vec2(s+.043+k,.102-k*.42);
    vec2 c=vec2(s+.210-k,.198+k);
    vec2 d=vec2(s+.465+k,.224-k);
    vec2 e=vec2(s+.84,.331+k);
    // Primary seam climbs out of the sill then runs across the glass.
    vec2 lines=split_line(p,a,b,vec2(-.017,-.007),.21,length_now/.15,.0022,px);
    lines=max(lines,split_line(p,b,c,vec2(.027,.011),.61,(length_now-.15)/.19,.00185,px));
    lines=max(lines,split_line(p,c,d,vec2(-.014,.016),.37,(length_now-.34)/.26,.00168,px));
    lines=max(lines,split_line(p,d,e,vec2(-.047,.012),.84,(length_now-.60)/.42,.00121,px));
    if(strain>.25) {
        vec2 f=vec2(s+.012-k,.287+k);
        lines=max(lines,split_line(p,b,f,vec2(.009,-.017),.73,(length_now-.17)/.32,.00102,px));
        lines=max(lines,split_line(p,f,vec2(s+.113,.48-k),vec2(.016,.006),.26,(length_now-.49)/.35,.00073,px));
        lines=max(lines,split_line(p,c,vec2(s+.38+k,.104),vec2(-.018,.006),.87,(length_now-.38)/.35,.00089,px));
    }
    if(strain>.49) {
        // A second load path comes from the nearest A pillar and branches up.
        vec2 j=vec2(-.468,.337-k);
        lines=max(lines,split_line(p,vec2(-.68,.243+k),j,vec2(-.012,.025),.36,(length_now-.26)/.25,.00190,px));
        lines=max(lines,split_line(p,j,vec2(-.29,.51+k),vec2(.004,.033),.42,(length_now-.51)/.36,.00116,px));
        lines=max(lines,split_line(p,j,vec2(-.245,.32+k),vec2(.011,-.022),.05,(length_now-.52)/.40,.00086,px));
    }
    if(strain>.72) {
        // Intersecting short branches radiate from the edge seam only.
        if (p.y<.24 && abs(p.x-s)<.31) {
            vec2 fork=vec2(s+.139-k,.089);
            lines=max(lines,split_line(p,vec2(s+.012,-.024),fork,vec2(.014,-.018),.72,(length_now-.12)/.214,.00097,px));
            lines=max(lines,split_line(p,fork,vec2(s+.274,.061+k),vec2(.018,-.015),.85,(length_now-.32)/.16,.00057,px));
            lines=max(lines,split_line(p,fork,c,vec2(.013,-.012),.36,(length_now-.31)/.133,.00064,px));
            lines=max(lines,split_line(p,b,vec2(s-.126,.183),vec2(-.009,.004),.45,(length_now-.15)/.19,.00089,px));
            lines=max(lines,split_line(p,vec2(s-.102,-.017),b,vec2(.005,.017),.28,(length_now-.14)/.19,.00082,px));
        }
        vec2 g=vec2(.35+k,.082);
        lines=max(lines,split_line(p,vec2(.43,-.028),g,vec2(.008,-.012),.19,(length_now-.35)/.2,.0014,px));
        lines=max(lines,split_line(p,g,vec2(.11,.224-k),vec2(-.009,.030),.28,(length_now-.55)/.36,.00126,px));
        lines=max(lines,split_line(p,g,vec2(.51,.165),vec2(.022,.010),.31,(length_now-.58)/.44,.00076,px));
    }
    return lines;
}

// Direct contact bends a short crease with staggered branches; no hole.
vec2 contact_damage(vec2 delta,vec4 hit,float phase,float px) {
    vec2 p=mat2(vec2(cos(hit.w),sin(hit.w)),vec2(-sin(hit.w),cos(hit.w)))*delta;
    float reach=phase*(.05+.68*hit.z);
    vec2 left=vec2(-.125,-.025);
    vec2 right=vec2(.098,.077);
    vec2 line=split_line(p,vec2(0.),left,vec2(.006,-.013),.25,reach/.13,.0019,px);
    line=max(line,split_line(p,vec2(0.),right,vec2(.008,.002),.54,reach/.13,.002,px));
    line=max(line,split_line(p,left,vec2(-.47,-.23),vec2(.045,-.014),.61,(reach-.13)/.37,.0014,px));
    line=max(line,split_line(p,right,vec2(.41,.19),vec2(-.032,.04),.13,(reach-.13)/.34,.00135,px));
    line=max(line,split_line(p,right,vec2(.21,-.19),vec2(-.017,.030),.86,(reach-.15)/.40,.0009,px));
    line=max(line,split_line(p,left,vec2(-.19,.25),vec2(.027,.008),.91,(reach-.18)/.44,.001,px));
    return line;
}

// Heights interpolated between unequal, tilted chips. The one-dimensional
// profile remains connected to the weather strip at every scale.
float chip_height(float u, float seed) {
    float a=textureLod(grain,vec2(u*.18,seed),0.).r;
    float b=textureLod(grain,vec2(u*.66,seed+.23),0.).b;
    float c=textureLod(grain,vec2(u*1.52,seed+.48),0.).g;
    return .49*a+.36*b+.15*c;
}

void fragment() {
    vec3 n=normalize(world_n);
    vec3 v=normalize((INV_VIEW_MATRIX*vec4(VIEW,0.)).xyz);
    float ndv=dot(n,v);
    float outside=step(0.,ndv);
    float fresnel=reflectance(clamp(abs(ndv),0.,1.));
    int panel = axial>.50 ? (local.z<0.?0:1) : ((local.x<0.?2:3)+(local.z>.52?2:0));
    vec2 plane = vec2(panel<2?local.x:local.z,local.y);
    float aspect = panel==0 ? 1.295 : (panel==1 ? 1.25 : 1.019);
    vec2 uv=plane*vec2(1.,aspect);
    float rim=max(0.,seal_distance(panel,plane));
    float edge=1.-smoothstep(.004,.024,rim);
    float seal=1.-smoothstep(.0016,.0048,rim);
    float top=panel==0 ? smoothstep(1.493,1.593,local.y) : .19*smoothstep(1.43,1.55,local.y);
    vec3 dust=texture(grain,uv*vec2(1.7,.32)).rgb;
    vec3 fleck=texture(grain,uv*vec2(4.2,5.7)).rgb;
    float frost=climate.x;
    float film=climate.y;
    float drops=0.;
    float hair=0.;
    float rime=0.;
    if(morning_ice>0.) {
        // Frost clings to the cold gasket. Use the same glass coordinates as the wipers.
        vec2 crystals=texture(grain,uv*vec2(.24,.32)).rg;
        float reach=.015+.057*crystals.r+.022*dust.g+.014*fleck.b;
        rime=(1.-smoothstep(.004,reach,rim))*(.32+.34*crystals.g+.21*fleck.r);
    }
    if(panel==0) {
        float arm_x=abs(local.x)-.012;
        vec2 arm=vec2(arm_x,(local.y-1.206)*1.292);
        float arc=length(arm);
        float angle=atan(max(.001,arm.y),max(.001,arm.x));
        float swept=1.-smoothstep(climate.z*1.53-.02,climate.z*1.53+.035,angle);
        swept*=1.-smoothstep(.48,.545,arc);
        swept=max(swept,smoothstep(.86,1.,climate.z)*.91);
        frost*=1.-.94*swept;
        film*=1.-.96*swept;
        drops=climate.w*smoothstep(.64,.94,fleck.g)*(1.-swept);
        // Faint interrupted arcs where dust has scuffed the glass under the blades.
        vec2 grooves=texture(grain,vec2(arc*6.2,angle*.043)).rg;
        if(morning_ice>0.) {
            float ridge=arc+.006*(grooves.g-.5)+.003*(fleck.b-.5);
            float uncleared=smoothstep(.486,.497,ridge);
            rime=rime*mix(.08,1.,uncleared)+uncleared*(1.-smoothstep(.498,.517,ridge))*(.07+.15*grooves.r);
            frost*=mix(.12,1.,uncleared);
        }
        hair=smoothstep(.80,.98,grooves.r)*smoothstep(.26,.65,grooves.g)
            *smoothstep(.10,.24,arc)*(1.-smoothstep(.418,.455,arc));
    }
    float veil=frost*(.21+.26*top+.34*dust.r+.46*edge)+film*(.045+.14*dust.g+.19*edge);
    float speck=smoothstep(.83,.99,fleck.r)*(.016+.051*edge+.064*film);
    vec3 base=mix(vec3(.026,.054,.056),vec3(.014,.032,.048),top);
    base=mix(base,vec3(.008,.025,.023),edge);
    float fissure=0.;
    float dark=0.;
    float glint=0.;
    float haze=0.;
    vec2 tilt=vec2(0.);
    float px=clamp(max(length(dFdx(uv)),length(dFdy(uv))),.0002,.006);
    vec4 hit=panes[panel];
    if(hit.z>0.) {
        float phase=(fracture_mask & (1<<panel))!=0 ? fracture_phase : 1.;
        vec2 d=(plane-hit.xy)*vec2(1.,aspect);
        float range_to_hit=length(d);
        float size=.22+.87*hit.z;
        float radius=range_to_hit/size;
        float wave=1.-smoothstep(phase*2.-.040,phase*2.+.004,radius+.025*(dust.g-.5));
        if(panel!=0 && hit.z>.57) {
            // A blow removes the centre first. All surviving slivers are bounded
            // by a continuous chipped edge growing out from the rubber seal.
            float strength=smoothstep(.57,.92,hit.z);
            float advance=smoothstep(.09,.93,phase);
            float spread=advance*mix(.20,1.25,strength);
            float sill=panel==1 ? 1.253 : (panel<4?1.146:1.13);
            float bottom=1.-smoothstep(.028,.075,plane.y-sill);
            float seed=float(panel)*.087+hit.w;
            float pane_top=panel==1 ? 1.506 : 1.579;
            float vertical=min(plane.y-sill,pane_top-plane.y);
            float chip=mix(chip_height(plane.x,seed),chip_height(plane.y,seed+.19),
                           smoothstep(.003,.018,vertical-rim));
            float tooth=.001+.015*chip*chip+bottom*(.003+.056*chip*chip);
            float splinter=chip_height(plane.y+.35*plane.x,seed+.11);
            float torn_spread=spread*(.91+.2*splinter);
            if(rim>tooth && range_to_hit<torn_spread)discard;
            vec3 cell=granulate(uv*vec2(89.,98.)+vec2(.23,hit.w));
            float split=1.-smoothstep(.015,.083,cell.x);
            float glitter=max(0.,dot(normalize(vec3((cell.yz-.5)*.8,1.)),VIEW));
            glint=wave*(.055+.42*pow(glitter,24.)+.17*cell.y);
            tilt=(cell.yz-.5)*wave*.32;
            fissure=split*wave*.86;
            dark=wave*.22*(1.-cell.y);
            haze=wave*.26;
        } else {
            vec2 cut;
            if(panel==0 && hit.y<1.225)cut=rail_damage(plane,hit,phase,px);
            else cut=contact_damage(d,hit,phase,px);
            fissure=cut.x;
            dark=min(1.,cut.y*1.43);
            glint=.42*cut.x*(.45+fresnel);
            tilt=vec2(.24,-.16)*(cut.x-cut.y);
        }
    }
    float scuff=hair*.027+speck;
    float deposits=clamp(veil+scuff+.36*drops+rime,0.,.75);
    vec3 face=mix(base,vec3(.43,.52,.535),deposits);
    face=mix(face,vec3(.71,.81,.94),rime);
    face=mix(face,vec3(.005,.012,.014),dark);
    face=mix(face,vec3(.52,.68,.72),min(.96,haze+.62*glint+.83*fissure));
    ALBEDO=face;
    float show=mix(.22,1.,outside);
    float gloss=(1.-deposits)*(1.-.58*haze)*(1.-seal*.56);
    // Native GGX reads the current sky, probes and local specular lights.
    SPECULAR=show*(.53+.26*gloss);
    CLEARCOAT=show*.76*gloss;
    CLEARCOAT_ROUGHNESS=.066+veil*.3;
    ROUGHNESS=clamp(.060+.028*dust.g+veil*.72+.24*haze+.27*fissure+scuff,.055,.82);
    vec3 view_n=normalize((VIEW_MATRIX*vec4(n,0.)).xyz);
    NORMAL=normalize(view_n*mix(-1.,1.,outside)+vec3(tilt+(fleck.rg-.5)*(.0009+.065*drops+.012*hair),0.));
    ALPHA=clamp(.033+show*(.098+fresnel*.87+.143*top+.086*edge)+seal*.27
        +deposits+haze+.64*glint+.73*fissure+.82*dark,.04,.975);
}
