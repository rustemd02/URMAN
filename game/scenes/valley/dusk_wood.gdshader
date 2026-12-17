shader_type spatial;
uniform sampler2D planks:source_color,repeat_enable,filter_linear_mipmap_anisotropic;
uniform sampler2D old:source_color,repeat_enable,filter_linear_mipmap_anisotropic;
uniform sampler2D grain_normal:hint_normal,repeat_enable,filter_linear_mipmap_anisotropic;
varying vec2 uv_wood;
varying float seed;
varying float bottom;
varying vec2 local;
varying vec2 half_size;
varying vec3 across;
varying vec3 along;

void vertex(){
	vec3 size=vec3(length(MODEL_MATRIX[0].xyz),length(MODEL_MATRIX[1].xyz),length(MODEL_MATRIX[2].xyz));
	vec3 p=VERTEX*size;
	vec2 plane=abs(NORMAL.z)>.5?p.xy:(abs(NORMAL.y)>.5?p.xz:p.zy);
	vec2 extent=abs(NORMAL.z)>.5?size.xy:(abs(NORMAL.y)>.5?size.xz:size.zy);
	vec3 u=normalize(abs(NORMAL.x)>.5?MODELVIEW_MATRIX[2].xyz:MODELVIEW_MATRIX[0].xyz);
	vec3 v=normalize(abs(NORMAL.y)>.5?MODELVIEW_MATRIX[2].xyz:MODELVIEW_MATRIX[1].xyz);
	bool horizontal=extent.x>extent.y;
	across=horizontal?v:u;
	along=horizontal?u:v;
	local=horizontal?plane.yx:plane;
	half_size=(horizontal?extent.yx:extent)*0.5;
	seed=fract(dot(MODEL_MATRIX[3].xz,vec2(.781,1.43)));
	// Keep knots round, with different cuts through the same timber atlas.
	uv_wood=local*vec2(.77,.74)+vec2(seed,fract(seed*7.31));
	bottom=VERTEX.y;
}

void fragment(){
	vec3 timber=texture(planks,uv_wood).rgb;
	vec3 paint=texture(old,uv_wood).rgb;
	float fibre=texture(planks,uv_wood*vec2(2.36,1.13)).g;
	float grain=clamp(.97+3.45*(timber.g-.32)+1.85*(paint.g-.36)+.9*(fibre-.32),.23,1.75);
	vec2 dist=max(half_size-abs(local),vec2(0.));
	float closest=min(dist.x,dist.y);
	float chip=smoothstep(.04,.17,paint.r-paint.g+.45*(.29-timber.g));
	float worn=1.-smoothstep(.001,.009,closest+.008*(fibre-.35));
	vec3 pigment=COLOR.rgb*grain*(.82+.38*seed);
	vec3 bare=timber*vec3(.78,.60,.44);
	ALBEDO=mix(pigment,bare,clamp(.76*chip+.48*worn,0.,.9))*(.63+.37*smoothstep(-.5,-.31,bottom));
	// A 3 mm roundover in physical units; filter the glint at a distance.
	vec2 pixel=max(fwidth(local),vec2(.0001));
	vec2 bevel=1.-smoothstep(vec2(0.),vec2(.0034)+pixel*.5,dist);
	bevel*=sign(local)*min(vec2(1.),.005/pixel);
	vec2 bump=texture(grain_normal,uv_wood).rg*2.-1.;
	bump+=vec2(.48*(timber.g-fibre),.075*(paint.g-.36));
	vec2 tilt=.91*bevel+.64*bump;
	NORMAL=normalize(NORMAL+across*tilt.x+along*tilt.y);
	ROUGHNESS=clamp(.68+.14*chip-.31*worn-.21*(grain-1.),.32,.89);
	SPECULAR=.42;
}
