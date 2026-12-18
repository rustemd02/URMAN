shader_type spatial;
uniform sampler2D living:source_color,filter_linear_mipmap;
varying vec3 local;
void vertex(){
	local=VERTEX;
}
void fragment(){
	vec2 uv=vec2(local.x+.73*local.z,local.y)*vec2(1.7,.87);
	vec2 p=vec2(.01,.01)+.48*abs(fract(.5*uv)*2.-1.);
	vec3 bark=textureGrad(living,p,.48*dFdx(uv),.48*dFdy(uv)).rgb;
	float berry=smoothstep(.22,.38,COLOR.r-2.*COLOR.g);
	float snow=smoothstep(.12,.48,COLOR.b);
	ALBEDO=mix(COLOR.rgb*.72+bark*.47,COLOR.rgb*(.82+.24*bark.g),max(berry,snow));
	ROUGHNESS=mix(.88,.52,berry);
}
