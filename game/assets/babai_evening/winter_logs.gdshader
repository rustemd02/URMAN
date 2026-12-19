shader_type spatial;
uniform sampler2D atlas : source_color,filter_linear_mipmap_anisotropic;
uniform bool side_wall;
uniform float axis;
varying vec3 log_space;
varying vec3 log_normal;
varying vec3 cross_grain;
void vertex(){
	log_space = side_wall ? VERTEX.zyx : VERTEX;
	log_normal = side_wall ? NORMAL.zyx : NORMAL;
	cross_grain = normalize(MODELVIEW_MATRIX[1].xyz);
}
float noise1(float n){
	return fract(sin(n*37.32+8.22)*237.145);
}
void fragment(){
	// Reconstruct each 26 cm course from its centre, including the half lap.
	float h=log_space.y-.14*log_normal.y-(side_wall?.13:0.);
	float row=floor(h/.26);
	float cut=noise1(row);
	vec2 uv=vec2(log_space.y*1.35+cut,log_space.x*.54+noise1(row+89.));
	vec2 tile=vec2(.01,.51)+.48*abs(fract(.5*uv)*2.-1.);
	vec2 dx=.48*dFdx(uv);
	vec2 dy=.48*dFdy(uv);
	vec3 grain=textureGrad(atlas,tile,dx,dy).rgb;
	float neighbour=textureGrad(atlas,tile+vec2(.0016,0.),dx,dy).g;
	float seam=smoothstep(.57,.98,abs(log_normal.y));
	float ends=smoothstep(.86,.99,abs(log_normal.x));
	vec3 stained=grain*vec3(.62,.44,.33)*(.76+.41*cut);
	float rings=sin(345.*length(vec2(log_space.y-(row+.5+(side_wall?.5:0.))*.26,log_space.z-axis))+grain.g*4.);
	ALBEDO=mix(stained*(1.-.52*seam),grain*vec3(.85,.69,.52)*(.91+.09*rings),ends);
	NORMAL=normalize(NORMAL+cross_grain*clamp(1.7*(grain.g-neighbour),-.22,.22));
	ROUGHNESS=clamp(.79-.42*grain.g+.13*seam,.52,.92);
	SPECULAR=.32;
}
