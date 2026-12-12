shader_type spatial;

uniform float width_m;
varying vec2 point;

void vertex() {
    point = vec2(VERTEX.x*width_m, (VERTEX.y+0.5)*1.71);
}

void fragment() {
    vec2 pitch = vec2((width_m-0.102)/44.0,0.069);
    vec2 grid = (point-vec2(0.0,0.24))/pitch;
    vec2 cell = round(grid);
    vec2 local = (grid-cell)*pitch;
    vec2 aa = max(fwidth(point),vec2(0.0004));
    vec2 cut = 1.0-smoothstep(vec2(0.004,0.008)-aa*0.5,vec2(0.004,0.008)+aa*0.5,abs(local));
    float slot = cut.x*cut.y*step(abs(cell.x),22.0)*step(0.0,cell.y)*step(cell.y,19.0);
    float shelf = mod(point.y-0.21,0.353);
    float shadow = smoothstep(0.0,0.14,min(shelf,0.353-shelf));
    ALBEDO = vec3(0.38,0.31,0.205)*(0.55+0.45*shadow)*(1.0-0.91*slot);
    ROUGHNESS = 0.53+0.27*slot;
}
