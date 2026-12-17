shader_type spatial;
render_mode cull_disabled;
uniform sampler2D distance_map : filter_linear, repeat_disable;
uniform sampler2D grass : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D soil : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D stone : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform float span;
uniform bool dusk=false;
varying vec3 world;
float hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx)*vec3(.1031,.1030,.0973));
	q += dot(q,q.yzx+33.33);
	return fract((q.x+q.y)*q.z);
}
float noise(vec2 p) {
	vec2 i=floor(p),f=fract(p);
	f=f*f*(3.-2.*f);
	return mix(mix(hash(i),hash(i+vec2(1,0)),f.x),mix(hash(i+vec2(0,1)),hash(i+1.),f.x),f.y);
}
void vertex() { world=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz; }
void fragment(){
	vec2 p=world.xz;
	vec2 uv=(p+span*.5+.25)/(span+.5);
	vec2 field=texture(distance_map,uv).rg;
	if (span < 0.) field = UV;
	float d=field.x;
	float patch=noise(p*.24);
	float fine=noise(p*3.);
	float macro=noise(p*.031);
	float border=d+.22*(fine-.5)+.28*(patch-.5);
	float road=1.-smoothstep(-.06,.08,border);
	float path=1.-smoothstep(-.1,.42,field.y+.38*(fine-.5));
	float bank=1.-smoothstep(.2,1.65,border+.84*patch-.4*fine);
	float grit=texture(stone,p*.8).g;
	vec3 grass_tex=texture(grass,p*.18).rgb;
	vec3 dirt_tex=texture(soil,p*.36).rgb;
	vec3 meadow=mix(vec3(.092,.151,.039),vec3(.355,.325,.094),macro*.83+.15*patch);
	meadow*=.48+grass_tex.g*1.35+fine*.21+patch*.25;
	vec3 gravel=vec3(.32,.238,.155)*(.23+dirt_tex.r*2.35+grit*.61+fine*.3);
	vec3 ground=mix(meadow,gravel,max(max(bank,path),1.-smoothstep(-1.92,-1.28,world.y+patch*.35)));
	float agg=texture(stone,p*1.92).r;
	float seam=smoothstep(.15,.43,noise(p*.49+fine*.04));
	float tar=.073+agg*.14+grit*.08+.018*patch+.023*macro-.018*seam;
	float tyre=1.-smoothstep(.12,.48,abs(abs(d+1.65)-.78));
	tar*=1.-.085*tyre;
	tar+=.028*smoothstep(-.46,0.,border);
	ALBEDO=mix(ground,vec3(.95,.978,1.)*tar,road);
	ROUGHNESS=mix(.96,.76+.14*grit-.094*tyre,road);
	SPECULAR=.26;
	float relief=(agg+grit*.45)*.006*road+(grass_tex.g+dirt_tex.r*.4)*.026*(1.-road);
	if(dusk){
		float chips=texture(stone,p*4.3).g;
		float sand=texture(soil,p*2.7).r;
		float rough_patch=noise(p*.84)+.34*noise(p*3.2)+.18*noise(p*13.);
		float damp=smoothstep(.86,1.04,rough_patch+.14*tyre)*road;
		vec3 aggregate=mix(vec3(.069,.058,.052),vec3(.243,.196,.146),sand+.56*chips);
		ALBEDO=mix(ALBEDO,aggregate,road*.72)*(.76+.98*chips+.61*sand);
		ALBEDO*=1.-.45*damp;
		ROUGHNESS=mix(.88-.3*chips,.19,damp);
		SPECULAR=.48;
		relief=(relief+.004*chips+.005*sand)*mix(1.,.12,damp);
	}
	vec3 r1=cross(dFdy(VERTEX),NORMAL),r2=cross(NORMAL,dFdx(VERTEX));
	float det=dot(dFdx(VERTEX),r1);
	NORMAL=normalize(max(abs(det),.000001)*NORMAL-sign(det)*(dFdx(relief)*r1+dFdy(relief)*r2));
}
