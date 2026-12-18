shader_type spatial;
render_mode cull_disabled;
uniform sampler2D atlas:source_color,filter_linear_mipmap;
uniform sampler2D crystals:hint_normal,repeat_enable,filter_linear_mipmap;
varying vec3 world_p;
void vertex(){
	world_p=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
}
vec3 crust(vec2 at){
	vec2 p=.01+.48*abs(fract(at*.5)*2.-1.);
	return textureGrad(atlas,p,.48*dFdx(at),.48*dFdy(at)).rgb;
}
void fragment(){
	if(!FRONT_FACING) NORMAL=-NORMAL;
	vec2 p=world_p.xz+world_p.y*vec2(.41,.19);
	vec3 veins=crust(p*.73);
	vec3 ice=crust(p.yx*.193+veins.r*.042);
	float grit=texture(crystals,p*1.72).g-.5;
	float relief=(veins.g-.66)*.42+(ice.g-.7)*.34+grit*.17;
	ALBEDO=vec3(.69,.73,.77)*clamp(1.+relief,.58,1.21);
	vec3 a=dFdx(vec3(world_p.x,world_p.y+relief*.009,world_p.z));
	vec3 b=dFdy(vec3(world_p.x,world_p.y+relief*.009,world_p.z));
	vec3 facet=mat3(VIEW_MATRIX)*normalize(cross(a,b));
	NORMAL=normalize(NORMAL+.32*facet*sign(dot(facet,NORMAL)));
	ROUGHNESS=clamp(.83-.31*relief,.54,.91);
	SPECULAR=.36;
}
