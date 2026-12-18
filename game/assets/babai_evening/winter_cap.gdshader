shader_type spatial;
uniform sampler2D snow:source_color,filter_linear_mipmap;
uniform sampler2D crystals:hint_normal,repeat_enable,filter_linear_mipmap;
varying vec2 tile;
void vertex(){
	vec3 w=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
	tile=w.xz*.87;
	float depth=textureLod(snow,.01+.48*fract(tile),2.).g;
	float rim=max(abs(UV.x-.5),abs(UV.y-.5))*2.;
	float roll=smoothstep(.78,1.,rim);
	VERTEX.y+=.014*(depth-.51)+.006*sin(w.z*14.)+.003*sin(w.x*28.)-.032*roll;
}
void fragment(){
	vec3 ice=textureGrad(snow,.01+.48*fract(tile),.48*dFdx(tile),.48*dFdy(tile)).rgb;
	ALBEDO=ice*.89;
	NORMAL_MAP=texture(crystals,tile*1.41).rgb;
	NORMAL_MAP_DEPTH=.43;
	ROUGHNESS=.79;
}
