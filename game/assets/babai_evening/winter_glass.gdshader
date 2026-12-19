shader_type spatial;
render_mode cull_disabled,depth_draw_never;
uniform sampler2D frost:source_color,filter_linear_mipmap,repeat_disable;
varying float seed;
void vertex(){
	seed=fract(dot(MODEL_MATRIX[3].xz,vec2(.251,.729)));
}
void fragment(){
	vec2 uv=UV;
	uv.x=mix(uv.x,1.-uv.x,step(.5,seed));
	float ice=texture(frost,vec2(.004,.504)+uv*.492).g;
	float edge=min(min(uv.x,1.-uv.x),min(uv.y,1.-uv.y));
	float rim=1.-smoothstep(.0,.055+.09*seed,edge);
	float feather=clamp(sqrt(ice)*(.86+.24*seed)+rim*.12,0.,1.);
	float fresnel=pow(1.-abs(dot(NORMAL,VIEW)),3.);
	ALBEDO=mix(vec3(.18,.235,.29),vec3(.62,.71,.76),feather);
	ALPHA=clamp(.105+.2*fresnel+.55*feather,.1,.76);
	ROUGHNESS=.12+.59*feather;
	SPECULAR=.57;
}
