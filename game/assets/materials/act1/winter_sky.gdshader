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

        float radius = radians(max(sun_angle, 0.01));
        float distance_sq = 2.0 * offset / (radius * radius);
        float core = 1.0 - smoothstep(0.055, 0.12, distance_sq);
        float halo = exp(-distance_sq * (1.0 + sun_curve));
        sky_light += key * (core * 2.6 + halo * 0.72) * (1.0 - veil * 0.92) * step(0.01, sun_angle);
        COLOR = sky_light;
    }
}
