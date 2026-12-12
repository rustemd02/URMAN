shader_type spatial;
#include "crush.gdshaderinc"
uniform sampler2D baked : source_color, filter_linear_mipmap,repeat_enable;
uniform vec3 origin;
uniform vec3 tint : source_color;
uniform float metal;
uniform float finish;
void vertex(){warp_metal(VERTEX,NORMAL,origin);}
void fragment(){
    ALBEDO=texture(baked,UV).rgb*tint;
    METALLIC=metal;
    ROUGHNESS=finish;
}
