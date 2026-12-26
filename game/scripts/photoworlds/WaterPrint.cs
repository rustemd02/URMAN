using Godot;

namespace Urman.Godot;

// The same loose print appears on the box, in hand and at the kitchen table.
// The album texture, mounted page and observation fact stay independent.
internal static class WaterPrint
{
    internal const string TideMark = """
        uniform float spread : hint_range(0.0, 1.0) = 1.0;
        uniform bool dried = false;

        vec3 damp_paper(vec3 ink, vec2 uv, out float wet) {
            // Leave a narrow unprinted edge. It makes the waterline visible
            // even where it crosses the child's dark coat.
            vec2 cut = min(uv, 1.0 - uv) * vec2(1.5, 1.0);
            ink = mix(vec3(0.88, 0.84, 0.74), ink, smoothstep(0.023, 0.029, min(cut.x, cut.y)));
            // A tide mark wicks inward from the two cut edges of the paper.
            vec2 p = (vec2(1.0) - uv) * vec2(1.5, 1.0);
            float radius = length(p * vec2(0.82, 1.12));
            float line = radius - mix(0.075, 0.335, spread) + 0.014 * sin(p.x * 47.0 + p.y * 22.0)
                + 0.006 * cos(p.y * 126.0) + 0.002 * sin(p.x * 355.0);
            wet = 1.0 - smoothstep(-0.013, 0.008, line);
            float edge = 1.0 - smoothstep(0.001, 0.009, abs(line));
            vec3 tint = mix(vec3(1.0), dried ? vec3(0.94, 0.89, 0.78) : vec3(0.40, 0.49, 0.55), wet);
            return ink * tint * (1.0 - 0.38 * edge);
        }
        """;

    private const string Paper = "shader_type spatial;\n" + TideMark + """

        uniform sampler2D front : source_color, filter_linear_mipmap, repeat_disable;
        void fragment() {
            float wet;
            ALBEDO = damp_paper(texture(front, UV).rgb, UV, wet);
            ROUGHNESS = mix(0.92, 0.19, wet);
            SPECULAR = mix(0.18, 0.52, wet);
            EMISSION = ALBEDO * 0.12;
        }
        """;

    private const string CloseUp = "shader_type canvas_item;\n" + TideMark + """

        void fragment() {
            float wet;
            vec3 print_ink = damp_paper(COLOR.rgb, UV, wet);
            COLOR.rgb = dried ? print_ink : print_ink + wet * vec3(0.028, 0.038, 0.046);
        }
        """;

    private static ShaderMaterial? _dryPaper;
    internal static ShaderMaterial CloseUpMaterial(bool dried = false)
    {
        if (dried && GodotObject.IsInstanceValid(_dryPaper)) return _dryPaper!;
        var material = new ShaderMaterial { Shader = new Shader { Code = CloseUp } };
        material.SetShaderParameter("dried", dried);
        if (dried) _dryPaper = material;
        return material;
    }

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
