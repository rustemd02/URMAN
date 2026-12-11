using Godot;

namespace Urman.Godot;

public static partial class VehicleVisualFactory
{
    /// <summary>The officer's locked Niva shares the body and interior with the driveable car.</summary>
    public static Node3D BuildDistrictNiva()
    {
        var root = new Node3D { Name = "DistrictNiva" };
        BuildParkedNiva(root);
        root.SetMeta("drivable", false);
        AddDistrictBeacon(root);

        // Door skins taper differently on the two sides. Fit the vinyl backing
        // to the measured slopes over the flat panel below the handles.
        foreach (var side in new[] { -1f, 1f })
        {
            var rise = side < 0 ? .031f : .0226f;
            var run = side < 0 ? .0103f : .0086f;
            var normal = new Vector3(side, -rise, -run).Normalized();
            var across = new Vector3(-run, 0, -side).Normalized();
            var band = new MeshInstance3D
            {
                Name = side < 0 ? "DistrictDoorBandLeft" : "DistrictDoorBandRight",
                Position = new(side * .855f, .765f, -.05f),
                Basis = new Basis(across, normal.Cross(across), normal),
                Mesh = new QuadMesh { Size = new(.76f, .15f) },
                MaterialOverride = ForFinish("30557d", "paint"),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            root.AddChild(band);
        }
        foreach (var mesh in root.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            mesh.VisibilityRangeEnd = 110;
            mesh.VisibilityRangeEndMargin = 4;
        }
        return root;
    }

    private static void AddDistrictBeacon(Node3D car)
    {
        var beacon = new Node3D { Name = "DistrictBeacon", Position = new(0, 1.712f, .56f) };
        car.AddChild(beacon);
        var baseParts = new Batch(beacon, "MagneticBase");
        baseParts.Cylinder(.092f, .015f, new(0, .0075f, 0), "1f2320", "rubber");
        baseParts.Cylinder(.086f, .026f, new(0, .027f, 0), "262826", "plastic");
        baseParts.Cylinder(.088f, .006f, new(0, .038f, 0), "b3babc", "chrome");
        baseParts.Cylinder(.022f, .049f, new(0, .062f, 0), "565a5c", "metal");
        baseParts.Sphere(new(.013f, .019f, .013f), new(0, .098f, 0), "e3dfce", "chrome");
        for (var i = 0; i < 4; i++)
        {
            var angle = i * Mathf.Pi * .5f;
            baseParts.Cylinder(.004f, .003f, new(.08f * Mathf.Cos(angle), .042f, .08f * Mathf.Sin(angle)),
                "b3babc", "chrome");
        }
        baseParts.Finish();
        // A stationary reflector and a blue fluted cover. No light, audio or animation.
        var reflector = RuralPropGeometry.Lathe("DistrictBeaconReflector",
            [new(0, 0), new(.018f, .004f), new(.035f, .016f), new(.048f, .036f),
             new(.046f, .036f), new(.033f, .018f), new(.017f, .007f), new(0, .003f)], 20);
        RuralPropGeometry.Part(beacon, "Reflector", reflector, new(0, .10f, .029f),
            ForFinish("c9cdc6", "chrome"), new(-90, 0, 0));
        var lens = RuralPropGeometry.Lathe("DistrictBeaconLens",
            [new(.079f, .04f), new(.079f, .049f), new(.076f, .051f), new(.076f, .055f),
             new(.078f, .057f), new(.070f, .133f), new(.067f, .143f), new(.058f, .149f),
             new(.043f, .152f), new(0, .154f)], 28);
        var blue = (StandardMaterial3D)GlassFinish("1b56c6").Duplicate();
        blue.AlbedoColor = new Color(.06f, .23f, .72f, .72f);
        blue.CullMode = BaseMaterial3D.CullModeEnum.Back;
        RuralPropGeometry.Part(beacon, "BlueLens", lens, Vector3.Zero, blue)
            .CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
    }
}
