using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // All lower furniture and door dimensions are measured from finished floor.
    // The top slab, its cutout and the entire stair run belong to the main hall.
    private void BuildMosqueWashroom()
    {
        var floor = new Node3D { Name = "MosqueLowerFloor", Position = new(0, -2.88f, 0) };
        _mosqueRoom!.AddChild(floor);
        floor.SetMeta("clearHeightMetres", 2.64f);
        floor.SetMeta("presentationRole", "dry landing and passage, separate washroom and WC, private living quarters");
        FacilitySolid(floor, "LowerSlab", new(12.08f, .16f, 9.43f), new(-.72f, -.08f, .005f), "827864", "stone");
        void Wall(string name, float x0, float x1, float z0, float z1)
        {
            FacilitySolid(floor, name, new(x1 - x0, 2.64f, z1 - z0), new((x0 + x1) / 2, 1.32f, (z0 + z1) / 2),
                "ddd5bd", "plaster");
        }
        Wall("LowerWest", -6.76f, -6.58f, -4.53f, 4.54f);
        Wall("LowerEast", 5.14f, 5.32f, -4.53f, 4.54f);
        Wall("LowerSouth", -6.76f, 5.32f, -4.71f, -4.53f);
        Wall("LowerNorth", -6.76f, 5.32f, 4.54f, 4.72f);
        Wall("WashLanding", -6.58f, -2.99f, 2.51f, 2.65f);
        Wall("QuartersLanding", -.89f, 5.14f, 2.51f, 2.65f);
        Wall("ClosedStairReturn", 3.26f, 5.14f, 2.65f, 3f);
        Wall("WashDivider", -6.58f, -3.13f, -1.16f, -1.02f);

        // Door frames are continuous with the partitions. The two wet rooms
        // open west, the private room opens east. No swing enters the passage.
        const float width = 1.12f, height = 2.12f, gap = .055f;
        var trim = new List<Transform3D>();
        void Partition(float x, float from, float to, float hingeZ, string name, string key, int side)
        {
            var a = hingeZ - gap;
            var b = hingeZ + width + gap;
            Wall(name + "South", x - .07f, x + .07f, from, a);
            Wall(name + "North", x - .07f, x + .07f, b, to);
            FacilitySolid(floor, name + "Header", new(.14f, .48f, b - a),
                new(x, 2.40f, (a + b) * .5f), "ddd5bd", "plaster");
            var door = FacilityManualDoor(floor, name, key, new(x, 0, hingeZ), width, height, 0, side * 90);
            if (key == "mosque/taharat")
            {
                door.GeometryVersion = 2;
                door.LegacyAngleProjection = angle => -Mathf.Abs(angle);
            }
            door.Hinge.GetNode<MeshInstance3D>(name + "Leaf").MaterialOverride =
                MosqueFinish("walnut", side < 0 ? "b8c8bc" : "f2d5a5", 1.12f);
            foreach (var face in new[] { -1, 1 })
            {
                var edge = x + face * .084f;
                foreach (var z in new[] { a - .023f, b + .023f })
                    trim.Add(MosqueBoxTransform(new(edge, 1.08f, z), new(.028f, 2.16f, .074f), 0));
                trim.Add(MosqueBoxTransform(new(edge, 2.186f, (a + b) / 2), new(.028f, .08f, b - a + .12f), 0));
            }
            foreach (var (z0, z1) in new[] { (from, a - .06f), (b + .06f, to) })
            {
                var face = x - side * .077f;
                AddVisualBox(floor, name + "Dado", new(.014f, .92f, z1 - z0),
                    new(face, .46f, (z0 + z1) / 2), "637b72", "wood_painted_trim");
                foreach (var y in new[] { .055f, .924f })
                    trim.Add(MosqueBoxTransform(new(face, y, (z0 + z1) / 2), new(.042f, y < .1f ? .11f : .042f, z1 - z0), 0));
            }
        }
        Partition(-3.06f, -1.09f, 2.51f, .94f, "MosqueTaharat", "mosque/taharat", -1);
        Partition(-3.06f, -4.53f, -1.09f, -2.72f, "MosqueToilet", "mosque/toilet", -1);
        Partition(-.82f, -4.53f, 2.51f, .94f, "MosqueQuarters", "mosque/quarters", 1);
        MosqueBatch(floor, "PassageJoinery", trim, MosqueFinish("walnut", "e0cba3"));
        var dry = FacilitySolid(floor, "DryPassageBoards", new(2.10f, .003f, 7.18f),
            new(-1.94f, .0015f, -.94f), "ad8966", "wood_furniture");
        dry.MaterialOverride = MosqueFinish("walnut", "d9bb96", 1.4f);
        FacilityRadiator(floor, "PassageRadiator", new(-1.94f, .44f, -4.39f), 0);
        LowerLight(floor, "PassageLamp", new(-1.94f, 2.38f, 1.89f), "ffe1b3", .87f, 4.8f);
        LowerLight(floor, "PassageEndLamp", new(-1.94f, 2.38f, -2.61f), "ffe1b3", .60f, 3.8f);

        InteriorReflectionProbes.Add(floor, "WashReflection", new(-4.84f,1.34f,-1.01f), new(3.65f,2.68f,7.23f), .7f);
        BuildLowerWashFixtures(floor);
        BuildMosqueLowerRooms(floor);
        // Even the far corner is under 15 m from any point downstairs.
        // Keep the below-ground details out of distant exterior draws.
        foreach (var visual in FindDescendants<GeometryInstance3D>(floor)) visual.VisibilityRangeEnd = 18f;
    }

    private void LowerLight(Node3D room, string name, Vector3 at, string tint, float energy, float range)
    {
        FacilityLamp(room, name, at, tint, energy, range);
        var light = _facilityLights[^1];
        light.LightSpecular = .065f;
        light.LightSize = .11f;
        light.DistanceFadeEnabled = true;
        light.DistanceFadeBegin = 10;
        light.DistanceFadeLength = 4;
        light.DistanceFadeShadow = 13;
        var lens = room.GetNode<MeshInstance3D>(name + "Diffuser");
        lens.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        lens.MaterialOverride = new StandardMaterial3D { AlbedoColor = new(tint), EmissionEnabled = true,
            Emission = new(tint), EmissionEnergyMultiplier = 1.7f };
        FacilityRod(room, name + "Mount", at + Vector3.Up * .12f, at + Vector3.Up * (2.64f - at.Y), .031f, "756955");
    }

    private void BuildLowerWashFixtures(Node3D floor)
    {
        foreach (var (name, south, north) in new[] { ("MosqueTaharatRoom", -1.02f, 2.51f), ("MosqueWC", -4.53f, -1.16f) })
        {
            var wet = new Node3D { Name = name };
            floor.AddChild(wet);
            var centre = (north + south) / 2;
            var depth = north - south;
            var grout = new List<Transform3D>();
            var glaze = new StandardMaterial3D { AlbedoColor = new("80a59d"), Roughness = .33f };
            var tile = FacilitySolid(wet, "TileFloor", new(3.45f, .004f, depth), new(-4.855f, .002f, centre), "476965", "stone");
            tile.MaterialOverride = new StandardMaterial3D { AlbedoColor = new("476965"), Roughness = .54f };
            for (int i = 1; i < 10; i++)
            {
                grout.Add(MosqueBoxTransform(new(-6.58f + .345f * i, .00445f, centre), new(.006f, .0008f, depth), 0));
                grout.Add(MosqueBoxTransform(new(-4.855f, .00445f, south + i * depth / 10f), new(3.45f, .0008f, .006f), 0));
            }
            // Tile the three splash faces. Leave the hinged wall clear to the jambs.
            foreach (var (p, width, yaw) in new[] { (new Vector3(-6.58f, 0, centre), depth, Mathf.Pi / 2),
                         (new Vector3(-4.855f, 0, south), 3.45f, 0f), (new Vector3(-4.855f, 0, north), 3.45f, Mathf.Pi) })
            {
                var face = new Transform3D(new Basis(Vector3.Up, yaw), p);
                var panel = AddVisualBox(wet, "Splashback", new(width, 1.44f, .012f), face * new Vector3(0, .72f, .006f), "80a59d", "ceramic");
                panel.MaterialOverride = glaze;
                panel.Rotation = new(0, yaw, 0);
                for (int i = 1; i < 12; i++)
                    grout.Add(face * MosqueBoxTransform(new(width * (i / 12f - .5f), .72f, .0125f), new(.004f, 1.44f, .001f), 0));
                for (int i = 1; i <= 6; i++)
                    grout.Add(face * MosqueBoxTransform(new(0, i * .24f, .0125f), new(width, i == 6 ? .033f : .004f, .001f), 0));
            }
            MosqueBatch(wet, "TileJoints", grout, new StandardMaterial3D { AlbedoColor = new("c7d5c8"), Roughness = .94f });
            var grille = new List<Transform3D>();
            AddVisualBox(wet, "VentRecess", new(.41f, .27f, .02f), new(-5.94f, 2.23f, south + .01f), "364541", "metal");
            for (var i = 0; i < 8; i++)
                grille.Add(MosqueBoxTransform(new(-5.94f, 2.114f + .033f * i, south + .025f), new(.41f, .018f, .03f), 0));
            MosqueBatch(wet, "VentSlats", grille, RuralPropMaterials.Surface("metal", "bbc4bb"));
            LowerLight(wet, name + "Lamp", new(-4.84f, 2.39f, centre), "fff0d6", .97f, 3.68f);
            if (name == "MosqueWC")
            {
                BuildLowerBasin(wet, "HandBasin", new(-4.08f, 0, -4.51f), 0);
                BuildLowerWC(wet);
                continue;
            }
            BuildLowerBasin(wet, "LeftBasin", new(-6.56f, 0, 1.24f), 90);
            BuildLowerBasin(wet, "RightBasin", new(-6.56f, 0, .15f), 90);
            FacilityBench(wet, "WashBench", new(-4.32f, 0, -.68f), 1.36f, 0);
            FacilityRod(wet, "TowelBar", new(-4.99f, 1.61f, -.90f), new(-3.68f, 1.61f, -.90f), .015f, "aab1a7");
            foreach (var x in new[] { -4.95f, -3.72f })
                FacilityRod(wet, "BarSupport", new(x, 1.61f, -1.02f), new(x, 1.61f, -.90f), .018f, "aab1a7");
            foreach (var (x, tint) in new[] { (-4.65f, "dce0cf"), (-4.12f, "c4ae80") })
            {
                RuralPropGeometry.Block(wet, "FoldedTowel", new(.42f, .62f, .045f), new(x, 1.319f, -.90f),
                    MosqueFinish("bookcloth", tint, .32f), .018f);
                AddVisualBox(wet, "TowelHem", new(.41f, .033f, .003f), new(x, 1.067f, -.876f), "765e40", "cloth_towel");
            }
            DiscoveryCylinder(wet, "TaharatFloorDrain", .091f, .091f, .003f, new(-5.44f, .006f, -.39f), "94a5a0");
            for (int i = -2; i <= 2; i++)
                AddVisualBox(wet, "DrainSlots", new(.13f - .01f * Mathf.Abs(i), .001f, .008f),
                    new(-5.44f, .008f, -.39f + .026f * i), "283533", "metal");
        }
    }

    private void LowerContact(MeshInstance3D part)
    {
        var body = new StaticBody3D { Name = part.Name + "Contact", CollisionLayer = 2, CollisionMask = 0 };
        body.SetMeta("facilityContact", true);
        body.SetMeta("authoredSourceMesh", part.GetPath().ToString());
        body.SetMeta("collisionOwner", "act1-exterior-architecture");
        // The oval seat and bowl have different depth and width. Bake that
        // stretch into their faces so physics never receives a scaled shape.
        var faces = part.Mesh.GetFaces();
        var pose = part.Transform;
        for (int i = 0; i < faces.Length; i++) faces[i] = pose * faces[i];
        var shape = new ConcavePolygonShape3D();
        shape.SetFaces(faces);
        body.AddChild(new CollisionShape3D { Shape = shape });
        part.GetParent().AddChild(body);
        _facilityBodies.Add(body);
    }

    private void BuildLowerBasin(Node3D wet, string name, Vector3 wall, float yaw)
    {
        var basin = new Node3D { Name = name, Position = wall, RotationDegrees = new(0, yaw, 0) };
        wet.AddChild(basin);
        var china = RuralPropMaterials.Surface("ceramic", "e7e5d6");
        var chrome = RuralPropMaterials.Surface("metal", "b6c1be");
        var bowl = RuralPropGeometry.Part(basin, "Stoneware", RuralPropGeometry.Lathe("mosque-bowl",
            [new(0,0), new(.105f,0), new(.192f,.045f), new(.24f,.122f), new(.24f,.151f),
             new(.227f,.159f), new(.211f,.151f), new(.163f,.067f), new(.066f,.032f), new(0,.032f)], 28),
             new(0, .731f, .327f), china);
        LowerContact(bowl);
        FacilitySolid(basin, "Vanity", new(.68f, .68f, .51f), new(0, .344f, .26f), "456358", "wood_painted_trim");
        MosqueWood(basin, "VanityTop", new(.75f, .047f, .59f), new(0, .7075f, .295f), true);
        foreach (var side in new[] { -1, 1 })
        {
            RuralPropGeometry.Block(basin, "Panel", new(.314f, .55f, .022f), new(side * .165f, .36f, .525f),
                PainterlyMaterialLibrary.ForColor("708e83", "wood_painted_trim"));
            FacilityRod(basin, "Knob", new(side * .062f, .53f, .534f), new(side * .062f, .53f, .575f), .018f, "ac9471");
        }
        RuralPropGeometry.Tube(basin, "Mixer", new(0, .73f, .064f), new(0, 1.026f, .064f), .022f, chrome);
        RuralPropGeometry.Tube(basin, "Spout", new(0, 1.01f, .064f), new(0, 1.01f, .245f), .015f, chrome);
        RuralPropGeometry.Tube(basin, "Nozzle", new(0, 1.01f, .232f), new(0, .968f, .232f), .015f, chrome);
        RuralPropGeometry.Tube(basin, "Lever", new(.01f, 1.014f, .064f), new(.10f, 1.04f, .064f), .011f, chrome);
        DiscoveryCylinder(basin, "Waste", .031f, .031f, .004f, new(0, .765f, .327f), "798681");
        MosqueWood(basin, "MirrorFrame", new(.67f, .83f, .045f), new(0, 1.64f, .025f));
        var mirror = AddVisualBox(basin, "SilverGlass", new(.61f, .764f, .006f), new(0, 1.64f, .049f), "b2bdb8", "metal");
        mirror.MaterialOverride = new StandardMaterial3D { AlbedoColor = new("b9ccc8"), Metallic = .9f, Roughness = .13f };
        RuralPropGeometry.Block(basin, "Soap", new(.089f, .032f, .061f), new(-.27f, .747f, .14f), china, .014f);
    }

    private void BuildLowerWC(Node3D room)
    {
        var wc = new Node3D { Name = "Closet", Position = new(-5.62f, 0, -4.50f) };
        room.AddChild(wc);
        var ceramic = RuralPropMaterials.Surface("ceramic", "e8e7d8");
        var bowl = RuralPropGeometry.Part(wc, "WCStoneware", RuralPropGeometry.Lathe("mosque-wc",
            [new(0,0), new(.126f,0), new(.13f,.043f), new(.093f,.158f), new(.158f,.23f), new(.194f,.343f),
             new(.19f,.39f), new(.14f,.39f), new(.13f,.332f), new(.075f,.243f), new(0,.232f)], 28),
            new(0,.004f,.432f), ceramic);
        bowl.Scale = new(1,1,1.31f);
        LowerContact(bowl);
        var seat = RuralPropGeometry.Part(wc, "SeatRing", RuralPropGeometry.Lathe("mosque-seat",
            [new(.14f,0),new(.189f,0),new(.196f,.008f),new(.191f,.023f),new(.146f,.023f),new(.14f,0)], 28),
            new(0,.394f,.432f), RuralPropMaterials.Surface("plastic", "d7ccab"));
        seat.Scale = bowl.Scale;
        LowerContact(seat);
        var tank = FacilitySolid(wc, "Cistern", new(.40f,.38f,.20f), new(0,.581f,.114f), "e8e7d8", "ceramic");
        tank.Mesh = RuralPropGeometry.BevelBox(new(.40f,.38f,.20f),.032f);
        tank.MaterialOverride = ceramic;
        RuralPropGeometry.Block(wc, "CisternLid", new(.42f, .035f, .22f), new(0, .788f, .114f), ceramic, .014f);
        DiscoveryCylinder(wc, "Flush", .036f,.036f,.009f,new(0,.81f,.112f),"858d81");
        FacilityRod(wc, "Drain", new(0,.182f,.04f), new(0,.182f,.40f), .049f, "a1aaa2");
        FacilityRod(wc, "CisternPipe", new(0,.19f,.12f), new(0,.401f,.12f), .036f, "bfc3ad");
        FacilityRod(wc, "Supply", new(-.145f,.56f,0), new(-.145f,.56f,.065f), .013f, "899993");
        FacilityRod(wc, "PaperArm", new(-.93f,.73f,.48f), new(-.74f,.73f,.48f), .013f, "879589");
        RuralPropGeometry.Tube(wc, "PaperRoll", new(-.84f,.73f,.48f), new(-.76f,.73f,.48f),
            .074f, MosqueFinish("paper"));
    }
}
