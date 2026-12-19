shader_type spatial;
render_mode cull_disabled,depth_draw_never;
uniform sampler2D fabric:source_color,filter_linear_mipmap;
void fragment(){
	vec2 sheet=UV*vec2(2.,.4);
	vec2 at=.508+.484*abs(fract(sheet*.5)*2.-1.);
	float thread=textureGrad(fabric,at,.484*dFdx(sheet),.484*dFdy(sheet)).g;
	if(!FRONT_FACING) NORMAL=-NORMAL;
	ALBEDO=vec3(.81,.75,.66);
	ALPHA=smoothstep(.018,.58,thread);
	ROUGHNESS=.93;
	BACKLIGHT=vec3(.26,.205,.135);
}
