shader_type spatial;
uniform sampler2D grain:source_color,filter_linear_mipmap_anisotropic;
varying vec2 plane;
varying float seed;
void vertex(){
	vec3 p=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
	vec3 n=abs(MODEL_NORMAL_MATRIX*NORMAL);
	plane=n.y>.5?p.xz:(n.z>.5?p.xy:p.zy);
	seed=fract(dot(MODEL_MATRIX[3].xz,vec2(.079,.067)));
}
void fragment(){
	vec2 uv=plane*vec2(2.23,1.77)+seed;
	vec2 at=vec2(.51,.01)+.48*abs(fract(.5*uv)*2.-1.);
	vec3 paint=textureGrad(grain,at,.48*dFdx(uv),.48*dFdy(uv)).rgb;
	ALBEDO=paint*vec3(.72,.74,.72);
	ROUGHNESS=.71;
}
