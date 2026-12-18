shader_type spatial;
render_mode cull_disabled;
uniform sampler2D textile : source_color,filter_linear_mipmap_anisotropic;
#include "weave.gdshaderinc"
uniform bool drape;
uniform vec2 repeats;
void vertex(){
 vec2 q=UV2;
 float d=field(q);
	if(!drape) d*=smoothstep(0.,.11,min(q.x,1.-q.x));
 if(drape) d*=smoothstep(.0,.065,abs(q.y-.78));
 VERTEX.z+=d;
 VERTEX.y+=d*d*(drape?.61:2.55);
 vec2 grad=vec2((field(q+vec2(.04,0.))-field(q-vec2(.04,0.)))/(.08*width),(field(q+vec2(0.,.04))-field(q-vec2(0.,.04)))/(.08*(drape?2.:.212)));
 NORMAL=normalize(NORMAL+NORMAL.z*vec3(-grad.x,grad.y,0.));
}
void fragment(){
 vec2 st=UV*repeats;
 if(drape){
  vec3 cotton=texture(textile,st).rgb;
  ALBEDO=cotton;
  BACKLIGHT=cotton*.38;
  EMISSION=cotton*vec3(.17,.088,.042);
  RIM=.21;
  RIM_TINT=.8;
 }
 else{ALBEDO=textureGrad(textile,vec2(.004,.504)+.492*fract(st),.492*dFdx(st),.492*dFdy(st)).rgb;}
 ROUGHNESS=.84;
}
