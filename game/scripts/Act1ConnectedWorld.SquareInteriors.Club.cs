using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Club-local metres. Front faces +Z. The exterior, PA fixtures and
    // click targets all use these same wall faces and opening centres.
    private static class ClubPlan
    {
        public const float Width = 16f, Depth = 12f, Height = 4.2f, Wall = .35f;
        public const float HalfX = Width / 2 - Wall, HalfZ = Depth / 2 - Wall;
        public const float Foyer = 2.35f, Wing = 4.95f, Partition = .30f, SideCeiling = 3.4f;
        public const float Stage = -2f, Deck = .60f, SideDoor = 4.10f, SideWidth = 1.25f;
        public const float HouseDoor = 2.20f, ServiceDoor = 1.32f, LandingZ = -3.60f;
        public const float StairX = 6.18f, StairBack = -2.91f, Tread = .36f;
        public const float HallFace = Foyer - Partition / 2, FoyerFace = Foyer + Partition / 2;
        public const float HallHalf = Wing - Partition / 2, WingStart = Wing + Partition / 2;
        public const float SpeakerHeight = 3.13f, SpeakerZ = Stage + .19f;
        // Preserve the ordinary camera layer and the clinic's two reflection
        // layers (18 and 19). These extra bits only select indoor light receivers.
        public const uint HallLight = 1u << 17, LobbyLight = 1u << 16, WingLight = 1u << 15;
        public static uint Receiver(Vector3 point) =>
            point.Z >= Foyer ? LobbyLight : Math.Abs(point.X) >= Wing ? WingLight : HallLight;
    }

    private IEnumerable<Action> BuildClubInteriorJobs(Node3D club, Material outer, Material trim)
    {
        const float h = ClubPlan.Height, t = ClubPlan.Wall, ix = ClubPlan.HalfX, iz = ClubPlan.HalfZ;
        const float foyer = ClubPlan.Foyer, wing = ClubPlan.Wing, low = ClubPlan.SideCeiling;
        var cream = Mat("efe3c9", "wall_institution");
        var dado = PainterlyMaterialLibrary.ForDadoWall("efe0c3", "9a7c62", 1.4f);
        club.SetMeta("footstepSurface", "herringbone_parquet");
        club.SetMeta("woodCreak", true);
        var body = SBody(club, "ClubFurnitureBody");

        var front = new List<Opening> { new(0, 0, 2f, 2.45f, Door: true) };
        foreach (var x in new[] { -6f, -2.8f, 2.8f, 6f }) front.Add(new(x, .62f, 1.78f, 2.34f, Lit: x is > -3f and < 0f));
        var frontWall = SWall(club, "FrontWall", new(0, 0, iz + t / 2), 0, ClubPlan.Width, h, t, outer, dado, trim, front);
        // Behind the backdrop the wall is solid. The two high windows
        // illuminate the actual sewing and prop tables on the raised deck.
        SWall(club, "BackWall", new(0, 0, -iz - t / 2), 180, ClubPlan.Width, h, t, outer, dado, trim,
            [new(-6.3f, 1.52f, 1.25f, 1.25f), new(6.3f, 1.52f, 1.25f, 1.25f)]);
        foreach (var s in new[] { -1f, 1f })
        {
            SWall(club, s > 0 ? "EastWall" : "WestWall", new(s * (ix + t / 2), 0, 0), s * 90,
                iz * 2, h, t, outer, dado, trim,
                [new(-s * 4.22f, 1.04f, 1.18f, 1.58f), new(-s * 1.15f, 1.10f, 1.16f, 1.40f),
                    new(s * 1.63f, 1.1f, 1.18f, 1.45f), new(s * 4.30f, 1.52f, 1.22f, 1.25f)]);
        }
        Superorganism.Paint(club, new(0, 1.88f, -ClubPlan.Depth/2-.009f), 180, 3, 5.4f,
            "ЭТО СУПЕРОРГАНИЗМ");
        Superorganism.Note(club, new(1.48f, 1.57f, ClubPlan.Depth/2+.004f), new(0, 0, 5), .55f,
            "Зал был пуст.\nКто хлопал\nна третьем ряду?", "Два билета.\nНа обоих написано\n«Суперорганизм».");
        Superorganism.Note(club, new(-3.9f, 1.39f, -ClubPlan.Depth/2-.004f), new(0, 180, -6), .65f,
            "Занавес не открывать.\nОн смотрит из зала.");
        var parquet = (StandardMaterial3D)CivicSurfaceLibrary.Parquet().Duplicate();
        parquet.AlbedoColor = new Color(1f, .84f, .68f);
        // The parquet recipe uses world metres for UVs. Split at partition
        // centres so one light cannot wash the floor through a solid wall.
        void Floor(string name, float x, float width, float back, float frontZ) =>
            CivicSurfaceLibrary.Floor(club, name, new(width, frontZ - back),
                new(x, .002f, (back + frontZ) / 2)).MaterialOverride = parquet;
        Floor("ClubFloor", 0, wing * 2, ClubPlan.Stage, foyer);
        Floor("FoyerParquet", 0, ix * 2, foyer, iz);
        foreach (var s in new[] { -1f, 1f })
            Floor("WingParquet", s * (ix + wing) / 2, ix - wing, ClubPlan.StairBack, foyer);
        InteriorReflectionProbes.Add(club, "ClubReflectionProbe", new(0, h * .5f, 0), new(ix * 2, h, iz * 2));
        AddHallTrim(club, "ClubHall", ix, iz, h, front: false);
        SBox(club, null, "HallCeiling", new(wing * 2, .08f, foyer + iz), new(0, h - .04f, (foyer - iz) / 2), cream);
        SBox(club, null, "FoyerCeiling", new(ix * 2, .08f, iz - foyer), new(0, low - .04f, (foyer + iz) / 2), cream);

        // A single, continuous foyer. The two service rooms now start BEHIND
        // it. Their lower doors lead to a real flight up to each stage wing.
        var foyerWall = SWall(club, "FoyerWall", new(0, 0, foyer), 180, ix * 2, h, ClubPlan.Partition,
            dado, dado, trim, [new(0, 0, ClubPlan.HouseDoor, 2.67f, Door: true),
                new(-ClubPlan.SideDoor, 0, ClubPlan.SideWidth, 2.24f, Door: true),
                new(ClubPlan.SideDoor, 0, ClubPlan.SideWidth, 2.24f, Door: true)]);
        ToneWallSkins(foyerWall);
        foreach (var s in new[] { -1f, 1f })
        {
            SBox(club, null, "WingCeiling", new(ix - wing, .08f, iz + foyer),
                new(s * (ix + wing) / 2, low - .04f, (foyer - iz) / 2), cream);
            SBox(club, null, "HallDadoRailFoyer", new(2.31f, .06f, .04f),
                new(s * 2.29f, 1.41f, ClubPlan.HallFace - .02f), trim, shadow: false);
            var mid = (ClubPlan.HallFace - iz) / 2;
            SWall(club, "WingWall", new(s * wing, 0, mid), s * 90, iz + ClubPlan.HallFace, h,
                ClubPlan.Partition, cream, dado, trim,
                [new(s * (mid - 1.32f), 0, ClubPlan.ServiceDoor, 2.24f, Door: true),
                    new(s * (mid - ClubPlan.LandingZ), ClubPlan.Deck, ClubPlan.ServiceDoor, 2.2f, Door: true)]);
            var centre = (ix + ClubPlan.WingStart) / 2;
            SWall(club, "ServiceCross", new(s * centre, 0, 0), 0, ix - ClubPlan.WingStart, low, .16f,
                cream, cream, trim, [new(s * (ClubPlan.StairX - centre), 0, ClubPlan.ServiceDoor, 2.25f, Door: true)]);
            SBox(club, null, "HallDadoRail", new(.04f, .06f, 2.55f),
                new(s * (ClubPlan.HallHalf - .02f), 1.41f, -.67f), trim, shadow: false);
            BuildClubFlight(club, s, trim);
        }

        var lamps = new List<VisualInstance3D>();
        yield return () => BuildClubFoyer(club, body);
        yield return () => BuildClubHall(club, body, h, ClubPlan.Deck, ClubPlan.Stage, lamps);
        yield return () => BuildClubWings(club, body);
        yield return () => BuildClubDoorSet(club, frontWall, foyerWall, lamps);
        // Keep interior light off the exterior plaster, grounds and adjacent
        // buildings even when shadow maps are disabled. Keep camera layer 1.
        foreach (var part in club.FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>())
        {
            if (!TryGetRelativeTransform(part, club, out var pose)) continue;
            var at = pose.Origin;
            if (Math.Abs(at.X) <= ix + .14f && Math.Abs(at.Z) <= iz + .14f && at.Y >= 0 && at.Y < h)
                part.Layers |= ClubPlan.Receiver(at);
        }
        AttachSquareShellOccluder(club);
        club.SetMeta("interiorHalfSize", new Vector2(ix, iz));
        club.SetMeta("interiorCeiling", h);
        club.SetMeta("storeys", 1);
        club.SetMeta("interior", "village club; glazed entrance, cloakroom, 48 seats, two working stairs and stage");
    }

    private static void BuildClubFlight(Node3D club, float s, Material trim)
    {
        const float rear = ClubPlan.StairBack, run = ClubPlan.Tread, deck = ClubPlan.Deck;
        const float first = rear + run * 4, centre = ClubPlan.StairX;
        const float width = ClubPlan.HalfX - ClubPlan.WingStart, length = ClubPlan.HalfZ + rear;
        var stair = SBody(club, "BackstageStairBody");
        stair.SetMeta("footstepSurface", "herringbone_parquet");
        var timber = Mat("7d6548", "wood_furniture");
        for (var i = 0; i < 4; i++)
        {
            var top = deck * (i + 1) / 4;
            var z = first - (i + .5f) * run;
            SBox(club, stair, $"BackStep{s}_{i}", new(1.46f, top, run), new(s * centre, top / 2, z), timber);
            CivicSurfaceLibrary.Floor(club, $"BackStepParquet{s}_{i}", new(1.46f, run), new(s * centre, top + .002f, z));
            SBox(club, null, "StepEdge", new(1.46f, .025f, .026f),
                new(s * centre, top - .015f, z + run / 2), trim, shadow: false);
        }
        var deckAt = new Vector3(s * (ClubPlan.WingStart + width / 2), deck / 2, rear - length / 2);
        SBox(club, stair, $"BackPlatform{s}", new(width, deck, length), deckAt, timber);
        CivicSurfaceLibrary.Floor(club, $"BackLandingParquet{s}", new(width, length), new(deckAt.X, deck + .002f, deckAt.Z));
        var rail = RuralPropMaterials.Surface("steel", "585e56");
        var x = s * (centre + .705f);
        var lower = new Vector3(x, 1.01f, first - .08f);
        var upper = new Vector3(x, deck + .86f, rear + .075f);
        var handrail = new Node3D { Name = "StageHandrail" };
        club.AddChild(handrail);
        RuralPropGeometry.Tube(handrail, "StairRail", lower, upper, .029f, RuralPropMaterials.Surface("wood"));
        RuralPropGeometry.Tube(handrail, "StairPost", lower with { Y = .15f }, lower, .019f, rail);
        RuralPropGeometry.Tube(handrail, "StairPost", upper with { Y = deck }, upper, .019f, rail);
        RuralPropGeometry.AttachMemberContacts(handrail, stair);
        const float railWidth = ClubPlan.HalfX - centre - .705f;
        SBox(club, stair, "RailReturn", new(railWidth, .92f, .06f),
            new(s * (centre + .705f + railWidth / 2), deck + .46f, rear - .04f), timber);
    }

    // A wall whose room-facing side is the *skin* (SWall only measures the dado on the core)
    // needs its skin meshes anchored to the floor too. Same deferred call SWall makes.
    private static void ToneWallSkins(Node3D wall)
    {
        foreach (var child in wall.GetChildren())
            if (child is MeshInstance3D skin && skin.Name.ToString().EndsWith("Skin", StringComparison.Ordinal))
                Callable.From(() =>
                {
                    if (GodotObject.IsInstanceValid(skin) && skin.IsInsideTree() && GodotObject.IsInstanceValid(wall) && wall.IsInsideTree())
                        PainterlyMaterialLibrary.SetGroundContact(skin, wall.GlobalPosition.Y);
                }).CallDeferred();
    }

    private void BuildClubFoyer(Node3D club, StaticBody3D body)
    {
        // A draught lobby behind the outward-swinging street doors. Side
        // screens end a full metre ahead of the open auditorium leaves.
        const float sideX = 1.83f, faceZ = 4.65f, edgeX = 1.10f;
        var timber = RuralPropMaterials.Surface("wood", "9e7954");
        var brass = RuralPropMaterials.Surface("brass");
        foreach (var s in new[] { -1f, 1f })
        {
            var x = s * sideX;
            var z = (faceZ + ClubPlan.HalfZ) / 2;
            SBox(club, body, "LobbyDado", new(.085f, .85f, 1f), new(x, .425f, z), timber);
            SBox(club, body, "LobbyGlass", new(.018f, 1.52f, 1f), new(x, 1.61f, z), SquareGlass, shadow: false);
            SBox(club, null, "LobbyRail", new(.094f, .06f, 1f), new(x, .86f, z), timber, shadow: false);
            SBox(club, null, "LobbyRail", new(.094f, .06f, 1f), new(x, 2.37f, z), timber, shadow: false);
            SBox(club, null, "LobbyPost", new(.085f, 2.40f, .08f), new(x, 1.2f, ClubPlan.HalfZ - .04f), timber);
            foreach (var post in new[] { sideX, edgeX })
                SBox(club, body, "LobbyPost", new(.085f, 2.40f, .085f), new(s * post, 1.2f, faceZ), timber);
            var mid = s * (sideX + edgeX) / 2;
            SBox(club, body, "LobbyReturn", new(sideX - edgeX, .85f, .075f), new(mid, .425f, faceZ), timber);
            SBox(club, body, "LobbyReturnGlass", new(sideX - edgeX, 1.51f, .018f), new(mid, 1.61f, faceZ), SquareGlass, shadow: false);
            SBox(club, null, "LobbyRail", new(sideX - edgeX, .06f, .085f), new(mid, .86f, faceZ), timber, shadow: false);
        }
        SBox(club, null, "LobbyHeader", new(3.75f, .12f, .12f), new(0, 2.40f, faceZ), timber);
        SBox(club, null, "LobbyTransom", new(3.65f, .50f, .018f), new(0, 2.71f, faceZ), SquareGlass, shadow: false);
        SBox(club, null, "LobbyTransomTop", new(3.75f, .075f, .10f), new(0, 2.98f, faceZ), timber);
        foreach (var x in new[] { -sideX, -.60f, .60f, sideX })
            SBox(club, null, "LobbyMullion", new(.05f, .51f, .05f), new(x, 2.71f, faceZ), timber, shadow: false);
        SBox(club, null, "EntryMat", new(2.07f, .012f, .91f), new(0, .009f, 5.13f),
            Mat(VillageSeason.Winter ? "645e51" : VillageSeason.Autumn ? "654938" : "61705c", "fabric"), shadow: false);

        // Clerks enter behind the open end. Guests can walk past either
        // open side door without clipping the counter or the archive table.
        SBox(club, body, "CloakCounter", new(.42f, .99f, 1.84f), new(-5.57f, .495f, 3.46f), timber);
        SBox(club, body, "CloakCap", new(.54f, .05f, 1.90f), new(-5.57f, 1.015f, 3.46f),
            RuralPropMaterials.Surface("laminate"));
        SLabel(club, "ГАРДЕРОБ · ЧИК", new(-6.31f, 2.31f, ClubPlan.FoyerFace + .03f), 0, 30, new Color(.25f,.2f,.15f));
        RuralPropGeometry.Tube(club, "CoatRack", new(-7.23f, 1.87f, 2.57f), new(-7.23f, 1.87f, 5.13f), .022f, brass);
        foreach (var z in new[] { 2.62f, 5.1f })
            RuralPropGeometry.Tube(club, "CoatRackSupport", new(-7.23f, 0, z), new(-7.23f, 1.88f, z), .025f, timber);
        // Fewer, shorter jackets in summer leave the hooks in view.
        var coats = VillageSeason.Winter ? 7 : VillageSeason.Autumn ? 5 : VillageSeason.Cozy ? 3 : 1;
        var length = VillageSeason.Winter ? 1.07f : VillageSeason.Autumn ? .94f : .69f;
        var tags = new List<Transform3D>();
        for (var i = 0; i < 9; i++)
        {
            var z = 2.74f + i * .27f;
            RuralPropGeometry.Tube(club, "CoatHook", new(-7.23f, 1.87f, z), new(-7.23f, 1.74f, z), .009f, brass, 8);
            if (i < coats)
            {
                var cloth = RuralPropMaterials.Surface("cloth", (i % 3) switch { 0 => "525d5f", 1 => "846342", _ => "6d3834" });
                var hem = 1.74f - length + .04f * (i % 3);
                RuralPropGeometry.Block(club, "Overcoat", new(.398f, 1.74f - hem, .156f), new(-7.23f, (1.74f + hem) / 2, z), cloth, .052f);
                RuralPropGeometry.Tube(club, "Sleeve", new(-7.06f, 1.65f, z), new(-6.97f, 1.11f, z), .067f, cloth, 10);
            }
            tags.Add(new(Basis.Identity, new(-5.51f, 1.045f, 2.72f + i * .085f)));
        }
        ClubInstances(club, "CloakTokens", new CylinderMesh { TopRadius = .029f, BottomRadius = .029f,
            Height = .009f, RadialSegments = 12, Rings = 1 }, tags, brass);

        // Glazed ticket hatch over a solid low cashier's desk. The adjacent
        // record player shares the cabinet, with the stylus facing the aisle.
        SBox(club, body, "TicketBooth", new(2.28f, .89f, .58f), new(6.26f, .445f, 3.46f), timber);
        SBox(club, body, "TicketSill", new(2.36f, .05f, .64f), new(6.26f, .915f, 3.46f),
            RuralPropMaterials.Surface("laminate"));
        foreach (var x in new[] { 5.96f, 7.34f })
            SBox(club, null, "TicketJamb", new(.065f, 1.27f, .075f), new(x, 1.575f, 3.64f), timber);
        SBox(club, null, "TicketLintel", new(1.46f, .09f, .09f), new(6.65f, 2.21f, 3.64f), timber);
        SBox(club, null, "TicketGlass", new(1.32f, .86f, .016f), new(6.65f, 1.735f, 3.64f), SquareGlass, shadow: false);
        SLabel(club, "КАССА", new(6.65f, 2.21f, 3.71f), 0, 28, new Color(.25f,.2f,.15f));
        BuildClubPlayer(club, new(5.52f, .94f, 3.49f));
        var photo = new Vector3(-2.31f, 1.71f, ClubPlan.FoyerFace + .033f);
        SPicture(club, "SabantuyPhoto", photo, 0, new(1.4f, .93f), "res://assets/images/council-sabantuy-2005.png", "8d8672", "Сабантуй");
        SPicture(club, "ConcertBill", new(2.31f, 1.72f, photo.Z), 0, new(1.2f, .6f), null, "d9b44a", null);
        RuralPropGeometry.Block(club, "FoyerFriezeBacking", new(14.6f, .22f, .025f),
            new(0, 2.98f, ClubPlan.FoyerFace + .013f), timber, .003f);
        var border = CivicSurfaceLibrary.Face("craft_details_v1_atlas.png", 2, 4, 0);
        for (var i = 0; i < 8; i++)
            CivicSurfaceLibrary.Paper(club, "TulipFrieze" + i, new(1.825f, .20f),
                new(-6.3875f + i * 1.825f, 2.98f, ClubPlan.FoyerFace + .028f), border, 0);
        var bench = RuralPropModels.Bench(club, "FoyerBench", new(2.93f, 0, 4.97f), 180, 1.59f);
        RuralPropGeometry.AttachMemberContacts(bench, body);
        BatchSquareFurniture(bench, "club-bench:1.59");
        SDesk(club, body, "ArchivePhotoTable", new(-2.78f, 0, 4.94f), 180, 1.3f, .65f);
        var archivePhotoTable = club.GetNode<Node3D>("ArchivePhotoTable");
        var archiveLaminateTop = archivePhotoTable.GetNode<MeshInstance3D>("LaminatedTop");
        if (archiveLaminateTop.MaterialOverride is not StandardMaterial3D sourceLaminate)
            throw new InvalidOperationException("ArchivePhotoTable laminated top has no StandardMaterial3D source finish.");
        var archiveLaminate = (StandardMaterial3D)sourceLaminate.Duplicate();
        archiveLaminate.ResourceName = "M13_ArchivePhotoTable_Laminate_0_75m";
        archiveLaminate.Uv1Scale = new(1f / .75f, 1f / .75f, 1f);
        archiveLaminate.SetMeta("surfaceTileMetres", .75f);
        archiveLaminateTop.MaterialOverride = archiveLaminate;
        archiveLaminateTop.SetMeta("materialRole", "M13 furniture laminate; 0.75 m repeat on archive photo table only");
        SBox(club, null, "ArchiveScanner", new(.45f, .10f, .32f), new(-2.67f, .79f, 4.94f), Mat("c4c4bd", "plastic_abs"), shadow: false);
        var envelope=CivicSurfaceLibrary.Paper(club,"ArchiveEnvelope",new(.34f,.085f),new(-3.19f,.743f,4.94f),CivicSurfaceLibrary.Face("craft_details_v1_atlas.png",2,4,4),.002f);
        envelope.RotationDegrees=new(-90,0,0);
        SquareLook(club, "ClubSabantuyBoard", "Осмотреть фотографию", photo + Vector3.Back * .05f, new(1.7f, 1.2f, .3f),
            "Тот же Сабантуй, что и в альбоме сельсовета: люди у сцены, шест, дети в первом ряду. Кадр сняли с этого самого места.");
    }

    private void BuildClubHall(Node3D club, StaticBody3D body, float h, float deck, float stageZ, List<VisualInstance3D> lamps)
    {
        var wood = Mat("7d6548", "wood_furniture");
        var red = RuralPropMaterials.Surface("velvet", "f2a79a");   // deeper, warmer burgundy velvet
        var stage = SBody(club, "StageBody");
        stage.SetMeta("footstepSurface","herringbone_parquet");
        var depth = ClubPlan.HalfZ + stageZ;
        var centre = (stageZ - ClubPlan.HalfZ) / 2;
        SBox(club, stage, "StageDeck", new(2 * ClubPlan.HallHalf, deck, depth), new(0, deck / 2, centre), wood);
        CivicSurfaceLibrary.Floor(club, "StageParquet", new(2 * ClubPlan.HallHalf, depth), new(0, deck + .002f, centre));
        var fascia = Mat("5d3a2f", "wood_furniture");
        SBox(club, null, "StageFront", new(9.5f, .49f, .035f), new(0, .30f, stageZ + .018f), fascia, shadow: false);
        var panels = new List<Transform3D>();
        for (var i = 0; i < 10; i++)
            panels.Add(new(Basis.Identity, new((i - 4.5f) * .93f, .30f, stageZ + .042f)));
        ClubInstances(club, "ApronPanels", RuralPropGeometry.ChamferBox(new(.864f, .37f, .016f), .006f),
            panels, RuralPropMaterials.Surface("wood", "9d7450"));
        // Proscenium with ornament, curtains, backdrop.
        SBox(club, null, "ProsceniumBeam", new(9.5f, .48f, .28f), new(0, h - .36f, stageZ - .1f), Mat("efe3c8", "plaster"));
        for(var i=0;i<4;i++)
            CivicSurfaceLibrary.Paper(club,"PortalFolkOrnament"+i,new(2.375f,.30f),new(-3.5625f+i*2.375f,h-.36f,stageZ+.085f),CivicSurfaceLibrary.Face("craft_details_v1_atlas.png",2,4,0),0);
        foreach (var s in new[] { -1f, 1f })
        {
            SCurtain(club, "PleatedStageCurtain" + s, new(s * 3.95f, deck + 1.45f, stageZ - .35f), 1.5f, 2.8f, red);
            SBox(club, null, "CurtainRail" + s, new(1.65f, .045f, .045f),
                new(s * 3.95f, deck + 2.91f, stageZ - .35f), Mat("494a47", "metal"), shadow: false);
        }
        // Pleated valance closes the top of the opening; a gilt fringe line finishes its hem.
        SCurtain(club, "StageValance", new(0, h - .87f, stageZ - .12f), 8.8f, .36f, red);
        SBox(club, null, "StageValanceFringe", new(8.8f, .03f, .03f), new(0, h - 1.06f, stageZ - .06f), Mat("c4a46a", "wood_painted_trim"), shadow: false);
        // Red aisle runner between the two seat blocks.
        SBox(club, null, "ClubAisleRunner", new(.88f, .012f, 3.06f), new(0, .009f, .64f), Mat("7a2a2c", "fabric"), shadow: false);
        CivicSurfaceLibrary.HangingTextile(club,"HandpaintedStageBackdrop",new(9.3f,2.325f),new(0,deck+1.7f,-5.50f),CivicSurfaceLibrary.Face("craft_details_v1_atlas.png",2,4,1,.97f));
        SLabel(club, "САБАНТУЙ", new(0, deck + 2.55f, -5.45f), 0, 90, new Color(.7f, .15f, .1f));
        SPicture(club, "StageTukay", new(0, 3.68f, stageZ + .12f), 0, new(.48f, .63f), null, "6b5a4a", null);
        // Flags on stage right and left.
        foreach (var (x, c1, c2, c3) in new[] { (-4.2f, "2e8b3d", "ffffff", "c8322b"), (4.2f, "ffffff", "2a4fa8", "c8322b") })
        {
            SBox(club, null, "FlagPole", new(.04f, 2.8f, .04f), new(x, deck + 1.4f, -5.3f), Mat("8a8a86", "metal"), shadow: false);
            foreach (var (i, c) in new[] { c1, c2, c3 }.Select((c, i) => (i, c)))
                SBox(club, null, "FlagBand" + i, new(.9f, .2f, .02f), new(x + (x < 0 ? .45f : -.45f), deck + 2.55f - i * .2f, -5.3f), Mat(c, "cloth"), shadow: false);
        }
        BuildClubStageEquipment(club, stage);
        BuildClubSeats(club, body);
        BuildClubLighting(club, lamps);
        foreach (var x in new[] { -6.0f, -2.8f, 2.8f, 6.0f })
        {
            var radiator = RuralPropModels.Radiator(club, "Radiator" + x, new(x, .13f, 5.45f), 1.1f, 180);
            BatchSquareFurniture(radiator, "club-radiator:1.10");
        }

        // Actual timber uprights support the low stage portal and its maker plaque.
        foreach (var sideSign in new[] { -1f, 1f })
            SBox(club, stage, "ProsceniumPost" + sideSign, new(.26f,h-deck,.24f),
                new(sideSign*4.55f,(h+deck)*.5f,stageZ-.1f),wood);
        // P2 / VIS-054/101: the portal is joinery, not two posts under a beam. Each post
        // stands on a base and carries a capital; a stepped architrave frames the
        // opening; a thin gilt bead runs under the beam; the deck edge has a nosing.
        var cream = Mat("efe3c8", "plaster");
        var gilt = Mat("c4a46a", "wood_painted_trim");
        var beamBottom = h - .6f;
        foreach (var sideSign in new[] { -1f, 1f })
        {
            var x = sideSign * 4.55f;
            SBox(club, null, "ProsceniumBase" + sideSign, new(.36f, .22f, .34f), new(x, deck + .11f, stageZ - .1f), wood);
            SBox(club, null, "ProsceniumCapital" + sideSign, new(.36f, .14f, .34f), new(x, beamBottom - .07f, stageZ - .1f), cream);
            SBox(club, null, "ProsceniumArchitraveSide" + sideSign, new(.07f, beamBottom - deck - .14f, .30f),
                new(sideSign * 4.385f, (beamBottom + deck) * .5f, stageZ - .1f), cream, shadow: false);
        }
        SBox(club, null, "ProsceniumArchitraveHead", new(8.84f, .07f, .30f), new(0, beamBottom - .035f, stageZ - .1f), cream, shadow: false);
        SBox(club, null, "ProsceniumGiltBead", new(9.5f, .025f, .03f), new(0, beamBottom + .0125f, stageZ + .055f), gilt, shadow: false);
        SBox(club, null, "StageNosing", new(9.6f, .05f, .09f), new(0, deck - .025f, stageZ + .045f), Mat("5d3a2f", "wood_furniture"), shadow: false);
        // Stage inscriptions are generated visual carriers with exact existing inspection semantics.
        CivicSurfaceLibrary.FramedFace(club,"StageMakerPlaque",new(-4.55f,deck+.9f,stageZ+.05f),0,new(.58f,.27f),CivicSurfaceLibrary.Face("notices_v2_atlas.png",2,4,5));
        // Stage inspections.
        SquareLook(club, "ClubStagePlaque", "Прочитать табличку", new(-4.55f, deck + .9f, stageZ + .1f), new(.6f, .4f, .4f),
            "На портале табличка мастера: «Сцену собрал Габдулла Сабиров». Доски пригнаны плотно, а у края уже заметен ремонт.");
        SquareLook(club, "ClubStageBoard", "Постучать по половице", new(0f, deck, -3.3f), new(1.6f, .3f, 1.6f),
            "Под ногой половица отзывается гулко. Под сценой пусто — и пусто слишком глубоко для подпола.", "hollow_board");
    }

    private static void ClubInstances(Node3D owner, string name, Mesh mesh, List<Transform3D> poses, Material finish)
    {
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = mesh, InstanceCount = poses.Count };
        var origin = poses[0].Origin;
        for (var i = 0; i < poses.Count; i++)
            multi.SetInstanceTransform(i, new(poses[i].Basis, poses[i].Origin - origin));
        owner.AddChild(new MultiMeshInstance3D
        {
            Name = name, Position = origin, Multimesh = multi, MaterialOverride = finish,
            VisibilityRangeEnd = 38f, VisibilityRangeEndMargin = 4f
        });
    }

    private static void BuildClubSeats(Node3D club, StaticBody3D body)
    {
        // Leave the central and side doors on the axes of real aisles.
        // Each seven-post bank supports six chairs; neighbouring armrests
        // share one mounting rather than drawing two overlapping steel frames.
        const int seats = 6, rows = 4;
        const float spacing = .49f, pitch = .82f, inner = .675f;
        const float width = seats * spacing + .055f;
        var pads = new List<Transform3D>();
        var backs = new List<Transform3D>();
        var arms = new List<Transform3D>();
        var feet = new List<Transform3D>();
        var uprights = new List<Transform3D>();
        var shape = new BoxShape3D { Size = new(width, .97f, .49f) };
        for (var row = 0; row < rows; row++)
        foreach (var sign in new[] { -1f, 1f })
        {
            var z = ClubPlan.HallFace - .43f - row * pitch;
            for (var i = 0; i <= seats; i++)
            {
                var post = sign * (inner + i * spacing);
                arms.Add(new(Basis.Identity, new(post, .625f, z)));
                feet.Add(new(Basis.Identity, new(post, .316f, z + .036f)));
                uprights.Add(new(new Basis(Vector3.Right, Mathf.DegToRad(7)), new(post, .66f, z + .18f)));
                if (i == seats) continue;
                var x = post + sign * spacing / 2;
                pads.Add(new(new Basis(Vector3.Right, -Mathf.Pi / 2), new(x, .43f, z)));
                backs.Add(new(new Basis(Vector3.Right, Mathf.DegToRad(7)), new(x, .74f, z + .20f)));
            }
            body.AddChild(new CollisionShape3D { Name = $"SeatRow{row}_{sign}", Shape = shape,
                Position = new(sign * (inner + seats * spacing / 2), .485f, z + .03f) });
        }
        var cloth = RuralPropMaterials.Surface("upholstery");
        var steel = RuralPropMaterials.Surface("steel", "5e625e");
        ClubInstances(club, "HallSeatPads", RuralPropGeometry.BowedPanel(.43f, .40f, .075f, .045f, .018f), pads, cloth);
        ClubInstances(club, "HallBackPads", RuralPropGeometry.BowedPanel(.43f, .45f, .065f, .055f, .028f), backs, cloth);
        ClubInstances(club, "HallWoodArmrests", RuralPropGeometry.BevelBox(new(.055f, .045f, .42f), .012f), arms, RuralPropMaterials.Surface("wood"));
        ClubInstances(club, "HallSteelSupports", RuralPropGeometry.ChamferBox(new(.035f, .63f, .035f), .004f), feet, steel);
        ClubInstances(club, "HallBackStandards", RuralPropGeometry.ChamferBox(new(.035f, .49f, .035f), .004f), uprights, steel);
        club.SetMeta("hallSeats", pads.Count);
    }

    private static void BuildClubLighting(Node3D club, List<VisualInstance3D> lamps)
    {
        // The two hall pendants keep the shared quality-dependent shadows.
        // Auxiliary lights are isolated by room even on the lowest preset.
        // Only the luminous underside of each fixture follows the switch.
        var metal = RuralPropMaterials.Surface("brass");
        var milk = RuralPropMaterials.Surface("plastic", "efe5cd");
        var lit = new StandardMaterial3D { AlbedoColor = new Color("f6e8cd"), Roughness = .62f,
            EmissionEnabled = true, Emission = new Color("ffcf9a"), EmissionEnergyMultiplier = .78f };
        var shade = RuralPropGeometry.Lathe("dk-opal-shade",
            [new(0, -.12f), new(.26f, -.12f), new(.29f, -.08f), new(.27f, .08f), new(.22f, .12f), new(0, .12f)], 24);
        var rim = new TorusMesh { InnerRadius = .275f, OuterRadius = .29f, Rings = 24, RingSegments = 8 };
        var lens = new CylinderMesh { TopRadius = .25f, BottomRadius = .25f, Height = .006f, RadialSegments = 24, Rings = 1 };
        void Light(Vector3 at, float energy, float reach, float ceiling)
        {
            var lamp = AddSquareLight(club, at, energy, reach, VillageSeason.Cozy ? "ffcb8f" : "ffdcad");
            lamp.LightCullMask = ClubPlan.Receiver(at);
            if (lamp.LightCullMask != ClubPlan.HallLight || at.Z < ClubPlan.Stage)
            {
                lamp.RemoveFromGroup(GraphicsQuality.SoftShadowLampGroup);
                lamp.ShadowEnabled = false;
            }
            lamp.DistanceFadeEnabled = true;
            lamp.DistanceFadeBegin = 26f;
            lamp.DistanceFadeLength = 9f;
            lamps.Add(lamp);
            RuralPropGeometry.Tube(club, "LampStem", new(at.X, ceiling - .08f, at.Z), at + Vector3.Up * .15f, .014f, metal, 10);
            RuralPropGeometry.Part(club, "HallDrumShade", shade, at, milk).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            RuralPropGeometry.Part(club, "Chandelier", rim, at + Vector3.Down * .07f, metal).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            var glow = RuralPropGeometry.Part(club, "DiffuserLight", lens, at + Vector3.Down * .121f, lit);
            glow.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            lamps.Add(glow);
        }
        foreach (var sign in new[] { -1f, 1f })
        {
            Light(new(sign * 2.22f, 3.53f, .14f), 1.28f, 4.25f, ClubPlan.Height);
            Light(new(sign * 3.68f, 2.93f, 4.03f), 1.08f, 4.52f, ClubPlan.SideCeiling);
            Light(new(sign * ClubPlan.StairX, 2.98f, -1.42f), .89f, 4.55f, ClubPlan.SideCeiling);
        }
        Light(new(0, 3.73f, -3.88f), 1.22f, 4.65f, ClubPlan.Height);
    }

    private static void BuildClubStageEquipment(Node3D club, StaticBody3D stage)
    {
        const float deck = ClubPlan.Deck;
        var steel = RuralPropMaterials.Surface("steel", "343739");
        var wood = RuralPropMaterials.Surface("wood", "4b3730");
        var ivory = RuralPropMaterials.Surface("plastic", "e7d9bb");
        var brass = RuralPropMaterials.Surface("brass");
        SBox(club, stage, "UprightPiano", new(1.46f, 1.2f, .47f), new(3.06f, deck + .60f, -4.87f), wood);
        SBox(club, stage, "PianoShelf", new(1.44f, .07f, .27f), new(3.06f, deck + .706f, -4.51f), wood);
        SBox(club, null, "PianoLid", new(1.52f, .047f, .54f), new(3.06f, deck + 1.215f, -4.85f), wood);
        var keys = new List<Transform3D>();
        var sharps = new List<Transform3D>();
        for (var i = 0; i < 52; i++)
        {
            var x = 3.06f + (i - 25.5f) * .024f;
            keys.Add(new(Basis.Identity, new(x, deck + .755f, -4.47f)));
            if (i < 51 && i % 7 is not (1 or 4))
                sharps.Add(new(Basis.Identity, new(x + .012f, deck + .78f, -4.51f)));
        }
        ClubInstances(club, "PianoKeys", RuralPropGeometry.Box(new(.0225f, .026f, .17f)), keys, ivory);
        ClubInstances(club, "PianoSharps", RuralPropGeometry.Box(new(.013f, .034f, .095f)), sharps, steel);
        foreach (var x in new[] { 2.99f, 3.06f, 3.13f })
            RuralPropGeometry.Block(club, "PianoPedal", new(.035f, .02f, .14f), new(x, deck + .075f, -4.57f), brass, .007f);
        var foot = new Vector3(-1.16f, deck, -3.04f);
        var head = foot + Vector3.Up * 1.36f;
        RuralPropGeometry.Part(club, "MicBase", RuralPropGeometry.Lathe("dk-mic-base",
            [new(0,0), new(.152f,0), new(.155f,.02f), new(.067f,.038f), new(0,.039f)], 20), foot, steel);
        RuralPropGeometry.Tube(club, "MicStand", foot, head, .012f, steel, 10);
        RuralPropGeometry.Tube(club, "Microphone", head + new Vector3(0,.035f,-.11f), head + new Vector3(0,-.013f,.04f), .024f, steel, 12);
        RuralPropGeometry.Part(club, "MicGrille", new SphereMesh { Radius = .036f, Height = .077f, RadialSegments = 12, Rings = 6 },
            head + new Vector3(0,.04f,-.12f), RuralPropMaterials.Surface("metal"));
        foreach (var sign in new[] { -1f, 1f })
        {
            var centre = new Vector3(sign * 3.87f, ClubPlan.SpeakerHeight, ClubPlan.SpeakerZ);
            SBox(club, null, "SpeakerMount", new(.055f, .43f, .12f), centre + new Vector3(0,.245f,-.095f), steel);
            SBox(club, null, "Speaker", new(.47f, .62f, .24f), centre, steel);
            SBox(club, null, "SpeakerCloth", new(.423f, .572f, .019f), centre + Vector3.Back * .123f,
                RuralPropMaterials.Surface("cloth", "393c3a"), shadow: false);
        }
    }

    private void BuildClubWings(Node3D club, StaticBody3D body)
    {
        const float deck = ClubPlan.Deck;
        var dark = RuralPropMaterials.Surface("steel", "343739");
        var wood = RuralPropMaterials.Surface("wood");
        var brass = RuralPropMaterials.Surface("brass");
        // West room. Standing figures look towards the entrance, keeping
        // the route from the door to the stair free along x = -6.18.
        for (var i = 0; i < 2; i++)
        {
            var z = .57f + i * .99f;
            var mannequin = new Node3D { Name = "Mannequin" + i, Position = new(-7.16f, 0, z), RotationDegrees = new(0, 90, 0) };
            club.AddChild(mannequin);
            body.AddChild(new CollisionShape3D { Name = "MannequinShape" + i, Position = new(-7.16f, .9f, z),
                Shape = new CylinderShape3D { Radius = .295f, Height = 1.8f } });
            var dress = RuralPropMaterials.Surface("cloth", i == 0 ? "4f7962" : "9f4b47");
            RuralPropGeometry.Part(mannequin, "Stand", RuralPropGeometry.Lathe("dk-form-base",
                [new(0,0), new(.21f,0), new(.21f,.04f), new(.04f,.072f), new(.04f,.28f), new(0,.28f)], 16), Vector3.Zero, dark);
            RuralPropGeometry.Part(mannequin, "Dress", RuralPropGeometry.Lathe("dk-dress-form",
                [new(0,.20f), new(.31f,.20f), new(.27f,.43f), new(.18f,.89f), new(.13f,1.08f),
                    new(.177f,1.34f), new(.185f,1.46f), new(.10f,1.54f), new(0,1.55f)], 20),
                Vector3.Zero, dress).Scale = new(1,1,.75f);
            RuralPropGeometry.Part(mannequin, "Head", new SphereMesh { Radius = .111f, Height = .258f, RadialSegments = 16, Rings = 8 },
                new(0, 1.658f, 0), RuralPropMaterials.Surface("plywood"));
            RuralPropGeometry.Part(mannequin, "Kalfak", RuralPropGeometry.Lathe("dk-cap",
                [new(0,0), new(.11f,0), new(.103f,.07f), new(.082f,.16f), new(0,.166f)], 16),
                new(0,1.72f,0), RuralPropMaterials.Surface("velvet", "c88e7c"));
            if (i != 0) continue;
            CivicSurfaceLibrary.Paper(mannequin, "CostumeTag", new(.18f,.085f), new(0,1.34f,.14f),
                CivicSurfaceLibrary.Face("costume_tag_v1_basecolor.png"), .003f);
            SquareLook(club, "ClubMannequinTag", "Прочитать бирку", mannequin.Position + new Vector3(.255f, 1.34f, 0),
                new(.30f,.44f,.53f), "К платью пришита бирка: «Наҗия апа — не трогать, ещё дошью». Иголка воткнута в подол.");
        }
        // East room. The instrument sits on its chair, facing the hall.
        var chairAt = new Vector3(7.13f, 0, 1.35f);
        var chair = RuralPropModels.Chair(club, "AccordionChair", chairAt, -90);
        RuralPropGeometry.AttachMemberContacts(chair, body);
        BatchSquareFurniture(chair, "chair");
        var box = new Node3D { Name = "Accordion", Position = chairAt + Vector3.Up * .48f, RotationDegrees = new(0,-90,0) };
        club.AddChild(box);
        var ribs = new List<Transform3D>();
        for (var i = 0; i < 11; i++) ribs.Add(new(Basis.Identity, new((i - 5) * .023f, .15f, 0)));
        SBox(box, null, "Bellows", new(.255f,.26f,.164f), new(0,.15f,0), RuralPropMaterials.Surface("cloth", "834631"));
        ClubInstances(box, "AccordionBellows", RuralPropGeometry.ChamferBox(new(.008f,.273f,.187f),.002f), ribs, dark);
        foreach (var x in new[] { -.177f, .177f })
            RuralPropGeometry.Block(box, "End", new(.11f, .30f, .22f), new(x, .15f, 0), wood, .012f);
        var buttons = new List<Transform3D>();
        for (var i = 0; i < 8; i++)
        foreach (var x in new[] { -.19f, -.159f, .17f })
            buttons.Add(new(new Basis(Vector3.Right, Mathf.Pi / 2), new(x, .04f + .031f * i, .113f)));
        ClubInstances(box, "AccordionButtons", new CylinderMesh { TopRadius = .009f, BottomRadius = .009f,
            Height = .012f, RadialSegments = 8, Rings = 1 }, buttons, RuralPropMaterials.Surface("plastic", "f7e9c2"));
        SquareLook(club, "ClubAccordion", "Осмотреть гармонь", box.Position + new Vector3(-.14f, .15f, 0),
            new(.38f, .47f, .54f), "Гармонь лежит на стуле. Мех тёплый — на нём недавно играли. Значит, сюда ещё кто-то заходит.");
        SLabel(club, "КОСТЮМЕРНАЯ", new(-ClubPlan.HallHalf + .03f, 2.63f, 1.32f), 90, 24, new Color(.25f,.2f,.15f));
        SLabel(club, "ИНСТРУМЕНТЫ", new(ClubPlan.HallHalf - .03f, 2.63f, 1.32f), -90, 24, new Color(.25f,.2f,.15f));

        // Above the stairs, both landings retain the full width of the
        // stage door. The worktops run against the rear wall, under the glass.
        SDesk(club, body, "SewingTable", new(-6.48f, deck, -5.17f), 0, 1.66f, .62f);
        var machine = new Node3D { Name = "SewingMachine", Position = new(-6.29f, deck + .74f, -5.14f) };
        club.AddChild(machine);
        RuralPropGeometry.Block(machine, "Bed", new(.47f,.036f,.205f), new(0,.018f,0), dark);
        RuralPropGeometry.Block(machine, "Pillar", new(.095f,.226f,.117f), new(.137f,.137f,0), dark,.027f);
        RuralPropGeometry.Block(machine, "Arm", new(.361f,.074f,.082f), new(-.027f,.249f,0), dark,.022f);
        RuralPropGeometry.Block(machine, "Face", new(.071f,.151f,.088f), new(-.18f,.19f,0), dark,.016f);
        RuralPropGeometry.Tube(machine, "Needle", new(-.18f,.115f,0), new(-.18f,.043f,0), .003f, brass, 8);
        RuralPropGeometry.Part(machine, "Handwheel", new TorusMesh { InnerRadius = .062f, OuterRadius = .082f, Rings = 18, RingSegments = 8 },
            new(.203f,.225f,0), dark, new(0,0,90));
        RuralPropGeometry.Tube(machine, "Axle", new(.14f,.225f,0), new(.206f,.225f,0), .014f, brass);
        RuralPropGeometry.Tube(machine, "HandwheelSpoke", new(.203f,.154f,0), new(.203f,.296f,0), .009f, dark);
        BatchSquareFurniture(machine, "dk-sewing-machine");
        SBox(club, body, "TowelPrizes", new(.46f,.10f,.35f), new(-6.91f, deck + .79f, -5.17f),
            RuralPropMaterials.Surface("cloth", "e8e2d0"));
        SDesk(club, body, "PropTrestle", new(6.43f, deck, -5.17f), 0, 1.64f, .62f);
        SBox(club, body, "InstrumentCases", new(1.34f,.14f,.37f), new(6.43f, deck + .81f, -5.14f), wood);
        SBox(club, null, "KubyzCase", new(.54f,.06f,.25f), new(6.08f, deck + .91f, -5.14f), dark);
        foreach (var x in new[] { 6.03f, 6.83f })
            RuralPropGeometry.Block(club, "CaseLatch", new(.051f,.059f,.018f), new(x, deck + .81f, -4.95f), brass, .003f);
        RuralPropGeometry.Tube(club, "MusicStand", new(7.23f,0,-.8f), new(7.23f,1.04f,-.8f), .015f, dark, 12);
        SBox(club, null, "MusicRest", new(.46f,.32f,.027f), new(7.23f,1.13f,-.8f), dark, new(-21, -90, 0));
        foreach (var z in new[] { -.63f, -.97f })
            RuralPropGeometry.Tube(club, "StandFoot", new(7.23f,.23f,-.8f), new(7.39f,0,z), .014f, dark, 10);
        RuralPropGeometry.Tube(club, "StandFoot", new(7.23f,.23f,-.8f), new(7.02f,0,-.8f), .014f, dark, 10);
    }

    private void BuildClubPlayer(Node3D club, Vector3 surface)
    {
        var player = new Node3D { Name = "ClubTurntable", Position = surface };
        club.AddChild(player);
        var timber = RuralPropMaterials.Surface("wood");
        var dark = RuralPropMaterials.Surface("plastic", "292832");
        var steel = RuralPropMaterials.Surface("metal");
        RuralPropGeometry.Block(player, "Plinth", new(.545f,.115f,.408f), new(0,.0575f,0), timber,.014f);
        RuralPropGeometry.Block(player, "Lid", new(.544f,.33f,.027f), new(0,.276f,-.203f), timber, .009f, new(-7,0,0));
        RuralPropGeometry.Block(player, "ClothSpeaker", new(.36f,.063f,.008f), new(-.039f,.059f,.205f),
            RuralPropMaterials.Surface("cloth", "816344"),.003f);
        var record = new Node3D { Name = "Record", Position = new(-.05f,.117f,0) };
        player.AddChild(record);
        RuralPropGeometry.Part(record, "Vinyl", RuralPropGeometry.Lathe("dk-record",
            [new(0,0),new(.149f,0),new(.15f,.004f),new(.15f,.009f),new(0,.009f)], 36), Vector3.Zero, dark);
        RuralPropGeometry.Tube(record, "PaperLabel", new(0,.009f,0), new(0,.010f,0), .047f,
            RuralPropMaterials.Surface("plastic", "965345"), 24);
        RuralPropGeometry.Block(record, "LabelStripe", new(.04f,.001f,.004f), new(0,.011f,.027f), steel, .0001f);
        RuralPropGeometry.Tube(record, "Spindle", Vector3.Zero, new(0,.022f,0), .003f, steel, 8);
        RuralPropGeometry.Tube(player, "ArmPost", new(.181f,.112f,-.116f), new(.181f,.159f,-.116f), .017f, steel, 12);
        var arm = new Node3D { Name = "Tonearm", Position = new(.181f,.159f,-.116f) };
        player.AddChild(arm);
        RuralPropGeometry.Tube(arm, "Arm", Vector3.Zero, new(-.144f,0,.178f), .006f, steel, 10);
        RuralPropGeometry.Block(arm, "Stylus", new(.026f,.031f,.034f), new(-.144f,-.016f,.178f), dark,.003f);
        var target = FacilityTarget("ClubRecordPlayer", "urman.chapter1:local/square/ClubRecordPlayer",
            "Поднять иглу", club, surface + new Vector3(0,.19f,.14f), new(.61f,.41f,.42f));
        target.PresentationRepeatAvailable = () => FacilityExteriorActive;
        target.PresentationRepeat = () =>
        {
            if (_gramophone is not { AnchorFound: true } gramophone) return;
            gramophone.ToggleNeedle();
            target.Prompt = gramophone.NeedleRaised ? "Опустить иглу" : "Поднять иглу";
            UiFoley.PlayWorld(this, target.GlobalPosition, "ui_click");
        };
    }

    // Street leaves swing out. The inner pairs swing away from the backs
    // of the seats and leave a continuous cross aisle before the glass lobby.
    private void BuildClubDoorSet(Node3D club, Node3D frontWall, Node3D foyerWall, List<VisualInstance3D> lamps)
    {
        SquareInteriorDoor(frontWall, "SquareClubEntranceL", "square/club/entrance-l", 0, 2.0f, 2.45f, .35f, 1, -1, .90f);
        SquareInteriorDoor(frontWall, "SquareClubEntranceR", "square/club/entrance-r", 0, 2.0f, 2.45f, .35f, 1, 1, .90f);
        SquareInteriorDoor(foyerWall, "SquareClubHallL", "square/club/hall-door-l", 0, ClubPlan.HouseDoor, 2.67f, ClubPlan.Partition, -1, -1, 1.00f);
        SquareInteriorDoor(foyerWall, "SquareClubHallR", "square/club/hall-door-r", 0, ClubPlan.HouseDoor, 2.67f, ClubPlan.Partition, -1, 1, 1.00f);
        SquareInteriorDoor(foyerWall, "SquareClubFoyerL", "square/club/foyer-door-l", -ClubPlan.SideDoor, ClubPlan.SideWidth, 2.24f, ClubPlan.Partition, -1, -1);
        SquareInteriorDoor(foyerWall, "SquareClubFoyerR", "square/club/foyer-door-r", ClubPlan.SideDoor, ClubPlan.SideWidth, 2.24f, ClubPlan.Partition, -1, 1);
        SquareLightSwitch(club, "SquareClubLightSwitch", "club-light", new(1.45f, 1.42f, 5.6375f), lamps);
        InstallClubPiano(club);
        EnsureFacilityTick();
    }

    private void InstallClubPiano(Node3D club)
    {
        // Use the physical key rail, on both the single model and the newer
        // individually keyed cabinet. Keep the areas above its wooden shelf.
        var piano = club.GetNode<Node3D>("UprightPiano");
        var shelf = club.GetNodeOrNull<Node3D>("PianoShelf");
        var centre = shelf != null ? shelf.Position+new Vector3(0,.088f,.061f)
            : piano.Position+new Vector3(0,.22f,.38f);
        string[] prompts = ["Сыграть бас", "Сыграть созвучие", "Сыграть верхние ноты"];
        for (int i=0; i<3; ++i)
        {
            var at = centre+Vector3.Right*((i-1)*.39f);
            var target = FacilityTarget($"ClubPiano{i}", $"urman.chapter1:local/square/club-piano-{i}",
                prompts[i],club,at,new(.383f,.13f,.19f));
            var sound = SquareInstrumentVoice(club,at,i,false);
            target.PresentationRepeatAvailable = () => FacilityExteriorActive;
            target.PresentationRepeat = () => sound.Play();
        }
    }

    // Three handbells and three registers of the upright share a D/A/E
    // voicing. Each is played individually, without an ambient audio loop.
    // The short mono samples are produced once at construction. No work on
    // audio callbacks, no file access and no global bus changes.
    private static AudioStreamPlayer3D SquareInstrumentVoice(Node3D parent, Vector3 at, int key, bool bell)
    {
        const int rate=22050;
        int count=bell ? rate*2 : rate*3/2;
        var pcm=new byte[count*2];
        double root = key switch { 0=>146.8324, 1=>220.0, _=>329.6276 };
        void Partial(double hz, double amplitude, double decay, double delay=0)
        {
            int start=(int)(delay*rate);
            double phase=System.Math.Tau*hz/rate;
            double radius=System.Math.Exp(-decay/rate);
            double a=2*radius*System.Math.Cos(phase), b=radius*radius;
            double x=0, y=-amplitude*System.Math.Sin(phase)/radius;
            for (int j=start; j<count; j++)
            {
                double next=a*x-b*y;
                double fade=System.Math.Min(1.0,System.Math.Min((j-start)/54.0,(count-j)/640.0));
                var bytes=pcm.AsSpan(j*2,2);
                int prior=System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(bytes);
                System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(bytes,
                    (short)System.Math.Clamp(prior+(int)(x*fade*22000),-32767,32767));
                y=x;
                x=next;
            }
        }
        if (bell)
        {
            for(int strike=0;strike<2;strike++)
            {
                double v=strike==0 ? 1 : .59, delay=strike*.214;
                Partial(root*4,.44*v,2.1,delay);
                Partial(root*4.017,.15*v,2.8,delay);
                Partial(root*6.11,.22*v,4.4,delay);
                Partial(root*9.24,.13*v,6.1,delay);
                Partial(root*14.77,.08*v,16,delay);
            }
        }
        else
        {
            Partial(root,.49,2.9);
            Partial(root*1.004,.24,3.8);
            Partial(root*2.002,.25,5.1);
            Partial(root*3.007,.15,9.3);
            Partial(root*6.052,.07,21);
            Partial(root*1.498,.22,4.6,.049);
            Partial(root*3.001,.13,7.8,.049);
        }
        var voice = new AudioStreamPlayer3D
        {
            Name = bell ? "BellTone" : $"PianoTone{key}",
            Position = at, Bus = AudioSettingsService.SfxBus, UnitSize = 2.4f,
            VolumeDb = bell ? -12 : -9, MaxDistance=14,
            Stream = new AudioStreamWav { MixRate=rate, Format=AudioStreamWav.FormatEnum.Format16Bits, Data=pcm }
        };
        parent.AddChild(voice);
        return voice;
    }
}
