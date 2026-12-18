shader_type spatial;
render_mode cull_disabled;
uniform sampler2D leaf : source_color,repeat_enable,filter_linear_mipmap;
varying vec2 veins;
void vertex(){
	vec3 p=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
	veins=vec2(VERTEX.x+VERTEX.z,VERTEX.y)*4.;
	float wind=sin(p.x+p.z+TIME*1.38)+.27*cos(p.z*2.7+TIME*3.1);
	VERTEX.x+=.021*wind*VERTEX.y*VERTEX.y;
}
void fragment(){
	float tissue=textureGrad(leaf,.008+.484*fract(veins),.484*dFdx(veins),.484*dFdy(veins)).g;
	ALBEDO=COLOR.rgb*(.66+1.9*tissue);
	if(!FRONT_FACING) NORMAL=-NORMAL;
	BACKLIGHT=ALBEDO*.33;
	ROUGHNESS=.79;
}
