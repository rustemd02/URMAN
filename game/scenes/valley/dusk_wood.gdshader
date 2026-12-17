shader_type spatial;
uniform sampler2D planks:source_color,repeat_enable,filter_linear_mipmap_anisotropic;
uniform sampler2D old:source_color,repeat_enable,filter_linear_mipmap_anisotropic;
uniform sampler2D grain_normal:hint_normal,repeat_enable,filter_linear_mipmap_anisotropic;
varying vec2 uv_wood;
varying float seed;
varying float edge;
varying float bottom;
void vertex(){
	vec3 size=vec3(length(MODEL_MATRIX[0].xyz),length(MODEL_MATRIX[1].xyz),length(MODEL_MATRIX[2].xyz));
	vec3 p=VERTEX*size;
	vec2 plane=abs(NORMAL.z)>.5?p.xy:(abs(NORMAL.y)>.5?p.xz:p.zy);
	vec2 extent=abs(NORMAL.z)>.5?size.xy:(abs(NORMAL.y)>.5?size.xz:size.zy);
	seed=fract(dot(MODEL_MATRIX[3].xz,vec2(.781,1.43)));
	uv_wood=(extent.x>extent.y ? plane.yx:plane)*vec2(1.38,.54)+vec2(seed,seed*.53);
	edge=extent.x>extent.y ? plane.y/extent.y:plane.x/extent.x;
	bottom=VERTEX.y;
}
void fragment(){
	vec3 grain=mix(texture(planks,uv_wood).rgb,texture(old,uv_wood).rgb,seed);
	float split=texture(planks,uv_wood*vec2(3.1,1.8)).r;
	float wear=smoothstep(.40,.5,abs(edge)+.095*(split-.37));
	float flake=smoothstep(.03,.25,abs(grain.g-.36)+.12*abs(split-.35));
	vec3 pigment=COLOR.rgb*(.26+grain*1.94+split*.74)*(.76+seed*.43);
	pigment=mix(pigment,grain*vec3(.69,.49,.33),.33*flake);
	ALBEDO=mix(pigment,grain*vec3(.83,.64,.44),wear*.56)*(.69+.31*smoothstep(-.5,-.31,bottom));
	ROUGHNESS=.84-split*.25;
	NORMAL_MAP=texture(grain_normal,uv_wood).rgb;
	NORMAL_MAP_DEPTH=.42;
	SPECULAR=.32;
}
