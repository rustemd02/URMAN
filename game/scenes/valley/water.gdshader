shader_type spatial;
uniform sampler2D ripple : repeat_enable,filter_linear_mipmap;
void fragment(){
	vec2 p=UV*16.;
	vec2 n=texture(ripple,p+TIME*.013).xy+texture(ripple,p.yx*2.7-TIME*.026).yx-1.;
	NORMAL_MAP=vec3(.5+n*.25,1.);
	ALBEDO=vec3(.026,.085,.081);
	ROUGHNESS=.21;
	SPECULAR=.74;
}
