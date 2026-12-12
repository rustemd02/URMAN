using Godot;

namespace Urman.Godot;

// Furnishings are built directly in the occupied floors. WingOrigin is a
// legacy save datum only. No shell, portal or collision is created there.
public static partial class StyleBenchmarkInteriorFactory
{
    public static readonly Vector3 WingOrigin = new(0f, -30f, 0f);
    public static Vector3 WingKitchenSpawn => BabaiHousePlan.KitchenArrival;
    public static Vector3 WingAtticSpawn => BabaiHousePlan.LoftArrival;
    internal static readonly Vector3 BedroomArchiveFace = new(-.36f, BabaiHousePlan.Storey + 1.15f, -4.05f);

    private static IEnumerable<Action> BuildHouseRoomsJobs(Node3D room)
    {
        yield return () => BuildKitchen(room);
        yield return () => BuildKitchenRange(room.GetNode<Node3D>("Kitchen"));
        yield return () => FitKitchenStorage(room.GetNode<Node3D>("Kitchen"));
        yield return () => SetKitchenTable(room.GetNode<Node3D>("Kitchen"));
        yield return () => HangKitchenThings(room.GetNode<Node3D>("Kitchen"));
        yield return () => BuildHall(room);
        yield return () => BuildBedroom(room);
        yield return () => FinishBedroomFurniture(room.GetNode<Node3D>("Bedroom"));
        yield return () => FitBedroomArchive(room.GetNode<Node3D>("Bedroom"));
        yield return () => BuildToilet(room);
        yield return () => BuildLinenRoom(room);
        yield return () => BuildAttic(room);
        yield return () => FitAtticStorage(room.GetNode<Node3D>("Attic"));
        foreach (var job in DressBabaiWingFurnitureJobs(room)) yield return job;
    }

    // ------------------------------------------------------------ kitchen

    private static void BuildKitchen(Node3D room)
    {
        var root = Group(room, "Kitchen", "kitchen");
        root.Position = BabaiHousePlan.Kitchen;
        root.RotationDegrees = new(0, BabaiHousePlan.KitchenYaw, 0);
        // Keep the full support at .84 and the counter at .88 for placed items.
        // The rotating west sash clears both the low tap and the covered pan.
        Block(root, "KitchenCabinets", new(2.7f, .84f, .58f), new(-3.55f, .42f, -2.38f), "4a615b", "wood_painted_trim");
        Prop(root, "KitchenWorktop", new(2.76f, .04f, .62f), new(-3.55f, .86f, -2.36f), "886444", "wood_prop");
        var rails = new List<(Vector3 Size, Vector3 Centre)>();
        var pulls = new List<(Vector3 Size, Vector3 Centre)>();
        for (var i = 0; i < 3; i++)
        {
            float x = -4.56f + i * .675f;
            Prop(root, $"KitchenCabinetDoor{i}", new(.66f, .72f, .023f), new(x, .456f, -2.08f), "71938a", "wood_painted_trim");
            foreach (var side in new[] { -1, 1 })
            {
                rails.Add((new(.060f, .714f, .017f), new(x + side*.297f, .456f, -2.061f)));
                rails.Add((new(.535f, .06f, .017f), new(x, .456f + side*.327f, -2.061f)));
            }
            pulls.Add((new(.128f, .019f, .04f), new(x, .776f, -2.036f)));
        }
        BatchedRoomDetail(root, "PaintedFaceFrames", rails, .003f, "60837a", "wood_painted_trim");
        BatchedRoomDetail(root, "DrawerPulls", pulls, .007f, "d9d3c2", "enamel");
        var basin = RuralPropGeometry.Lathe("BabaiCounterBasin", [new(0,0), new(.15f,0),
            new(.21f,.045f), new(.234f,.125f), new(.239f,.137f), new(.223f,.14f),
            new(.204f,.063f), new(.143f,.012f), new(0,.012f)], 24);
        RuralPropGeometry.Part(root, "KitchenSink", basin, new(-3.2f,.88f,-2.36f),
            PainterlyMaterialLibrary.ForColor("c9cfcc", "enamel", sheltered:true));
        var metal = PainterlyMaterialLibrary.ForColor("9a958a", "iron", sheltered:true);
        RuralPropGeometry.Tube(root, "KitchenTapStem", new(-3.2f,.88f,-2.625f), new(-3.2f,1.108f,-2.625f), .015f, metal, 12);
        RuralPropGeometry.Tube(root, "KitchenTapSpout", new(-3.2f,1.105f,-2.625f), new(-3.2f,1.105f,-2.47f), .014f, metal, 12);
        RuralPropGeometry.Tube(root, "TapMouth", new(-3.2f,1.105f,-2.47f), new(-3.2f,1.072f,-2.47f), .014f, metal, 12);
        var pail = RuralPropGeometry.Lathe("BabaiKitchenPail", [new(0,0), new(.116f,0), new(.152f,.257f),
            new(.16f,.265f), new(.15f,.27f), new(.142f,.257f), new(.11f,.008f), new(0,.008f)], 20);
        RuralPropGeometry.Part(root, "KitchenWaterBucket", pail, new(-4.65f,.88f,-2.36f), metal);
        // Dry goods and dishes live on the solid pier, beyond the window arc.
        Prop(root, "KitchenShelfLow", new(1.2f, .04f, .24f), new(-4.3f, 1.55f, -2.57f), "765842", "wood_prop");
        Prop(root, "KitchenShelfHigh", new(1.2f, .04f, .24f), new(-4.3f, 1.95f, -2.57f), "765842", "wood_prop");
        BatchedRoomDetail(root, "DishRack", [
            (new(.034f,.57f,.228f),new(-4.88f,1.79f,-2.58f)), (new(.034f,.57f,.228f),new(-3.72f,1.79f,-2.58f)),
            (new(1.14f,.032f,.024f),new(-4.3f,2.025f,-2.475f)), (new(1.14f,.032f,.024f),new(-4.3f,1.615f,-2.475f))],
            .004f, "60837a", "wood_painted_trim");
        for (var i = 0; i < 5; i++)
        {
            Jar(root, $"KitchenJarLow{i}", new(-4.76f + i * .225f, 1.57f, -2.575f), i % 2 == 0 ? "864330" : "b98d4a");
            if (i < 3) Cylinder(root, $"KitchenPlate{i}", .113f, .019f, new(-4.72f + i*.27f, 2.083f, -2.59f),
                "d9d3c2", "enamel", false, new(80, 0, 0));
        }
        Prop(root, "KitchenBreadTin", new(.38f, .20f, .28f), new(-3.99f, .98f, -2.43f), "d9d3c2", "enamel")
            .GetNode<MeshInstance3D>("Visible").Mesh = RuralPropGeometry.BevelBox(new(.38f,.20f,.28f), .052f);
        Prop(root, "BreadTinGrip", new(.14f,.016f,.035f), new(-3.99f,1.016f,-2.28f), "5d4a38","wood_prop");
        DrapedFabric(root, "KitchenTowel", -3.88f,.28f,.783f,.31f,-2.021f,.014f,3,false,"d6ceaf");
    }

    private static void BuildKitchenRange(Node3D root)
    {
        // The fourth bay is an enamel electric cooker, set flush with the timber top.
        Prop(root, "KitchenCabinetDoor3", new(.648f,.795f,.04f), new(-2.54f,.43f,-2.069f), "d9d3c2", "enamel");
        Prop(root, "OvenDoorGlass", new(.515f,.37f,.018f), new(-2.54f,.395f,-2.044f), "393f3e", "glass");
        Prop(root, "OvenHandle", new(.49f,.029f,.05f), new(-2.54f,.642f,-2.028f), "3e3a34", "plastic_abs");
        Prop(root, "Hob", new(.655f,.017f,.591f), new(-2.54f,.887f,-2.354f), "d9d3c2", "enamel");
        var iron = PainterlyMaterialLibrary.ForColor("3e3a34", "iron", sheltered:true);
        var hotplate = RuralPropGeometry.Lathe("KitchenHotplate", [new(0,0), new(.104f,0), new(.103f,.009f),
            new(.095f,.013f), new(0,.013f)], 20);
        var knob = RuralPropGeometry.Lathe("KitchenHobDial", [new(0,0), new(.027f,0), new(.027f,.023f),
            new(.021f,.03f), new(0,.03f)], 12);
        var pieces = new Node3D { Name = "HobFittings" };
        root.AddChild(pieces);
        for (var i = 0; i < 4; i++)
        {
            RuralPropGeometry.Part(pieces,"Burner",hotplate,new(-2.678f + i%2*.278f,.8955f,-2.483f + i/2*.256f),iron);
            RuralPropGeometry.Part(pieces,"Dial",knob,new(-2.745f + i*.135f,.751f,-2.05f),iron,new(90,0,0));
        }
        var pot = RuralPropGeometry.Lathe("BabaiStewPan", [new(0,0), new(.09f,0), new(.111f,.012f),
            new(.117f,.115f), new(.123f,.127f), new(.119f,.135f), new(.102f,.136f), new(.076f,.151f), new(0,.155f)],24);
        var centre = new Vector3(-2.678f,.9085f,-2.483f);
        RuralPropGeometry.Part(root,"CoveredPan",pot,centre,PainterlyMaterialLibrary.ForColor("8b493b","enamel",sheltered:true));
        RuralPropGeometry.Part(pieces,"LidGrip",knob,centre+Vector3.Up*.154f,iron);
        foreach (var side in new[] {-1,1})
            RuralPropGeometry.Block(pieces,"PanGrip",new(.061f,.023f,.054f),centre+new Vector3(side*.139f,.096f,0),iron,.009f);
        BatchFixedFittings(pieces);
    }

    private static void SetKitchenTable(Node3D root)
    {
        // The sideboard ends at Z = -6.78, the partition begins at -3.66.
        // Centre the table between them to leave a .91 m aisle on either side.
        var table = new Vector3(BabaiHousePlan.Kitchen.Z - BabaiHousePlan.KitchenTableZ, 0, 0);
        Block(root, "KitchenTableTop", new(1.3f, .05f, .86f), table + new Vector3(0, .74f, 0), "6b4e36", "wood_furniture_interior");
        RuralPropGeometry.Part(root,"KitchenCottonTablecloth",RuralPropGeometry.DrapedCloth(1.3f,.86f,.18f),
            table+new Vector3(0,.768f,0),RuralPropMaterials.Surface("cloth"));
        foreach (var (dx, dz) in new[] { (-.58f, -.35f), (.58f, -.35f), (-.58f, .35f), (.58f, .35f) })
            Prop(root, $"KitchenTableLeg{dx}{dz}", new(.06f, .72f, .06f), table + new Vector3(dx, .36f, dz), "5a412d", "wood_furniture_interior");
        foreach (var (dx, dz) in new[] { (-.35f, -.72f), (.35f, -.72f), (-.35f, .72f), (.35f, .72f) })
        {
            BatchFixedFittings(RuralPropModels.Stool(root,$"KitchenStool{dx}{dz}",table+new Vector3(dx,0,dz)));
            Collider(root,$"KitchenStoolContact{dx}{dz}",new(.32f,.46f,.32f),table+new Vector3(dx,.23f,dz));
        }
        BatchFixedFittings(RuralPropModels.Samovar(root,"KitchenSamovar",table+new Vector3(-.30f,.77f,-.015f)));
        var pot = RuralPropModels.Teapot(root, "KitchenTeapot", table + new Vector3(.055f, .77f, .025f));
        // The lid comes off when brewing. Only batch the fixed spout, handle and body.
        var lid = pot.GetNode<MeshInstance3D>("Lid");
        pot.RemoveChild(lid);
        BatchFixedFittings(pot);
        pot.AddChild(lid);
        var saucer = RuralPropGeometry.Lathe("BabaiTeaSaucer", [new(0,0), new(.046f,0), new(.079f,.012f),
            new(.079f,.016f), new(.043f,.005f), new(0,.005f)], 20);
        var china = RuralPropMaterials.Surface("ceramic","ede7d9");
        int cup = 0;
        foreach (var (x,z,angle) in new[] { (-.32f,.274f,-32f), (.32f,-.251f,37f), (.34f,.246f,-22f) })
        {
            var spot = table+new Vector3(x,.769f,z);
            RuralPropGeometry.Part(root, "Saucer", saucer, spot, china);
            var tea = RuralPropModels.Cup(root,$"KitchenCup{cup++}",spot + Vector3.Up*.005f);
            tea.RotationDegrees = new(0,angle,0);
            BatchFixedFittings(tea);
        }
        RuralPropGeometry.Part(root,"KitchenBowlOfSweets",RuralPropGeometry.Lathe("sweet-bowl",
            [new(0,0),new(.07f,0),new(.11f,.04f),new(.105f,.045f),new(.063f,.008f),new(0,.008f)]),
            table+new Vector3(.43f,.77f,0),RuralPropMaterials.Surface("earthenware"));
        Prop(root, "KitchenRug", new(1.48f, .012f, 2.04f), table + Vector3.Up * .006f, "8e3b31", "carpet");
        Pendant(root, "KitchenBulb", "KitchenBulbCord", table + new Vector3(0,2.25f,0), "ead7b9",1f,6.5f,true);
    }

    private static void FitKitchenStorage(Node3D root)
    {
        // One footprint between Rear0 and Rear1. The top and collision
        // owner stay in place with a two-door fridge in the narrower bay.
        var storage = Block(root, "KitchenSideboard", new(.46f, 1.9f, 1.3f), new(-1.79f, .95f, -1.0f),
            "72533c", "wood_furniture_interior");
        var cabinet = new List<(Vector3 Size, Vector3 Centre)>
        {
            (new(.46f,.81f,.686f),new(0,-.545f,.307f)),
            (new(.032f,1.05f,.686f),new(.214f,.385f,.307f)),
            (new(.46f,.04f,1.30f),new(0,.93f,0))
        };
        foreach (var side in new[] { -.019f,.633f })
            cabinet.Add((new(.45f,1.05f,.034f),new(0,.385f,side)));
        foreach (var y in new[] { -.12f,.231f,.575f })
            cabinet.Add((new(.455f,.032f,.62f),new(0,y,.307f)));
        storage.GetNode<MeshInstance3D>("Visible").Mesh = WingFurnitureTimber(cabinet,.006f);
        Prop(root, "KitchenSideboardGlass", new(.012f,.99f,.612f), new(-1.601f,1.346f,-.693f), "6f8079", "glass");
        var cream = PainterlyMaterialLibrary.ForColor("d9d3c2","enamel",sheltered:true);
        var porcelain = new Node3D { Name = "EverydayDishes" };
        storage.AddChild(porcelain);
        var dish = RuralPropGeometry.Lathe("BabaiSoupDish", [new(0,0), new(.071f,0), new(.126f,.044f),
            new(.123f,.049f),new(.066f,.008f),new(0,.008f)],20);
        for (var i = 0; i < 6; i++)
            RuralPropGeometry.Part(porcelain,"StackedPlate",dish,new(-.056f,-.104f+i*.022f,.151f),cream);
        var jug = RuralPropGeometry.Lathe("BabaiCreamJug", [new(0,0),new(.059f,0),new(.084f,.09f),new(.052f,.157f),
            new(.05f,.195f),new(.062f,.205f),new(.055f,.209f),new(.044f,.19f),new(.046f,.151f)],20);
        foreach (var spot in new[] { new Vector3(-.052f,-.104f,.445f), new Vector3(-.034f,.247f,.18f) })
            RuralPropGeometry.Part(porcelain,"CreamJug",jug,spot,cream);
        for (var i = 0; i < 3; i++)
            RuralPropGeometry.Part(porcelain,"ServingBowl",dish,new(-.04f,.591f+i*.031f,.31f),cream);
        BatchFixedFittings(porcelain);
        BatchedRoomDetail(storage,"LowerPanelDoors",[
            (new(.022f,.671f,.30f),new(-.239f,-.54f,.146f)), (new(.022f,.671f,.30f),new(-.239f,-.54f,.467f))],
            .006f,"8b694b","wood_furniture_interior");
        // Dark rubber seals remain visible in the gap between the enamel doors.
        RuralPropGeometry.Block(storage, "FridgeShell",new(.40f,1.85f,.599f),new(.027f,-.025f,-.349f),
            PainterlyMaterialLibrary.ForColor("6b736c","painted",sheltered:true),.022f);
        RuralPropGeometry.Block(storage,"ColdCompartment",new(.077f,1.258f,.594f),new(-.204f,-.255f,-.349f),cream,.032f);
        RuralPropGeometry.Block(storage,"Freezer",new(.077f,.502f,.594f),new(-.204f,.642f,-.349f),cream,.032f);
        BatchedRoomDetail(storage,"CabinetHardware",[
            (new(.05f,.024f,.39f),new(-.264f,.319f,-.349f)), (new(.05f,.024f,.39f),new(-.264f,.455f,-.349f)),
            (new(.046f,.091f,.016f),new(-.262f,-.318f,.254f)), (new(.046f,.091f,.016f),new(-.262f,-.318f,.36f))],
            .006f,"6c6255","iron");
    }

    private static void HangKitchenThings(Node3D root)
    {
        // The kitchen is turned 90 degrees. Both rails follow the face of
        // the washroom return and the mitten stays in the coat's local frame.
        var wall = BabaiHousePlan.WashroomWest - PartitionHalf - BabaiHousePlan.Kitchen.X;
        Prop(root, "KitchenHookRail", new(1.16f,.07f,.085f),new(-2.25f,1.77f,wall-.0425f),"5d4a38","wood_prop");
        HangCoat(root,"KitchenCoat",new(-2.45f,1.25f,wall-.12f),"58656a");
        RuralPropGeometry.Tube(root, "ShawlPeg", new(-1.895f,1.786f,wall-.068f), new(-1.895f,1.786f,wall-.126f),
            .010f, PainterlyMaterialLibrary.ForColor("765037","wood_prop",sheltered:true), 8);
        DrapedFabric(root, "KitchenShawl", -1.895f,.331f,1.79f,1.074f,wall-.105f,.029f,4,false,"905e4c");
        Prop(root, "KitchenBootTray", new(.7f,.04f,.4f),new(-2.2f,.02f,wall-.29f),"3e3a34","plastic_abs");
        Prop(root, "KitchenHerbRail", new(.90f,.045f,.085f),new(-2.22f,2.4f,wall-.0425f),"5d4a38","wood_prop");
        Prop(root, "KitchenOnionRail", new(.100f,.04f,.69f),new(-1.35f,2.23f,2.04f),"5d4a38","wood_prop");
        var herb = RuralPropGeometry.Lathe("BabaiDryHerbs",[new(0,0),new(.062f,.025f),
            new(.072f,.096f),new(.019f,.22f),new(.014f,.285f),new(0,.285f)],9);
        var onion = RuralPropGeometry.Lathe("BabaiOnion",[new(0,0),new(.036f,.011f),new(.045f,.041f),
            new(.034f,.066f),new(.012f,.082f),new(.006f,.117f),new(0,.12f)],10);
        var straw = PainterlyMaterialLibrary.ForColor("b38a54","hay_bundle",sheltered:true);
        var greens = PainterlyMaterialLibrary.ForColor("727951","foliage",sheltered:true);
        for (var i = 0; i < 3; i++)
        {
            var plait = new Node3D { Name = $"KitchenOnionPlait{i}", Position = new(-1.417f,2.233f,1.82f+i*.216f) };
            root.AddChild(plait);
            RuralPropGeometry.Tube(plait,"Twine",new(.027f,.005f,0),new(0,-.465f,0),.007f,straw,8);
            for (var bulb = 0; bulb < 6+i; bulb++)
                RuralPropGeometry.Part(plait,"Onion",onion,new(0,-.148f-bulb*.059f,bulb%2==0?.031f:-.031f),straw,
                    new(bulb%2==0?-18:18,0,0));
            BatchFixedFittings(plait);
            RuralPropGeometry.Part(root,$"KitchenHerbBundle{i}",herb,new(-2.49f+i*.27f,2.11f,wall-.115f),greens,new(7,0,i*4-4));
        }
        Cylinder(root, "KitchenClock", .154f,.04f,new(-1.321f,1.95f,2.736f),"d9d3c2","enamel",false,new(0,0,90));
        var dark = PainterlyMaterialLibrary.ForColor("3e3a34","iron",sheltered:true);
        RuralPropGeometry.Tube(root,"KitchenHourHand",new(-1.345f,1.95f,2.736f),new(-1.345f,1.989f,2.67f),.006f,dark,8);
        RuralPropGeometry.Tube(root,"KitchenMinuteHand",new(-1.346f,1.95f,2.736f),new(-1.346f,2.054f,2.797f),.004f,dark,8);
    }

    // ------------------------------------------------------------ hall

    private static void BuildHall(Node3D room)
    {
        var root = Group(room, "Hall", "hall");
        root.Position = BabaiHousePlan.Hall;
        Prop(root, "HallRunner", new(1.0f, .012f, 1.9f), new(1.0f, .006f, 1.45f), "6f5d4a", "carpet");
        // The small chest under the family frames keeps the same working
        // surface as the previous shelf, with a folded throw on one end.
        Block(root, "HallShoeShelf", new(.9f, .5f, .3f), new(2.7f, .25f, .66f), "6e5540", "wood_furniture_interior");
        Prop(root, "HallChestLid", new(.92f, .033f, .315f), new(2.7f, .483f, .66f), "856648", "wood_prop");
        for (var i = 0; i < 3; i++)
            Prop(root, $"HallFold{i}", new(.43f-.012f*i, .043f, .267f), new(2.52f, .5215f+i*.043f, .66f),
                i == 1 ? "b29a73" : "8d6a5a", "fabric_upholstery");
        Prop(root, "HallMirror", new(.014f, .8f, .5f), new(3.31f, 1.5f, 1.754f), "9fb0b0", "glass");
        Prop(root, "HallMirrorFrame", new(.04f, .88f, .58f), new(3.335f, 1.5f, 1.754f), "5d4a38", "wood");
        // A village, birds and a winter stream from the existing drawings.
        for (var i = 0; i < 3; i++)
            BatchFixedFittings(CivicSurfaceLibrary.FramedFace(root,$"HallPhoto{i}",new(3.334f,1.596f,.242f+i*.441f),
                -90,new(.29f,.29f),CivicSurfaceLibrary.Face("children_drawings_v1_atlas.png",2,2,i)));
        Block(root, "HallGrandfatherClock", new(.4f, 1.9f, .32f), new(-1.2f, .95f, 2.2f), "5d4634", "wood_furniture_interior");
        Cylinder(root, "HallClockFace", .12f, .02f, new(-1.2f, 1.55f, 2.035f), "d6cdb5", "enamel", false, new(90, 0, 0));
        Prop(root, "ClockCaseGlass", new(.24f, .81f, .012f), new(-1.20f,.83f,2.032f), "4a4134", "glass");
        Prop(root, "PendulumRod", new(.012f,.63f,.011f), new(-1.20f,.915f,2.021f), "806e50","iron");
        Cylinder(root, "Pendulum", .072f, .018f, new(-1.20f,.6f,2.010f),"ae9567","metal",false,new(90,0,0));
        var hands = PainterlyMaterialLibrary.ForColor("342e26", "iron", sheltered:true);
        RuralPropGeometry.Tube(root,"HourHand",new(-1.2f,1.55f,2.02f),new(-1.24f,1.585f,2.02f),.006f,hands,6);
        RuralPropGeometry.Tube(root,"MinuteHand",new(-1.2f,1.55f,2.02f),new(-1.16f,1.635f,2.02f),.004f,hands,6);
        Pendant(root,"HallBulb","HallLampCord",new(1f,2.25f,1.4f),"d8b88e",.95f,5f,false);
    }

    // ------------------------------------------------------------ bedroom

    private const float BedroomWardrobeZ = -3.06f;

    private static void BuildBedroom(Node3D room)
    {
        var root = Group(room, "Bedroom", "bedroom");
        root.Position = BabaiHousePlan.Bedroom;
        // The rear windows start at 1.20 m. The headboard and finials end
        // below the sill, and the side mirror stays on the pier by the dresser.
        var bed = Block(root, "BedFrame", new(1.7f,.34f,2.1f),new(1.9f,.17f,-2.4f),"684632","wood_furniture_interior");
        var frame = new List<(Vector3 Size, Vector3 Centre)> { (new(1.63f,.043f,2.03f),new(0,.1485f,0)) };
        foreach (var side in new[] { -1, 1 })
        {
            frame.Add((new(.055f,.145f,2.01f),new(.82f*side,.091f,0)));
            frame.Add((new(1.59f,.145f,.055f),new(0,.091f,1.02f*side)));
            foreach (var z in new[] { -1.007f,1.007f })
                frame.Add((new(.085f,.34f,.085f),new(.8075f*side,0,z)));
        }
        bed.GetNode<MeshInstance3D>("Visible").Mesh = WingFurnitureTimber(frame,.008f);
        var head = Prop(root,"BedHeadboard",new(1.64f,.8f,.08f),new(1.9f,.74f,-3.42f),"684632","wood_furniture_interior");
        head.GetNode<MeshInstance3D>("Visible").Mesh = RuralPropGeometry.BowedPanel(1.64f,.80f,.067f,.165f,.029f);
        var post = RuralPropGeometry.Lathe("BedTurnedPost",[new(.042f,0),new(.04f,.59f),new(.049f,.618f),
            new(.035f,.655f),new(.027f,.697f),new(.048f,.733f),new(.045f,.765f),new(.021f,.79f),new(0,.795f)],14);
        foreach (var x in new[] { 1.0925f,2.7075f })
            RuralPropGeometry.Part(root,"BedPost",post,new(x,.34f,-3.407f),PainterlyMaterialLibrary.ForColor("805739","wood_prop",sheltered:true));
        Prop(root, "BedMattress", new(1.6f,.22f,2f),new(1.9f,.45f,-2.4f),"d5cdb8","fabric_upholstery");
        Prop(root, "BedQuilt",new(1.66f,.10f,1.36f),new(1.9f,.615f,-2.057f),"934d42","fabric_pattern");
        Prop(root, "BedQuiltBorder",new(1.638f,.044f,.19f),new(1.9f,.665f,-2.528f),"c9b48e","fabric_upholstery");
        // V003 shows a stack with a soft bottom pillow and a smaller one on top.
        for (var i = 0; i < 4; i++)
        {
            int side = i%2 == 0 ? -1 : 1;
            var size = i < 2 ? new Vector3(.676f,.15f,.47f) : new Vector3(.565f,.19f,.424f);
            var position = new Vector3(1.9f + side*(i < 2 ? .372f : .352f), i < 2 ? .633f : .797f, i < 2 ? -3.057f : -3.086f);
            Prop(root,$"BedPillow{i}",size,position,i < 2 ? "ded3b7" : "eee4cd","fabric_upholstery")
                .RotationDegrees = new(i < 2 ? 0 : 6,side*(3+i),side*2);
        }
        Prop(root,"BedCarpetRail",new(1.79f,.044f,.032f),new(.75f,2.378f,.473f),"684632","wood_furniture_interior");
        RuralPropGeometry.Part(root,"BedWallCarpet",BabaiHangingTextile(1.70f,1.30f,gathered:false),
            new(.75f,2.365f,.451f),PainterlyMaterialLibrary.ForHeroCarpet("9c766a"),new(0,180,0));
        // The narrow wardrobe ends just before the desk on the east wall.
        // Keep the bed, lamp, chest and dresser on their saved supports.
        Block(root,"BedroomWardrobe",new(.62f,2.1f,1.06f),new(4.66f,1.05f,BedroomWardrobeZ),"604432","wood_furniture_interior");
        Prop(root,"WardrobeDoorSeam",new(.02f,1.9f,.02f),new(4.34f,1.05f,BedroomWardrobeZ),"3e2a24","wood");
        Block(root,"BedroomChest",new(.9f,.5f,.5f),new(1.9f,.25f,-.98f),"5f4a38","wood_furniture_interior");
        Block(root,"BedroomDresser",new(.5f,.9f,1.1f),new(.06f,.45f,-2.8f),"705137","wood_furniture_interior");
        Block(root,"BedsideTable",new(.42f,.58f,.42f),new(3.06f,.29f,-3.1f),"7a6148","wood_furniture_interior");
        BedLamp(root,"BedsideLamp",new(3.06f,.58f,-3.1f));
        Prop(root,"BedroomRunner",new(.9f,.012f,2f),new(3.35f,.006f,-1.7f),"8e3b31","carpet");
        Prop(root,"PrayerRug",new(.7f,.012f,.94f),new(.57f,.006f,-.46f),"3f5d59","carpet");
        Pendant(root,"BedroomBulb","BedroomLampCord",new(2.6f,2.25f,-1.5f),"d8b88e",.9f,5.5f,true);
        Light(root,"BedsideGlow",new(3.06f,1f,-3.05f),"e8b878",.5f,2.2f,shadow:false);
    }

    private static void FinishBedroomFurniture(Node3D room)
    {
        var faces = new List<(Vector3 Size, Vector3 Centre)>();
        var wood = new List<(Vector3 Size, Vector3 Centre)>();
        var pulls = new List<(Vector3 Size, Vector3 Centre)>();
        foreach (var side in new[] { -1, 1 })
        {
            float z = BedroomWardrobeZ + side*.255f;
            faces.Add((new(.025f,1.89f,.49f),new(4.34f,1.052f,z)));
            foreach (var edge in new[] { -1,1 })
            {
                wood.Add((new(.022f,1.84f,.041f),new(4.321f,1.05f,z+edge*.205f)));
                wood.Add((new(.022f,.041f,.37f),new(4.321f,1.05f+edge*.894f,z)));
            }
            pulls.Add((new(.044f,.129f,.023f),new(4.292f,1.036f,BedroomWardrobeZ+side*.063f)));
            wood.Add((new(.05f,.385f,.03f),new(1.9f+side*.38f,.233f,-.722f)));
            pulls.Add((new(.056f,.092f,.026f),new(1.9f+side*.309f,.394f,-.714f)));
        }
        wood.Add((new(.68f,.072f,1.11f),new(4.645f,2.063f,BedroomWardrobeZ)));
        wood.Add((new(.907f,.052f,.513f),new(1.9f,.473f,-.98f)));
        wood.Add((new(.538f,.043f,1.144f),new(.061f,.878f,-2.8f)));
        for (var i = 0; i < 3; i++)
        {
            float y = .2f+i*.259f;
            faces.Add((new(.028f,.241f,1.023f),new(.322f,y,-2.8f)));
            foreach (var z in new[] {-3.067f,-2.533f})
                pulls.Add((new(.045f,.024f,.103f),new(.355f,y,z)));
        }
        faces.Add((new(.384f,.143f,.026f),new(3.06f,.456f,-2.881f)));
        pulls.Add((new(.095f,.023f,.043f),new(3.06f,.456f,-2.854f)));
        BatchedRoomDetail(room,"VeneeredDoorsAndDrawers",faces,.005f,"865e41","wood_furniture_interior");
        BatchedRoomDetail(room,"WalnutRims",wood,.005f,"5c4132","wood_furniture_interior");
        BatchedRoomDetail(room,"BrassPulls",pulls,.006f,"a88455","metal");
        // The mirror stands on two short cheeks on the dresser itself.
        BatchedRoomDetail(room,"DresserMirrorStand",[
            (new(.055f,.66f,.045f),new(-.104f,1.23f,-3.142f)),(new(.055f,.66f,.045f),new(-.104f,1.23f,-2.458f))],
            .005f,"5c4132","wood_furniture_interior");
        var frame = Prop(room,"DresserMirrorFrame",new(.046f,.89f,.677f),new(-.104f,1.493f,-2.8f),"5c4132","wood_furniture_interior");
        var glass = Prop(room,"DresserMirror",new(.014f,.814f,.60f),new(-.079f,1.493f,-2.8f),"9fb0b0","glass");
        frame.RotationDegrees = glass.RotationDegrees = new(0,90,0);
        frame.GetNode<MeshInstance3D>("Visible").Mesh = RuralPropGeometry.BowedPanel(.677f,.89f,.046f,.154f,0);
        glass.GetNode<MeshInstance3D>("Visible").Mesh = RuralPropGeometry.BowedPanel(.60f,.814f,.014f,.119f,0);
        var vase = RuralPropGeometry.Lathe("BabaiDresserVase",[new(0,0),new(.05f,0),new(.057f,.02f),new(.081f,.094f),
            new(.063f,.15f),new(.032f,.191f),new(.036f,.23f),new(.029f,.23f),new(.025f,.19f),new(.056f,.15f)],20);
        RuralPropGeometry.Part(room,"DresserVase",vase,new(.108f,.90f,-2.49f),PainterlyMaterialLibrary.ForColor("3d6a73","enamel",sheltered:true));
    }

    // At the near end of the desk. The front is at x = 0 in this frame.
    // Only the timber is solid, leaving a clear ray to the middle pigeonhole.
    private static void FitBedroomArchive(Node3D bedroom)
    {
        var archive = new StaticBody3D
        {
            Name = "BedroomArchive", CollisionLayer = 1, CollisionMask = 0,
            Position = (BedroomArchiveFace - BabaiHousePlan.Bedroom) with { Y = 0 }
        };
        bedroom.AddChild(archive);
        var boards = new List<(Vector3 Size, Vector3 Centre)>();
        var walnut = new List<(Vector3 Size, Vector3 Centre)>();
        var paper = new List<(Vector3 Size, Vector3 Centre)>();
        var green = new List<(Vector3 Size, Vector3 Centre)>();
        var red = new List<(Vector3 Size, Vector3 Centre)>();
        var brass = new List<(Vector3 Size, Vector3 Centre)>();
        void Board(Vector3 size, Vector3 centre)
        {
            boards.Add((size,centre));
            archive.AddChild(new CollisionShape3D { Name = "Panel"+boards.Count, Position = centre,
                Shape = new BoxShape3D { Size = size } });
        }

        Board(new(.30f,.646f,.82f),new(.175f,.323f,0));
        Board(new(.018f,1.10f,.82f),new(.316f,1.196f,0));
        foreach (var side in new[] { -1, 1 })
        {
            Board(new(.325f,1.746f,.03f),new(.1625f,.873f,side*.425f));
            walnut.Add((new(.026f,.58f,.398f),new(.012f,.342f,side*.204f)));
            brass.Add((new(.032f,.028f,.073f),new(-.017f,.547f,side*.068f)));
        }
        foreach (var top in new[] { .68f, 1f, 1.385f })
            Board(new(.32f,.034f,.82f),new(.147f,top-.017f,0));
        Board(new(.357f,.042f,.902f),new(.1515f,1.767f,0));

        // Cloth covers stand slightly proud of their page blocks. Five wide
        // files with paper tabs occupy the eye-level shelf, books the one above.
        void Volume(int i, float z, float bottom, float width, float height, float depth, bool folder)
        {
            var cover = i % 3 == 1 ? red : green;
            float front = folder ? 0 : .033f + i%3*.008f;
            float y = bottom + height*.5f;
            cover.Add((new(.012f,height,width),new(front+.006f,y,z)));
            foreach (var side in new[] { -1, 1 })
                cover.Add((new(depth-.012f,height,.004f),new(front+depth*.5f+.006f,y,z+side*(width*.5f-.002f))));
            paper.Add((new(depth-.019f,height-.012f,width-.008f),new(front+depth*.5f+.0025f,y,z)));
            if (folder)
                paper.Add((new(.003f,.105f,width-.018f),new(front-.0015f,y+.048f,z)));
            brass.Add((new(.003f,.009f,width-.009f),new(front-.0015f,bottom+.042f,z)));
        }
        for (var i = 0; i < 5; i++)
            Volume(i,(i-2)*.079f,1f,.075f,.302f + i%2*.014f,.262f,true);
        for (var i = 0; i < 10; i++)
            Volume(i,-.38f+i*.052f,1.385f,.049f,.217f+(i*3%5)*.021f,.164f+i%3*.012f,false);

        // A pair of tied bundles and three loose envelopes, with no invented text.
        foreach (var (z, bottom) in new[] { (-.192f,.68f), (.255f,1.385f) })
        {
            for (var i = 0; i < 4; i++)
                paper.Add((new(.218f,.024f,.277f),new(.167f+i%2*.009f,bottom+.012f+i*.024f,z+i%3*.004f)));
            red.Add((new(.233f,.005f,.016f),new(.1715f,bottom+.0985f,z)));
            red.Add((new(.005f,.096f,.016f),new(.056f,bottom+.048f,z)));
            red.Add((new(.005f,.096f,.016f),new(.287f,bottom+.048f,z)));
        }
        for (var i = 0; i < 3; i++)
            paper.Add((new(.121f,.008f,.213f),new(.129f+i*.019f,.684f+.008f*i,.181f-i*.013f)));

        BatchedRoomDetail(archive,"Bookcase",boards,.004f,"71543d","wood_furniture_interior");
        BatchedRoomDetail(archive,"LowerDoors",walnut,.005f,"5c4132","wood_furniture_interior");
        BatchedRoomDetail(archive,"PagesAndLetters",paper,.001f,"d4cbae","paper");
        BatchedRoomDetail(archive,"GreenBindings",green,.0015f,"4d6266","cloth");
        BatchedRoomDetail(archive,"RedBindingsAndTape",red,.0015f,"754a41","cloth");
        BatchedRoomDetail(archive,"SpineBandsAndPulls",brass,.001f,"a88455","metal");
    }

    // ------------------------------------------------------------ toilet

    private static void BuildToilet(Node3D room)
    {
        var root = Group(room, "Toilet", "toilet");
        root.Position = BabaiHousePlan.Washroom;
        Prop(root, "ToiletBoardLining", new(.02f, 1.2f, 2.8f), new(4.99f, .6f, 2.0f), "b5ad98", "wood_furniture_interior");
        var bowl = new Vector3(4.375f, 0, 3.2f);
        Block(root, "ToiletPedestal", new(.32f, .32f, .42f), bowl + new Vector3(0, .16f, .0f), "e2e1da", "enamel");
        var rim = RuralPropGeometry.Lathe("BabaiCeramicBowl", [new(.145f,.27f),new(.195f,.355f),
            new(.207f,.403f),new(.196f,.416f),new(.145f,.416f),new(.115f,.341f),new(0,.326f)], 24);
        var seat = RuralPropGeometry.Lathe("BabaiSeat", [new(.143f,.415f),new(.198f,.415f),
            new(.2f,.429f),new(.193f,.44f),new(.147f,.44f),new(.143f,.415f)], 24);
        var centre = bowl + new Vector3(0,0,-.04f);
        RuralPropGeometry.Part(root, "ToiletBowlRim", rim, centre,
            PainterlyMaterialLibrary.ForColor("e8e7e0", "enamel", sheltered:true)).Scale = new(1,1,1.18f);
        RuralPropGeometry.Part(root, "ToiletSeat", seat, centre,
            PainterlyMaterialLibrary.ForColor("7a5a3e", "wood_furniture_interior", sheltered:true)).Scale = new(1,1,1.18f);
        Prop(root, "ToiletCistern", new(.42f, .24f, .18f), new(bowl.X, 1.9f, 3.65f), "d8d6cd", "enamel");
        Prop(root, "ToiletPipe", new(.04f, 1.4f, .04f), new(bowl.X, 1.15f, 3.6f), "807b70", "painted"); // VIS-095: painted sheet, dielectric
        Prop(root, "ToiletChain", new(.008f, .55f, .008f), new(bowl.X+.16f, 1.55f, 3.5f), "9a958a", "iron");
        Cylinder(root, "ToiletChainPull", .02f, .07f, new(bowl.X+.16f, 1.25f, 3.5f), "d8d6cd", "enamel", false);
        // Wall-mounted washstand and towel.
        Prop(root, "WashstandTank", new(.14f, .34f, .30f), new(4.86f, 1.45f, 1.5f), "b8c0bf", "enamel");
        Prop(root, "WashstandSpout", new(.08f, .06f, .04f), new(4.78f, 1.26f, 1.5f), "807b70", "iron");
        var wash = Block(root,"WashstandBasin",new(.36f,.12f,.44f),new(4.72f,.86f,1.5f),"c9cfcc","enamel");
        var washMesh = wash.GetNode<MeshInstance3D>("Visible");
        washMesh.Mesh = RuralPropGeometry.Lathe("BabaiEnamelWashbasin",[new(0,-.06f),new(.096f,-.06f),new(.163f,.036f),
            new(.178f,.046f),new(.18f,.06f),new(.159f,.057f),new(.09f,-.047f),new(0,-.047f)],20);
        washMesh.Scale = new(1,1,1.22f);
        BatchedRoomDetail(root,"BasinSupport",[
            (new(.353f,.029f,.026f),new(4.803f,.785f,1.42f)),(new(.353f,.029f,.026f),new(4.803f,.785f,1.58f)),
            (new(.051f,.78f,.051f),new(4.72f,.39f,1.5f))],.005f,"807b70","painted");
        Prop(root, "ToiletTowelHook", new(.09f,.04f,.34f), new(4.94f,1.59f,2.13f), "76644f", "wood_prop");
        RuralPropGeometry.Part(root,"ToiletTowel",BabaiHangingTextile(.321f,.516f,gathered:true),new(4.902f,1.608f,2.13f),
            PainterlyMaterialLibrary.ForColor("d6ceaf","cloth_towel",sheltered:true),new(0,-90,0));
        Prop(root, "ToiletPaperNail", new(.05f, .02f, .02f), new(3.78f, 1.05f, 3.2f), "3b3936", "iron");
        Pendant(root,"ToiletBulb","WashroomCord",new(bowl.X,2.25f,2f),"e3c79a",.6f,3f,false);
    }

    // The short passage past the stairs is the washing corner. Keep its
    // counter on the plumbing wall between the stair and east sash arcs.
    private static void BuildLinenRoom(Node3D room)
    {
        var root = Group(room, "WashBench", "linen");
        root.Position = new(4.41f, 0, -4.26f);
        Block(root, "LinenCupboard", new(.58f, .79f, 1.12f), new(0, .395f, 0), "716454", "wood_furniture_interior");
        Block(root, "LinenCounter", new(.62f,.042f,1.16f),new(.01f,.811f,0),"90704f","wood_prop");
        foreach (var side in new[] { -1, 1 })
        {
            Prop(root,"PaintedDoor",new(.022f,.655f,.525f),new(.30f,.42f,side*.27f),"70867c","wood_painted_trim");
            Cylinder(root,"PorcelainPull",.022f,.036f,new(.325f,.65f,.058f*side),"ded4bc","enamel",false,new(0,0,90));
        }
        var tub = RuralPropGeometry.Lathe("BabaiLaundryTub", [new(0,0), new(.16f,0), new(.219f,.16f),
            new(.226f,.17f), new(.221f,.182f), new(.209f,.176f), new(.157f,.014f), new(0,.014f)], 24);
        RuralPropGeometry.Part(root,"RinsingTub",tub,new(0,.832f,-.265f),
            PainterlyMaterialLibrary.ForColor("a7b5b2","enamel",sheltered:true));
        for (var i=0;i<3;i++)
            Prop(root,"LaundryFold",new(.41f,.045f,.31f),new(0,.8545f+i*.045f,.22f),
                i == 1 ? "b2b7a4" : "e1d8bd","cloth_towel");
        var rail = PainterlyMaterialLibrary.ForColor("6d6251","iron",sheltered:true);
        foreach (var end in new[] { -.46f,.46f })
            RuralPropGeometry.Tube(root,"TowelBracket",new(-.30f,1.91f,end),new(-.165f,1.91f,end),.014f,rail,8);
        RuralPropGeometry.Tube(root,"TowelBar",new(-.165f,1.91f,-.47f),new(-.165f,1.91f,.47f),.013f,rail,8);
        var towel = Group(root, "Drying", "linen");
        towel.RotationDegrees = new(0,90,0);
        DrapedFabric(towel, "DryingTowel", -.135f, .41f, 1.918f, 1.21f, -.155f, .012f, 3, false, "c4b391");
    }

    // ------------------------------------------------------------ attic

    private static void BuildAttic(Node3D room)
    {
        var root = Group(room, "Attic", "attic");
        root.Position = BabaiHousePlan.Attic;
        // Keep the published furniture support heights for carried items.
        // Its old .02 m trim was removed with the false underfloor. Extend
        // the feet down to the actual loft boards, leaving the tops fixed.
        const float floor = BabaiHousePlan.Loft - BabaiHousePlan.Storey;
        const float y0 = floor + .02f;
        LayGuestRunner(root, floor);
        // A narrow painted steel bed. The two end hoops and the deck share
        // the existing footprint, leaving the full landing clear on the east.
        var bed = Block(root,"AtticBedFrame",new(2f,.32f,1f),new(3.85f,floor+.16f,0),"425754","painted");
        var rails = new List<(Vector3 Size, Vector3 Centre)> { (new(1.93f,.033f,.94f),new(0,.1435f,0)) };
        foreach (var side in new[] { -1,1 })
        {
            rails.Add((new(1.96f,.073f,.035f),new(0,.122f,side*.468f)));
            rails.Add((new(.035f,.055f,.932f),new(side*.98f,.122f,0)));
        }
        bed.GetNode<MeshInstance3D>("Visible").Mesh = WingFurnitureTimber(rails,.007f);
        var iron = PainterlyMaterialLibrary.ForColor("425754","painted",sheltered:true);
        var hoops = new Node3D { Name = "EnamelBedEnds" };
        bed.AddChild(hoops);
        foreach (var side in new[] { -1,1 })
        {
            float x = side*.98f, top = side > 0 ? .708f : .45f;
            foreach (var z in new[] { -.466f,.466f })
                RuralPropGeometry.Tube(hoops,"Post",new(x,-.16f,z),new(x,top-.084f,z),.019f,iron,10);
            for (int i = -2; i <= 2; i++)
                RuralPropGeometry.Tube(hoops,"Upright",new(x,.132f,i*.145f),new(x,top,i*.145f),.009f,iron,8);
            RuralPropGeometry.Tube(hoops,"Rail",new(x,top,-.382f),new(x,top,.382f),.019f,iron,10);
            foreach (var end in new[] { -1,1 })
                RuralPropGeometry.Tube(hoops,"Elbow",new(x,top-.09f,end*.466f),new(x,top+.004f,end*.376f),.019f,iron,10);
        }
        BatchFixedFittings(hoops);
        Prop(root,"AtticMattress",new(1.94f,.16f,.94f),new(3.85f,y0+.38f,0),"cfc7b0","fabric_upholstery");
        Prop(root,"AtticQuilt",new(1.35f,.10f,.98f),new(3.592f,floor+.528f,0),"537675","fabric_pattern");
        Prop(root,"AtticQuiltPatch",new(.166f,.008f,.151f),new(3.71f,floor+.581f,.181f),"b98d4a","fabric_upholstery")
            .RotationDegrees = new(0,7,0);
        Prop(root,"AtticPillow",new(.432f,.152f,.693f),new(4.541f,floor+.553f,0),"e4ddc9","fabric_upholstery")
            .RotationDegrees = new(0,-6,0);
        Prop(root,"AtticBedBlanketFold",new(.37f,.076f,.926f),new(3.205f,floor+.603f,0),"935344","fabric_pattern");
        // A packing crate turned on its side. Leave the old top at .47.
        var crate = Block(root,"AtticCrate",new(.5f,.47f,.5f),new(4.6f,floor+.235f,-.95f),"8a6b50","wood_prop");
        var boards = new List<(Vector3 Size, Vector3 Centre)> { (new(.026f,.412f,.475f),new(.237f,0,0)) };
        foreach (var side in new[] {-1,1})
        {
            boards.Add((new(.5f,.029f,.50f),new(0,side*.2205f,0)));
            for (var i = 0; i < 3; i++)
                boards.Add((new(.475f,.112f,.025f),new(-.0125f,-.15f+i*.15f,.2375f*side)));
        }
        crate.GetNode<MeshInstance3D>("Visible").Mesh = WingFurnitureTimber(boards,.005f);
        var pages = PainterlyMaterialLibrary.ForColor("d4cbae","paper",sheltered:true);
        var binding = PainterlyMaterialLibrary.ForColor("774e3b","cloth",sheltered:true);
        var books = new Node3D { Name = "BedsideReading" };
        crate.AddChild(books);
        foreach (var (y,z) in new[] { (-.206f,.017f),(-.156f,0f),(.235f,.111f) })
        {
            var x = y > 0 ? -.129f : -.068f;
            RuralPropGeometry.Block(books,"Paper",new(.15f,.04f,.213f),new(x,y+.025f,z),pages,.003f);
            RuralPropGeometry.Block(books,"Spine",new(.013f,.05f,.221f),new(x-.081f,y+.025f,z),binding,.005f);
            foreach (var dy in new[] {.0025f,.0475f})
                RuralPropGeometry.Block(books,"Binding",new(.165f,.005f,.225f),new(x,y+dy,z),binding,.002f);
        }
        BatchFixedFittings(books);
        BedLamp(root,"AtticLamp",new(4.68f,floor+.47f,-1.013f));
        Light(root,"AtticBedLamp",new(4.5f,y0+.85f,-.9f),"e8b878",.7f,3.4f,shadow:false);
        Pendant(root,"AtticBulb","AtticBulbCord",new(-.6f,floor+2.189f,0),"d0c4a4",.85f,6.5f,true,floor+2.40f);
    }

    private static void FitAtticStorage(Node3D root)
    {
        const float floor = BabaiHousePlan.Loft - BabaiHousePlan.Storey;
        const float y0 = floor + .02f;
        Block(root,"AtticTrunk",new(1f,.52f,.6f),new(-4.1f,floor+.26f,2.7f),"5f4a38","wood_furniture_interior");
        Prop(root,"AtticTrunkStrap",new(1.01f,.031f,.61f),new(-4.1f,floor+.407f,2.7f),"3e3a34","iron");
        var straps = new List<(Vector3 Size, Vector3 Centre)>();
        foreach (var x in new[] { -4.43f,-3.77f })
        {
            straps.Add((new(.04f,.007f,.612f),new(x,floor+.522f,2.7f)));
            foreach (var z in new[] { 2.396f,3.004f })
                straps.Add((new(.04f,.511f,.009f),new(x,floor+.267f,z)));
        }
        straps.Add((new(.091f,.116f,.023f),new(-4.1f,floor+.397f,2.39f)));
        BatchedRoomDetail(root,"TrunkBandsAndHasp",straps,.003f,"3e3a34","iron");
        Block(root,"AtticBoxStackA",new(.6f,.52f,.5f),new(-4.3f,floor+.26f,-2.7f),"a38f68","paper");
        Block(root,"AtticBoxStackB",new(.5f,.4f,.45f),new(-4.3f,y0+.7f,-2.7f),"8a7a5c","paper");
        Block(root,"AtticBoxStackC",new(.6f,.47f,.5f),new(-3.5f,floor+.235f,-2.9f),"a38f68","paper");
        BatchedRoomDetail(root,"BoxLids",[
            (new(.615f,.052f,.515f),new(-4.3f,floor+.494f,-2.7f)),(new(.518f,.048f,.466f),new(-4.3f,floor+.896f,-2.7f)),
            (new(.618f,.049f,.514f),new(-3.5f,floor+.4455f,-2.9f))],.003f,"b19872","paper");
        for (var i = 0; i < 2; i++)
        {
            var ski = Prop(root,$"AtticSki{i}",new(.073f,.027f,1.9f),new(-4.85f+i*.115f,floor+.898f,-5.128f),"8a6b50","wood_prop");
            ski.RotationDegrees = new(70,0,0);
            Prop(ski,"ToeClamp",new(.08f,.055f,.118f),new(0,.038f,-.106f),"3e3a34","iron");
            Prop(ski,"HeelPlate",new(.068f,.026f,.09f),new(0,.022f,.163f),"3e3a34","iron");
            Prop(ski,"UpturnedTip",new(.069f,.024f,.118f),new(0,.024f,-.997f),"8a6b50","wood_prop").RotationDegrees = new(25,0,0);
        }
        Prop(root,"JacketHookRail",new(.58f,.064f,.044f),new(-2.9f,4.87f,-5.477f),"5d4a38","wood_prop");
        HangCoat(root,"AtticJacket",new(-2.9f,y0+1.6f,-5.398f),"3f4643",againstRear:true);
        // Tie the dried bundles to the collar beam over the stored boxes.
        var bundle = RuralPropGeometry.Lathe("BabaiTiedSheaf",[new(0,0),new(.081f,.012f),new(.071f,.19f),
            new(.022f,.315f),new(.032f,.368f),new(0,.368f)],11);
        for (var i = 0; i < 3; i++)
        {
            var at = new Vector3(-3.60f+i*.219f,floor+1.953f,-3.0f);
            RuralPropGeometry.Part(root,$"AtticHaySheaf{i}",bundle,at,PainterlyMaterialLibrary.ForColor("b49a5c","hay_bundle",sheltered:true));
            RuralPropGeometry.Tube(root,"BundleTie",at+Vector3.Up*.343f,at+Vector3.Up*.453f,.007f,
                PainterlyMaterialLibrary.ForColor("72533c","cloth",sheltered:true),8);
        }
        foreach (var x in new[] { -1.525f, -.675f })
            Prop(root, "CradleRunner", new(.05f, .027f, .53f), new(x, floor+.0135f, -2.7f), "664d39", "wood_prop");
        Block(root, "AtticCradle", new(.9f, .35f, .5f), new(-1.1f, y0 + .18f, -2.7f), "8a6b50", "wood_prop");
        var deck = FitAtticFurniture(root, floor);
        // Keep the casing and glass as siblings for DressBabaiWingFurnitureJobs.
        Prop(root, "AtticTvFoot", new(.46f,.02f,.33f), deck + new Vector3(0,.01f,0), "312d2b", "plastic_abs");
        Block(root, "AtticOldTv", new(.5f, .42f, .4f), deck + new Vector3(0,.23f,0), "2e2c29", "plastic_abs");
        Prop(root, "AtticOldTvGlass", new(.36f, .3f, .02f), deck + new Vector3(0,.23f,-.2f), "3d4a4d", "glass");
    }

    // ------------------------------------------------------------ helpers

    private static Node3D Group(Node3D parent, string name, string role)
    {
        var node = new Node3D { Name = name };
        node.SetMeta("houseRoom", role);
        parent.AddChild(node);
        return node;
    }

    private static Node3D Prop(Node3D parent, string name, Vector3 size, Vector3 at, string color, string surface) =>
        Block(parent, name, size, at, color, surface, collision: false);

    private static void Collider(Node3D parent, string name, Vector3 size, Vector3 at)
    {
        var body = new StaticBody3D { Name = name, Position = at, CollisionLayer = 1, CollisionMask = 0 };
        body.SetMeta("collisionOwner", "house-interior-architecture");
        body.AddChild(new CollisionShape3D { Name = "Contact", Shape = new BoxShape3D { Size = size } });
        parent.AddChild(body);
    }

    /// <summary>
    /// A straight wall run with rectangular openings. Alongx walls sit at z=at
    /// and span x; otherwise they sit at x=at and span z. Opening centres are
    /// measured along the wall's own axis.
    /// </summary>
    private static void WallRun(Node3D parent, string name, bool alongX, float at, float from, float to,
        float height, float thickness, Opening[] openings, string color, string surface)
    {
        var cursor = from;
        var index = 0;
        foreach (var opening in openings.OrderBy(value => value.Center))
        {
            var left = opening.Center - opening.Width * .5f;
            var right = opening.Center + opening.Width * .5f;
            Segment(cursor, left, 0, height, "Pier" + index);
            Segment(left, right, 0, opening.Bottom, "Sill" + index);
            Segment(left, right, opening.Top, height, "Head" + index);
            cursor = right;
            index++;
        }
        Segment(cursor, to, 0, height, "Pier" + index);

        void Segment(float a, float b, float bottom, float top, string suffix)
        {
            if (b - a < .001f || top - bottom < .001f) return;
            var size = alongX ? new Vector3(b - a, top - bottom, thickness) : new Vector3(thickness, top - bottom, b - a);
            var center = alongX ? new Vector3((a + b) * .5f, (bottom + top) * .5f, at)
                : new Vector3(at, (bottom + top) * .5f, (a + b) * .5f);
            Block(parent, name + suffix, size, center, color, surface);
        }
    }

    private static void DoorCasing(Node3D parent, string name, bool alongX, float at, float center, float width, float height, float depth)
    {
        foreach (var side in new[] { -1f, 1f })
        {
            var offset = center + side * (width * .5f + .04f);
            Prop(parent, name + (side < 0 ? "Left" : "Right"),
                alongX ? new(.08f, height + .06f, depth) : new(depth, height + .06f, .08f),
                alongX ? new(offset, (height + .06f) * .5f, at) : new(at, (height + .06f) * .5f, offset), "5d4a38", "wood");
        }
        Prop(parent, name + "Top", alongX ? new(width + .16f, .08f, depth) : new(depth, .08f, width + .16f),
            alongX ? new(center, height + .04f, at) : new(at, height + .04f, center), "5d4a38", "wood");
    }

    private static void Cylinder(Node3D parent, string name, float radius, float height, Vector3 at, string color,
        string surface, bool collision, Vector3? rotation = null)
    {
        var body = new StaticBody3D { Name = name, Position = at, RotationDegrees = rotation ?? Vector3.Zero,
            CollisionLayer = collision ? 1u : 0u, CollisionMask = 0 };
        body.SetMeta("collisionOwner", collision ? "house-interior-architecture" : "none");
        body.AddChild(new MeshInstance3D { Name = "Visible",
            Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = height, RadialSegments = 16 },
            MaterialOverride = PainterlyMaterialLibrary.ForColor(color, surface, sheltered: true) });
        if (collision)
            body.AddChild(new CollisionShape3D { Name = "Contact", Shape = new CylinderShape3D { Radius = radius, Height = height } });
        parent.AddChild(body);
    }

    private static void Jar(Node3D parent, string name, Vector3 standOn, string contents)
    {
        Cylinder(parent, name, .065f, .16f, standOn + new Vector3(0, .08f, 0), contents, "glass", false);
        Cylinder(parent, name + "Lid", .068f, .02f, standOn + new Vector3(0, .17f, 0), "b8b2a0", "iron", false);
    }

    private static void Light(Node3D parent, string name, Vector3 at, string color, float energy, float range, bool shadow)
    {
        if (name.EndsWith("Bulb", StringComparison.Ordinal) || name == "ReadingRoomLight")
        {
            // Light leaves the open underside of the shade. Short downward
            // cones limit bleeding through the boarded ceilings above.
            var lamp = new SpotLight3D { Name = name, Position = at + Vector3.Down*.054f,
                RotationDegrees = new(-90, 0, 0), LightColor = Color.FromHtml(color),
                LightEnergy = energy, SpotRange = Mathf.Min(range, 4.65f), SpotAngle = 62,
                LightSize = .06f, ShadowEnabled = shadow && GraphicsQuality.Preset == "high" };
            if (shadow) lamp.AddToGroup(GraphicsQuality.SoftShadowLampGroup);
            parent.AddChild(lamp);
            return;
        }
        parent.AddChild(new OmniLight3D { Name = name, Position = at, LightColor = Color.FromHtml(color),
            LightEnergy = energy, OmniRange = Mathf.Min(2f,range), ShadowEnabled = false });
    }
}
