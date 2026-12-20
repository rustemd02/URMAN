using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // The front five metres form a single public room. Private doors are set
    // either side of a short passage, with the old gate recessed at its end.
    private const float PolicePartitionZ = -1.62f;
    private const float PoliceCellHalf = 1.38f;
    private const float DistrictTop = .818f;
    private const float DistrictSeatZ = -.765f;

    private IEnumerable<Action> BuildPoliceInteriorJobs(Node3D room)
    {
        void Wall(string name, Vector3 size, Vector3 at) =>
            FacilitySolid(room, "Police" + name, size, at, "ede5d6", "plaster");
        var wood = DistrictWalnut(true);
        foreach (var side in new[] { -1f, 1f })
        {
            Wall("RearRun" + side, new(3f, 3, .12f), new(side * 4.30f, 1.5f, -.9f));
            Wall("RearJamb" + side, new(.42f, 3, .12f), new(side * 1.59f, 1.5f, -.9f));
            Wall("RearHead" + side, new(1f, .76f, .12f), new(side * 2.30f, 2.62f, -.9f));
            foreach (var x in new[] { 1.775f, 2.825f })
                RuralPropGeometry.Block(room, "DoorLining", new(.083f, 2.24f, .172f),
                    new(side * x, 1.12f, -.9f), wood);
            RuralPropGeometry.Block(room, "DoorCasing", new(1.14f, .094f, .172f),
                new(side * 2.30f, 2.267f, -.9f), wood);
            Wall("Passage" + side, new(.12f, 3, 3.52f), new(side * PoliceCellHalf, 1.5f, -2.6f));
            Wall("PassageCheek" + side, new(.46f, 3, .12f), new(side * 1.15f, 1.5f, -.9f));
            RuralPropGeometry.Block(room, "Reveal", new(.088f, 2.36f, .181f),
                new(side * .92f, 1.18f, -.9f), wood);
        }
        Wall("PassageHead", new(1.84f, .64f, .12f), new(0, 2.68f, -.9f));
        RuralPropGeometry.Block(room, "PassageCornice", new(1.96f, .108f, .188f), new(0, 2.36f, -.9f), wood);
        Wall("RecordWall", new(2.64f, 3, .12f), new(0, 1.5f, -4.36f));
        Wall("InterviewEast", new(.12f, 3, 2.94f), new(-PoliceCellHalf, 1.5f, -5.83f));
        FacilityManualDoor(room, "PoliceOfficeDoor", "police.office", new(-2.76f, 0, -.99f), .92f, 2.20f, 90, 91);
        FacilityManualDoor(room, "PoliceStoreDoor", "police.store", new(2.76f, 0, -.99f), .92f, 2.20f, -90, -91);

        var floor = room.GetNode<MeshInstance3D>("PoliceFloor");
        floor.Visible = false; // original solid contact remains at y=0
        CivicSurfaceLibrary.Floor(room, "DistrictOak", new(11.62f, 11.62f), new(0, 0, -1.5f))
            .MaterialOverride = DistrictFloorFinish();
        yield return () => BuildPoliceCell(room);
        foreach (var job in BuildDistrictReceptionJobs(room)) yield return job;
        yield return () => BuildPoliceWritingCorner(room);
        yield return () => BuildDistrictInterview(room);
        yield return () => BuildDistrictArchive(room);
        DistrictPendant(room, new(-2.58f, 0, 1.68f), "PoliceLobbyLight");
        DistrictPendant(room, new(3.43f, 0, 1.73f), "PoliceWaitingLight");
        DistrictPendant(room, new(-3.64f, 0, -4.36f), "PoliceOfficeLight");
        FacilityLamp(room, "PoliceStoreLight", new(3.6f, 2.76f, -3.64f), "ebe2d3", .72f, 5);
        FacilityLamp(room, "PoliceArchiveLight", new(.4f, 2.76f, -5.82f), "ece4d7", .48f, 4);
        FacilityLamp(room, "PoliceCellLight", new(0, 2.76f, -3.1f), "d9dfd9", .32f, 3);
    }

    private void DistrictPendant(Node3D room, Vector3 at, string name)
    {
        var metal = RuralPropMaterials.Surface("steel", "514635");
        var milk = new StandardMaterial3D { AlbedoColor = new Color("fff0d4"), EmissionEnabled = true,
            Emission = new Color("ffe6bc"), EmissionEnergyMultiplier = 1.6f, Roughness = .42f };
        RuralPropGeometry.Tube(room, name + "Rose", at + Vector3.Up * 2.96f, at + Vector3.Up * 3f, .09f, metal);
        RuralPropGeometry.Tube(room, name + "Rod", at + Vector3.Up * 2.65f, at + Vector3.Up * 2.97f, .013f, metal);
        var shade = RuralPropGeometry.Lathe("DistrictOpaline", new Vector2[] {
            new(0,0), new(.074f,.006f), new(.13f,.024f), new(.205f,.058f), new(.24f,.11f),
            new(.24f,.143f), new(.225f,.161f), new(.126f,.19f), new(.083f,.214f), new(.08f,.242f), new(0,.242f)
        }, 36);
        RuralPropGeometry.Part(room, name + "Opal", shade, at + Vector3.Up * 2.44f, milk)
            .CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        RuralPropGeometry.Tube(room, name + "Collar", at + Vector3.Up * 2.668f, at + Vector3.Up * 2.718f, .086f, metal);
        FacilityLamp(room, name, at + Vector3.Up * 2.34f, "ffebce", 1.12f, 5.9f);
        room.GetNode<MeshInstance3D>(name + "Shade").Visible = false;
        room.GetNode<MeshInstance3D>(name + "Diffuser").Visible = false;
    }

    private static StandardMaterial3D DistrictDeskLeather() => new()
    {
        AlbedoColor = new Color("414328"), Roughness = .65f, MetallicSpecular = .18f
    };

    private IEnumerable<Action> BuildDistrictReceptionJobs(Node3D room)
    {
        var station = new Node3D { Name = "DistrictDeskGroup", Position = new(-2.52f, 0, 1.64f),
            RotationDegrees = new(0, 33, 0) };
        room.AddChild(station);
        var oak = DistrictWalnut();
        var dark = DistrictWalnut(true);
        var paper = new StandardMaterial3D { AlbedoColor = new Color("f1e4c4") };
        var brass = new StandardMaterial3D { AlbedoColor = new Color("bd955c"), Metallic = .53f, Roughness = .31f };
        var green = RuralPropMaterials.Surface("enamel", "216744");
        yield return () => PolicePostAssets.Attach(station, "metal_office_desk", "PoliceServiceDesk", Vector3.Zero, 180);
        yield return () => BuildDistrictDesk(station, oak, dark);
        yield return () => MountDistrictTelephone(station);
        yield return () =>
        {
            RuralPropGeometry.Block(station, "PoliceLedger", new(.302f, .032f, .372f),
                new(-.07f, DistrictTop+.022f, -.147f), RuralPropMaterials.Surface("cloth", "324939"), .005f);
            RuralPropGeometry.Block(station, "PageEdges", new(.298f, .021f, .366f),
                new(-.067f, DistrictTop+.022f, -.147f), paper, .002f);
            RuralPropGeometry.Block(station, "PolicePaperStack", new(.216f, .024f, .30f),
                new(.315f, DistrictTop+.018f, -.091f), paper, .002f);
        };
        yield return () => PoliceDeskPrint(station, "PoliceLedger", "police_ledger.png", new(.294f,.362f), true);
        yield return () => PoliceDeskPrint(station, "PolicePaperStack", "police_form.png", new(.213f,.295f), true);
        yield return () => BuildDistrictDeskAccessories(station, brass, green);
        foreach (var job in BuildPoliceOfficerJobs(room, station)) yield return job;
        yield return () => DistrictArmchair(station, "Visitor", new(.49f, 0, 1.19f));
        yield return () =>
        {
            var mat = RuralPropGeometry.Block(room, "EntryRunner", new(1.27f,.009f,2.52f), new(0,.005f,2.51f),
                RuralPropMaterials.Surface("cloth", "665040"), .003f);
            foreach (var side in new[] { -1f, 1f })
                RuralPropGeometry.Block(mat, "WovenBorder", new(.028f,.001f,2.50f), new(side*.564f,.005f,0),
                    RuralPropMaterials.Surface("cloth", "b59669"), .0003f);
        };
        yield return () => MountDistrictRoadPlan(room, dark, paper);
        yield return () => DistrictCabinet(room, new(-4.2f, 0, -.565f), 0);
        yield return () => DistrictCabinet(room, new(-5.53f, 0, 1.73f), 90);
        yield return () => BuildDistrictBlinds(room, new(-3.6f, 0, 4.23f), 180);
    }

    private void BuildDistrictDesk(Node3D station, Material oak, Material dark)
    {
        FacilitySolid(station, "PoliceDeskContact", new(2.06f, DistrictTop, .994f),
            new(0, DistrictTop / 2, 0), "705844", "wood_furniture").Visible = false;
        RuralPropGeometry.Block(station, "DeskTop", new(2.06f, .032f, .994f), new(0, DistrictTop-.016f, 0), oak, .008f);
        RuralPropGeometry.Block(station, "DeskEdge", new(2.044f, .044f, .034f), new(0, .782f, .475f), dark);
        RuralPropGeometry.Block(station, "DeskFront", new(1.97f, .615f, .035f), new(0, .45f, .482f), dark);
        using var flutes = new SurfaceTool();
        flutes.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = -20; i <= 20; i++)
            WorkshopMember(flutes, new(i * .047f, .45f, .506f), new(.036f, .592f, .018f), edge: .006f);
        RuralPropGeometry.Part(station, "ReededOak", flutes.Commit(), Vector3.Zero, oak);
        RuralPropGeometry.Block(station, "WritingPad", new(.95f, .006f, .605f), new(0, DistrictTop+.003f, -.105f),
            DistrictDeskLeather(), .002f);
    }

    private static void MountDistrictTelephone(Node3D station)
    {
        // Source GLB is lying on its back. Local +Z is the underside of the
        // base and +Y is the dial. Stand it up, then face it towards the chair.
        var telephone = PolicePostAssets.Attach(station, "rotary_phone", "PoliceTelephone", new(.59f, 0, -.155f));
        telephone.Basis = new Basis(Vector3.Up, Mathf.Pi + .26f) * new Basis(Vector3.Right, Mathf.Pi / 2);
        var toDesk = station.GlobalTransform.AffineInverse();
        var bottom = telephone.FindChildren("*", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().Min(mesh => ((toDesk * mesh.GlobalTransform) * mesh.GetAabb()).Position.Y);
        telephone.Position += Vector3.Up * (DistrictTop - bottom);
    }

    private void BuildDistrictDeskAccessories(Node3D station, Material brass, Material green)
    {
        RuralPropGeometry.Tube(station, "Pen", new(-.31f, .831f, -.245f), new(-.261f, .831f, -.108f), .006f, brass, 12);
        FacilityVessel(station, "PoliceTeaMug", new(-.61f, DistrictTop+.055f, -.24f), .055f, .11f, "9ba99d", true);
        // Banker's lamp, enamel hood supported by two brass pivots.
        var foot = new Vector3(-.77f, DistrictTop, .14f);
        RuralPropGeometry.Part(station, "LampPedestal", RuralPropGeometry.Lathe("DistrictPedestal", new Vector2[]
        {
            new(0,0), new(.109f,0), new(.112f,.009f), new(.105f,.018f),
            new(.083f,.023f), new(.079f,.03f), new(.048f,.036f), new(.032f,.054f),
            new(.019f,.062f), new(.016f,.085f), new(.012f,.092f), new(.012f,.26f),
            new(.02f,.268f), new(.021f,.279f), new(.011f,.29f), new(0,.29f)
        }, 28), foot, brass);
        var fork = RuralPropGeometry.CeramicSweep("DistrictLampFork", new Vector3[]
        {
            new(0,.275f,.008f), new(.108f,.285f,.008f), new(.16f,.315f,.009f),
            new(.174f,.36f,.008f), new(.174f,.413f,.008f)
        });
        foreach (var side in new[] { -1f, 1f })
        {
            RuralPropGeometry.Part(station, "LampFork", fork, foot, brass, new(0, side > 0 ? 0 : 180, 0));
            RuralPropGeometry.Tube(station, "LampPivot", foot + new Vector3(side*.12f,.413f,0),
                foot + new Vector3(side*.187f,.413f,0), .015f, brass, 14);
        }
        var shade = RuralPropGeometry.Lathe("DistrictEmeraldShade", new Vector2[]
        {
            new(.095f,0), new(.102f,.004f), new(.103f,.012f), new(.099f,.02f),
            new(.094f,.059f), new(.082f,.087f), new(.059f,.106f), new(.034f,.114f),
            new(0,.116f), new(.032f,.108f), new(.054f,.101f), new(.076f,.083f),
            new(.088f,.055f), new(.095f,0)
        }, 36);
        var hood = foot + Vector3.Up * .365f;
        RuralPropGeometry.Part(station, "LampHood", shade, hood, green).Scale = new(1.59f, 1, .84f);
        var diffuser = new StandardMaterial3D { EmissionEnabled = true, Emission = new Color("ffdb94") };
        RuralPropGeometry.Tube(station, "LampDiffuser", hood, hood + Vector3.Up * .008f,
            .095f, diffuser, 36).Scale = new(1.59f, 1, .84f);
        station.AddChild(new OmniLight3D { Name = "ReadingLight", Position = foot + new Vector3(.06f,.285f,-.08f),
            LightColor = new Color("ffdfa6"), LightEnergy = .46f, OmniRange = 1.42f });
    }

    private void MountDistrictRoadPlan(Node3D room, Material dark, Material paper)
    {
        // Office wall, with a second print of the settlement road mesh. The registry
        // is assembled after this room, so bind when the public plan receives it.
        var plan = new Node3D { Name = "DistrictRoadPlan", Position = new(-4.22f, 1.87f, -.804f),
            RotationDegrees = Vector3.Zero, Scale = Vector3.One * 1.81f };
        room.AddChild(plan);
        RuralPropGeometry.Block(plan, "Frame", new(1.25f, .92f, .039f), Vector3.Zero, dark);
        RuralPropGeometry.Block(plan, "Paper", new(1.19f, .86f, .004f), new(0, 0, .022f), paper, .001f);
        void MountRoads(Node node)
        {
            if (node is not MeshInstance3D roads || node.Name != "SharedRegistryRoads") return;
            plan.AddChild(new MeshInstance3D { Name = "OfficeRoads", Mesh = roads.Mesh,
                MaterialOverride = roads.MaterialOverride, Position = new(0, .055f, .005f) });
            _publicPlanSurface!.ChildEnteredTree -= MountRoads;
            // House marks follow the streets during the same plan assembly.
            Callable.From(() =>
            {
                if (!GodotObject.IsInstanceValid(plan) || !GodotObject.IsInstanceValid(_publicPlanSurface)) return;
                var homes = _publicPlanSurface.GetChildren().OfType<MeshInstance3D>()
                    .Where(m => m.Name.ToString().StartsWith("MapHouse_", StringComparison.Ordinal))
                    .Select(m => new Transform3D(Basis.FromScale(new(.014f,.011f,.002f)),
                        m.Position + new Vector3(0, .055f, .006f))).ToList();
                if (homes.Count > 0) PolicePaintBatch(plan, "OfficeHouseMarks", homes,
                    new StandardMaterial3D { AlbedoColor = new Color("854537") });
            }).CallDeferred();
        }
        if (_publicPlanSurface is { } source)
        {
            if (source.GetNodeOrNull<MeshInstance3D>("SharedRegistryRoads") is { } roads) MountRoads(roads);
            else source.ChildEnteredTree += MountRoads;
        }
    }

    private void BuildPoliceWritingCorner(Node3D room)
    {
        const float top = .7825f; // existing seat clearance and writing surface
        var desk = RuralPropModels.Desk(room, "PoliceWritingTable", new(4.18f, 0, -.34f), 0, 1.95f, .75f, top);
        FinishDistrictTable(desk);
        var body = new StaticBody3D { Name = "WritingDeskContact", CollisionLayer = 2, CollisionMask = 0 };
        body.SetMeta("collisionOwner", "act1-exterior-architecture");
        body.SetMeta("facilityContact", true);
        desk.AddChild(body);
        RuralPropGeometry.AttachMemberContacts(desk, body);
        _facilityBodies.Add(body);
        var writingChair = PolicePostAssets.Attach(desk, "office_dining_chair", "PoliceWritingChair", new(-.05f, 0, .64f), 180, .88f);
        foreach (var piece in writingChair.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
            piece.MaterialOverride = DistrictWalnut(true);

        // Keep the form at room level for PoliceDeskPrint. The old stack floated
        // 10.5 mm above the top. It now rests on the open writing pad.
        var green = DistrictDeskLeather();
        var chrome = RuralPropMaterials.Surface("metal");
        var ink = RuralPropMaterials.Surface("plastic", "263f61");
        RuralPropGeometry.Block(desk, "WritingPad", new(.61f, .006f, .44f), new(-.035f, top+.003f, 0), green, .002f);
        AddVisualBox(room, "PoliceForms", new(.25f, .014f, .33f), new(4.13f, top+.013f, -.36f), "ded3b7", "paper");
        var pen = new Vector3(.157f, top+.012f, -.06f);
        var axis = new Vector3(.28f, 0, .96f);
        RuralPropGeometry.Tube(desk, "PenBarrel", pen, pen+axis*.119f, .005f, ink, 12);
        RuralPropGeometry.Tube(desk, "PenTip", pen+axis*.119f, pen+axis*.132f, .002f, chrome, 10);
        RuralPropGeometry.Tube(desk, "PenCap", pen-axis*.012f, pen+axis*.032f, .006f, ink, 12);
        RuralPropGeometry.Tube(desk, "PenClip", pen+Vector3.Up*.006f, pen+axis*.03f+Vector3.Up*.006f, .0014f, chrome, 8);

        var walnut = DistrictWalnut(true);
        var ivory = new StandardMaterial3D { AlbedoColor = new Color("e3ddc6") };
        var clock = new Vector3(3.43f, 2.11f, -.838f);
        RuralPropGeometry.Tube(room, "ClockCase", clock, clock + Vector3.Back * .073f, .239f, walnut, 36);

        RuralPropGeometry.Tube(room, "ClockDial", clock + Vector3.Back * .073f,
            clock + Vector3.Back * .078f, .211f, ivory, 36);
        for (var i = 0; i < 12; i++)
        {
            var markDirection = Vector3.Up.Rotated(Vector3.Back, i * Mathf.Tau / 12);
            var centre = clock + Vector3.Back * .082f;
            RuralPropGeometry.Tube(room, "DialMark", centre + markDirection * .165f, centre + markDirection * .196f, .006f, walnut, 6);
        }
        var hub = clock + Vector3.Back * .092f;
        RuralPropGeometry.Tube(room, "ShortHand", hub, hub + new Vector3(.075f, .068f, 0), .009f, walnut, 8);
        RuralPropGeometry.Tube(room, "LongHand", hub, hub + new Vector3(-.133f, .058f, 0), .006f, walnut, 8);

        var row = new Node3D { Name = "WaitingBay", Position = new(5.29f, 0, 2.02f), RotationDegrees = new(0,90,0) };
        room.AddChild(row);
        for (var i = -1; i <= 1; i++) DistrictArmchair(row, "Chair" + i, new(i*.79f, 0, 0));
        RuralPropGeometry.Block(room, "NoticeFrame", new(1.19f,.99f,.053f), new(4.79f,1.81f,-.808f), walnut);
        RuralPropGeometry.Block(room, "Cork", new(1.11f,.91f,.02f), new(4.79f,1.81f,-.776f),
            RuralPropMaterials.Surface("plywood", "b99f70"));
        BuildDistrictBlinds(room, new(3.6f, 0, 4.23f), 180);
    }

    private static void BuildDistrictBlinds(Node3D room, Vector3 at, float yaw)
    {
        var blind = new Node3D { Name = "SlattedBlind", Position = at, RotationDegrees = new(0, yaw, 0) };
        room.AddChild(blind);
        var oak = DistrictWalnut(true);
        RuralPropGeometry.Block(blind, "Headrail", new(1.48f, .095f, .158f), new(0, 2.46f, 0), oak);
        using var sheets = new SurfaceTool();
        sheets.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i < 10; i++)
            WorkshopMember(sheets, new(0, 2.399f - .058f*i, .026f), new(1.40f, .012f, .074f),
                new Basis(Vector3.Right, .51f), .003f);
        RuralPropGeometry.Part(blind, "Slats", sheets.Commit(), Vector3.Zero,
            new StandardMaterial3D { AlbedoColor = new Color("dfd6bd") });
        foreach (var x in new[] { -.5f, .5f })
            RuralPropGeometry.Block(blind, "Tape", new(.018f,.57f,.006f), new(x,2.13f,.06f), oak, .002f);
        RuralPropGeometry.Block(blind, "BottomRail", new(1.41f,.028f,.068f), new(0,1.841f,.028f), oak);
    }

    private void DistrictCabinet(Node3D room, Vector3 at, float yaw)
    {
        var unit = new Node3D { Name = "CardIndex", Position = at, RotationDegrees = new(0,yaw,0) };
        room.AddChild(unit);
        var dark = DistrictWalnut(true);
        var oak = DistrictWalnut();
        var metal = new StandardMaterial3D { AlbedoColor = new Color("b18c52"), Metallic = .6f, Roughness = .33f };
        FacilitySolid(unit, "Carcass", new(2.16f,.86f,.46f), new(0,.43f,0), "775940","wood_furniture")
            .MaterialOverride = dark;
        RuralPropGeometry.Block(unit, "Crown", new(2.21f,.048f,.523f), new(0,.88f,.012f), oak, .009f);
        RuralPropGeometry.Block(unit, "Toe", new(2.18f,.085f,.51f), new(0,.043f,0), dark);
        using var drawers = new SurfaceTool();
        using var pulls = new SurfaceTool();
        drawers.Begin(Mesh.PrimitiveType.Triangles);
        pulls.Begin(Mesh.PrimitiveType.Triangles);
        for (var row = 0; row < 3; row++)
        for (var col = 0; col < 5; col++)
        {
            var centre = new Vector3((col-2)*.423f, .222f + row*.242f, .244f);
            WorkshopMember(drawers, centre, new(.407f,.226f,.034f), edge:.006f);
            WorkshopMember(pulls, centre + new Vector3(0,.036f,.022f), new(.126f,.043f,.009f), edge:.003f);
            WorkshopMember(pulls, centre + new Vector3(0,-.021f,.034f), new(.113f,.018f,.038f),
                new Basis(Vector3.Right, .31f), .005f);
        }
        RuralPropGeometry.Part(unit,"OakDrawers",drawers.Commit(),Vector3.Zero,oak);
        RuralPropGeometry.Part(unit,"BrassPulls",pulls.Commit(),Vector3.Zero,metal);
    }

    private static void FinishDistrictTable(Node3D table)
    {
        var frame = RuralPropMaterials.Surface("steel", "494438");
        foreach (var piece in table.GetChildren().OfType<MeshInstance3D>())
        {
            if (piece.MaterialOverride == RuralPropMaterials.Surface("steel", "46675f"))
                piece.MaterialOverride = frame;
        }
        table.GetNode<MeshInstance3D>("LaminatedTop").MaterialOverride = DistrictWalnut();
        table.GetNode<MeshInstance3D>("ModestyPanel").MaterialOverride = DistrictWalnut(true);
    }

    private void BuildDistrictInterview(Node3D room)
    {
        // A shared table for two, side by side with the yard window.
        var table = RuralPropModels.Desk(room, "InterviewTable", new(-3.64f,0,-4.58f),90,2.22f,1.00f,.765f);
        FacilitySolid(table, "InterviewContact", new(2.22f,.765f,1.0f), new(0,.3825f,0),
            "664634","wood_furniture").Visible = false;
        FinishDistrictTable(table);
        foreach (var side in new[] { -1f, 1f })
        {
            var seat = new Node3D { Name = "InterviewSide", Position = new(-3.64f+side*.96f,0,-4.56f),
                RotationDegrees = new(0,side*90,0) };
            room.AddChild(seat);
            DistrictArmchair(seat,"InterviewChair",Vector3.Zero);
            RuralPropGeometry.Block(table, "Folio", new(.41f,.016f,.30f), new(.04f*side,.773f,.26f*side),
                RuralPropMaterials.Surface("cloth",side < 0 ? "654537" : "394837"), .004f);
        }
        var lampFoot = new Vector3(-.82f, .765f, 0);
        RuralPropGeometry.Part(table, "InterviewLampFoot", RuralPropGeometry.Lathe("InterviewWeightedBase", new Vector2[]
        {
            new(0,0), new(.107f,0), new(.114f,.005f), new(.114f,.013f), new(.108f,.019f),
            new(.072f,.025f), new(.034f,.028f), new(.024f,.034f), new(.024f,.041f), new(0,.041f)
        }, 36), lampFoot, RuralPropMaterials.Surface("steel", "493e37"));
        // The GLB starts at the swivel and the shade extends along local -Z.
        var lamp = PolicePostAssets.Attach(table, "desk_lamp_arm_01", "InterviewLamp",
            lampFoot + Vector3.Up * .041f, -90, .66f);
        lamp.AddChild(new OmniLight3D { Name="InterviewTask", Position = new(0,.67f,-.23f),
            LightColor = new Color("ffdda7"), LightEnergy=.48f, OmniRange=1.72f });
        DistrictCabinet(room, new(-5.52f,0,-2.36f),90);
        BuildDistrictBlinds(room, new(-3.60f,0,-7.23f),0);
        var cupboard = PolicePostAssets.Attach(room,"painted_wooden_cabinet","InterviewCupboard",new(-2.28f,0,-6.88f));
        // Preserve the imported hardware, wear and normal maps on this instance only.
        foreach (var piece in cupboard.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        for (var i = 0; i < piece.GetSurfaceOverrideMaterialCount(); i++)
        {
            if (piece.GetActiveMaterial(i) is not StandardMaterial3D source) continue;
            var enamel = (StandardMaterial3D)source.Duplicate();
            enamel.AlbedoColor *= new Color("89866b");
            piece.SetSurfaceOverrideMaterial(i, enamel);
        }
        FacilitySolid(room,"InterviewStorage",new(1.2f,1.19f,.62f),new(-2.28f,.595f,-6.88f),
            "6b5442","wood_furniture").Visible=false;
    }

    private void BuildDistrictArchive(Node3D room)
    {
        // Rolling access along the east wall, and a return behind the holding room.
        var wood = DistrictWalnut();
        var steel = RuralPropMaterials.Surface("steel","51655d");
        var batches = new[] { wood, steel, RuralPropMaterials.Surface("plywood","c8a572"),
            RuralPropMaterials.Surface("plywood","9c7550"), RuralPropMaterials.Surface("cloth","534c41") };
        var parts = batches.Select(_ => new List<Transform3D>()).ToArray();
        void Add(int finish, Vector3 size, Vector3 pos, Transform3D basis) =>
            parts[finish].Add(basis * new Transform3D(Basis.FromScale(size), pos));
        for (var bay = 0; bay < 5; bay++)
        {
            var side = bay < 3;
            var at = side ? new Vector3(5.47f,0,-2.31f-bay*1.72f) : new Vector3((bay-3)*1.72f-.76f,0,-6.96f);
            var pose = new Transform3D(new Basis(Vector3.Up,side ? -Mathf.Pi/2 : 0),at);
            FacilitySolid(room,"ArchiveBay"+bay,new(1.67f,2.14f,.54f),at+Vector3.Up*1.07f,
                "847158","wood_furniture",pose.Basis.GetEuler()).Visible=false;
            foreach (var x in new[] { -.805f,.805f })
            foreach (var z in new[] { -.23f,.23f })
                Add(1,new(.038f,2.14f,.038f),new(x,1.07f,z),pose);
            for (var row = 0; row < 6; row++)
            {
                var y = .112f+row*.4f;
                Add(0,new(1.664f,.034f,.525f),new(0,y,0),pose);
                if (row==5) break;
                for (var i=0;i<4;i++)
                {
                    if ((i+row*2+bay*3)%7==0) continue;
                    var h=.23f + .035f*((i+row+bay)%3);
                    var centre=new Vector3((i-1.5f)*.38f,y+.017f+h/2,.014f*((row+i)%3));
                    Add(2+(bay+row+i)%2,new(.344f,h,.394f),centre,pose);
                    Add(3,new(.36f,.04f,.41f),centre+Vector3.Up*(h/2-.012f),pose);
                    Add(4,new(.105f,.026f,.007f),centre+Vector3.Back*.199f,pose);
                }
            }
        }
        for (var i=0;i<batches.Length;i++) PolicePaintBatch(room, "Records"+i,parts[i],batches[i]);
        DistrictCabinet(room, new(3.66f,0,-6.97f),0);
    }

    // Padded shell with rolled edges, a stitched perimeter and shallow vertical
    // flutes. The same two meshes are shared by all five chairs in this room.
    private static ArrayMesh DistrictCushion(bool back)
    {
        const int steps = 40;
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        var half = new Vector2(.309f, back ? .273f : .262f);
        float Curve(float v) => Mathf.Sign(v) * Mathf.Pow(Mathf.Abs(v), .39f);
        Vector3 Point(int i, int ring)
        {
            var a = Mathf.Tau * (i % steps) / steps;
            var (radius, depth) = ring switch
            {
                0 => (0f, .046f), 1 => (.85f, .046f), 2 => (.965f, .038f),
                3 => (1f, .012f), 4 => (1f, -.018f), 5 => (.978f, -.035f),
                6 => (.963f, -.031f), 7 => (.951f, -.04f),
                _ => (.94f * (24-ring) / 16f, -.051f)
            };
            var x = Curve(Mathf.Cos(a)) * radius;
            var y = Curve(Mathf.Sin(a)) * radius;
            var z = depth - (back ? .043f*x*x : .022f*x*x);
            if (ring >= 8)
            {
                z -= .022f * (1 - radius*radius);
                if (back)
                    z += .012f * Mathf.Pow(Mathf.Abs(Mathf.Cos(2.5f * Mathf.Pi * x)), 14) * (1-y*y);
            }
            return new(x * half.X, y * half.Y, z);
        }
        void Vertex(int i, int j)
        {
            var point = Point(i, j);
            surface.SetUV(new(point.X, point.Y));
            surface.AddVertex(point);
        }
        for (var j = 0; j < 24; j++)
        for (var i = 0; i < steps; i++)
        {
            if (j != 0) { Vertex(i,j); Vertex(i+1,j); Vertex(i+1,j+1); }
            if (j != 23) { Vertex(i,j); Vertex(i+1,j+1); Vertex(i,j+1); }
        }
        surface.GenerateNormals();
        surface.Index();
        return surface.Commit();
    }

    private ArrayMesh? _districtSeatPad, _districtBackPad;

    private void DistrictArmchair(Node3D room, string name, Vector3 at)
    {
        var seat = new Node3D { Name = name, Position = at };
        room.AddChild(seat);
        var leather = new StandardMaterial3D { AlbedoColor = new Color("534f32"), Roughness = .59f, MetallicSpecular = .23f };
        var wood = DistrictWalnut(true);
        RuralPropGeometry.Part(seat, "Seat", _districtSeatPad ??= DistrictCushion(false),
            new(0, .422f, -.014f), leather, new(90, 0, 0));
        RuralPropGeometry.Part(seat, "Back", _districtBackPad ??= DistrictCushion(true),
            new(0, .725f, .248f), leather, new(8, 0, 0));
        using var frame = new SurfaceTool();
        frame.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var side in new[] { -1f, 1f })
        {
            var x = side * .32f;
            foreach (var z in new[] { -.205f, .213f })
                WorkshopMember(frame, new(x, .32f, z), new(.048f, .644f, .054f),
                    new Basis(Vector3.Right, -Mathf.Sign(z)*.072f), .009f);
            WorkshopMember(frame, new(x, .65f, .01f), new(.076f, .051f, .54f), edge: .019f);
            WorkshopMember(frame, new(0, .347f, side * .205f), new(.64f, .071f, .057f), edge: .007f);
        }
        RuralPropGeometry.Part(seat, "WoodFrame", frame.Commit(), Vector3.Zero, wood);
        FacilitySolid(seat, "SeatContact", new(.698f, .62f, .56f), new(0, .31f, 0),
            "395249", "wood_furniture").Visible = false;
    }

    private void BuildPoliceCell(Node3D room)
    {
        const float z = PolicePartitionZ;
        var bars = new Node3D { Name = "PoliceCellBars" }; room.AddChild(bars);
        // Two fixed barred wings and a gate that stands open against the inside wall.
        foreach (var side in new[] { -1f, 1f })
        {
            var outer = side * (PoliceCellHalf - .06f);
            var jamb = side * .67f;
            FacilitySolid(bars, "BarPanelContact" + side, new(Mathf.Abs(outer - jamb), 2.35f, .055f), new((outer + jamb) * .5f, 1.175f, z), "6c736b", "metal").Visible = false;
            PoliceCellRod(bars, "OuterFramePost" + side, new(outer, .08f, z), new(outer, 2.35f, z), .032f, "778078");
            PoliceCellRod(bars, "GateJambPost" + side, new(jamb, .08f, z), new(jamb, 2.35f, z), .032f, "778078");
            for (var i = 1; i < 7; i++)
            {
                var x = Mathf.Lerp(jamb, outer, i / 7f);
                PoliceCellRod(bars, "Bar" + side + "_" + i, new(x, .10f, z), new(x, 2.35f, z), .013f, "68746d");
            }
            foreach (var y in new[] { .10f, 1.16f, 2.35f })
                PoliceCellRod(bars, "PanelRail" + side + "_" + y, new(outer, y, z), new(jamb, y, z), .021f, "79837b");
        }
        var gate = new Node3D { Name = "PoliceCellOpenGate", Position = new(-.67f, 0, z), RotationDegrees = new(0, -100, 0) }; bars.AddChild(gate);
        FacilitySolid(gate, "OpenGateContact", new(1.28f, 2.3f, .05f), new(-.64f, 1.175f, 0), "707970", "metal").Visible = false;
        PoliceCellRod(gate, "GateOuterPost", new(-1.28f, .08f, 0), new(-1.28f, 2.35f, 0), .032f, "778078");
        PoliceCellRod(gate, "GateHingePost", new(0, .08f, 0), new(0, 2.35f, 0), .032f, "778078");
        for (var i = 1; i < 10; i++) PoliceCellRod(gate, "GateBar" + i, new(-i * .128f, .10f, 0), new(-i * .128f, 2.35f, 0), .013f, "68746d");
        foreach (var y in new[] { .10f, 1.16f, 2.35f }) PoliceCellRod(gate, "GateRail" + y, new(-1.28f, y, 0), new(0, y, 0), .021f, "79837b");
        FacilitySolid(room, "PoliceCellDoorHeader", new(PoliceCellHalf * 2f, .58f, .12f), new(0, 2.71f, z), "b8beb0", "plaster");
        FacilityBench(room, "PoliceCellBunk", new(.996f, 0, -3.08f), 1.71f, 90);
        AddVisualBox(room, "PoliceFoldedBlanket", new(.31f, .09f, .40f), new(.996f, .54f, -3.35f), "888777", "cloth");
        FacilityVessel(room, "PoliceCellEmptyBasin", new(-1.09f, .12f, -3.95f), .16f, .18f, "8b9688", false);
        var mouse = new Node3D { Name = "PoliceCellMouse", Position = new(-1.10f, .012f, -3.4f), Scale = Vector3.One * .65f }; room.AddChild(mouse);
        PoliceEllipsoid(mouse, "MouseBody", new(.047f, .032f, .075f), new(0, .022f, 0), "726c60", "cloth");
        PoliceEllipsoid(mouse, "MouseHead", new(.029f, .025f, .035f), new(0, .032f, .067f), "797367", "cloth");
        foreach (var sign in new[] { -1f, 1f })
        {
            PoliceEllipsoid(mouse, "MouseEar" + sign, new(.019f, .018f, .008f), new(sign * .023f, .055f, .071f), "a39383", "cloth");
            PoliceEllipsoid(mouse, "MouseEye" + sign, new(.003f, .003f, .003f), new(sign * .022f, .038f, .088f), "252925", "metal");
        }
        FacilityRod(mouse, "MouseTail", new(0, .014f, -.065f), new(.095f, .008f, -.15f), .003f, "958879");
        PoliceEllipsoid(room, "PoliceCellPotato", new(.045f, .032f, .06f), new(-1.10f, .032f, -3.27f), "9f8963", "wood");
        var target = FacilityTarget("PoliceCellInspect", "presentation.police-cell", "Осмотреть пустой изолятор", room, new(0, 1.3f, z + .06f), new(1.6f, 1.8f, .08f));
        target.PresentationRepeatAvailable = () => FacilityExteriorActive;
        target.PresentationRepeat = () => PoliceRemark("cellRemark");
    }

    private static void PoliceCellRod(Node3D parent, string name, Vector3 a, Vector3 b, float radius, string tint)
    {
        var delta = b - a;
        var mesh = DiscoveryCylinder(parent, name, radius, radius, delta.Length(), (a + b) * .5f, tint);
        mesh.Quaternion = new Quaternion(Vector3.Up, delta.Normalized());
        mesh.MaterialOverride = RuralPropMaterials.Surface("steel", tint);
    }

    private static MeshInstance3D PoliceEllipsoid(Node3D parent,string name,Vector3 radius,Vector3 at,string color,string surface)
    {
        var mesh=new MeshInstance3D { Name=name, Position=at, Scale=radius,
            Mesh=new SphereMesh { Radius=1,Height=2,RadialSegments=12,Rings=6 },
            MaterialOverride=PainterlyMaterialLibrary.ForColor(color,surface,sheltered:true) };
        parent.AddChild(mesh);return mesh;
    }
}
