shader_type spatial;
uniform sampler2D wear : filter_linear, repeat_disable, hint_default_black;
uniform sampler2D grain : filter_linear_mipmap, repeat_enable;
uniform vec3 origin;
uniform sampler2D abrasion : source_color, filter_linear_mipmap,repeat_disable;
uniform vec4 cuts[4];
uniform vec3 pigment : source_color;
uniform float metal;
uniform float finish;
uniform bool enamel;
varying vec3 pos;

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
    VERTEX -= NORMAL*d*.044;
}
void fragment(){
    vec2 uv = sheet(pos);
    vec2 scar = texture(wear,uv).rg;
    vec2 plane = vec2(pos.x+pos.z,pos.y+.41*pos.z);
    vec3 n = texture(grain,plane*1.83).rgb;
    float dust = (1.-smoothstep(.32,.85,pos.y+n.b*.17))*.32 + .035*n.r;
    vec3 base = pigment*(.94+n.r*.12);
    base = mix(base,vec3(.18,.128,.088),dust);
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
    METALLIC = mix(metal*(1.-dust),.79,strip);
    ROUGHNESS = clamp(finish+(n.g-.5)*.11+dust*.63+scar.r*.61+damage*.25,.14,.95);
    if(enamel){
        CLEARCOAT = .73*(1.-strip)*(1.-dust)*(1.-primer);
        CLEARCOAT_ROUGHNESS = .205 + .10*n.b;
    }
    vec2 slope = vec2(dFdx(scar.g),dFdy(scar.g))/max(vec2(length(dFdx(pos)),length(dFdy(pos))),vec2(.0001));
    vec2 ripple = (n.rg-.5)*.046 + (grit-.5)*strip*.35;
    NORMAL = normalize(NORMAL+vec3(ripple+clamp(slope*.042,vec2(-.55),vec2(.55)),0.));
}
