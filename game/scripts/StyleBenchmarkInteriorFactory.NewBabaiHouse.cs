using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Urman.Godot;

public static partial class StyleBenchmarkInteriorFactory
{
    private const float ZalEastWall = 4f;
    private const float StairDoorWidth = 1.30f, StairDoor = BabaiHousePlan.StairStart + StairDoorWidth * .5f;
    private const float KitchenDoor = BabaiHousePlan.KitchenDoor;
    private const float KitchenDoorWidth = BabaiHousePlan.KitchenDoorWidth;
    private const float PartitionHalf = .06f;

    private static IEnumerable<Action> BuildNewBabaiHouseInteriorJobs(Node3D room)
    {
        var interior = new Node3D { Name = "NewBabaiHouseInterior" };
        room.AddChild(interior);
        var opaquePanels = new List<Vector3>(192);
        // Only use the solid pieces returned by WallRun and Floor. The
        // doorways and the two stair openings never get an occlusion plane.
        void Panel(StaticBody3D body, Transform3D parent, Vector3 u, Vector3 v)
        {
            if (body.GetNodeOrNull<MeshInstance3D>("Visible") is not { Visible: true, Mesh: { } mesh } part
                || !body.Visible || part.Transparency > 0 || part.MaterialOverlay is not null
                || !PainterlyMaterialLibrary.UsesSharedShadowMaterial(part.GetActiveMaterial(0))) return;
            var bounds = mesh.GetAabb().Grow(-.018f); // stay within the 15 mm corner bevel
            var half = bounds.Size * .5f;
            if (half.Dot(u) <= 0 || half.Dot(v) <= 0) return;
            var local = parent * body.Transform * part.Transform;
            var c = local * bounds.GetCenter();
            var a = local.Basis * (u * half);
            var b = local.Basis * (v * half);
            opaquePanels.Add(c-a-b); opaquePanels.Add(c+a-b); opaquePanels.Add(c+a+b);
            opaquePanels.Add(c-a-b); opaquePanels.Add(c+a+b); opaquePanels.Add(c-a+b);
        }

        void Floor(string name, float x0, float x1, float z0, float z1, float top)
        {
            var slab = Block(interior, name, new(x1-x0, BabaiHousePlan.Slab, z1-z0),
                new((x0+x1)*.5f, top-BabaiHousePlan.Slab*.5f, (z0+z1)*.5f), "7a4634", "wood_floor_planked");
            Panel(slab, Transform3D.Identity, Vector3.Right, Vector3.Back);
        }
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
            WallRun(wall, "Partition", alongX, plane, start, end, BabaiHousePlan.Headroom, PartitionHalf * 2,
                holes, floor == 0 ? "e2d5b9" : "d5c9ae", "plaster_domestic");
            foreach (var piece in wall.GetChildren())
                if (piece is StaticBody3D solid)
                    Panel(solid, wall.Transform, alongX ? Vector3.Right : Vector3.Back, Vector3.Up);
            if (!float.IsNaN(door)) DoorCasing(wall, "PassageTrim", alongX, plane, door, width, 2.25f, .16f);
        }
        // A straight view from the threshold to the hearth and family table.
        // The narrow old dead strip west of the stove is now an accessible
        // larder off the boot room, with its own ventilating sash.
        yield return () => Partition("ZalEast", false, ZalEastWall, BabaiHousePlan.ZalBack, BabaiHousePlan.Front, 0, StairDoor, StairDoorWidth);
        yield return () => Partition("ZalBack", true, BabaiHousePlan.ZalBack, BabaiHousePlan.West, ZalEastWall, 0, KitchenDoor, KitchenDoorWidth);
        yield return () => Partition("ZalWest", false, BabaiHousePlan.ZalWest, BabaiHousePlan.ZalBack, BabaiHousePlan.LobbyBack, 0);
        yield return () => Partition("SeniHeader", true, BabaiHousePlan.LobbyBack, BabaiHousePlan.ZalWest,
            BabaiHousePlan.LobbyEast, 0, BabaiHousePlan.LobbyAxis, BabaiHousePlan.LobbyPassage);
        yield return () => Partition("SeniReturn", false, BabaiHousePlan.LobbyEast, BabaiHousePlan.LobbyBack,
            BabaiHousePlan.Front, 0);
        yield return () => BuildBabaiSeni(interior);
        yield return () => FinishBabaiGroundFloor(interior);
        yield return () => HangBabaiDaybedCarpet(interior);
        // The washroom and the sitting room share a single solid wall.
        yield return () => Partition("ToiletWest", false, BabaiHousePlan.WashroomWest, BabaiHousePlan.Back,
            BabaiHousePlan.ZalBack, 0, BabaiHousePlan.WashroomDoorZ, 1f);
        yield return () => Partition("ToiletEast", false, 4.05f, BabaiHousePlan.Back, BabaiHousePlan.ZalBack, 0);
        yield return () => Partition("BedroomEast", false, .08f, BabaiHousePlan.Back, -3.25f, BabaiHousePlan.Storey);
        yield return () => Partition("BedroomSouth", true, -3.25f, BabaiHousePlan.West, .08f, BabaiHousePlan.Storey, -2.7f, 1.2f);
        yield return () => Partition("UpperHallEast", false, 3.42f, -.5f, BabaiHousePlan.Front, BabaiHousePlan.Storey);
        yield return () => Partition("UpperFamilyRoom", false, -1.6f, -3.25f, BabaiHousePlan.Front, BabaiHousePlan.Storey, -1.55f, 1.25f);
        yield return () =>
        {
            if (opaquePanels.Count == 0) return;
            var occluder = new ArrayOccluder3D();
            occluder.SetArrays(opaquePanels.ToArray(), Enumerable.Range(0, opaquePanels.Count).ToArray());
            // The exterior remains visible in other interior scenes. These
            // panels must instead follow the room's visibility and transform.
            interior.AddChild(new OccluderInstance3D { Name = "InteriorOccluder", Occluder = occluder });
        };
        yield return () => FinishHouseRooms(interior);
        yield return () => DressNewBabaiFamilyRoom(interior);
        yield return () => BuildBabaiSewingRoom(interior);
        var stringer = BabaiCutStringer();
        // A shared cut profile keeps the passage below the high end open.
        var stringerContact = stringer.CreateTrimeshShape();
        yield return () => BuildNewBabaiStairFlight(interior, 0, stringer, stringerContact);
        yield return () => BuildNewBabaiStairFlight(interior, BabaiHousePlan.Storey, stringer, stringerContact);
        foreach (var level in new[] { BabaiHousePlan.Storey, BabaiHousePlan.Loft })
            yield return () => GuardBabaiStairLanding(interior, level);
        yield return () =>
        {
            FitBabaiSoftRooms(interior);
            FirstPersonController.SealedInteriorVolume = point =>
            {
                if (!GodotObject.IsInstanceValid(room) || !room.IsInsideTree()) return false;
                var p = room.ToLocal(point);
                return p.X > BabaiHousePlan.West && p.X < BabaiHousePlan.East
                    && p.Z > BabaiHousePlan.Back && p.Z < BabaiHousePlan.WallFront + .1f && p.Y > -.4f && p.Y < BabaiHousePlan.Ridge;
            };
            room.SetMeta("houseRooms", "seni|larder|zal|kitchen|toilet|linen|upper-bedroom|upper-hall|reading-room|sewing-room|inhabited-attic");
            room.SetMeta("houseWingPolicy", "one physical house; two full stair flights; legacy underground retired");
        };
    }

    private static void AttachAndBatchFurniture(Node3D item, StaticBody3D contacts)
    {
        // Keep each solid and the air between the legs before merging the visual parts.
        RuralPropGeometry.AttachMemberContacts(item, contacts);
        BatchFixedFittings(item);
    }

    private static void BuildBabaiSeni(Node3D interior)
    {
        var seni = Group(interior, "Seni", "entrance-and-cold-store");
        var contacts = new StaticBody3D { Name = "SeniContacts", CollisionLayer = 1, CollisionMask = 0 };
        seni.AddChild(contacts);
        var bench = RuralPropModels.Bench(seni, "ChangingBench", new(-4.42f, 0, 3.14f), 180, 1.30f, false);
        AttachAndBatchFurniture(bench, contacts);
        var rose = RuralPropGeometry.Lathe("SeniCeilingRose",
            [new(0,0), new(.094f,0), new(.105f,.014f), new(.106f,.038f), new(.14f,.053f), new(.14f,.067f), new(0,.067f)], 20);
        var glass = RuralPropGeometry.Lathe("SeniMilkGlass",
            [new(0,0), new(.07f,.009f), new(.122f,.037f), new(.135f,.075f), new(.125f,.10f), new(.092f,.12f), new(.085f,.14f)], 20);
        RuralPropGeometry.Part(seni,"SeniCeilingRose",rose,new(DoorX,2.563f,2.34f),
            PainterlyMaterialLibrary.ForColor("554637","wood_prop",sheltered:true));
        RuralPropGeometry.Part(seni,"SeniCeilingGlass",glass,new(DoorX,2.43f,2.34f),
            PainterlyMaterialLibrary.ForColor("e3d8ba","enamel",sheltered:true));
        Light(seni,"SeniBulb",new(DoorX,2.45f,2.34f),"e3c697",.74f,3.2f,shadow:false);
        BuildBabaiPegRail(seni);
        // Keep the walk from the exit to the family table clear. Wet shoes
        // stay on a tray below the seat; the runner starts after the sill.
        Prop(seni, "DoorRunner", new(1.09f, .012f, 1.72f), new(DoorX, .006f, 2.35f), "4a625e", "cloth");
        var stripes = new List<(Vector3 Size, Vector3 Centre)>();
        foreach (var end in new[] { -1, 1 })
        {
            foreach (var distance in new[] { .66f, .72f, .76f })
                stripes.Add((new(1.075f, .003f, distance == .66f ? .035f : .012f), new(DoorX, .013f, 2.35f + end * distance)));
            stripes.Add((new(.016f, .003f, 1.28f), new(DoorX + end * .50f, .013f, 2.35f)));
            for (var i = 0; i < 32; i++)
                stripes.Add((new(.020f, .004f, .04f + .004f * (i % 3)), new(DoorX - .496f + i*.032f, .004f, 2.35f + end*.878f)));
        }
        BatchedRoomDetail(seni, "RunnerBorders", stripes, .0006f, "b69f78", "cloth");
        Prop(seni, "ShoeTray", new(.82f, .025f, .40f), new(-4.42f, .0125f, 3.10f), "433f37", "plastic_abs");
        var uppers = new List<(Vector3 Size, Vector3 Centre)>();
        var soles = new List<(Vector3 Size, Vector3 Centre)>();
        foreach (var x in new[] { -4.70f, -4.54f, -4.31f, -4.15f })
        {
            var z = x < -4.4f ? 3.08f : 3.105f;
            soles.Add((new(.124f, .022f, .29f), new(x, .036f, z)));
            uppers.Add((new(.119f, .074f, .236f), new(x, .084f, z-.02f)));
            uppers.Add((new(.114f, .095f, .129f), new(x, .094f, z+.068f)));
        }
        BatchedRoomDetail(seni, "WorkShoes", uppers, .035f, "53473b", "fabric_upholstery");
        BatchedRoomDetail(seni, "WorkSoles", soles, .010f, "393733", "plastic_abs");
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

    private static void BuildBabaiPegRail(Node3D seni)
    {
        // The narrow return is solid. The bench opposite is below an inward-opening sash.
        var rack = new Node3D { Name = "PegRail", Position = new(BabaiHousePlan.LobbyEast - PartitionHalf, 0, 2.37f),
            RotationDegrees = new(0, -90, 0) };
        seni.AddChild(rack);
        BatchedRoomDetail(rack, "HatShelf",
            [(new(1.40f,.16f,.034f), new(0,1.76f,.017f)), (new(1.46f,.03f,.195f), new(0,1.855f,.0975f)),
             (new(.034f,.23f,.135f), new(-.624f,1.725f,.097f)), (new(.034f,.23f,.135f), new(.624f,1.725f,.097f))],
            .004f, "765037", "wood_furniture_interior");
        var peg = RuralPropGeometry.Lathe("SeniPeg",
            [new(.024f,0), new(.023f,.015f), new(.013f,.02f), new(.014f,.083f), new(.025f,.09f), new(.024f,.103f), new(0,.11f)], 10);
        using var pegs = new SurfaceTool();
        pegs.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i < 4; i++)
            pegs.AppendFrom(peg, 0, new Transform3D(new Basis(Vector3.Right, Mathf.DegToRad(78)), new(-.48f+i*.32f,1.752f,.033f)));
        RuralPropGeometry.Part(rack, "TurnedPegs", pegs.Commit(), Vector3.Zero,
            PainterlyMaterialLibrary.ForColor("ba8956", "wood_prop", sheltered:true));
        var linen = PainterlyMaterialLibrary.ForColor("d4bd96", "cloth_towel", sheltered:true);
        RuralPropGeometry.Part(rack, "WorkApron", BabaiHangingTextile(.55f, .98f, gathered:true),
            new(-.16f,1.779f,.106f), PainterlyMaterialLibrary.ForColor("697c78","fabric_upholstery",sheltered:true));
        RuralPropGeometry.Part(rack, "FoldedScarfBack", BabaiHangingTextile(.19f, .72f, gathered:true),
            new(.466f,1.78f,.081f), linen, new(0,0,-4));
        RuralPropGeometry.Part(rack, "FoldedScarfFront", BabaiHangingTextile(.18f, .48f, gathered:true),
            new(.491f,1.78f,.12f), linen, new(0,0,5));
    }

    // Both textiles face into the room from a solid wall. A single hook pulls
    // the folds together. The heavy palas sags only between its five fixings.
    private static ArrayMesh BabaiHangingTextile(float width, float height, bool gathered)
    {
        const int columns = 32, rows = 10;
        using var cloth = new SurfaceTool();
        cloth.Begin(Mesh.PrimitiveType.Triangles);
        void Vertex(int i, int j)
        {
            float u = (float)i / columns, v = (float)j / rows;
            float fold = Mathf.Sin((u * 4f + .11f * v) * Mathf.Tau);
            float spread = gathered ? .085f + .915f * (1f - Mathf.Exp(-6f * v)) : 1f;
            float sag = gathered ? v * (.018f * fold + .04f * (u-.5f)) : .012f * Mathf.Pow(Mathf.Sin(u * 4f * Mathf.Pi), 2f);
            float depth = gathered ? spread * .015f * fold : v * (.005f * fold + .007f * v);
            // The palas carries one full pattern. The loose pieces use
            // metre UVs so the scarf and apron have the same weave density.
            cloth.SetUV(gathered ? new(u * width, v * height) : new(u, v));
            cloth.AddVertex(new((u-.5f)*spread*width, -v*height-sag, depth));
        }
        for (var y = 0; y < rows; y++)
        for (var x = 0; x < columns; x++)
        {
            Vertex(x,y); Vertex(x+1,y); Vertex(x+1,y+1);
            Vertex(x,y); Vertex(x+1,y+1); Vertex(x,y+1);
        }
        cloth.Index();
        cloth.GenerateNormals();
        return cloth.Commit();
    }

    private static void HangBabaiDaybedCarpet(Node3D interior)
    {
        const float x = ZalEastWall - PartitionHalf;
        var batten = new List<(Vector3 Size, Vector3 Centre)> { (new(.034f,.056f,2.28f), new(x-.017f,2.24f,.45f)) };
        for (var i = 0; i <= 4; i++)
            batten.Add((new(.018f,.036f,.026f), new(x-.04f,2.222f,-.63f+i*.54f)));
        BatchedRoomDetail(interior, "DaybedCarpetBatten", batten, .003f, "694833", "wood_furniture_interior");
        RuralPropGeometry.Part(interior, "DaybedWallPalas", BabaiHangingTextile(2.16f, 1.17f, gathered:false),
            new(x-.036f,2.23f,.45f), PainterlyMaterialLibrary.ForHeroCarpet("988e80"), new(0,-90,0));
    }

    private static void BatchedRoomDetail(Node3D room, string name, List<(Vector3 Size, Vector3 Centre)> pieces,
        float bevel, string color, string surface, float range = 24f)
    {
        // A single chamfer catches the light on long narrow trim. Reserve the
        // denser rounded edges for soft objects that change silhouette.
        using var batch = new SurfaceTool();
        batch.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var (size, centre) in pieces)
            batch.AppendFrom(bevel > .006f ? RuralPropGeometry.BevelBox(size, bevel) : RuralPropGeometry.ChamferBox(size, bevel),
                0, new Transform3D(Basis.Identity, centre));
        var part = RuralPropGeometry.Part(room, name, batch.Commit(), Vector3.Zero,
            PainterlyMaterialLibrary.ForColor(color, surface, sheltered:true));
        // A draw batch can span opposite walls. Keep each member's local
        // footprint for placement queries inside that otherwise empty span.
        var members = new Vector3[pieces.Count * 2];
        for (int i = 0; i < pieces.Count; i++)
        {
            members[2*i] = pieces[i].Centre - pieces[i].Size * .5f;
            members[2*i+1] = pieces[i].Size;
        }
        part.SetMeta("roomMemberBounds", members);
        part.VisibilityRangeEnd = range;
    }

    private static void FinishBabaiGroundFloor(Node3D interior)
    {
        const float west = BabaiHousePlan.ZalWest + PartitionHalf, east = ZalEastWall - PartitionHalf;
        const float back = BabaiHousePlan.ZalBack + PartitionHalf, lobby = BabaiHousePlan.LobbyBack;
        const float returnWall = BabaiHousePlan.LobbyEast, front = BabaiHousePlan.Front;
        const float ceiling = BabaiHousePlan.Headroom - .01f;
        var walnut = new List<(Vector3 Size, Vector3 Centre)>();
        var honey = new List<(Vector3 Size, Vector3 Centre)>();
        var painted = new List<(Vector3 Size, Vector3 Centre)>();
        var edges = new List<(Vector3 Size, Vector3 Centre)>();
        static Vector3 Axis(bool alongX, float along, float y, float across) =>
            alongX ? new(along,y,across) : new(across,y,along);

        void Lining(bool alongX, float plane, int inward, float a, float b, bool seni = false, bool exterior = false)
        {
            // Stop below the window stools. Use the existing perimeter skirting
            // on the outside walls and join the new runs to the door plinths.
            float length = b - a, mid = (a+b)*.5f, top = exterior ? .64f : seni ? .98f : .84f;
            Vector3 At(float along, float y, float depth) => Axis(alongX, along, y, plane + inward*depth);
            Vector3 Size(float span, float height, float depth) => Axis(alongX, span, height, depth);
            if (seni)
            {
                int count = Mathf.CeilToInt(length/.135f);
                float pitch = length/count;
                for (int i = 0; i < count; i++)
                    painted.Add((Size(pitch,top-.10f,.021f), At(a+(i+.5f)*pitch,(top+.10f)*.5f,.010f)));
            }
            else
            {
                float pitch = (top-.10f)/4;
                for (int i = 0; i < 4; i++)
                    honey.Add((Size(length,pitch,.024f), At(mid,.10f+(i+.5f)*pitch,.0115f)));
            }
            if (!exterior) walnut.Add((Size(length,.10f,.038f), At(mid,.05f,.019f)));
            walnut.Add((Size(length,.037f,.043f), At(mid,top+.0185f,.0215f)));
            edges.Add((Size(length,.013f,.030f), At(mid,top-.0065f,.015f)));
        }

        Lining(false, returnWall-PartitionHalf, -1, lobby+PartitionHalf, front, seni:true);
        Lining(false, BabaiHousePlan.West, 1, lobby, front-.05f, seni:true, exterior:true);
        Lining(true, front, -1, BabaiHousePlan.West+.05f, DoorX-.75f, seni:true, exterior:true);
        Lining(true, lobby+PartitionHalf, 1, BabaiHousePlan.ZalWest,
            BabaiHousePlan.LobbyAxis-BabaiHousePlan.LobbyPassage*.5f-.08f, seni:true);
        Lining(false, returnWall+PartitionHalf, 1, lobby, front);
        Lining(true, front, -1, returnWall+PartitionHalf, east, exterior:true);
        Lining(false, east, -1, back, StairDoor-StairDoorWidth*.5f-.08f);
        Lining(true, back, 1, west, KitchenDoor-KitchenDoorWidth*.5f-.08f);
        Lining(true, back, 1, KitchenDoor+KitchenDoorWidth*.5f+.08f, east);
        // The middle of this partition is the stove's bare plaster backing.
        Lining(false, west, 1, back, StoveAnchor.Z-1f);
        Lining(false, west, 1, StoveAnchor.Z+1f, lobby-PartitionHalf);

        void OpeningTrim(bool alongX, float plane, float centre, float width)
        {
            Vector3 At(float along, float y, float depth) => Axis(alongX, centre+along, y, plane+depth);
            Vector3 Size(float span, float height, float depth) => Axis(alongX, span, height, depth);
            // Profile the existing 80 mm architraves, keeping the clear width
            // and the continuous collision floor underneath the worn saddles.
            foreach (int side in new[] { -1, 1 })
            {
                float edge = side*width*.5f;
                walnut.Add((Size(.08f,.165f,.198f), At(edge+side*.04f,.0825f,0)));
                painted.Add((Size(.046f,2.085f,.176f), At(edge+side*.043f,1.2075f,0)));
                edges.Add((Size(.012f,2.085f,.182f), At(edge+side*.012f,1.2075f,0)));
            }
            painted.Add((Size(width+.16f,.064f,.176f), At(0,2.29f,0)));
            walnut.Add((Size(width+.176f,.039f,.20f), At(0,2.346f,0)));
            edges.Add((Size(width+.16f,.012f,.182f), At(0,2.256f,0)));
            walnut.Add((Size(width,.008f,.17f), At(0,.004f,0)));
            honey.Add((Size(width-.022f,.005f,.119f), At(0,.0095f,0)));
        }
        OpeningTrim(true, lobby, BabaiHousePlan.LobbyAxis, BabaiHousePlan.LobbyPassage);
        OpeningTrim(true, BabaiHousePlan.ZalBack, KitchenDoor, KitchenDoorWidth);
        OpeningTrim(false, ZalEastWall, StairDoor, StairDoorWidth);

        // The return carries the lower beam above the entrance. Short joists
        // land against it on either side, leaving the stovepipe and cord clear.
        walnut.Add((new(.16f,.18f,front-back), new(returnWall,ceiling-.09f,(front+back)*.5f)));
        walnut.Add((new(returnWall-.08f-west,.18f,.155f), new((west+returnWall-.08f)*.5f,ceiling-.09f,lobby)));
        foreach (float z in new[] { -2.77f, -1.02f, .73f, 2.48f })
        {
            if (z < lobby) honey.Add((new(returnWall-.08f-west,.108f,.117f), new((west+returnWall-.08f)*.5f,ceiling-.054f,z)));
            honey.Add((new(east-returnWall-.08f,.108f,.117f), new((east+returnWall+.08f)*.5f,ceiling-.054f,z)));
        }
        BatchedRoomDetail(interior,"ZalTimberAndSills",walnut,.005f,"60412f","wood_furniture_interior");
        BatchedRoomDetail(interior,"HoneyBoardsAndJoists",honey,.004f,"b38253","wood_furniture_interior");
        BatchedRoomDetail(interior,"SeniOilPaint",painted,.003f,"527977","wood_painted_trim");
        BatchedRoomDetail(interior,"WornMouldingEdges",edges,.002f,"bd9c6d","wood_furniture_interior");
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

    internal static readonly Vector3 ReadingBookcase = new(-1.83f, 0, 1.10f);
    internal static readonly Vector3 ReadingPages = new(-3.80f, .777f, -.58f);

    private static void DressReadingBook(Node3D room)
    {
        // The two boards lie on the laminate. The paper curls toward the
        // spine, with a cloth bookmark left at the reader's edge.
        var book = new Node3D { Name = "OpenDictionary", Position = ReadingPages, RotationDegrees = new(0, -6, 0) };
        room.AddChild(book);
        var cover = PainterlyMaterialLibrary.ForColor("425851","cloth",sheltered:true);
        var ivory = PainterlyMaterialLibrary.ForColor("e1d4b8","paper",sheltered:true);
        RuralPropGeometry.Block(book,"Boards",new(.334f,.006f,.238f),new(0,-.014f,0),cover,.002f);
        using var sheets = new SurfaceTool();
        sheets.Begin(Mesh.PrimitiveType.Triangles);
        const int steps = 18;
        Vector3 Page(int i, int side, float z)
        {
            var t = i/(float)steps;
            float y = .008f+.016f*Mathf.Sin(Mathf.Pi*Mathf.Pow(t,.53f))-.003f*t;
            return new(side*(.001f+.158f*t),y,z);
        }
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            foreach (var v in new[]{a,b,c,a,c,d})
            {
                sheets.SetUV(new(v.X+.16f,v.Z+.116f+v.Y*.2f));
                sheets.AddVertex(v);
            }
        }
        const float depth = .114f;
        foreach (var side in new[]{-1,1})
        {
            for (int i=0;i<steps;i++)
            {
                int left = side>0 ? i : i+1, right = side>0 ? i+1 : i;
                var a = Page(left,side,-depth);
                var b = Page(right,side,-depth);
                var c = Page(right,side,depth);
                var d = Page(left,side,depth);
                Quad(a,b,c,d);
                Quad(b,a,a with { Y=-.011f },b with { Y=-.011f });
                Quad(d,c,c with { Y=-.011f },d with { Y=-.011f });
            }
            var back = Page(steps,side,depth*side);
            var front = Page(steps,side,-depth*side);
            Quad(back,front,front with { Y=-.011f },back with { Y=-.011f });
        }
        sheets.Index();
        sheets.GenerateNormals();
        RuralPropGeometry.Part(book,"ReadingPages",sheets.Commit(),Vector3.Zero,ivory);
        var ribbon = PainterlyMaterialLibrary.ForColor("924634","cloth",sheltered:true);
        RuralPropGeometry.Block(book,"Ribbon",new(.009f,.001f,.063f),new(.044f,-.004f,.127f),ribbon,.0003f);
        RuralPropGeometry.Block(book,"RibbonEnd",new(.009f,.001f,.043f),new(.044f,-.007f,.154f),
            ribbon,.0003f,new(17,0,0));
    }

    private static void DressNewBabaiFamilyRoom(Node3D interior)
    {
        var furnishings = new Node3D { Name = "UpperFamilyRoomFurniture", Position = new(0,BabaiHousePlan.Storey,0) };
        interior.AddChild(furnishings);
        var contacts = new StaticBody3D { Name="FurnitureContacts", CollisionLayer=1, CollisionMask=0 };
        furnishings.AddChild(contacts);
        var table = RuralPropModels.Desk(furnishings,"ReadingTable",new(-3.8f,0,-.7f),0,1.6f,.8f,.76f);
        AttachAndBatchFurniture(table, contacts);
        foreach (var (at,yaw) in new[] { (new Vector3(-3.8f,0,.25f),0f), (new Vector3(-3.8f,0,-1.65f),180f) })
            AttachAndBatchFurniture(RuralPropModels.Chair(furnishings,"ReadingChair",at,yaw), contacts);
        AttachAndBatchFurniture(RuralPropModels.Bench(furnishings,"WindowBench",new(-3.8f,0,2.55f),0,2.4f,false), contacts);
        Prop(furnishings,"WovenRunner",new(2.9f,.014f,2.7f),new(-3.8f,.008f,-.7f),"645244","carpet");
        // The shelf faces the table on the reading-room side of the partition.
        // Leave the opening to the landing and the window bench unobstructed.
        var shelves = new Node3D { Name = "ReadingBookcase", Position = ReadingBookcase };
        furnishings.AddChild(shelves);
        foreach (var y in new[] { .15f,.72f,1.29f,1.86f })
            Block(shelves,"BookcaseShelf",new(.28f,.035f,1.2f),new(0,y,0),"71543d","wood_furniture_interior");
        foreach (var z in new[] { -.62f,.62f })
            Block(shelves,"BookcaseSide",new(.28f,1.88f,.04f),new(0,.94f,z),"71543d","wood_furniture_interior");
        var covers = new[] { "4d6266", "786146", "754a41" };
        for (var colour = 0; colour < covers.Length; colour++)
        {
            var spines = new List<(Vector3 Size, Vector3 Centre)>();
            for (var row = 0; row < 3; row++)
            for (var book = 0; book < 15; book++)
            {
                if ((row + book + book/4) % covers.Length != colour) continue;
                var height = .245f + ((book + 3*row) % 5) * .019f;
                spines.Add((new(.20f, height, .048f), new(-.03f, .1675f + row*.57f + height*.5f,
                    -.56f + book*.056f + (book >= 8 ? .18f : 0))));
            }
            BatchedRoomDetail(shelves, "BookSpines"+colour, spines, .003f, covers[colour], "cloth");
        }
        Cylinder(furnishings,"ReadingCord",.009f,.27f,new(-3.8f,2.50f,.25f),"3b3936","iron",false);
        var shade = RuralPropGeometry.Lathe("ReadingShade", [new(.033f, .15f), new(.055f, .10f),
            new(.18f, .02f), new(.18f, 0), new(.16f, 0), new(.038f, .10f)], 16);
        RuralPropGeometry.Part(furnishings,"ReadingShade",shade,new(-3.8f,2.24f,.25f),
            PainterlyMaterialLibrary.ForColor("c2b896","enamel",sheltered:true));
        DressReadingBook(furnishings);
        Light(furnishings,"ReadingRoomLight",new(-3.8f,2.25f,.25f),"e5c99b",.65f,5.5f,shadow:false);
    }

    // Each run is a single visual batch per finish, with exact individual
    // solid members. Gaps remain open for sightlines and object placement.
    private static void StairTimber(StaticBody3D body, string name, List<(Vector3 Size, Vector3 Centre)> parts,
        string color, int spindleStart = int.MaxValue)
    {
        BatchedRoomDetail(body, name, spindleStart < parts.Count ? parts.GetRange(0,spindleStart) : parts,
            .004f, color, "wood_furniture_interior", range:0);
        if (spindleStart < parts.Count)
        {
            // Same footprint and spacing as the original square contacts.
            var spindle = RuralPropGeometry.Lathe("BabaiBaluster",
                [new(.0175f,0), new(.0175f,.14f), new(.012f,.16f), new(.012f,.22f),
                 new(.0175f,.24f), new(.016f,.27f), new(.011f,.34f), new(.015f,.62f),
                 new(.0175f,.72f), new(.012f,.75f), new(.012f,.80f), new(.0175f,.82f), new(.0175f,1f)], 8);
            using var batch = new SurfaceTool();
            batch.Begin(Mesh.PrimitiveType.Triangles);
            for (int i = spindleStart; i < parts.Count; i++)
            {
                var (size, centre) = parts[i];
                batch.AppendFrom(spindle, 0, new Transform3D(Basis.Identity.Scaled(new(1,size.Y,1)), centre-Vector3.Up*(size.Y*.5f)));
            }
            RuralPropGeometry.Part(body, name+"Spindles", batch.Commit(), Vector3.Zero,
                PainterlyMaterialLibrary.ForColor("826043","wood_furniture_interior",sheltered:true));
        }
        // Identical boards and spindles are consecutive in each batch.
        BoxShape3D? shape = null;
        for (var i=0; i<parts.Count; i++)
        {
            if (shape is null || parts[i].Size != parts[i-1].Size)
                shape = new BoxShape3D { Size = parts[i].Size };
            body.AddChild(new CollisionShape3D { Name=name+i, Shape=shape, Position=parts[i].Centre });
        }
    }

    private static void GuardBabaiStairLanding(Node3D interior, float level)
    {
        // Fix both ends to the slab, not the void beyond its edge. At the
        // middle storey the corridor returns to the foot of the next flight.
        // On the loft the exposed short side needs its own return to the wall.
        const float west = BabaiHousePlan.ShaftWest - .045f;
        const float south = BabaiHousePlan.ShaftSouth + .045f;
        const float north = BabaiHousePlan.StairEnd + BabaiHousePlan.StairTread * .5f;
        const float east = BabaiHousePlan.East - .045f;
        var guard = new StaticBody3D { Name = "ShaftGuard"+level, Position = Vector3.Up*level,
            CollisionLayer = 1, CollisionMask = 0 };
        guard.SetMeta("collisionOwner", "house-interior-architecture");
        interior.AddChild(guard);
        var rails = new List<(Vector3 Size, Vector3 Centre)>();
        var spindles = new List<(Vector3 Size, Vector3 Centre)>();
        void Post(float x, float z) => rails.Add((new(.074f,1.04f,.074f), new(x,.52f,z)));
        void Span(Vector3 start, Vector3 end)
        {
            var axis = end-start;
            var centre = (start+end)*.5f;
            var length = axis.Length()-.074f;
            foreach (float y in new[] { .033f, .966f })
                rails.Add((axis.X == 0 ? new(.064f,.066f,length) : new(length,.066f,.064f), centre+Vector3.Up*y));
            var bays = Mathf.CeilToInt(axis.Length()/.135f);
            for (var i=1; i<bays; i++)
                spindles.Add((new(.035f,.867f,.035f), start+axis*((float)i/bays)+Vector3.Up*.4995f));
        }

        Post(west,north);
        Post(west,south);
        Span(new(west,0,north),new(west,0,south));
        if (level == BabaiHousePlan.Loft)
        {
            Post(east,south);
            Span(new(west,0,south),new(east,0,south));
        }
        var firstSpindle = rails.Count;
        rails.AddRange(spindles);
        StairTimber(guard, "Balustrade", rails, "594132", firstSpindle);
    }

    private const float StairHeaderDepth = .095f, StairStringerDepth = .165f, StairBoard = .045f;

    private static ArrayMesh BabaiCutStringer()
    {
        const float rise = BabaiHousePlan.StairRise, tread = BabaiHousePlan.StairTread;
        const float half = .0435f;
        using var stock = new SurfaceTool();
        stock.Begin(Mesh.PrimitiveType.Triangles);
        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            if ((b-a).Cross(c-a).Dot(normal)>0) (b,d) = (d,b);
            void Point(Vector3 p)
            {
                stock.SetNormal(normal);
                stock.SetUV(normal.X != 0 ? new(p.Z,p.Y) : new(p.X,normal.Y != 0 ? p.Z : p.Y));
                stock.AddVertex(p);
            }
            Point(a); Point(b); Point(c); Point(a); Point(c); Point(d);
        }
        for (int i = 0; i < BabaiHousePlan.StairCount; i++)
        {
            // House each riser into a notch and seat the full tread on the
            // horizontal cut. Only the underside follows the pitch.
            bool last = i == BabaiHousePlan.StairCount-1;
            float front = BabaiHousePlan.StairStart - i*tread - .025f;
            float back = last ? BabaiHousePlan.StairEnd+StairHeaderDepth : front-tread;
            float top = (i+1)*rise-StairBoard, previous = Mathf.Max(0, i*rise-StairBoard);
            float foot = Mathf.Max(0, previous-StairStringerDepth), heel = Mathf.Max(0, top-StairStringerDepth);
            foreach (float x in new[] { -half, half })
                Face(new(x,foot,front),new(x,heel,back),new(x,top,back),new(x,top,front),Vector3.Right*Mathf.Sign(x));
            Face(new(-half,top,front),new(half,top,front),new(half,top,back),new(-half,top,back),Vector3.Up);
            Face(new(-half,foot,front),new(half,foot,front),new(half,heel,back),new(-half,heel,back),
                new Vector3(0,back-front,foot-heel).Normalized());
            Face(new(-half,previous,front),new(half,previous,front),new(half,top,front),new(-half,top,front),Vector3.Back);
            if (last) Face(new(-half,heel,back),new(half,heel,back),new(half,top,back),new(-half,top,back),Vector3.Forward);
        }
        return stock.Commit();
    }

    private static void BuildNewBabaiStairFlight(Node3D parent, float floor, ArrayMesh stringer, Shape3D stringerContact)
    {
        var stairs = new StaticBody3D { Name = "StairsFrom"+floor, Position = Vector3.Up*floor,
            CollisionLayer = 1, CollisionMask = 0 };
        stairs.SetMeta("collisionOwner", "house-interior-architecture");
        parent.AddChild(stairs);
        const float rise = BabaiHousePlan.StairRise, tread = BabaiHousePlan.StairTread;
        const float high = BabaiHousePlan.StairEnd, low = BabaiHousePlan.StairStart;
        const float width = BabaiHousePlan.StairWidth, axis = BabaiHousePlan.StairX;
        const float riser = rise-StairBoard;
        var steps = new List<(Vector3 Size, Vector3 Centre)>();
        var joinery = new List<(Vector3 Size, Vector3 Centre)>();
        var lips = new List<(Vector3 Size, Vector3 Centre)>();
        for (var i=0; i<BabaiHousePlan.StairCount; i++)
        {
            var top = (i+1)*rise;
            var front = low-i*tread;
            steps.Add((new(width,StairBoard,tread),new(axis,top-StairBoard*.5f,front-tread*.5f)));
            joinery.Add((new(width,riser,.025f),new(axis,top-StairBoard-riser*.5f,front-.0125f)));
            lips.Add((new(width-.012f,.029f,.018f),new(axis,top-.019f,front+.003f)));
        }

        // Both cut stringers end against the same full-width trimmer. The
        // last tread bears on it and meets the landing at exactly floor level.
        joinery.Add((new(width,StairStringerDepth,StairHeaderDepth),
            new(axis,BabaiHousePlan.Storey-StairBoard-StairStringerDepth*.5f,high+StairHeaderDepth*.5f)));
        var wood = PainterlyMaterialLibrary.ForColor("523a2a","wood_prop",sheltered:true);
        var sides = new[] { BabaiHousePlan.ShaftWest+.12f, BabaiHousePlan.East-.12f };
        foreach (var x in sides)
        {
            RuralPropGeometry.Part(stairs,"Stringer"+x,stringer,new(x,0,0),wood);
            stairs.AddChild(new CollisionShape3D { Name="StringerContact"+x, Shape=stringerContact, Position=new(x,0,0) });
            var a = new Vector3(x,rise+.91f,low-tread*.5f);
            var b = new Vector3(x,BabaiHousePlan.Storey+.91f,high+tread*.5f);
            foreach (var end in new[] { a,b })
                joinery.Add((new(.074f,1.02f,.074f),end-Vector3.Up*.40f));
            var rail = RuralPropGeometry.Tube(stairs,"Handrail"+x,a,b,.032f,wood);
            stairs.AddChild(new CollisionShape3D { Name="HandrailContact"+x, Transform=rail.Transform,
                Shape=new CylinderShape3D { Radius=.032f, Height=a.DistanceTo(b) } });
        }
        var firstSpindle = joinery.Count;
        foreach (var x in sides)
            for (var i=1; i<BabaiHousePlan.StairCount-1; i++)
                joinery.Add((new(.035f,.885f,.035f),
                    new(x,(i+1)*rise+.4425f,low-(i+.5f)*tread)));
        StairTimber(stairs, "Tread", steps, "956745");
        StairTimber(stairs, "StairJoinery", joinery, "82978a", firstSpindle);
        BatchedRoomDetail(stairs, "RoundedNosing", lips, .008f, "bb9060", "wood_furniture_interior");
    }
}
