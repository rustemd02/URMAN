using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // One survey serves the door verifier, the two hinged leaves and the snow cuts.
    // The address registration runs before the fences have been materialised.
    private Dictionary<string, YardLot>? _yardSurvey;

    private const float HingeInsideJamb = .066f;
    private const float LeafContactHalfDepth = .058f;

    private readonly record struct YardEntrance(Vector2 Centre, Vector2 Along, Vector2 Inward, bool Cart)
    {
        public float PostOffset => Cart ? CartGatePostOffset : WicketPostOffset;
        public float PostHalf => Cart ? .085f : .07f;
        public float Passage => 2 * (PostOffset - PostHalf);
        public float OpenPassage => Passage - (Cart ? 2 : 1) * (HingeInsideJamb + LeafContactHalfDepth);
        public Vector2 Left => Centre - Along * PostOffset;
        public Vector2 Right => Centre + Along * PostOffset;
        public Vector3 Ground => new(Centre.X, AgentBAct1HeightField.CollisionGround(Centre.X, Centre.Y), Centre.Y);
        public Vector3 Axis => new(Along.X, 0, Along.Y);
        public Vector3 IntoYard => new(Inward.X, 0, Inward.Y);

        public static YardEntrance? From(YardLot lot, Vector2 target)
        {
            var a = lot.Corners[0];
            var edge = lot.Corners[1] - a;
            var length = edge.Length();
            if (length <= 4.4f) return null;
            var along = edge / length;
            var margin = Mathf.Min(length * .5f, length > 5f ? 2.6f : 1.6f);
            var station = Mathf.Clamp((target - a).Dot(along), margin, length - margin);
            return new YardEntrance(a + along * station, along, new(along.Y, -along.X), length > 5f);
        }
    }

    private bool TryYardApproach(string addressId, Vector3 doorAccess, out Vector3[] path, Vector3? doorOutward = null)
    {
        path = [];
        _yardSurvey ??= YardLots().ToDictionary(lot => lot.Id, StringComparer.Ordinal);
        if (!_yardSurvey.TryGetValue(addressId, out var lot) || lot.Kind != "parcel"
            || lot.GatePoint is not { } target || YardEntrance.From(lot, target) is not { } entry) return false;

        // Walk down the side of the dwelling in the frame of the real seni door.
        // Cut across only beyond the folded leaves. A single diagonal from the
        // street to the doorstep would pass through the projecting house corner.
        var door = new Vector2(doorAccess.X, doorAccess.Z);
        var depth = (door - entry.Centre).Dot(entry.Inward);
        var outward = doorOutward is { } normal ? new Vector2(normal.X, normal.Z).Normalized() : -entry.Inward;
        var front = -outward.Dot(entry.Inward);
        if (depth < .6f || front < .55f) return false;
        var behindLeaves = entry.Cart ? 2.18f : 1.64f;
        var bend = door + outward * (Mathf.Max(0, depth - behindLeaves) / front);
        var side = (bend - entry.Centre).Dot(entry.Along);
        // Keep the passage on one half of a cart gate. A villager can open
        // the nearer leaf for a person and leave the other half latched.
        var offset = entry.Cart ? (side < 0 ? -.76f : .76f) : 0f;
        var pass = entry.Centre + entry.Along * offset;
        Vector3 Feet(Vector2 p) => AddressGround(new(p.X, 0, p.Y));
        var approach = new List<Vector3>(4) { Feet(pass - entry.Inward * .6f) };
        if (depth > behindLeaves + .08f)
        {
            var inner = pass + entry.Inward * behindLeaves;
            approach.Add(Feet(inner));
            if (inner.DistanceSquaredTo(bend) > .01f) approach.Add(Feet(bend));
        }
        approach.Add(doorAccess);
        path = approach.ToArray();
        return true;
    }

    private sealed record YardLeaf(Node3D Anchor, FenceDesign Design, string Colour, bool Cart,
        int Side, Vector3 Hinge, float Width, float Height);

    // Every design shares the same sawn leaf geometry on both banks. Individual
    // colours and hinge poses are instance data. A resting gate has no tick.
    private void PublishYardLeaves(Node3D fences, List<YardLeaf> leaves)
    {
        if (leaves.Count == 0) return;
        var wood = VehicleVisualFactory.FrontageWoodMaterial();
        var iron = PainterlyMaterialLibrary.ForColor("494540", "iron");
        var root = new Node3D { Name = "HingedTimber" };
        fences.AddChild(root);
        var meshes = new Dictionary<(int Style, bool Cart), ArrayMesh>();
        foreach (var group in leaves.GroupBy(leaf => (leaf.Design.Style, leaf.Cart, East: leaf.Anchor.Position.X > 50f)))
        {
            var key = (group.Key.Style, group.Key.Cart);
            if (!meshes.TryGetValue(key, out var prototype))
                meshes[key] = prototype = BuildYardLeafMesh(group.First(), wood, iron);
            var batch = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true,
                Mesh = prototype, InstanceCount = group.Count()
            };
            var node = new MultiMeshInstance3D { Name = "GateLeaves" + root.GetChildCount(), Multimesh = batch };
            root.AddChild(node);
            var index = 0;
            foreach (var leaf in group)
            {
                batch.SetInstanceColor(index, Color.FromHtml(leaf.Colour).SrgbToLinear());
                ConnectYardLeaf(leaf, batch, index++);
            }
        }
        root.SetMeta("leafCount", leaves.Count);
        root.SetMeta("sharedMeshes", meshes.Count);
    }

    private static ArrayMesh BuildYardLeafMesh(YardLeaf leaf, Material wood, Material iron)
    {
        var design = leaf.Design;
        var width = leaf.Width;
        var height = leaf.Height;
        using var tool = new SurfaceTool();
        void Box(Vector3 size, Vector3 at, float tilt = 0)
            => TimberHomeStyle.AppendMetricBox(tool, new Transform3D(
                new Basis(Vector3.Back, tilt) * Basis.Identity.Scaled(size), at));
        tool.Begin(Mesh.PrimitiveType.Triangles);
        tool.SetMaterial(wood);
        var count = Mathf.Max(5, Mathf.RoundToInt(width / design.BoardSpacing));
        var pitch = width / count;
        for (var k = 0; k < count; k++)
        {
            var board = design.MixedBoards && k % 2 == 1 ? design.BoardWidth * .72f : design.BoardWidth;
            var t = (k + .5f) / count;
            var crown = design.ScallopedTops ? .062f * Mathf.Sin(Mathf.Pi * t) : .014f * ((k + design.Style) % 3);
            Box(new(Mathf.Min(board, pitch - .023f), height - crown, design.BoardThickness),
                new(t * width, (height - crown) * .5f, 0));
        }
        // Raised battens on both faces meet the hinge straps. The high end
        // of the compression brace sits under the rail at the latch.
        var depth = design.BoardThickness * .5f + .018f;
        foreach (var y in new[] { .22f, height - .22f })
        foreach (var z in new[] { depth, -depth })
            Box(new(width, .086f, .036f), new(width * .5f, y, z));
        var span = width - .075f;
        var rise = height - .53f;
        Box(new(Mathf.Sqrt(span * span + rise * rise), .071f, .033f),
            new(width * .5f, height * .5f, depth), Mathf.Atan2(rise, span));
        tool.Index();
        var mesh = tool.Commit();
        tool.Clear();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        tool.SetMaterial(iron);
        foreach (var z in new[] { -.058f, .058f })
        {
            foreach (var y in new[] { .22f, height - .22f })
            {
                Box(new(.32f, .046f, .014f), new(.16f, y, z));
                foreach (var x in new[] { .12f, .28f })
                    Box(new(.018f, .018f, .019f), new(x, y, z));
            }
            var latch = Mathf.Min(.98f, height - .34f);
            Box(new(.17f, .068f, .02f), new(width - .085f, latch, z));
            Box(new(.035f, .19f, .033f), new(width - .098f, latch - .068f, z));
            // The through-pin actually joins the handles and the nearest board.
            Box(new(.032f, .034f, .11f), new(width - pitch * .5f, latch, z * .50f));
        }
        tool.Index();
        return tool.Commit(mesh);
    }

    private void ConnectYardLeaf(YardLeaf leaf, MultiMesh batch, int slot)
    {
        var anchor = leaf.Anchor;
        var inward = anchor.GetMeta("inward").AsVector3();
        var right = anchor.GetMeta("along").AsVector3();
        var open = new Basis(inward, Vector3.Up, right);
        var closeAngle = leaf.Side * Mathf.Pi * .5f;
        Transform3D Pose(float angle) => new(open * new Basis(Vector3.Up, angle), leaf.Hinge);
        var body = new StaticBody3D
        {
            Name = leaf.Side < 0 ? "LeftLeaf" : "RightLeaf", Transform = Pose(0),
            CollisionLayer = 2, CollisionMask = 0
        };
        body.SetMeta("collisionOwner", "authored-kit-blocker");
        anchor.AddChild(body);
        var size = new Vector3(leaf.Width, leaf.Height, LeafContactHalfDepth * 2);
        var shape = new BoxShape3D { Size = size };
        var centre = new Vector3(leaf.Width * .5f, leaf.Height * .5f, 0);
        body.AddChild(new CollisionShape3D { Shape = shape, Position = centre });
        var id = anchor.GetMeta(anchor.HasMeta("gardenOf") ? "gardenOf" : "addressId").AsString();
        var kind = anchor.HasMeta("gardenOf") ? "garden" : "street";
        var close = leaf.Cart ? "Закрыть створку ворот" : "Закрыть калитку";
        var reopen = leaf.Cart ? "Открыть створку ворот" : "Открыть калитку";
        var handle = new InteractionTarget
        {
            Name = "Latch", InteractionId = $"yard/{id}/{kind}/{body.Name}",
            Prompt = close, Position = new(leaf.Width * .68f, .91f, 0),
            CollisionLayer = 4, CollisionMask = 0,
            PresentationRepeatAvailable = () => true,
            PresentationGate = () => FacilityExteriorActive && anchor.IsVisibleInTree()
        };
        handle.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(leaf.Width * .63f, .81f, .19f) } });
        var current = 0f;
        var closing = true;
        var moving = false;
        batch.SetInstanceTransform(slot, anchor.Transform * body.Transform);
        // Only a moving leaf probes physics. Use the actual hinged contact,
        // including both batten faces, and sample the tip every 4 cm. The
        // swing stops at the last clear pose if someone steps into its arc.
        bool Free(float next)
        {
            var count = Math.Max(1, Mathf.CeilToInt(Mathf.Abs(next - current) * leaf.Width / .04f));
            var exclude = new global::Godot.Collections.Array<Rid> { body.GetRid() };
            using var owned = (global::Godot.Collections.Array)exclude;
            using var query = new PhysicsShapeQueryParameters3D
            {
                Shape = shape, CollisionMask = 3, Exclude = exclude, Margin = .002f
            };
            var space = anchor.GetWorld3D().DirectSpaceState;
            var held = (GetTree().GetFirstNodeInGroup("carry_coordinator") as CarryCoordinator)?.HeldItem;
            for (var i = 1; i <= count; i++)
            {
                var sample = Pose(Mathf.Lerp(current, next, i / (float)count));
                query.Transform = anchor.GlobalTransform * sample * new Transform3D(Basis.Identity, centre);
                var hits = space.IntersectShape(query, 1);
                using var results = (global::Godot.Collections.Array)hits;
                if (hits.Count > 0) return false;
                if (held is not null && FacilityVolumesOverlap(query.Transform, size,
                    held.GlobalTransform * new Transform3D(Basis.Identity, Vector3.Up * held.Size.Y * .5f), held.Size))
                    return false;
            }
            return true;
        }
        handle.PresentationRepeat = () =>
        {
            if (moving) return;
            moving = true;
            var destination = closing ? closeAngle : 0f;
            var duration = Mathf.Max(.12f, Mathf.Abs(destination - current) / (leaf.Cart ? 1.94f : 2.48f));
            var tween = body.CreateTween().SetProcessMode(Tween.TweenProcessMode.Physics);
            UiFoley.PlayWorld(handle, handle.GlobalPosition, "door_creak");
            tween.TweenMethod(Callable.From<float>(angle =>
            {
                if (!moving) return;
                if (!FacilityExteriorActive || !Free(angle))
                {
                    tween.Kill();
                    moving = false;
                    // A blocked half-shut gate must still let the player
                    // back out. At an endpoint, keep the original action.
                    if (Mathf.Abs(current) > .02f && Mathf.Abs(current - closeAngle) > .02f)
                        closing = !closing;
                    handle.Prompt = closing ? close : reopen;
                    (GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)
                        ?.NotifyTraversal("Створке мешают. Освободи проход.");
                    return;
                }
                current = angle;
                body.Transform = Pose(angle);
                batch.SetInstanceTransform(slot, anchor.Transform * body.Transform);
            }), current, destination, duration).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            tween.Finished += () =>
            {
                moving = false;
                closing = !closing;
                handle.Prompt = closing ? close : reopen;
                UiFoley.PlayWorld(handle, handle.GlobalPosition, "metal_rattle");
            };
        };
        body.AddChild(handle);
    }

    // Vertex-coloured geometry used by the seasonal greenhouse and yard details.
    private sealed class FrontageMesh
    {
        private readonly List<Vector3> _vertices = [];
        private readonly List<Vector3> _normals = [];
        private readonly List<Color> _colours = [];

        private void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color colour)
        {
            // Godot front faces are clockwise seen from outside.
            if ((b - a).Cross(c - a).Dot(outward) > 0) (b, c) = (c, b);
            foreach (var v in new[] { a, b, c }) { _vertices.Add(v); _normals.Add(outward); _colours.Add(colour); }
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Color colour)
        {
            Tri(a, b, c, outward, colour);
            Tri(a, c, d, outward, colour);
        }

        /// <summary>Box from a centre and three half-axes (need not be axis aligned).</summary>
        public void Box(Vector3 centre, Vector3 x, Vector3 y, Vector3 z, Color colour, bool bottom = false)
        {
            Vector3 P(int i, int j, int k) => centre + x * i + y * j + z * k;
            var nx = x.Normalized(); var ny = y.Normalized(); var nz = z.Normalized();
            Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), nx, colour);
            Quad(P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1), -nx, colour);
            Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), ny, colour);
            if (bottom) Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), -ny, colour);
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), nz, colour);
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), -nz, colour);
        }

        /// <summary>A bar between two points with a square section.</summary>
        public void Bar(Vector3 a, Vector3 b, float thickness, Vector3 side, Color colour)
        {
            var axis = b - a;
            var up = axis.Cross(side).Normalized();
            if (up.Y < 0) up = -up;
            Box((a + b) * .5f, axis * .5f, up * (thickness * .5f), side.Normalized() * (thickness * .5f), colour);
        }

        public ArrayMesh Commit(Material material)
        {
            var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _vertices.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = _colours.ToArray();
            var mesh = new ArrayMesh();
            if (_vertices.Count > 0)
            {
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                mesh.SurfaceSetMaterial(0, material);
            }
            return mesh;
        }
    }

    private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var t = ab.LengthSquared() < 1e-6f ? 0f : Math.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f);
        return p.DistanceTo(a + ab * t);
    }
}
