shader_type spatial;
render_mode ambient_light_disabled;

uniform mat4 world_to_rack;
uniform vec2 lip;
uniform sampler2D label_map : source_color, filter_linear_mipmap_anisotropic;
uniform float finish;
uniform bool chilled;
varying vec3 rack;
varying vec3 rack_normal;
varying vec3 to_view;

void vertex() {
    mat4 local = world_to_rack * MODEL_MATRIX;
    rack = (local*vec4(VERTEX,1.0)).xyz;
    rack_normal = mat3(local)*NORMAL;
    to_view = (world_to_rack*INV_VIEW_MATRIX[3]).xyz-rack;
}

void fragment() {
    vec3 n = normalize(rack_normal);
    vec3 v = normalize(to_view);
    vec3 print_color = texture(label_map,UV).rgb;
    float height = max(0.0,rack.y-lip.x);
    float depth = max(0.0,lip.y-rack.z);
    float foot = 0.39+0.61*smoothstep(0.0,0.044,height);
    float open = exp2(-5.3*depth);
    float occlusion = foot*(0.17+0.83*open);
    vec3 strip = chilled ? vec3(0.61,0.88,1.20) : vec3(1.0,0.78,0.51);
    vec3 light_dir = normalize(vec3(0.0,0.39-height,0.095+depth));
    float face = max(0.0,dot(n,light_dir));
    float light = (0.32+0.68*face)*(0.58+1.4*height);
    float shine = max(dot(n,normalize(light_dir+v)),0.0);
    float gloss = pow(shine,mix(74.0,9.0,finish))*(1.0-finish);
    vec3 fill = vec3(0.18,0.21,0.25)+strip*light;
    ALBEDO = print_color * occlusion * 0.76;
    EMISSION = (print_color*fill+strip*gloss*0.49)*occlusion;
    ROUGHNESS = clamp(finish+0.4*length(fwidth(n)),0.19,0.88);
    SPECULAR = 0.33;
}
