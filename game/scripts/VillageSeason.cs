using Godot;

namespace Urman.Godot;

/// <summary>Presentation only. A single choice before building the world leaves quests,
/// time-of-day triggers and saves on their authored timeline.</summary>
internal static class VillageSeason
{
    internal enum Setting { Winter, Still, Tea, Lanterns }
    internal enum Lighting { Story, Day, Night }
    internal static Setting Scene { get; set; }
    internal static Lighting Light { get; set; }
    internal static bool Winter => Scene == Setting.Winter;
    internal static bool Summer => Scene is Setting.Still or Setting.Tea;
    internal static bool Cozy => Scene == Setting.Tea;
    internal static bool Autumn => Scene == Setting.Lanterns;
    internal static bool Night => Light == Lighting.Night;
    internal static bool Day => Light == Lighting.Day;
    internal static bool Automatic => Light == Lighting.Story;
    internal static bool IsNight(bool storyNight) => Automatic ? storyNight : Night;

    static VillageSeason()
    {
        if (OS.GetEnvironment("URMAN_PROTECTED_RUN") != "1") return;
        Scene = OS.GetEnvironment("URMAN_SEASON") switch
        {
            "summer" => Setting.Still, "cozy" => Setting.Tea, "autumn" => Setting.Lanterns,
            _ => Setting.Winter
        };
        Light = OS.GetEnvironment("URMAN_LIGHT") switch
        {
            "day" => Lighting.Day, "night" => Lighting.Night, _ => Lighting.Story
        };
    }

    internal static (string color, string surface) Thaw(string color, string surface) => surface switch
    {
        "snow_ground" => (Autumn ? "a47a46" : "84984c", "grass"),
        "snow_grass" => (Autumn ? "bd8c48" : "668644", "grass"),
        "snow_road" when color is "cdd6dd" or "929ea6" => (Autumn ? "68503f" : "766249", "wet_road"),
        "snow_road" => (Autumn ? "987453" : "bca481", "wet_road"),
        "snow_trampled" when color is "e3e9ee" or "b9c4ce" => (Autumn ? "917158" : "ab8e68", "wet_road"),
        "snow_trampled" => (Autumn ? "886343" : "af926c", "earth"),
        "snow_roof" => ("5e6566", "roof_metal"),
        "ice" => ("505956", "wet_ground"),
        _ => (color, surface)
    };

    // Retain bark, UVs and the needle silhouette. Reuse the imported atlas
    // and turn the pale snow patches into sunlit needles, once per LOD.
    internal static Mesh Pine(Mesh source)
    {
        if (Winter) return source;
        var copy = (Mesh)source.Duplicate();
        var shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_disabled;
            uniform sampler2D atlas : source_color, filter_linear_mipmap, repeat_enable;
            void fragment() {
                vec4 texel = texture(atlas, UV);
                float frost = smoothstep(.08, .58, min(texel.b, texel.g));
                vec3 tips = vec3(.09,.23,.095) * (.55 + texel.g);
                ALBEDO = mix(texel.rgb * vec3(.68,1.08,.72), tips, frost);
                ROUGHNESS = .87;
                SPECULAR = .13;
                ALPHA = texel.a;
                ALPHA_SCISSOR_THRESHOLD = .45;
            }
            """ };
        for (int i = 0; i < copy.GetSurfaceCount(); i++)
        {
            if (source.SurfaceGetMaterial(i) is not BaseMaterial3D { AlbedoTexture: { } texture }) continue;
            var material = new ShaderMaterial { Shader = shader };
            material.SetShaderParameter("atlas", texture);
            copy.SurfaceSetMaterial(i, material);
        }
        return copy;
    }

    internal static void ClearSnowLayers(Node root)
    {
        if (Winter) return;
        foreach (var node in root.FindChildren("*Snow*", "Node3D", true, false))
        {
            var name = node.Name.ToString();
            if (name.Contains("RoofSnow") || name.Contains("SnowCap") || name.Contains("PorchSnow")
                || name.Contains("BenchSnow") || name.Contains("SnowRidge") || name.Contains("SnowLip"))
                ((Node3D)node).Hide();
        }
        foreach (var node in root.FindChildren("*Icicle*", "Node3D", true, false)) ((Node3D)node).Hide();
    }

    internal static AtmosphereProfile Exterior(bool storyNight) =>
        Dress(AtmosphereProfiles.Get(AtmosphereProfiles.ResolveZoneProfileId("village_day", storyNight)!), storyNight);

    internal static AtmosphereProfile Dress(AtmosphereProfile zone, bool storyNight)
    {
        if (Winter && Automatic) return zone;
        bool night = IsNight(storyNight);
        if (Winter)
            return AtmosphereProfiles.Get(AtmosphereProfiles.ResolveZoneProfileId("village_day", night)!);

        // A low layer catches the light along the road. Keep the sky and the
        // first few metres clear without adding a volumetric fog pass.
        var p = zone with
        {
            SnowCoverage = 0, SnowSparkle = 0, SnowTintStrength = 0, FlakeBudget = 0, BlizzardFlakeBudget = 0,
            SmokeOpacity = Autumn ? .32f : .08f, AmbientSky = 0, Exposure = night ? 1.12f : 1.04f,
            FogHeight = Autumn ? 1.55f : .9f, FogHeightDensity = Autumn ? .028f : .008f,
            FogAerial = night ? .24f : .45f, FogSkyAffect = Autumn ? .65f : .32f,
            FogSunScatter = night ? .01f : .09f, SunAngleMax = 1.6f, SunCurve = .12f,
            GroundBottom = new Color("181c25"), ShadowOpacity = night ? .64f : .84f
        };
        if (night) return p with
        {
            AmbientEnergy = Autumn ? .48f : Cozy ? .39f : .43f, AmbientColor = new Color(Cozy ? "8388bc" : "678a9f"),
            FogColor = new Color(Autumn ? "496273" : Cozy ? "373d62" : "264051"),
            FogDensity = Autumn ? .049f : .021f,
            SkyTop = new Color("0d142f"), SkyHorizon = new Color(Cozy ? "b46268" : "456787"),
            GroundHorizon = new Color("293947"), Cover = new Color(.26f,.34f,.52f,.54f),
            SunColor = new Color("b0d7ff"), SunEnergy = Autumn ? .49f : .36f, SunRotation = new Vector3(-32,-42,0)
        };
        if (Autumn) return p with
        {
            AmbientEnergy = .64f, AmbientColor = new Color("9ba5b2"),
            FogColor = new Color("a39389"), FogDensity = .041f,
            SkyTop = new Color("525d73"), SkyHorizon = new Color("ffbf8e"),
            GroundHorizon = new Color("8f7160"), Cover = new Color(.92f,.77f,.65f,.78f),
            SunColor = new Color("ffb265"), SunEnergy = 1.32f, SunRotation = new Vector3(-17,-34,0)
        };
        if (Cozy) return p with
        {
            AmbientEnergy = .61f, AmbientColor = new Color("a89ab6"),
            FogColor = new Color("bc806c"), FogDensity = .014f,
            SkyTop = new Color("526499"), SkyHorizon = new Color("ffb567"),
            GroundHorizon = new Color("955851"), Cover = new Color(1f,.71f,.55f,.68f),
            SunColor = new Color("ffac56"), SunEnergy = 1.98f, SunRotation = new Vector3(-11,-37,0)
        };
        return p with
        {
            AmbientEnergy = .60f, AmbientColor = new Color("89aaa5"),
            FogColor = new Color("a3b8ad"), FogDensity = .018f,
            SkyTop = new Color("32657b"), SkyHorizon = new Color("f6efc5"),
            GroundHorizon = new Color("778371"), Cover = new Color(.83f,.90f,.83f,.54f),
            SunColor = new Color("ffe6ad"), SunEnergy = 1.48f, SunRotation = new Vector3(-29,-47,0)
        };
    }

    internal static void LightPhoto(global::Godot.Environment sky, DirectionalLight3D? sun, bool storyNight)
    {
        if (Winter && IsNight(storyNight) == storyNight) return;
        var p = Exterior(storyNight);
        AgentBAct1ExteriorLayer.ApplyExteriorLight(sky, sun, p);
        if (sky.Sky?.SkyMaterial is ProceduralSkyMaterial material)
        {
            material.SkyTopColor = p.SkyTop;
            material.SkyHorizonColor = p.SkyHorizon;
            material.SkyCoverModulate = p.Cover;
            material.GroundBottomColor = p.GroundBottom;
            material.GroundHorizonColor = p.GroundHorizon;
            material.SunAngleMax = IsNight(storyNight) ? 0f : p.SunAngleMax;
        }
    }
}
