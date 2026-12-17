shader_type spatial;
render_mode cull_disabled;
uniform sampler2D bark_tile:source_color,repeat_enable,filter_linear_mipmap;
uniform sampler2D shoot:source_color,repeat_enable,filter_linear_mipmap;
uniform sampler2D needles:source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D detail:hint_normal,filter_linear_mipmap;
void vertex(){
	vec3 p=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
	float sway=sin(TIME*1.1+p.z*.29+p.y*.41)+.31*sin(TIME*2.7+p.x);
	VERTEX.x+=sway*.002*VERTEX.y;
}
void fragment(){
	vec3 source=texture(needles,UV).rgb;
	float light=dot(source,vec3(.27,.62,.11));
	float bark=smoothstep(.005,.04,source.r-source.g);
	vec3 green=mix(vec3(.015,.028,.017),vec3(.112,.182,.056),smoothstep(.015,.38,light));
	ALBEDO=mix(green*(.67+texture(shoot,UV*16.).g),source*(.45+texture(bark_tile,UV*6.).r*2.),bark);
	ROUGHNESS=.88;
	NORMAL_MAP=texture(detail,UV).rgb;
	NORMAL_MAP_DEPTH=.75;
}
