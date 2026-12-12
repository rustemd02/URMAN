using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private readonly List<(Light3D Light, float FullEnergy)> _babaiHouseLamps = new();
    private StandardMaterial3D? _babaiLampGlass;

    // SetZonePresentation supplies the actual story state on every change.
    // Always use the authored energy so instant switches never compound it.
    private void UpdateBabaiHouseLight(bool storyNight)
    {
        bool night = VillageSeason.IsNight(storyNight);
        foreach (var (lamp, full) in _babaiHouseLamps)
        {
            if (!IsInstanceValid(lamp)) continue;
            var gain = lamp.Name.ToString() switch
            {
                "WindowFill" => night ? .075f : 1f,
                "PorchWelcomeLight" => night ? 1f : VillageSeason.Winter ? .12f : 0f,
                "BedsideGlow" or "AtticBedLamp" => night ? 1f : .10f,
                "HouseDocumentTaskLight" => night ? 1f : .74f,
                "SeniBulb" or "ToiletBulb" => night ? 1f : .70f,
                _ => night ? 1f : VillageSeason.Cozy || VillageSeason.Autumn ? .58f : .42f
            };
            if (_babaiSwitchedLamps.TryGetValue(lamp, out var control))
                gain = control.Mode switch { BabaiLightMode.Off => 0f, BabaiLightMode.On => 1f, _ => gain };
            lamp.LightEnergy = full * gain;
        }
        foreach (var control in _babaiLightSwitches)
        {
            // Only the ceiling shade has its own emissive material. Swap the
            // two fabric shades locally, without modifying a shared finish.
            if (control.Ceiling)
            {
                if (control.Shade.MaterialOverride is StandardMaterial3D shade)
                    shade.EmissionEnergyMultiplier = control.Mode == BabaiLightMode.Off ? 0f : .45f;
            }
            else
            {
                var tint = control.Mode == BabaiLightMode.Off ? "a9957b"
                    : control.Mode == BabaiLightMode.On || night ? "f6d69d" : "d8b88e";
                control.Shade.MaterialOverride = Mat(tint, "fabric_pattern");
            }
        }
        if (_babaiLampGlass is { } glass && IsInstanceValid(glass))
            glass.EmissionEnergyMultiplier = night ? 1.15f : .065f;
    }

    private Node3D DressBabaiLandmarkHouse(Node3D shell)
    {
        // The GLB is built around the same surveyed origin as the playable room.
        // Keep all the carpentry instanced. Only the contacts and light are dynamic.
        var scene = ResourceLoader.Load<PackedScene>(BabaiHousePlan.JoineryScene)
            ?? throw new InvalidOperationException($"Missing house joinery at {BabaiHousePlan.JoineryScene}.");
        var joinery = scene.Instantiate<Node3D>();
        joinery.Name = "BabaiSignatureJoinery";
        shell.AddChild(joinery);

        var glass = _babaiLampGlass = new StandardMaterial3D
        {
            AlbedoColor = new("edcf91"), EmissionEnabled = true, Emission = new("e9ba6f"),
            EmissionEnergyMultiplier = .7f, Roughness = .45f
        };
        foreach (var mesh in FindDescendants<MeshInstance3D>(joinery))
        {
            var name = mesh.Name.ToString();
            mesh.MaterialOverride = name[(name.LastIndexOf('_') + 1)..] switch
            {
                "Larch" => PainterlyMaterialLibrary.ForColor("7e573b", "wood_facade"),
                "DarkOak" => PainterlyMaterialLibrary.ForColor("51382a", "wood_facade"),
                "Cedar" => PainterlyMaterialLibrary.ForColor("aa8054", "wood_facade"),
                "Ivory" => PainterlyMaterialLibrary.ForColor("e1d8bd", "wood_painted_trim"),
                "Juniper" => PainterlyMaterialLibrary.ForColor("416967", "wood_painted_trim"),
                "Sage" => PainterlyMaterialLibrary.ForColor("85a69a", "wood_painted_trim"),
                "Metal" => PainterlyMaterialLibrary.ForColor("596568", "roof_metal"),
                "Tin" => PainterlyMaterialLibrary.ForColor("818783", "roof_metal"),
                "Iron" => PainterlyMaterialLibrary.ForColor("3d3833", "iron"),
                "Lime" => PainterlyMaterialLibrary.ForColor("bcaa8f", "plaster_domestic"),
                "Snow" => PainterlyMaterialLibrary.ForColor("dce4ea", "snow_roof"),
                "Yarn" => PainterlyMaterialLibrary.ForColor("774a42", "fabric", sheltered: true),
                "Rib" => PainterlyMaterialLibrary.ForColor("63464b", "fabric", sheltered: true),
                "Patch" => PainterlyMaterialLibrary.ForColor("b13b3d", "fabric", sheltered: true),
                "Lamp" => glass,
                _ => throw new InvalidOperationException($"Unknown joinery finish on {name}.")
            };
            if (name.StartsWith("Winter_", StringComparison.Ordinal))
                mesh.Visible = VillageSeason.Winter;
            if (name.StartsWith("Detail_", StringComparison.Ordinal))
            {
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                mesh.VisibilityRangeEnd = 34;
                mesh.VisibilityRangeEndMargin = 4;
            }
        }

        AddBabaiJoineryContacts(joinery);
        var porch = new SpotLight3D
        {
            Name = "PorchWelcomeLight",
            Position = new(StyleBenchmarkInteriorFactory.DoorX + .89f, 1.725f, BabaiHousePlan.WallFront + .418f),
            RotationDegrees = new(-57, 145, 0), SpotAngle = 51, SpotRange = 3.45f,
            LightColor = new("f1d5aa"), LightEnergy = .92f, ShadowEnabled = false,
            DistanceFadeEnabled = true, DistanceFadeBegin = 24, DistanceFadeLength = 8
        };
        joinery.AddChild(porch);
        _babaiHouseLamps.Add((porch, porch.LightEnergy));
        return joinery;
    }

    private static void AddBabaiJoineryContacts(Node3D joinery)
    {
        var contacts = new StaticBody3D { Name = "PorchStructureContacts", CollisionLayer = 1, CollisionMask = 0 };
        joinery.AddChild(contacts);
        void Box(Vector3 size, Vector3 at, float roll = 0f) =>
            contacts.AddChild(new CollisionShape3D
            {
                Shape = new BoxShape3D { Size = size }, Position = at, Rotation = new(0, 0, roll)
            });

        const float door = StyleBenchmarkInteriorFactory.DoorX;
        const float run = 1.445f, rise = .705f;
        const float outerRun = BabaiHousePlan.RoofEdge - BabaiHousePlan.RoofHalfRun;
        const float outerRise = BabaiHousePlan.RoofKnee - BabaiHousePlan.RoofDrip;
        foreach (var side in new[] { -1f, 1f })
        {
            var x = door + side * 1.04f;
            Box(new(.17f, 2.36f, .17f), new(x, 1.18f, 4.82f));
            Box(new(.14f, .72f, 1.10f), new(x, .36f, 4.30f));
            Box(new(.144f, .162f, 1.245f), new(x, 2.406f, 4.27f));
            Box(new(Mathf.Sqrt(run * run + rise * rise), .10f, 1.622f),
                new(door + side * run * .5f, 3.242f - rise * .5f, 4.452f), -side * Mathf.Atan2(rise, run));

            // Only the steep outer roof returns are in the asset. The main
            // roof and playable attic already supply their own contacts.
            var slope = Mathf.Atan2(outerRise, outerRun);
            var mid = new Vector3(BabaiHousePlan.CentreX + side * (BabaiHousePlan.RoofHalfRun + outerRun * .5f),
                BabaiHousePlan.RoofDrip + outerRise * .5f, BabaiHousePlan.CentreZ);
            var normal = new Vector3(side * Mathf.Sin(slope), Mathf.Cos(slope), 0);
            Box(new(Mathf.Sqrt(outerRun * outerRun + outerRise * outerRise) + .10f, .09f, BabaiHousePlan.Depth + 1.30f),
                mid + normal * .045f, -side * slope);
        }
        Box(new(.254f, .485f, .713f), new(door - .87f, .2425f, 4.213f));
        Box(new(2.31f, .155f, .166f), new(door, 2.435f, 4.82f));

        const float pitch = (BabaiHousePlan.Ridge - BabaiHousePlan.Eave) / (BabaiHousePlan.Width * .5f);
        const float foot = BabaiHousePlan.Eave + .12f;
        const float cap = BabaiHousePlan.Ridge - (BabaiHousePlan.CentreX - BabaiHousePlan.FlueX) * pitch + 1.10f;
        Box(new(.34f, cap - foot, .34f), new(BabaiHousePlan.FlueX, (cap + foot) * .5f, StyleBenchmarkInteriorFactory.StoveAnchor.Z));
    }
}
