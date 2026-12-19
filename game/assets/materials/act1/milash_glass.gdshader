shader_type spatial;
render_mode cull_back, depth_draw_never, specular_schlick_ggx;

uniform mat4 world_to_shop;
uniform bool chilled = false;
uniform bool winter_frontage = false;
varying vec3 shop;
varying flat vec3 eye;
varying vec2 pane_size;

void vertex() {
    shop = (world_to_shop * MODEL_MATRIX * vec4(VERTEX,1.0)).xyz;
    eye = (world_to_shop * INV_VIEW_MATRIX[3]).xyz;
    // ShellPanel uses unsubdivided boxes, including the return on the X wall.
    // Each corner carries the half extents. Avoid the box's six-face UV atlas.
    pane_size = vec2(1.3,1.67);
    if (winter_frontage && !chilled) {
        vec2 corner = abs(VERTEX.x) > abs(VERTEX.z) ? VERTEX.xy : VERTEX.zy;
        pane_size = 2.0 * abs(corner);
        UV = 0.5 + 0.5 * sign(corner);
    }
}

float hash21(vec2 p) {
    vec3 q = fract(p.xyx * vec3(0.1031,0.1030,0.0973));
    q += dot(q,q.yzx+33.33);
    return fract((q.x+q.y)*q.z);
}

void fragment() {
    vec2 rim = min(UV,1.0-UV) * (chilled ? vec2(0.75,1.67) : pane_size);
    float edge = min(rim.x,rim.y);
    float angle = pow(1.0-clamp(dot(NORMAL,VIEW),0.0,1.0),3.0);
    float grain = hash21(floor(UV*vec2(417.0,750.0)));
    float drip = hash21(vec2(floor(UV.x*128.0),1.0));
    float fog = exp2(-edge*(chilled ? 22.0 : 39.0))*(0.39+0.38*drip+0.23*grain);
    vec2 cell = UV * vec2(116.0,249.0);
    vec2 local = fract(cell)-0.5;
    float seed = hash21(floor(cell));
    float drop = 1.0-smoothstep(0.045,0.17,length(local+vec2(seed-0.5,drip-0.5)*0.61));
    drop *= step(0.76,seed) * (1.0-smoothstep(0.3,1.1,length(fwidth(cell))));
    // The return pane faces the cross street. Along the front pane a cool
    // horizon and an oblique streak move with the viewer.
    vec3 v = normalize(eye-shop);
    float u = shop.x < -4.25 ? v.z : v.x;
    float horizon = smoothstep(-0.15,0.17,-v.y);
    float band = abs(u-0.31*v.y+0.17);
    float streak = 1.0-smoothstep(0.009,0.074,band);
    float sheen = 0.15 + 0.47*horizon + 0.21*streak;
    vec3 tint = chilled ? vec3(0.47,0.82,1.0) : vec3(0.53,0.73,0.85);
    ALBEDO = tint * (0.074+fog*0.19);
    EMISSION = tint * (sheen + fog*0.44 + drop*0.77) * (chilled ? 0.8 : 0.63);
    ROUGHNESS = 0.12 + fog*0.3;
    SPECULAR = 0.39;
    ALPHA = clamp((chilled ? 0.064 : 0.14)+angle*0.45+fog*0.48+drop*0.28+0.092*streak,0.0,0.81);
    if (winter_frontage && !chilled) {
        // The haze clings to the moving pane. The light stays above the
        // entrance in shop space as the two leaves slide behind the sidelights.
        float porch = smoothstep(4.0, 4.5, shop.z) * smoothstep(4.5, 5.2, eye.z);
        // Reflect the view ray across the actual sliding or fixed pane to
        // the soffit lights at (+/-1.27, 2.402, 5.39) in shop coordinates.
        vec2 at_lamp = shop.xy - v.xy * ((5.39 - shop.z) / max(v.z, 0.12));
        vec2 offset = abs(vec2(abs(at_lamp.x) - 1.27, at_lamp.y - 2.402));
        vec2 blur = smoothstep(vec2(0.41, 0.018), vec2(0.72, 0.125), offset);
        float reflection = (1.0 - blur.x) * (1.0 - blur.y);
        float lintel = smoothstep(1.48, 2.45, shop.y)
                     * (1.0 - smoothstep(0.12, 1.60, abs(abs(shop.x) - 1.27)));
        float mist = (1.0 - smoothstep(0.015, 0.145, edge)) * (0.32 + 0.22 * drip + 0.10 * grain);
        float amber = porch * (0.48 * lintel + 0.72 * reflection);
        EMISSION += vec3(1.0, 0.51, 0.19) * amber * (0.45 + mist)
                  + vec3(0.22, 0.32, 0.44) * mist;
        ROUGHNESS += 0.35 * mist;
        ALPHA = min(0.84, ALPHA + 0.17 * mist + 0.10 * amber);
    }
}
