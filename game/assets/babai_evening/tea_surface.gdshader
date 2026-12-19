shader_type spatial;
render_mode cull_disabled;
uniform sampler2D porcelain : source_color, filter_linear_mipmap;
uniform vec3 up=vec3(0.,1.,0.);
uniform float level=.0265;
varying vec3 q;
void vertex(){
	vec3 x=normalize(cross(up,vec3(0.,0.,1.)));
	vec3 z=cross(x,up);
	q=up*level+x*VERTEX.x+z*VERTEX.z;
	VERTEX=q;
	NORMAL=up;
}
void fragment(){
	float y=q.y+.0465;
	float r=y<.02?mix(0.,.032,(y-.018)/.002):y<.031?mix(.032,.043,(y-.02)/.011):y<.052?mix(.043,.049,(y-.031)/.021):mix(.049,.051,(y-.052)/.034);
	float edge=r-length(q.xz);
	if(edge<0. || y>.086) discard;
	vec3 tea=texture(porcelain,vec2(.75,.25)+q.xz*4.74).rgb;
	float rim=1.-smoothstep(0.,.002,edge);
	ALBEDO=tea*.62;
	ROUGHNESS=.12;
	SPECULAR=.54;
	vec3 radial=normalize((VIEW_MATRIX*MODEL_MATRIX*vec4(q.x,0.,q.z,0.)).xyz+vec3(.000001));
	NORMAL=normalize(NORMAL-rim*.45*radial);
}
