using Godot;

namespace Urman.Godot;

internal static class VillageFabric
{
    // One fabric lookup. Gradients are measured before wrapping the local pattern
    // so the atlas does not flash a distant mip at every repeat.
    private static readonly Shader Weave = new()
    {
        Code = """
            shader_type spatial;
            render_mode cull_disabled, diffuse_burley;
            uniform sampler2D bolt : source_color, filter_linear_mipmap;
            uniform vec2 patch;
            uniform vec3 dye : source_color;
            uniform float checks;
            uniform float print_scale;
            uniform float print_weight;
            void fragment() {
                vec2 st = UV * print_scale;
                vec2 uv = patch + .015 + .47 * fract(st);
                vec3 yarn = textureGrad(bolt, uv, .47*dFdx(st), .47*dFdy(st)).rgb;
                float thread = clamp(dot(yarn, vec3(.27,.58,.15)) * 29.0, .45, 1.55);
                vec3 base = dye * mix(vec3(.58 + .42*thread), .27 + 1.42*yarn, checks);
                ALBEDO = mix(base, yarn * 1.23, print_weight);
                ROUGHNESS = .87;
                SPECULAR = .19;
                RIM = .12;
                RIM_TINT = .65;
            }
            """
    };

    internal static ShaderMaterial Create(string name, string garment, string? variation)
    {
        var denim = garment == "denim";
        var check = garment == "jacket" && name is "Rinat" or "PhoneGuy";
        var color = garment switch
        {
            "denim" => name == "Alsu" ? "506782" : name == "Naila" ? "3b4552" : "303a42",
            "scarf" => "6d3445",
            _ => variation ?? name switch
            {
                "Mansur" => "224e49", "Gulsina" => "81525e", "Naila" => "b8905a",
                "Alsu" => "8c4048", "Tamara" => "355b74", "Rinat" => "858b9d",
                "PhoneGuy" => "a28470", _ => "465969"
            }
        };
        var material = new ShaderMaterial { Shader = Weave };
        bool scarf = garment == "scarf";
        bool knit = !denim && !scarf && name is "Gulsina" or "Naila";
        bool bomber = name == "Alsu" && !denim;
        var atlas = scarf || knit || bomber || denim ? "village_weaves" : "village_clothes";
        material.SetShaderParameter("bolt", ResourceLoader.Load<Texture2D>($"res://assets/textures/painterly/{atlas}.png"));
        material.SetShaderParameter("print_scale", scarf ? 6.7f : check ? 1.65f : knit ? 2.45f : 2f);
        material.SetShaderParameter("print_weight", scarf ? 1f : bomber ? .65f : denim ? .23f : knit ? .26f : 0f);
        material.SetShaderParameter("patch", denim ? new Vector2(.5f,.5f) : check || bomber
            ? new Vector2(.5f,0f) : knit ? new Vector2(0f,.5f) : Vector2.Zero);
        material.SetShaderParameter("dye", new Color(color));
        material.SetShaderParameter("checks", check ? 1f : 0f);
        return material;
    }
}
