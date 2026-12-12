using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private Shader? _bathTimber;

    // Grain follows the actual cut. The two boards are sampled at different
    // scales, so the softer fibres do not repeat with the mineral streaks.
    // The local contact falloff stays in place when the whole parcel moves.
    private ShaderMaterial BathTimber(string tint, float finish, int cut)
    {
        _bathTimber ??= new Shader { Code = """
            shader_type spatial;
            render_mode diffuse_burley;
            uniform sampler2D fibres : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
            uniform sampler2D streaks : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
            uniform vec4 tone : source_color;
            uniform float finish;
            uniform int cut;
            varying vec3 local_pos;
            varying vec3 face;
            void vertex() {
                local_pos = VERTEX;
                face = NORMAL;
            }
            void fragment() {
                vec3 p = local_pos;
                vec3 n = abs(face);
                vec2 uv = UV;
                float shade = 1.0;
                if (cut == 0 || cut == 1) {
                    // Horizontal dry lining, vertical wet lining and the
                    // lengthwise top faces of the slats.
                    bool dry = cut == 0;
                    vec2 wall = vec2(n.x > n.z ? p.z : p.x, p.y);
                    uv = n.y > .65 ? p.xz : (dry ? wall.yx : wall);
                    float course = floor(uv.x * (dry ? 6.66667 : 7.0));
                    uv.y += sin(course * 41.3) * .79;
                    float end = min(p.y, 2.55-p.y);
                    float corner = n.x > n.z ? min(p.z + (dry ? -.42 : 2.4), (dry ? 2.4 : .28)-p.z) : 1.9-abs(p.x);
                    shade = mix(.49,1.,smoothstep(.0,.32,min(end,corner)));
                    if (!dry && n.y > .7 && p.y > .85 && p.y < .89) {
                        float d = min(length(p.xz-vec2(1.59,-.98))-.14,length(p.xz-vec2(1.61,-1.85))-.16);
                        shade *= mix(.24,1.,smoothstep(-.02,.08,d));
                    }
                } else if (cut == 2) {
                    uv = p.zy;
                    shade = mix(.68,1.,smoothstep(0.,.17,.55-abs(p.z)));
                }
                vec3 soft = texture(fibres,uv * vec2(.93,.51)).rgb;
                vec3 old = texture(streaks,uv * vec2(1.04,.63)).rgb;
                float pore = dot(old,vec3(.30,.54,.16));
                float grain = clamp(.53 + (pore-.24)*1.46 + .55*soft.g, .24, 1.19);
                ALBEDO = tone.rgb * grain * shade;
                ROUGHNESS = clamp(finish + (pore-.25)*.37,.19,.92);
                SPECULAR = .32;
            }
            """ };
        var material = new ShaderMaterial { Shader = _bathTimber };
        material.SetShaderParameter("fibres",MunchaTexture("wood_bath_light_v1_albedo", true));
        material.SetShaderParameter("streaks",MunchaTexture("urman_w01_v01_basecolor", true));
        material.SetShaderParameter("tone",new Color(tint));
        material.SetShaderParameter("finish",finish);
        material.SetShaderParameter("cut",cut);
        return material;
    }
}
