shader_type spatial;
render_mode cull_disabled;
uniform sampler2D cloth : source_color,filter_linear_mipmap_anisotropic;
uniform vec2 tile;
uniform vec2 repeat_uv;
uniform float shine;
void fragment(){
 vec2 uv=UV*repeat_uv;
 ALBEDO=textureGrad(cloth,tile+.004+.492*fract(uv),.492*dFdx(uv),.492*dFdy(uv)).rgb*COLOR.rgb;
 ROUGHNESS=shine;
}
