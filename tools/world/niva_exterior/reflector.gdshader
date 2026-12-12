shader_type spatial;
render_mode cull_disabled;
#include "crush.gdshaderinc"
#include "mounts.gdshaderinc"
varying vec3 rest;
void vertex(){
    rest=VERTEX;
    lamp_mount(VERTEX,NORMAL,vec3(0.),vec3(.623*sign(VERTEX.x),.784,-1.736),1.);
}
void fragment(){
    vec2 delta=vec2(abs(rest.x)-.623,rest.y-.784);
    float r=length(delta);
    float rim=smoothstep(.031,.062,r);
    float bulb=1.-smoothstep(.007,.009,r);
    vec3 cup=mix(vec3(.045,.047,.044),vec3(.25,.234,.193),rim);
    ALBEDO=mix(cup,vec3(.12,.092,.057),bulb);
    METALLIC=.85;
    ROUGHNESS=.23+.17*rim;
}
