shader_type spatial;
uniform sampler2D ripple : repeat_enable, filter_linear_mipmap_anisotropic;
uniform vec2 source;
uniform float age=10.;
varying vec3 world;

void vertex(){
	world=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
}

void fragment(){
	vec2 p=world.xz;
	float t=TIME;
	float range_m=length(CAMERA_POSITION_WORLD-world);
	vec2 wind=vec2(.942,.336);
	vec2 across=vec2(-wind.y,wind.x);
	vec2 uv=vec2(dot(p,wind),dot(p,across));
	// Oblique, intersecting fronts with wind streaks and sheltered patches.
	float fetch=.5+.24*sin(uv.y*.76+uv.x*.29-t*.45)+.25*sin(uv.x*1.17-uv.y*.39-t*.62);
	vec2 distortion=texture(ripple,uv*vec2(.072,.039)-vec2(.012,.006)*t).rg-.5;
	vec2 capillary=texture(ripple,uv*vec2(.31,.125)+vec2(-.037,.012)*t+distortion*.11).rg-.5;
	float phase=uv.x*8.6+uv.y*1.84-t*4.5+sin(uv.y*2.7-t*.92)+distortion.r*5.;
	float cross_phase=uv.x*16.1-uv.y*6.8-t*6.3+sin(phase*.42)+distortion.g*7.;
	float detail=1.-smoothstep(12.,44.,range_m);
	vec2 gradient=wind*(.063*cos(phase)+.046*detail*cos(cross_phase))
		+across*(.024*cos(uv.y*5.7+uv.x*3.4-t*3.8)-.023*detail*cos(cross_phase));
	gradient+=(distortion*.49+capillary*.52*detail);
	gradient*=.52+.68*fetch;
	// Follow the expanding foam crests; retain a short reflected train behind them.
	vec2 d=p-source;
	float r=length(d);
	float band=r-.24-age*1.52;
	float wave=sin(band*13.)*exp(-band*band*1.26)*(1.-smoothstep(.42,4.35,age));
	gradient+=d/max(r,.01)*wave*.28;
	vec3 normal_world=normalize(vec3(-gradient.x,1.,-gradient.y));
	NORMAL=normalize(mat3(VIEW_MATRIX)*normal_world);
	// The engine supplies the actual sky radiance and screen-space pier reflection.
	// Keep the diffuse floor dim and soften the key light on wind-exposed water.
	float fresnel=pow(1.-clamp(dot(NORMAL,VIEW),0.,1.),4.);
	ALBEDO=mix(vec3(.006,.019,.022),vec3(.017,.036,.047),fetch)+abs(wave)*.027;
	ROUGHNESS=.255+.109*fetch+.046*(1.-detail)+.048*abs(wave);
	SPECULAR=.21;
	EMISSION=vec3(.009,.014,.021)*fresnel;
}
