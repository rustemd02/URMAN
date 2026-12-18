shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled;
varying float phase;
void vertex(){
	vec4 centre=MODELVIEW_MATRIX[3];
	phase=MODEL_MATRIX[3].z*2.7;
	MODELVIEW_MATRIX=mat4(vec4(1.,0.,0.,0.),vec4(0.,1.,0.,0.),vec4(0.,0.,1.,0.),centre);
	VERTEX.z+=.054;
}
void fragment(){
	vec2 p=UV-.5;
	float r=length(p);
	float core=exp(-dot(p*vec2(11.,8.),p*vec2(11.,8.)));
	float glow=exp(-10.*r)*(1.-smoothstep(.31,.5,r));
	float heat=.96+.04*sin(8.7*TIME+phase)+.026*sin(14.1*TIME+phase);
	ALBEDO=(vec3(1.,.44,.095)*core*1.72+vec3(1.,.34,.08)*glow*.42)*heat;
	ALPHA=1.;
}
