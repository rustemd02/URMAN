shader_type spatial;
render_mode cull_disabled,depth_draw_never;
#include "weave.gdshaderinc"
uniform sampler2D relief : filter_linear_mipmap_anisotropic;
void vertex(){
	vec2 q=UV2;
	float d=field(q)*smoothstep(0.,.11,min(q.x,1.-q.x));
	VERTEX.z+=.002+d;
	VERTEX.y+=.007*(1.-q.y)+d*d*2.55;
	float dx=(field(q+vec2(.055,0.))-field(q-vec2(.055,0.)))/(.11*width);
	float dy=(field(q+vec2(0.,.08))-field(q-vec2(0.,.08)))/.03392;
	NORMAL=normalize(NORMAL+NORMAL.z*vec3(-dx,dy,0.));
}
void fragment(){
	float height=texture(relief,UV*vec2(1.,.24)).r;
	float edge=smoothstep(.988,1.,UV.y);
	ALBEDO=vec3(.39,.27,.15);
	ROUGHNESS=clamp(.24+height-.56,.14,.42);
	ALPHA=.071+.26*edge+.23*pow(1.-abs(dot(NORMAL,VIEW)),4.);
}
