using System;
using Godot;

namespace Urman.Godot;

public partial class W03Controller
{
    private void BuildH05OrchardEdge()
    {
        // Both wings grow out of the panel's own end posts. The far wing
        // bends away from the turn into H06, with a second way round the
        // window between its sill (x 31.5) and the last picket (x 33.55).
        var panel = _world.GetNode<StaticBody3D>("H05CameraStudyFence").Position;
        var window = _world.GetNode<Node3D>("H06WindowFrame");
        var wood = PainterlyMaterialLibrary.ForColor("856b51", "wood_fence_vertical", sheltered: true);
        var grass = new SummerVerge();
        var random = new Random(3056);
        void Wing(string name, Vector2 start, Vector2 end, float height = 1.15f, bool sharedStartPost = true)
        {
            BuildHouseFenceRun(name, start, end, height, wood, sharedStartPost);
            var side = (end - start).Normalized().Orthogonal();
            var length = start.DistanceTo(end);
            for (float s = .17f; s < length; s += .13f + random.NextSingle() * .24f)
            {
                var centre = start.Lerp(end, s / length) + side * (.74f * random.NextSingle() - .36f);
                for (int i = 0; i < 4; i++)
                {
                    var p = centre + Vector2.FromAngle(random.NextSingle() * Mathf.Tau) * (.36f * random.NextSingle());
                    if (HouseWalkRouteDistance(p) < 1.03f) continue;
                    var root = new Vector3(p.X, HouseGroundHeightAt(p.X, p.Y), p.Y);
                    grass.Add(random, root, .18f + .30f * random.NextSingle(), .46f * random.NextSingle());
                }
            }
        }

        var corner = new Vector2(33.55f, 44.15f);
        Wing("OrchardSouthPickets", new(panel.X, panel.Z - .82f), new(30.85f, 32.8f));
        Wing("OrchardSplay", new(panel.X, panel.Z + .82f), corner);
        Wing("OrchardWindowPickets", corner, new(corner.X, window.Position.Z));

        // Use the actual gate plane, set back from H08's interaction marker.
        // The rails meet the oak posts. Leave a cart-width gap on each side
        // before the fence turns back towards the trees inside the garden.
        var gate = _world.GetNode<Node3D>("H08ReturnFrame").Transform;
        Vector2 AtGate(float across, float depth = 0f)
        {
            var p = gate * new Vector3(across, 0f, depth);
            return new Vector2(p.X, p.Z);
        }
        Wing("ReturnWestPickets", AtGate(-1.18f), AtGate(-4.04f), .96f);
        Wing("ReturnEastPickets", AtGate(1.18f), AtGate(4.79f), 1.02f);
        Wing("ReturnWestOrchard", AtGate(-6.54f), AtGate(-12.2f, -1.65f), .96f, sharedStartPost: false);
        Wing("ReturnEastOrchard", AtGate(7.14f), AtGate(11.25f, -2.35f), 1.02f, sharedStartPost: false);
        for (int i = 0; i < 16; i++)
        {
            var x = window.Position.X + (i % 2 == 0 ? 1f : -1f) * (1.14f + random.NextSingle() * .42f);
            var z = window.Position.Z - .18f - random.NextSingle() * .17f;
            grass.Add(random, new(x, HouseGroundHeightAt(x, z), z), .17f + .18f * random.NextSingle(), .26f);
        }
        grass.Plant(_world, "OrchardUndergrowth");
        BuildH05OrchardTrees(gate);
        BuildH06TimberReturns(window, corner);
    }

    private void BuildH05OrchardTrees(Transform3D gate)
    {
        // One batch of branches and one of leaves for the whole orchard.
        // Leave the opposite, house-facing half of the photographer's field
        // clear. The only fruit the player can pick out belongs to H04.
        var trees = new StaticBody3D { Name = "H05Orchard", CollisionLayer = 1u, CollisionMask = 1u };
        _world.AddChild(trees);
        using var crown = new OrchardCrown(3506);
        void Tree(float x, float z, float size, float yaw)
        {
            var root = new Vector3(x, HouseGroundHeightAt(x, z), z);
            var frame = new Basis(Vector3.Up, yaw);
            Vector3 At(float dx, float dy, float dz) => root + frame * new Vector3(dx, dy, dz) * size;
            var fork = At(.12f, 1.89f, -.06f);
            var heart = At(-.21f, 3.03f, .18f);
            crown.Bough((root - Vector3.Up * .13f, .31f * size), (At(.03f, .44f, 0), .195f * size),
                (fork, .16f * size), (heart, .088f * size));
            var trunk = fork - root;
            trees.AddChild(new CollisionShape3D
            {
                Shape = new CylinderShape3D { Radius = .18f * size, Height = trunk.Length() },
                Transform = new(new Basis(new Quaternion(Vector3.Up, trunk.Normalized())), (root + fork) * .5f)
            });

            for (int i = 0; i < 5; i++)
            {
                var axis = Vector2.FromAngle(i * 2.4f);
                var rise = 2.72f + i * .26f;
                var origin = i < 3 ? fork : heart;
                var elbow = At(axis.X * .85f, rise, axis.Y * .85f);
                var end = At(axis.X * 1.49f, rise + .22f, axis.Y * 1.49f);
                crown.Bough((origin, .094f * size), (origin.Lerp(elbow, .48f) + Vector3.Up * .14f, .072f * size),
                    (elbow, .052f));
                crown.Spray(elbow, end, At(axis.X * 1.86f, rise - .21f, axis.Y * 1.86f));
                if (!GraphicsQuality.Low || i % 2 == 0)
                    crown.Spray(elbow, At(axis.X - axis.Y * .53f, rise + .54f, axis.Y + axis.X * .53f),
                        At(axis.X - axis.Y * .91f, rise + .38f, axis.Y + axis.X * .91f));
            }
            crown.Spray(heart, At(-.26f, 3.72f, .32f), At(.27f, 4.12f, .54f));
        }
        Tree(32.96f, 38.56f, 1.18f, .37f);
        Tree(37.24f, 34.15f, .91f, 2.54f);
        Tree(35.39f, 44.27f, .87f, 1.78f);
        Tree(37.04f, 49.98f, 1.29f, 3.67f);
        Tree(32.72f, 56.74f, 1.02f, .98f);
        // Continue the orchard behind the opposite fence, keeping the
        // photographed tree and chair alone in the opening.
        Tree(-33.9f, 32.8f, 1.14f, .6f);
        Tree(-35.6f, 38.2f, 1.34f, 2.8f);
        Tree(-32.8f, 44.9f, .98f, 4.3f);
        Tree(19.7f, 23.1f, .97f, 1.7f);
        Tree(24.4f, 27.2f, 1.24f, 3.9f);
        Tree(26.3f, 21.8f, 1.04f, .2f);
        // Stagger the crowns either side of the fence. Keep the low sun
        // on the print and both side openings clear down to the ground.
        void GateTree(float across, float depth, float size, float yaw)
        {
            var p = gate * new Vector3(across, 0f, depth);
            Tree(p.X, p.Z, size, yaw);
        }
        GateTree(-3.68f, -2.18f, 1.23f, 2.9f);
        GateTree(3.32f, 2.35f, .99f, .64f);
        GateTree(8.87f, -3.84f, 1.14f, 4.1f);
        crown.Publish(trees, OrchardLeaves(), 0f);
    }

    private static void BuildH06TimberReturns(Node3D window, Vector2 fenceCorner)
    {
        var body = window.GetNode<StaticBody3D>("H06TimberWallBody");
        var roof = body.GetNode<MeshInstance3D>("LeanToRoofBoard").Transform;
        using var cladding = new SurfaceTool();
        cladding.Begin(Mesh.PrimitiveType.Triangles);
        void Board(Vector3 size, Vector3 at) => cladding.AppendFrom(RuralPropGeometry.InteriorBox(size), 0,
            new Transform3D(Basis.Identity, at));

        // Underside of the 8-degree roof at its actual depth along the rake.
        static float Top(float z) => 3.35f + (z + .22f) * .14054f - .0656f;
        Board(new(2.69f, .34f, .15f), new(0, 3.145f, 0));
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < 3; i++)
                Board(new(.117f, 1.405f, .065f), new(side * (.82f + i * .116f), 1.702f, -.092f));
            for (int i = 0; i < 5; i++)
            {
                var z = .197f + i * .14f;
                var h = Top(z) + .008f;
                Board(new(.095f, h, .141f), new(side * 1.264f, h * .5f, z));
            }
            AddBoxContact(body, side < 0 ? "WestReturn" : "EastReturn",
                new(.095f, 3.33f, .70f), new(side * 1.264f, 1.665f, .477f));
        }
        var height = Top(.863f);
        for (int i = -8; i <= 8; i++)
            Board(new(.155f, height, .086f), new(.154f * i, height * .5f, .863f));
        AddBoxContact(body, "RearBoarding", new(2.62f, height, .086f), new(0, height * .5f, .863f));

        // Continue the last two fence posts up to the eaves. Both original
        // paths round the window stay open, with no new footprint on the ground.
        var end = fenceCorner.X - window.Position.X;
        var run = window.Position.Z - fenceCorner.Y;
        var front = -run / Mathf.CeilToInt(run / 2f);
        using var joinery = new SurfaceTool();
        joinery.Begin(Mesh.PrimitiveType.Triangles);
        void Beam(Vector3 size, Vector3 at, Basis? axes = null) =>
            joinery.AppendFrom(RuralPropGeometry.InteriorBox(size), 0, new Transform3D(axes ?? Basis.Identity, at));
        foreach (var z in new[] { front, 0f })
        {
            const float fenceTop = 1.15f + .13f - .035f;
            var underside = Top(z) - .35f;
            var size = new Vector3(.14f, underside - fenceTop + .005f, .12f);
            var centre = new Vector3(end, fenceTop + size.Y * .5f, z);
            Board(size, centre);
            AddBoxContact(body, z == front ? "GardenFrontPost" : "GardenRearPost", size, centre);
            var start = z == front ? -1.49f : 1.18f;
            Beam(new(end + .19f - start, .175f, .16f), new((start + end + .19f) * .5f, underside + .0875f, z));
        }
        // The braces bear on the existing wall posts, clear of the sash.
        foreach (var x in new[] { -1.23f, 1.23f })
        {
            var a = new Vector3(x, 2.11f, -.08f);
            var b = new Vector3(x, Top(front) - .31f, front);
            Beam(new(.12f, .14f, a.DistanceTo(b)), (a + b) * .5f,
                new Basis(new Quaternion(Vector3.Back, (b - a).Normalized())));
        }
        // Full-depth rafters run from both horizontal ties to the underside
        // of the tin, including the open bay beyond the old roof boarding.
        for (int i = 0; i < 5; i++)
            Beam(new(.12f, .308f, 3.02f), roof * new Vector3(Mathf.Lerp(-1.23f, end, i / 4f), -.088f, -.27f), roof.Basis);
        for (int i = 0; i < 5; i++)
            Beam(new(2.23f, .164f, .047f), new(0, .29f + i * .162f, -.112f));
        for (int i = 0; i < 3; i++)
            Beam(new(2.23f, .145f, .047f), new(0, 2.47f + i * .142f, -.112f));
        var span = end + 2.14f;
        var middle = end + .38f - span * .5f;
        Beam(new(span, .195f, .065f), roof * new Vector3(middle, -.035f, -1.81f), roof.Basis);
        RuralPropGeometry.Part(body, "VerandaJoinery", joinery.Commit(), Vector3.Zero,
            PainterlyMaterialLibrary.ForColor("907452", "wood_fence_rail", sheltered: true));

        // A continuous folded sheet follows the original eight-degree pitch.
        using var metal = new SurfaceTool();
        metal.Begin(Mesh.PrimitiveType.Triangles);
        void Sheet(Vector3 size, float x, float y) => metal.AppendFrom(RuralPropGeometry.Box(size), 0,
            roof * new Transform3D(Basis.Identity, new(x, y, -.27f)));
        Sheet(new(span, .028f, 3.19f), middle, .079f);
        for (int i = 0; i <= 10; i++)
            Sheet(new(.024f, .038f, 3.17f), middle + (span - .04f) * (i * .1f - .5f), .11f);
        RuralPropGeometry.Part(body, "VerandaStandingSeams", metal.Commit(), Vector3.Zero,
            PainterlyMaterialLibrary.ForColor("59636a", "roof_metal", sheltered: true));
        body.AddChild(new MeshInstance3D
        {
            Name = "OrchardBoarding", Mesh = cladding.Commit(),
            MaterialOverride = PainterlyMaterialLibrary.ForColor("796147", "wood_fence_vertical", sheltered: true)
        });
    }
}
