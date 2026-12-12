// Rigid parts get the movement and orientation of the mounting points only.
// The face, its rim, fasteners and backing share the very same transform.
mat3 frame_at(vec3 axis) {
    vec3 x = normalize(axis);
    vec3 z = normalize(cross(x,vec3(0.,1.,0.)));
    return mat3(x,cross(z,x),z);
}

void lamp_mount(inout vec3 p,inout vec3 n,vec3 origin,vec3 centre,float blend) {
    if(crush_phase<0.)return;
    vec3 rest=p+origin;
    vec3 offset=shift_at(centre);
    vec3 slope=shift_at(centre+vec3(.09,0,0))-shift_at(centre-vec3(.09,0,0));
    vec3 up=shift_at(centre+vec3(0,.082,0))-shift_at(centre-vec3(0,.082,0));
    vec3 x=normalize(vec3(.18,clamp(slope.yz,vec2(-.071),vec2(.071))));
    vec3 z=normalize(cross(x,vec3(0.,.164,clamp(up.z,-.069,.069))));
    mat3 basis=mat3(x,cross(z,x),z);
    vec3 result=centre+offset+basis*(rest-centre)-origin;
    vec3 facing=basis*n;
    if(blend<1.)warp_metal(p,n,origin);
    p=mix(p,result,blend);
    n=normalize(mix(n,facing,blend));
}

// A constant-length plate carrier between the bolts. The outboard beam
// hinges on its ends. Motion perpendicular to the beam never scales the text.
void bumper_mount(inout vec3 p,inout vec3 n,bool plate){
    if(crush_phase<0.)return;
    bool front=p.z<0.;
    bool tail=plate && !front;
    vec3 hub=vec3(0.,tail?.707:.537,front?-1.847:(tail?1.921:1.984));
    vec3 at=vec3(.268,0.,0.);
    vec3 l=shift_at(hub-at);
    vec3 r=shift_at(hub+at);
    vec3 mid=.5*(l+r);
    // Keep the bracket in front of the pressed metal, including a centre hit.
    vec3 punch=shift_at(hub);
    mid.z=mix(mid.z,punch.z,front?.39:.53);
    mat3 frame=frame_at(2.*at+r-l);
    vec3 start=hub+mid;
    vec3 local=p-hub;
    if(!plate && abs(local.x)>.268) {
        float s=sign(local.x);
        vec3 hinge=s*at;
        start+=frame*hinge;
        vec3 far=vec3(s*.754,0,0);
        vec3 stop=hub+far+shift_at(hub+far);
        vec3 side=stop-start;
        mat3 wing=frame_at(s*side);
        // Keep section thickness continuous at the joint. End caps follow
        // the outer link, even when the centre moves past the tow eye.
        float distance=abs(local.x)-.268;
        vec3 cross_section=vec3(0.,local.yz);
        float k=smoothstep(.0,.125,distance);
        p=start+wing*vec3(s*distance,0.,0.)+mix(frame*cross_section,wing*cross_section,k);
        n=normalize(mix(frame*n,wing*n,k));
    }else{
        p=start+frame*local;
        n=frame*n;
    }
}
