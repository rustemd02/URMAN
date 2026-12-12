shader_type spatial;
#include "crush.gdshaderinc"
#include "mounts.gdshaderinc"
uniform sampler2D lettering : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
void vertex() {
    float face = sign(VERTEX.z);
    UV = vec2(.5+face*VERTEX.x/.520, .5-(VERTEX.y-(face>0.?.707:.537))/.112);
    bumper_mount(VERTEX,NORMAL,true);
}
void fragment() {
    ALBEDO = texture(lettering,UV).rgb;
    METALLIC = .095;
    ROUGHNESS = .38;
    CLEARCOAT = .25;
    CLEARCOAT_ROUGHNESS = .23;
}
