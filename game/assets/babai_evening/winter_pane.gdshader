shader_type spatial;
render_mode cull_disabled,depth_draw_never;
uniform sampler2D pane : source_color,filter_linear_mipmap_anisotropic;
uniform sampler2D beads : filter_linear_mipmap_anisotropic;
uniform vec2 size_m=vec2(1.,1.);
uniform vec4 strokes[32];
uniform float times[32];
uniform float now;
uniform int count=0;
void fragment(){
 vec3 ice=texture(pane,.007+.486*UV).rgb;
 float frost=smoothstep(.011,.29,ice.g);
 float edge=max(abs(UV.x-.5)*2.,UV.y);
 float drops=texture(beads,UV).r*(.14+.72*smoothstep(.35,1.,edge));
 vec2 p=(UV-.5)*size_m;
 float clear=0.;
 for(int i=0;i<count;i++){
  vec2 a=strokes[i].xy;
  vec2 ab=strokes[i].zw-a;
  vec2 d=p-a-ab*clamp(dot(p-a,ab)/max(dot(ab,ab),.000001),0.,1.);
  float strength=1.-smoothstep(2.,18.,now-times[i]);
  clear=max(clear,strength*(1.-smoothstep(.033,.055,length(d)+.008*drops)));
 }
 float film=(1.-clear)*(.024+.17*smoothstep(.46,1.,UV.y)+.65*drops);
 ALBEDO=mix(vec3(.11,.18,.26),vec3(.62,.74,.85),clamp(frost+film,0.,1.));
 EMISSION=vec3(.038,.076,.135)*frost+vec3(.28,.34,.39)*drops*(1.-clear);
 ROUGHNESS=.14+.46*frost+.21*film;
 ALPHA=min(.92,.066+.74*frost+film);
}
