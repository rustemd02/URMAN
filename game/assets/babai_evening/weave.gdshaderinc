uniform float displacement[63];

uniform float width;

float field(vec2 q){
 vec2 a=clamp(q,vec2(0.),vec2(.9999))*vec2(8.,6.);
 int i=int(a.x)+9*int(a.y);
 vec2 f=fract(a);
 return mix(mix(displacement[i],displacement[i+1],f.x),mix(displacement[i+9],displacement[i+10],f.x),f.y);
}
