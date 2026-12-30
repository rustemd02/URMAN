using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Urman.Core.Persistence;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private static void PlaceTeaTable(List<Transform3D> tables, Vector3 p, Basis basis)
    {
        float Height(float x, float z)
        {
            var sample = p + basis * new Vector3(x, 0, z);
            return AgentBAct1HeightField.CollisionGround(sample.X, sample.Z);
        }
        float low = Height(0, 0), high = low;
        foreach (var side in new[] { -1f, 1f })
        foreach (var z in new[] { -.31f, .31f, .76f })
        {
            var y = Height(.56f * side, z);
            low = Mathf.Min(low, y);
            high = Mathf.Max(high, y);
        }
        if (high - low > .14f) return;
        p.Y = low - .015f;
        tables.Add(new(basis, p));
    }

    private static readonly Vector3 TeaLamp = new(.49f, .768f, -.21f);
    private static readonly Vector3 TeaUrn = new(-.35f, .771f, -.07f);
    private const float UrnScale = 1.16f;

    private static void BuildOutdoorTea(SeasonGardens garden, List<Transform3D> tables)
    {
        // Bake one table by material and share the surfaces. The individual
        // handles, legs and crockery need no per-piece nodes in the live world.
        var source = new Node3D { Name = "TeaSettingSource" };
        garden.AddChild(source);
        var wood = RuralPropMaterials.Surface("wood");
        RuralPropGeometry.Block(source, "Table", new(1.32f,.048f,.8f), new(0,.74f,0), wood);
        foreach (var side in new[] { -1f, 1f })
        {
            foreach (var end in new[] { -1f, 1f })
                RuralPropGeometry.Block(source, "Leg", new(.065f,.72f,.065f), new(side * .56f,.36f,end * .31f), wood);
            RuralPropGeometry.Block(source, "Brace", new(.05f,.09f,.64f), new(side * .56f,.59f,0), wood);
            RuralPropModels.Stool(source, "Stool", new(side * .32f, 0, side > 0 ? .66f : .71f))
                .RotationDegrees = new(0, side * 13f, 0);
        }
        var linen = new ShaderMaterial { Shader = new Shader { Code = TeaClothShader } };
        var climate = VillageSeason.Exterior(false);
        linen.SetShaderParameter("wind_xz", climate.WindDirection
            * Mathf.Clamp(climate.WindSpeed / AtmosphereProfiles.AuthoredWindSpeed, 0f, 1f));
        garden.BindLinen(linen);
        RuralPropGeometry.Part(source, "Linen", RuralPropGeometry.DrapedCloth(1.32f,.8f,.20f),
            new(0,.768f,0), linen);
        RuralPropModels.Samovar(source, "Samovar", TeaUrn).Scale = Vector3.One * UrnScale;
        RuralPropModels.Teapot(source, "Teapot", new(.09f,.77f,-.15f)).RotationDegrees = new(0,-29,0);
        var china = RuralPropMaterials.Surface("ceramic", "e6dbc4");
        var tea = new StandardMaterial3D { AlbedoColor = new("82380f"), Roughness = .17f };
        var saucer = RuralPropGeometry.Lathe("yard-saucer",
            [new(0,0), new(.053f,0), new(.079f,.014f), new(.077f,.018f), new(.051f,.006f), new(0,.006f)], 16);
        foreach (var x in new[] { -.32f, .32f })
        {
            var spot = new Vector3(x, .77f, .238f);
            RuralPropGeometry.Part(source, "Saucer", saucer, spot, china);
            RuralPropModels.Cup(source, "Cup", spot + Vector3.Up * .006f).RotationDegrees = new(0,x * 67,0);
            RuralPropGeometry.Part(source, "Tea", RuralPropGeometry.Lathe("yard-tea",
                [new(.04f, .062f), new(0, .062f)], 16), spot, tea);
        }
        var model = BakeTeaModel(source);

        // Forma exports one single-surface node per part, with shared glTF
        // materials. Keep the 36 parts in the source, only five surfaces live.
        const string lampPath = "res://assets/generated/summer_lantern.glb";
        var lampScene = ResourceLoader.Load<PackedScene>(lampPath)
            ?? throw new InvalidOperationException($"Missing summer lantern: {lampPath}");
        var lamp = lampScene.Instantiate<Node3D>();
        garden.AddChild(lamp);
        lamp.GetNode<MeshInstance3D>("Flame").MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = new("fff09e"), EmissionEnabled = true,
            Emission = new("ffad46"), EmissionEnergyMultiplier = 5.2f
        };
        lamp.GetNode<MeshInstance3D>("Globe").MaterialOverride =
            new ShaderMaterial { Shader = new Shader { Code = TeaGlassShader } };
        var lantern = BakeTeaModel(lamp);
        var steam = new QuadMesh { Size = new(.48f, .74f),
            Material = new ShaderMaterial { Shader = new Shader { Code = SamovarSteamShader } } };
        // A shared radial stain projects only onto the ground below the
        // tabletop. Keep the table lamp shadowless even on the highest tier.
        var shade = new GradientTexture2D
        {
            Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new(.5f, .5f), FillTo = new(1f, .5f),
            Gradient = new Gradient
            {
                Offsets = [0f, .42f, .78f, 1f],
                Colors = [new Color("160f0bcc"), new Color("160f0ba8"), new Color("160f0b52"), new Color("160f0b00")]
            }
        };
        for (int i = 0; i < tables.Count; i++)
        {
            var setting = new MeshInstance3D { Name = $"OutdoorTea{i}", Mesh = model, Transform = tables[i],
                VisibilityRangeEnd = 39f, ExtraCullMargin = .03f };
            garden.AddChild(setting);
            setting.AddChild(new Decal
            {
                Name = "UnderTable", Position = new(-.07f,.04f,.14f), Size = new(2.42f,.44f,1.97f),
                TextureAlbedo = shade, DistanceFadeEnabled = true, DistanceFadeBegin = 14f, DistanceFadeLength = 6f
            });
            setting.AddChild(new MeshInstance3D { Name = "Steam", Mesh = steam,
                Position = TeaUrn + Vector3.Up * (.44f * UrnScale + .365f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 23f });
            setting.AddChild(new MeshInstance3D { Name = "SummerLantern", Mesh = lantern,
                Position = TeaLamp, RotationDegrees = new(0, 24f, 0),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 22f });
            setting.AddChild(new OmniLight3D { Name = "TeaLight", Position = TeaLamp + Vector3.Up * .11f,
                LightColor = new("ffad57"), LightEnergy = .96f, OmniRange = 2.9f, OmniAttenuation = 1f,
                ShadowEnabled = false, DistanceFadeEnabled = true, DistanceFadeBegin = 14f, DistanceFadeLength = 6f });
        }
    }

    private static ArrayMesh BakeTeaModel(Node3D source)
    {
        var model = new ArrayMesh();
        // An indexed tube and an unindexed lathed bowl cannot share an
        // AppendFrom stream. Its index buffer would only reference the tube.
        foreach (var group in FindDescendants<MeshInstance3D>(source).GroupBy(part =>
            (Material: part.GetActiveMaterial(0), Indexed: part.Mesh is ArrayMesh mesh && mesh.SurfaceGetArrayIndexLen(0) > 0)))
        {
            using var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            foreach (var member in group)
                tool.AppendFrom(member.Mesh!, 0, source.GlobalTransform.AffineInverse() * member.GlobalTransform);
            tool.SetMaterial(group.Key.Material);
            tool.Commit(model);
        }
        source.Free();
        return model;
    }

    private const string TeaGlassShader = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never;
        void fragment() {
            float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.4);
            float pulse = 1.0 + 0.05 * sin(TIME * 7.3) + 0.035 * sin(TIME * 12.6);
            ALBEDO = vec3(1.0, 0.49, 0.11) * pulse;
            EMISSION = mix(vec3(1.35, 0.45, 0.06), vec3(1.4, 1.1, 0.69), rim) * pulse;
            ALPHA = 0.24 + 0.54 * rim;
        }
        """;

    private const string TeaClothShader = """
        shader_type spatial;
        render_mode cull_disabled;
        uniform bool wind_enabled = false;
        uniform vec2 wind_xz = vec2(0.0);
        void vertex() {
            // BakeTeaModel leaves vertices in table space. The board ends at
            // .764 m and every point of the linen under the dishes is higher.
            if (wind_enabled && VERTEX.y < .764) {
                vec2 wind = vec2(dot(wind_xz, MODEL_MATRIX[0].xz), dot(wind_xz, MODEL_MATRIX[2].xz));
                float phase = dot(MODEL_MATRIX[3].xz, vec2(.63, .37));
                float wave = dot(VERTEX.xz, vec2(7.5, 6.0)) + phase * 2.7 + TIME * 2.51;
                float gust = .56 + .30 * sin(phase + TIME * 1.94) + .14 * sin(wave);
                // A quadratic bend has zero slope at the pinned edge. Let
                // the longer corners rise slightly as the hem swings out.
                float drop = .764 - VERTEX.y;
                vec2 slope = wind * (.72 * gust * drop);
                VERTEX.xz += .5 * drop * slope;
                VERTEX.y += drop * dot(slope, slope) / 6.0;
                NORMAL.y += dot(NORMAL.xz, slope);
                NORMAL = normalize(NORMAL);
            }
        }
        void fragment() {
            vec2 thread = smoothstep(vec2(-0.15), vec2(0.15), sin(131.0 * UV));
            ALBEDO = mix(vec3(0.95, 0.78, 0.58), vec3(0.49, 0.059, 0.023),
                         (thread.x + thread.y) * 0.43);
            ROUGHNESS = 0.91;
        }
        """;

    internal const string SamovarSteamShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never, blend_add;
        varying float phase;
        void vertex() {
            phase = TIME * 1.6 + MODEL_MATRIX[3].x;
            vec3 right = normalize(INV_VIEW_MATRIX[0].xyz);
            vec3 world = MODEL_MATRIX[3].xyz + right * VERTEX.x + vec3(0.0, VERTEX.y, 0.0);
            POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0);
        }
        void fragment() {
            float y = 1.0 - UV.y;
            float x = UV.x - 0.5 - y * (0.13 + 0.15 * sin(7.5 * y - phase));
            float swirls = 0.47 + 0.39 * sin(18.0 * y - 2.5 * phase + sin(9.0 * x + phase));
            float d = x / (0.05 + y * 0.14);
            float wisps = exp(-d * d) + 0.5 * exp(-pow(abs(d * 1.41 - sin(14.0 * y - phase)), 2.0));
            ALBEDO = vec3(1.0, 0.88, 0.73);
            ALPHA = 0.42 * wisps * swirls * (1.0 - smoothstep(0.2, 1.0, y));
        }
        """;
}

// All tables share the baked cloth surface. Only gardens with a tea setting
// need accessibility updates, including when built after the player is ready.
internal sealed partial class SeasonGardens : Node3D, IAccessibilitySettingsTarget
{
    private ShaderMaterial? _linen;

    internal void BindLinen(ShaderMaterial material)
    {
        _linen = material;
        AddToGroup(AccessibilityPresentation.TargetGroup);
        var player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        ApplyAccessibilitySettings(player?.Accessibility ?? AccessibilitySettingsSnapshot.Default);
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings) =>
        _linen?.SetShaderParameter("wind_enabled", !settings.ReducedMotion);
}
