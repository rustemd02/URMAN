using Godot;

namespace Urman.Godot;

// The same loose print appears on the box, in hand and at the kitchen table.
// The album texture, mounted page and observation fact stay independent.
internal static class WaterPrint
{
    internal const string TideMark = """
        uniform float spread : hint_range(0.0, 1.0) = 1.0;
        uniform bool dried = false;
        uniform bool in_album = false;

        vec3 damp_paper(vec3 ink, vec2 uv, out float wet) {
            // Leave a narrow unprinted edge. It makes the waterline visible
            // even where it crosses the child's dark coat.
            vec2 cut = min(uv, 1.0 - uv) * vec2(1.5, 1.0);
            float margin = in_album ? 0.036 : 0.023;
            ink = mix(vec3(0.88, 0.84, 0.74), ink, smoothstep(margin, margin + 0.006, min(cut.x, cut.y)));
            // Before the encounter the loose sheet is dry. The album's
            // return animation starts with a small bead already on the edge.
            if (!in_album && spread <= 0.0) {
                wet = 0.0;
                return ink;
            }
            // A tide mark wicks inward from the two cut edges of the paper.
            vec2 p = (vec2(1.0) - uv) * vec2(1.5, 1.0);
            float radius = length(p * vec2(0.82, 1.12));
            float reach = mix(0.075, in_album ? 0.385 : 0.335, spread);
            float line = radius - reach + 0.014 * sin(p.x * 47.0 + p.y * 22.0)
                + 0.006 * cos(p.y * 126.0) + 0.002 * sin(p.x * 355.0);
            wet = 1.0 - smoothstep(-0.013, 0.008, line);
            float edge = 1.0 - smoothstep(0.001, in_album ? 0.014 : 0.009, abs(line));
            if (in_album) {
                vec3 stain = ink * mix(vec3(1.0), vec3(0.24, 0.37, 0.46), wet);
                // Follow the curved meniscus as the print tilts towards the sky.
                float glint = 1.0 - smoothstep(0.02, 0.15, abs(p.x - reach * mix(1.05, 0.48, spread)));
                stain = mix(stain, vec3(0.76, 0.88, 0.98), edge * (0.24 + 0.64 * glint));
                vec2 bead = (p - vec2(0.095, 0.165 - 0.082 * spread)) / vec2(0.022, 0.027);
                float drop = 1.0 - smoothstep(0.82, 1.04, length(bead));
                float gleam = 1.0 - smoothstep(0.12, 0.52, length(bead - vec2(0.28, 0.39)));
                return mix(stain, stain * 0.45 + vec3(0.61, 0.78, 0.93) * (gleam + 0.23 * max(-bead.y, 0.0)), drop * wet);
            }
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

        // The journal draws its mounting corners, paper and lettering on the same canvas.
        uniform ivec2 print_size;
        uniform sampler2D paper_fibers : source_color, filter_linear_mipmap, repeat_enable;
        uniform bool paper_surface = false;
        void fragment() {
            if (paper_surface || textureSize(TEXTURE, 0) == print_size) {
                float wet;
                vec3 print_ink = damp_paper(COLOR.rgb, UV, wet);
                if (paper_surface) {
                    vec3 stock = texture(paper_fibers, UV * vec2(1.875, 1.25)).rgb;
                    vec3 fiber = clamp(stock / vec3(0.90, 0.87, 0.79), vec3(0.84), vec3(1.16));
                    print_ink *= mix(vec3(1.0), fiber, 0.10);
                    float paper_light = smoothstep(0.60, 0.82, dot(print_ink, vec3(0.2126, 0.7152, 0.0722)));
                    float edge = min(min(UV.x, 1.0 - UV.x), min(UV.y, 1.0 - UV.y));
                    float rim = 1.0 - smoothstep(0.002, 0.018, edge);
                    float room_light = 1.0 - smoothstep(0.18, 0.75, UV.x + UV.y * 0.75);
                    print_ink = mix(print_ink, vec3(1.0, 0.96, 0.88), rim * room_light * paper_light * 0.055);
                }
                COLOR.rgb = dried ? print_ink : print_ink + wet * vec3(0.028, 0.038, 0.046);
            }
        }
        """;

    private static ShaderMaterial? _dryPaper;

    internal static ShaderMaterial CloseUpMaterial(bool dried = false)
    {
        if (dried && GodotObject.IsInstanceValid(_dryPaper)) return _dryPaper!;
        var material = new ShaderMaterial { Shader = new Shader { Code = CloseUp } };
        if (JournalUi.PhotoBookFrontTexture("P-WATER") is { } print)
            material.SetShaderParameter("print_size", new Vector2I(print.GetWidth(), print.GetHeight()));
        material.SetShaderParameter("dried", dried);
        if (dried) _dryPaper = material;
        return material;
    }

    internal static ShaderMaterial HeldPrint(bool tideMark)
    {
        var paper = (ShaderMaterial)CloseUpMaterial(dried: true).Duplicate();
        paper.SetShaderParameter("spread", tideMark ? 1f : 0f);
        if (ResourceLoader.Exists(JournalUi.LeafStock) && ResourceLoader.Load<Texture2D>(JournalUi.LeafStock) is { } stock)
        {
            paper.SetShaderParameter("paper_fibers", stock);
            paper.SetShaderParameter("paper_surface", true);
        }
        return paper;
    }

    internal static MeshInstance3D? Create(bool returning = false)
    {
        if (JournalUi.PhotoBookFrontTexture("P-WATER") is not { } front) return null;
        var paper = new ShaderMaterial { Shader = new Shader { Code = Paper } };
        paper.SetShaderParameter("front", front);
        if (returning) paper.SetShaderParameter("in_album", true);
        return new MeshInstance3D
        {
            Name = "WaterPrint",
            Mesh = new QuadMesh { Size = new(.1494f, .0994f) },
            MaterialOverride = paper,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
    }
}
