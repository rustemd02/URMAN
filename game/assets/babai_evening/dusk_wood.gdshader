shader_type spatial;
uniform sampler2D planks:source_color,repeat_enable,filter_linear_mipmap_anisotropic;
varying vec2 grain;
varying vec3 across;
void vertex(){
	vec3 p=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
	vec3 n=abs(MODEL_NORMAL_MATRIX*NORMAL);
	bool end=n.y>max(n.x,n.z);
	bool side=n.x>n.z;
	grain=(end?p.xz:(side?p.zy:p.xy))*vec2(.79,.68);
	across=mat3(VIEW_MATRIX)*(side&&!end?vec3(0.,0.,1.):vec3(1.,0.,0.));
}
vec3 cut_wood(vec2 uv, float offset){
	return textureGrad(planks,vec2(offset,0.)+.008+.484*fract(uv),.484*dFdx(uv),.484*dFdy(uv)).rgb;
}
void fragment(){
	vec3 timber=cut_wood(grain,0.);
	float fibre=cut_wood(grain*vec2(2.36,1.13),.5).g;
	float wear=smoothstep(.04,.17,timber.r-timber.g+.45*(.29-timber.g));
	float value=clamp(1.+2.45*(timber.g-.32)+.86*(fibre-.32),.43,1.55);
	ALBEDO=mix(COLOR.rgb*value,timber*vec3(.78,.60,.44),.43*wear);
	NORMAL=normalize(NORMAL+.43*across*(timber.g-fibre));
	ROUGHNESS=clamp(.71+.14*wear-.21*(value-1.),.4,.91);
}
