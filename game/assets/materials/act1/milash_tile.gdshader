shader_type spatial;
render_mode ambient_light_disabled;

uniform mat4 world_to_shop;
uniform bool border = false;
uniform float daylight = 1.0;
varying vec3 shop;
varying flat vec3 eye;
varying vec2 tile_uv;
varying flat vec2 size_m;
varying flat float kiln;

float hash21(vec2 p) {
    vec3 q = fract(p.xyx * vec3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

float noise2d(vec2 p) {
    vec2 i = floor(p);
    vec2 t = smoothstep(vec2(0.0), vec2(1.0), fract(p));
    return mix(mix(hash21(i), hash21(i + vec2(1,0)), t.x),
               mix(hash21(i + vec2(0,1)), hash21(i + vec2(1)), t.x), t.y);
}

void vertex() {
    mat4 local = world_to_shop * MODEL_MATRIX;
    shop = (local * vec4(VERTEX, 1.0)).xyz;
    eye = (world_to_shop * INV_VIEW_MATRIX[3]).xyz;
    size_m = vec2(length(local[0].xyz), length(local[2].xyz));
    tile_uv = VERTEX.xz;
    kiln = hash21(round(local[3].xz * 100.0));
}

float box_distance(vec2 p, vec2 half_size) {
    vec2 delta = abs(p) - half_size;
    return length(max(delta, vec2(0))) + min(max(delta.x, delta.y), 0.0);
}

// Plan of the fixed plinths in BuildShelves and BuildCheckout. The moving
// doors, trolleys and stock deliberately have no baked footprint.
float clearance(vec2 p) {
    vec2 q = vec2(abs(p.x), p.y);
    float island = box_distance(q - vec2(1.45,-0.125), vec2(0.355,1.735));
    float side = box_distance(q - vec2(3.90,-0.99), vec2(0.255,2.315));
    float till = box_distance(p - vec2(2.65,3.25), vec2(1.35,0.30));
    float walls = min(p.y + 3.70, 4.19 - q.x);
    return max(0.0, min(min(island,side), min(till,walls)));
}

// Project only the luminous surfaces of this room. No screen read or
// additional camera. r is the horizontal travel per metre above the floor.
vec3 reflected_light(vec2 p, vec2 r, float spread) {
    vec2 top = p + 3.23 * r;
    vec2 lamp = vec2(top.x < -1.5 ? -2.7 : (top.x < 1.2 ? -0.3 : 2.7),
                     abs(top.y) < 2.1 ? 1.2 : 3.0);
    vec2 d = vec2(top.x, abs(top.y)) - lamp;
    float rim = box_distance(d, vec2(0.255,0.265));
    float shine = 1.0 - smoothstep(-spread * 0.52, spread, rim);
    float bloom = exp2(-3.8 * dot(d,d));
    // Stop highlights from opposite aisles bleeding through the islands.
    float clear_ray = smoothstep(0.0, 0.19, clearance(p + 0.86 * r));
    vec3 result = vec3(1.0,0.84,0.59) * (shine * 0.69 + bloom * 0.17) * clear_ray;

    float towards_front = step(0.0,r.y);
    float h = (mix(3.61 + p.y, 4.58 - p.y, towards_front)) / max(abs(r.y),0.001);
    float x = p.x + h*r.x;
    float opening = 1.0 - smoothstep(1.75,2.79,h);
    float frame = abs(abs(x)-1.075);
    float bars = min(min(frame,abs(x)), abs(h-2.025));
    float pane = smoothstep(0.0,0.13+spread*0.35,bars);
    float sky = opening * (0.25 + 0.75*pane) * (1.0-smoothstep(2.48,2.8,abs(x)));
    float chiller = (1.0-smoothstep(1.48,2.54,h)) * (1.0-smoothstep(3.83,4.1,abs(x)));
    float strip = abs(mod(x + 1.35,2.7)-1.35);
    float leds = exp2(-17.0 * abs(strip-0.412)) + exp2(-17.0 * abs(strip-1.236));
    vec3 back = vec3(0.38,0.74,1.0) * (0.22+leds) * chiller;
    vec3 front = vec3(0.82,0.89,1.0) * sky * (0.035+1.55*daylight);
    float visible = smoothstep(0.0,0.20,clearance(p + 0.48*h*r));
    return result + mix(back,front,towards_front)*visible;
}

void fragment() {
    vec2 p = shop.xz;
    float footprint = max(length(dFdx(p)),length(dFdy(p)));
    float cloud = noise2d(p*4.6);
    float polish = noise2d(p*vec2(34.0,6.0));
    float fines = hash21(floor(p*310.0));
    float grain = mix(0.5,fines,1.0-smoothstep(0.002,0.009,footprint));
    vec2 edge = (0.5-abs(tile_uv))*size_m;
    float bevel = 1.0-smoothstep(0.001,0.004+footprint*0.43,min(edge.x,edge.y));
    vec2 slope = vec2(cloud-0.5,polish-0.5)*0.010 + (grain-0.5)*0.004;
    slope += sign(tile_uv) * (1.0-smoothstep(vec2(0.0),vec2(0.004),edge)) * 0.065;
    vec3 n = normalize(vec3(slope.x,1.0,slope.y));
    // Geometry roughness filtering inspired by three.js lights_physical_fragment:
    // broaden reflections when neighbouring normals disagree at pixel scale.
    float variance = max(length(dFdx(n)), length(dFdy(n)));
    float rough = clamp(0.19 + 0.12*polish + 0.07*kiln + variance,0.16,0.55);
    float dist = clearance(p);
    float contact = (0.27+0.73*smoothstep(0.0,0.18,dist)) * (0.44+0.56*smoothstep(0.0,0.93,dist));
    vec3 clay = border ? vec3(0.018,0.104,0.078) : vec3(0.58,0.47,0.345);
    clay *= (0.78+0.16*kiln+0.12*cloud+0.17*(grain-0.5)) * (1.0-0.48*bevel);
    // Cold spill from the cases and warm bounce under the shop lights.
    float cold = exp2(-2.2*abs(p.y+3.45));
    float pools = exp2(-1.35*pow(abs(abs(p.x)-2.7),2.0));
    vec3 bounce = vec3(0.195,0.228,0.265) + vec3(0.045,0.22,0.39)*cold
                + vec3(0.15,0.094,0.046)*pools;
    // Broad, slanting bounce through the two fixed sidelights. Feather the
    // transom and the mullions with distance from the street.
    float travel = max(4.58-p.y,0.0);
    float window_x = p.x - travel*0.52;
    float frame = min(abs(abs(window_x)-1.075),abs(abs(window_x)-1.8625));
    float falloff = (1.0-smoothstep(2.55,2.78,abs(window_x))) * (1.0-smoothstep(3.9,5.3,travel));
    float light = smoothstep(0.024,0.06+0.026*travel,frame)*falloff;
    float clear_path = smoothstep(0.02,0.23,clearance(p-vec2(0.52,-1.0)*travel*0.36));
    bounce += daylight * vec3(0.86,0.49,0.19) * light * clear_path;
    vec3 view_dir = normalize(eye-shop);
    vec3 ray = reflect(-view_dir,n);
    float grazing = pow(1.0-clamp(dot(view_dir,n),0.0,1.0),3.0);
    vec3 reflection = reflected_light(p,ray.xz/max(ray.y,0.025),rough*1.25);
    float gloss = (0.44 + 1.8*grazing) * (1.0-rough) * (1.0-bevel);
    ALBEDO = clay * contact * 0.83;
    EMISSION = (clay*bounce + reflection*gloss) * contact;
    NORMAL = normalize(mat3(VIEW_MATRIX) * transpose(mat3(world_to_shop)) * n);
    ROUGHNESS = rough;
    SPECULAR = 0.21;
}
