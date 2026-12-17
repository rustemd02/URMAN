shader_type fog;
void fog(){
	vec3 p=WORLD_POSITION;
	float drift=sin(.47*p.x+.38*p.z+TIME*.23)+.55*cos(p.z*.74-.3*p.x-TIME*.17);
	float waterline=1.-smoothstep(1.7,5.7,p.y+2.05+drift*.51);
	float bank=smoothstep(49.,61.,p.x+drift*1.6);
	DENSITY=(.23+.054*drift)*bank*waterline;
	ALBEDO=vec3(.62,.72,.84);
	EMISSION=vec3(.058,.093,.132)*bank*waterline;
}
