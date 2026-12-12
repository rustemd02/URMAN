// Shared rapids from Act1ConnectedWorld.SummerRiver, in downstream coordinates.
shader_type spatial;
render_mode cull_disabled;

float grain(vec2 p) {
    vec2 i = floor(p);
    vec2 f = smoothstep(vec2(0.), vec2(1.), fract(p));
    vec4 h = dot(i, vec2(1., 157.)) + vec4(0., 1., 157., 158.);
    h = fract(sin(h) * 43758.54);
    return mix(mix(h.x,h.y,f.x), mix(h.z,h.w,f.x), f.y);
}

varying vec2 wave_slope;
void vertex() {
    float warp = grain(UV * vec2(.63, .82) - vec2(TIME, 0.));
    float a = UV.x * 3.1 + 4. * warp + sin(UV.y * 3.) - TIME * 7.;
    float b = UV.x * 5.2 - UV.y * 2.4 - TIME * 10.;
    wave_slope = vec2(3.1*cos(a) + 2.704*cos(b), 3.*cos(UV.y*3.)*cos(a) - 1.248*cos(b))
        * (.034 + .125 * COLOR.r);
    VERTEX.y += (sin(a) + .52 * sin(b)) * (.034 + .125 * COLOR.r)
        + COLOR.r * .15 * warp;
}
void fragment() {
    float wake = COLOR.r;
    vec2 p = UV - vec2(TIME * 2.75, 0.);
    p.y += .26 * sin(p.x * 1.7 + UV.y * 2.) + wake * .31 * sin(UV.x * 4. + TIME * 3.);
    float swell = grain(p * vec2(.94, 2.3));
    float froth = grain((p + vec2(TIME * .65, swell * .38)) * vec2(3.4, 7.));
    float bubbles = grain((p + vec2(froth * .14, swell * .08)) * vec2(10., 17.));
    float crest = .46 * swell + .34 * froth + .20 * bubbles;
    float lace = 1. - smoothstep(.015,.095,abs(froth - .51));
    float boil = grain(UV * vec2(2.,2.8) - vec2(TIME*3., sin(TIME + UV.x)));
    float foam = smoothstep(.66, .845, crest + (.35 + .26*boil) * wake + .24 * COLOR.b + .11 * lace);
    vec3 deep = mix(vec3(.012,.065,.067), vec3(.092,.21,.157), COLOR.g);
    ALBEDO = mix(deep + vec3(.07,.135,.13) * crest, vec3(.82,.93,.87) * (.71 + .29*bubbles), foam);
    // Both arms use increasing U downstream. Rotate the ripples with
    // the flow, then transform to view space only for lighting.
    vec2 slope = wave_slope + vec2(froth - .5, swell - .5) * (.17 + .23*wake);
    slope *= COLOR.a * 2. - 1.;
    vec3 normal_world = normalize(vec3(slope.x, 1., -slope.y));
    NORMAL = mat3(VIEW_MATRIX) * normal_world;
    ROUGHNESS = mix(.105 + .18*wake + .07*swell, .8, foam);
    SPECULAR = mix(.38, .12, foam);
}
