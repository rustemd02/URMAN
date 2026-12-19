using Godot;

namespace Urman.Godot;

// Only the loose print at the river and the first return use this surface.
// The album texture, mounted page and observation fact stay independent.
internal static class WaterPrint
{
    private const string Paper = """
        shader_type spatial;
        uniform sampler2D front : source_color, filter_linear_mipmap, repeat_disable;

        void fragment() {
            vec3 ink = texture(front, UV).rgb;
            // A tide mark wicks inward from the two cut edges of the paper.
            vec2 p = (vec2(1.0) - UV) * vec2(1.5, 1.0);
            float radius = length(p * vec2(0.82, 1.12));
            float line = radius - 0.258 + 0.014 * sin(p.x * 47.0 + p.y * 22.0)
                + 0.006 * cos(p.y * 126.0) + 0.002 * sin(p.x * 355.0);
            float wet = 1.0 - smoothstep(-0.013, 0.008, line);
            float edge = 1.0 - smoothstep(0.001, 0.009, abs(line));
            vec3 tint = mix(vec3(1.0), vec3(0.42, 0.50, 0.56), wet);
            ALBEDO = ink * tint * (1.0 - 0.28 * edge);
            ROUGHNESS = mix(0.92, 0.19, wet);
            SPECULAR = mix(0.18, 0.52, wet);
            EMISSION = ALBEDO * 0.12;
        }
        """;

    internal static MeshInstance3D? Create()
    {
        if (JournalUi.PhotoBookFrontTexture("P-WATER") is not { } front) return null;
        var paper = new ShaderMaterial { Shader = new Shader { Code = Paper } };
        paper.SetShaderParameter("front", front);
        return new MeshInstance3D
        {
            Name = "WaterPrint",
            Mesh = new QuadMesh { Size = new(.1494f, .0994f) },
            MaterialOverride = paper,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
    }
}
