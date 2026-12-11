using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public static partial class StyleBenchmarkInteriorFactory
{
    private static IEnumerable<Action> BuildNewBabaiHouseInteriorJobs(Node3D room)
    {
        var interior = new Node3D { Name = "NewBabaiHouseInterior" };
        room.AddChild(interior);
        void Floor(string name, float x0, float x1, float z0, float z1, float top)
            => Block(interior, name, new(x1-x0, BabaiHousePlan.Slab, z1-z0),
                new((x0+x1)*.5f, top-BabaiHousePlan.Slab*.5f, (z0+z1)*.5f), "7a4634", "wood_floor_planked");
        yield return () =>
        {
            Floor("GroundFloor", BabaiHousePlan.West, BabaiHousePlan.East, BabaiHousePlan.Back, BabaiHousePlan.Front, 0);
            Floor("EntryFloorJoint", DoorX-DoorWidth*.5f, DoorX+DoorWidth*.5f, BabaiHousePlan.Front, BabaiHousePlan.WallFront+.1f, 0);
        };
        foreach (var level in new[] { BabaiHousePlan.Storey, BabaiHousePlan.Loft })
            yield return () =>
            {
                Floor("FloorWest"+level, BabaiHousePlan.West, BabaiHousePlan.ShaftWest, BabaiHousePlan.Back, BabaiHousePlan.Front, level);
                Floor("FloorLanding"+level, BabaiHousePlan.ShaftWest, BabaiHousePlan.East, BabaiHousePlan.Back, BabaiHousePlan.StairEnd, level);
                Floor("FloorSouth"+level, BabaiHousePlan.ShaftWest, BabaiHousePlan.East, BabaiHousePlan.ShaftSouth, BabaiHousePlan.Front, level);
            };
        void Partition(string name, bool alongX, float plane, float start, float end,
            float floor, float door = float.NaN, float width = 1.1f)
        {
            var wall = new Node3D { Name = name, Position = Vector3.Up * floor };
            interior.AddChild(wall);
            var holes = float.IsNaN(door) ? Array.Empty<Opening>()
                : new[] { new Opening(door, width, 0, 2.25f) };
            WallRun(wall, "Partition", alongX, plane, start, end, BabaiHousePlan.Headroom, .12f,
                holes, "d5c9ae", "plaster_domestic");
            if (!float.IsNaN(door)) DoorCasing(wall, "PassageTrim", alongX, plane, door, width, 2.25f, .16f);
        }
        // A straight view from the threshold to the hearth and family table.
        // The narrow old dead strip west of the stove is now an accessible
        // larder off the boot room, with its own ventilating sash.
        yield return () => Partition("ZalEast", false, 4f, BabaiHousePlan.ZalBack, BabaiHousePlan.Front, 0, 2.75f, 1.30f);
        yield return () => Partition("ZalBack", true, BabaiHousePlan.ZalBack, BabaiHousePlan.West, 4f, 0, 1.55f, 1.25f);
        yield return () => Partition("ZalWest", false, BabaiHousePlan.ZalWest, BabaiHousePlan.ZalBack, BabaiHousePlan.LobbyBack, 0);
        yield return () => Partition("SeniHeader", true, BabaiHousePlan.LobbyBack, BabaiHousePlan.ZalWest,
            BabaiHousePlan.LobbyEast, 0, BabaiHousePlan.LobbyAxis, BabaiHousePlan.LobbyPassage);
        yield return () => Partition("SeniReturn", false, BabaiHousePlan.LobbyEast, BabaiHousePlan.LobbyBack,
            BabaiHousePlan.Front, 0);
        yield return () => BuildBabaiSeni(interior);
        yield return () => Partition("ToiletWest", false, 2.2f, BabaiHousePlan.Back, -3.8f, 0, -5.4f, 1f);
        yield return () => Partition("ToiletEast", false, 4.05f, BabaiHousePlan.Back, BabaiHousePlan.ZalBack, 0);
        yield return () => Partition("ToiletSouth", true, -3.8f, 2.2f, 4.05f, 0);
        yield return () => Partition("BedroomEast", false, .08f, BabaiHousePlan.Back, -3.25f, BabaiHousePlan.Storey);
        yield return () => Partition("BedroomSouth", true, -3.25f, BabaiHousePlan.West, .08f, BabaiHousePlan.Storey, -2.7f, 1.2f);
        yield return () => Partition("UpperHallEast", false, 3.42f, -.5f, BabaiHousePlan.Front, BabaiHousePlan.Storey);
        yield return () => Partition("UpperFamilyRoom", false, -1.6f, -3.25f, BabaiHousePlan.Front, BabaiHousePlan.Storey, -1.55f, 1.25f);
        yield return () => FinishHouseRooms(interior);
        yield return () => DressNewBabaiFamilyRoom(interior);
        yield return () => BuildNewBabaiStairFlight(interior, 0);
        yield return () => BuildNewBabaiStairFlight(interior, BabaiHousePlan.Storey);
        // Guard the open shaft, leaving a full side-entry bay beside the low
        // treads. The .30 m strip at the south facade is not a turning landing.
        foreach (var level in new[] { BabaiHousePlan.Storey, BabaiHousePlan.Loft })
            yield return () =>
            {
                var last = level == BabaiHousePlan.Loft ? BabaiHousePlan.ShaftSouth : 2.30f;
                const float first = BabaiHousePlan.StairEnd;
                const float railX = BabaiHousePlan.ShaftWest + .03f;
                var guard = new StaticBody3D { Name = "ShaftGuard"+level, CollisionLayer = 1, CollisionMask = 0 };
                interior.AddChild(guard);
                var rails = new List<(Vector3 Size, Vector3 Centre)>();
                rails.Add((new(.055f,.06f,last-first), new(railX,level+.96f,(first+last)*.5f)));
                int bays = Mathf.CeilToInt((last-first)/.22f);
                for (var i=0; i<=bays; i++)
                    rails.Add((new(.035f,.93f,.035f), new(railX,level+.465f,Mathf.Lerp(first,last,(float)i/bays))));
                StairTimber(guard, "Balustrade", rails, "765842");
            };
        yield return () =>
        {
            FirstPersonController.SealedInteriorVolume = point =>
            {
                if (!GodotObject.IsInstanceValid(room) || !room.IsInsideTree()) return false;
                var p = room.ToLocal(point);
                return p.X > BabaiHousePlan.West && p.X < BabaiHousePlan.East
                    && p.Z > BabaiHousePlan.Back && p.Z < BabaiHousePlan.WallFront + .1f && p.Y > -.4f && p.Y < BabaiHousePlan.Ridge;
            };
            room.SetMeta("houseRooms", "seni|larder|zal|kitchen|toilet|linen|upper-bedroom|upper-hall|reading-room|inhabited-attic");
            room.SetMeta("houseWingPolicy", "one physical house; two full stair flights; legacy underground retired");
        };
    }

    private static void BuildBabaiSeni(Node3D interior)
    {
        var seni = Group(interior, "Seni", "entrance-and-cold-store");
        var contacts = new StaticBody3D { Name = "SeniContacts", CollisionLayer = 1, CollisionMask = 0 };
        seni.AddChild(contacts);
        var bench = RuralPropModels.Bench(seni, "ChangingBench", new(-4.42f, 0, 3.14f), 180, 1.30f, false);
        RuralPropGeometry.AttachMemberContacts(bench, contacts);
        Cylinder(seni,"SeniCeilingRose",.09f,.068f,new(DoorX,2.60f,2.34f),"554637","wood_prop",false);
        Cylinder(seni,"SeniCeilingGlass",.11f,.125f,new(DoorX,2.51f,2.34f),"e3d8ba","enamel",false);
        Light(seni,"SeniBulb",new(DoorX,2.45f,2.34f),"e3c697",.74f,3.2f,shadow:false);
        // Keep the walk from the exit to the family table clear. Wet shoes
        // stay on a tray below the seat; the runner starts after the sill.
        Prop(seni, "DoorRunner", new(1.09f, .012f, 1.32f), new(DoorX, .006f, 2.43f), "4a625e", "carpet");
        var stripes = new List<(Vector3 Size, Vector3 Centre)>();
        foreach (var end in new[] { -1, 1 })
        foreach (var distance in new[] { .49f, .55f, .58f })
            stripes.Add((new(1.075f, .004f, distance == .49f ? .035f : .012f), new(DoorX, .013f, 2.43f + end * distance)));
        BatchedRoomDetail(seni, "RunnerBorders", stripes, .0006f, "b69f78", "cloth");
        Prop(seni, "ShoeTray", new(.82f, .025f, .40f), new(-4.42f, .0125f, 3.10f), "433f37", "plastic_abs");
        var shoes = new List<(Vector3 Size, Vector3 Centre)>();
        foreach (var x in new[] { -4.70f, -4.54f, -4.31f, -4.15f })
            shoes.Add((new(.125f, .095f, .28f), new(x, .073f, 3.08f)));
        BatchedRoomDetail(seni, "WorkShoes", shoes, .032f, "453f37", "fabric_upholstery");
        if (!VillageSeason.Summer)
        {
            var boot = RuralPropGeometry.Lathe("FeltBoot", [new(.061f, 0), new(.053f, .075f),
                new(.069f, .21f), new(.058f, .21f), new(.044f, .075f), new(0, .04f)], 12);
            var felt = PainterlyMaterialLibrary.ForColor("665b4c", "fabric_upholstery", sheltered:true);
            foreach (var x in new[] { -4.70f, -4.54f })
                RuralPropGeometry.Part(seni, "BootShaft", boot, new(x, .09f, 3.16f), felt);
        }

        // Two open shelves below the original wall cupboard. All jars stand
        // on the boards; the 1.14 m passage to the north end stays usable.
        var shelving = new List<(Vector3 Size, Vector3 Centre)>();
        foreach (var x in new[] { -5.20f, -4.26f })
        foreach (var z in new[] { -3.46f, -3.07f })
            shelving.Add((new(.048f, 1.12f, .048f), new(x, .56f, z)));
        foreach (var y in new[] { .18f, .63f, 1.10f })
            shelving.Add((new(1.02f, .04f, .46f), new(-4.73f, y, -3.265f)));
        BatchedRoomDetail(seni, "PantryShelves", shelving, .006f, "715744", "wood_furniture_interior");
        Collider(seni, "PantryContact", new(1.02f, 1.12f, .46f), new(-4.73f, .56f, -3.265f));
        for (var i = 0; i < 5; i++)
            Jar(seni, "Preserves" + i, new(-5.09f + .18f*i, .65f, -3.19f), i % 2 == 0 ? "754135" : "94804a");
        foreach (var x in new[] { -4.95f, -4.51f })
            Prop(seni, "StorageTin", new(.36f, .24f, .32f), new(x, .32f, -3.27f), "8d8771", "painted");
        for (var i = 0; i < 3; i++)
            Prop(seni, "FoldedLinen", new(.50f - .02f*i, .053f, .35f), new(-4.85f, 1.1465f + i*.053f, -3.27f),
                i == 1 ? "899b8d" : "d6ceaf", "cloth_towel");
    }

    private static void BatchedRoomDetail(Node3D room, string name, List<(Vector3 Size, Vector3 Centre)> pieces,
        float bevel, string color, string surface)
    {
        var part = RuralPropGeometry.Part(room, name, WingFurnitureTimber(pieces, bevel), Vector3.Zero,
            PainterlyMaterialLibrary.ForColor(color, surface, sheltered:true));
        part.VisibilityRangeEnd = 24;
    }

    private static void FinishHouseRooms(Node3D interior)
    {
        foreach (var floor in new[] { 0f, BabaiHousePlan.Storey })
        {
            var boards = new List<(Vector3 Size, Vector3 Centre)>();
            var soffit = new List<(Vector3 Size, Vector3 Centre)>();
            var ceiling = floor + BabaiHousePlan.Headroom;
            // Keep the actual stairwell opening in the limewashed underside.
            void Ceiling(float left, float right, float back, float front)
                => soffit.Add((new(right-left, .012f, front-back), new((left+right)*.5f, ceiling-.004f, (back+front)*.5f)));
            Ceiling(BabaiHousePlan.West, BabaiHousePlan.ShaftWest, BabaiHousePlan.Back, BabaiHousePlan.Front);
            Ceiling(BabaiHousePlan.ShaftWest, BabaiHousePlan.East, BabaiHousePlan.Back, BabaiHousePlan.StairEnd);
            Ceiling(BabaiHousePlan.ShaftWest, BabaiHousePlan.East, BabaiHousePlan.ShaftSouth, BabaiHousePlan.Front);
            foreach (var y in new[] { floor + .05f, ceiling - .05f })
            {
                void Rail(float start, float end, float z)
                    => boards.Add((new(end-start, .10f, .05f), new((start+end)*.5f, y, z)));
                Rail(BabaiHousePlan.West, BabaiHousePlan.East, BabaiHousePlan.Back + .025f);
                if (y < .10f)
                {
                    Rail(BabaiHousePlan.West, DoorX - .75f, BabaiHousePlan.Front - .025f);
                    Rail(DoorX + .75f, BabaiHousePlan.East, BabaiHousePlan.Front - .025f);
                }
                else Rail(BabaiHousePlan.West, BabaiHousePlan.East, BabaiHousePlan.Front - .025f);
                foreach (var x in new[] { BabaiHousePlan.West + .025f, BabaiHousePlan.East - .025f })
                    boards.Add((new(.05f, .10f, BabaiHousePlan.Depth-.10f), new(x, y, BabaiHousePlan.CentreZ)));
            }
            BatchedRoomDetail(interior, "PaintedSkirtingAndCornice"+floor, boards, .004f, "78624c", "wood_furniture_interior");
            BatchedRoomDetail(interior, "LimewashedCeilings"+floor, soffit, .001f, "e6dcc1", "plaster_domestic");
        }
    }

    private static void DressNewBabaiFamilyRoom(Node3D interior)
    {
        var furnishings = new Node3D { Name = "UpperFamilyRoomFurniture", Position = new(0,BabaiHousePlan.Storey,0) };
        interior.AddChild(furnishings);
        var contacts = new StaticBody3D { Name="FurnitureContacts", CollisionLayer=1, CollisionMask=0 };
        furnishings.AddChild(contacts);
        var table = RuralPropModels.Desk(furnishings,"ReadingTable",new(-3.8f,0,-.7f),0,1.6f,.8f,.76f);
        RuralPropGeometry.AttachMemberContacts(table,contacts);
        foreach (var (at,yaw) in new[] { (new Vector3(-3.8f,0,.25f),0f), (new Vector3(-3.8f,0,-1.65f),180f) })
            RuralPropGeometry.AttachMemberContacts(RuralPropModels.Chair(furnishings,"ReadingChair",at,yaw),contacts);
        RuralPropGeometry.AttachMemberContacts(RuralPropModels.Bench(furnishings,"WindowBench",new(-3.8f,0,2.55f),0,2.4f,false),contacts);
        Prop(furnishings,"WovenRunner",new(2.9f,.014f,2.7f),new(-3.8f,.008f,-.7f),"645244","carpet");
        // Books face the room from a shallow shelf on the existing hall wall;
        // window arcs and the route between the stair and bedroom stay clear.
        foreach (var y in new[] { .15f,.72f,1.29f,1.86f })
            Block(furnishings,"BookcaseShelf",new(.28f,.035f,1.2f),new(3.18f,y,2.4f),"71543d","wood_furniture_interior");
        foreach (var z in new[] { 1.78f,3.02f })
            Block(furnishings,"BookcaseSide",new(.28f,1.86f,.04f),new(3.18f,.95f,z),"71543d","wood_furniture_interior");
        var covers = new[] { "4d6266", "786146", "754a41" };
        for (var colour = 0; colour < covers.Length; colour++)
        {
            var spines = new List<(Vector3 Size, Vector3 Centre)>();
            for (var row = 0; row < 3; row++)
            for (var book = 0; book < 15; book++)
            {
                if ((row + book + book/4) % covers.Length != colour) continue;
                var height = .245f + ((book + 3*row) % 5) * .019f;
                spines.Add((new(.20f, height, .048f), new(3.15f, .1675f + row*.57f + height*.5f,
                    1.84f + book*.056f + (book >= 8 ? .18f : 0))));
            }
            BatchedRoomDetail(furnishings, "BookSpines"+colour, spines, .003f, covers[colour], "cloth");
        }
        Cylinder(furnishings,"ReadingCord",.009f,.27f,new(-3.8f,2.50f,.25f),"3b3936","iron",false);
        var shade = RuralPropGeometry.Lathe("ReadingShade", [new(.033f, .15f), new(.055f, .10f),
            new(.18f, .02f), new(.18f, 0), new(.16f, 0), new(.038f, .10f)], 16);
        RuralPropGeometry.Part(furnishings,"ReadingShade",shade,new(-3.8f,2.24f,.25f),
            PainterlyMaterialLibrary.ForColor("c2b896","enamel",sheltered:true));
        // A book left open on the family table. No invented text.
        var paper = PainterlyMaterialLibrary.ForColor("d4cbae","paper",sheltered:true);
        foreach (var side in new[] { -1, 1 })
            RuralPropGeometry.Part(furnishings, "ReadingPages", RuralPropGeometry.BevelBox(new(.155f,.023f,.225f),.006f),
                new(-3.80f+side*.078f,.777f,-.58f), paper, new(0,0,-side*4f));
        Light(furnishings,"ReadingRoomLight",new(-3.8f,2.25f,.25f),"e5c99b",.65f,5.5f,shadow:false);
    }

    // Each run is a single visual batch per finish, with exact individual
    // solid members. Gaps remain open for sightlines and object placement.
    private static void StairTimber(StaticBody3D body, string name, List<(Vector3 Size, Vector3 Centre)> parts, string color)
    {
        RuralPropGeometry.Part(body, name, WingFurnitureTimber(parts, .004f), Vector3.Zero,
            PainterlyMaterialLibrary.ForColor(color, "wood_furniture_interior", sheltered:true));
        for (var i=0; i<parts.Count; i++)
            body.AddChild(new CollisionShape3D { Name=name+i, Shape=new BoxShape3D { Size=parts[i].Size },
                Position=parts[i].Centre });
    }

    private static void BuildNewBabaiStairFlight(Node3D parent, float floor)
    {
        var stairs = new StaticBody3D { Name = "StairsFrom"+floor, Position = Vector3.Up*floor,
            CollisionLayer = 1, CollisionMask = 0 };
        stairs.SetMeta("collisionOwner", "house-interior-architecture");
        parent.AddChild(stairs);
        const float rise=BabaiHousePlan.Storey/BabaiHousePlan.StairCount, tread=BabaiHousePlan.StairTread;
        const float high = BabaiHousePlan.StairEnd, low = BabaiHousePlan.StairStart;
        // The side landing bridges the east corridor to the first tread. The
        // narrow strip at the front wall alone can't accommodate a capsule.
        var steps = new List<(Vector3 Size, Vector3 Centre)>();
        var joinery = new List<(Vector3 Size, Vector3 Centre)>();
        for (var i=0;i<BabaiHousePlan.StairCount;i++)
        {
            var top=(i+1)*rise; var z=low-(i+.5f)*tread;
            steps.Add((new(1.15f,.045f,tread),new(BabaiHousePlan.StairX,top-.0225f,z)));
            joinery.Add((new(1.15f,rise-.045f,.025f),
                new(BabaiHousePlan.StairX,i*rise+(rise-.045f)*.5f,z+tread*.5f-.0125f)));
        }
        steps.Add((new(1.175f,rise,.80f), new(4.6875f,rise*.5f,3.10f)));
        var wood=PainterlyMaterialLibrary.ForColor("5d4a38","wood_prop",sheltered:true);
        foreach (var x in new[] { 5.32f,6.38f })
        {
            RuralPropGeometry.Tube(stairs,"Stringer"+x,new(x,.025f,low),new(x,BabaiHousePlan.Storey-.13f,high),.065f,wood);
            var first=x<5.8f?4:0;
            for(var i=first;i<BabaiHousePlan.StairCount;i+=2)
                joinery.Add((new(.035f,.88f,.035f),
                    new(x,(i+1)*rise+.44f,low-(i+.5f)*tread)));
            var a=new Vector3(x,(first+1)*rise+.90f,low-(first+.5f)*tread);
            var b=new Vector3(x,BabaiHousePlan.Storey+.90f,high+tread*.5f);
            var rail=RuralPropGeometry.Tube(stairs,"Handrail"+x,a,b,.032f,wood);
            stairs.AddChild(new CollisionShape3D { Name="HandrailContact"+x, Transform=rail.Transform,
                Shape=new CylinderShape3D { Radius=.032f, Height=a.DistanceTo(b) } });
        }
        StairTimber(stairs, "Tread", steps, "98754f");
        StairTimber(stairs, "StairJoinery", joinery, "765842");
    }
}
