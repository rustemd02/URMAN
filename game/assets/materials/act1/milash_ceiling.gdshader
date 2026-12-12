shader_type spatial;
render_mode unshaded;

uniform mat4 world_to_shop;
varying vec2 room;
varying vec2 panel;

void vertex() {
    room = (world_to_shop * MODEL_MATRIX * vec4(VERTEX,1.0)).xz;
    panel = VERTEX.xz;
}

void fragment() {
    vec2 p = vec2(room.x,abs(room.y));
    vec2 centre = vec2(p.x < -1.5 ? -2.7 : (p.x < 1.2 ? -0.3 : 2.7),
                       p.y < 2.1 ? 1.2 : 3.0);
    vec2 d = max(abs(p-centre)-0.25,vec2(0));
    float glow = exp2(-5.3*length(d));
    float corners = smoothstep(0.0,0.83,min(4.21-abs(p.x),4.52-p.y));
    float joint = smoothstep(0.0,0.032,0.5-max(abs(panel.x),abs(panel.y)));
    // Mineral fibre surface, filtered at glancing angles.
    vec2 cell = room*122.0;
    float pore = fract(dot(fract(floor(cell)*vec2(0.103,0.287)),vec2(73.45,93.22)));
    float fade = 1.0-smoothstep(0.4,1.6,length(fwidth(cell)));
    float speck = 1.0-0.18*step(0.77,pore)*fade;
    vec3 fill = mix(vec3(0.098,0.123,0.135),vec3(0.19,0.165,0.127),smoothstep(-2.5,2.0,room.y));
    ALBEDO = (fill + glow*vec3(0.51,0.405,0.255)) * mix(0.51,1.0,corners)
           * mix(0.53,1.0,joint) * speck;
}
