shader_type sky;
render_mode use_debanding;

// The same static hemisphere is sampled by the street, its reflections and
// the passenger camera. No TIME dependency or per-frame cubemap rebuild.
uniform sampler2D clouds : source_color, filter_linear_mipmap, repeat_disable;
uniform vec4 sky_top : source_color;
uniform vec4 sky_horizon : source_color;
uniform vec4 ground_horizon : source_color;
uniform vec4 ground_bottom : source_color;
uniform vec4 cloud_tint : source_color;
uniform vec4 key_color : source_color;
uniform vec3 key_direction;
uniform float key_energy;
uniform float sun_angle;
uniform float sun_curve;
uniform float longitude = 0.0;

// Overlap a sliver of the two ends of the cylindrical plate. The second
// sample at u=0 matches the last longitude, even if the art has a seam.
vec3 cloud_plate(vec2 uv) {
    float x = uv.x * 0.94;
    vec3 body = textureLod(clouds, vec2(x, uv.y), 0.0).rgb;
    if (x < 0.06) {
        vec3 end = textureLod(clouds, vec2(x + 0.94, uv.y), 0.0).rgb;
        body = mix(end, body, smoothstep(0.0, 0.06, x));
    }
    return body;
}

// Winter keeps the painted cloud plate. Project the other layers onto
// a plane above the viewer so they meet across the longitude seam.
uniform int season_clouds = 0;
float vapour(vec2 p) {
    vec2 i = floor(p);
    vec2 f = smoothstep(vec2(0.), vec2(1.), fract(p));
    vec4 h = dot(i, vec2(1.,157.)) + vec4(0.,1.,157.,158.);
    h = fract(sin(h) * 43758.54);
    return mix(mix(h.x,h.y,f.x), mix(h.z,h.w,f.x), f.y);
}
float cloud_mass(vec2 p) {
    mat2 turn = mat2(vec2(1.63,1.31),vec2(-1.31,1.63));
    float n = vapour(p)*.52;
    p = turn*p;
    n += vapour(p)*.27;
    p = turn*p;
    return n + vapour(p)*.14 + vapour(turn*p)*.07;
}

void sky() {
    float height = EYEDIR.y;
    if (height < 0.0) {
        COLOR = mix(ground_horizon.rgb, ground_bottom.rgb, smoothstep(0.0, 0.75, -height));
    } else {
        float facing = clamp(dot(EYEDIR, key_direction), 0.0, 1.0);
        float daylight = smoothstep(0.33, 1.15, key_energy);
        float haze = exp(-height * 5.2);
        // Keep the peach light on the sunward side. The opposite bank takes
        // its cool tint from the horizon over the snow.
        vec3 horizon = mix(sky_horizon.rgb, ground_horizon.rgb, (1.0 - facing) * 0.48);
        vec3 air = mix(sky_top.rgb, horizon, haze);
        vec3 key = key_color.rgb * key_energy;
        float offset = 1.0 - facing;
        float aureole = 1.0 / (1.0 + offset * 46.0);
        air += key * (0.06 * haze + 0.21 * aureole) * facing;

        // Put the lower bank slightly above the tree line. Let the wisps
        // dissolve before reaching the pole, where all longitudes converge.
        vec2 uv = vec2(fract(SKY_COORDS.x + longitude), SKY_COORDS.y * 1.57 - 0.03);
        vec3 sheet = cloud_plate(uv) * smoothstep(0.0, 0.055, height)
            * (1.0 - smoothstep(0.85, 0.99, height));
        float density = clamp(dot(sheet, vec3(0.28, 0.56, 0.16)), 0.0, 1.0);
        float veil = smoothstep(0.005, 0.38, density) * cloud_tint.a;
        vec3 base = mix(sky_top.rgb, ground_horizon.rgb, 0.44);
        vec3 silver = sheet * cloud_tint.rgb * (0.9 + daylight * 0.65);
        vec3 rim = key * density * (0.10 + 0.80 * aureole);
        vec3 sky_light = mix(air, base, veil * 0.74) + (silver + rim) * cloud_tint.a;

        if (season_clouds != 0) {
            bool overcast = season_clouds == 2;
            vec2 p = EYEDIR.xz / (height + .15);
            p *= overcast ? vec2(1.5, 5.2) : vec2(3.2, 3.2);
            p += season_clouds == 3 ? vec2(7.5,2.) : vec2(-3.,4.);
            float mass = cloud_mass(p);
            float light_edge = cloud_mass(p + key_direction.xz * .19);
            float cover = smoothstep(overcast ? .28 : .48, overcast ? .64 : .69, mass);
            cover *= smoothstep(.015,.23,height);
            vec3 shade = mix(sky_top.rgb, ground_horizon.rgb, .38);
            vec3 light = mix(cloud_tint.rgb, key_color.rgb, .27) * (.11 + daylight*.82);
            float lit = clamp(.58 + (mass-light_edge)*2.1 + aureole*.4,0.,1.);
            vec3 bank = mix(shade, light, lit * (overcast ? .52 : 1.));
            sky_light = mix(mix(air,sky_light,.23), bank,cover);
            veil = max(veil*.23,cover);
        }

        float radius = radians(max(sun_angle, 0.01));
        float distance_sq = 2.0 * offset / (radius * radius);
        float core = 1.0 - smoothstep(0.055, 0.12, distance_sq);
        float halo = exp(-distance_sq * (1.0 + sun_curve));
        sky_light += key * (core * 2.6 + halo * 0.72) * (1.0 - veil * 0.92) * step(0.01, sun_angle);
        // Large winter disc. Work in a local tangent frame to keep the
        // lunar seas round across the panorama seam and at every latitude.
        if (season_clouds == 0 && sun_angle > 5.0) {
            vec3 east = normalize(cross(vec3(0.,1.,0.), key_direction));
            vec3 north = cross(key_direction,east);
            float r = sqrt(max(0.,distance_sq))*1.64;
            vec3 gold = mix(vec3(1.,.84,.61),vec3(1.,.60,.31),daylight);
            float bloom = exp(-3.1*max(r-1.,0.))*.29+exp(-.51*r)*.24;
            sky_light += gold*bloom*(1.-veil*.72);
            if (r<1.04) {
                vec2 q=vec2(dot(EYEDIR,east),dot(EYEDIR,north))*1.64/radius;
                float maria=cloud_mass(q*3.7+vec2(4.,12.));
                float dust=vapour(q*48.);
                float relief=.81+.18*dust-.39*smoothstep(.42,.73,maria);
                vec3 disc=gold*(1.44+relief*1.65-r*r*.41);
                sky_light=mix(sky_light,disc,(1.-smoothstep(.974,1.016,r))*(1.-.81*veil));
            }
            vec2 star=EYEDIR.xz/(height+.19)*157.;
            vec2 cell=floor(star);
            float hash=fract(sin(dot(cell,vec2(97.1,38.17)))*41231.41);
            float point=1.-smoothstep(.0,.14,length(fract(star)-.5));
            sky_light+=vec3(.8,.87,1.)*point*step(.986,hash)*(1.-veil)*smoothstep(.15,.55,height);
        }
        COLOR = sky_light;
    }
}
