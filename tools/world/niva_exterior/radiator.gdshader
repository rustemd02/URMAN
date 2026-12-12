shader_type spatial;
#include "crush.gdshaderinc"
varying vec3 rest_position;
varying float pressure;
void vertex(){
    rest_position=VERTEX;
    warp_metal(VERTEX,NORMAL,vec3(0.));
    pressure=smoothstep(.052,.275,VERTEX.z-rest_position.z);
}
void fragment(){
    vec2 p=rest_position.xy;
    float kink=pressure*(.0028*sin(p.x*86.+p.y*47.)+.0032*sin(p.x*55.-p.y*31.));
    float louver=.5+.5*cos((p.x+kink)*1060.);
    float tube=smoothstep(.71,.91,cos((p.y+.6*kink)*370.));
    float band=smoothstep(.966,.99,cos(p.x*47.));
    vec3 core=vec3(.023,.026,.025)*(.5+louver*.70);
    core+=vec3(.031,.029,.026)*tube+band*vec3(.041);
    ALBEDO=core*(.41+.84*pressure);
    METALLIC=.61;
    ROUGHNESS=.55;
}
