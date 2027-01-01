using System;
using Godot;

namespace Urman.Godot;

public partial class W05Controller
{
    private const string CellarWoodTexturePath = "res://assets/textures/painterly/urman_w05_v02_basecolor.png";
    private const float FloorMinX = -15.36f;
    private const float FloorMaxX = -4.94f;
    private const float FloorMinZ = 13.25f;
    private const float FloorMaxZ = 31.3f;
    private const float MidX = (FloorMinX + FloorMaxX) / 2f;
    private const float MidZ = (FloorMinZ + FloorMaxZ) / 2f;
    private const float Width = FloorMaxX - FloorMinX;
    private const float Length = FloorMaxZ - FloorMinZ;
    private StaticBody3D _floorBody = null!;
    private MeshInstance3D _floorSurface = null!;
    private CarryableProp _familyBox = null!;
    private Node3D _boxRest = null!;
    private Node3D _boxStart = null!;
    private Node3D _responseObject = null!;
    private Node3D _responseRest = null!;
    private Node3D _bichuraMount = null!;
    private Node3D _niche = null!;
    private Material _wood = null!;
    private Material _darkWood = null!;
    private Material _plaster = null!;

    private void BuildCellarWorld()
    {
        _world = new Node3D { Name = "W05World", Visible = false };
        _world.SetMeta("artAcceptance", "engineering source candidate; A-CELLAR-KIT and A-BICHURA acceptance pending");
        AddChild(_world);
        _wood = PainterlyMaterialLibrary.ForColor("947052", "wood_furniture_interior", sheltered: true);
        _darkWood = PainterlyMaterialLibrary.ForColor("705646", "wood_furniture_interior", sheltered: true);
        _plaster = PainterlyMaterialLibrary.ForColor("a19c90", "plaster_domestic", sheltered: true);
        BuildCellarFloor();
        BuildCellarStructure();
        BuildCellarTable();
        BuildCellarShelf("LeftHouseholdShelf", new Vector3(-14.84f, 0, 21.4f));
        BuildCellarShelf("RightHouseholdShelf", new Vector3(-5.46f, 0, 21.4f));
        BuildCellarBox();
        BuildCellarResponse();
        BuildCellarNiche();
        BuildCellarLightWell();
        BuildCellarThreshold();
        BuildHouseholdLighting();
        BuildCellarRouteMarkers();
    }

    private static StandardMaterial3D CellarWood(string name, string tint)
    {
        var material = new StandardMaterial3D
        {
            ResourceName = name,
            AlbedoColor = Color.FromHtml(tint),
            AlbedoTexture = ResourceLoader.Load<Texture2D>(CellarWoodTexturePath),
            Roughness = .88f,
            MetallicSpecular = .18f,
            Uv1Scale = new Vector3(.34f, .34f, 1f)
        };
        material.SetMeta("sourceTexture", CellarWoodTexturePath);
        return material;
    }

    private void BuildCellarFloor()
    {
        _floorBody = Body(_world, "W05FloorBody", new(MidX, -.1f, MidZ));
        var size = new Vector3(Width, .2f, Length);
        _floorSurface = RuralPropGeometry.Part(_floorBody, "W05FloorSurface",
            RuralPropGeometry.Box(size), Vector3.Zero, PainterlyMaterialLibrary.ForPlankedFloor("96765a"));
        _floorBody.AddChild(new CollisionShape3D { Name = "BoardSurfaceContact", Shape = new BoxShape3D { Size = size } });
    }

    private void BuildCellarStructure()
    {
        var structure = Body(_world, "SupportedTimberEnvelope", Vector3.Zero);
        var boards = PainterlyMaterialLibrary.ForColor("92816a", "wood_furniture_interior", sheltered: true);
        foreach (var side in new[] { -1, 1 })
        {
            var x = MidX + side * (Width * .5f + .09f);
            var z = MidZ + side * (Length * .5f + .09f);
            Solid(structure, $"Wall{side}", new(.18f, 3.12f, Length), new(x, 1.56f, MidZ), _plaster);
            Solid(structure, $"Gable{side}", new(Width + .36f, 3.12f, .18f), new(MidX, 1.56f, z), _plaster);
            Solid(structure, $"Skirting{side}", new(.036f, .17f, Length), new(x - side * .107f, .085f, MidZ), _darkWood);
            Solid(structure, $"EndSkirting{side}", new(Width, .17f, .036f), new(MidX, .085f, z - side * .107f), _darkWood);
            Solid(structure, $"Plate{side}", new(.18f, .23f, Length), new(x - side * .18f, 3.005f, MidZ), _darkWood);
            foreach (var post in new[] { 13.36f, 18.42f, 24.6f, 29f, 31.19f })
                Solid(structure, $"Post{side}_{post}", new(.18f, 2.89f, .20f),
                    new(x - side * .18f, 1.445f, post), _darkWood);
        }
        foreach (var z in new[] { 16, 22, 29 })
            Solid(structure, $"RoofCrossbeam{z}", new(Width, .19f, .16f), new(MidX, 3.025f, z), _darkWood);
        var beam = Body(_world, "B04CrossingBeam", new(MidX, 0, 24.6f));
        Solid(beam, "LowBeam", new(Width, .43f, .30f), new(0, 2.905f, 0), _darkWood);
        beam.SetMeta("minimumHeadroomMetres", 2.69f);

        // A real opening for the strip of daylight over the bench.
        void Ceiling(string name, float x0, float x1, float z0, float z1) =>
            Solid(structure, name, new(x1 - x0, .14f, z1 - z0), new((x0 + x1) / 2f, 3.19f, (z0 + z1) / 2f), boards, .002f);
        Ceiling("RoofNear", FloorMinX, FloorMaxX, FloorMinZ, 25.9f);
        Ceiling("RoofFar", FloorMinX, FloorMaxX, 28.4f, FloorMaxZ);
        Ceiling("RoofSlitLeft", FloorMinX, -13.9f, 25.9f, 28.4f);
        Ceiling("RoofSlitRight", -13.25f, FloorMaxX, 25.9f, 28.4f);
    }

    private void BuildCellarTable()
    {
        var table = Body(_world, "B01HouseholdTable", new Vector3(MidX, 0, 19.92f));
        BuildTableMembers(table, new Vector3(2.40f, .86f, .90f));
        BuildCellarTableWall(table);
        var ring = new MeshInstance3D
        {
            Name = "DryCupRing", Position = new Vector3(.375f, .8615f, -.16f),
            Mesh = new TorusMesh { InnerRadius = .063f, OuterRadius = .071f, Rings = 32, RingSegments = 8 },
            Scale = new Vector3(1f, .018f, 1f), MaterialOverride = RuralPropMaterials.Surface("wood", "6e4d30")
        };
        table.AddChild(ring);
        // Pale wood showing through at the edge where the box used to sit.
        RuralPropGeometry.Block(table, "WornFrontEdge", new Vector3(.35f, .013f, .007f),
            new Vector3(-.27f, .826f, -.449f), CellarWood("WornLip", "cfab83"), .002f);
        var cloth = Body(table, "FoldedHouseholdCloth", new Vector3(.77f, .869f, -.13f));
        var clothMaterial = RuralPropMaterials.Surface("curtain", "c6b7a3");
        for (var fold = 0; fold < 3; fold++)
            Solid(cloth, $"WovenFold{fold}", new Vector3(.36f, .018f, .24f), new Vector3(fold * .008f, fold * .018f, 0), clothMaterial, .007f);
    }

    private void BuildTableMembers(StaticBody3D table, Vector3 size)
    {
        Solid(table, "Top", new Vector3(size.X, .12f, size.Z), new Vector3(0, size.Y - .06f, 0), _wood);
        foreach (var x in new[] { -size.X * .5f + .17f, size.X * .5f - .17f })
        foreach (var z in new[] { -size.Z * .5f + .17f, size.Z * .5f - .17f })
            Solid(table, $"Leg{x}_{z}", new Vector3(.16f, size.Y - .12f, .16f),
                new Vector3(x, (size.Y - .12f) * .5f, z), _darkWood);
        Solid(table, "UnderTopRail", new Vector3(size.X - .25f, .22f, .08f),
            new Vector3(0, size.Y - .25f, size.Z * .5f - .12f), _darkWood);
    }

    private void BuildCellarShelf(string name, Vector3 at)
    {
        var shelf = Body(_world, name, at);
        foreach (var x in new[] { -.44f, .44f })
        foreach (var z in new[] { -2.16f, 2.16f })
            Solid(shelf, $"Upright{x}_{z}", new(.078f, 2.45f, .078f), new(x, 1.225f, z), _darkWood, .005f);
        for (var level = 0; level < 3; level++)
        {
            var y = .45f + level * .88f;
            Solid(shelf, $"Shelf{level}", new(.96f, .06f, 4.4f), new(0, y, 0), _wood, .005f);
            foreach (var z in new[] { -2.09f, 0f, 2.09f })
                Solid(shelf, $"CrossSupport{level}_{z}", new(.92f, .075f, .074f), new(0, y - .0675f, z), _darkWood);
        }
        var boxSide = at.X < MidX;
        foreach (var y in new[] { .69f, 1.5f })
            Solid(shelf, $"BackRail{y}", new(.05f, .12f, 4.25f), new(boxSide ? -.45f : .45f, y, 0), _darkWood);
        DressCellarShelf(shelf, boxSide);
    }

    private void BuildCellarBox()
    {
        _boxStart = Marker(_world, "FamilyBoxStartPose", new Vector3(MidX - .27f, .86f, 19.72f));
        _boxRest = Marker(_world, "FamilyBoxReturnedPose", new Vector3(-14.70f, 1.405f, 22f));
        var rest = Body(_world, "EmptyFamilyBoxSupport", new Vector3(-14.70f, 1.405f, 22f));
        Solid(rest, "SupportPad", new Vector3(1f, .045f, .85f), new Vector3(0, -.0225f, 0), _darkWood);
        _familyBox = CarryableProp.Create("carry-w05-family-box", "Шкатулка", CarryableProp.ItemClass.Light,
            _boxStart.Position, 0f, "d3ad77", "wood", CarryableProp.ItemKind.Crate, new Vector3(.30f, .15f, .20f));
        // Keep the canonical custody/input owner and replace only this box's generated presentation.
        foreach (var child in _familyBox.GetChildren())
        {
            _familyBox.RemoveChild(child);
            child.Free();
        }
        var body = _familyBox;
        Solid(body, "BoxBottom", new(.30f, .018f, .20f), new(0, .009f, 0), _darkWood, .003f);
        Solid(body, "Case", new(.294f, .099f, .194f), new(0, .0675f, 0), _wood, .005f);
        Solid(body, "Lid", new(.30f, .033f, .20f), new(0, .1335f, 0), _darkWood, .007f);
        var brass = RuralPropMaterials.Surface("steel", "c69d60");
        RuralPropGeometry.Block(body, "Clasp", new(.034f, .046f, .005f), new(0, .105f, -.10f), brass, .002f);
        RuralPropGeometry.Block(body, "ClaspTongue", new(.012f, .019f, .008f),
            new(0, .082f, -.102f), brass, .002f);
        RuralPropGeometry.Block(body, "WornCorner", new(.032f, .009f, .033f), new(.130f, .146f, -.081f),
            RuralPropMaterials.Surface("wood", "dbbd90"), .004f);
        _carryCoordinator = CarryCoordinator.Create([_familyBox]);
        _carryCoordinator.BoxShelf = rest;
        TryAttachCellarCarry();
    }

    private void BuildCellarResponse()
    {
        var table = Body(_world, "B04NeighbouringObjectTable", new Vector3(-9.7f, 0, 25.25f));
        BuildTableMembers(table, new Vector3(1.05f, .52f, 1.15f));
        RuralPropGeometry.Part(table, "TeaCloth", RuralPropGeometry.DrapedCloth(1.05f, 1.15f, .13f),
            new(0, .522f, 0), RuralPropMaterials.Surface("cloth", "abb69d"));
        _responseObject = Body(table, "NeighbouringWoodenCup", new Vector3(-.36f, .52f, -.15f));
        var cup = (StaticBody3D)_responseObject;
        // The family service reappears larger here. Keep the existing grip,
        // table footprint and animated handoff, with an open cup and a handle.
        var china = RuralPropModels.Cup(cup, "FamilyTeacup", Vector3.Zero);
        china.Scale = Vector3.One * 1.82f;
        china.RotationDegrees = new Vector3(0, -32f, 0);
        cup.AddChild(new CollisionShape3D
        {
            Name = "CupContact", Position = Vector3.Up * .067f,
            Shape = new CylinderShape3D { Radius = .079f, Height = .134f }
        });
        var shelf = Body(table, "ResponseCupShelf", new Vector3(.80f, 0f, .80f));
        var stool = RuralPropModels.Stool(shelf, "KitchenStool", Vector3.Zero);
        stool.Scale = Vector3.One * (.52f / .462f);
        RuralPropGeometry.AttachMemberContacts(stool, shelf);
        _responseRest = Marker(shelf, "ResponseCupPlacedPose", new Vector3(0f, .52f, 0f));
        _bichuraMount = new Node3D { Name = "BichuraMount", Position = table.Position };
        _bichuraMount.SetMeta("assetState", "original imported A-BICHURA response; runtime validates rig and clips");
        _world.AddChild(_bichuraMount);
        BuildBichuraPresentation();
    }

    private void BuildCellarNiche()
    {
        var at = new Vector3(-6.5f, 0, 27.7f);
        var shelf = Body(_world, "B06NicheShelf", at);
        foreach (var x in new[] { -1.25f, 1.25f })
            Solid(shelf, $"NicheSide{x}", new Vector3(.18f, 2.4f, 1.55f), new Vector3(x, 1.2f, 0), _darkWood);
        foreach (var y in new[] { .06f, .88f, 1.65f, 2.4f })
            Solid(shelf, $"NicheBoard{y}", new Vector3(2.65f, .12f, 1.55f), new Vector3(0, y, 0), _wood);
        Solid(shelf, "NicheBack", new Vector3(2.6f, 2.45f, .12f), new Vector3(0, 1.22f, .72f), _darkWood);
        var lining = Body(shelf, "NicheWornLining", Vector3.Zero);
        Solid(lining, "WornBase", new Vector3(1.1f, .015f, .76f), new Vector3(-.45f, .128f, -.30f),
            RuralPropMaterials.Surface("wood", "c4ad7e"), .003f);
        _niche = Marker(shelf, "ActualNicheWitness", new Vector3(-.65f, .42f, -.58f));
        _niche.SetMeta("meaning", "ordinary empty storage niche; the real family spool remains outside the photo world");
        foreach (var stack in new[] { -.47f, .15f })
        for (var level = 0; level < (stack < 0 ? 3 : 2); level++)
            Solid(shelf, $"Towel{stack}_{level}", new(.50f, .053f, .35f),
                new(stack + level * .012f, 1.7365f + level * .053f, -.46f + level * .01f),
                PainterlyMaterialLibrary.ForColor(level % 2 == 0 ? "899b8d" : "d6ceaf", "cloth_towel", sheltered: true), .019f);
    }

    private void BuildCellarLightWell()
    {
        var frame = Body(_world, "B05DaylightBoards", Vector3.Zero);
        foreach (var x in new[] { -13.96f, -13.19f })
            Solid(frame, $"LightOpeningEdge{x}", new(.12f, .18f, 2.65f), new(x, 3.03f, 27.15f), _darkWood);
        var bench = Body(_world, "B05RestBench", new(-14.89f, 0, 27.15f));
        var seat = RuralPropModels.SlattedBench(bench, "Seat", Vector3.Zero, 90f, 1.85f, .46f, .42f);
        RuralPropGeometry.AttachMemberContacts(seat, bench);
    }

    private void BuildCellarThreshold()
    {
        var frame = Body(_world, "B07HomeThreshold", new(MidX, 0, 31f));
        foreach (var x in new[] { -.66f, .66f })
            Solid(frame, $"ThresholdPost{x}", new(.16f, 2.29f, .24f), new(x, 1.145f, 0), _darkWood);
        Solid(frame, "ThresholdLintel", new(1.54f, .16f, .25f), new(0, 2.37f, 0), _darkWood);
        Solid(frame, "ThresholdSill", new(1.16f, .035f, .24f), new(0, .0175f, 0), _wood);
        var paint = PainterlyMaterialLibrary.ForColor("56746d", "wood_furniture_interior", sheltered: true);
        Solid(frame, "Door", new(1.16f, 2.25f, .07f), new(0, 1.16f, .045f), paint);
        foreach (var y in new[] { .54f, 1.61f })
            Solid(frame, $"RaisedPanel{y}", new(.88f, .77f, .04f), new(0, y, -.01f), paint);
        var brass = RuralPropMaterials.Surface("metal", "b39661");
        RuralPropGeometry.Tube(frame, "Handle", new(.46f, 1f, -.04f), new(.46f, 1f, -.115f), .04f, brass);
        Marker(frame, "ReturnWitness", new(.41f, 1.12f, -.12f));
    }

    private void BuildCellarRouteMarkers()
    {
        (string From, string To)[] links = [("B00", "B01"), ("B01", "B02"), ("B01", "B03"),
            ("B02", "B04"), ("B03", "B04"), ("B04", "B05"), ("B04", "B06"), ("B05", "B07"), ("B06", "B07")];
        var routes = new Node3D { Name = "PassportWalkingLinks" };
        _world.AddChild(routes);
        foreach (var (from, to) in links)
        {
            var route = Marker(routes, from + "_" + to, Vector3.Zero);
            route.SetMeta("bidirectional", true);
            route.SetMeta("fromAnchor", $"Anchors/{from}");
            route.SetMeta("toAnchor", $"Anchors/{to}");
            route.SetMeta("minimumRouteWidthMetres", 1.5f);
            route.SetMeta("contactPolicy", "continuous visible supported board floor; no portal or invisible traversal floor");
        }
    }

    private static StaticBody3D Body(Node3D parent, string name, Vector3 at)
    {
        var body = new StaticBody3D { Name = name, Position = at, CollisionLayer = 1u, CollisionMask = 1u };
        body.SetMeta("footstepSurface", "wood");
        parent.AddChild(body);
        return body;
    }

    private static Marker3D Marker(Node3D parent, string name, Vector3 at)
    {
        var marker = new Marker3D { Name = name, Position = at };
        parent.AddChild(marker);
        return marker;
    }

    private static void Solid(StaticBody3D parent, string name, Vector3 size, Vector3 at, Material material, float bevel = .012f)
    {
        var mesh = RuralPropGeometry.Block(parent, name, size, at, material, bevel);
        parent.AddChild(new CollisionShape3D { Name = name + "Contact", Position = at,
            Shape = mesh.Mesh!.CreateConvexShape() });
    }
}
