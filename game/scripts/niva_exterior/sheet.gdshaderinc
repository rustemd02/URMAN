uniform sampler2D hood_next : filter_linear,repeat_disable;
uniform sampler2D hood_before : filter_linear,repeat_disable;
varying float fold_stress;
vec4 shift_sheet(vec3 pos) {
    vec2 uv=((pos.xz+vec2(.864,1.76))/.027+.5)/vec2(65.,41.);
    vec4 delta=textureLod(hood_next,uv,0.);
    if(crush_phase>=1.)return delta;
    vec4 old=prior_shape?textureLod(hood_before,uv,0.):vec4(0.);
    return mix(old,delta,crush_phase);
}
float bonnet(inout vec3 p,inout vec3 n,vec3 centre){
    vec3 rest=p+centre;
    vec4 crush=shift_sheet(rest);
    vec3 across=vec3(.014,0,0);
    vec3 back=vec3(0,0,.014);
    vec3 a=normalize(across*2.+shift_sheet(rest+across).xyz-shift_sheet(rest-across).xyz);
    vec3 b=normalize(back*2.+shift_sheet(rest+back).xyz-shift_sheet(rest-back).xyz);
    vec3 up=normalize(cross(b,a));
    n=normalize(mat3(a,up,cross(a,up))*n);
    p+=crush.xyz;
    return crush.w;
}
