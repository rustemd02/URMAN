shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled;
uniform float passage = 0.;
varying float pulse;
void vertex() {
	float id = float(INSTANCE_ID);
	float t = TIME + id * 4.23;
	float s = fract(id * .618034);
	// The first group grazes the flowers. The second follows the inside of
	// the fence, turns toward the porch and settles there after opening.
	float k = smoothstep(.18*s,.18*s+.81,passage);
	vec3 outside = vec3(.32+.26*sin(t*.71),.61+.56*s,1.14+1.27*s);
	vec3 inside = vec3(-.84-max(s-.58,0.)*4.5,.46+.68*s,.72+min(s*5.45,3.3));
	vec3 p = mix(outside,inside,k);
	p.z -= sin(k*3.14159)*(.45+2.25*s);
	p += vec3(.19*sin(t*.76),.155*cos(t*1.03),.17*sin(t*.85));
	vec4 centre = MODELVIEW_MATRIX * vec4(p,1.);
	pulse = pow(.5+.5*sin(t*(1.48+.38*s)),3.) * smoothstep(.4,1.8,-centre.z);
	POSITION = PROJECTION_MATRIX * (centre+vec4(VERTEX.xy,0.,0.));
}
void fragment(){
	vec2 d=UV-.5;
	float r=dot(d,d);
	ALBEDO=vec3(.76,1.,.23)*pulse*(3.4*exp(-r*730.)+.16*exp(-r*29.));
	ALPHA=1.;
}
