shader_type spatial;
render_mode depth_draw_never;
varying vec3 offset;
uniform sampler2D bark:source_color,filter_linear_mipmap_anisotropic;
uniform vec2 origin;
varying vec3 p;
varying vec3 n;
void vertex(){
	p=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
	offset=p-MODEL_MATRIX[3].xyz;
	n=MODEL_NORMAL_MATRIX*NORMAL;
}
vec3 scan(vec2 uv){
	vec2 st=origin+.007+.486*abs(fract(.5*uv)*2.-1.);
	return textureGrad(bark,st,.486*dFdx(uv),.486*dFdy(uv)).rgb;
}
void fragment(){
	float weight=(1.-smoothstep(.24,.56,length(offset.xz)))*(1.-smoothstep(2.,4.5,offset.y))*(1.-smoothstep(12.,23.,length(VERTEX)));
	if(weight<.01) discard;
	ALPHA=.62*weight;
	vec2 v=p.xy*vec2(1.43,.97);
	vec3 grain=mix(scan(v),scan(vec2(p.z*1.43,v.y)),smoothstep(.41,.78,abs(n.x)));
	float crest=smoothstep(.35,.91,n.y+.18*grain.g);
	ALBEDO=mix(grain*.91,vec3(.69,.75,.83),crest*.92);
	ROUGHNESS=.88-crest*.14;
	AO=.66+.34*smoothstep(.02,.45,grain.g);
}
