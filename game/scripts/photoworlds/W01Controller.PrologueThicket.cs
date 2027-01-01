using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>
/// The nightmare's Meshy pine forest is built only when pw-prologue is shown.
/// Local batches keep distant crowns cheap; nearby trunks and the closed hut
/// have contacts while the authored walking lane remains clear.
/// </summary>
public partial class W01Controller
{
    private const string PineScenePath = "res://assets/models/act1/urman_winter_pine_meshy_v1.glb";
    private const string BirchScenePath = "res://assets/models/act1/urman_winter_birch_meshy_v2.glb";
    private const string DeadTreeScenePath = "res://assets/models/act1/urman_winter_dead_tree.glb";
    private const float ThicketCellSize = 16f;
    private const float ThicketPreloadMeters = 20f;
    private const float ThicketReleaseHysteresisMeters = 24f;
    private Node3D? _prologueThicket;
    private bool _prologueThicketFailed;
    private readonly List<ThicketBatchCell> _thicketBatchCells = new();
    private readonly Dictionary<string, (Mesh Mesh, Transform3D Local)> _thicketMeshes = new(StringComparer.Ordinal);
    private global::Godot.Timer? _thicketStreamTimer;
    private string? _lastThicketStreamAnchor;
    private bool _thicketAnchorLogPending;
    private int _thicketTreePlacements;

    private sealed class ThicketBatchCell
    {
        public string Name { get; init; } = string.Empty;
        public string MeshKey { get; init; } = string.Empty;
        public Transform3D[] InstanceTransforms { get; init; } = Array.Empty<Transform3D>();
        public Vector3 Origin { get; init; }
        public Vector3 BoundsCenter { get; init; }
        public Aabb LocalBounds { get; init; }
        public float LoadRadius { get; init; }
        public float UnloadRadius { get; init; }
        public float VisibilityBegin { get; init; }
        public float VisibilityBeginMargin { get; init; }
        public float VisibilityEnd { get; init; }
        public float VisibilityEndMargin { get; init; }
        public bool CastShadow { get; init; }
        public Node3D Parent { get; init; } = null!;
        public MultiMeshInstance3D? Instance { get; set; }
    }

    private void SetPrologueThicketVisible(bool visible)
    {
        if (visible && _prologueThicket is null)
        {
            try { BuildPrologueThicket(); }
            catch (Exception error)
            {
                // The prologue stays playable on the authored forest alone.
                GD.PushWarning($"W01 prologue thicket was not built: {error.Message}");
                _prologueThicketFailed = true;
                _thicketBatchCells.Clear();
                _thicketMeshes.Clear();
                _thicketStreamTimer?.Stop();
                if (_prologueThicket is { } partial && GodotObject.IsInstanceValid(partial))
                {
                    // Keep existing stop/landmark owners and their live interaction references.
                    foreach (var child in partial.GetChildren())
                    {
                        if (child.Name.ToString() is "PrologueBusStop" or "ForestBeyondTrail" or "ForestersWinterHut") continue;
                        if (child is Node3D spatial) spatial.Visible = false;
                        foreach (var contact in Descendants<StaticBody3D>(child)) contact.CollisionLayer = 0u;
                        partial.RemoveChild(child);
                        child.QueueFree();
                    }
                }
                else
                {
                    _prologueThicket = new Node3D { Name = "PrologueThicket" };
                    AddChild(_prologueThicket);
                }
                EnsureForestBackground();
            }
        }
        if (_prologueThicket is { } thicket && GodotObject.IsInstanceValid(thicket))
        {
            if (!visible || !thicket.Visible || _mistOpening < 0f)
                SetBranchOpening(visible ? 0f : 1f);
            thicket.Visible = visible;
            foreach(var body in Descendants<StaticBody3D>(thicket))body.CollisionLayer=visible?1u:0u;
        }

        if (!visible)
        {
            _thicketStreamTimer?.Stop();
            ReleaseThicketBatchInstances();
            _thicketMeshes.Clear();
            _lastThicketStreamAnchor = null;
            _thicketAnchorLogPending = false;
            return;
        }

        if (_prologueThicketFailed) return;
        try
        {
            EnsureThicketStreamTimer();
            RefreshThicketStream();
            if (_prologueThicketFailed) return;
            _thicketStreamTimer!.Start();
        }
        catch (Exception error)
        {
            DisableThicketStream(error);
        }
    }

    // Forest tuning.
    private const float PrologueBirchShare = .24f;
    private const float PrologueTreeSink = .028f;

    private void BuildPrologueThicket()
    {
        var started = Time.GetTicksMsec();
        var thicket = new Node3D { Name = "PrologueThicket" };
        thicket.SetMeta("presentationOnly", true);
        AddChild(thicket);
        _prologueThicket = thicket;

        var originalGround = GroundBoundsLocal();
        var ground = originalGround.Grow(32f);
        BuildPrologueStop(thicket);
        BuildPrologueForestLandmarks(thicket);
        BuildBeacons(thicket);
        BuildBranchMist(thicket);
        var roadside = BuildPrologueLandscape(thicket, originalGround);
        LoadThicketMeshLibrary();
        var dead = _thicketMeshes["DeadTree"];
        var deadBounds = dead.Mesh.GetAabb();
        var deadTrunkRadius = MeasureTrunkRadius(dead.Mesh, deadBounds, .08f, .22f);

        var rng = new RandomNumberGenerator { Seed = 0x55524d36 };
        var exclusions = new (Vector2 Centre, float Radius)[]
        {
            (Vector2.Zero, 3.5f),
            (new Vector2(BranchF01.X, BranchF01.Z), 5.5f),
            (new Vector2(PrologueHutPosition.X, PrologueHutPosition.Z), 3.5f),
            (new Vector2(PrologueF03.X, PrologueF03.Z), 3.8f)
        };
        static Vector2 Xz(Vector3 p) => new(p.X, p.Z);
        var shoulder = Xz(HutPathStart);
        var threshold = Xz(HutTrailPoint(1f));
        var shelterEye = Xz(GetNode<Node3D>("Anchors/F00").Position);
        var window = Xz(PrologueHutPosition);
        static float DistanceToLane(Vector2 point, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            return point.DistanceTo(a + ab * Mathf.Clamp((point - a).Dot(ab) / ab.LengthSquared(), 0f, 1f));
        }
        bool Free(Vector2 point, float lane)
        {
            if (point.X < ground.Position.X + 1f || point.X > ground.End.X - 1f
                || point.Y < ground.Position.Z + 1f || point.Y > ground.End.Z - 1f) return false;
            if (PrologueRouteProgress(point).Lateral < lane) return false;
            if (InsidePrologueStopClearing(point) || InsidePrologueRoadContinuation(point)) return false;
            foreach (var (centre, radius) in exclusions)
                if (point.DistanceTo(centre) < radius) return false;
            // Leave room for the branches as well as for the trunk. The familiar
            // window must remain visible from the roof, and the boot trail passable.
            if (DistanceToLane(point, threshold, Xz(LoopCrossing)) < lane + 1.6f
                || DistanceToLane(point, threshold, Xz(PrologueRoutePoint(49f, 0))) < lane + 1.6f
                || DistanceToLane(point, shoulder, threshold) < 4.8f + lane
                || DistanceToLane(point, shelterEye, window) < 4.7f + lane) return false;
            return true;
        }
        Vector2 AlongRoute(float progress, float side)
        {
            var at = PrologueRoutePoint(progress, side);
            // RoutePoint deliberately clamps gameplay to the route. The forest
            // must continue behind the start and beyond its end, not collapse
            // those extra rows onto the same endpoint.
            if (progress < 0 || progress > PrologueRouteLength)
            {
                var end = progress > PrologueRouteLength;
                var a = end ? PrologueTrailNodes[^2] : PrologueTrailNodes[0];
                var b = end ? PrologueTrailNodes[^1] : PrologueTrailNodes[1];
                var direction = new Vector2(b.X-a.X,b.Z-a.Z).Normalized();
                var extra = end ? progress-PrologueRouteLength : progress;
                at += new Vector3(direction.X,0,direction.Y)*extra;
            }
            return new Vector2(at.X, at.Z);
        }
        float Lean(float maxDegrees) => Mathf.DegToRad(rng.RandfRange(-maxDegrees, maxDegrees));

        // The stand: the project's own Meshy spruce and birch. The full models
        // stand where the torch can reach them, the lighter ones behind, and the
        // four-triangle cards only where the dark has already taken the detail.
        // Every tree goes into one list per species; the level of detail is chosen
        // at runtime by the camera's distance to each cell (see AddThicketLodBatches).
        var pines = new List<Transform3D>();
        var birches = new List<Transform3D>();
        var trunks=new StaticBody3D { Name="PrologueMeshyTrunkContacts",CollisionLayer=1,CollisionMask=0 };
        thicket.AddChild(trunks);
        var planted = new List<(Vector2 At, float Radius)>();
        var trees = 0;
        void Plant(Vector2 point, float lateral)
        {
            var white = rng.Randf() < PrologueBirchShare;
            var height = white ? rng.RandfRange(12f, 19f) : rng.RandfRange(15f, 25f);
            var girth = height * (white ? rng.RandfRange(.7f, .9f) : rng.RandfRange(.62f, .86f));
            var trunk = (white ? .016f : .022f) * girth;
            if (!Free(point, 1.05f + trunk)) return;
            foreach (var (at, radius) in planted)
                if (at.DistanceSquaredTo(point) < (radius+trunk+1.15f)*(radius+trunk+1.15f)) return;
            planted.Add((point,trunk));
            var basis = new Basis(Vector3.Up,rng.RandfRange(0,Mathf.Tau))
                * new Basis(Vector3.Right,Lean(white ? 4f : 2f))
                * Basis.FromScale(new Vector3(girth,height,girth));
            // Open the inside of the last bend towards the headlights. Keep the
            // original scatter reservations, then move both roots and their contacts.
            if (!white && (point.DistanceSquaredTo(new(67.27f, 127.32f)) < .04f
                || point.DistanceSquaredTo(new(71.03f, 133.95f)) < .04f))
                point.X -= 1.5f;
            // Set a little into the snow: the modelled root flare stays under the drift.
            var pose = new Transform3D(basis,new Vector3(point.X,ForestGroundHeight(point.X,point.Y)-height*PrologueTreeSink,point.Y));
            (white ? birches : pines).Add(pose);
            if (lateral < 7f)
            {
                // The birch widens and leans at eye height. Leave the authored
                // boot lane clear without reseeding the stand around it.
                var radiusAtEye = white
                    ? Mathf.Min(.035f * girth, PrologueRouteProgress(point).Lateral - ForestStandingLaneHalfWidth)
                    : trunk;
                trunks.AddChild(new CollisionShape3D {
                    Position = pose.Origin + Vector3.Up * 1.80f,
                    Shape = new CylinderShape3D { Radius = radiusAtEye, Height = 3f }
                });
            }
            trees++;
        }
        for (var progress=-18f; progress<PrologueRouteLength+25f; progress+=rng.RandfRange(2.6f,4.2f))
            foreach (var edge in new[]{-1f,1f})
            {
                var lateral=rng.RandfRange(2.3f,5.2f);
                Plant(AlongRoute(progress,edge*lateral),lateral);
            }
        // Fill a real area at both ends as well as along the walk. In particular
        // looking back at spawn no longer reveals the end of a tree strip.
        for(var index=0;index<2400;index++)
        {
            var progress=rng.RandfRange(-32f,PrologueRouteLength+40f);
            var lateral=rng.RandfRange(4.5f,48f);
            var point=AlongRoute(progress,(rng.Randf()<.5f?-1:1)*lateral)
                +new Vector2(rng.RandfRange(-2f,2f),rng.RandfRange(-2f,2f));
            Plant(point,PrologueRouteProgress(point).Lateral);
        }
        // A staggered edge of young firs breaks the long sight line down the
        // main clearing. These use the existing visual batches, never trunk contacts.
        // Leave the lantern crossing and the turn out of the doorway unobstructed.
        var fork = new RandomNumberGenerator { Seed = 0x46495253 };
        var firs = new List<Transform3D>();
        var join = Xz(PrologueRoutePoint(46, 0));
        var exitTurn = Xz(HutTrailPoint(1f)
            + Vector3.Up.Cross((HutPathStart - PrologueHutPosition).Slide(Vector3.Up).Normalized()) * 4.4f);
        bool CanPlantFir(Vector2 point, float width)
        {
            var clearance = 1.8f + width * .24f;
            if (DistanceToLane(point, threshold, Xz(LoopCrossing)) < clearance
                || DistanceToLane(point, threshold, exitTurn) < clearance
                || DistanceToLane(point, exitTurn, join) < clearance
                || DistanceToLane(point, join, Xz(BranchF01)) < clearance
                || DistanceToLane(point, shelterEye, window) < clearance + .6f
                || DistanceToLane(point, shoulder, threshold) < clearance
                || point.DistanceTo(Xz(LoopCrossing)) < clearance + 1f
                || point.DistanceTo(window) < clearance + 1.5f) return false;
            foreach (var (at, radius) in planted)
                if (point.DistanceTo(at) < radius + .9f) return false;
            return true;
        }
        void Fir(float u, float v, float height)
        {
            var root = StopPoint(u, v);
            var point = Xz(root);
            var width = height * fork.RandfRange(.64f, .8f);
            if (!CanPlantFir(point, width)) return;
            var basis = new Basis(Vector3.Up, fork.RandfRange(0, Mathf.Tau))
                * Basis.FromScale(new Vector3(width, height, width));
            firs.Add(new Transform3D(basis, root - Vector3.Up * (height * PrologueTreeSink)));
            planted.Add((point, .022f * width));
        }
        for (var u = 12f; u < 49f; u += fork.RandfRange(1.7f, 3.1f))
        {
            Fir(u, fork.RandfRange(3.2f, 5.2f), fork.RandfRange(5.5f, 12f));
            Fir(u + .85f, fork.RandfRange(1.3f, 3.4f), fork.RandfRange(2.4f, 6.2f));
            if (u > 31f)
                Fir(u - .5f, fork.RandfRange(-1.6f, .4f), fork.RandfRange(4f, 9.5f));
        }
        // Low clusters fill the gaps below the crowns, not the walking corridor.
        for (var i = 0; i < 36; i++)
            Fir(fork.RandfRange(29, 48), fork.RandfRange(-4.8f, 4.5f), fork.RandfRange(1.5f, 4f));
        // Two pockets on the bare left bank, beyond the actual curved boot trail.
        // Append after the seeded fork so none of its existing trees move.
        Fir(15f, -9f, 4.6f);
        Fir(16.5f, -8.1f, 1.7f);
        Fir(17.7f, -9.6f, 2.4f);
        Fir(30f, -10.7f, 5.6f);
        Fir(31.7f, -9.6f, 1.8f);
        Fir(33f, -11.2f, 3.1f);
        // The visitor now swings out past the window. Keep the actual prints clear
        // through F01, including the low boughs. Move only offending firs after
        // the seeded scatter so the rest of the forest stays exactly in place.
        if (_escapeTracks is { } escape && _stepsToBranch > 0)
        {
            var prints = escape.GetChild<MultiMeshInstance3D>(0).Multimesh;
            var walk = new Vector2[_stepsToBranch + 1];
            walk[0] = threshold;
            for (var i = 0; i < _stepsToBranch; i++)
                walk[i + 1] = Xz(prints.GetInstanceTransform(i).Origin);
            bool CoversWalk(Vector2 point, float width)
            {
                for (var i = 1; i < walk.Length; i++)
                    if (DistanceToLane(point, walk[i - 1], walk[i]) < 1.15f + .26f * width) return true;
                return false;
            }
            for (var i = firs.Count - 1; i >= 0; i--)
            {
                var pose = firs[i];
                var at = Xz(pose.Origin);
                var width = pose.Basis.X.Length();
                if (!CoversWalk(at, width)) continue;
                var moved = false;
                for (var offset = 0; offset < 48; offset++)
                {
                    var point = at + Vector2.FromAngle(Mathf.Tau * (offset % 12) / 12f) * (1.4f * (1 + offset / 12));
                    if (CoversWalk(point, width) || !CanPlantFir(point, width)) continue;
                    var y = ForestGroundHeight(point.X, point.Y) - pose.Basis.Y.Length() * PrologueTreeSink;
                    firs[i] = new Transform3D(pose.Basis, new Vector3(point.X, y, point.Y));
                    planted.Add((point, .022f * width));
                    moved = true;
                    break;
                }
                if (!moved) firs.RemoveAt(i);
            }
        }
        if (firs.Count > 0)
            AddThicketBatches(thicket, "ForkFirs", "PineLod1", firs, castShadow: true, cell: 16f, end: 65f, endMargin: 8f);
        trees += firs.Count;
        AddThicketLodBatches(thicket, "MeshyPine", "PineLod0", "PineLod1", "PineLod2", pines);
        AddThicketLodBatches(thicket, "MeshyBirch", "BirchLod0", "BirchLod1", "BirchLod2", birches);
        if (VillageSeason.Winter) BuildRoadsideDrifts(thicket, pines, birches, roadside, firs);
        var undergrowth=new List<Transform3D>();
        for(var index=0;index<170;index++)
        {
            var point=AlongRoute(rng.RandfRange(-18f,PrologueRouteLength+22f),
                (rng.Randf()<.5f?-1:1)*rng.RandfRange(3.4f,17f));
            var height=rng.RandfRange(2.1f,4.5f);
            if(!Free(point,2.5f))continue;
            undergrowth.Add(new Transform3D(new Basis(Vector3.Up,rng.RandfRange(0,Mathf.Tau))
                *Basis.FromScale(new Vector3(height*.8f,height,height*.8f)),
                new(point.X,ForestGroundHeight(point.X,point.Y)-.04f,point.Y)));
        }
        AddThicketBatches(thicket, "MeshyYoungPines", "PineLod1", undergrowth, castShadow: false, cell: 16f, end: 42f, endMargin: 6f);

        // Leaning dead snags.
        var snags = new List<Transform3D>();
        for (var index = 0; index < 150; index++)
        {
            var progress = rng.RandfRange(-4f, PrologueRouteLength + 12f);
            var side = (rng.Randf() < .5f ? -1f : 1f) * Mathf.Lerp(3.2f, 26f, Mathf.Pow(rng.Randf(), 1.3f));
            var point = AlongRoute(progress, side);
            var height = rng.RandfRange(7f, 17f);
            var heightScale = height / deadBounds.Size.Y;
            var girth = heightScale * rng.RandfRange(.85f, 1.35f);
            var trunk = deadTrunkRadius * girth;
            if (!Free(point, 2.2f + trunk * 2.5f)) continue;
            var lean = new Basis(Vector3.Right, Lean(9f)) * new Basis(Vector3.Back, Lean(9f));
            var yaw = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau));
            var basis = lean * yaw * Basis.FromScale(new Vector3(girth, heightScale, girth));
            var root = new Vector3(point.X, ForestGroundHeight(point.X, point.Y) - deadBounds.Position.Y * heightScale - .1f, point.Y);
            snags.Add(new Transform3D(basis, root));

            if (Mathf.Abs(PrologueRouteProgress(point).Lateral) > 13f) continue;
            // Imported trunks bend away from their axis. Retire the floating
            // hollow discs and branch cones, preserving the placement sequence.
            if (rng.Randf() < .55f) { rng.Randf(); rng.Randf(); }
            int stubs = rng.RandiRange(1, 3);
            for (int i = 0; i < stubs * 4; i++) rng.Randf();
        }
        AddDeadTreeBatches(thicket, "DeadSnags", snags, castShadow: true, end: 62f);

        // Dead trees lying in the snow: never across the track.
        var fallen = new List<Transform3D>();
        for (var attempt = 0; attempt < 120 && fallen.Count < 18; attempt++)
        {
            var progress = rng.RandfRange(4f, PrologueRouteLength);
            var side = (rng.Randf() < .5f ? -1f : 1f) * rng.RandfRange(3.4f, 16f);
            var point = AlongRoute(progress, side);
            var length = rng.RandfRange(8f, 15f);
            var heightScale = length / deadBounds.Size.Y;
            var girth = heightScale * rng.RandfRange(.9f, 1.3f);
            var direction = new Vector2(1f, 0f).Rotated(rng.RandfRange(0f, Mathf.Tau));
            var clear = true;
            for (var sample = 0f; sample <= 1.001f && clear; sample += .1f)
                clear = Free(point + direction * length * sample, 2.3f);
            if (!clear) continue;
            var yaw = Mathf.Atan2(direction.X, direction.Y);
            var tilt = Mathf.DegToRad(rng.RandfRange(82f, 88f));
            if (!VillageSeason.Winter)
            {
                var end = point + direction * length;
                var rise = ForestGroundHeight(end.X, end.Y) - ForestGroundHeight(point.X, point.Y);
                tilt = Mathf.Pi * .5f - Mathf.Atan2(rise, length);
            }
            var basis = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, tilt)
                * new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau))
                * Basis.FromScale(new Vector3(girth, heightScale, girth));
            var y = ForestGroundHeight(point.X, point.Y) + deadTrunkRadius * girth * .55f;
            fallen.Add(new Transform3D(basis, new Vector3(point.X, y, point.Y)));
        }
        AddDeadTreeBatches(thicket, "Fallen", fallen, castShadow: false, end: 50f);

        if (!VillageSeason.Winter)
            BuildWoodland(thicket, birches, AlongRoute, shoulder, threshold, window, shelterEye);
        _thicketTreePlacements = trees;
        GD.Print($"w01-prologue-thicket: trees={trees} undergrowth={undergrowth.Count} snags={snags.Count} "
            + $"fallen={fallen.Count} built={Time.GetTicksMsec() - started}ms");
    }

    // The passenger window looks towards -u. Keep the powder off the verge,
    // the bend reflector and the shelter. One surface follows the existing roots.
    private void BuildRoadsideDrifts(Node3D owner, List<Transform3D> pines,
        List<Transform3D> birches, List<Transform3D> roadside, List<Transform3D> firs)
    {
        var (along, across) = PrologueStopAxes();
        var start = new Vector2(PrologueTrailNodes[0].X, PrologueTrailNodes[0].Z);
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        surface.SetSmoothGroup(0);
        // Rank by the actual winding approach. Reserve the other two sets of
        // tracks as well, even while the walk to the handset is still hidden.
        var prints = new List<Vector2>();
        int inbound = 0;
        foreach (var trail in new[] { _inboundTracks, _crossingTracks, _escapeTracks })
        {
            if (trail is null) continue;
            var soles = trail.GetChild<MultiMeshInstance3D>(0).Multimesh;
            for (var i = 0; i < soles.InstanceCount; i++)
            {
                var at = soles.GetInstanceTransform(i).Origin;
                prints.Add(new(at.X, at.Z));
            }
            if (trail == _inboundTracks) inbound = prints.Count;
        }
        var approach = new List<(Vector2 Root, float Foot, float Span, float Range)>();
        int vertices = 0;
        void Vertex(Vector2 p, float lift, float shade, float cover)
        {
            float y = Mathf.Max(ForestGroundHeight(p.X, p.Y), PrologueLandscapeHeight(p.X, p.Y));
            surface.SetUV(new Vector2(p.X, -p.Y) / 8f);
            surface.SetColor(new Color(.94f * shade, .97f * shade, .91f * shade, cover));
            surface.AddVertex(new Vector3(p.X, y + lift, p.Y));
            vertices++;
        }
        void Triangle(int a, int b, int c)
        {
            surface.AddIndex(a); surface.AddIndex(b); surface.AddIndex(c);
        }
        void Drift(Transform3D pose, float flare)
        {
            var root = new Vector2(pose.Origin.X, pose.Origin.Z);
            var offset = root - start;
            float v = offset.Dot(across);
            float u = offset.Dot(along) - PrologueRoadBend(v);
            float foot = pose.Basis.X.Length() * flare;
            if (u is >= 11f and <= 36f && v is >= -15f and <= 3f)
            {
                float reach = Mathf.Min(.66f, .19f + foot * 2f);
                float clear = 1.15f + foot + reach;
                float nearest = float.MaxValue;
                for (int i = 0; i < prints.Count; i++)
                {
                    float d = root.DistanceSquaredTo(prints[i]);
                    if (d < clear * clear) return;
                    if (i < inbound) nearest = Mathf.Min(nearest, d);
                }
                if (nearest < 64f) approach.Add((root, foot, reach, nearest));
                return;
            }
            if (v is < -50f or > -8.8f || u is < -18f or > .2f) return;
            Bank(root, foot, Mathf.Min(.86f, 1.36f - u - foot), 16);
        }
        void Bank(Vector2 root, float foot, float span, int spokes)
        {
            // The birch flares well beyond its contact cylinder. Scoop the
            // snow beside the bark, then let it rise on the sheltered side.
            if (span < .1f) return;
            float phase = root.X * 2.73f + root.Y * 1.41f;
            float settled = .5f + .5f * Mathf.Sin(root.X * 1.17f - root.Y * .81f);
            var wind = Vector2.FromAngle(-.64f + .74f * Mathf.Cos(phase));
            int centre = vertices;
            Vertex(root, .035f, .27f, 1f);
            for (int i = 0; i < spokes; i++)
            {
                float angle = Mathf.Tau * i / spokes;
                var axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float lee = .5f + .5f * axis.Dot(wind);
                float ripple = Mathf.Sin(3 * angle + phase) + .47f * Mathf.Cos(5 * angle - phase);
                float tail = span * (.63f + .37f * settled) * (.46f + .40f * lee + .086f * ripple);
                float bank = settled * lee * lee;
                float height = .04f + (.145f * bank + .01f * ripple) * Mathf.Min(1, span * 2);
                Vertex(root + axis * (foot * .77f), .02f + height * .45f, .39f, .93f);
                Vertex(root + axis * (foot + tail * .18f), height, .54f + .13f * bank, .61f + .16f * bank);
                // Fade over the actual grain and moon shadows before the edge reaches the snow.
                Vertex(root + axis * (foot + tail * .57f), .015f + height * .43f, .82f, .09f + .14f * bank);
                Vertex(root + axis * (foot + tail), .018f, 1f, 0f);
            }
            for (int i = 0; i < spokes; i++)
            {
                int a = centre + 1 + 4 * i, b = centre + 1 + 4 * ((i + 1) % spokes);
                Triangle(centre, a, b);
                for (int ring = 0; ring < 3; ring++, a++, b++)
                {
                    Triangle(a, a + 1, b + 1);
                    Triangle(a, b + 1, b);
                }
            }
        }
        foreach (var tree in pines) Drift(tree, .029f);
        foreach (var tree in roadside) Drift(tree, .029f);
        foreach (var tree in birches) Drift(tree, .052f);
        foreach (var tree in firs) Drift(tree, .029f);
        foreach (var bank in approach.OrderBy(b => b.Range).Take(16))
            Bank(bank.Root, bank.Foot, bank.Span, 10);
        if (vertices == 0) return;
        surface.GenerateNormals();
        owner.AddChild(new MeshInstance3D
        {
            Name = "RoadsideRootSnow", Mesh = surface.Commit(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = LoadTexture(FreshSnowTexturePath), VertexColorUseAsAlbedo = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, RenderPriority = -2,
                Roughness = .96f, MetallicSpecular = .06f
            }
        });
    }

    // The stream uses the same AABB centre and ring distances as GeometryInstance3D.
    // Twenty metres preloads before a cell can fade in; 24m of extra residency prevents turn-back thrash.
    private const float HeroRing = 16f, NearRing = 54f, FarRing = 100f;
    private const float ThicketStreamTickSeconds = .20f;
    private const int ThicketPrefetchCellsPerTick = 24;
    private static readonly (string Name, Vector2 Position)[] ThicketRouteAnchors =
    {
        ("F00", Vector2.Zero), ("F01", new Vector2(12f, 50f)),
        ("F02", new Vector2(45f, 95f)), ("F03", new Vector2(80f, 140f))
    };
    private static readonly string[] ThicketMeshKeys =
    {
        "PineLod0", "PineLod1", "PineLod2", "BirchLod0", "BirchLod1", "BirchLod2",
        "DeadTree", "DeadTreeLod0"
    };

    private void LoadThicketMeshLibrary()
    {
        foreach (var key in ThicketMeshKeys) EnsureThicketMesh(key);
    }

    private void EnsureThicketMesh(string key)
    {
        if (_thicketMeshes.ContainsKey(key)) return;
        _thicketMeshes.Add(key, key switch
        {
            "PineLod0" => LoadMeshFromScene(PineScenePath, "WinterPine_LOD0"),
            "PineLod1" => LoadMeshFromScene(PineScenePath, "WinterPine_LOD1"),
            "PineLod2" => LoadMeshFromScene(PineScenePath, "WinterPine_LOD2"),
            "BirchLod0" => LoadMeshFromScene(BirchScenePath, "WinterBirch_LOD0"),
            "BirchLod1" => LoadMeshFromScene(BirchScenePath, "WinterBirch_LOD1"),
            "BirchLod2" => LoadMeshFromScene(BirchScenePath, "WinterBirch_LOD2"),
            "DeadTree" => LoadMeshFromScene(DeadTreeScenePath, "WinterDeadTree_LOD1"),
            "DeadTreeLod0" => LoadMeshFromScene(DeadTreeScenePath, "WinterDeadTree_LOD0"),
            "Meadow" => (Act1ConnectedWorld.Meadow(), Transform3D.Identity),
            "Herbs" => (Act1ConnectedWorld.Meadow(fern: true), Transform3D.Identity),
            "Leaves" => (Act1ConnectedWorld.ForestLeafCluster(), Transform3D.Identity),
            _ => throw new InvalidOperationException($"Unknown thicket mesh {key}.")
        });
    }

    private void AddDeadTreeBatches(Node3D parent, string name, List<Transform3D> poses, bool castShadow, float end)
    {
        // The simplified trunk has open seams near its roots. Keep placement
        // measured from the original mesh and switch only the visible surface.
        const float split = 24f;
        var bounds = ThicketBounds("DeadTreeLod0").Merge(ThicketBounds("DeadTree"));
        AddThicketBatches(parent, name + "Near", "DeadTreeLod0", poses, castShadow,
            cell: 20f, end: split, endMargin: 0f, familyBounds: bounds);
        AddThicketBatches(parent, name, "DeadTree", poses, castShadow,
            cell: 20f, begin: split, end: end, endMargin: 8f, familyBounds: bounds);
    }

    private Aabb ThicketBounds(string key)
    {
        var source = _thicketMeshes[key];
        return source.Local * source.Mesh.GetAabb();
    }

    private void AddThicketLodBatches(Node3D parent, string name, string hero, string near, string far,
        List<Transform3D> poses)
    {
        // Range tests use the batch AABB centre. Keep the same trees and
        // centre on both sides of each cut. Only the distant treeline fades.
        var bounds = ThicketBounds(hero).Merge(ThicketBounds(near)).Merge(ThicketBounds(far));
        AddThicketBatches(parent, name + "Hero", hero, poses, castShadow: true,
            end: HeroRing, endMargin: 0f, familyBounds: bounds);
        AddThicketBatches(parent, name + "Near", near, poses, castShadow: true,
            begin: HeroRing, end: NearRing, endMargin: 0f, familyBounds: bounds);
        AddThicketBatches(parent, name + "Far", far, poses, castShadow: false,
            begin: NearRing, end: FarRing, endMargin: 10f, familyBounds: bounds);
    }

    private void AddThicketBatches(Node3D parent, string name, string meshKey, List<Transform3D> transforms, bool castShadow,
        float cell = ThicketCellSize, float begin = 0f, float end = 90f, float beginMargin = 0f, float endMargin = 10f,
        Aabb? familyBounds = null)
    {
        if (!_thicketMeshes.TryGetValue(meshKey, out var source))
            throw new InvalidOperationException($"Missing thicket mesh {meshKey}.");
        var meshBounds = familyBounds ?? source.Local * source.Mesh.GetAabb();
        foreach (var group in transforms.GroupBy(transform => new Vector2I(
                     Mathf.FloorToInt(transform.Origin.X / cell), Mathf.FloorToInt(transform.Origin.Z / cell))))
        {
            var origin = new Vector3((group.Key.X + .5f) * cell, 0f, (group.Key.Y + .5f) * cell);
            var items = group.ToArray();
            var instanceTransforms = new Transform3D[items.Length];
            Aabb? localBounds = null;
            for (var index = 0; index < items.Length; index++)
            {
                var transform = items[index];
                transform.Origin -= origin;
                instanceTransforms[index] = transform * source.Local;
                // This merged box includes each tree's actual scale, trunk lean, and widest birch branches.
                var instanceBounds = transform * meshBounds;
                localBounds = localBounds is { } previous ? previous.Merge(instanceBounds) : instanceBounds;
            }
            var bounds = localBounds!.Value;
            var loadRadius = end + endMargin + ThicketPreloadMeters;
            _thicketBatchCells.Add(new ThicketBatchCell
            {
                Name = $"Thicket{name}_{group.Key.X}_{group.Key.Y}",
                MeshKey = meshKey,
                InstanceTransforms = instanceTransforms,
                Origin = origin,
                LocalBounds = bounds,
                BoundsCenter = origin + bounds.GetCenter(),
                LoadRadius = loadRadius,
                UnloadRadius = loadRadius + ThicketReleaseHysteresisMeters,
                VisibilityBegin = begin,
                VisibilityBeginMargin = beginMargin,
                VisibilityEnd = end,
                VisibilityEndMargin = endMargin,
                CastShadow = castShadow,
                Parent = parent
            });
        }
    }

    private void EnsureThicketStreamTimer()
    {
        if (_thicketStreamTimer is not null && GodotObject.IsInstanceValid(_thicketStreamTimer)) return;
        _thicketStreamTimer = new global::Godot.Timer
        {
            Name = "PrologueThicketStreamTimer",
            WaitTime = ThicketStreamTickSeconds,
            OneShot = false
        };
        _thicketStreamTimer.Timeout += RefreshThicketStream;
        AddChild(_thicketStreamTimer);
    }

    private void RefreshThicketStream()
    {
        try
        {
            if (_prologueThicket is not { Visible: true } || GetViewport().GetCamera3D() is not { } camera) return;
            // The city insert is well above W01. Keep the arrival cells resident
            // while it plays, instead of evicting and rebuilding the whole stand.
            var cameraLocal = _kazan != null ? StopPoint(4.15f,-24f,1.9f) : ToLocal(camera.GlobalPosition);
            var wantedMeshKeys = new HashSet<string>(StringComparer.Ordinal);
            var candidates = new List<(ThicketBatchCell Cell, float Distance, bool Visible)>();
            var prefetch = new List<(ThicketBatchCell Cell, float Distance)>();
            foreach (var cell in _thicketBatchCells)
            {
                var distance = cameraLocal.DistanceTo(cell.BoundsCenter);
                var active = cell.Instance is { } instance && GodotObject.IsInstanceValid(instance);
                if (active)
                {
                    if (distance <= cell.UnloadRadius)
                    {
                        wantedMeshKeys.Add(cell.MeshKey);
                        continue;
                    }
                    ReleaseThicketBatchInstance(cell);
                }
                else cell.Instance = null;
                if (distance > cell.LoadRadius) continue;
                wantedMeshKeys.Add(cell.MeshKey);
                var visibleFrom = Mathf.Max(0f, cell.VisibilityBegin - cell.VisibilityBeginMargin);
                var visibleUntil = cell.VisibilityEnd + cell.VisibilityEndMargin;
                candidates.Add((cell, distance, distance >= visibleFrom && distance <= visibleUntil));
            }
            foreach (var key in wantedMeshKeys) EnsureThicketMesh(key);
            foreach (var item in candidates.Where(item => item.Visible)) CreateThicketBatchInstance(item.Cell);
            prefetch.AddRange(candidates.Where(item => !item.Visible).Select(item => (item.Cell, item.Distance)));
            foreach (var item in prefetch.OrderBy(item => item.Distance).Take(ThicketPrefetchCellsPerTick))
                CreateThicketBatchInstance(item.Cell);
            foreach (var key in _thicketMeshes.Keys.Where(key => !wantedMeshKeys.Contains(key)).ToArray())
                _thicketMeshes.Remove(key);
            LogThicketStreamAtAnchor(cameraLocal);
        }
        catch (Exception error)
        {
            DisableThicketStream(error);
        }
    }

    private void DisableThicketStream(Exception error)
    {
        GD.PushWarning($"W01 prologue thicket streaming was disabled: {error.Message}");
        _prologueThicketFailed = true;
        _thicketStreamTimer?.Stop();
        ReleaseThicketBatchInstances();
        _thicketMeshes.Clear();
        if (_prologueThicket is { } failed && GodotObject.IsInstanceValid(failed))
        {
            failed.Visible = false;
            foreach (var body in Descendants<StaticBody3D>(failed)) body.CollisionLayer = 0u;
        }
        EnsureForestBackground();
    }

    private void CreateThicketBatchInstance(ThicketBatchCell cell)
    {
        if (cell.Parent is not { } parent || !GodotObject.IsInstanceValid(parent)
            || !_thicketMeshes.TryGetValue(cell.MeshKey, out var source)) return;
        var multi = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = source.Mesh,
            InstanceCount = cell.InstanceTransforms.Length
        };
        for (var index = 0; index < cell.InstanceTransforms.Length; index++)
            multi.SetInstanceTransform(index, cell.InstanceTransforms[index]);
        var batch = new MultiMeshInstance3D
        {
            Name = cell.Name,
            Multimesh = multi,
            Position = cell.Origin,
            CustomAabb = cell.LocalBounds,
            CastShadow = cell.CastShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityRangeBegin = cell.VisibilityBegin,
            VisibilityRangeBeginMargin = cell.VisibilityBeginMargin,
            VisibilityRangeEnd = cell.VisibilityEnd,
            VisibilityRangeEndMargin = cell.VisibilityEndMargin,
            VisibilityRangeFadeMode = cell.VisibilityEndMargin > 0
                ? GeometryInstance3D.VisibilityRangeFadeModeEnum.Self
                : GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled
        };
        batch.SetMeta("presentationOnly", true);
        parent.AddChild(batch);
        cell.Instance = batch;
    }

    private void ReleaseThicketBatchInstance(ThicketBatchCell cell)
    {
        if (cell.Instance is not { } batch) return;
        cell.Instance = null;
        if (!GodotObject.IsInstanceValid(batch)) return;
        batch.Multimesh = null;
        batch.QueueFree();
    }

    private void ReleaseThicketBatchInstances()
    {
        foreach (var cell in _thicketBatchCells) ReleaseThicketBatchInstance(cell);
    }

    private void LogThicketStreamAtAnchor(Vector3 cameraLocal)
    {
        var cameraXz = new Vector2(cameraLocal.X, cameraLocal.Z);
        var nearest = ThicketRouteAnchors
            .MinBy(anchor => cameraXz.DistanceSquaredTo(anchor.Position)).Name;
        if (nearest != _lastThicketStreamAnchor)
        {
            _lastThicketStreamAnchor = nearest;
            _thicketAnchorLogPending = true;
        }
        if (!_thicketAnchorLogPending || _thicketBatchCells.Any(cell =>
                cell.Instance is null && cameraLocal.DistanceTo(cell.BoundsCenter) <= cell.LoadRadius)) return;
        _thicketAnchorLogPending = false;
        var residentCells = _thicketBatchCells.Count(cell => cell.Instance is not null);
        var totalInstances = _thicketBatchCells.Sum(cell => cell.InstanceTransforms.Length);
        var residentInstances = _thicketBatchCells
            .Where(cell => cell.Instance is not null)
            .Sum(cell => cell.InstanceTransforms.Length);
        GD.Print($"w01-prologue-thicket-stream: anchor={nearest} trees={_thicketTreePlacements} "
            + $"cells={residentCells}/{_thicketBatchCells.Count} nonresident={_thicketBatchCells.Count - residentCells} "
            + $"batchInstances={residentInstances}/{totalInstances} freed={totalInstances - residentInstances}");
    }

    private Aabb GroundBoundsLocal()
    {
        if (_groundVisual is not null && GodotObject.IsInstanceValid(_groundVisual)
            && Descendants<MeshInstance3D>(_groundVisual).FirstOrDefault(node => node.Mesh is not null) is { } mesh)
            return GlobalTransform.AffineInverse() * mesh.GlobalTransform * mesh.Mesh!.GetAabb();
        return new Aabb(new Vector3(-30f, -10f, -20f), new Vector3(160f, 40f, 200f));
    }

    private static (Mesh Mesh, Transform3D Local) LoadMeshFromScene(string scenePath, string nodeName)
    {
        if (ResourceLoader.Load<PackedScene>(scenePath) is not { } packed)
            throw new InvalidOperationException($"Missing scene: {scenePath}");
        var root = packed.Instantiate<Node3D>();
        try
        {
            if (root.FindChild(nodeName, true, false) is not MeshInstance3D node || node.Mesh is null)
                throw new InvalidOperationException($"Missing mesh {nodeName} in {scenePath}");
            var local = Transform3D.Identity;
            for (Node? cursor = node; cursor is Node3D spatial && cursor != root; cursor = cursor.GetParent())
                local = spatial.Transform * local;
            if (scenePath == DeadTreeScenePath)
            {
                var snag = (Mesh)node.Mesh.Duplicate();
                snag.SurfaceSetMaterial(0, new StandardMaterial3D
                {
                    AlbedoTexture = LoadTexture("res://assets/textures/painterly/bark_pine_v1_albedo.png"),
                    Uv1Scale = new Vector3(1.42f, 3.8f, 1f),
                    AlbedoColor = new Color("b4a790"), Roughness = .96f,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled
                });
                return (snag, local);
            }
            return (nodeName.StartsWith("WinterPine", StringComparison.Ordinal) ? VillageSeason.Pine(node.Mesh) : node.Mesh, local);
        }
        finally { root.Free(); }
    }

    /// <summary>Typical trunk radius in a low height band (fraction of the mesh height).</summary>
    private static float MeasureTrunkRadius(Mesh mesh, Aabb bounds, float fromFraction, float toFraction)
    {
        var low = bounds.Position.Y + bounds.Size.Y * fromFraction;
        var high = bounds.Position.Y + bounds.Size.Y * toFraction;
        var centre = bounds.GetCenter();
        var radii = new List<float>();
        foreach (var vertex in mesh.GetFaces())
            if (vertex.Y >= low && vertex.Y <= high)
                radii.Add(new Vector2(vertex.X - centre.X, vertex.Z - centre.Z).Length());
        if (radii.Count == 0) return bounds.Size.X * .06f;
        radii.Sort();
        return radii[(int)(radii.Count * .6f)];
    }
}
