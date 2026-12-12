using Godot;

namespace Urman.Godot;

public static partial class VehicleVisualFactory
{
    // One imported mesh for every parked saloon. Per-instance paint and the
    // service markings never modify the licensed model's shared mesh slots.
    private static Node3D ParkedSaloon(string name, string colour)
    {
        var car = new Node3D { Name = name };
        car.SetMeta("drivable", false);
        car.SetMeta("assetOrigin", "VAZ-2106 by domhathair, CC BY 4.0; Objaverse public licensed copy; reduced static derivative");
        car.SetMeta("assetSource", "https://sketchfab.com/3d-models/a73b3cdeddd846209bf7c73d5f04d20f");
        var model = PolicePostAssets.Attach(car, "vaz2106_static", "LicensedVAZ2106", Vector3.Zero);
        var unmapped = new List<string>();
        RebindThirdPartyVehicleMaterials(model, colour, unmapped, paintedBodySlot: "Steel");
        if (unmapped.Count > 0) GD.PushWarning("VAZ-2106 unmapped: " + string.Join(", ", unmapped));
        foreach (var node in model.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            if (node.Name == "VAZSettledSnow") node.Visible = VillageSeason.Winter;
            for (var i = 0; i < node.Mesh.GetSurfaceCount(); i++)
                if (node.Mesh.SurfaceGetMaterial(i)?.ResourceName == "Headlights")
                    node.SetSurfaceOverrideMaterial(i, SaloonLights());
        }
        car.SetMeta("materialNormalization", "imported slots rebinded to URMAN vehicle families (VIS-105)");
        return car;
    }

    // One source slot contains both pairs of lamps and the amber indicators.
    // Split the colours in vehicle space, keeping the original curved lenses.
    private static Material SaloonLights()
    {
        if (FinishCache.TryGetValue("vaz2106_lenses", out var cached)) return cached;
        var lamps = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            varying vec3 local_point;
            void vertex(){local_point=VERTEX;}
            void fragment(){
                float x=abs(local_point.x);
                bool rear=local_point.z>0.0;
                bool amber=rear ? x>.614 : local_point.y<.585 || local_point.z> -1.72;
                vec3 tint=amber ? vec3(.82,.22,.022) : (rear ? vec3(.46,.018,.009) : vec3(.69,.73,.66));
                ALBEDO=tint*(.94+.06*sin(local_point.y*690.0));
                ROUGHNESS=.23;
                SPECULAR=.52;
            }
            """ } };
        lamps.SetMeta("surface", "vehicle_glass");
        return FinishCache["vaz2106_lenses"] = lamps;
    }

    internal static Node3D BuildResidentCar(bool niva, string paint)
    {
        var root = niva ? new Node3D() : ParkedSaloon("ResidentSaloon", paint);
        root.SetMeta("drivable", false);
        if (niva)
        {
            // No cabin controller, audio, player vehicle, lights or fleet state.
            var body = NivaModelPart(root, "NivaBody", "ResidentShell");
            for (var i = 0; i < body.Mesh.GetSurfaceCount(); i++)
            {
                var slot = body.Mesh.SurfaceGetMaterial(i)?.ResourceName ?? "";
                if (slot.EndsWith("__paint", StringComparison.Ordinal))
                    body.SetSurfaceOverrideMaterial(i, ForFinish(paint, "paint"));
                if (!VillageSeason.Winter && slot.EndsWith("__snow", StringComparison.Ordinal))
                    body.SetSurfaceOverrideMaterial(i, new StandardMaterial3D
                    {
                        Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = Colors.Transparent
                    });
            }
            NivaModelPart(root, "NivaInterior", "ResidentSeats");
            BuildNivaGlazing(root);
            foreach (var x in new[] { -.78f, .78f })
            foreach (var z in new[] { -1.18f, 1.10f })
                NivaWheel(root, new(x, .345f, z));
        }
        foreach (var mesh in root.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            mesh.VisibilityRangeEnd = mesh.Name == "ResidentSeats" ? 22 : 63;
            mesh.VisibilityRangeEndMargin = 4;
        }
        return root;
    }

    public static Node3D BuildDistrictZhiguli()
    {
        var car = ParkedSaloon("DistrictZhiguli", "e4e6dc");
        car.SetMeta("roadworthy", false);
        car.SetMeta("flatTyre", true);
        car.GetNode<Node3D>("LicensedVAZ2106").SetMeta("flatTyre", true);
        foreach (var sign in new[] { -1f, 1f })
        {
            var side = sign < 0 ? "Left" : "Right";
            car.AddChild(new MeshInstance3D
            {
                Name = "DistrictDoorBand" + side, Mesh = DistrictBand(sign, new(3.43f, .168f), .006f),
                MaterialOverride = ForFinish("164d91", "paint"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            var label = CabinLabel(car, "DistrictDoorLettering" + side, "УЧАСТКОВЫЙ",
                new(sign * .784f, .763f, 0), .0027f, new Color("e6e4d0"));
            label.FontSize = 48;
            label.RotationDegrees = new(0, sign * 90, 0);
        }
        AddServiceLights(car);
        return car;
    }

    // Measured horizontal sections of the 2106's Steel slot. Both vinyl and
    // lettering follow the curved doors, then taper in with the rear wings.
    internal static ArrayMesh DistrictBand(float side, Vector2 size, float lift)
    {
        ReadOnlySpan<float> stations = [-1.715f, -1.64f, -1.6f, -1.57f, -1.49f, -1.415f, -1.36f, -1.29f, -1.25f, -1.12f, -0.93f, -0.62f, -0.3f, 0.0f, 0.3f, 0.6f, 0.81f, 0.94f, 1.04f, 1.13f, 1.21f, 1.3f, 1.45f, 1.6f, 1.715f];
        ReadOnlySpan<float> lower = [0.7648f, 0.7735f, 0.7808f, 0.788f, 0.7897f, 0.7909f, 0.788f, 0.7812f, 0.7777f, 0.7742f, 0.771f, 0.7708f, 0.771f, 0.7708f, 0.7687f, 0.7672f, 0.7703f, 0.7732f, 0.7699f, 0.7641f, 0.7578f, 0.748f, 0.7306f, 0.724f, 0.7196f];
        ReadOnlySpan<float> middle = [0.7669f, 0.7703f, 0.7711f, 0.7717f, 0.7733f, 0.7751f, 0.7753f, 0.7756f, 0.7759f, 0.7766f, 0.7791f, 0.7807f, 0.7808f, 0.7809f, 0.7793f, 0.7777f, 0.7769f, 0.7756f, 0.7681f, 0.7609f, 0.7541f, 0.7464f, 0.7356f, 0.7271f, 0.7197f];
        ReadOnlySpan<float> upper = [0.7502f, 0.7548f, 0.7555f, 0.756f, 0.7572f, 0.7584f, 0.7593f, 0.7599f, 0.7602f, 0.7611f, 0.7608f, 0.7653f, 0.766f, 0.7665f, 0.7639f, 0.7626f, 0.7559f, 0.7605f, 0.75f, 0.7416f, 0.7347f, 0.7279f, 0.7173f, 0.7059f, 0.6968f];
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        const int steps = 80;
        var vertices = new Vector3[steps + 1, 3];
        for (var i = 0; i <= steps; i++)
        {
            var z = -side * size.X * (i / (float)steps - .5f);
            var j = 0;
            while (j < stations.Length - 2 && stations[j + 1] < z) j++;
            var t = Mathf.InverseLerp(stations[j], stations[j + 1], z);
            var mid = Mathf.Lerp(middle[j], middle[j + 1], t);
            for (var row = 0; row < 3; row++)
            {
                var edge = row == 0 ? upper : lower;
                var dy = (1 - row) * size.Y * .5f;
                var r = Mathf.Lerp(mid, Mathf.Lerp(edge[j], edge[j + 1], t), Mathf.Abs(dy) / .084f);
                vertices[i, row] = new(side * (r + lift), .763f + dy, z);
            }
        }
        void V(int i, int row)
        {
            tool.SetNormal(Vector3.Right * side);
            tool.SetUV(new(i / (float)steps, row * .5f));
            tool.AddVertex(vertices[i, row]);
        }
        for (var i = 0; i < steps; i++)
        for (var row = 0; row < 2; row++)
        {
            V(i,row); V(i+1,row); V(i+1,row+1);
            V(i,row); V(i+1,row+1); V(i,row+1);
        }
        tool.Index();
        return tool.Commit();
    }

    private static void AddServiceLights(Node3D car)
    {
        var rack = new Batch(car, "ServiceRoof");
        foreach (var side in new[] { -1f, 1f })
        {
            rack.Box(new(.126f,.043f,.18f), new(side*.466f,1.496f,-.21f), "262826","rubber");
            rack.Box(new(.088f,.061f,.126f), new(side*.466f,1.545f,-.21f), "353e48","metal");
        }
        rack.Box(new(1.11f,.058f,.173f),new(0,1.594f,-.21f),"303b46","plastic");
        rack.Box(new(1.09f,.012f,.177f),new(0,1.623f,-.21f),"b4babb","chrome");
        // Static blue lenses, metal caps and a central speaker housing.
        foreach (var side in new[] { -1f, 1f })
        {
            var x = side*.37f;
            rack.Cylinder(.094f,.026f,new(x,1.641f,-.21f),"232d38","rubber");
            rack.Cylinder(.086f,.119f,new(x,1.708f,-.21f),"164bba","paint");
            rack.Sphere(new(.085f,.028f,.085f),new(x,1.765f,-.21f),"275cce","paint");
            for (var k = 0; k < 4; k++)
                rack.Cylinder(.088f,.006f,new(x,1.667f+k*.026f,-.21f),"346fd7","paint");
        }
        rack.Box(new(.32f,.11f,.163f),new(0,1.681f,-.21f),"353e48","plastic");
        for (var i = -4; i <= 4; i++)
            rack.Box(new(.012f,.082f,.012f),new(i*.032f,1.681f,-.294f),"b4babb","chrome");
        rack.Cylinder(.044f,.054f,new(-.36f,1.502f,.67f),"262826","rubber");
        rack.Beam(new(-.36f,1.52f,.67f),new(-.36f,2.025f,.84f),.005f,"303b46","metal");
        rack.Finish();
    }
}
