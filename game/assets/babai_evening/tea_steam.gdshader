shader_type spatial;
render_mode unshaded,cull_disabled,depth_draw_never;
uniform vec3 draft=vec3(0.);
uniform float heat=1.;
uniform sampler2D steam;
void vertex(){
 VERTEX.x+=dot(draft,INV_VIEW_MATRIX[0].xyz)*.52*pow(1.-UV.y,2.);
 MODELVIEW_MATRIX=VIEW_MATRIX*mat4(vec4(INV_VIEW_MATRIX[0].xyz*.19,0.),vec4(0.,.31,0.,0.),vec4(INV_VIEW_MATRIX[2].xyz,0.),MODEL_MATRIX[3]);
}
void fragment(){
 vec2 uv=UV;
 uv.x+=.073*sin(2.4*TIME+uv.y*6.)*(1.-uv.y);
 float vapor=texture(steam,vec2(.01,.51)+clamp(uv,.0,1.)*.48).r;
 ALBEDO=vec3(1.,.85,.68);
 ALPHA=heat*vapor*.64*smoothstep(0.,.2,UV.y)*(1.-smoothstep(.88,1.,UV.y));
}
