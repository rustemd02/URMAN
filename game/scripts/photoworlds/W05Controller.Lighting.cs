using Godot;

namespace Urman.Godot;

public partial class W05Controller
{
    private void BuildHouseholdLighting()
    {
        var wire = new StandardMaterial3D { AlbedoColor = new("362f28"), Roughness = .83f };
        var enamel = new StandardMaterial3D
        {
            AlbedoColor = new("556457"), MetallicSpecular = .34f, Roughness = .46f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        var glass = new StandardMaterial3D
        {
            AlbedoColor = new("f8e4bf"), Roughness = .64f, EmissionEnabled = true,
            Emission = new("ffebcb"), EmissionEnergyMultiplier = .92f
        };
        // The rolled rim overlaps the opal shade. Its low point is the light origin.
        var hood = RuralPropGeometry.Lathe("CellarEnamelPendant",
            [new(.211f, .059f), new(.236f, .052f), new(.245f, .06f), new(.241f, .074f),
             new(.219f, .078f), new(.147f, .154f), new(.088f, .177f), new(.048f, .181f),
             new(.047f, .226f), new(.032f, .238f), new(.024f, .264f), new(0, .264f)], 24);
        var bowl = RuralPropGeometry.Lathe("CellarOpalBowl",
            [new(0, 0), new(.087f, .006f), new(.166f, .026f), new(.21f, .054f), new(.22f, .068f)], 24);

        void Spot(string name, Vector3 at, Vector3 aim, string colour, float energy, float range,
            float angle, bool shadows = false)
        {
            // RoomFill and WindowFill are the two soft spot maps retained on medium.
            var light = new SpotLight3D
            {
                Name = name, Position = at, Basis = Basis.LookingAt((aim - at).Normalized(), Vector3.Up),
                LightColor = Color.FromHtml(colour), LightEnergy = energy, LightSpecular = .22f,
                SpotRange = range, SpotAngle = angle, SpotAttenuation = .55f, SpotAngleAttenuation = 1.25f,
                LightSize = .16f, ShadowBlur = 1.25f, ShadowNormalBias = .16f,
                ShadowEnabled = shadows && (GraphicsQuality.Preset == "high"
                    || (!GraphicsQuality.Low && name is ("WindowFill" or "RoomFill")))
            };
            if (shadows) light.AddToGroup(GraphicsQuality.SoftShadowLampGroup);
            _world.AddChild(light);
            _lights.Add(light);
        }

        void Pendant(string name, Vector3 at, Vector3 aim, float energy, float range, bool shadows = false)
        {
            const float ceiling = 3.12f;
            var mount = new Node3D { Name = name + "Pendant", Position = at };
            _world.AddChild(mount);
            const GeometryInstance3D.ShadowCastingSetting off = GeometryInstance3D.ShadowCastingSetting.Off;
            RuralPropGeometry.Tube(mount, "Cord", Vector3.Up * .25f,
                Vector3.Up * (ceiling - at.Y + .01f), .009f, wire, 6).CastShadow = off;
            RuralPropGeometry.Part(mount, "Enamel", hood, Vector3.Zero, enamel).CastShadow = off;
            RuralPropGeometry.Part(mount, "MilkGlass", bowl, Vector3.Zero, glass).CastShadow = off;
            Spot(name, at, aim, "ffead1", energy, range, 69f, shadows);
        }

        // The key sits just in front of the glazing. The warmer fill reaches
        // the shelves on the opposite side of the table without bleaching the ring.
        Spot("WindowFill", new(-10.905f, 1.71f, 20.16f), new(-10.15f, .86f, 19.73f),
            "dceefc", 1.55f, 5.2f, 61f, shadows: true);
        Pendant("TablePool", new(-9.28f, 2.52f, 18.42f), new(-9.93f, 1f, 19.58f), 1.05f, 6.4f);
        Pendant("BoxPool", new(-12.86f, 2.58f, 20.64f), new(-14.3f, 1.08f, 21.3f),
            1.63f, 6.2f, shadows: true);

        // Cross-light the entire lift from cup to rest, behind the low beam at Z 24.6.
        // The lamp's wider cone also catches the open front of the niche.
        Spot("B05DaylightThroughActualSlit", new(-13.575f, 3.02f, 27.1f), new(-10.36f, .66f, 25.87f),
            "d9ecfb", 2.55f, 8.6f, 48f, shadows: true);
        Pendant("RoomFill", new(-8.68f, 2.51f, 25.93f), new(-9.05f, .75f, 26.1f),
            1.46f, 6.4f, shadows: true);
        Pendant("ThresholdPool", new(-8.88f, 2.58f, 29.53f), new(-9.37f, .87f, 29.73f),
            1.28f, 6.8f);
    }
}
