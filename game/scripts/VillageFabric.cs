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

    // Key by the actual bolt, colour and repeat. Named and ambient characters
    // using the same swatch share the shader and the material across both LODs.
    private enum Textile { Twill, Canvas, Plaid, Knit, Denim, Print }
    private readonly record struct Swatch(Textile Textile, string Dye, float Scale, float Print = 0);
    private static readonly Dictionary<Swatch, ShaderMaterial> Materials = new();
    internal static void ClearCache() => Materials.Clear();

    internal static bool WearLayer(string prefix, string piece, string characterId, bool sheltered)
    {
        var clinic = prefix == "Naila" && sheltered && characterId == "naila";
        var workJacket = prefix == "Resident" && characterId != "police-duty-officer";
        return piece switch
        {
            "Apron" => characterId == "razilya",
            "Clinic" => clinic,
            "WorkJacket" => workJacket,
            "Coat" or "CoatSkirt" or "Sash" => !clinic && !workJacket,
            "Hat" when prefix is "Rinat" or "Alsu" => VillageSeason.Winter && !sheltered,
            "Hat" when prefix == "PhoneGuy" => !VillageSeason.Summer,
            "Cap" => VillageSeason.Summer,
            "Schoolbag" => characterId.StartsWith("resident-kid-", StringComparison.Ordinal),
            "WinterWrap" => VillageSeason.Winter && !sheltered && characterId != "police-duty-officer",
            _ => true
        };
    }

    private static Swatch Jacket(string prefix, string id, string? variation)
    {
        // The FAP, school and shop share Naila's rig, not her working clothes.
        // Choose by role before the fallback for a person out in the village.
        if (id == "razilya") return new(Textile.Knit, "e6d3ac", 2.45f, .18f);
        if (id == "school_staff") return new(Textile.Knit, "b28355", 2.45f, .18f);
        var summer = VillageSeason.Summer;
        var rain = VillageSeason.Autumn;
        var child = id.StartsWith("resident-kid-", StringComparison.Ordinal);
        return prefix switch
        {
            "Mansur" => new(Textile.Twill, variation ?? (summer ? "817054" : "695339"), 2f),
            "Gulsina" => new(Textile.Knit, variation ?? "794859", 2.45f, .18f),
            "TimurHazrat" => new(Textile.Twill, "164637", 2.25f),
            "Naila" => new(Textile.Knit, variation ?? "ab8359", 2.45f, .18f),
            "Alsu" => new(Textile.Twill, variation ?? (summer ? "b9634d" : "9f4f3d"), 2f),
            "Tamara" => new(Textile.Twill, variation ?? "33566b", 2f),
            "Rinat" => new(Textile.Plaid, variation ?? (summer ? "66858c" : "526880"), 1.6f),
            "PhoneGuy" => new(Textile.Twill, variation ?? (rain ? "96613c" : "405850"), child ? 3f : 2f),
            "Resident" when id != "police-duty-officer" =>
                new(summer ? Textile.Plaid : Textile.Twill, variation ?? "546450", summer ? 1.24f : 2f),
            _ => new(Textile.Twill, variation ?? "465969", 2f)
        };
    }

    internal static Material? ForPiece(string prefix, string id, string piece, int surface, string? dye = null)
    {
        if (surface == 1 && piece == "Skirt" && prefix == "Gulsina")
            return Get(new(Textile.Print, "37534c", 3f, .35f));
        // Secondary surfaces are the facing, the lining, fasteners, pocket
        // welts or shoe construction. They keep their individual finishes.
        if (surface != 0) return null;
        switch (piece)
        {
            case "Coat": case "CoatSkirt": case "Skirt": case "WorkJacket":
                return Get(Jacket(prefix, id, dye));
            case "Schoolbag":
                return Get(new(Textile.Twill, id switch
                {
                    "resident-kid-1" => "844e38", "resident-kid-2" => "385457", _ => "334560"
                }, 2.8f));
            case "Clinic":
                return Get(new(Textile.Twill, "bfd7ce", 2f));
            case "Apron":
                return Get(new(Textile.Canvas, "486d60", 2f));
            case "Scarf":
                return Get(new(Textile.Print, dye ?? "45555d", 3f, dye is null ? .60f : .45f));
            case "WinterWrap":
                return Get(new(Textile.Knit, dye ?? (prefix switch
                {
                    "Alsu" => "95513b", "Rinat" => "304453", "PhoneGuy" => "ad8049", _ => "877762"
                }), 2.45f, .18f));
            case "Cap":
                return Get(new(Textile.Twill, dye ?? "475665", 2f));
            case "Hat" when prefix == "Alsu":
                return Get(new(Textile.Knit, dye ?? "834338", 2.45f, .14f));
            case "Hat" when prefix is "PhoneGuy" or "Rinat":
                return Get(new(Textile.Knit, dye ?? (prefix == "PhoneGuy" ? "555e62" : "393f48"), 2.85f, .12f));
            case "Hat" when dye != null:
            case "Sash" when dye != null:
                return Get(new(Textile.Knit, dye, 2.7f, .1f));
            case "Trousers":
                var trousers = prefix switch
                {
                    "Mansur" => "3f403a", "Alsu" => "52718c", "Naila" => "394b50",
                    "Tamara" => "333a45", "Gulsina" => "383239", "Rinat" => "333f4d",
                    "PhoneGuy" => "4e4b45", _ => "303a42"
                };
                return Get(new(Textile.Denim, trousers, 2f,
                    prefix == "TimurHazrat" || id == "police-duty-officer" ? .23f : .06f));
            default: return null;
        }
    }

    private static ShaderMaterial Get(Swatch swatch)
    {
        if (Materials.TryGetValue(swatch, out var saved)) return saved;
        var material = new ShaderMaterial { Shader = Weave };
        var textile = swatch.Textile;
        var atlas = textile is Textile.Print or Textile.Knit or Textile.Denim
            ? "village_weaves" : "village_clothes";
        var patch = textile switch
        {
            Textile.Denim => new Vector2(.5f, .5f),
            Textile.Plaid => new Vector2(.5f, 0f),
            Textile.Knit => new Vector2(0f, .5f),
            Textile.Canvas => new Vector2(0f, .5f),
            _ => Vector2.Zero
        };
        material.SetShaderParameter("bolt", ResourceLoader.Load<Texture2D>($"res://assets/textures/painterly/{atlas}.png"));
        material.SetShaderParameter("print_scale", swatch.Scale);
        material.SetShaderParameter("print_weight", swatch.Print);
        material.SetShaderParameter("patch", patch);
        material.SetShaderParameter("dye", new Color(swatch.Dye));
        material.SetShaderParameter("checks", textile == Textile.Plaid ? 1f : 0f);
        Materials.Add(swatch, material);
        return material;
    }
}
