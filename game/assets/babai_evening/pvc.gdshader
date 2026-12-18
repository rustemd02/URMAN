shader_type spatial;
render_mode blend_mix, depth_draw_never;
uniform sampler2D relief : filter_linear_mipmap_anisotropic, repeat_disable;
uniform float window_x;
uniform vec3 drops[8];
uniform sampler2D tea : source_color;
uniform vec3 contacts[20];
uniform int contact_count=0;
varying vec3 local_eye;
varying vec3 point;
void vertex(){
	point=VERTEX*vec3(1.553,.001,.893);
	local_eye=(inverse(MODELVIEW_MATRIX)[3].xyz)*vec3(1.553,.001,.893);
}
void fragment(){
	vec2 uv=point.xz/vec2(1.553,.893)+.5;
	vec2 dx=vec2(.002,0.);
	vec2 dz=vec2(0.,.0035);
	vec2 slope=vec2(texture(relief,uv+dx).r-texture(relief,uv-dx).r,
		texture(relief,uv+dz).r-texture(relief,uv-dz).r);
	float free_sheet=1.;
	for(int i=0;i<contact_count;i++){
		vec2 delta=point.xz-contacts[i].xy;
		float radius=contacts[i].z;
		float d=length(delta);
		free_sheet=min(free_sheet,smoothstep(radius*.7,radius+.035,d));
	}
	slope*=free_sheet;
	vec3 n=normalize(vec3(-slope.x*4.,1.,-slope.y*4.));
	vec3 v=normalize(local_eye-point);
	vec3 ray=reflect(-v,n);
	float fresnel=.042+.91*pow(1.-clamp(dot(v,n),0.,1.),5.);
	vec2 hit=point.yz+ray.yz*(window_x-point.x)/(abs(ray.x)<.001?.001:ray.x);
	float sky=step(0.,window_x*ray.x)*smoothstep(.06,.19,hit.x)*(1.-smoothstep(1.93,2.08,hit.x))*(1.-smoothstep(1.02,1.22,abs(hit.y)));
	sky*=smoothstep(.005,.09,abs(abs(hit.y)-.57))*smoothstep(.008,.1,abs(hit.x-1.54));
	vec3 view_n=normalize(mat3(VIEW_MATRIX)*mat3(MODEL_MATRIX)*vec3(n.x/1.553,n.y/.001,n.z/.893));
	NORMAL=view_n;
	ALBEDO=vec3(.11,.06,.035);
	ROUGHNESS=.21;
	float wet=0.;
	for(int j=0;j<8;j++){
		if(drops[j].z<=0.) break;
		vec2 d=point.xz-drops[j].xy;
		float dist=length(d*vec2(.88,1.12))+.025*(texture(relief,uv).r-.56);
		wet=max(wet,1.-smoothstep(drops[j].z-.001,drops[j].z+.001,dist));
	}
	ALBEDO=mix(ALBEDO,texture(tea,vec2(.75,.25)+point.xz*.28).rgb*.44,wet);
	ROUGHNESS-=.105*wet;
	SPECULAR=.48;
	ALPHA=min(1.,.075+.68*fresnel+.55*(1.-free_sheet)+.62*wet);
	// Reflected angular footprint of the frosted globe and enamel lip.
	vec3 to_lamp=normalize(vec3(0.,window_x<0.?.953:1.154,0.)-point);
	float alignment=max(0.,dot(ray,to_lamp));
	float glow=4.8*pow(alignment,95.)+1.6*pow(alignment,13.);
	EMISSION=(vec3(.14,.28,.48)*sky+vec3(1.,.58,.22)*glow)*free_sheet*fresnel/ALPHA;
}
