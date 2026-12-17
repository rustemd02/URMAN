shader_type fog;
void fog(){
	vec3 p=WORLD_POSITION;
	vec2 q=p.xz-vec2(.23,-.074)*TIME;
	float roll=sin(.22*q.x+.31*q.y)+.65*cos(q.y*.48-.14*q.x+TIME*.088);
	float wisps=sin(.73*q.x-.54*q.y+.82*roll)+.45*sin(q.y*1.24+.61*q.x+TIME*.14);
	float height=p.y+2.05;
	float bank=smoothstep(27.,48.,p.x+roll*1.6);
	float depth=1.-smoothstep(.18,3.8,height+roll*.67+wisps*.27);
	float pools=smoothstep(-1.6,1.35,roll+.44*wisps);
	float low=1.-smoothstep(.05,1.34,height-wisps*.42);
	// Keep the near veil thin along the line of sight to the pier.
	float far_bank=smoothstep(52.,70.,p.x+roll*2.);
	float haze=bank*(depth*(.016+.022*pools)+low*.027);
	haze+=far_bank*(depth*(.027+.069*pools)+low*.035);
	DENSITY=haze;
	ALBEDO=mix(vec3(.43,.51,.63),vec3(.61,.70,.81),pools);
	EMISSION=vec3(.27,.38,.52)*haze;
}
