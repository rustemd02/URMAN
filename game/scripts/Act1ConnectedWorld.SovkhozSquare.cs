using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // All four frontages face the same ring. The landing, wayfinding and
    // address graph use the same measured entrance as the building itself.
    private static readonly Vector3 SquareRingCentre = new(AgentBAct1Layout.CivicCentre.X, 0, AgentBAct1Layout.CivicCentre.Y);
    // The former central school owns the village's school archive and its
    // existing document IDs. The small school building remains a later annex.
    private Node3D? _squareSchool, _squareClub;
    private FarBankRoad[] _civicApproaches = [];
    private const float CivicCanopyDepth = 1.74f;

    private void BuildSovkhozSquare(Node3D core)
    {
        var square = new Node3D { Name = "SovkhozSquare" };
        square.SetMeta("presentationOwner", nameof(Act1ConnectedWorld));
        square.SetMeta("scope", "central civic square; school/archive and DK enterable; housing continues north and south");
        core.AddChild(square);

        var schoolPlaster = PainterlyMaterialLibrary.ForColor("e2d6b8", "plaster");
        var clubPlaster = PainterlyMaterialLibrary.ForColor("e8dcc4", "plaster");
        var brick = PainterlyMaterialLibrary.ForColor("9a5a45", "stone");
        var trim = PainterlyMaterialLibrary.ForColor("eeeae0", "wood_painted_trim");

        // Small, one-storey village school; rooms are refitted to the smaller shell.
        var school = SquareBuilding(square, "OldSchool", new(-17.5f, 71.5f), SchoolPlan.Width, SchoolPlan.Depth, SchoolPlan.Height, 1, schoolPlaster, roofPitch: 16f, hollow: true);
        _squareSchool = school;
        ShelterInterior(school, SchoolPlan.Width, SchoolPlan.Depth, SchoolPlan.Height, SchoolPlan.Wall);
        var schoolPorch = SquarePorch(school, SchoolPlan.Depth, 3.2f, trim, open: true);
        BuildSchoolInterior(school, schoolPlaster, trim);
        CanopySign(schoolPorch, "КАРА-УРМАН УРТА МӘКТӘБЕ\nКАРА-УРМАНСКАЯ СРЕДНЯЯ ШКОЛА", new(2.1f, .70f));

        // A village club with a modest timber entrance canopy and low hall.
        var club = SquareBuilding(square, "HouseOfCulture", new(-37.5f, 48f), ClubPlan.Width, ClubPlan.Depth, ClubPlan.Height, 1, clubPlaster, roofPitch: 12f, hollow: true);
        _squareClub = club;
        ShelterInterior(club, ClubPlan.Width, ClubPlan.Depth, ClubPlan.Height, ClubPlan.Wall);
        var clubPorch = SquarePorch(club, ClubPlan.Depth, 3.2f, trim, open: true);
        BuildClubInterior(club, clubPlaster, trim);
        CanopySign(clubPorch, "МӘДӘНИЯТ ЙОРТЫ\nДОМ КУЛЬТУРЫ", new(3f, 1.0f));
        SquarePoster(club, new(-4.4f, 1.65f, clubPorch.Front + .07f));

        void ShelterInterior(Node3D owner, float width, float depth, float height, float wall)
        {
            var centre = new Vector3(0, height * .5f, 0);
            SquareWeatherShelter(owner, centre, new(width * .5f - wall, centre.Y, depth * .5f - wall));
            SuppressSquareFoliage(owner, width * .5f, depth * .5f, depth * .5f + .6f);
            ClipSnowInside(owner, centre, new(width * .5f, centre.Y, depth * .5f + .6f));
        }

        // Former sovkhoz office: two storeys, brick, a faded plaque.
        // It can be entered: a double-height hall, four rooms, and somebody's lamp left on.
        var office = SquareBuilding(square, "SovkhozOffice", RelocatedSovkhozOfficeCentre, 14f, 9f, 3.2f, 2, brick, roofPitch: 22f, hollow: true);
        SquareWeatherShelter(office, new(0, 3.2f, 0), new(6.65f, 3.2f, 4.15f));
        var officePorch = SquarePorch(office, 9f, 2.6f, trim, open: true);
        BuildOfficeInterior(office, brick, trim);
        CivicSurfaceLibrary.Sign(office, "«КАРА УРМАН» СОВХОЗЫ\nИДАРӘСЕ · КОНТОРА",
            new(2.9f, 2.2f, officePorch.Front + .08f), 0, new(2.4f, .8f));

        // The closed post office: boarded door and a note about letters.
        var post = SquareBuilding(square, "PostOffice", new(-15.5f, 27f), 9f, 7f, 3.1f, 1, PainterlyMaterialLibrary.ForColor("aebfcf", "wood_painted_blue"), roofPitch: 28f);
        BoardedPostWindows(post, trim);
        var postPorch = SquarePorch(post, 7f, 2.3f, trim, boardedDoor: true);
        CanopySign(postPorch, "ПОЧТА", new(1.8f, .6f));
        var note = CivicSurfaceLibrary.FramedFace(post, "PostClosureNotice",
            new(-1.145f, 1.43f, postPorch.Front + .026f), 0, new(.675f, .54f),
            CivicSurfaceLibrary.Face("postal_closure_v1_basecolor.png"));
        note.SetMeta("readableText", "Почта ябык.\nХатлар — кибеттә,\nРазиләдә.\n\nПочта закрыта.\nПисьма — в магазине,\nу Разили.");

        // The plate hangs on a real wall piece between openings (never over a
        // window); `surface` names that piece so the mount check reads its triangles.
        void Address(CivicEntrance porch, string suffix, string number, string cadastral, float signX, string surface, string role)
        {
            var owner = porch.Owner;
            var sign = owner.ToGlobal(new Vector3(signX, 1.65f, porch.Front + .035f));
            var outward = owner.GlobalBasis.Z.Normalized();
            RegisterAddressedBuilding(new(owner, "act1/square/" + suffix, "BLD-SQUARE-" + suffix,
                "PAR-SQUARE-" + suffix, "ADR-SQUARE-" + suffix, "urman", number,
                cadastral, porch.Landing, sign, outward, role, ApproachPath: [porch.Foot, porch.Landing],
                SignSurfaceName: surface));
        }
        Address(schoolPorch, "SCHOOL", "12", "URM-Q03-P0001", -6.5f, "Pier1Skin", "school");
        Address(clubPorch, "DK", "14", "URM-Q03-P0002", 4.4f, "Pier4Skin", "culture");
        Address(officePorch, "OFFICE", "16", "URM-Q03-P0003", -4.2f, "Pier1Skin", "office");
        Address(postPorch, "POST", "18", "URM-Q03-P0004", -3.7f, "Walls", "post");

        // Continue through the square to the actual foot of each stair. The
        // office follows the lane north of the post, never through its shell.
        Vector2 Foot(CivicEntrance entrance)
        {
            var foot = square.ToLocal(entrance.Foot);
            return new(foot.X, foot.Z);
        }
        FarBankRoad Approach(string id, CivicEntrance entrance)
            => new("walk-plaza-" + id, "urman", [AgentBAct1Layout.CivicCentre, Foot(entrance)], 1.65f);
        _civicApproaches =
        [
            Approach("school", schoolPorch), Approach("club", clubPorch), Approach("post", postPorch),
            new("walk-plaza-office", "urman", [AgentBAct1Layout.PlazaWalkAxis[3], Foot(officePorch)], 1.65f)
        ];

        // Where the bus used to turn: a concrete pavilion by the road.
        BuildBusPavilion(square, new(-4.4f, 20f));
        BuildPlazaPaving(square, _civicApproaches);
        BuildCivicGarden(square);
        AddOpenPartStreets(core, _civicApproaches);
    }

    private void SquareWeatherShelter(Node3D owner, Vector3 centre, Vector3 half)
        => GetNode<AgentBAct1ExteriorLayer>("Act1CoreWorldGreybox/AgentBExteriorWorld")
            .RegisterWeatherShelter(owner, centre, half);

    private Node3D SquareBuilding(Node3D square, string name, Vector2 centre, float width, float depth, float floorHeight,
        int floors, Material walls, float roofPitch, bool hollow = false)
    {
        // Facing the ring: local +Z is the front.
        var toRing = new Vector2(SquareRingCentre.X - centre.X, SquareRingCentre.Z - centre.Y);
        var yaw = Mathf.Atan2(toRing.X, toRing.Y);
        var basis = new Basis(Vector3.Up, yaw);
        // Sit on the real ground (no floating): plinth reaches the lowest corner.
        var low = float.MaxValue; var high = float.MinValue;
        for (var ix = -2; ix <= 2; ix++)
        for (var iz = -2; iz <= 2; iz++)
        {
            var local = new Vector3(width * .5f * ix / 2f, 0, depth * .5f * iz / 2f);
            var world = basis * local + new Vector3(centre.X, 0, centre.Y);
            var ground = AgentBAct1HeightField.CollisionGround(world.X, world.Z);
            low = Mathf.Min(low, ground); high = Mathf.Max(high, ground);
        }
        // Floor clears the highest sampled ground (interiors must never be
        // pierced by terrain); the downhill side gets a taller plinth.
        var floorY = high + .25f;
        var building = new Node3D { Name = name, Position = new Vector3(centre.X, floorY, centre.Y), Basis = basis };
        building.SetMeta("plinthDrop", floorY - low);
        square.AddChild(building);
        var plinthHeight = floorY - low + .4f;
        Box(building, "Plinth", new(width + .3f, plinthHeight, depth + .3f), new(0, -plinthHeight * .5f, 0), PainterlyMaterialLibrary.ForColor("7d786f", "stone_foundation"));
        var wallHeight = floorHeight * floors;
        if (!hollow) Box(building, "Walls", new(width, wallHeight, depth), new(0, wallHeight * .5f, 0), walls);
        var trim = PainterlyMaterialLibrary.ForColor("c9bfa9", "plaster");
        // Exterior belt courses and cornice: a solid box for solid shells, a perimeter
        // frame for hollow (enterable) ones so nothing fills the rooms.
        void Course(string name, float y, float height, float over)
        {
            if (!hollow) { Box(building, name, new(width + over, height, depth + over), new(0, y, 0), trim); return; }
            Box(building, name + "F", new(width + over, height, .16f), new(0, y, depth * .5f + over * .5f - .06f), trim);
            Box(building, name + "B", new(width + over, height, .16f), new(0, y, -depth * .5f - over * .5f + .06f), trim);
            Box(building, name + "L", new(.16f, height, depth + over), new(-width * .5f - over * .5f + .06f, y, 0), trim);
            Box(building, name + "R", new(.16f, height, depth + over), new(width * .5f + over * .5f - .06f, y, 0), trim);
        }
        for (var floor = 1; floor < floors; floor++)
            Course($"Belt{floor}", floor * floorHeight, .18f, .12f);
        Course("Cornice", wallHeight + .15f, .3f, .4f);
        // The zinc folds and gutter remain visible below the winter snow line.
        var rise = Mathf.Tan(Mathf.DegToRad(roofPitch)) * (depth * .5f + .4f);
        var slope = Mathf.Sqrt((depth * .5f + .4f) * (depth * .5f + .4f) + rise * rise);
        foreach (var side in new[] { -1f, 1f })
        {
            var roof = new MeshInstance3D
            {
                Name = side < 0 ? "RoofBack" : "RoofFront",
                Mesh = new BoxMesh { Size = new Vector3(width + .8f, .16f, slope) },
                MaterialOverride = VillageSeason.Winter ? PainterlyMaterialLibrary.ForColor("e6ebef", "snow_roof")
                    : PainterlyMaterialLibrary.ForColor(name switch
                    {
                        "OldSchool" => "526f68", "HouseOfCulture" => "854b3b", "PostOffice" => "606f7c", _ => "656358"
                    }, "roof_metal"),
                Position = new Vector3(0, wallHeight + .3f + rise * .5f, side * (depth * .5f + .4f) * .5f),
                RotationDegrees = new Vector3(side * roofPitch, 0, 0)
            };
            building.AddChild(roof);
            var zinc = PainterlyMaterialLibrary.ForColor("7d8786", "zinc_sheet");
            Box(building, side < 0 ? "BackGutter" : "FrontGutter", new(width + .84f, .105f, .14f),
                new(0, wallHeight + .21f, side * (depth * .5f + .43f)), zinc);
            var drainX = side * (width * .5f - .29f);
            var drainZ = side * (depth * .5f + .14f);
            var foot = building.ToGlobal(new Vector3(drainX, 0, drainZ));
            var outlet = AgentBAct1HeightField.CollisionGround(foot.X, foot.Z) - floorY + .15f;
            Box(building, $"Downpipe{side}", new(.09f, wallHeight - outlet, .09f),
                new(drainX, (wallHeight + outlet) * .5f, drainZ), zinc);
            Box(building, $"GutterElbow{side}", new(.095f, .095f, .42f),
                new(drainX, wallHeight + .09f, side * (depth * .5f + .284f)), zinc, new(-side * 34, 0, 0));
            Box(building, $"DrainShoe{side}", new(.094f, .094f, .34f),
                new(drainX, outlet - .053f, drainZ + side * .14f), zinc, new(side * 22, 0, 0));
        }
        Box(building, "RidgeFlashing", new(width + .87f, .13f, .31f), new(0, wallHeight + .37f + rise, 0),
            PainterlyMaterialLibrary.ForColor(VillageSeason.Winter ? "cfd9dd" : "7f8987", "zinc_sheet"));
        foreach (var side in new[] { -1f, 1f })
        {
            var gable = new MeshInstance3D
            {
                Name = side < 0 ? "GableLeft" : "GableRight",
                Mesh = new PrismMesh { Size = new Vector3(depth + .6f, rise, .2f) },
                MaterialOverride = walls,
                Position = new Vector3(side * width * .5f, wallHeight + .3f + rise * .5f, 0),
                RotationDegrees = new Vector3(0, 90, 0)
            };
            building.AddChild(gable);
        }
        var body = new StaticBody3D { Name = "SquareBuildingBody" };
        if (hollow)
        {
            body.SetMeta("footstepSurface","herringbone_parquet");
            // Enterable: only the plinth is solid (its top is the interior floor);
            // walls, partitions and ceilings come from the interior builder.
            body.AddChild(new CollisionShape3D { Position = new(0, -plinthHeight * .5f, 0), Shape = new BoxShape3D { Size = new Vector3(width + .3f, plinthHeight, depth + .3f) } });
        }
        else
        {
            // The plinth overhangs the walls by 15 cm; the walls themselves stand on it,
            // so a plate on the wall face is in open air rather than inside the collider.
            body.AddChild(new CollisionShape3D { Name = "PlinthShape", Position = new(0, -plinthHeight * .5f, 0), Shape = new BoxShape3D { Size = new Vector3(width + .3f, plinthHeight, depth + .3f) } });
            body.AddChild(new CollisionShape3D { Name = "WallsShape", Position = new(0, wallHeight * .5f, 0), Shape = new BoxShape3D { Size = new Vector3(width, wallHeight, depth) } });
        }
        building.AddChild(body);
        return building;
    }

    private static void Box(Node3D parent, string name, Vector3 size, Vector3 position, Material material, Vector3? rotation = null) =>
        parent.AddChild(new MeshInstance3D { Name = name, Mesh = RuralPropGeometry.Box(size), Position = position, RotationDegrees = rotation ?? Vector3.Zero, MaterialOverride = material });

    private static void BoardedPostWindows(Node3D post, Material trim)
    {
        const float width = 1.15f, height = 1.45f;
        Material glass = VillageSeason.Winter
            ? PainterlyMaterialLibrary.ForColor("37424c", "frost_window")
            : new StandardMaterial3D { AlbedoColor = new("46545a"), Roughness = .36f, Metallic = .15f };
        var boards = PainterlyMaterialLibrary.ForColor("6e5a45", "wood");
        var sill = VillageSeason.Winter ? PainterlyMaterialLibrary.ForColor("e6ebef", "snow_roof")
            : PainterlyMaterialLibrary.ForColor("80878a", "zinc_sheet");
        foreach (var face in new[] { -1, 1 })
        foreach (var side in new[] { -1, 1 })
        {
            var frame = new Node3D
            {
                Name = $"PostFrame_{face}_{side}", Position = new(side * 2.25f, 1.705f, face * 3.54f),
                RotationDegrees = new(0, face == 1 ? 0 : 180, 0)
            };
            post.AddChild(frame);
            frame.SetMeta("glazingPolicy", "boarded exterior window; closed building");
            Box(frame, "Frame", new(width + .16f, height + .16f, .06f), Vector3.Zero, trim);
            Box(frame, "Glass", new(width, height, .07f), new(0, 0, .01f), glass);
            Box(frame, "Mullion", new(.06f, height, .08f), new(0, 0, .02f), trim);
            Box(frame, "Sill", new(width + .3f, .07f, .22f), new(0, -height * .5f - .06f, .08f), sill);
            for (var n = 0; n < 3; n++)
                Box(frame, $"Board{n}", new(width + .25f, .16f, .04f),
                    new(0, (n - 1) * height * .32f, .08f), boards, new(0, 0, n == 1 ? -9 : 4));
        }
    }

    private static void CivicMember(SurfaceTool target, Vector3 centre, Vector3 size,
        Basis? axes = null, float edge = 0f)
    {
        var placement = new Transform3D((axes ?? Basis.Identity) * Basis.FromScale(size), centre);
        if (edge > 0) TimberHomeStyle.AppendChamferedBox(target, placement, edge);
        else TimberHomeStyle.AppendMetricBox(target, placement);
    }

    private readonly record struct CivicEntrance(Node3D Owner, float Front, Vector3 Foot, Vector3 Landing);

    // Every landing, apron, address and canopy is measured from the front
    // wall. The upper horizontal landing is deep enough to open either leaf.
    private static CivicEntrance SquarePorch(Node3D building, float depth, float width, Material trim,
        bool boardedDoor = false, bool open = false)
    {
        const float landing = 1.35f, tread = .395f, maxRise = .165f;
        var front = depth * .5f;
        var edge = front + landing;
        Vector3 GroundAt(float z) => AddressGround(building.ToGlobal(new Vector3(0, 0, z)));
        var count = 1;
        var drop = 0f;
        for (var pass = 0; pass < 10; pass++)
        {
            var sample = building.ToGlobal(new Vector3(0, 0, edge + (count - 1) * tread + .12f));
            drop = Mathf.Max(.01f, building.GlobalPosition.Y - AgentBAct1HeightField.CollisionGround(sample.X, sample.Z));
            var required = Mathf.CeilToInt(drop / maxRise);
            if (required <= count) break;
            count = required;
        }

        var stone = PainterlyMaterialLibrary.ForColor("8c877d", "stone_foundation");
        var steel = PainterlyMaterialLibrary.ForColor("657473", "zinc_sheet");
        var paint = PainterlyMaterialLibrary.ForColor(building.Name.ToString() switch
        {
            "OldSchool" => "426b60", "HouseOfCulture" => "793e34", "PostOffice" => "4d647f", _ => "655c52"
        }, "wood_painted_trim");
        var body = SBody(building, "SquareStepsBody");
        var bed = -Mathf.Max(drop, building.GetMeta("plinthDrop").AsSingle()) - .16f;
        for (var i = 0; i < count; i++)
        {
            var top = -drop * i / count;
            var run = i == 0 ? landing - .15f : tread;
            var z = i == 0 ? edge - run * .5f : edge + (i - .5f) * tread;
            var at = new Vector3(0, (top + bed) * .5f, z);
            var size = new Vector3(width, top - bed, run);
            SBox(building, body, $"Step{i}", size, at, stone);
        }

        // Joinery and sheet-metal folds are batched per finish. All posts
        // rest on the slab, outside the two door swing arcs.
        using var joinery = new SurfaceTool();
        using var flashing = new SurfaceTool();
        joinery.Begin(Mesh.PrimitiveType.Triangles);
        flashing.Begin(Mesh.PrimitiveType.Triangles);
        float postZ = edge - .19f;
        const float reach = CivicCanopyDepth;
        var pitch = new Basis(Vector3.Right, Mathf.DegToRad(7f));
        CivicMember(joinery, new(0, 2.56f, postZ), new(width + .1f, .115f, .15f));
        CivicMember(joinery, new(0, 2.68f, front + .076f), new(width + .08f, .13f, .14f));
        foreach (var side in new[] { -1f, 1f })
        {
            var x = side * (width * .5f - .14f);
            SBox(building, body, $"CanopyPost{side}", new(.115f, 2.51f, .115f),
                new(x, 1.255f, postZ), trim);
            CivicMember(joinery, new(x, .12f, postZ), new(.148f, .24f, .148f), edge: .006f);
            CivicMember(joinery, new(x, 2.433f, postZ), new(.176f, .14f, .19f), edge: .007f);
            CivicMember(joinery, new(x - side * .205f, 2.305f, postZ), new(.082f, .582f, .085f),
                new Basis(Vector3.Back, side * .7854f), .003f);
            CivicMember(joinery, new(x, 2.67f, front + .82f), new(.105f, .13f, reach), pitch);
        }
        var cap = new Vector3(0, 2.745f, front + reach * .5f);
        CivicMember(flashing, cap, new(width + .42f, .056f, reach + .064f), pitch);
        CivicMember(flashing, new(0, 2.583f, front + reach), new(width + .45f, .116f, .11f));
        var seams = Mathf.CeilToInt(width / .53f);
        for (var i = 0; i <= seams; i++)
            CivicMember(flashing, cap + new Vector3(width * (i / (float)seams - .5f), .035f, 0),
                new(.022f, .026f, reach), pitch);
        building.AddChild(new MeshInstance3D { Name = "CanopyJoinery", Mesh = joinery.Commit(), MaterialOverride = paint });
        building.AddChild(new MeshInstance3D { Name = "Canopy", Mesh = flashing.Commit(), MaterialOverride = steel });
        if (VillageSeason.Winter)
            Box(building, "CanopySnow", new(width + .33f, .072f, reach - .045f),
                cap + Vector3.Up * .065f, PainterlyMaterialLibrary.ForColor("e6ebef", "snow_roof"), new(7, 0, 0));
        if (!open)
        {
            var planks = PainterlyMaterialLibrary.ForColor("6e5a45", "wood");
            Box(building, "Door", new(1.2f, 2.2f, .08f), new(0, 1.1f, front + .05f), planks);
            Box(building, "DoorFrame", new(1.45f, 2.4f, .05f), new(0, 1.2f, front + .02f), trim);
            if (boardedDoor)
            {
                Box(building, "DoorBoardA", new(1.6f, .18f, .05f), new(0, 1.4f, front + .12f), planks, new(0, 0, 24));
                Box(building, "DoorBoardB", new(1.6f, .18f, .05f), new(0, .9f, front + .12f), planks, new(0, 0, -20));
            }
        }
        return new(building, front, GroundAt(edge + (count - 1) * tread + .48f),
            building.ToGlobal(new Vector3(0, .01f, front + .855f)));
    }

    private static void CanopySign(CivicEntrance entrance, string text, Vector2 size)
    {
        // The lean-to obscures a wall plate from eye height. Hang the board
        // on two angle irons fixed to the front rail, above the clear opening.
        var z = entrance.Front + CivicCanopyDepth;
        const float bottom = 2.535f;
        var metal = PainterlyMaterialLibrary.ForColor("555954", "metal");
        foreach (var side in new[] { -1f, 1f })
        {
            var x = side * size.X * .36f;
            Box(entrance.Owner, $"PlateBracket{side}", new(.046f, size.Y, .045f),
                new(x, bottom + size.Y * .5f, z + .078f), metal);
        }
        CivicSurfaceLibrary.Sign(entrance.Owner, text, new(0, bottom + size.Y * .5f, z + .126f), 0, size);
    }

    private static void SquarePoster(Node3D building, Vector3 at)
    {
        // The source atlas cell is 2:1. Preserve that ratio on a solid pier.
        var poster = CivicSurfaceLibrary.FramedFace(building,"SabantuyPoster",at,0,new(1.2f,.60f),CivicSurfaceLibrary.Face("notices_v2_atlas.png",2,4,4));
        poster.SetMeta("readableText","САБАНТУЙ"); // No date is printed on this village notice.
    }

    private void BuildBusPavilion(Node3D square, Vector2 at)
    {
        var ground = AgentBAct1HeightField.CollisionGround(at.X, at.Y);
        var pavilion = new Node3D { Name = "OldBusPavilion", Position = new Vector3(at.X, ground, at.Y), RotationDegrees = new Vector3(0, 90, 0) };
        square.AddChild(pavilion);
        var concrete = RuralPropMaterials.Surface("concrete");
        RuralPropGeometry.Block(pavilion, "Back", new(4.4f, 2.5f, .2f), new(0, 1.25f, -.9f), concrete, .025f);
        RuralPropGeometry.Block(pavilion, "Roof", new(4.8f, .2f, 2.1f), new(0, 2.6f, -.2f), concrete, .025f);
        if (VillageSeason.Winter) Box(pavilion, "RoofSnow", new(4.8f, .14f, 2.1f), new(0, 2.77f, -.2f), PainterlyMaterialLibrary.ForColor("e6ebef", "snow_roof"));
        foreach (var side in new[] { -2.1f, 2.1f })
            RuralPropGeometry.Block(pavilion, $"Side{side}", new(.2f, 2.5f, 1.4f), new(side, 1.25f, -.35f), concrete, .025f);
        RuralPropModels.Bench(pavilion, "Bench", new(0, 0, -.53f), 0, 3.4f, false);
        // One real mural face with a measured UV island, slab thickness and
        // perimeter mortar. The image supplies pigment; no guessed normal map
        // is derived from the colours of the ceramic pieces.
        RuralPropGeometry.Block(pavilion, "MosaicBacking", new(2.05f, 1.05f, .026f), new(0, 1.45f, -.791f), concrete, .007f);
        var mosaicMaterial = new StandardMaterial3D { ResourceName = "BusCeramicMosaic",
            AlbedoTexture = ResourceLoader.Load<Texture2D>("res://assets/textures/realism_20260929/bus_wheat_sun_mosaic_v1_basecolor.png"),
            Roughness = .85f, Metallic = 0 };
        mosaicMaterial.SetMeta("surfaceUVContract", "TX29-22 single complete 2x1 m wall panel; full unique UV; no repeat");
        RuralPropGeometry.Part(pavilion, "MosaicPanel", new QuadMesh { Size = new(2, 1) }, new(0, 1.45f, -.776f), mosaicMaterial);
        CivicSurfaceLibrary.Sign(pavilion,"Автобус — борылышта\nАвтобус — у поворота",new(0,2.2f,-.77f),0,new(1.5f,.24f));
        var body = new StaticBody3D();
        body.AddChild(new CollisionShape3D { Name = "BenchSeatContact", Position = new(0, .46f, -.53f), Shape = new BoxShape3D { Size = new(3.4f, .04f, .405f) } });
        body.AddChild(new CollisionShape3D { Position = new(0, 1.25f, -.9f), Shape = new BoxShape3D { Size = new Vector3(4.4f, 2.5f, .2f) } });
        foreach (var side in new[] { -2.1f, 2.1f })
            body.AddChild(new CollisionShape3D { Position = new(side, 1.25f, -.35f), Shape = new BoxShape3D { Size = new Vector3(.2f, 2.5f, 1.4f) } });
        pavilion.AddChild(body);
    }

    // One surface, including the swept paths, the turn of the drive, the old
    // concrete panels and their patchwork repairs. Distances are sampled once
    // at construction, so there is no per-frame loop over streets or footsteps.
    private static void BuildPlazaPaving(Node3D square, FarBankRoad[] approaches)
    {
        static float Distance(Vector2 p, Vector2[] axis)
        {
            var closest = float.PositiveInfinity;
            for (var i = 1; i < axis.Length; i++)
                closest = Mathf.Min(closest, SegmentDistance(p, axis[i - 1], axis[i]));
            return closest;
        }
        var r = AgentBAct1Layout.PlazaRect;
        // The edges of the paving clip the lane meshes. Carry their wear
        // through to the garden walk on this side of the same boundary.
        var walks = OpenPartPlot().Roads.Where(road => road.FootOnly &&
                road.Points.Any(p => AgentBAct1Layout.InsidePlaza(p, road.Width * .5f)))
            .Concat(approaches).Append(ArrivalPaths.WestVerge).ToArray();
        const float spacing = .5f;
        int columns = Mathf.CeilToInt((r.X1 - r.X0) / spacing);
        int rows = Mathf.CeilToInt((r.Z1 - r.Z0) / spacing);
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        for (var j = 0; j <= rows; j++)
        for (var i = 0; i <= columns; i++)
        {
            var x = Mathf.Lerp(r.X0, r.X1, i / (float)columns);
            var z = Mathf.Lerp(r.Z0, r.Z1, j / (float)rows);
            var point = new Vector2(x, z);
            var drive = Distance(point, AgentBAct1Layout.PlazaDriveAxis);
            var walk = Distance(point, AgentBAct1Layout.PlazaWalkAxis) - 1.2f;
            foreach (var path in walks)
                walk = Mathf.Min(walk, Distance(point, path.Points) - path.Width * .5f);
            surface.SetUV(point - AgentBAct1Layout.CivicCentre);
            surface.SetUV2(new(drive, walk));
            surface.AddVertex(new(x, AgentBAct1HeightField.CollisionGround(x, z) + .019f, z));
            if (i == 0 || j == 0) continue;
            var d = j * (columns + 1) + i;
            var a = d - columns - 2;
            surface.AddIndex(a); surface.AddIndex(a + 1); surface.AddIndex(d);
            surface.AddIndex(a); surface.AddIndex(d); surface.AddIndex(d - 1);
        }
        surface.GenerateNormals();
        var material = new ShaderMaterial { Shader = new Shader { Code = PlazaPavingShader } };
        var winter = VillageSeason.Winter;
        material.SetShaderParameter("paving", ResourceLoader.Load<Texture2D>(
            "res://assets/textures/painterly/" + (winter ? "snow_trampled_v2_albedo.png" : "mossy_stone_v3_albedo.png")));
        material.SetShaderParameter("winter", winter);
        material.SetShaderParameter("wet", VillageSeason.Autumn);
        var paving = new MeshInstance3D
        {
            Name = "MaidanPaving", Mesh = surface.Commit(), MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        paving.SetMeta("presentationOnly", true);
        paving.SetMeta("collisionOwner", "AgentB_TerrainCollision");
        paving.SetMeta("mapLabel", "Мәйдан");
        square.AddChild(paving);
        NpcWalkSurface.For(square)?.Add(paving);
    }

    private const string PlazaPavingShader = """
        shader_type spatial;
        render_mode diffuse_burley, specular_schlick_ggx;
        uniform sampler2D paving : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform bool winter;
        uniform bool wet;
        void fragment() {
            vec2 p = UV;
            vec3 grain = texture(paving, p * 0.53).rgb;
            float patina = texture(paving, mat2(vec2(0.083, 0.064), vec2(-0.064, 0.083)) * p).g;
            float wear = (grain.g - patina) * 0.54;
            float lane = 1.0 - smoothstep(1.86, 2.13, UV2.x + wear);
            float seam = abs(UV2.x - 0.78);
            float rut = 1.0 - smoothstep(0.08, 0.23, seam + wear * 0.4);
            float swept = 1.0 - smoothstep(-0.18, 0.17, UV2.y + wear);
            float radius = length(p);
            float ring = 1.0 - smoothstep(0.12, 0.16, abs(radius - 4.1));
            vec2 grid = p / vec2(0.64, 0.38);
            vec2 aa = max(fwidth(grid), vec2(0.005));
            grid.x += mod(floor(grid.y), 2.0) * 0.5;
            vec2 joint = abs(fract(grid) - 0.5);
            vec2 cut = smoothstep(vec2(0.481) - aa * 0.5, vec2(0.498) + aa * 0.5, joint);
            float grout = max(cut.x, cut.y) * (1.0 - smoothstep(0.07, 0.55, max(aa.x, aa.y)));
            float tint = fract(dot(floor(grid), vec2(0.381966, 0.75488)));
            vec3 base = mix(vec3(0.262,0.231,0.192), vec3(0.34,0.309,0.25), tint);
            base = mix(base, vec3(0.418,0.35,0.26), swept * 0.66);
            base = mix(base, vec3(0.325,0.142,0.087), ring);
            base *= (1.0 - grout * 0.43);
            base = mix(base, vec3(0.181,0.164,0.137), lane);
            float puddle = wet ? smoothstep(0.11, 0.29, patina + wear * 0.4) * max(rut, lane * 0.48) : 0.0;
            base *= 0.67 + 0.79 * grain.g + 0.23 * patina;
            if (winter) {
                base = mix(vec3(0.695,0.765,0.810), vec3(0.49,0.546,0.57), max(lane, swept * 0.75));
                base *= 0.68 + 0.41 * grain.g + 0.09 * patina;
                base *= 1.0 - (grout * 0.09 + ring * 0.08) * (1.0 - lane);
            }
            ALBEDO = base * (1.0 - rut * 0.13 - puddle * 0.31);
            ROUGHNESS = mix(winter ? 0.82 : 0.91, 0.24, puddle);
        }
        """;

    // Three pairs of open-backed planting crescents and inward-facing
    // seats leave the centre free for gatherings and all four radial routes.
    private static void BuildCivicGarden(Node3D square)
    {
        var centre = AgentBAct1Layout.CivicCentre;
        var garden = new Node3D { Name = "WinterCivicGarden", Position = new(centre.X, 0, centre.Y) };
        square.AddChild(garden);
        var body = SBody(garden, "CivicSeats");
        var beds = new FrontageMesh();
        var snow = VillageSeason.Winter;
        var autumn = VillageSeason.Autumn;
        var earth = new Color(snow ? "e2e8eb" : "564130").SrgbToLinear();
        var border = new Color(snow ? "a4a8a6" : "94765b").SrgbToLinear();
        var bark = new Color("694935").SrgbToLinear();
        var dark = new Color(autumn ? "8a5025" : "405d35").SrgbToLinear();
        var light = new Color(autumn ? "c38332" : "879e50").SrgbToLinear();
        var bloom = new Color(autumn ? "a8441f" : "c76134").SrgbToLinear();
        Vector3 Point(float angle, float radius, float height)
        {
            float x = Mathf.Cos(angle) * radius, z = Mathf.Sin(angle) * radius;
            var y = AgentBAct1HeightField.CollisionGround(centre.X + x, centre.Y + z);
            return new(x, y + height, z);
        }
        foreach (var angle in new[] { .77f, 2.34f, 5.52f })
        {
            var bench = RuralPropModels.Bench(garden, "SquareBench" + garden.GetChildCount(),
                Point(angle, 2.84f, .019f), -90f - Mathf.RadToDeg(angle), 1.58f);
            RuralPropGeometry.AttachMemberContacts(bench, body);
            BatchSquareFurniture(bench, "CivicBench158");
            const int bays = 12;
            const float arc = .68f;
            for (var i = 0; i < bays; i++)
            {
                var a = angle - arc * .5f + i * arc / bays;
                var b = a + arc / bays;
                var level = snow ? .16f : .103f;
                beds.Quad(Point(a, 3.28f, level), Point(b, 3.28f, level), Point(b, 3.88f, level),
                    Point(a, 3.88f, level), Vector3.Up, earth);
                var along = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var tangent = along.Cross(Vector3.Up);
                foreach (var radius in new[] { 3.28f, 3.88f })
                    beds.Bar(Point(a, radius, .073f), Point(b, radius, .073f), .129f, along, border);
                if (i == 0 || i == bays - 1)
                {
                    var end = i == 0 ? a : b;
                    beds.Bar(Point(end, 3.28f, .073f), Point(end, 3.88f, .073f), .129f, tangent, border);
                }
                var foot = Point((a + b) * .5f, 3.56f + .11f * Mathf.Sin(i * 2.32f), level);
                for (var k = 0; k < 5; k++)
                {
                    var turn = 2.4f * k + i * 1.83f;
                    var axis = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn));
                    var heart = foot + axis * .07f + Vector3.Up * (.112f + .042f * Mathf.Cos(i * 2.7f));
                    var tip = heart + axis * .094f + Vector3.Up * (.113f + .08f * Mathf.Cos(turn));
                    if (snow)
                    {
                        if (i % 3 != 0) continue;
                        beds.Bar(foot, heart, .013f, axis.Cross(Vector3.Up), bark);
                        beds.Bar(heart, tip, .009f, axis.Cross(Vector3.Up), bark);
                        continue;
                    }
                    var side = axis.Cross(Vector3.Up) * .064f;
                    beds.Quad(foot, heart - side, tip, heart + side, (Vector3.Up - axis).Normalized(), k % 2 == 0 ? dark : light);
                    if (i % 3 == 0 || k != 1) continue;
                    var flower = tip + Vector3.Up * .065f;
                    beds.Bar(heart, flower, .011f, side.Normalized(), dark);
                    for (var petal = 0; petal < 6; petal++)
                    {
                        var outward = axis.Rotated(Vector3.Up, petal * Mathf.Tau / 6f);
                        var width = outward.Cross(Vector3.Up) * .024f;
                        var end = flower + outward * .061f + Vector3.Up * .022f;
                        beds.Quad(flower, end - width, end + outward * .012f, end + width, Vector3.Up,
                            petal % 2 == 0 ? bloom : new Color("e9ab37").SrgbToLinear());
                    }
                }
            }
        }
        garden.AddChild(new MeshInstance3D
        {
            Name = "CrescentBeds", Mesh = beds.Commit(new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true, Roughness = .98f, CullMode = BaseMaterial3D.CullModeEnum.Disabled
            }),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 68f
        });
    }

    // The school and club shells stand on the arrival composition's tree line:
    // one tall birch root sat at the DK entrance and one linden root stood inside
    // the school corridor, through the new floor. ReconcileBuildingFoliage owns
    // planted trees under the roof and their stem contacts; this pass also covers
    // authored trees and the entrance apron in front of the shell. Only roots
    // inside the named rectangle are touched, so trees that belong to other
    // places stay.
    private void SuppressSquareFoliage(Node3D building, float halfWidth, float halfDepth, float entranceReach)
    {
        GetNode<AgentBAct1ExteriorLayer>("Act1CoreWorldGreybox/AgentBExteriorWorld").ReconcileBuildingFoliage(building);
        var hidden = 0;
        foreach (var tree in FindDescendants<Node3D>(this)
            .Where(node => node.HasMeta("winterVariant") || node.HasMeta("plantPosition")).ToArray())
        {
            if (HasTrueMeta(tree, "connectedWorldHidden")) continue;
            var local = building.ToLocal(tree.GlobalPosition);
            if (Mathf.Abs(local.X) > halfWidth || local.Z < -halfDepth || local.Z > entranceReach) continue;
            HidePresentationNode(tree);
            tree.SetMeta("squareFoliageRemoval",
                "relayout v3: the tree root stood inside the new civic building or on its entrance apron");
            foreach (var shape in FindDescendants<CollisionShape3D>(this).Where(shape =>
                shape.HasMeta("geometryOwner")
                && shape.GetMeta("geometryOwner").AsString() == tree.GetPath().ToString()).ToArray())
                shape.Disabled = true;
            hidden++;
        }
        building.SetMeta("squareFoliageRemoved", hidden);
    }
}
