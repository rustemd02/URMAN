shader_type spatial;
render_mode cull_disabled;
uniform sampler2D field : filter_linear,repeat_disable;
uniform sampler2D fresh : source_color,filter_linear_mipmap,repeat_enable;
uniform sampler2D pack : source_color,filter_linear_mipmap,repeat_enable;
uniform sampler2D detail : filter_linear_mipmap,repeat_enable;
uniform sampler2D grit : filter_linear_mipmap,repeat_enable;
uniform sampler2D yard_light : filter_linear_mipmap,repeat_disable;
uniform bool evening;
uniform bool simple;
uniform bool fallback_cars=true;
uniform vec4 vehicle;
float shadow_vehicle(vec2 p){
	float d=length(max(abs(p)-vec2(.55,1.51),vec2(0.)));
	return 1.-smoothstep(.0,.84,d);
}
varying vec3 wp;
// Terrain vertices store map coordinates even inside the translated campaign.
void vertex(){ wp=VERTEX; }
void fragment(){
	vec2 p=wp.xz;
	vec2 d=texture(field,(p+800.5)/1601.).rg;
	vec3 large=texture(grit,p*.031).rgb;
	vec3 fine=texture(grit,p*.71).rgb;
	// Blue is a sparse glint mask in snow_micro_response, not a noise
	// channel. Red is grain, green is the broad variation in compaction.
	float a=texture(fresh,p*.089).r;
	float b=texture(pack,p*.114).r;
	float drift=large.g-.5;
	float crust=(b-.65)*4.7;
	vec2 salt=texture(grit,p*.178+vec2(.22,-.41)).rg-.5;
	float grains=fine.r-.5;
	float edge=d.x+salt.r*.34+drift*.51+grains*.19;
	float shoulder=smoothstep(-.19,.38,edge);
	float path=1.-smoothstep(-.21,.56,d.y+salt.r*.43+.23*(fine.g-.5));
	float apron=1.-smoothstep(8.,13.,length((p-vec2(45.,-10.))*vec2(.63,1.)));
	// Pressed wheel bands and a broken edge of salt beyond each tyre.
	// Keep the shop forecourt open, without rings around every parking bay.
	float wander=.057*sin(.26*p.x+.32*p.y)+.062*(large.r-.5);
	float lane=abs(abs(d.x+1.49+wander)-.76);
	float fragments=.19*salt.r+.093*grains;
	float tracks=(1.-apron)*smoothstep(.04,.56,-edge);
	float rut=(1.-smoothstep(.059,.25,lane+fragments))*tracks;
	float slush=(1.-smoothstep(.033,.16,abs(lane-.25)+fragments))*tracks;
	float verge=1.-smoothstep(.04,.59,abs(edge+.04)+fragments);
	float thaw=smoothstep(.22,.80,.41*large.r+.53*salt.g+.34*b+.47*rut+.29*apron+.24*grains);
	float aggregate=1.+.39*grains+.24*salt.r+.22*drift;
	vec3 ground=vec3(.76,.84,.96)*(.60+.39*a+.05*drift+.08*(fine.g-.5));
	vec3 compaction=vec3(.329,.359,.405)*(.96+crust+.26*grains+.45*salt.g);
	vec3 asphalt=vec3(.081,.088,.097)*aggregate;
	vec3 road=mix(compaction,asphalt,thaw);
	road=mix(road,vec3(.335,.319,.303)*aggregate,clamp(.19*slush+.41*verge,0.,.75));
	ground*=1.-path*(.249+.26*crust+.13*salt.r+.10*drift);
	ground*=1.-.19*verge;
	ALBEDO=mix(road,ground,shoulder);
	float shore=length((p-vec2(206.,65.))/vec2(62.,67.))+.038*sin(.174*p.x)+.035*sin(.117*p.y);
	float ice=1.-smoothstep(.81,.985,shore+grains*.045);
	ALBEDO=mix(ALBEDO,vec3(.23,.36,.46)*(.8+a*.6)+smoothstep(.64,.77,b)*.25,ice);
	// Broken reflections across icy wheel tracks and the salted shop apron.
	float glaze=clamp(.12+.26*thaw+.64*apron+.31*rut+salt.g-.22*slush,0.,1.)*(1.-shoulder);
	ALBEDO*=1.-glaze*.36;
	ROUGHNESS=mix(mix(.71+.17*shoulder,.19+.22*fine.g,glaze),.24,ice);
	EMISSION=vec3(0.);
	if(apron>.001){
		vec3 incident=normalize(wp+MODEL_MATRIX[3].xyz-CAMERA_POSITION_WORLD);
		vec3 ray=reflect(incident,vec3(0.,1.,0.));
		float travel=clamp((-18.12-wp.z)/min(-.02,ray.z),0.,30.);
		vec3 hit=wp+ray*travel;
		float x=hit.x-45.+(fine.y-.5)*.8+(large.x-.5)*.65;
		float y=hit.y-8.14+(fine.x-.5)*.8;
		float pane=(1.-smoothstep(3.83,4.52,abs(x)))*(1.-smoothstep(1.05,1.75,abs(y-1.42)));
		float box=(1.-smoothstep(1.88,2.52,abs(x)))*(1.-smoothstep(.42,.86,abs(y-3.32)));
		float refl=apron*glaze*(1.-smoothstep(-.58,-.06,ray.z))*smoothstep(-18.1,-16.3,wp.z);
		float broken=smoothstep(.15,.83,fine.r*.61+large.r*.39);
		EMISSION=refl*(.12+broken*.64)*(vec3(.69,.31,.095)*pane+vec3(.47,.38,.21)*box);
	}
	vec2 yard=texture(yard_light,(p+vec2(320.25,448.25))/vec2(640.,768.)).rg;
	ALBEDO*=1.-.49*yard.g;
	EMISSION+=vec3(1.,.425,.115)*yard.r*(evening?.47:.083)*(.78+.36*fine.r);
	vec2 rink=abs(p-vec2(184.,66.));
	if(rink.x<18. && rink.y<9.){
		float ring=abs(length(rink)-3.);
		float stripe=min(min(rink.x,abs(rink.x-14.)),ring);
		float scuff=texture(grit,p*vec2(.65,3.)).r;
		vec3 sheet=mix(vec3(.23,.39,.52),vec3(.62,.75,.84),.31*scuff+.37*a);
		ALBEDO=mix(sheet,vec3(.43,.093,.069),.63*(1.-smoothstep(.056,.123,stripe)));
		ROUGHNESS=.21+.23*scuff;
	}
	vec2 rel=p-vehicle.xy;
	vec2 offset=vec2(dot(rel,vec2(vehicle.z,-vehicle.w)),dot(rel,vec2(vehicle.w,vehicle.z)));
	float occlusion=shadow_vehicle(offset);
	occlusion=max(occlusion,shadow_vehicle(p-vec2(52.55,-11.8)));
	occlusion=max(occlusion,shadow_vehicle(p-vec2(79.4,-126.5)));
	if(fallback_cars){
		occlusion=max(occlusion,shadow_vehicle(p-vec2(-10.,25.)));
		occlusion=max(occlusion,shadow_vehicle(p-vec2(82.,-227.)));
		occlusion=max(occlusion,shadow_vehicle((p-vec2(127.,-316.)).yx));
	}
	float contact=1.-occlusion*.87;
	ALBEDO*=contact;
	EMISSION*=contact;
	SPECULAR=(.27+.24*glaze)*contact;
	if(!simple){
		vec2 m=texture(detail,p*.91).xy-.5;
		// In view space the gradient of world-aligned height gives the
		// banks a tactile lip without tessellating the driveable ground.
		float relief=mix(.0058*grains+.009*slush-.013*rut+.009*verge,.015*salt.r+.005*grains-.026*path,shoulder);
		vec3 dx=dFdx(VERTEX),dy=dFdy(VERTEX);
		vec3 r1=cross(dy,NORMAL),r2=cross(NORMAL,dx);
		float det=dot(dx,r1);
		vec3 gradient=(dFdx(relief)*r1+dFdy(relief)*r2)*sign(det)/max(abs(det),.000001);
		NORMAL=normalize(NORMAL+mat3(VIEW_MATRIX)*vec3(m.x,0.,m.y)*1.5-gradient*(1.-ice));
	}
}
