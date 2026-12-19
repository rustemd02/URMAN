shader_type spatial;
render_mode cull_disabled;
uniform bool winter;
uniform sampler2D packed_ice:source_color,filter_linear_mipmap;
uniform sampler2D earth : source_color, filter_linear_mipmap,repeat_enable;
void fragment(){
	vec2 p = vec2(UV.x,fract(UV.y))*.474+.013;
	vec3 soil = texture(earth,winter ? p+vec2(.5,0.) : p).rgb;
	float edge=abs(UV.x*2.-1.);
	float wear = smoothstep(.54,.98,edge+.28*(soil.r-.24));
	float ends = smoothstep(0.,.29,UV.y)*smoothstep(0.,.32,3.8-UV.y);
	ALBEDO = mix(soil*vec3(.69,.66,.58),vec3(.075,.118,.049),wear);
	if(winter){
		ALBEDO=mix(soil,texture(packed_ice,p+vec2(0.,.5)).rgb,.28)*vec3(.69,.73,.77);
		ROUGHNESS=.75+.2*soil.g;
	}
	ALPHA = (1.-wear)*ends*.91;
	if(!winter) ROUGHNESS=.94;
}
