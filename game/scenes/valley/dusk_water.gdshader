shader_type spatial;
uniform sampler2D ripple:repeat_enable,filter_linear_mipmap;
uniform vec2 source;
uniform float age=10.;
varying vec3 world;
void vertex(){world=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;}
void fragment(){
	vec2 p=world.xz*.17;
	vec2 n=texture(ripple,p+TIME*.012).xy+texture(ripple,p.yx*2.7-TIME*.023).yx-1.;
	vec2 d=world.xz-source;
	float r=length(d);
	float band=r-age*.71;
	float wave=sin(band*26.)*exp(-band*band*3.)*(1.-smoothstep(1.,6.,age));
	NORMAL_MAP=vec3(.5+n*.12+vec2(d.x,-d.y)/max(r,.01)*wave*.19,1.);
	ALBEDO=vec3(.012,.036,.043)+abs(wave)*.047;
	ROUGHNESS=.32;
	SPECULAR=.29;
}
