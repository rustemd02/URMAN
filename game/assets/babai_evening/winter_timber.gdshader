shader_type spatial;
uniform sampler2D boards:source_color,filter_linear_mipmap_anisotropic;
uniform bool painted;
varying vec2 uv_m;
varying vec3 tangent_view;
varying float up;
void vertex(){
	vec3 p=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
	vec3 n=MODEL_NORMAL_MATRIX*NORMAL;
	up=n.y;
	uv_m=abs(n.x)>.55?p.zy:(abs(n.y)>.55?p.xz:p.xy);
	tangent_view=mat3(VIEW_MATRIX)*(abs(n.x)>.55?vec3(0.,0.,1.):vec3(1.,0.,0.));
}
void fragment(){
	vec2 uv=uv_m*vec2(1.37,.91);
	vec2 at=vec2(painted?.51:.01,.51)+.48*abs(fract(uv*.5)*2.-1.);
	vec3 fibre=textureGrad(boards,at,.48*dFdx(uv),.48*dFdy(uv)).rgb;
	float relief=textureGrad(boards,at+vec2(.0016,0.),.48*dFdx(uv),.48*dFdy(uv)).g-fibre.g;
	ALBEDO=mix(fibre*.83,vec3(.48,.54,.60),smoothstep(.76,.97,up)*.56);
	NORMAL=normalize(NORMAL+tangent_view*clamp(relief*1.8,-.25,.25));
	ROUGHNESS=clamp(.83-fibre.g*.44,.5,.89);
}
