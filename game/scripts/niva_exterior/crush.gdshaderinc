// Local coordinates are always the closed panel pose, including at the hinges.
uniform sampler3D crush_now : repeat_disable, filter_linear;
uniform sampler3D crush_last : repeat_disable, filter_linear;
uniform float crush_phase = -1.;
uniform bool prior_shape = false;
vec3 shift_at(vec3 p){
    vec3 uvw = (p*16.+vec3(18.5,.5,34.5))/vec3(37.,29.,69.);
    vec3 bent = textureLod(crush_now,uvw,0.).xyz;
    if(crush_phase==1.)return bent;
    vec3 old = prior_shape ? textureLod(crush_last,uvw,0.).xyz : vec3(0.);
    return mix(old,bent,crush_phase);
}
void warp_metal(inout vec3 vertex, inout vec3 normal, vec3 origin){
    if(crush_phase<0.)return;
    vec3 p = vertex+origin;
    vec3 delta = shift_at(p);
    if(dot(delta,delta)<1e-10)return;
    vec3 t = normalize(cross(normal,abs(normal.y)>.94?vec3(1.,0.,0.):vec3(0.,1.,0.)));
    vec3 b = cross(normal,t);
    vec3 a = .028*t+shift_at(p+.028*t)-delta;
    vec3 c = .028*b+shift_at(p+.028*b)-delta;
    normal = normalize(cross(a,c));
    vertex += delta;
}
