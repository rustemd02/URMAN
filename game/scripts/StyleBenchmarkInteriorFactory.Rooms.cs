using Godot;

namespace Urman.Godot;

// Furnishings are built directly in the occupied floors. WingOrigin is a
// legacy save datum only. No shell, portal or collision is created there.
public static partial class StyleBenchmarkInteriorFactory
{
    public static readonly Vector3 WingOrigin = new(0f, -30f, 0f);
    public static Vector3 WingKitchenSpawn => BabaiHousePlan.KitchenArrival;
    public static Vector3 WingAtticSpawn => BabaiHousePlan.LoftArrival;

    private static IEnumerable<Action> BuildHouseRoomsJobs(Node3D room)
    {
        yield return () => BuildKitchen(room);
        yield return () => BuildHall(room);
        yield return () => BuildBedroom(room);
        yield return () => BuildToilet(room);
        yield return () => BuildLinenRoom(room);
        yield return () => BuildAttic(room);
        foreach (var job in DressBabaiWingFurnitureJobs(room)) yield return job;
    }

    // ------------------------------------------------------------ kitchen

    private static void BuildKitchen(Node3D room)
    {
        var root = Group(room, "Kitchen", "kitchen");
        root.Position = BabaiHousePlan.Kitchen;
        root.RotationDegrees = new(0, BabaiHousePlan.KitchenYaw, 0);
        // The rotated work run is against the west wall. The two shelves
        // finish before the kitchen sash, keeping the sink under its light.
        Block(root, "KitchenCabinets", new(2.7f, .84f, .58f), new(-3.55f, .42f, -2.38f), "8a7a5c", "wood_furniture_interior");
        Prop(root, "KitchenWorktop", new(2.76f, .04f, .62f), new(-3.55f, .86f, -2.36f), "5d4a38", "wood_prop");
        for (var i = 0; i < 4; i++)
            Prop(root, $"KitchenCabinetDoor{i}", new(.6f, .72f, .02f), new(-4.6f + i * .68f, .42f, -2.08f), "9c8b68", "wood_furniture_interior");
        var sink = RuralPropGeometry.Lathe("BabaiCounterBasin", [new(0,0), new(.15f,0),
            new(.21f,.045f), new(.234f,.125f), new(.239f,.137f), new(.223f,.14f),
            new(.204f,.063f), new(.143f,.012f), new(0,.012f)], 24);
        RuralPropGeometry.Part(root,"KitchenSink",sink,new(-3.2f,.88f,-2.36f),
            PainterlyMaterialLibrary.ForColor("c9cfcc", "enamel", sheltered:true));
        Prop(root, "KitchenTapStem", new(.03f, .26f, .03f), new(-3.2f, 1.01f, -2.62f), "9a958a", "iron");
        Prop(root, "KitchenTapSpout", new(.03f, .03f, .16f), new(-3.2f, 1.13f, -2.54f), "9a958a", "iron");
        Cylinder(root, "KitchenWaterBucket", .17f, .32f, new(-4.6f, 1.05f, -2.33f), "7d8a8e", "iron", false);
        // Wall shelves with jars, plates and a bread tin.
        Prop(root, "KitchenShelfLow", new(1.2f, .04f, .24f), new(-4.3f, 1.55f, -2.54f), "765842", "wood_prop");
        Prop(root, "KitchenShelfHigh", new(1.2f, .04f, .24f), new(-4.3f, 1.95f, -2.54f), "765842", "wood_prop");
        for (var i = 0; i < 5; i++)
        {
            Jar(root, $"KitchenJarLow{i}", new(-4.8f + i * .24f, 1.57f, -2.54f), i % 2 == 0 ? "a33b30" : "c49a3b");
            if (i < 3) Cylinder(root, $"KitchenPlate{i}", .11f, .015f, new(-4.80f + i * .21f, 2.08f, -2.61f), "d9d3c2", "enamel", false, new(90, 0, 0));
        }
        Prop(root, "KitchenBreadTin", new(.34f, .22f, .24f), new(-3.9f, 2.08f, -2.54f), "bfb59a", "painted"); // VIS-095: painted sheet, dielectric
        // Dining table by the west window with a washed cotton cloth, four stools and tea things.
        var table = new Vector3(-3.85f, 0, 0);
        Block(root, "KitchenTableTop", new(1.3f, .05f, .86f), table + new Vector3(0, .74f, 0), "6b4e36", "wood_furniture_interior");
        RuralPropGeometry.Part(root,"KitchenCottonTablecloth",RuralPropGeometry.DrapedCloth(1.3f,.86f,.18f),table+new Vector3(0,.768f,0),RuralPropMaterials.Surface("cloth"));
        foreach (var (dx, dz) in new[] { (-.58f, -.35f), (.58f, -.35f), (-.58f, .35f), (.58f, .35f) })
            Prop(root, $"KitchenTableLeg{dx}{dz}", new(.06f, .72f, .06f), table + new Vector3(dx, .36f, dz), "5a412d", "wood_furniture_interior");
        foreach (var (dx, dz) in new[] { (-.35f, -.72f), (.35f, -.72f), (-.35f, .72f), (.35f, .72f) })
        {
            RuralPropModels.Stool(root,$"KitchenStool{dx}{dz}",table+new Vector3(dx,0,dz));
            Collider(root,$"KitchenStoolContact{dx}{dz}",new(.32f,.46f,.32f),table+new Vector3(dx,.23f,dz));
        }
        RuralPropModels.Samovar(root,"KitchenSamovar",table+new Vector3(-.3f,.772f,0));
        RuralPropModels.Teapot(root,"KitchenTeapot",table+new Vector3(.15f,.772f,.1f));
        for(var i=0;i<3;i++)RuralPropModels.Cup(root,$"KitchenCup{i}",table+new Vector3(.35f+i*.13f,.772f,-.15f+i*.12f));
        RuralPropGeometry.Part(root,"KitchenBowlOfSweets",RuralPropGeometry.Lathe("sweet-bowl",[new(0,0),new(.07f,0),new(.11f,.04f),new(.105f,.045f),new(.063f,.008f),new(0,.008f)]),table+new Vector3(.4f,.77f,.28f),RuralPropMaterials.Surface("earthenware"));
        // Tall sideboard against the partition, a tiled floor rug and a wall clock.
        Block(root, "KitchenSideboard", new(.46f, 1.9f, 1.3f), new(-1.79f, .95f, -1.0f), "7a6148", "wood_furniture_interior");
        Prop(root, "KitchenSideboardGlass", new(.02f, .8f, 1.0f), new(-2.028f, 1.3f, -1.0f), "6f8079", "glass");
        Prop(root, "KitchenRug", new(1.0f, .012f, 2.4f), new(-3.4f, .006f, .55f), "8e3b31", "carpet");
        Cylinder(root, "KitchenClock", .15f, .04f, new(-1.34f, 1.95f, 2.5f), "d6cdb5", "enamel", false, new(0, 0, 90));
        // Coat hooks, boots and a towel by the door to the zal.
        Prop(root, "KitchenHerbRail", new(.90f,.045f,.085f), new(-2.22f,2.4f,4.70f), "5d4a38","wood_prop");
        Prop(root, "KitchenOnionRail", new(.095f,.04f,.74f), new(-1.35f,2.23f,1.22f), "5d4a38","wood_prop");
        Prop(root, "KitchenHookRail", new(1.4f, .07f, .11f), new(-2.40f, 1.77f, 4.715f), "5d4a38", "wood_prop");
        Prop(root, "KitchenCoat", new(.5f, 1.0f, .08f), new(-2.45f, 1.25f, 4.62f), "58656a", "fabric_upholstery");
        Prop(root, "KitchenShawl", new(.38f, .6f, .05f), new(-1.98f, 1.45f, 4.64f), "8a5c4a", "fabric_pattern");
        Prop(root, "KitchenBootTray", new(.7f, .04f, .4f), new(-2.2f, .02f, 4.45f), "3e3a34", "plastic_abs");
        Prop(root, "KitchenTowel", new(.04f, .55f, .3f), new(-1.34f, 1.35f, 2.6f), "b3ac9d", "cloth_towel");
        for (var i = 0; i < 3; i++)
        {
            Prop(root, $"KitchenOnionPlait{i}", new(.10f, .7f, .10f), new(-1.40f, 1.88f, 1.00f + i * .22f), "b07a3e", "hay_bundle");
            Prop(root, $"KitchenHerbBundle{i}", new(.14f, .3f, .10f), new(-2.49f + i * .27f, 2.25f, 4.69f), i == 1 ? "6f7a4d" : "8a8653", "foliage");
        }
        Light(root, "KitchenBulb", new(-3.2f, 2.25f, 0f), "ead7b9", 1.0f, 6.5f, shadow: true);
        Prop(root, "KitchenBulbGlass", new(.07f, .09f, .07f), new(-3.2f, 2.25f, 0f), "f0e6c8", "glass");
        Prop(root, "KitchenBulbCord", new(.012f, .35f, .012f), new(-3.2f, 2.465f, 0f), "2e2c29", "fabric_upholstery");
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
        Prop(root, "HallMirror", new(.014f, .8f, .5f), new(3.31f, 1.5f, 2.05f), "9fb0b0", "glass");
        Prop(root, "HallMirrorFrame", new(.04f, .88f, .58f), new(3.335f, 1.5f, 2.05f), "5d4a38", "wood");
        // Small family frames on the hall partition.
        for (var i = 0; i < 3; i++)
            Prop(root, $"HallPhoto{i}", new(.03f, .28f, .22f), new(3.34f, 1.6f, .2f + i * .45f), "3e3229", "wood_prop");
        Block(root, "HallGrandfatherClock", new(.4f, 1.9f, .32f), new(-1.2f, .95f, 2.2f), "5d4634", "wood_furniture_interior");
        Cylinder(root, "HallClockFace", .12f, .02f, new(-1.2f, 1.55f, 2.035f), "d6cdb5", "enamel", false, new(90, 0, 0));
        Prop(root, "ClockCaseGlass", new(.24f, .81f, .012f), new(-1.20f,.83f,2.032f), "4a4134", "glass");
        Prop(root, "PendulumRod", new(.012f,.63f,.011f), new(-1.20f,.915f,2.021f), "806e50","iron");
        Cylinder(root, "Pendulum", .072f, .018f, new(-1.20f,.6f,2.010f),"ae9567","metal",false,new(90,0,0));
        var hands = PainterlyMaterialLibrary.ForColor("342e26", "iron", sheltered:true);
        RuralPropGeometry.Tube(root,"HourHand",new(-1.2f,1.55f,2.02f),new(-1.24f,1.585f,2.02f),.006f,hands,6);
        RuralPropGeometry.Tube(root,"MinuteHand",new(-1.2f,1.55f,2.02f),new(-1.16f,1.635f,2.02f),.004f,hands,6);
        Prop(root, "HallLampCord", new(.012f,.35f,.012f), new(1f,2.465f,1.4f), "302d29", "fabric_upholstery");
        Light(root, "HallBulb", new(1.0f, 2.25f, 1.4f), "d8b88e", .95f, 5.0f, shadow: false);
        Prop(root, "HallBulbGlass", new(.07f, .09f, .07f), new(1.0f, 2.25f, 1.4f), "f0e6c8", "glass");
    }

    // ------------------------------------------------------------ bedroom

    private static void BuildBedroom(Node3D room)
    {
        var root = Group(room, "Bedroom", "bedroom");
        root.Position = BabaiHousePlan.Bedroom;
        // Double bed, head to the north wall: painted frame, mattress, quilt, tall pillow pile.
        Block(root, "BedFrame", new(1.7f, .34f, 2.1f), new(1.9f, .17f, -2.4f), "6b4e36", "wood_furniture_interior");
        Prop(root, "BedHeadboard", new(1.8f, .8f, .08f), new(1.9f, .74f, -3.42f), "5a412d", "wood_furniture_interior");
        Prop(root, "BedMattress", new(1.6f, .22f, 2.0f), new(1.9f, .45f, -2.4f), "d5cdb8", "fabric_upholstery");
        Prop(root, "BedQuilt", new(1.64f, .10f, 1.35f), new(1.9f, .61f, -1.95f), "8e3b31", "fabric_pattern");
        Prop(root, "BedQuiltBorder", new(1.68f, .08f, .18f), new(1.9f, .62f, -1.32f), "c9b48e", "fabric_pattern");
        for (var i = 0; i < 4; i++)
            Prop(root, $"BedPillow{i}", new(.5f, .16f + i * .01f, .4f), new(1.45f + (i % 2) * .9f, .64f + (i / 2) * .16f, -3.15f), "e4ddc9", "fabric_upholstery");
        Prop(root, "BedWallCarpet", new(1.7f, 1.3f, .03f), new(.75f, 1.75f, .48f), "7a2f2a", "carpet");
        // Wardrobe on the east wall, a chest at the foot of the bed, a dresser with a mirror.
        Block(root, "BedroomWardrobe", new(.62f, 2.1f, 1.3f), new(4.66f, 1.05f, -.9f), "6e5540", "wood_furniture_interior");
        Prop(root, "WardrobeDoorSeam", new(.02f, 1.9f, .02f), new(4.34f, 1.05f, -.9f), "3e2a24", "wood");
        Block(root, "BedroomChest", new(.9f, .5f, .5f), new(1.9f, .25f, -.98f), "5f4a38", "wood_furniture_interior");
        Block(root, "BedroomDresser", new(.5f, .9f, 1.1f), new(.06f, .45f, -2.8f), "7a6148", "wood_furniture_interior");
        Prop(root, "DresserMirror", new(.03f, .8f, .6f), new(-.16f, 1.55f, -2.8f), "9fb0b0", "glass");
        Prop(root, "DresserMirrorFrame", new(.04f, .88f, .68f), new(-.18f, 1.55f, -2.8f), "5d4a38", "wood");
        Cylinder(root, "DresserVase", .06f, .22f, new(.06f, 1.01f, -2.5f), "3d6a73", "enamel", false);
        // Bedside table with a lamp, a runner and a small prayer rug.
        Block(root, "BedsideTable", new(.42f, .58f, .42f), new(3.06f, .29f, -3.1f), "7a6148", "wood_furniture_interior");
        Cylinder(root, "BedsideLampStem", .03f, .28f, new(3.06f, .72f, -3.1f), "6c573e", "wood_prop", false);
        Cylinder(root, "BedsideLampShade", .11f, .16f, new(3.06f, .93f, -3.1f), "d8b88e", "fabric_pattern", false);
        Prop(root, "BedroomRunner", new(.9f, .012f, 2.0f), new(3.35f, .006f, -1.7f), "8e3b31", "carpet");
        Prop(root, "PrayerRug", new(.7f, .012f, 1.0f), new(3.7f, .006f, -.35f), "3f5d59", "carpet");
        Prop(root, "BedroomLampCord", new(.012f,.35f,.012f), new(2f,2.465f,-1.5f), "302d29", "fabric_upholstery");
        Light(root, "BedroomBulb", new(2.0f, 2.25f, -1.5f), "d8b88e", .9f, 5.5f, shadow: true);
        Prop(root, "BedroomBulbGlass", new(.07f, .09f, .07f), new(2.0f, 2.25f, -1.5f), "f0e6c8", "glass");
        Light(root, "BedsideGlow", new(3.06f, 1.0f, -3.05f), "e8b878", .5f, 2.2f, shadow: false);
    }

    // ------------------------------------------------------------ toilet

    private static void BuildToilet(Node3D room)
    {
        var root = Group(room, "Toilet", "toilet");
        root.Position = BabaiHousePlan.Washroom;
        Prop(root, "ToiletBoardLining", new(.02f, 1.2f, 2.8f), new(4.99f, .6f, 2.0f), "b5ad98", "wood_furniture_interior");
        var bowl = new Vector3(4.2f, 0, 3.0f);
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
        Prop(root, "ToiletCistern", new(.42f, .24f, .18f), new(4.2f, 1.9f, 3.45f), "d8d6cd", "enamel");
        Prop(root, "ToiletPipe", new(.04f, 1.4f, .04f), new(4.2f, 1.15f, 3.4f), "807b70", "painted"); // VIS-095: painted sheet, dielectric
        Prop(root, "ToiletChain", new(.008f, .55f, .008f), new(4.36f, 1.55f, 3.3f), "9a958a", "iron");
        Cylinder(root, "ToiletChainPull", .02f, .07f, new(4.36f, 1.25f, 3.3f), "d8d6cd", "enamel", false);
        // Wall-mounted washstand and towel.
        Prop(root, "WashstandTank", new(.14f, .34f, .30f), new(4.86f, 1.45f, 1.5f), "b8c0bf", "enamel");
        Prop(root, "WashstandSpout", new(.08f, .06f, .04f), new(4.78f, 1.26f, 1.5f), "807b70", "iron");
        Block(root, "WashstandBasin", new(.36f, .12f, .44f), new(4.72f, .86f, 1.5f), "c9cfcc", "enamel");
        Prop(root, "ToiletTowelHook", new(.09f,.04f,.34f), new(4.94f,1.59f,2.13f), "76644f", "wood_prop");
        Prop(root, "ToiletTowel", new(.022f, .5f, .3f), new(4.9f, 1.35f, 2.13f), "b3ac9d", "cloth_towel");
        Prop(root, "ToiletPaperNail", new(.05f, .02f, .02f), new(3.28f, 1.05f, 3.0f), "3b3936", "iron");
        Prop(root, "WashroomCord", new(.012f,.35f,.012f), new(4.2f,2.465f,2f), "302d29", "fabric_upholstery");
        Light(root, "ToiletBulb", new(4.2f, 2.25f, 2.0f), "e3c79a", .6f, 3.0f, shadow: false);
        Prop(root, "ToiletBulbGlass", new(.06f, .08f, .06f), new(4.2f, 2.25f, 2.0f), "f0e6c8", "glass");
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
        Prop(root, "AtticRug", new(2.6f, .012f, 1.5f), new(3.0f, floor + .006f, 0), "8e3b31", "carpet");
        // Aidar's bed beside the stair landing: iron frame, mattress, quilt, pillow.
        Block(root, "AtticBedFrame", new(2.0f, .32f, 1.0f), new(3.85f, floor + .16f, 0), "3e3a34", "painted"); // VIS-095: painted frame, dielectric
        Prop(root, "AtticMattress", new(1.94f, .16f, .94f), new(3.85f, y0 + .38f, 0), "cfc7b0", "fabric_upholstery");
        Prop(root, "AtticQuilt", new(1.3f, .10f, .96f), new(3.4f, y0 + .5f, 0), "5f7480", "fabric_pattern");
        Prop(root, "AtticQuiltPatch", new(.3f, .012f, .3f), new(3.4f, y0 + .56f, .2f), "b98d4a", "fabric_pattern");
        Prop(root, "AtticPillow", new(.42f, .13f, .62f), new(4.6f, y0 + .5f, 0), "e4ddc9", "fabric_upholstery");
        Prop(root, "AtticBedBlanketFold", new(.5f, .09f, .94f), new(2.9f, y0 + .5f, 0), "8e3b31", "fabric_pattern");
        // Crate night table, lamp and a phone charger cable.
        Block(root, "AtticCrate", new(.5f, .47f, .5f), new(4.6f, floor + .235f, -.95f), "8a6b50", "wood_prop");
        Cylinder(root, "AtticLampStem", .03f, .22f, new(4.6f, y0 + .56f, -.95f), "6c573e", "wood_prop", false);
        Cylinder(root, "AtticLampShade", .1f, .14f, new(4.6f, y0 + .74f, -.95f), "d8b88e", "fabric_pattern", false);
        Light(root, "AtticBedLamp", new(4.5f, y0 + .85f, -.9f), "e8b878", .7f, 3.4f, shadow: false);
        // Old family things: trunks, boxes, skis, a hanging jacket, hay sheaves, a cradle.
        Block(root, "AtticTrunk", new(1.0f, .52f, .6f), new(-4.1f, floor + .26f, 2.7f), "5f4a38", "wood_furniture_interior");
        Prop(root, "AtticTrunkStrap", new(1.02f, .05f, .62f), new(-4.1f, y0 + .3f, 2.7f), "3e3a34", "iron");
        Block(root, "AtticBoxStackA", new(.6f, .52f, .5f), new(-4.3f, floor + .26f, -2.7f), "a38f68", "hay_bundle");
        Block(root, "AtticBoxStackB", new(.5f, .4f, .45f), new(-4.3f, y0 + .7f, -2.7f), "8a7a5c", "hay_bundle");
        Block(root, "AtticBoxStackC", new(.6f, .47f, .5f), new(-3.5f, floor + .235f, -2.9f), "a38f68", "hay_bundle");
        for (var i = 0; i < 2; i++)
            Prop(root, $"AtticSki{i}", new(.06f, .04f, 1.9f), new(-4.85f + i * .10f, floor + .902f, -5.12f), "8a6b50", "wood_prop").RotationDegrees = new(-70, 0, 0);
        Prop(root, "JacketHookRail", new(.52f,.045f,.04f), new(-2.9f,4.87f,-5.47f), "5d4a38", "wood_prop");
        Prop(root, "AtticJacket", new(.45f, .85f, .08f), new(-2.9f, y0 + 1.6f, -5.44f), "3f4643", "fabric_upholstery");
        for (var i = 0; i < 3; i++)
            Prop(root, $"AtticHaySheaf{i}", new(.16f, .5f, .16f), new(.15f + i * .5f, floor + 2.15f, 0), "b49a5c", "hay_bundle");
        foreach (var x in new[] { -1.525f, -.675f })
            Prop(root, "CradleRunner", new(.05f, .027f, .53f), new(x, floor+.0135f, -2.7f), "664d39", "wood_prop");
        Prop(root, "AtticTvFoot", new(.46f,.022f,.33f), new(-1.9f, floor+.011f, 2.7f), "312d2b", "plastic_abs");
        Block(root, "AtticCradle", new(.9f, .35f, .5f), new(-1.1f, y0 + .18f, -2.7f), "8a6b50", "wood_prop");
        Block(root, "AtticOldTv", new(.5f, .42f, .4f), new(-1.9f, y0 + .21f, 2.7f), "2e2c29", "plastic_abs");
        Prop(root, "AtticOldTvGlass", new(.36f, .3f, .02f), new(-1.9f, y0 + .23f, 2.5f), "3d4a4d", "glass");
        Light(root, "AtticBulb", new(-.6f, floor + 2.32f, 0), "d0c4a4", .85f, 6.5f, shadow: true);
        Prop(root, "AtticBulbGlass", new(.07f, .09f, .07f), new(-.6f, floor + 2.32f, 0), "f0e6c8", "glass");
        Prop(root, "AtticBulbCord", new(.012f, .09f, .012f), new(-.6f, floor + 2.37f, 0), "2e2c29", "fabric_upholstery");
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
