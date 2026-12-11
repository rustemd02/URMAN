using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private void BuildWoodland(Node3D owner, List<Transform3D> birches, Func<float, float, Vector2> alongRoute,
        Vector2 start, Vector2 doorstep, Vector2 hut, Vector2 eye)
    {
        var grass = new List<Transform3D>();
        var herbs = new List<Transform3D>();
        var shrubs = new List<Transform3D>();
        var low = GraphicsQuality.Low;
        var rng = new Random(190739);
        float Range(float min, float max) => Mathf.Lerp(min, max, rng.NextSingle());
        static float Distance(Vector2 p, Vector2 a, Vector2 b)
        {
            var delta = b - a;
            return p.DistanceTo(a + delta * Mathf.Clamp((p - a).Dot(delta) / delta.LengthSquared(), 0, 1));
        }
        static Vector3 Ground(Vector2 p) => new(p.X, ForestGroundHeight(p.X, p.Y), p.Y);
        Basis Size(float w, float h, float d) => new Basis(Vector3.Up, Range(0, Mathf.Tau))
            * Basis.FromScale(new Vector3(w,h,d));
        Vector2 Offset(float radius) => Vector2.FromAngle(Range(0, Mathf.Tau)) * Range(.05f, radius);
        // The narrow boot trail from the road to the hut is a second path.
        // Low plants can grow in the window sightline; trunks and tall scrub cannot.
        float Clearance(Vector2 p) => Mathf.Min(PrologueRouteProgress(p).Lateral, Distance(p, start, doorstep));
        bool Open(Vector2 p) => p.DistanceSquaredTo(hut) > 14f
            && !InsidePrologueStopClearing(p) && !InsidePrologueRoadContinuation(p);

        void Patch(Vector2 p)
        {
            if (!Open(p)) return;
            var room = Clearance(p);
            if (room < .88f) return;
            var radius = Mathf.Clamp(room - .78f, .09f, .80f);
            var scale = Range(.77f, 1.49f) * Mathf.Lerp(.57f, 1f, Mathf.SmoothStep(.84f, 2.25f, room));
            int count = low ? 4 : 7;
            for (int j = 0; j < count; j++)
            {
                var root = p + Offset(radius);
                if (!Open(root)) continue;
                var size = scale * Range(.65f, 1.12f);
                var broad = j == 0 && room > 1.62f && rng.NextSingle() < .49f;
                var width = size * Range(1.02f, 1.42f);
                (broad ? herbs : grass).Add(new(Size(width, size, size), Ground(root) - Vector3.Up * .051f));
            }
        }

        var path = start.DirectionTo(doorstep);
        for (int edge = -1; edge <= 1; edge += 2)
        {
            for (float s = 0; s < start.DistanceTo(doorstep); s += Range(.15f,.34f))
            {
                Patch(start + path * s + path.Orthogonal() * edge * Range(.97f, 1.65f));
                Patch(start + path * s + path.Orthogonal() * edge * Range(1.75f, 4.65f));
            }
            for (float s = 0; s < PrologueRouteLength; s += Range(.26f,.58f))
            {
                Patch(alongRoute(s, edge * Range(1.12f, 2.4f)));
                Patch(alongRoute(s, edge * Range(2.5f, 8.5f)));
            }
        }

        // Break up the space between the trunks with banks of hazel and
        // bramble. Each peripheral spray is seated separately on the slope.
        void Scrub(Vector2 p)
        {
            if (!Open(p) || p.DistanceTo(hut) < 5f) return;
            var clearance = Clearance(p);
            if (clearance < 2.55f) return;
            float height = Range(.68f, 1.94f);
            if (clearance < 4.6f || Distance(p, eye, hut) < 3.25f) height *= .48f;
            var basePoint = Ground(p);
            shrubs.Add(new(Size(height * 1.66f, height * 1.45f, height * 1.35f),
                basePoint + Vector3.Up * (.41f * height)));
            for (int j = 0; j < (low ? 2 : 4); j++)
            {
                var q = p + Offset(height * .72f);
                if (!Open(q)) continue;
                var h = height * Range(.49f, .92f);
                shrubs.Add(new(Size(h * 1.56f, h, h * 1.32f), Ground(q) + Vector3.Up * (.29f * h)));
            }
        }
        for (int i = 0; i < (low ? 220 : 355); i++)
        {
            var bank = alongRoute(Range(-12f, PrologueRouteLength + 12f), (i % 2 == 0 ? 1 : -1) * Range(4f, 24f));
            Scrub(bank);
            Scrub(bank + Offset(2.2f));
        }
        for (int i = 0; i < 53; i++)
            Scrub(start.Lerp(doorstep, rng.NextSingle()) + path.Orthogonal()
                * (i % 2 == 0 ? 1 : -1) * Range(3.1f, 9.2f));

        var source = _thicketMeshes["BirchLod1"];
        var crowns = BirchCrowns(source.Mesh, birches.Select(root => root * source.Local));
        foreach (var key in new[] { "Meadow", "Herbs", "Leaves" }) EnsureThicketMesh(key);
        AddThicketBatches(owner, "Verge", "Meadow", grass, false, cell: 14, end: low ? 22 : 32, endMargin: 4);
        AddThicketBatches(owner, "Herbs", "Herbs", herbs, false, cell: 17, end: 34, endMargin: 4);
        AddThicketBatches(owner, "Hazel", "Leaves", shrubs, false, cell: 19, end: low ? 36 : 52, endMargin: 6);
        AddThicketBatches(owner, "BirchLeaves", "Leaves", crowns, false, cell: 28, end: low ? 55 : 78, endMargin: 7);
    }

    private static List<Transform3D> BirchCrowns(Mesh wood, IEnumerable<Transform3D> trees)
    {
        var tips = Act1ConnectedWorld.ForestBranchTips(wood);
        var crowns = new List<Transform3D>();
        var rng = new Random(2319);
        foreach (var tree in trees)
        foreach (var tip in tips)
        {
            var local = new Vector3(tip.X * .82f, tip.Y * (tip.Y > .94f ? .91f : 1f), tip.Z * .82f);
            var span = .32f + rng.NextSingle() * .13f;
            var size = new Vector3(span, .32f + rng.NextSingle() * .14f, span * .83f);
            var turn = new Basis(Vector3.Up, rng.NextSingle() * Mathf.Tau);
            crowns.Add(new(tree.Basis * turn * Basis.FromScale(size), tree * local));
        }
        return crowns;
    }

    // The later photograph uses a different set of trees, routes and sightlines.
    // Only dress the existing stands here, under the same visibility parent.
    private static void BuildEpisodeWoodland(Node3D owner, Mesh birch, IEnumerable<Vector2> roots,
        Func<Vector2, float> clearance, Func<Vector2, float, bool> nearPhoto)
    {
        var rng = new Random(471);
        var leaves = Act1ConnectedWorld.ForestLeafCluster();
        var birches = owner.FindChildren("WinterBirch_LOD1", "MeshInstance3D", true, false)
            .OfType<MeshInstance3D>().Select(tree => owner.GlobalTransform.AffineInverse() * tree.GlobalTransform);
        var crowns = BirchCrowns(birch, birches);
        var shrubs = new List<Transform3D>();
        var grass = new List<Transform3D>();
        foreach (var root in roots)
        {
            float space = clearance(root);
            if (space > 24f || space < 2.8f || nearPhoto(root, 2f)) continue;
            for (int i = 0; i < (GraphicsQuality.Low ? 6 : 12); i++)
            {
                var offset = Vector2.FromAngle(i * 2.4f) * (.38f + rng.NextSingle() * .97f);
                var p = root + offset;
                var h = .60f + .78f * rng.NextSingle();
                var yaw = new Basis(Vector3.Up, rng.NextSingle() * Mathf.Tau);
                var pos = new Vector3(p.X, ForestGroundHeight(p.X, p.Y), p.Y);
                if (i < 2 && space > 4f)
                    shrubs.Add(new(yaw * Basis.FromScale(new Vector3(1.7f, 1.14f, 1.45f) * h),
                        pos + Vector3.Up * (.31f * h)));
                else grass.Add(new(yaw.Scaled(Vector3.One * h), pos - Vector3.Up * .049f));
            }
        }
        void Publish(string kind, Mesh mesh, List<Transform3D> items, float range)
        {
            foreach (var group in items.GroupBy(t => new Vector2I(Mathf.FloorToInt(t.Origin.X / 26),
                         Mathf.FloorToInt(t.Origin.Z / 26))))
            {
                var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = mesh, InstanceCount = group.Count() };
                int index = 0;
                foreach (var t in group) multi.SetInstanceTransform(index++, t);
                owner.AddChild(new MultiMeshInstance3D { Name = $"{kind}_{group.Key.X}_{group.Key.Y}",
                    Multimesh = multi, VisibilityRangeEnd = range, ExtraCullMargin = .24f,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            }
        }
        Publish("BirchLeaves", leaves, crowns, 79f);
        Publish("Underwood", leaves, shrubs, 47f);
        Publish("Verge", Act1ConnectedWorld.Meadow(), grass, 33f);
    }
}
