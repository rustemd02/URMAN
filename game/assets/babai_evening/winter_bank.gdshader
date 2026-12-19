shader_type spatial;
render_mode cull_disabled;
uniform sampler2D atlas:source_color,filter_linear_mipmap;
uniform sampler2D crystals:hint_normal,repeat_enable,filter_linear_mipmap;
varying vec3 world_p;
void vertex(){
	world_p=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
}
vec3 crust(vec2 at, vec2 tile){
	vec2 p=.01+.48*abs(fract(at*.5)*2.-1.);
	return textureGrad(atlas,p+tile,.48*dFdx(at),.48*dFdy(at)).rgb;
}
void fragment(){
	if(!FRONT_FACING) NORMAL=-NORMAL;
	vec2 p=world_p.xz+world_p.y*vec2(.41,.19);
	vec3 veins=crust(p*.73,vec2(0.));
	float slope=1.-abs((mat3(INV_VIEW_MATRIX)*NORMAL).y);
	vec3 crumb=crust(p*.38,vec2(.5,0.));
	veins=mix(veins,crumb,.24+smoothstep(.02,.42,slope)*.62);
	vec3 ice=crust(p.yx*.68+veins.r*.042,vec2(.5));
	float grit=texture(crystals,p*1.72).g-.5;
	float relief=(veins.g-.66)*.42+(ice.g-.7)*.34+grit*.17;
	ALBEDO=vec3(.76,.77,.79)*clamp(.96+relief*1.46-.31*slope,.49,1.22);
	vec3 a=dFdx(vec3(world_p.x,world_p.y+relief*.009,world_p.z));
	vec3 b=dFdy(vec3(world_p.x,world_p.y+relief*.009,world_p.z));
	vec3 facet=mat3(VIEW_MATRIX)*normalize(cross(a,b));
	NORMAL=normalize(NORMAL+.32*facet*sign(dot(facet,NORMAL)));
	ROUGHNESS=clamp(.76-.56*relief-.22*slope,.4,.92);
	SPECULAR=.46;
	BACKLIGHT=vec3(.082,.106,.137)*(1.-slope);
}
