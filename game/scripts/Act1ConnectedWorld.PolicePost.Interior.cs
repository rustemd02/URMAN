using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Interior rebuilt from an empty room (author request 12.11.2026). One plan,
    // read from the door: an open counter on the left, visitor seating on the right,
    // and one straight partition across the back with three things in it — the
    // office door, the barred holding room in the middle, the store door.
    private const float PolicePartitionZ = .4f;
    private const float PoliceCellHalf = 1.7f;

    private void BuildPoliceWritingCorner(Node3D room)
    {
        const float top = .7825f; // existing seat clearance and writing surface
        var desk = RuralPropModels.Desk(room, "PoliceWritingTable", new(4.95f, 0, .92f), 0, 1.1f, .60f, top);
        var body = new StaticBody3D { Name = "WritingDeskContact", CollisionLayer = 2, CollisionMask = 0 };
        body.SetMeta("collisionOwner", "act1-exterior-architecture");
        body.SetMeta("facilityContact", true);
        desk.AddChild(body);
        RuralPropGeometry.AttachMemberContacts(desk, body);
        _facilityBodies.Add(body);
        PolicePostAssets.Attach(room, "office_dining_chair", "PoliceWritingChair", new(4.95f, 0, 1.72f), 0, .88f);

        // Keep the form at room level for PoliceDeskPrint. The old stack floated
        // 10.5 mm above the top. It now rests on the open writing pad.
        var green = RuralPropMaterials.Surface("rubber", "36594c");
        var chrome = RuralPropMaterials.Surface("metal");
        var ink = RuralPropMaterials.Surface("plastic", "263f61");
        RuralPropGeometry.Block(desk, "WritingPad", new(.61f, .006f, .44f), new(-.035f, top+.003f, 0), green, .002f);
        AddVisualBox(room, "PoliceForms", new(.25f, .014f, .33f), new(4.9f, top+.013f, .9f), "ded3b7", "paper");
        var pen = new Vector3(.157f, top+.012f, -.06f);
        var axis = new Vector3(.28f, 0, .96f);
        RuralPropGeometry.Tube(desk, "PenBarrel", pen, pen+axis*.119f, .005f, ink, 12);
        RuralPropGeometry.Tube(desk, "PenTip", pen+axis*.119f, pen+axis*.132f, .002f, chrome, 10);
        RuralPropGeometry.Tube(desk, "PenCap", pen-axis*.012f, pen+axis*.032f, .006f, ink, 12);
        RuralPropGeometry.Tube(desk, "PenClip", pen+Vector3.Up*.006f, pen+axis*.03f+Vector3.Up*.006f, .0014f, chrome, 8);

        var board = AddVisualBox(room, "PoliceNoticeBoard", new(1.36f, 1.1f, .04f),
            new(2.47f, 1.82f, PolicePartitionZ+.08f), "796546", "wood_furniture");
        var trim = RuralPropMaterials.Surface("wood", "906440");
        foreach (var side in new[] { -1f, 1f })
        {
            RuralPropGeometry.Block(board, "FrameRail", new(1.36f, .045f, .036f), new(0, side*.5275f, .019f), trim);
            RuralPropGeometry.Block(board, "FrameStile", new(.044f, 1.01f, .036f), new(side*.658f, 0, .019f), trim);
            foreach (var x in new[] { -.42f, 0, .42f })
                RuralPropGeometry.Tube(board, "NoticePin", new(x+side*.17f, .27f, .02f),
                    new(x+side*.17f, .27f, .034f), .007f, chrome, 10);
        }
    }

    private void BuildPoliceInterior(Node3D room)
    {
        const string wall = "c3c8bc";
        const float z = PolicePartitionZ;
        // The partition: solid runs between the two doorways and the cell front.
        foreach (var (from, to) in new[] { (-5.8f, -5.6f), (-4.7f, -PoliceCellHalf), (PoliceCellHalf, 3.2f), (4.1f, 5.8f) })
            FacilitySolid(room, "PolicePartition" + from, new(to - from, 3f, .12f), new((from + to) * .5f, 1.5f, z), wall, "plaster");
        foreach (var x in new[] { -5.15f, 3.65f })
            FacilitySolid(room, "PoliceDoorHeader" + x, new(.9f, .8f, .12f), new(x, 2.6f, z), wall, "plaster");
        FacilitySolid(room, "PoliceCellSideWest", new(.12f, 3f, 7.64f), new(-PoliceCellHalf, 1.5f, -3.48f), wall, "plaster");
        FacilitySolid(room, "PoliceCellSideEast", new(.12f, 3f, 4.76f), new(PoliceCellHalf, 1.5f, -2.04f), wall, "plaster");
        // Keep the original holding room shallow. The archive behind it opens
        // into the store through a gap in the right partition.
        FacilitySolid(room, "PoliceArchiveWall", new(3.28f, 3, .12f), new(0, 1.5f, -4.36f), wall, "plaster");
        FacilityManualDoor(room, "PoliceOfficeDoor", "police.office", new(-5.6f, 0, z), .86f, 2.17f, 90, -88);
        FacilityManualDoor(room, "PoliceStoreDoor", "police.store", new(3.2f, 0, z), .86f, 2.17f, 90, -88);

        // Reception: the officer's desk behind an open counter, closed on the lobby side by a low return.
        PolicePostAssets.Attach(room, "metal_office_desk", "PoliceServiceDesk", new(-3.1f, 0, 2.05f), 180);
        FacilitySolid(room, "PoliceDeskContact", new(2.02f, .77f, .91f), new(-3.1f, .385f, 2.05f), "6d5d46", "wood_furniture").Visible = false;
        FacilitySolid(room, "PoliceCounterWest", new(.95f, 1.05f, .5f), new(-5.3f, .525f, 2.1f), "8a7558", "wood_furniture");
        FacilitySolid(room, "PoliceCounterReturn", new(.14f, 1.05f, 1.62f), new(-1.25f, .525f, 1.27f), "8a7558", "wood_furniture");
        FacilitySolid(room, "PoliceCounterReturnTop", new(.26f, .04f, 1.7f), new(-1.25f, 1.07f, 1.27f), "997d59", "wood_furniture");
        FacilitySolid(room, "PoliceWritingLedge", new(3.59f, .053f, .25f), new(-3.1f, .82f, 2.459f), "997d59", "wood_furniture").Visible = false;
        AddVisualBox(room, "PoliceLedger", new(.30f, .025f, .37f), new(-3.27f, .80f, 1.83f), "bbaa87", "paper");
        AddVisualBox(room, "PolicePaperStack", new(.22f, .04f, .30f), new(-2.79f, .8075f, 1.88f), "ded6bd", "paper");
        PolicePostAssets.Attach(room, "rotary_phone", "PoliceTelephone", new(-3.83f, .788f, 1.84f), -20);
        FacilityVessel(room, "PoliceTeaMug", new(-2.52f, .843f, 1.76f), .055f, .11f, "9ba99d", true);

        // A shared three-seat waiting row, with the radiator behind the backs.
        for (var i = 0; i < 3; i++)
            DistrictArmchair(room, "WaitingSeat" + i, new(2.62f + i * .79f, 0, 3.70f));
        foreach (var x in new[] { -4.32f, -3.48f })
            DistrictArmchair(room, "VisitorSeat" + x, new(x, 0, -3.96f));
        BuildPoliceWritingCorner(room);
        for (var i = 0; i < 4; i++)
            FacilityRod(room, "PoliceCoatHook" + i, new(5.72f, 1.68f, 2.1f + i * .25f), new(5.6f, 1.75f, 2.1f + i * .25f), .018f, "6d716a");

        // Office, behind the left door.
        PolicePostAssets.Attach(room, "metal_office_desk", "PoliceStaffDesk", new(-3.9f, 0, -5.15f), 180);
        FacilitySolid(room, "PoliceStaffDeskContact", new(2.02f, .77f, .95f), new(-3.9f, .385f, -5.15f), "6d5d46", "wood_furniture").Visible = false;
        PolicePostAssets.Attach(room, "office_chair", "PoliceStaffChair", new(-3.9f, 0, -6.03f));
        AddVisualBox(room, "PoliceStaffBlankFiles", new(.23f, .035f, .29f), new(-4.46f, .805f, -5.18f), "d4cab4", "paper");
        PolicePostAssets.Attach(room, "painted_wooden_cabinet", "PoliceFilesCabinet", new(-5.3f, 0, -1.3f), 90);
        FacilitySolid(room, "PoliceFilesContact", new(.62f, 1.18f, 1.20f), new(-5.3f, .59f, -1.3f), "727c75", "wood_furniture").Visible = false;

        // Store, behind the right door: a cupboard and open shelves with boxes.
        FacilitySolid(room, "PoliceStoreCupboard", new(1.4f, 1.85f, .55f), new(4.9f, .925f, -6.95f), "848d80", "wood_furniture");
        foreach (var end in new[] { -3.2f, -.6f })
            FacilitySolid(room, "PoliceStoreUpright" + end, new(.45f, 1.9f, .05f), new(5.52f, .95f, end), "74604a", "wood_furniture");
        for (var level = 0; level < 4; level++)
        {
            FacilitySolid(room, "PoliceStoreShelf" + level, new(.45f, .04f, 2.6f), new(5.52f, .3f + level * .5f, -1.9f), "74604a", "wood_furniture");
            for (var box = 0; box < 3; box++)
                AddVisualBox(room, $"PoliceStoreBox{level}_{box}", new(.34f, .26f + (level + box) % 2 * .08f, .5f),
                    new(5.5f, .45f + level * .5f + (level + box) % 2 * .04f, -2.7f + box * .8f + level % 2 * .12f), box % 2 == 0 ? "a08f6c" : "8d8a7c", "paper");
        }

        FitDistrictRooms(room);
        FacilityLamp(room, "PoliceLobbyLight", new(.6f, 2.78f, 2.5f), "f0e3c6", .9f, 7.5f);
        FacilityLamp(room, "PoliceDeskLight", new(-3.1f, 2.7f, 1.4f), "efdfba", .6f, 4);
        FacilityLamp(room, "PoliceOfficeLight", new(-3.7f, 2.75f, -4.5f), "e8dcc0", .6f, 5);
        FacilityLamp(room, "PoliceStoreLight", new(3.7f, 2.75f, -3.0f), "e2dec9", .5f, 5);
        FacilityLamp(room, "PoliceCellLight", new(0, 2.70f, -2.0f), "d4dbca", .4f, 4);
        BuildPoliceCell(room);
        BuildPoliceOfficer(room);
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
        var leather = new StandardMaterial3D { AlbedoColor = new Color("41765b"), Roughness = .53f };
        var wood = RuralPropMaterials.Surface("wood", "9e7958");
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

    private void FitDistrictJoinery(Node3D room)
    {
        var walnut = RuralPropMaterials.Surface("wood", "b8936b");
        var dark = RuralPropMaterials.Surface("wood", "75583c");
        var brass = new StandardMaterial3D { AlbedoColor = new Color("c29a5b"), Metallic = .45f, Roughness = .36f };
        var green = RuralPropMaterials.Surface("enamel", "286648");
        var paper = new StandardMaterial3D { AlbedoColor = new Color("eee3c5"), Roughness = .95f };
        void Part(string name, Vector3 size, Vector3 at, Material material, float edge = .005f) =>
            RuralPropGeometry.Block(room, name, size, at, material, edge);

        // Ribbed privacy screens stop at the two existing jambs. Keep 1.34 m clear.
        var opal = new StandardMaterial3D { AlbedoColor = new Color("a6bbb4"), Roughness = .38f };
        using var ribs = new SurfaceTool();
        ribs.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var side in new[] { -1f, 1f })
        {
            var x = side * 1.158f;
            Part("PrivacyPlinth", new(.958f, .84f, .076f), new(x, .42f, .49f), dark);
            Part("RaisedPanel", new(.812f, .655f, .035f), new(x, .43f, .532f), walnut, .015f);
            Part("GroundGlass", new(.93f, 1.52f, .028f), new(x, 1.6f, .507f), opal);
            for (var i = -10; i <= 10; i++)
                WorkshopMember(ribs, new(x + i * .041f, 1.6f, .525f), new(.014f, 1.52f, .012f), edge: .004f);
            foreach (var dx in new[] { -.45f, .45f })
                Part("PrivacyStile", new(.074f, 2.41f, .107f), new(x + dx, 1.205f, .506f), walnut);
            foreach (var y in new[] { .84f, 1.92f, 2.37f })
                Part("PrivacyRail", new(.91f, .075f, .092f), new(x, y, .513f), walnut);
        }
        RuralPropGeometry.Part(room, "ReededGlass", ribs.Commit(), Vector3.Zero, opal);
        Part("PartitionCap", new(3.30f, .103f, .14f), new(0, 2.428f, .501f), dark);
        Part("CounterEdge", new(3.58f, .023f, .027f), new(-3.1f, .821f, 2.585f), brass);
        Part("CounterInlay", new(3.55f, .016f, .012f), new(-3.1f, .714f, 2.602f), brass);
        Part("CounterTop", new(3.59f, .053f, .25f), new(-3.1f, .82f, 2.459f), walnut, .011f);

        // Banker's lamp, enamel hood supported by two brass pivots.
        var foot = new Vector3(-2.31f, .789f, 1.99f);
        RuralPropGeometry.Part(room, "LampPedestal", RuralPropGeometry.Lathe("DistrictPedestal", new Vector2[]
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
            RuralPropGeometry.Part(room, "LampFork", fork, foot, brass, new(0, side > 0 ? 0 : 180, 0));
            RuralPropGeometry.Tube(room, "LampPivot", foot + new Vector3(side*.12f,.413f,0),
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
        RuralPropGeometry.Part(room, "LampHood", shade, hood, green).Scale = new(1.59f, 1, .84f);
        var diffuser = new StandardMaterial3D { EmissionEnabled = true, Emission = new Color("ffdb94") };
        RuralPropGeometry.Tube(room, "LampDiffuser", hood, hood + Vector3.Up * .008f,
            .095f, diffuser, 36).Scale = new(1.59f, 1, .84f);

        // Paired shallow pigeonholes flank the clock above the duty chair.
        var binders = new[] { green, RuralPropMaterials.Surface("plywood", "bc9e71"),
            RuralPropMaterials.Surface("steel", "7c4335"), paper };
        var rings = new List<Transform3D>();
        var files = binders.Select(_ => new List<Transform3D>()).ToArray();
        foreach (var x in new[] { -4.13f, -2.05f })
        {
            Part("PigeonBack", new(.92f, 1.47f, .046f), new(x, 1.718f, .482f), dark);
            foreach (var dx in new[] { -.45f, .45f })
                Part("PigeonEnd", new(.046f, 1.47f, .294f), new(x + dx, 1.718f, .612f), walnut);
            for (var row = 0; row <= 3; row++)
            {
                var y = 1.014f + row * .465f;
                Part("PigeonShelf", new(.94f, .038f, .312f), new(x, y, .619f), walnut);
                if (row == 3) break;
                for (var i = 0; i < 6 + row; i++)
                {
                    var dx = x - .367f + .096f * i;
                    var h = .321f + .016f * ((row + i) % 4);
                    rings.Add(new Transform3D(Basis.FromScale(new(.035f, .017f, .008f)),
                        new(dx, y + .089f, .764f)));
                    files[(i / 3 + row) % 3].Add(new Transform3D(Basis.FromScale(new(.09f, h, .237f)),
                        new(dx, y + .019f + h/2, .642f)));
                    files[3].Add(new Transform3D(Basis.FromScale(new(.06f, .095f, .005f)),
                        new(dx, y + .222f, .763f)));
                }
            }
        }

        PolicePaintBatch(room, "FilePulls", rings, brass);
        for (var i = 0; i < binders.Length; i++)
            PolicePaintBatch(room, "BinderBatch" + i, files[i], binders[i]);

        // Office wall, with a second print of the settlement road mesh. The registry
        // is assembled after this room, so bind when the public plan receives it.
        var plan = new Node3D { Name = "DistrictRoadPlan", Position = new(-1.78f, 1.86f, -4.32f),
            RotationDegrees = new(0, -90, 0), Scale = Vector3.One * 1.72f };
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
        FacilitySolid(room, "PoliceCredenza", new(.50f, .77f, 2.93f), new(-2.017f, .385f, -4.32f),
            "997d61", "wood_furniture").MaterialOverride = walnut;
        Part("StaffDeskFacing", new(1.94f, .60f, .038f), new(-3.9f, .42f, -4.661f), walnut);
        Part("StaffDeskLip", new(2.02f, .056f, .067f), new(-3.9f, .752f, -4.668f), dark);
        Part("CabinetTop", new(.55f, .055f, 3.01f), new(-2.033f, .798f, -4.32f), dark);
        for (var i = 0; i < 5; i++)
        {
            var z = -5.48f + i * .58f;
            Part("CabinetDoor", new(.035f, .66f, .558f), new(-2.28f, .398f, z), dark);
            Part("Pull", new(.041f, .023f, .157f), new(-2.31f, .61f, z), brass);
        }
        Part("BlindHead", new(1.46f, .088f, .125f), new(-3.6f, 2.435f, -7.24f), walnut);
        for (var i = 0; i < 12; i++)
            RuralPropGeometry.Block(room, "Slat", new(1.388f, .018f, .079f),
                new(-3.6f, 2.363f - i * .063f, -7.212f), paper, .003f, new(27, 0, 0));
        foreach (var dx in new[] { -.48f, .48f })
            Part("BlindTape", new(.016f, .78f, .008f), new(-3.6f + dx, 2.02f, -7.172f), walnut, .002f);
        room.AddChild(new OmniLight3D { Name = "DistrictOfficeTask", Position = new(-3.32f, 1.18f, -5.27f),
            LightColor = new Color("ffe1ad"), LightEnergy = .59f, OmniRange = 2.2f, ShadowEnabled = false });
    }

    private void FitDistrictRooms(Node3D room)
    {
        var oak = RuralPropMaterials.Surface("wood", "836347");
        var walnut = RuralPropMaterials.Surface("wood", "584535");
        var zinc = RuralPropMaterials.Surface("zinc", "747b76");
        var felt = RuralPropMaterials.Surface("rubber", "384a42");
        void Part(string name, Vector3 size, Vector3 at, Material material) =>
            RuralPropGeometry.Block(room, name, size, at, material, .004f);

        FitDistrictJoinery(room);
        var clock = new Vector3(-3.07f, 2.03f, .46f);
        RuralPropGeometry.Tube(room, "ClockCase", clock, clock + Vector3.Back * .073f, .239f, walnut, 36);
        var ivory = new StandardMaterial3D { AlbedoColor = new Color("e3ddc6") };
        RuralPropGeometry.Tube(room, "ClockDial", clock + Vector3.Back * .073f,
            clock + Vector3.Back * .078f, .211f, ivory, 36);
        for (var i = 0; i < 12; i++)
        {
            var axis = Vector3.Up.Rotated(Vector3.Back, i * Mathf.Tau / 12);
            var centre = clock + Vector3.Back * .082f;
            RuralPropGeometry.Tube(room, "DialMark", centre + axis * .165f, centre + axis * .196f, .006f, walnut, 6);
        }
        var hub = clock + Vector3.Back * .092f;
        RuralPropGeometry.Tube(room, "ShortHand", hub, hub + new Vector3(.075f, .068f, 0), .009f, walnut, 8);
        RuralPropGeometry.Tube(room, "LongHand", hub, hub + new Vector3(-.133f, .058f, 0), .006f, walnut, 8);
        room.AddChild(new OmniLight3D { Name = "DistrictTaskLight", Position = new(-2.33f, 1.12f, 1.97f),
            LightColor = new Color("ffdfaa"), LightEnergy = .42f, OmniRange = 1.92f, ShadowEnabled = false });

        // Open counter, with papers on the visitor side.
        FacilitySolid(room, "PoliceCounterFront", new(3.57f, .79f, .085f),
            new(-3.1f, .395f, 2.535f), "795943", "wood_furniture");
        Part("CounterPlinth", new(3.59f, .085f, .06f), new(-3.1f, .047f, 2.59f), walnut);
        for (var i = 0; i < 6; i++)
            Part("CounterPanel", new(.56f, .62f, .025f), new(-4.575f + .59f*i, .425f, 2.585f), oak);
        Part("DocumentTray", new(.64f, .009f, .225f), new(-3.1f, .851f, 2.46f), felt);
        foreach (var x in new[] { -4.86f, -1.34f })
        {
            Part("CounterEnd", new(.08f, .81f, .57f), new(x, .405f, 2.306f), walnut);
        }
        Part("CoatRail", new(.095f, .16f, 1.12f), new(5.755f, 1.67f, 2.48f), oak);
        Part("EntranceMat", new(1.42f, .012f, .82f), new(0, .007f, 3.64f), felt);
        Part("DeskMat", new(.74f, .009f, .46f), new(-3.80f, .792f, -5.13f), felt);
        PolicePostAssets.Attach(room, "desk_lamp_arm_01", "DistrictStaffLamp", new(-3.17f, .788f, -5.27f), 35, .63f);
        Part("OfficeSill", new(1.52f, .064f, .30f), new(-3.6f, 1.07f, -7.28f), oak);

        var carton = RuralPropMaterials.Surface("plywood", "9a7e58");
        var lid = RuralPropMaterials.Surface("plywood", "bea57a");
        foreach (var box in room.GetChildren().OfType<MeshInstance3D>()
            .Where(item => item.Name.ToString().StartsWith("PoliceStoreBox", StringComparison.Ordinal)).ToArray())
        {
            box.MaterialOverride = carton;
            var top = box.Position + Vector3.Up * box.GetAabb().Size.Y / 2;
            Part("CartonLid", new(.356f, .038f, .516f), top - Vector3.Up * .016f, lid);
            Part("CartonGrip", new(.006f, .028f, .115f), top + new Vector3(-.17f, -.092f, 0), walnut);
        }

        // Closed folders on deep shelves in the rear archive.
        FacilitySolid(room, "PoliceArchiveContact", new(2.94f, 2.19f, .45f),
            new(0, 1.095f, -7.055f), "796449", "wood_furniture").Visible = false;
        foreach (var x in new[] { -1.44f, 0f, 1.44f })
            Part("ArchiveEnd", new(.05f, 2.19f, .45f), new(x, 1.095f, -7.055f), walnut);
        using var folders = new SurfaceTool();
        folders.Begin(Mesh.PrimitiveType.Triangles);
        for (var row = 0; row < 6; row++)
        {
            var y = .14f + row * .405f;
            Part("ArchiveShelf", new(2.94f, .036f, .445f), new(0, y, -7.055f), oak);
            if (row == 5) break;
            foreach (var side in new[] { -1, 1 })
                for (var i = 0; i < 10 + (row + side) % 3; i++)
                {
                    var h = .31f + .012f * ((row + i) % 3);
                    WorkshopMember(folders, new(side * (.10f + i * .105f), y + .018f + h/2, -7.02f),
                        new(.097f, h, .34f), edge: .004f);
                }
        }
        RuralPropGeometry.Part(room, "ArchiveFolders", folders.Commit(), Vector3.Zero,
            RuralPropMaterials.Surface("plywood", "ac976c"));
        FacilityLamp(room, "PoliceArchiveLight", new(.35f, 2.73f, -5.82f), "e8dbbd", .62f, 4);
        foreach (var x in new[] { 4.56f, 5.24f })
        {
            Part("StoreDoor", new(.665f, 1.73f, .035f), new(x, .935f, -6.66f), oak);
            Part("StoreHandle", new(.035f, .17f, .05f), new(x < 4.9f ? 4.82f : 4.98f, .99f, -6.62f), zinc);
        }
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
        FacilityBench(room, "PoliceCellBunk", new(1.25f, 0, -2.7f), 1.9f, 90);
        AddVisualBox(room, "PoliceFoldedBlanket", new(.31f, .09f, .40f), new(1.25f, .54f, -3.35f), "888777", "cloth");
        FacilityVessel(room, "PoliceCellEmptyBasin", new(-1.25f, .12f, -3.95f), .16f, .18f, "8b9688", false);
        var mouse = new Node3D { Name = "PoliceCellMouse", Position = new(-1.2f, .012f, -3.4f), Scale = Vector3.One * .65f }; room.AddChild(mouse);
        PoliceEllipsoid(mouse, "MouseBody", new(.047f, .032f, .075f), new(0, .022f, 0), "726c60", "cloth");
        PoliceEllipsoid(mouse, "MouseHead", new(.029f, .025f, .035f), new(0, .032f, .067f), "797367", "cloth");
        foreach (var sign in new[] { -1f, 1f })
        {
            PoliceEllipsoid(mouse, "MouseEar" + sign, new(.019f, .018f, .008f), new(sign * .023f, .055f, .071f), "a39383", "cloth");
            PoliceEllipsoid(mouse, "MouseEye" + sign, new(.003f, .003f, .003f), new(sign * .022f, .038f, .088f), "252925", "metal");
        }
        FacilityRod(mouse, "MouseTail", new(0, .014f, -.065f), new(.095f, .008f, -.15f), .003f, "958879");
        PoliceEllipsoid(room, "PoliceCellPotato", new(.045f, .032f, .06f), new(-1.2f, .032f, -3.27f), "9f8963", "wood");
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
