shader_type spatial;
render_mode cull_disabled;
uniform bool winter;
uniform sampler2D earth : source_color, filter_linear_mipmap,repeat_enable;
void fragment(){
	vec2 p = vec2(UV.x,fract(UV.y))*.474+.013;
	vec3 soil = texture(earth,winter ? UV : p).rgb;
	float edge=abs(UV.x*2.-1.);
	float wear = smoothstep(.54,.98,edge+.28*(soil.r-.24));
	float ends = smoothstep(0.,.29,UV.y)*smoothstep(0.,.32,3.8-UV.y);
	ALBEDO = mix(soil*vec3(.69,.66,.58),vec3(.075,.118,.049),wear);
	if(winter){
		vec2 foot=vec2((UV.x-.5-.134*sign(sin(UV.y*12.566)))*11.,(fract(UV.y*4.)-.5)*4.7);
		float tread=1.-smoothstep(.72,1.12,length(foot));
		ALBEDO=soil*vec3(.58,.65,.71)*(1.-.33*tread);
	}
	ALPHA = (1.-wear)*ends*.91;
	ROUGHNESS=.94;
}
