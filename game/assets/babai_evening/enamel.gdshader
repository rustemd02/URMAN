shader_type spatial;
render_mode cull_disabled;
uniform sampler2D finish_map : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D brush : filter_linear_mipmap_anisotropic;
uniform vec2 tile;
uniform float row;
void fragment(){
	vec3 glaze=texture(finish_map,tile+.029+UV*.442).rgb;
	vec2 stamp=clamp(UV2,vec2(.01),vec2(.99));
	float ink=1.-texture(brush,vec2(stamp.x,(stamp.y+row)/3.)).r;
	ALBEDO=mix(glaze,vec3(.012,.025,.021),ink);
	ROUGHNESS=mix(.25,.55,ink);
}
