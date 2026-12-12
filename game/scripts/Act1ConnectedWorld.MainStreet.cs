using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private static Material MainStreetPavement()
    {
        var pavement = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_disabled;
            uniform bool autumn;
            varying vec3 at;
            void vertex() {
                at = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz;
            }
            """ + RiverNoise + """
            void fragment() {
                vec2 p = at.xz;
                float coarse = grain(p * 1.65);
                float fine = grain(p * 52.);
                float grit = mix(fine,.5,smoothstep(3.,16.,length(VERTEX)));
                float weather = grain(p * vec2(.72,.26));
                float lateral = abs(UV.x - .5) * 4.5;
                float wheel = 1. - smoothstep(.08,.38,abs(lateral - .79 + .06*sin(p.y*.54)));
                float edge = smoothstep(1.65,2.25,lateral + .22*(coarse-.5) + .13*grit);
                float dirt = max(edge,1.-smoothstep(-54.,-49.,p.y + coarse));
                vec3 tar = mix(vec3(.048,.052,.054),vec3(.118,.115,.106),weather);
                tar *= (.63 + .42*coarse + .34*grit) * (1.-.19*wheel);
                vec3 gravel = mix(vec3(.12,.085,.054),vec3(.32,.259,.175),coarse*.65 + grit*.35);
                float wet = autumn ? .32 + .6*smoothstep(.48,.75,weather) : 0.;
                ALBEDO = mix(tar,gravel,dirt) * (1.-wet*.45);
                ROUGHNESS = mix(.84-.1*wheel,.31,wet) + .06*grit;
                SPECULAR = .29;
            }
            """ } };
        pavement.SetShaderParameter("autumn", VillageSeason.Autumn);
        return pavement;
    }
}
