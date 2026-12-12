shader_type spatial;
render_mode cull_disabled;
uniform sampler2D field : filter_linear,repeat_disable;
uniform sampler2D fresh : source_color,filter_linear_mipmap,repeat_enable;
uniform sampler2D pack : source_color,filter_linear_mipmap,repeat_enable;
uniform sampler2D detail : filter_linear_mipmap,repeat_enable;
uniform sampler2D grit : filter_linear_mipmap,repeat_enable;
uniform bool simple;
uniform vec4 vehicle;
float shadow_vehicle(vec2 p){
	float d=length(max(abs(p)-vec2(.55,1.51),vec2(0.)));
	return 1.-smoothstep(.0,.84,d);
}
varying vec3 wp;
void vertex(){ wp=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz; }
void fragment(){
	vec2 p=wp.xz;
	vec2 d=texture(field,(p+800.5)/1601.).rg;
	vec3 large=texture(grit,p*.031).rgb;
	vec3 fine=texture(grit,p*.71).rgb;
	float grains=texture(detail,p*.23).r;
	float a=texture(fresh,p*.089).r;
	float b=texture(pack,p*.114).r;
	float drift=large.g-.5;
	float edge=d.x+(a-.6)*.52+drift*.29+(fine.r-.5)*.49;
	float shoulder=smoothstep(-.27,.39,edge);
	float path=1.-smoothstep(-.2,.65,d.y+.52*(fine.g-.5));
	float lane=abs(abs(d.x+1.62+drift*.44+sin(.26*p.x+.32*p.y)*.055)-.77);
	float rut=(1.-smoothstep(.064,.39,lane+.16*(fine.r-.43)));
	float tarmac=smoothstep(.22,.74,.38*large.r+.38*fine.r+.48*rut+.19*drift);
	float crust=texture(pack,p*.62).r;
	float plough=(1.-smoothstep(.0,.32,abs(d.x+.1)))*.1;
	float wear=clamp(.17+.37*crust+.30*b+.1*grains-.12*rut,0.,1.);
	vec3 ground=vec3(.76,.84,.96)*(.60+.39*a+.07*grains+.05*drift+.08*(fine.g-.5));
	vec3 road=mix(vec3(.055,.058,.068),vec3(.54,.565,.61),wear);
	road=mix(road,vec3(.084,.082,.088)+.075*fine.g,.77*tarmac);
	road*=.72+.38*fine.b+.25*large.g;
	road+=smoothstep(.14,.28,lane)*(1.-smoothstep(.28,.39,lane))*.045;
	ground*=1.-path*(.20+.17*crust+.09*drift);
	ALBEDO=mix(road,ground,shoulder)+plough;
	float shore=length((p-vec2(206.,65.))/vec2(62.,67.))+.038*sin(.174*p.x)+.035*sin(.117*p.y);
	float ice=1.-smoothstep(.81,.985,shore+grains*.045);
	ALBEDO=mix(ALBEDO,vec3(.23,.36,.46)*(.8+a*.6)+smoothstep(.64,.77,b)*.25,ice);
	// Broken reflections across icy wheel tracks and the salted shop apron.
	float wet=1.-smoothstep(9.,14.,length((p-vec2(45.,-10.))*vec2(.65,1.)));
	float glaze=clamp(.19+.76*wet+.25*rut,0.,1.)*(1.-shoulder);
	ALBEDO*=1.-glaze*.46;
	ROUGHNESS=mix(mix(.62+.26*shoulder,.14+.23*fine.b,glaze),.24,ice);
	vec3 incident=normalize(wp-CAMERA_POSITION_WORLD);
	vec3 ray=reflect(incident,vec3(0.,1.,0.));
	float travel=clamp((-18.12-wp.z)/min(-.02,ray.z),0.,30.);
	vec3 hit=wp+ray*travel;
	float x=hit.x-45.+(fine.y-.5)*.8+(large.x-.5)*.65;
	float y=hit.y-8.14+(fine.x-.5)*.8;
	float pane=(1.-smoothstep(3.83,4.52,abs(x)))*(1.-smoothstep(1.05,1.75,abs(y-1.42)));
	float box=(1.-smoothstep(1.88,2.52,abs(x)))*(1.-smoothstep(.42,.86,abs(y-3.32)));
	float refl=wet*glaze*(1.-smoothstep(-.58,-.06,ray.z))*smoothstep(-18.1,-16.3,wp.z);
	float broken=smoothstep(.15,.83,fine.r*.61+large.r*.39);
	EMISSION=refl*(.12+broken*.64)*(vec3(.69,.31,.095)*pane+vec3(.47,.38,.21)*box);
	vec2 rel=p-vehicle.xy;
	vec2 offset=vec2(dot(rel,vec2(vehicle.z,-vehicle.w)),dot(rel,vec2(vehicle.w,vehicle.z)));
	float occlusion=shadow_vehicle(offset);
	occlusion=max(occlusion,shadow_vehicle(p-vec2(52.55,-12.)));
	occlusion=max(occlusion,shadow_vehicle(p-vec2(-10.,25.)));
	occlusion=max(occlusion,shadow_vehicle(p-vec2(82.,-227.)));
	occlusion=max(occlusion,shadow_vehicle((p-vec2(127.,-316.)).yx));
	float contact=1.-occlusion*.87;
	ALBEDO*=contact;
	EMISSION*=contact;
	SPECULAR=(.27+.24*glaze)*contact;
	if(!simple){
		vec2 m=texture(detail,p*.91).xy-.5;
		m+=.45*(texture(detail,p*.17).xy-.5);
		NORMAL=normalize(NORMAL+mat3(VIEW_MATRIX)*vec3(m.x,0.,m.y)*.27);
	}
}
