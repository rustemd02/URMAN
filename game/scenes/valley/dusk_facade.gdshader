shader_type spatial;
render_mode cull_disabled;
uniform sampler2D base_tex:source_color,filter_linear_mipmap_anisotropic;
uniform sampler2D normal_tex:hint_normal,filter_linear_mipmap_anisotropic;
uniform sampler2D orm:hint_default_white,filter_linear_mipmap_anisotropic;
uniform sampler2D oak:source_color,repeat_enable,filter_linear_mipmap_anisotropic;
uniform sampler2D metal:source_color,repeat_enable,filter_linear_mipmap;
uniform sampler2D stone:source_color,repeat_enable,filter_linear_mipmap;
uniform sampler2D bark:source_color,repeat_enable,filter_linear_mipmap;
uniform sampler2D leaf:source_color,repeat_enable,filter_linear_mipmap;
uniform bool plant;
uniform float dread=0.;
varying vec3 local_p;
varying vec3 facing;
varying float seed;
void vertex(){
	local_p=VERTEX;
	facing=abs(NORMAL);
	seed=fract(dot(MODEL_MATRIX[3].xz,vec2(.719,.295)));
	if(plant){
		vec3 p=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
		VERTEX.x+=smoothstep(.85,3.8,VERTEX.y)*(.013*sin(TIME*1.35+p.z*.52)+.004*sin(TIME*2.7+p.x*1.7));
	}
}
void fragment(){
	vec3 raw=texture(base_tex,UV).rgb;
	vec3 normal=texture(normal_tex,UV).rgb;
	vec3 wet=texture(orm,UV).rgb;
	vec2 vertical=vec2(facing.z>facing.x?local_p.x:local_p.z,local_p.y);
	vec3 tint=vec3(1.);
	float grain;
	if(plant){
		float green=smoothstep(-.005,.028,raw.g-raw.r);
		grain=mix(texture(bark,vertical*1.8).r*4.5,texture(leaf,UV*14.).g*3.,green);
		tint=mix(vec3(.84,.72,.62),vec3(.78,1.02,.68),green);
	}else{
		float roof=smoothstep(2.42,3.14,local_p.y)*smoothstep(.28,.65,facing.y);
		float base=1.-smoothstep(.13,.33,local_p.y);
		vec2 grain_uv=mix(vertical.yx,vertical,step(2.94,local_p.y));
		grain=texture(oak,grain_uv*vec2(1.7,.86)+seed).r*3.1;
		grain=mix(grain,texture(metal,local_p.xz*.83).g*3.,roof);
		grain=mix(grain,texture(stone,vertical).g*3.,base);
		vec3 roof_tint=mix(vec3(.53,.71,.65),vec3(.91,.52,.33),seed);
		tint=mix(mix(vec3(.88,.85,.82),vec3(1.14,1.02,.86),seed),roof_tint,roof);
	}
	ALBEDO=raw*tint*clamp(.36+.77*grain,.42,1.75);
	ROUGHNESS=clamp(wet.g*.83+.12-(grain-.75)*.14,.29,.97);
	METALLIC=min(.44,wet.b);
	if(!plant && dread>0.){
		// Dark rain marks climb from the sill, following each rough plank.
		float run=texture(oak,vertical*vec2(1.78,.089)+seed).r;
		float line=dread*5.7-.98+seed*.57-run*1.38;
		float stain=smoothstep(-.13,.14,line-local_p.y);
		ALBEDO=mix(ALBEDO,ALBEDO*vec3(.18,.29,.26),stain);
		ROUGHNESS=mix(ROUGHNESS,.16+.19*run,stain);
	}
	NORMAL_MAP=normal;
	NORMAL_MAP_DEPTH=1.13;
}
