using Godot;

namespace Urman.Godot;

/// <summary>Eight shared window resources, independent of the number of houses.
///
/// VIS-041/VIS-096: one pane is one light node. The room's lamp, the curtain
/// mask, the frost and the winter sky all answer to the same surface, so a
/// window reads as glass with a room behind it by day and as the village's own
/// light source at night — never as a glowing rectangle. The authored lamp pair
/// (0.72 day / 1.20 night, K03) is unchanged; what changes is that daytime
/// emission additionally passes through <see cref="DayGain"/>, so the same lamp
/// cannot out-shine the winter daylight, and that no channel is ever allowed to
/// reach white (<see cref="EmissionCeiling"/>).
///
/// Frost is one texture reused with per-house UV variants and per-house density,
/// never eight unique painted panes (asset policy L10/L28).</summary>
public static class VillageWindowMaterials
{
    private const string ShaderSource = """
        shader_type spatial;
        render_mode diffuse_burley, specular_schlick_ggx;
        uniform sampler2D frost_map : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
        uniform sampler2D frost_normal : hint_normal, repeat_disable;
        uniform bool frost_normal_used = false;
        uniform vec4 room_color : source_color;
        uniform float television = 0.0;
        uniform float occupancy = 1.0;
        uniform float lamp_energy = 0.75;
        uniform float curtain_phase = 0.0;
        uniform float day_gain = 1.0;
        uniform float frost_strength = 0.75;
        uniform bool room_detail = true;
        uniform float emission_ceiling = 0.95;
        varying vec3 pane_eye;
        varying float pane_seed;
        void vertex() {
            // The kit rotates each pane, including side windows, with local +Z
            // outwards. Interpolate the eye vector before dividing by depth.
            pane_eye = vec3(0.0);
            if (room_detail) {
                vec3 eye = -(MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
                pane_eye = vec3(dot(eye, normalize(MODELVIEW_MATRIX[0].xyz)),
                                dot(eye, normalize(MODELVIEW_MATRIX[1].xyz)),
                                dot(eye, normalize(MODELVIEW_MATRIX[2].xyz)));
            }
            pane_seed = fract(dot(MODEL_MATRIX[3].xz, vec2(0.327, 0.583)) + curtain_phase);
        }
        void fragment() {
            // The painted frost has a heavy lower edge. Mirror horizontally
            // and warp inside the pane, keeping all four edges on the frame.
            vec2 fuv = clamp(UV, vec2(0.0), vec2(1.0));
            fuv.x = mix(fuv.x, 1.0 - fuv.x, step(0.5, pane_seed));
            fuv += fuv * (1.0 - fuv) * vec2(pane_seed - 0.5, curtain_phase * 0.11 - 0.32);
            vec4 frost = frost_strength > 0.0 ? texture(frost_map, fuv) : vec4(0.0);
            float rim = min(min(UV.x, 1.0-UV.x), min(UV.y, 1.0-UV.y));
            float ice = clamp((frost.a + (1.0 - smoothstep(0.0, 0.025, rim)) * 0.24)
                * frost_strength, 0.0, 0.9);

            float transmitted = 0.82;
            float cloth = 0.0;
            float sheen = 0.29;
            if (room_detail) {
                // Looking through a vertical opening: V increases downwards.
                // The cloth sits just inside the glass. The pool of lamplight
                // on the back wall shifts farther as the viewer walks by.
                vec2 ray = pane_eye.xy * vec2(-1.0, 0.70) / max(abs(pane_eye.z), 0.08);
                vec2 curtain = UV + ray * 0.11;
                vec2 wall = UV + ray * 0.85;
                vec2 lamp = (wall - vec2(0.24 + 0.52 * pane_seed, 0.42)) * vec2(1.1, 1.7);
                float glow = 1.0 / (1.0 + 2.8 * dot(lamp, lamp));
                float framing = smoothstep(0.0, 0.085, rim);
                float gather = curtain.y - 0.68;
                float slit = 0.32 - 0.33 * gather * gather + 0.09 * (pane_seed - 0.5);
                float side = abs(curtain.x - 0.47 - 0.06 * pane_seed);
                cloth = smoothstep(slit - 0.018, slit + 0.018, side);
                float pleat = (side - slit) * 55.0 + curtain_phase;
                float weave = sin(pleat) * (1.0 - smoothstep(1.3, 3.14, fwidth(pleat)));
                transmitted = mix(0.44 + 0.65 * glow, 0.53 + 0.25 * glow + 0.13 * weave, cloth);
                transmitted *= 0.70 + 0.30 * framing;
                float grazing = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
                sheen = 0.16 + 0.47 * grazing * grazing;
                transmitted *= 1.0 - 0.48 * grazing * grazing;
            } else {
                transmitted += 0.09 * sin(UV.x * 38.0 + curtain_phase);
            }
            // A household shares a lamp palette. A side room can be unlit,
            // and the television stays in one part of the house.
            float lit = mix(0.12, 1.0, smoothstep(0.12, 0.28, pane_seed));
            vec3 room = room_color.rgb;
            if (television > 0.0 && pane_seed > 0.68) {
                float tv = 0.64 + 0.14 * sin(1.43 * TIME + curtain_phase)
                    + 0.12 * smoothstep(0.3, 0.8, sin(3.21 * TIME + curtain_phase));
                room = mix(room, vec3(0.16, 0.42, 0.90) * tv, television);
            }
            room *= transmitted * occupancy * lit;
            vec3 warm = room * lamp_energy * day_gain * (1.0 - ice * 0.7);
            EMISSION = min(warm, vec3(emission_ceiling));
            // Keep sky and crystalline highlights in the daylight response.
            vec3 glass = mix(room * (0.13 + 0.14 * cloth), vec3(0.55, 0.68, 0.82), sheen);
            ALBEDO = mix(glass, frost.rgb, ice);
            ROUGHNESS = mix(0.14, 0.83, ice);
            SPECULAR = mix(0.61, 0.30, ice);
            if (frost_normal_used && frost_strength > 0.0) {
                // Frost is a relief on the pane, not a picture of relief: the
                // perturbation applies only where frost actually sits, so the clear
                // part of the glass keeps the flat specular of the authored pane.
                vec3 fn = texture(frost_normal, fuv).xyz * 2.0 - 1.0;
                fn.x *= 1.0 - 2.0 * step(0.5, pane_seed);
                NORMAL_MAP = normalize(vec3(fn.xy * 0.55, max(fn.z, 0.25))) * 0.5 + 0.5;
                NORMAL_MAP_DEPTH = ice;
            }
        }
        """;
    private static Shader? _shader;
    private static readonly string[] RoomColors = ["ffb55c", "ed9948", "ffcd7a", "ffc174", "ffa648", "ffc775", "efa363", "ffbb63"];
    private static readonly ShaderMaterial[] Materials = new ShaderMaterial[RoomColors.Length];
    private static VillageSeason.Setting _season;
    private static bool _night;
    private static bool _low;

    /// <summary>Authored lamp energies (K03). Read as the source values, they are
    /// the pair the A/B has to keep; the day value additionally carries
    /// <see cref="DayGain"/>.</summary>
    public const float DayLampEnergy = .72f;
    public const float NightLampEnergy = 1.20f;
    /// <summary>Daytime self-glow of a lit pane, as a fraction of its lamp energy.
    /// A warm pane in winter daylight must not compete with the sun; low winter light leaves
    /// a visible amber core in the pane while frost stays blue.</summary>
    public static float DayGain => VillageSeason.Scene == VillageSeason.Setting.Still ? .18f : .80f;
    /// <summary>Per-channel emission cap. No pane is allowed to reach white
    /// (VIS-096: "no full-white emission").</summary>
    public const float EmissionCeiling = .95f;

    /// <summary>Optional relief map for the frost (asset request HOUSE-W01 in
    /// <c>docs/urman_knowledge_base/art/asset_requests/HOUSE.md</c>). The slot is
    /// wired and the toggle is off until the file exists, so today's picture is
    /// exactly the picture before this change: no shader path is declared that the
    /// repository cannot feed.</summary>
    public const string FrostNormalPath = "res://assets/textures/painterly/frost_window_v1_normal.png";

    public static ShaderMaterial For(string stableId)
    {
        SetNight(_night);
        var index = (int)(TimberHomeStyle.StableHash(stableId) % Materials.Length);
        if (Materials[index] is { } cached) return cached;
        var material = new ShaderMaterial { Shader = _shader ??= new Shader {Code=ShaderSource} };
        ConfigureRoom(material, index);
        material.SetShaderParameter("curtain_phase", index * 0.83f);
        material.SetShaderParameter("emission_ceiling", EmissionCeiling);
        material.SetShaderParameter("frost_map", ResourceLoader.Load<Texture2D>("res://assets/textures/painterly/frost_window_v1_albedo.png"));
        // Relief slot is wired but stays off until the map exists (asset request
        // HOUSE-W01): a declared shader path with no file would change the picture
        // silently through a default normal, and the visual reset must not depend
        // on an unfinished asset.
        if (ResourceLoader.Exists(FrostNormalPath)
            && ResourceLoader.Load<Texture2D>(FrostNormalPath) is { } relief)
        {
            material.SetShaderParameter("frost_normal", relief);
            material.SetShaderParameter("frost_normal_used", true);
        }
        return Materials[index] = material;
    }

    private static void ConfigureRoom(ShaderMaterial material, int index)
    {
        var color = (_season, index) switch
        {
            (VillageSeason.Setting.Still or VillageSeason.Setting.Tea, 3) => "fff4de",
            (VillageSeason.Setting.Still or VillageSeason.Setting.Tea, 5) => "ffe3b0",
            _ => RoomColors[index]
        };
        var occupied = VillageSeason.Summer
            ? index is 1 or 7 ? .055f : index == 2 ? .46f : .91f
            : index == 7 ? .32f : 1f;
        material.SetShaderParameter("room_color", Color.FromHtml(color));
        material.SetShaderParameter("television", VillageSeason.Summer && index == 6 ? .96f : 0f);
        material.SetShaderParameter("occupancy", occupied);
        material.SetShaderParameter("room_detail", !_low);
        material.SetShaderParameter("lamp_energy", _night ? NightLampEnergy : DayLampEnergy);
        material.SetShaderParameter("day_gain", _night ? 1f : DayGain);
        material.SetShaderParameter("frost_strength", VillageSeason.Winter ? .60f + (index % 5) * .07f : 0f);
    }

    public static void SetNight(bool night)
    {
        // The fixed cache survives returning to the menu and loading another season.
        if (_night == night && _low == GraphicsQuality.Low && _season == VillageSeason.Scene) return;
        _night = night;
        _low = GraphicsQuality.Low;
        _season = VillageSeason.Scene;
        for (var index = 0; index < Materials.Length; index++)
            if (Materials[index] is { } material) ConfigureRoom(material, index);
    }

    // Called only after the scene is freed. Production shares this fixed cache
    // across new games instead of repeatedly constructing window resources.
    public static void ClearCacheForHeadlessTests() => ResetCache();

    /// <summary>
    /// Release cached pane materials and their shared shader during final Studio
    /// shutdown. Call only after the world is freed, so no live node still holds
    /// these resources.
    /// </summary>
    internal static void ReleaseForFinalShutdown()
    {
        foreach (var material in Materials)
        {
            if (GodotObject.IsInstanceValid(material)) material.Dispose();
        }
        if (GodotObject.IsInstanceValid(_shader)) _shader.Dispose();
        ResetCache();
    }

    private static void ResetCache()
    {
        Array.Clear(Materials);
        _shader = null;
        _night = _low = false;
        _season = default;
    }
}
