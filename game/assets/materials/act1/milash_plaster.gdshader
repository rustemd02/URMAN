shader_type spatial;
render_mode ambient_light_disabled;

uniform mat4 world_to_shop;
uniform sampler2D lime : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
varying vec3 room;
varying vec3 facing;

void vertex() {
    mat4 local = world_to_shop*MODEL_MATRIX;
    room = (local*vec4(VERTEX,1.0)).xyz;
    facing = normalize(mat3(local)*NORMAL);
}

void fragment() {
    bool side = abs(facing.x)>0.5;
    float along = side ? room.z : room.x;
    vec2 uv = vec2(along,room.y)*vec2(0.7,0.55);
    vec3 paint = texture(lime,uv).rgb;
    float eroded = texture(lime,uv*3.47).g;
    float corner = (side ? 4.49 : 4.19)-abs(along);
    float joint = min(3.25-room.y,corner);
    float occlusion = 0.34+0.66*smoothstep(-0.02,0.56,joint);
    float behind_rack = (side ? 1.0-smoothstep(1.28,1.69,room.z) : step(room.z,0.0));
    float rack = 1.0-smoothstep(1.71,2.38,room.y);
    occlusion *= 1.0-0.64*behind_rack*rack;
    float dado = abs(room.y-1.08);
    if (side) occlusion *= 0.66+0.34*smoothstep(0.0,0.10,dado);
    float band = abs(room.y-2.77);
    if (side) occlusion *= 0.55+0.45*smoothstep(0.10,0.25,band);
    // Warm grazes from the outer banks, cool upward spill above the cases.
    float pool = exp2(-1.11*abs(abs(along)-1.2));
    vec3 tint = mix(vec3(0.21,0.22,0.245),vec3(0.53,0.36,0.19),pool);
    tint += vec3(0.05,0.19,0.28)*smoothstep(3.2,4.4,-room.z);
    paint *= (0.66+eroded*0.39)*occlusion;
    ALBEDO = paint*0.62;
    EMISSION = paint*tint;
    ROUGHNESS = 0.91;
    SPECULAR = 0.12;
}
