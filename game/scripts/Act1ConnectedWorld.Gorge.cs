using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>
/// Relayout v3 (author, 2026-10-01): no river. The village ends in the south at a wide,
/// deep gorge; the only way to the Kara-Urman forest is an old suspension bridge that
/// barely holds. In Chapter I, it gives way on the return after the blizzard
/// (world prop <see cref="SuspensionBridgeStateId"/>). PhotoWorlds keeps the
/// crossing available for the forest photograph. The terrain
/// cut lives in <see cref="AgentBAct1HeightField.RiverChannel"/>; this part dresses the
/// gorge, fences both rims and builds the bridge.
/// </summary>
public partial class Act1ConnectedWorld
{
    internal const string SuspensionBridgeStateId = "act1/suspension-bridge";
    internal const float SuspensionBridgeX = 0f;
    private const float RopeWallOffset = .8f;
    private const float RopeWallWidth = .08f;
    private const float BankGuardWidth = .175f;
    internal const float BridgeClearHalfWidth = RopeWallOffset - RopeWallWidth * .5f;
    /// <summary>VIS-015: the vertical gap a bank-to-deck joint is closed to, in metres.
    /// The card's own target; measured per bearing and printed as
    /// <c>act1-bridge-joint … gapAfter</c>, never assumed.</summary>
    internal const float RimJointTargetGap = .01f;
    /// <summary>Deck and collision strip are cut into this many rigid sections that
    /// <see cref="SuspensionBridgeDynamics"/> moves as one; both stay glued together.</summary>
    internal const int SuspensionDeckSections = 14;
    private Node3D? _suspensionIntact;
    private Node3D? _suspensionBroken;
    private StaticBody3D? _suspensionDeckBody;
    private StaticBody3D? _suspensionGapBlocker;
    private bool _suspensionVisitedFar;
    private bool _suspensionCollapsing;
    private int _suspensionDeckPlanks;
    private int _suspensionPatchBoards;
    private SuspensionBridgeDynamics? _suspensionDynamics;
    private readonly Dictionary<Node3D, Transform3D> _suspensionRest = new();

    internal static float GorgeCentreZ(float x) => (float)AgentBAct1HeightField.RiverMeander(x);
    internal static float GorgeNearRim(float x) => GorgeCentreZ(x) + (float)AgentBAct1HeightField.GorgeHalfWidth;
    internal static float GorgeFarRim(float x) => GorgeCentreZ(x) - (float)AgentBAct1HeightField.GorgeHalfWidth;

    /// <summary>A low faceted boulder: a coarse sphere with every corner pushed in or out by a
    /// hash of its position (so seams stay closed), flat-shaded like the rest of the kit.</summary>
    private static ArrayMesh GorgeRockMesh(int seed)
    {
        var arrays = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 7, Rings = 4 }.GetMeshArrays();
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        for (var i = 0; i < vertices.Length; i++)
        {
            var v = vertices[i];
            var h = Mathf.Sin(Mathf.Snapped(v.X, .001f) * 12.9898f + Mathf.Snapped(v.Y, .001f) * 78.233f
                + Mathf.Snapped(v.Z, .001f) * 37.719f + seed * 1.618f) * 43758.547f;
            h -= Mathf.Floor(h);
            vertices[i] = v * (.72f + .5f * h);
        }
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = default;
        arrays[(int)Mesh.ArrayType.Tangent] = default;
        using var raw = new ArrayMesh();
        raw.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        using var surface = new SurfaceTool();
        surface.CreateFrom(raw, 0);
        surface.Deindex();
        surface.GenerateNormals();
        return surface.Commit();
    }

    private void AddVillageGorge(Node3D core)
    {
        var gorge = new Node3D { Name = "VillageForestGorge" };
        gorge.SetMeta("presentationRole", "deep gorge between the village and the Kara-Urman forest; one suspension bridge");
        gorge.SetMeta("collisionOwner", "terrain walls; rim fences on layer 2");
        core.AddChild(gorge);
        AddChannelReach(gorge, gorge: true);
        // Stop the near guard at the two banks of the tributary, without
        // continuing the rails down the channel at the confluence.
        // Keep the inside edge at the same X on the rope walk and both
        // landings. A tapered return can lean back into the opening past
        // the upright and trap the capsule at its joint with the rim fence.
        const float gap = BridgeClearHalfWidth + BankGuardWidth * .5f;
        // Terminate the sloping bank panels inside the return posts.
        const float gateInset = .065f;
        var fence = new StaticBody3D { Name = "GorgeRimFenceBody", CollisionLayer = 2, CollisionMask = 0 };
        fence.SetMeta("collisionOwner", "gorge-rim-fence");
        gorge.AddChild(fence);
        var west = RavineMouth(-1);
        var east = RavineMouth(1);
        foreach (var near in new[] { true, false })
        {
            var end = near ? "near" : "far";
            var sign = near ? 1f : -1f;
            Vector2 Point(float x) => new(x, (near ? GorgeNearRim(x) : GorgeFarRim(x)) + sign * 1.6f);
            var min = AgentBAct1HeightField.MinX + .16f;
            var max = AgentBAct1HeightField.MaxX - .16f;
            AddBankGuard(gorge, fence, $"GorgeRimFence_{end}_W", min, SuspensionBridgeX - gap, Point, endInset: gateInset);
            AddBankGuard(gorge, fence, $"GorgeRimFence_{end}_E", SuspensionBridgeX + gap, near ? west.X : max, Point, startInset: gateInset);
            if (near) AddBankGuard(gorge, fence, "GorgeRimFence_Dairy", east.X, max, Point);

            // Turn both guards into the hand-rope walls, overlapping the first
            // and last moving collision sections by the original 30 cm.
            foreach (var side in new[] { -1, 1 })
            {
                var x = SuspensionBridgeX + side * gap;
                var deck = (near ? GorgeNearRim(SuspensionBridgeX) : GorgeFarRim(SuspensionBridgeX)) + sign * .5f;
                AddBankGuard(gorge, fence, $"GorgeRimFenceReturn_{end}_{side}", Point(x).Y, deck,
                    z => new Vector2(x, z), firstPost: false);
            }
        }
        BuildSuspensionBridge(gorge);
        GD.Print($"act1-gorge: halfWidth={AgentBAct1HeightField.GorgeHalfWidth} depth={AgentBAct1HeightField.GorgeDepth} bridge=suspension@({SuspensionBridgeX},{GorgeCentreZ(SuspensionBridgeX):0.0})");
        GD.Print($"act1-gorge-bridge: planks={_suspensionDeckPlanks} patchBoards={_suspensionPatchBoards} apronBoards=10 sections={SuspensionDeckSections} deckHoles=0");
    }

    // One point chain supplies the timber, post feet and sloped physical guard.
    // Small local batches preserve culling. A post at a panel joint is emitted
    // once, including at the junction between the ravine and the gorge.
    private static void AddBankGuard(Node3D owner, StaticBody3D body, string name, float from, float to,
        Func<float, Vector2> station, bool firstPost = true, float startInset = 0f, float endInset = 0f,
        bool bordersPhotoTrail = false)
    {
        // Plot fences query the bounds of each ravine panel. Keep those
        // bounds tight around bends by the gardens.
        var groupSize = owner.Name == "VillageRavine" ? 3 : 8;
        var bays = Math.Max(1, Mathf.CeilToInt(Mathf.Abs(to - from) / 2.12f));
        var finish = PainterlyMaterialLibrary.ForColor("8b806b", "wood_fence_uv");
        Vector3 Foot(int index)
        {
            var p = station(Mathf.Lerp(from, to, index / (float)bays));
            return new Vector3(p.X, AgentBAct1HeightField.CollisionGround(p.X, p.Y), p.Y);
        }
        var a = Foot(0);
        for (var start = 0; start < bays; start += groupSize)
        {
            using var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            var origin = a;
            for (var bay = start; bay < Math.Min(start + groupSize, bays); bay++)
            {
                var b = Foot(bay + 1);
                var axis = (b - a).Normalized();
                var across = Vector3.Up.Cross(axis).Normalized();
                var frame = new Basis(across, axis.Cross(across), axis);
                var upright = new Basis(across, Vector3.Up, across.Cross(Vector3.Up));
                var length = a.DistanceTo(b);
                var mid = (a + b) * .5f;
                const float postWidth = .146f;
                void Post(Vector3 at)
                {
                    var top = 1.18f + .043f * Mathf.Sin(at.X * 1.7f + at.Z * .87f);
                    var size = new Vector3(postWidth, top + .17f, postWidth);
                    TimberHomeStyle.AppendChamferedBox(tool,
                        new Transform3D(upright * Basis.FromScale(size), at - origin + Vector3.Up * ((top - .17f) * .5f)), .009f);
                }
                if (bay == 0 && firstPost) Post(a);
                Post(b);
                void Rail(float height, float thickness, float width)
                {
                    var pose = new Transform3D(frame * Basis.FromScale(new(thickness, width, length + .018f)),
                        mid - origin + Vector3.Up * height);
                    TimberHomeStyle.AppendMetricBox(tool, pose);
                }
                Rail(.31f, .073f, .105f);
                var witness = Mathf.Abs(mid.Z - PhotoBankApproachEntryZ) < 3.5f
                    && Mathf.Abs(mid.X - RavineGuardX(mid.Z, -1)) < .35f;
                if (!witness) Rail(.72f, .073f, .103f);
                Rail(1.075f, .122f, .093f);
                // Old repairs interrupt the rhythm without covering the view
                // over the water. Use the same beam, planted flush to the rail.
                if (!witness && Mathf.Abs(Mathf.Sin(mid.X * .47f + mid.Z * .83f)) > .935f)
                {
                    var brace = b - a + Vector3.Up * .77f;
                    var tangent = brace.Normalized();
                    var basis = new Basis(across, tangent.Cross(across), tangent);
                    TimberHomeStyle.AppendMetricBox(tool, new Transform3D(basis * Basis.FromScale(new(.042f, .105f, brace.Length())),
                        mid - origin + Vector3.Up * .69f + across * .061f));
                }
                var trimA = bay == 0 ? startInset : 0f;
                var trimB = bay == bays - 1 ? endInset : 0f;
                // Along the photo trail a tilted box leaves its high corner
                // beyond the next post, pinning the capsule against the slope.
                // Keep the ends plumb and cover the full rise between feet.
                var plumb = bordersPhotoTrail && mid.Z >= PhotoBankApproachEntryZ;
                var contactSize = plumb
                    ? new Vector3(postWidth, 1.31f + Mathf.Abs(b.Y - a.Y), (b - a).Dot(upright.Z) + .04f)
                    : new Vector3(BankGuardWidth, 1.31f, length + .105f - trimA - trimB);
                body.AddChild(new CollisionShape3D
                {
                    Name = $"{name}Contact{bay}",
                    Transform = new Transform3D(plumb ? upright : frame, mid + Vector3.Up * .54f + axis * ((trimA - trimB) * .5f)),
                    Shape = new BoxShape3D { Size = contactSize }
                });
                a = b;
            }
            tool.Index();
            var mesh = RuralPropGeometry.Part(owner, $"{name}Rail{start}", tool.Commit(), origin, finish);
            mesh.SetMeta("visualOnly", true);
        }
    }

    // The confluence is the intersection of the actual two rim curves.
    // Share the resulting posts instead of continuing a guard down the cut.
    private static Vector2 RavineMouth(int side)
    {
        var z = GorgeNearRim(50f) + 1.6f;
        for (var i = 0; i < 5; i++)
            z = GorgeNearRim(RavineGuardX(z, side)) + 1.6f;
        return new Vector2(RavineGuardX(z, side), z);
    }

    private static float GorgeStreamZ(float x) => GorgeCentreZ(x) + .8f * Mathf.Sin(x / 7f);

    // Water is level across each section, even where one side of the channel
    // rises sharply. Banks and gravel use the physical terrain triangles. The
    // same reach continues through the willow paths north of the old map.
    private static void AddChannelReach(Node3D owner, bool gorge)
    {
        var start = gorge ? AgentBAct1HeightField.MinX + .25f : GorgeStreamZ(RavineCentreX(-97));
        var end = gorge ? AgentBAct1HeightField.MaxX - .25f : AgentBAct1HeightField.MaxZ - .25f;
        var name = gorge ? "Gorge" : "Ravine";
        var across = gorge ? Vector2.Down : Vector2.Right;
        var count = Mathf.CeilToInt((end - start) / .70f);
        var rock = PainterlyMaterialLibrary.ForColor("60584e", "stone");
        const string iceTint = "859da5";
        var snowyBank = !gorge && VillageSeason.Winter;
        var wet = snowyBank ? PainterlyMaterialLibrary.ForPath(iceTint)
            : PainterlyMaterialLibrary.ForColor(VillageSeason.Autumn ? "634b35" : "645846", "wet_ground");
        var water = PainterlyMaterialLibrary.ForColor(VillageSeason.Autumn ? "495149" : "3d5959", "water");
        var edge = VillageSeason.Winter ? PainterlyMaterialLibrary.ForColor(iceTint, "ice") : water;
        var shapes = new[] { GorgeRockMesh(3), GorgeRockMesh(17), GorgeRockMesh(61) };

        Vector2 Axis(float d) => gorge ? new Vector2(d, GorgeStreamZ(d)) : new Vector2(RavineCentreX(d), d);
        Vector3 Seat(Vector2 p, float lift) => new(p.X, AgentBAct1HeightField.CollisionGround(p.X, p.Y) + lift, p.Y);
        void Row(int index, Vector3[] row)
        {
            var d = Mathf.Lerp(start, end, index / (float)count);
            var centre = Axis(d);
            var level = Seat(centre, gorge ? .092f : .164f).Y;
            var pulse = Mathf.Sin(d * .47f) * .17f + .24f * Mathf.Sin(d * .19f);
            var half = (gorge ? 1.05f : .88f) + pulse * .59f;
            // Small open leads interrupt ice around the faster bends.
            var open = VillageSeason.Winter ? Mathf.SmoothStep(-.16f, .52f,
                Mathf.Sin(d * .29f) * .51f + pulse) * .72f : 1f;
            var shift = Mathf.Sin(d * .61f) * .083f;
            foreach (var side in new[] { -1, 1 })
            {
                var j = side < 0 ? 0 : 7;
                var lip = half + side * shift;
                var p = centre + across * (side * lip);
                var thread = centre + across * (side * lip * open);
                // In winter leave the actual snowy slope exposed beyond the narrow thaw line.
                var outer = snowyBank ? lip + .56f + pulse * .16f : (gorge ? 2.46f : 2.32f) + pulse;
                row[j] = Seat(centre + across * (side * outer), -.018f);
                row[j - side] = Seat(centre + across * (side * (lip + (snowyBank ? .28f : .36f))), snowyBank ? .025f : .048f);
                row[j - 2 * side] = new Vector3(p.X, level, p.Y);
                row[j - 3 * side] = new Vector3(thread.X, level, thread.Y);
            }
        }

        // Local tiles keep the hidden portions of both cuts out of the draw
        // list. Boundary rows are shared exactly and all faces point upward.
        var last = new Vector3[8];
        var next = new Vector3[8];
        Row(0, last);
        for (var offset = 0; offset < count; offset += 40)
        {
            using var flow = new SurfaceTool();
            using var crust = new SurfaceTool();
            using var shingle = new SurfaceTool();
            using var stones = new SurfaceTool();
            foreach (var tool in new[] { flow, crust, shingle, stones }) tool.Begin(Mesh.PrimitiveType.Triangles);
            var flowCount = 0;
            var rockCount = 0;
            void Triangle(SurfaceTool target, Vector3 a, Vector3 b, Vector3 c)
            {
                var n = (c - a).Cross(b - a);
                if (Mathf.Abs(n.Y) < .000001f) return;
                if (n.Y < 0) { (b, c) = (c, b); n = -n; }
                n = n.Normalized();
                void V(Vector3 v)
                {
                    target.SetNormal(n);
                    var u = v.X;
                    if (snowyBank && target == shingle)
                    {
                        // Only the soft outer shoulder of the packed-snow shader, beyond both
                        // footprint lines. Fade to fresh snow before the mesh meets the terrain.
                        var atIce = v == last[2] || v == last[5] || v == next[2] || v == next[5];
                        u = atIce ? .735f : 1f;
                    }
                    target.SetUV(new Vector2(u, v.Z));
                    target.AddVertex(v);
                }
                V(a); V(b); V(c);
                if (target == flow) flowCount++;
            }
            for (var i = offset + 1; i <= Math.Min(count, offset + 40); i++)
            {
                Row(i, next);
                for (var j = 0; j < 7; j++)
                {
                    var target = j switch { 2 or 4 => crust, 3 => flow, _ => shingle };
                    Triangle(target, last[j], last[j + 1], next[j]);
                    Triangle(target, next[j], last[j + 1], next[j + 1]);
                }
                (last, next) = (next, last);
                if (i % 5 != 2) continue;
                var d = Mathf.Lerp(start, end, i / (float)count);
                var side = Mathf.Sin(d * .71f) < 0 ? -1 : 1;
                var bend = Mathf.Sin(d * .32f);
                // Keep the crossing, its existing abutments and the fallen
                // boards clear. A few wet cobbles collect on the inside bends.
                if (!gorge && Mathf.Abs(d - RavineBridgeZ) < 3.8f) continue;
                for (var k = 0; k < (gorge ? 3 : 2); k++)
                {
                    var outcrop = gorge && k == 2;
                    var radius = outcrop ? 1.22f + .39f * bend : .24f + .12f * Mathf.Sin(d * 2.4f + k);
                    var distance = outcrop ? 5.3f + .81f * bend : .98f + k * .57f + .24f * bend;
                    var p = Axis(d + k * .51f) + across * (side * distance);
                    var at = Seat(p, -radius * .21f);
                    var basis = new Basis(Vector3.Up, d * .83f) * Basis.FromScale(new(radius * 1.32f, radius * .72f, radius));
                    stones.AppendFrom(shapes[(i + k) % shapes.Length], 0, new Transform3D(basis, at));
                    rockCount++;
                }
            }
            void Publish(SurfaceTool tool, string part, Material finish)
            {
                if (snowyBank && tool == shingle) tool.GenerateNormals();
                tool.Index();
                var result = RuralPropGeometry.Part(owner, $"{name}{part}_{offset}", tool.Commit(), Vector3.Zero, finish);
                result.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                result.SetMeta("visualOnly", true);
                if (tool == stones && !gorge)
                {
                    result.VisibilityRangeEnd = 52f;
                    result.VisibilityRangeEndMargin = 6f;
                }
            }
            if (flowCount > 0) Publish(flow, "Stream", water);
            if (VillageSeason.Winter) Publish(crust, "Ice", edge);
            Publish(shingle, "WetBank", wet);
            if (rockCount > 0) Publish(stones, "Rock", rock);
        }
    }

    private static float SuspensionDeckHeight(float t, float nearY, float farY) =>
        Mathf.Lerp(nearY, farY, t) - .75f * Mathf.Sin(Mathf.Pi * t);

    /// <summary>A board or beam that follows the deck slope (AddVisualBox has no pitch).</summary>
    private static MeshInstance3D AddTiltedBoard(Node3D parent, string name, Vector3 size, Vector3 position,
        Vector3 rotation, string colour, string surface)
    {
        var mesh = new MeshInstance3D
        {
            Name = name,
            Position = position,
            Rotation = rotation,
            Mesh = RuralPropGeometry.Box(size),
            MaterialOverride = PainterlyMaterialLibrary.ForColor(colour, surface)
        };
        mesh.SetMeta("visualOnly", true);
        parent.AddChild(mesh);
        return mesh;
    }

    private void BuildSuspensionBridge(Node3D gorge)
    {
        var x = SuspensionBridgeX;
        var nearZ = GorgeNearRim(x) + .8f;
        var farZ = GorgeFarRim(x) - .8f;
        // The bank is crowned and twisted across the width of the boards.
        // Set the ramp from its full footprint, including the sleeper, so
        // that neither the road nor the bank can slice through its corners.
        const float apronLength = 1.5f;
        (float Rim, float Outer) Landing(float z, float sign)
        {
            float Ground(float dx, float t) =>
                AgentBAct1HeightField.CollisionGround(x + dx, z + sign * apronLength * t);
            float rim = Ground(0, 0) + .12f;
            float outer = Ground(0, 1) + .04f;
            for (int c = -4; c <= 4; c++)
                outer = Mathf.Max(outer, Ground(c * .175f, 1) + .025f);
            for (int i = 0; i < 10; i++)
            for (int c = -4; c <= 4; c++)
            {
                float t = i / 10f;
                // Boards extend 30 mm above their centreline. Clear the
                // 12 mm road skin without lifting the whole abutment.
                float above = Ground(c * .175f, t) - .004f - Mathf.Lerp(rim, outer, t);
                if (above > 0) rim += above / (1 - t);
            }
            return (rim, outer);
        }
        var (nearY, nearOuter) = Landing(nearZ, 1);
        var (farY, farOuter) = Landing(farZ, -1);
        var wood = PainterlyMaterialLibrary.ForColor("5c4a38", "wood");
        var old = PainterlyMaterialLibrary.ForColor("4a3d30", "wood");


        var root = new Node3D { Name = "SuspensionBridge" };
        root.SetMeta("presentationRole", "old rope-and-plank suspension bridge over the gorge; barely holds");
        gorge.AddChild(root);
        // Anchor posts on both rims stay after the collapse.
        foreach (var (z, y, end) in new[] { (nearZ, nearY, "near"), (farZ, farY, "far") })
            foreach (var side in new[] { -1f, 1f })
                AddVisualBox(root, $"SuspensionPost_{end}_{(side < 0 ? "w" : "e")}", new(.24f, 2.0f, .24f), new(x + side * .95f, y + .9f, z), "574d3d", "wood",
                    rollDegrees: side * 3f);
        // Anchor furniture: a sill beam sits under the deck end (its top at the board
        // underside), rope ties run from the post heads to the hand-rope eyes and knee
        // braces reach under the edge of the first crossbeam. They close the notch between the towers
        // and the deck and stay on the rims if the span falls.
        foreach (var (z, y, end, inward) in new[] { (nearZ, nearY, "near", -1f), (farZ, farY, "far", 1f) })
        {
            AddVisualBox(root, $"SuspensionAnchorSill_{end}", new(2.4f, .18f, .34f), new(x, y - .12f, z), "4a3d30", "wood");
            foreach (var side in new[] { -1f, 1f })
            {
                AddRavineLog(root, $"SuspensionAnchorTie_{end}_{(side < 0 ? "w" : "e")}",
                    new Vector3(x + side * .82f, y + 1.76f, z), new Vector3(x + side * .82f, y + .95f, z), .045f, "9c8a6a");
                var step = .5f / SuspensionDeckSections;
                var t = inward < 0 ? step : 1f - step;
                var beam = new Vector3(x + side * .82f, SuspensionDeckHeight(t, nearY, farY) - .17f,
                    Mathf.Lerp(nearZ, farZ, t));
                AddRavineLog(root, $"SuspensionAnchorBrace_{end}_{(side < 0 ? "w" : "e")}",
                    new Vector3(x + side * .95f, y + .60f, z), beam, .07f, "574d3d");
            }
        }

        _suspensionIntact = new Node3D { Name = "SuspensionBridgeIntact" };
        root.AddChild(_suspensionIntact);
        _suspensionDeckBody = new StaticBody3D { Name = "SuspensionDeckBody", CollisionLayer = 1, CollisionMask = 0 };
        _suspensionDeckBody.SetMeta("footstepSurface", "wood");
        _suspensionDeckBody.SetMeta("collisionContract",
            "one continuous strip: 14 animated section boxes overlapping 0.14 m, two static apron ramps overlapping the rims by 0.35 m; " +
            "every box is 0.10 m thick and set so its top equals the 0.06 m plank top (VIS-015)");
        _suspensionIntact.AddChild(_suspensionDeckBody);
        var length = nearZ - farZ;
        var spacing = .235f;
        var planks = Mathf.CeilToInt(length / spacing);
        var patches = 0;
        for (var i = 0; i < planks; i++)
        {
            var t = (i + .5f) / planks;
            var z = Mathf.Lerp(nearZ, farZ, t);
            var y = SuspensionDeckHeight(t, nearY, farY);
            float pitch=Mathf.Atan2(farY-nearY-.75f*Mathf.Pi*Mathf.Cos(Mathf.Pi*t),length);
            var loose = i % 7 == 3;
            var patch = i % 11 == 7;   // reads as a replaced board, not as a hole
            if (patch) patches++;
            _suspensionIntact.AddChild(new MeshInstance3D
            {
                Name = patch ? $"SuspensionPatch_{i:00}" : $"SuspensionPlank_{i:00}",
                Position = new Vector3(x + .013f*Mathf.Sin(i*2.7f) + (loose ? .028f : 0f), y, z),
                Rotation = new Vector3(pitch, .002f*Mathf.Sin(i*1.7f), loose ? .006f : 0f),
                Mesh = new BoxMesh { Size = new Vector3(1.42f+.025f*Mathf.Sin(i*3.4f), .06f,
                    (length/planks+.006f)/Mathf.Cos(pitch)) },
                MaterialOverride = patch || i % 4 == 0 ? old : wood
            });
            if (!patch) continue;
            // Flush repair straps sit over the stringers.
            foreach(float side in new[]{-1f,1f})
                AddTiltedBoard(_suspensionIntact, $"SuspensionBatten_{i:00}_{(side<0?"w":"e")}",
                    new(.083f,.009f,.53f),new(x+side*.61f,y+.032f,z),new(pitch,0,0),"51443a","metal");
        }
        const int segments = SuspensionDeckSections;
        for (var i = 0; i < segments; i++)
        {
            float T(int k) => k / (float)segments;
            var a = new Vector3(x, SuspensionDeckHeight(T(i), nearY, farY), Mathf.Lerp(nearZ, farZ, T(i)));
            var b = new Vector3(x, SuspensionDeckHeight(T(i + 1), nearY, farY), Mathf.Lerp(nearZ, farZ, T(i + 1)));
            var mid = (a + b) * .5f;
            var tilt = Mathf.Atan2(b.Y - a.Y, a.Z - b.Z);
            var span = a.DistanceTo(b) + .14f;   // moving boxes overlap, so the strip never opens
            // Three stringers under the boards: the visible structure that carries the
            // deck and fills what used to read as holes between slats.
            foreach (var stringer in new[] { -.62f, 0f, .62f })
                AddTiltedBoard(_suspensionIntact,
                    $"SuspensionStringer_{i:00}_{(stringer < 0 ? "w" : stringer > 0 ? "e" : "c")}",
                    new Vector3(.13f, .09f, span), mid - Vector3.Up * .072f + new Vector3(stringer, 0f, 0f),
                    new Vector3(tilt, 0, 0), "4a3d30", "wood");
            _suspensionDeckBody.AddChild(new CollisionShape3D
            {
                Name = $"SuspensionDeckShape_{i:00}", Position = mid - Vector3.Up * .02f, Rotation = new Vector3(tilt, 0, 0),
                // VIS-015: the strip is 10 cm thick and centred 2 cm under the deck line, so
                // its top is exactly the top of the 6 cm boards (mid + 3 cm). The old 8 cm box
                // centred 3 cm under the line walked 2 cm inside the planks: the feet sank into
                // the very surface the eye was told to step on, which reads as a broken joint.
                Shape = new BoxShape3D { Size = new Vector3(1.4f, .10f, span) }
            });
            foreach (var side in new[] { -1f, 1f })
            {
                // Hand ropes double as the walls of the walk: nobody steps off the side.
                _suspensionDeckBody.AddChild(new CollisionShape3D
                {
                    Name = $"SuspensionRopeWall_{(side < 0 ? "w" : "e")}_{i:00}", Position = mid + new Vector3(side * RopeWallOffset, .5f, 0),
                    Rotation = new Vector3(tilt, 0, 0), Shape = new BoxShape3D { Size = new Vector3(RopeWallWidth, 1.0f, span) }
                });
            }
        }
        var rig = new SuspensionRig(root,_suspensionIntact,new(x,nearY,nearZ),new(x,farY,farZ));

        // The ends: five boards per rim on a ramp from the deck line down to the real
        // ground, a sleeper on the ground under the outermost board and a collision
        // ramp that reaches 0.35 m under the first/last moving deck box. The old code
        // stopped the boards 3 cm inside each rim and the first slat holes showed there.
        const int apronBoards = 5;
        foreach (var (rimZ, endY, end, sign) in new[] { (nearZ, nearY, "near", 1f), (farZ, farY, "far", -1f) })
        {
            var outerZ = rimZ + sign * apronLength;
            var outerY = sign > 0 ? nearOuter : farOuter;
            var rimPoint = new Vector3(x, endY, rimZ);
            var outerPoint = new Vector3(x, outerY, outerZ);
            var a = rimPoint.Z > outerPoint.Z ? rimPoint : outerPoint;
            var b = rimPoint.Z > outerPoint.Z ? outerPoint : rimPoint;
            var rampTilt = Mathf.Atan2(b.Y - a.Y, a.Z - b.Z);
            for (var k = 1; k <= apronBoards; k++)
            {
                var f = (k - .5f) / apronBoards;
                AddTiltedBoard(_suspensionIntact, $"SuspensionApronBoard_{end}_{k}",
                    new Vector3(1.4f, .06f, apronLength / apronBoards / Mathf.Cos(rampTilt) - .008f), new Vector3(x, Mathf.Lerp(endY, outerY, f), Mathf.Lerp(rimZ, outerZ, f)),
                    new Vector3(rampTilt, 0, 0), k % 2 == 0 ? "99836c" : "806b55", "wood");
            }
            AddVisualBox(_suspensionIntact, $"SuspensionApronSleeper_{end}", new(1.62f, .16f, .26f),
                new(x, outerY - .09f, outerZ + sign * .10f), "4a3d30", "wood", yawDegrees: sign * 3f);
            // VIS-015: the joint between the bank and the deck. The boards carry the walker,
            // but their straight line leaves a slot of 9 cm at the rim and closes to nothing
            // at the outer end; seen from the street that slot is the technical step the card
            // is about. One conformed snow bearing — edge tier, never more than 12 cm — fills
            // it from under the boards and feathers to the real ground at both ends, so the
            // gorge keeps its depth and the walk onto the planks is continuous. It hangs off
            // the bridge root, not off the span: the bank stays when the deck falls, and the
            // dynamics never collects it (its prefixes are planks, ropes and deck shapes).
            AddDeckLandBearing(root, $"SuspensionRimBearing_{end}",
                new Vector2(x, rimZ), new Vector2(x, outerZ), Vector2.Right, endY, outerY, .95f);
            // Extend along the actual slope. Extending just Z flattened the
            // collision ramp relative to its five visible planks.
            var rampDirection = (outerPoint - rimPoint) / apronLength;
            var from = rimPoint - rampDirection * .35f;
            var to = outerPoint + rampDirection * .15f;
            var rampA = from.Z > to.Z ? from : to;
            var rampB = from.Z > to.Z ? to : from;
            var rampMid = (rampA + rampB) * .5f;
            _suspensionDeckBody.AddChild(new CollisionShape3D
            {
                Name = $"SuspensionApronShape_{end}", Position = rampMid - Vector3.Up * (.02f / Mathf.Cos(rampTilt)),
                Rotation = new Vector3(Mathf.Atan2(rampB.Y - rampA.Y, rampA.Z - rampB.Z), 0, 0),
                // VIS-015: same top as the apron boards it carries (see SuspensionDeckShape).
                Shape = new BoxShape3D { Size = new Vector3(1.5f, .10f, rampA.DistanceTo(rampB) + .10f) }
            });
        }

        // After the collapse: two short ends hang from the posts, the rest is gone.
        _suspensionBroken = new Node3D { Name = "SuspensionBridgeBroken", Visible = false };
        root.AddChild(_suspensionBroken);
        foreach (var (z, y, dir, end) in new[] { (nearZ, nearY, -1f, "near"), (farZ, farY, 1f, "far") })
            for (var k = 0; k < 6; k++)
                AddVisualBox(_suspensionBroken, $"SuspensionHangingPlank_{end}_{k}", new(1.3f, .06f, .3f),
                    new(x + (k % 2 == 0 ? .1f : -.1f), y - .45f - k * .5f, z + dir * .25f), "4a3d30", "wood", rollDegrees: k * 7f);
        // Once it is gone, the two posts with the torn hand ropes close the gap in each rim fence.
        _suspensionGapBlocker = new StaticBody3D { Name = "SuspensionGapBlocker", CollisionLayer = 0, CollisionMask = 0, Visible = false };
        root.AddChild(_suspensionGapBlocker);
        var rope = PainterlyMaterialLibrary.ForColor("9c8a6a", "fabric");
        foreach (var (z, y, end) in new[] { (nearZ - .1f, nearY, "near"), (farZ + .1f, farY, "far") })
        {
            AddRavineLog(_suspensionGapBlocker, $"SuspensionTornRope_{end}", new Vector3(x - .95f, y + .95f, z), new Vector3(x + .95f, y + .7f, z), .03f, "9c8a6a").MaterialOverride = rope;
            AddRavineLog(_suspensionGapBlocker, $"SuspensionTornStay_{end}", new Vector3(x - .95f, y + .35f, z), new Vector3(x + .95f, y + 1.07f, z), .026f, "9c8a6a").MaterialOverride = rope;
            _suspensionGapBlocker.AddChild(new CollisionShape3D
            {
                Name = $"SuspensionGapShape_{end}", Position = new Vector3(x, y + .6f, z),
                Shape = new BoxShape3D { Size = new Vector3(2.04f, 1.2f, .3f) }
            });
        }
        foreach (var part in _suspensionIntact.GetChildren().OfType<Node3D>()) _suspensionRest[part] = part.Transform;
        _suspensionDeckPlanks = planks;
        _suspensionPatchBoards = patches;
        root.SetMeta("deckPlanks", planks);
        root.SetMeta("deckPatchBoards", patches);
        root.SetMeta("deckApronBoards", apronBoards * 2);
        root.SetMeta("deckSections", segments);
        root.SetMeta("deckHoles", 0);
        root.SetMeta("swayContract", "SuspensionBridgeDynamics moves visuals and collision together; owner calls Tick");
        // VIS-015: the collision strip must agree with the planks the eye sees. A section box
        // is a chord of the sagging deck curve, so the walking surface and the board top differ
        // by the sag across one section — measured here instead of assumed, and reported.
        var deckSurfaceError = 0f;
        for (var i = 0; i < planks; i++)
        {
            var t = (i + .5f) / planks;
            var section = Mathf.Min(segments - 1, (int)(t * segments));
            // Compare at the plank centre along the chord, not its midpoint.
            var chord = Mathf.Lerp(SuspensionDeckHeight(section / (float)segments, nearY, farY),
                SuspensionDeckHeight((section + 1) / (float)segments, nearY, farY), t * segments - section);
            deckSurfaceError = Mathf.Max(deckSurfaceError, Mathf.Abs(chord - SuspensionDeckHeight(t, nearY, farY)));
        }
        GD.Print($"act1-gorge-joint: deckCollisionTopError={deckSurfaceError:0.####} planks={planks} " +
                 $"sections={segments} apronBoards={apronBoards * 2}");

        // The dynamics pre-collects every animated node (planks, repairs, stringers,
        // ropes, hangers, deck/rope-wall collision shapes) and its three audio voices.
        // Initialize is idempotent; the owner only has to wire Tick.
        _suspensionDynamics = new SuspensionBridgeDynamics { Rig=rig };
        _suspensionDynamics.Initialize(this);
    }

    /// <summary>
    /// VIS-015: the snow bearing that closes one bridge-to-bank joint, for either bridge.
    /// Five lateral samples × nine stations along the deck's landward run, every vertex seated
    /// on the real collision ground and rising only as far as the straight underside of the
    /// boards allows, minus the joint gap. Where the bank already reaches the boards the crest
    /// is zero, so the ribbon never becomes a white block stuffed under a span and never
    /// reaches into a cut: it spans exactly the apron it is given. Presentation only — the
    /// walkable surface stays the planks and their collision strip.
    /// <paramref name="rim"/> and <paramref name="outer"/> are XZ points at the deck end and at
    /// the landward end of its approach; <paramref name="lateral"/> is the unit vector across
    /// the deck; the deck heights are the centres of its boards.
    /// </summary>
    private static MeshInstance3D AddDeckLandBearing(Node3D parent, string name, Vector2 rim, Vector2 outer,
        Vector2 lateral, float rimDeckY, float outerDeckY, float halfWidth,
        float jointGap = RimJointTargetGap, float crestCap = SnowReliefStandard.EdgeHeightMax, float boardThickness = .06f)
    {
        const int stations = 9;
        const int columns = 5;
        var points = new Vector3[stations, columns];
        var crestMax = 0f;
        var jointRemaining = 0f;
        var jointSlot = 0f;
        for (var s = 0; s < stations; s++)
        {
            var t = s / (float)(stations - 1);              // 0 at the deck end, 1 landward
            var centre = rim.Lerp(outer, t);
            var underside = Mathf.Lerp(rimDeckY, outerDeckY, t) - boardThickness * .5f;
            for (var c = 0; c < columns; c++)
            {
                var offset = (c / (float)(columns - 1) * 2 - 1) * halfWidth;
                var px = centre.X + lateral.X * offset;
                var pz = centre.Y + lateral.Y * offset;
                var ground = AgentBAct1HeightField.CollisionGround(px, pz);
                var crest = Mathf.Clamp(underside - ground - jointGap, 0f, crestCap)
                    * (1f - .35f * Mathf.Pow(Mathf.Abs(offset) / halfWidth, 2f));
                crestMax = Mathf.Max(crestMax, crest);
                points[s, c] = new Vector3(px, ground + (crest > 0 ? crest : -.012f), pz);
                // The walking line is what the joint is measured on: the open slot before the
                // bearing, and what of it is left after, must both be reported honestly.
                if (c != columns / 2) continue;
                if (t < .01f) jointSlot = underside - ground;
                else if (crest > 0f) jointRemaining = Mathf.Max(jointRemaining, underside - ground - crest);
            }
        }
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        void Vertex(int s, int c)
        {
            var p = points[s, c];
            tool.SetUV(new Vector2(p.X * .25f, p.Z * .25f));
            tool.AddVertex(parent.ToLocal(p));
        }
        for (var s = 0; s < stations - 1; s++)
        for (var c = 0; c < columns - 1; c++)
        {
            // Approaches on opposite banks run in opposite directions. A
            // fixed winding turned one bearing downwards on each bridge.
            var left = lateral.Cross(outer - rim) > 0 ? c : c + 1;
            var right = left == c ? c + 1 : c;
            Vertex(s, left); Vertex(s, right); Vertex(s + 1, left);
            Vertex(s, right); Vertex(s + 1, right); Vertex(s + 1, left);
        }
        tool.GenerateNormals();
        var bearing = new MeshInstance3D
        {
            Name = name,
            Mesh = tool.Commit(),
            MaterialOverride = VillageSeason.Winter ? PainterlyMaterialLibrary.ForColor("e4eaee", "snow_ground")
                : PainterlyMaterialLibrary.ForColor(VillageSeason.Autumn ? "776047" : "887152", "earth"),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        bearing.SetMeta("visualOnly", true);
        bearing.SetMeta("presentationOnly", true);
        bearing.SetMeta("collisionOwner", "none");
        bearing.SetMeta("snowTier", SnowReliefStandard.TierEdge);
        bearing.SetMeta("snowBankHeight", crestMax);
        bearing.SetMeta("bridgeJointSlotBefore", jointSlot);
        bearing.SetMeta("bridgeJointGapAfter", jointRemaining);
        bearing.SetMeta("presentationRole",
            "VIS-015 snow bearing closing the bank-to-deck joint of a bridge approach");
        parent.AddChild(bearing);
        GD.Print($"act1-bridge-joint: name={name} slotBefore={jointSlot:0.###} crestMax={crestMax:0.###} " +
                 $"gapAfter={jointRemaining:0.####} target={jointGap:0.###} cap={crestCap:0.###}");
        return bearing;
    }

    /// <summary>The bridge dynamics created with the bridge; its Tick is wired by the owner.</summary>
    internal SuspensionBridgeDynamics? SuspensionDynamics => _suspensionDynamics;

    /// <summary>
    /// Optional one-line driver for the owner's presentation tick: resolves the cached
    /// player, tests the deck span and calls <see cref="SuspensionBridgeDynamics.Tick"/>.
    /// Cheap: the player node is cached and only re-resolved after a zone rebuild, and
    /// the dynamics puts itself to sleep beyond 84 m. Either call this, or call
    /// SuspensionDynamics.Tick with the owner's own position/on-deck pair.
    /// </summary>
    internal void TickSuspensionDynamics(double delta)
    {
        if (_suspensionDynamics is not { IsReady: true } dynamics) return;
        if (LifePlayer() is not { } player) return;
        var at = player.GlobalPosition;
        var onDeck = Mathf.Abs(at.X - SuspensionBridgeX) < 1.2f
            && at.Z < GorgeNearRim(at.X) && at.Z > GorgeFarRim(at.X);
        dynamics.Tick(delta, at, onDeck);
    }

    /// <summary>Applies the saved state: intact (walkable) or broken (gone, collision off).</summary>
    private void UpdateSuspensionBridge()
    {
        if (_suspensionIntact is null || _suspensionBroken is null || _suspensionDeckBody is null || _suspensionCollapsing) return;
        var broken = SuspensionBridgeBroken;
        if (!broken)
            foreach (var (part, rest) in _suspensionRest) part.Transform = rest;   // a new session restores the deck
        _suspensionIntact.Visible = !broken;
        _suspensionBroken.Visible = broken;
        _suspensionDeckBody.CollisionLayer = broken ? 0u : 1u;
        SetSuspensionGapClosed(broken);
    }

    private void SetSuspensionGapClosed(bool closed)
    {
        if (_suspensionGapBlocker is null) return;
        _suspensionGapBlocker.Visible = closed;
        _suspensionGapBlocker.CollisionLayer = closed ? 2u : 0u;
    }

    internal bool SuspensionBridgeBroken => _runtimeBridge is { IsPhotoWorldsCampaign: false } bridge
        && bridge.SelectWorldProps() is { } props
        && props.TryGetProperty(SuspensionBridgeStateId, out var state) && state.ValueKind == JsonValueKind.Object
        && state.TryGetProperty("broken", out var broken) && broken.ValueKind == JsonValueKind.True;

    /// <summary>Per frame: once Aidar has stood on the forest side after the night of the
    /// blizzard, stepping back onto the village rim brings the bridge down behind him.</summary>
    private void WatchSuspensionBridge()
    {
        if (_suspensionIntact is null || _suspensionCollapsing
            || _runtimeBridge is not { IsPhotoWorldsCampaign: false } bridge) return;
        if (GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player || ActiveZoneId is not ("village_day" or "zirat_road" or "kara_urman_night")) return;
        // Ordered cheap-to-expensive: both properties read the same immutable kernel
        // snapshot, but SuspensionBridgeBroken additionally walks into the nested
        // "broken" object. All four conditions are conjunctive guards with no side
        // effects, so the set of frames that reaches the collapse code is identical.
        if (!bridge.FirstNightPassed) return;
        if (SuspensionBridgeBroken) return;
        var z = player.GlobalPosition.Z;
        var x = player.GlobalPosition.X;
        if (z < GorgeFarRim(x) - 1f) _suspensionVisitedFar = true;
        else if (_suspensionVisitedFar && z > GorgeNearRim(x) + 1.5f && Mathf.Abs(x - SuspensionBridgeX) < 6f)
            CollapseSuspensionBridge();
    }

    private async void CollapseSuspensionBridge()
    {
        _suspensionCollapsing = true;
        // Close both ends before dropping support. Waiting for the tween and
        // the saved state used to leave a walk into open air for several seconds.
        SetSuspensionGapClosed(true);
        _suspensionDeckBody!.CollisionLayer = 0u;
        var centre = new Vector3(SuspensionBridgeX, (float)AgentBAct1HeightField.CollisionGround(SuspensionBridgeX, GorgeNearRim(0)), GorgeCentreZ(0));
        UiFoley.PlayWorld(this, centre, "forest/branch_crack", -6f, 60f, 1f);
        var fall = CreateTween().SetParallel();
        var index = 0;
        foreach (var part in _suspensionIntact!.GetChildren().OfType<Node3D>())
        {
            var delay = .04f * (index++ % 30);
            fall.TweenProperty(part, "position:y", part.Position.Y - 11f, 1.6f).SetDelay(delay)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            fall.TweenProperty(part, "rotation:z", part.Rotation.Z + (index % 2 == 0 ? .9f : -.7f), 1.6f).SetDelay(delay);
        }
        await ToSignal(fall, Tween.SignalName.Finished);
        UiFoley.PlayWorld(this, centre + Vector3.Down * 8f, "forest/wind_gust", -10f, 60f, 1f);
        if (_runtimeBridge is not null)
            await _runtimeBridge.DispatchWorldPropsAsync(new JsonArray { new JsonObject { ["propId"] = SuspensionBridgeStateId, ["broken"] = true } });
        _suspensionCollapsing = false;
        UpdateSuspensionBridge();
    }

    /// <summary>Presentation and props authored when this was a 9 m river channel (trees, banks,
    /// rocks, the old kara-side dressing) can now stand inside the gorge. Hide everything whose
    /// centre lies within the cut, except the gorge's own dressing, the bridge and the terrain;
    /// disable any collision shape there for the same reason. Foliage multimeshes lose only the
    /// instances that stand in the cut.</summary>
    private void ClearGorgeOfLegacyPresentation()
    {
        static bool Inside(Vector3 p) =>
            Mathf.Abs(p.Z - GorgeCentreZ(p.X)) < (float)AgentBAct1HeightField.GorgeHalfWidth - .6f;
        bool Keep(Node node)
        {
            for (var n = node; n is not null && n != this; n = n.GetParent())
            {
                var name = n.Name.ToString();
                if (name is "VillageForestGorge" or "AgentB_TerrainCollision" or "AgentB_TerrainRoadKit" || n is InteractionTarget) return true;
            }
            return false;
        }
        int hidden = 0, shapes = 0, instances = 0;
        foreach (var mesh in FindDescendants<MeshInstance3D>(this).ToArray())
        {
            if (mesh.Mesh is null || !mesh.IsVisibleInTree() || Keep(mesh)) continue;
            var centre = mesh.GlobalTransform * mesh.Mesh.GetAabb().GetCenter();
            if (mesh.Mesh.GetAabb().Size.Length() > 60f)
            {
                var box = mesh.GlobalTransform * mesh.Mesh.GetAabb();
                if (box.Position.Z < GorgeCentreZ(box.GetCenter().X) && box.End.Z > GorgeCentreZ(box.GetCenter().X)
                    && box.Position.X < 60 && box.End.X > -60 && mesh.Name != "Terrain_Main")
                    GD.Print($"act1-gorge-clear: large mesh spans the gorge: {mesh.GetPath()} box={box.Position}..{box.End}");
                continue;
            }
            if (!Inside(centre))
            {
                var b2 = mesh.GlobalTransform * mesh.Mesh.GetAabb();
                var cz = GorgeCentreZ(b2.GetCenter().X);
                if (System.Environment.GetEnvironmentVariable("URMAN_GORGE_DEBUG") == "1" && b2.Position.Z < cz + 4 && b2.End.Z > cz - 4
                    && b2.End.X > -50 && b2.Position.X < 50 && b2.End.Y > -2f)
                    GD.Print($"act1-gorge-clear: crosses the cut: {mesh.GetPath()} box={b2.Position}..{b2.End}");
                continue;
            }
            mesh.Visible = false; hidden++;
        }
        // The authored terrain/road kit predates the gorge: any of its pieces that are not the
        // rebuilt terrain or a conformed road ribbon and reach into the cut are hidden too.
        if (FindChild("AgentB_TerrainRoadKit", true, false) is Node3D roadKit)
            foreach (var mesh in FindDescendants<MeshInstance3D>(roadKit).ToArray())
            {
                if (mesh.Mesh is null || !mesh.IsVisibleInTree() || mesh.Name == "Terrain_Main") continue;
                var box = mesh.GlobalTransform * mesh.Mesh.GetAabb();
                var cz = GorgeCentreZ(box.GetCenter().X);
                if (box.Position.Z > cz + (float)AgentBAct1HeightField.GorgeHalfWidth - .6f
                    || box.End.Z < cz - (float)AgentBAct1HeightField.GorgeHalfWidth + .6f) continue;
                if (mesh.Name.ToString().StartsWith("Road_", StringComparison.Ordinal)
                    || mesh.Name.ToString().StartsWith("Grade_", StringComparison.Ordinal)) continue;   // conformed down into the cut
                GD.Print($"act1-gorge-clear: road kit piece in the cut hidden: {mesh.Name} box={box.Position}..{box.End}");
                mesh.Visible = false; hidden++;
            }
        foreach (var shape in FindDescendants<CollisionShape3D>(this).ToArray())
        {
            if (shape.Disabled || Keep(shape) || !Inside(shape.GlobalPosition)) continue;
            if (shape.Shape is ConcavePolygonShape3D or HeightMapShape3D) continue;
            shape.Disabled = true; shapes++;
        }
        foreach (var multi in FindDescendants<MultiMeshInstance3D>(this).ToArray())
        {
            if (multi.Multimesh is not { } mm || Keep(multi)) continue;
            var count = mm.VisibleInstanceCount < 0 ? mm.InstanceCount : mm.VisibleInstanceCount;
            for (var i = 0; i < count; i++)
            {
                var t = mm.GetInstanceTransform(i);
                if (!Inside(multi.GlobalTransform * t.Origin)) continue;
                mm.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.One * .0001f), t.Origin + Vector3.Down * 40f));
                instances++;
            }
        }
        if (System.Environment.GetEnvironmentVariable("URMAN_GORGE_DEBUG") == "1")
            foreach (var mesh in FindDescendants<MeshInstance3D>(this).ToArray())
            {
                if (mesh.Mesh is null || !mesh.IsVisibleInTree() || mesh.Name == "Terrain_Main") continue;
                var box = mesh.GlobalTransform * mesh.Mesh.GetAabb();
                if (box.End.X < -40 || box.Position.X > 40) continue;
                var cz = GorgeCentreZ(box.GetCenter().X);
                if (box.Position.Z > cz + 7.4f || box.End.Z < cz - 7.4f) continue;
                for (var t = 0f; t <= 1f; t += .25f)
                {
                    var p = box.Position + box.Size * new Vector3(t, 0, t);
                    if (Inside(p) && box.Position.Y > AgentBAct1HeightField.CollisionGround(p.X, p.Z) + .4f)
                    { GD.Print($"act1-gorge-float: {mesh.GetPath()} box={box.Position}..{box.End}"); break; }
                }
            }
        SetMeta("gorgeClearedMeshes", hidden);
        GD.Print($"act1-gorge-clear: hidden={hidden} shapesDisabled={shapes} foliageInstances={instances}");
    }
}
