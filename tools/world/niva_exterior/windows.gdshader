shader_type spatial;
render_mode cull_disabled, blend_mix, depth_draw_never;
uniform sampler2D grain : filter_linear_mipmap,repeat_enable;
uniform vec3 origin;
uniform vec4 crack;
varying vec3 local;
varying vec3 world_n;
void vertex(){
    local = VERTEX+origin;
    world_n = MODEL_NORMAL_MATRIX*NORMAL;
}
void fragment(){
    vec3 n = normalize(world_n);
    vec3 v = normalize((INV_VIEW_MATRIX * vec4(VIEW,0.)).xyz);
    float facing = abs(dot(n,v));
    float edge = pow(1.-facing,3.8);
    vec3 reflected = reflect(-v,n);
    vec2 uv = vec2(local.x+local.z,local.y);
    vec3 dust = texture(grain,uv*vec2(1.7,.32)).rgb;
    float top = smoothstep(1.435,1.595,local.y);
    float grime = (1.-smoothstep(1.13,1.22,local.y+dust.g*.025))*.14;
    float outside = smoothstep(.34,.72,length(CAMERA_POSITION_WORLD-NODE_POSITION_WORLD));
    float sky = smoothstep(-.055,.23,reflected.y);
    ALBEDO = mix(vec3(.029,.073,.080),vec3(.076,.144,.186),sky);
    ALBEDO *= 1.-.55*top;
    ROUGHNESS = .085+dust.b*.036+grime;
    SPECULAR = .83;
    float shards = 0.;
    if (crack.w>0. && distance(local,crack.xyz)<crack.w+.12) {
        vec3 delta = local-crack.xyz;
        vec2 d = vec2(abs(crack.x)>.68 ? delta.z : delta.x,delta.y);
        float radius = length(d);
        float angle = atan(d.y,d.x);
        float rays = 0.;
        for(int i=0;i<11;i++){
            float id = float(i);
            float a = id*.571 + sin(id*13.7)*.18;
            vec2 dir = vec2(cos(a),sin(a));
            float u = dot(dir,d);
            float v = dot(vec2(dir.y,-dir.x),d);
            float zig = sin(u*127.+id)*.0015+sin(u*413.-id)*.00056;
            float line = abs(v+zig+max(u-.045,0.)*sin(id*4.)*.24);
            float reach = crack.w*(.67+.33*sin(id*8.15));
            rays = max(rays,(1.-smoothstep(.00022,.0016,line))*step(0.,u)*(1.-smoothstep(reach*.56,reach,u)));
        }
        float arc = abs(sin(radius*104.+sin(angle*5.)*.46+sin(angle*11.)*.12));
        shards = max(rays,(1.-smoothstep(.013,.118,arc))*(1.-smoothstep(.038,.121,radius))*step(-.4,sin(angle*3.+radius*23.)));
        shards = max(shards,1.-smoothstep(.002,.011,radius));
        ALBEDO = mix(ALBEDO,vec3(.69,.78,.85),shards);
    }
    ALPHA = clamp(shards*.61+.13+outside*(.12+.10*sky+.13*top+.44*edge)+grime,.13,.86);
}
