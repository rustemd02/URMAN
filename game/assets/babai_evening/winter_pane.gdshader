shader_type spatial;
render_mode cull_disabled,depth_draw_never;
uniform sampler2D pane : source_color,filter_linear_mipmap_anisotropic;
void fragment(){
 vec3 ice=texture(pane,.007+.486*UV).rgb;
 float frost=smoothstep(.011,.29,ice.g);
 ALBEDO=mix(vec3(.11,.18,.26),vec3(.62,.74,.85),frost);
 EMISSION=vec3(.038,.076,.135)*frost;
 ROUGHNESS=.22+.48*frost;
 ALPHA=.12+.74*frost;
}
