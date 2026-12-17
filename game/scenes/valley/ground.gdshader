shader_type spatial;
render_mode cull_disabled;
uniform sampler2D distance_map : filter_linear, repeat_disable;
uniform sampler2D grass : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D soil : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D stone : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D litter : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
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
		// Blend two differently oriented footprints, so repeated leaves and
		// long seams do not form a grid along the lane.
		vec2 q=vec2(.8*p.x-.6*p.y,.6*p.x+.8*p.y)+vec2(.39,.21);
		float phase=smoothstep(.22,.78,noise(p*1.41));
		vec3 sand=mix(texture(soil,p*1.16).rgb,texture(soil,q*.92).rgb,phase);
		vec3 lawn=mix(texture(grass,p*1.48).rgb,texture(grass,q*1.23).rgb,phase);
		vec3 chips=texture(stone,q*1.68).rgb;
		vec3 debris=texture(litter,p*1.84).rgb;
		// Narrow footpath. The distance texture is shared with the wider
		// village roads, but neither tyre marks nor tar enter this material.
		float speck=noise(p*19.);
		float clump=noise(p*1.23);
		float edge=min(d,field.y)+.21*(fine-.5)+.18*(clump-.5)+.11*(speck-.5);
		float earth=1.-smoothstep(-.19,.16,edge);
		float tread=(1.-smoothstep(.03,.17,abs(d+.435+.057*(fine-.5))))*earth;
		float hollows=.57*clump+.29*noise(p*3.2)+.14*speck;
		float damp=smoothstep(.68,.77,hollows+.028*tread)*(1.-smoothstep(-.23,-.04,edge));
		float gravel_mask=smoothstep(.62,.85,.58*fine+.42*speck)*.74;
		float fallen=smoothstep(.57,.84,.69*clump+.31*speck)*smoothstep(-.21,.1,edge);
		vec3 clay=mix(sand,chips,gravel_mask)*(.94+.26*patch);
		clay*=1.-.085*tread-.36*damp;
		vec3 turf=mix(lawn*1.32,debris,fallen);
		ALBEDO=mix(turf,clay,earth);
		ROUGHNESS=mix(.96-.12*earth-.07*tread-.14*gravel_mask,.15,damp);
		SPECULAR=mix(.24,.56,damp);
		relief=mix(turf.g*.021,mix(sand.r*.008,chips.g*.017,gravel_mask)-.003*tread,earth);
		relief*=mix(1.,.07,damp);
	}
	vec3 r1=cross(dFdy(VERTEX),NORMAL),r2=cross(NORMAL,dFdx(VERTEX));
	float det=dot(dFdx(VERTEX),r1);
	NORMAL=normalize(max(abs(det),.000001)*NORMAL-sign(det)*(dFdx(relief)*r1+dFdy(relief)*r2));
}
