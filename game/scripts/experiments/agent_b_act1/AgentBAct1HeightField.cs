using Godot;
using VillagePlan = Urman.Godot.Act1ConnectedWorld.VillagePlan;
using ParcelPad = Urman.Godot.Act1ConnectedWorld.ParcelPad;

namespace Urman.Experiments.AgentBAct1;

/// <summary>
/// Deterministic port of the Agent B authored terrain height field
/// (assets/source/blender/agent_b_act1/agent_b_terrain.py). Used for the
/// traversal collider and for planting foliage exactly on the ground.
/// </summary>
public static class AgentBAct1HeightField
{
    // Keep the village-wide surface at 2 m. Street crowns and drainage ease over
    // several metres; denser terrain is reserved for a measured local need rather
    // than multiplying every terrain and collision triangle by four.
    public const int Step = 2;
    public const float MinX = -64f;
    // East of the FAP the village continues past the ravine (author, 2026-09-25):
    // the far bank carries the second half of the settlement, so the terrain
    // runs on to the forest ring there instead of stopping at the old rim.
    // Relayout v3 (2026-10-01): the far bank becomes a quarter of two streets,
    // so the terrain and the forest ring move east to x 150 / 138.
    public const float MaxX = 150f;
    public const float MinZ = -152f;
    // Extend the arrival-side terrain with a low reverse-field grade beyond
    // the z≈52 framing band; the old 56 m cap ended immediately behind it.
    //
    // 2026-09-29 (village expansion, slice 1): the arrival road no longer dies
    // at z 40 in a forest wall. It runs north to the former sovkhoz centre
    // (square, public buildings, lower street), so the window grows to 232.
    // The reverse-field hill that used to close the view moves with it.
    public const float MaxZ = 232f;
    // Old north edge; the reverse-field grade is measured from here so the
    // existing arrival houses (z 52-61) keep the ground they were placed on.
    public const float LegacyMaxZ = 104f;

    // Grid size derived from the constants above. Ground queries recomputed these
    // two values on every call - two subtractions, two divisions and two casts -
    // and the field is queried per frame by every walking resident and player step,
    // and in bulk while the world is built. As consts the compiler folds them.
    public const int GridColumns = (int)((MaxX - MinX) / Step);
    public const int GridRows = (int)((MaxZ - MinZ) / Step);

    private static readonly (double X, double Z, double RadiusX, double RadiusZ, double Rise)[] ForestShoulders =
    {
        (-8.0, -107.0, 5.5, 8.0, 1.1), (9.5, -113.0, 6.5, 9.0, 1.35),
        (-11.0, -121.0, 7.0, 10.0, 1.6), (12.0, -129.0, 8.0, 10.0, 1.4)
    };

    private static readonly (float X, float Z)[] MainAxis =
        AgentBAct1Layout.MainRoadAxis.Select(point => (point.X, point.Y)).ToArray();

    private const float MainHalfWidth = 2.25f;
    private static ((float X, float Z)[] Points, double HalfWidth) Grade(Vector2[] line, double halfWidth)
        => (line.Select(p => (p.X, p.Y)).ToArray(), halfWidth);

    // Earthworks extend past the narrow worn surface at the family gate
    // and under the abutments. They use the actual road control points.
    private static readonly ((float X, float Z)[] Points, double HalfWidth)[] BaseRoadAxes = new[]
    {
        (Points: MainAxis, HalfWidth: (double)MainHalfWidth),
        Grade(AgentBAct1Layout.FapBranchAxis, 1.9),
        Grade(AgentBAct1Layout.BridgeApproachAxis, 2.3),
        Grade(AgentBAct1Layout.HousePathAxis, 1.4),
        Grade(AgentBAct1Layout.ZiratRoadAxis, 1.9),
        Grade(AgentBAct1Layout.KaraRoadAxis, 1.75),
        Grade(AgentBAct1Layout.PlazaWalkAxis, 1.2),
        Grade(AgentBAct1Layout.PlazaDriveAxis, 2.0)
    }.Concat(Urman.Godot.Act1ConnectedWorld.ArrivalPaths.TerrainAxes).ToArray();

    private static ((float X, float Z)[] Points, double HalfWidth)[] RoadAxes = BaseRoadAxes
        .Concat(VillagePlan.Current.TerrainAxes).ToArray();

    private readonly record struct RoadSegment(float AX, float AZ, float DX, float DZ,
        float LengthSquared, float MinX, float MaxX, float MinZ, float MaxZ,
        Vector2I MinCell, Vector2I MaxCell, double HalfWidth);
    private sealed class RoadSpatialIndex(RoadSegment[] segments, Dictionary<Vector2I, int[]> cells,
        Vector2I minCell, Vector2I maxCell, double reliefRadius)
    {
        public readonly RoadSegment[] Segments = segments;
        public readonly Dictionary<Vector2I, int[]> Cells = cells;
        public readonly Vector2I MinCell = minCell, MaxCell = maxCell;
        public readonly double ReliefRadius = reliefRadius;
    }
    private const float RoadIndexCellSize = 12f;
    private static RoadSpatialIndex _roadIndex = BuildRoadSpatialIndex(RoadAxes);

    internal static double MaxRoadHalfWidth { get; private set; } = RoadAxes.Max(road => road.HalfWidth);

    /// <summary>Streets of the far bank and of the open part live in their plot data with the households they serve.</summary>
    internal const string FarBankPlotPath = "res://content/world/act1_far_bank.world.v1.json";
    internal static ((float X, float Z)[] Points, double HalfWidth)[] FixedRoadAxesForStudio =>
        BaseRoadAxes.Select(road => (road.Points.ToArray(), road.HalfWidth)).ToArray();

    internal static System.Action ReplacePlotRoadAxesForStudio(
        ((float X, float Z)[] Points, double HalfWidth)[] plotRoads, ParcelPad[] pads)
    {
        ArgumentNullException.ThrowIfNull(plotRoads);
        if (plotRoads.Any(road => road.Points is null || road.Points.Length < 2
                || !double.IsFinite(road.HalfWidth) || road.HalfWidth <= 0
                || road.Points.Any(point => !float.IsFinite(point.X) || !float.IsFinite(point.Z))))
            throw new InvalidDataException("Studio road sources contain an invalid road axis.");

        var nextRoadAxes = BaseRoadAxes.Concat(plotRoads).ToArray();
        var nextMaxRoadHalfWidth = nextRoadAxes.Max(road => road.HalfWidth);
        var previousRoadAxes = RoadAxes;
        var previousMaxRoadHalfWidth = MaxRoadHalfWidth;
        var previousRoadIndex = _roadIndex;
        var previousCollisionFaces = _collisionFaces;
        var axesChanged = !RoadAxesEqual(previousRoadAxes, nextRoadAxes);
        var previousPads = HouseholdPads;
        var terrainChanged = axesChanged || !pads.SequenceEqual(previousPads.Source);
        var nextIndex = axesChanged ? BuildRoadSpatialIndex(nextRoadAxes) : previousRoadIndex;
        var nextPads = terrainChanged ? new PadIndex(pads) : previousPads;
        var rolledBack = false;

        System.Action rollback = () =>
        {
            if (rolledBack) return;
            RoadAxes = previousRoadAxes;
            MaxRoadHalfWidth = previousMaxRoadHalfWidth;
            _roadIndex = previousRoadIndex;
            HouseholdPads = previousPads;
            _collisionFaces = previousCollisionFaces;
            rolledBack = true;
        };

        RoadAxes = nextRoadAxes;
        MaxRoadHalfWidth = nextMaxRoadHalfWidth;
        _roadIndex = nextIndex;
        HouseholdPads = nextPads;
        if (terrainChanged) _collisionFaces = null;
        return rollback;
    }

    private static bool RoadAxesEqual(
        ((float X, float Z)[] Points, double HalfWidth)[] left,
        ((float X, float Z)[] Points, double HalfWidth)[] right)
    {
        if (left.Length != right.Length) return false;
        for (var i = 0; i < left.Length; i++)
        {
            if (left[i].HalfWidth != right[i].HalfWidth || left[i].Points.Length != right[i].Points.Length)
                return false;
            for (var point = 0; point < left[i].Points.Length; point++)
                if (left[i].Points[point] != right[i].Points[point]) return false;
        }
        return true;
    }

    private static Vector2I RoadIndexCell(float x, float z) => new(
        Mathf.FloorToInt(x / RoadIndexCellSize), Mathf.FloorToInt(z / RoadIndexCellSize));

    private static RoadSpatialIndex BuildRoadSpatialIndex(
        ((float X, float Z)[] Points, double HalfWidth)[] roads)
    {
        var segments = new List<RoadSegment>();
        var unique = new HashSet<(long AX, long AZ, long BX, long BZ, long Width)>();
        static long Millimetres(float value) => (long)Math.Round(value * 1000.0);
        foreach (var (points, halfWidth) in roads)
        for (var point = 0; point + 1 < points.Length; point++)
        {
            var a = points[point]; var b = points[point + 1];
            var dx = b.X - a.X; var dz = b.Z - a.Z;
            var lengthSquared = dx * dx + dz * dz;
            if (lengthSquared < .000001f) continue;
            var forward = a.X < b.X || a.X == b.X && a.Z <= b.Z;
            var ax = Millimetres(forward ? a.X : b.X); var az = Millimetres(forward ? a.Z : b.Z);
            var bx = Millimetres(forward ? b.X : a.X); var bz = Millimetres(forward ? b.Z : a.Z);
            if (!unique.Add((ax, az, bx, bz, Millimetres((float)halfWidth)))) continue;
            var minX = Math.Min(a.X, b.X); var maxX = Math.Max(a.X, b.X);
            var minZ = Math.Min(a.Z, b.Z); var maxZ = Math.Max(a.Z, b.Z);
            segments.Add(new(a.X, a.Z, dx, dz, lengthSquared, minX, maxX, minZ, maxZ,
                RoadIndexCell(minX, minZ), RoadIndexCell(maxX, maxZ), halfWidth));
        }

        var mutable = new Dictionary<Vector2I, List<int>>();
        for (var index = 0; index < segments.Count; index++)
        {
            var segment = segments[index];
            var min = segment.MinCell;
            var max = segment.MaxCell;
            for (var z = min.Y; z <= max.Y; z++)
            for (var x = min.X; x <= max.X; x++)
            {
                var cell = new Vector2I(x, z);
                if (!mutable.TryGetValue(cell, out var bucket)) mutable[cell] = bucket = [];
                bucket.Add(index);
            }
        }
        var cells = mutable.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
        var minCell = new Vector2I(cells.Keys.Min(cell => cell.X), cells.Keys.Min(cell => cell.Y));
        var maxCell = new Vector2I(cells.Keys.Max(cell => cell.X), cells.Keys.Max(cell => cell.Y));
        var reliefRadius = Math.Max(LaneInfluence + .02, segments.Max(segment => SettleEdge(segment.HalfWidth) + .02));
        return new(segments.ToArray(), cells, minCell, maxCell, reliefRadius);
    }

    private struct RoadSample
    {
        public double BestDistanceSquared;
        public double NearestHalfWidth;
        public double Lane;
        public double DepthWeight;
        public double DepthTotal;
        public double WidthTotal;
        public double Bank;

        public RoadSample()
        {
            BestDistanceSquared = double.MaxValue;
            NearestHalfWidth = 3.0;
        }

        public void Add(in RoadSegment segment, float x, float z, bool includeRelief)
        {
            var px = x - segment.AX; var pz = z - segment.AZ;
            var t = (px * segment.DX + pz * segment.DZ) / segment.LengthSquared;
            t = Math.Clamp(t, 0f, 1f);
            var ox = px - segment.DX * t; var oz = pz - segment.DZ * t;
            var distanceSquared = (double)ox * ox + (double)oz * oz;
            if (distanceSquared < BestDistanceSquared)
            {
                BestDistanceSquared = distanceSquared;
                NearestHalfWidth = segment.HalfWidth;
            }
            if (!includeRelief) return;
            var profileReach = Math.Max(LaneInfluence + .02, SettleEdge(segment.HalfWidth) + .02);
            if (distanceSquared > profileReach * profileReach) return;
            var distance = Math.Sqrt(distanceSquared);
            var occupancy = 1.0 - Smooth(FloorEdge(segment.HalfWidth), WallTop(segment.HalfWidth), distance);
            if (occupancy > 0.0)
            {
                // Crossing lanes share one recess. Weighting by cross-sectional
                // road area keeps the wider street's crown through a footpath
                // junction without letting the two cuts add together.
                var weight = occupancy * Math.Max(.64, segment.HalfWidth * segment.HalfWidth);
                Lane = 1.0 - (1.0 - Lane) * (1.0 - occupancy);
                DepthWeight += weight;
                DepthTotal += LaneDepth(segment.HalfWidth) * weight;
                WidthTotal += segment.HalfWidth * weight;
            }
            Bank = Math.Max(Bank, BankRise(segment.HalfWidth) * CrestOccupancy(distance, segment.HalfWidth));
        }
    }

    private static void SampleRoadCell(RoadSpatialIndex index, Vector2I cell, Vector2I queryCell, float x, float z,
        bool includeRelief, ref RoadSample sample)
    {
        if (!index.Cells.TryGetValue(cell, out var bucket)) return;
        foreach (var segmentIndex in bucket)
        {
            var segment = index.Segments[segmentIndex];
            // A long diagonal or shared plot edge occupies several AABB buckets.
            // Visit it exactly once, in the closest bucket to this query, so the
            // soft lane union never compounds its occupancy or bank contribution.
            var ownerX = Mathf.Clamp(queryCell.X, segment.MinCell.X, segment.MaxCell.X);
            var ownerZ = Mathf.Clamp(queryCell.Y, segment.MinCell.Y, segment.MaxCell.Y);
            if (cell.X != ownerX || cell.Y != ownerZ) continue;
            sample.Add(segment, x, z, includeRelief);
        }
    }

    private static Vector3[]? _collisionFaces;
    private sealed class HouseholdPad(ParcelPad source)
    {
        private readonly float _cos = Mathf.Cos(Mathf.DegToRad(source.Yaw));
        private readonly float _sin = Mathf.Sin(Mathf.DegToRad(source.Yaw));
        public readonly float AnchorX = source.Street.X, AnchorZ = source.Street.Y, Feather = source.Feather;
        public double Target = double.NaN;

        public Vector2 Bounds
        {
            get
            {
                var extent = source.Half + Vector2.One * Feather;
                var c = Mathf.Abs(_cos);
                var s = Mathf.Abs(_sin);
                return new(c * extent.X + s * extent.Y, s * extent.X + c * extent.Y);
            }
        }

        public float Outside(float x, float z)
        {
            var dx = x - source.Centre.X;
            var dz = z - source.Centre.Y;
            var lx = dx * _cos - dz * _sin;
            var lz = dx * _sin + dz * _cos;
            return Mathf.Max(0, Mathf.Max(Mathf.Abs(lx) - source.Half.X, Mathf.Abs(lz) - source.Half.Y));
        }
    }

    // Keep source order within each cell. At a shared feather two terraces
    // are blended in survey order, exactly as with a full sequential visit.
    private sealed class PadIndex
    {
        private static int Cell(float x) => Mathf.FloorToInt(x / 16f);
        private readonly Dictionary<Vector2I, HouseholdPad[]> _cells;
        public readonly ParcelPad[] Source;

        public PadIndex(ParcelPad[] pads)
        {
            Source = pads;
            var cells = new Dictionary<Vector2I, List<HouseholdPad>>();
            foreach (var source in pads)
            {
                var pad = new HouseholdPad(source);
                var extent = pad.Bounds;
                var low = source.Centre - extent;
                var high = source.Centre + extent;
                for (var z = Cell(low.Y); z <= Cell(high.Y); z++)
                for (var x = Cell(low.X); x <= Cell(high.X); x++)
                {
                    var key = new Vector2I(x, z);
                    if (!cells.TryGetValue(key, out var entries)) cells.Add(key, entries = []);
                    entries.Add(pad);
                }
            }
            _cells = cells.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
        }

        public ReadOnlySpan<HouseholdPad> At(float x, float z)
            => _cells.TryGetValue(new(Cell(x), Cell(z)), out var pads) ? pads : [];
    }

    /// <summary>
    /// A bounded level support in the generated terrain. Its core contains every
    /// vertex of the current jittered terrain triangles that intersect the authored
    /// support footprint; the short feather settles back into the authored field.
    /// Recalculate bounds if the terrain grid or its deterministic jitter changes.
    /// </summary>
    private sealed class FlatTerrainSupport(float minX, float maxX, float minZ, float maxZ, float feather)
    {
        public readonly float MinX = minX, MaxX = maxX, MinZ = minZ, MaxZ = maxZ, Feather = feather;
        public double Target = double.NaN;

        public float Outside(float x, float z)
        {
            var dx = Mathf.Max(Mathf.Max(MinX - x, x - MaxX), 0f);
            var dz = Mathf.Max(Mathf.Max(MinZ - z, z - MaxZ), 0f);
            return Mathf.Max(dx, dz);
        }

        public float Blend(float x, float z)
        {
            var outside = Outside(x, z);
            return outside >= Feather ? 0f : 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp(outside / Feather, 0f, 1f));
        }
    }

    // Niva hull footprint: X [-2.21, -0.39], Z [14.875, 19.075]. With the
    // current 2 m terrain grid and deterministic vertex jitter, 14 intersecting
    // triangles have vertices within this outward-rounded flat core. The bounds
    // explicitly describe today's jittered terrain, not every possible future grid.
    private static readonly FlatTerrainSupport NivaParking = new(-4.07f, 2.31f, 13.84f, 19.96f, 1.2f);
    private const float NivaParkingAnchorX = -1.3f;
    private const float NivaParkingAnchorZ = 17f;

    // Current authored horse-cart start at (0.9, -34), yaw 0; target is
    // FieldSurface(.9, -34, withLaneRelief:false) ~= -0.2521178 m. The bounds
    // cover all 136 current-slope and flat-basis samples: four wheel contacts,
    // four sole centres, and 16 outline probes on each of the four complete soles.
    // Those samples touch six triangles and nine deterministic jittered vertices;
    // bounds are rounded outward for the current mesh.
    private static readonly FlatTerrainSupport HorseCartParking = new(-1.68f, 2.34f, -37.72f, -29.75f, 1.2f);
    private const float HorseCartParkingAnchorX = .9f;
    private const float HorseCartParkingAnchorZ = -34f;

    private static PadIndex HouseholdPads = new(VillagePlan.Current.Pads);

    internal static bool InsideHouseholdClearance(Vector2 point)
    {
        foreach (var pad in HouseholdPads.At(point.X, point.Y))
            if (pad.Outside(point.X, point.Y) < pad.Feather) return true;
        return false;
    }

    // Ground queries, the visual mesh and the base collider all use the same
    // sampled grid. Studio road and stroke edits invalidate it at the source.
    internal static ReadOnlySpan<Vector3> TerrainFaces => _collisionFaces ??= BuildTerrainFaces();

    /// <summary>
    /// Author terrain strokes (URMAN Studio, spec WORLD10) from
    /// res://content/world/terrain.v1.json, applied on top of the generated
    /// field in authored order. The visual terrain and its collider are both
    /// built from <see cref="Ground"/>, so they always agree.
    /// </summary>
    private static TerrainStroke[]? _strokes;
    public const string StrokesPath = "res://content/world/terrain.v1.json";
    internal static string? StrokesOverrideForTest { get; set; }

    public readonly record struct TerrainStroke(string Mode, float X, float Z, float Radius, float Strength, float Target);

    private static TerrainStroke[] Strokes => _strokes ??= LoadStrokes(null);

    /// <summary>Studio preview / tests: replace the strokes (null = reread the file) and drop cached faces.</summary>
    public static void ReloadStrokes(string? json = null)
    {
        _strokes = LoadStrokes(json);
        _collisionFaces = null;
    }

    private static TerrainStroke[] LoadStrokes(string? json)
    {
        var path = StrokesOverrideForTest ?? StrokesPath;
        if (json is null)
        {
            if (!global::Godot.FileAccess.FileExists(path)) return [];
            json = global::Godot.FileAccess.GetFileAsString(path);
        }

        using var document = System.Text.Json.JsonDocument.Parse(json);
        return document.RootElement.GetProperty("entities").EnumerateArray()
            .Where(entity => entity.GetProperty("kind").GetString() == "terrain-stroke")
            .Select(entity => entity.GetProperty("params"))
            .Select(p => new TerrainStroke(
                p.GetProperty("mode").GetString()!,
                p.GetProperty("position")[0].GetSingle(), p.GetProperty("position")[2].GetSingle(),
                p.GetProperty("radius").GetSingle(),
                p.TryGetProperty("strength", out var strength) ? strength.GetSingle() : 0f,
                p.TryGetProperty("target", out var target) ? target.GetSingle() : 0f))
            .ToArray();
    }

    private static double ApplyStrokes(float x, float z, double height, System.Func<float, float, double> generated)
    {
        foreach (var stroke in Strokes)
        {
            var dx = x - stroke.X;
            var dz = z - stroke.Z;
            var t = (dx * dx + dz * dz) / (stroke.Radius * stroke.Radius);
            if (t >= 1f) continue;
            var falloff = (1.0 - t) * (1.0 - t);
            height = stroke.Mode switch
            {
                "raise" => height + stroke.Strength * falloff,
                "lower" => height - stroke.Strength * falloff,
                "flatten" => height + (stroke.Target - height) * falloff * System.Math.Clamp(stroke.Strength, 0, 1),
                "smooth" => height + (Average(x, z, stroke.Radius * .5f, generated) - height) * falloff * System.Math.Clamp(stroke.Strength, 0, 1),
                _ => height
            };
        }

        return height;
    }

    private static double Average(float x, float z, float reach, System.Func<float, float, double> generated) =>
        (generated(x + reach, z) + generated(x - reach, z) + generated(x, z + reach) + generated(x, z - reach) + generated(x, z)) / 5.0;

    private static readonly (float X, float Z, float Radius)[] Yards =
    {
        (-30f, 0f, 9.0f), (31f, -28f, 7.5f), (6.5f, -70f, 8.5f),
        (-9.5f, 0f, 4.2f), (-9f, -10f, 4.2f), (8f, -2f, 4.2f),
        (8f, -12f, 4.2f), (-9f, -32f, 4.2f), (8f, -30f, 4.2f),
        (-9.5f, -42f, 4.2f), (8.5f, -40f, 4.2f)
    };

    public static double ValueNoise(double x, double y)
    {
        var ix = System.Math.Floor(x);
        var iy = System.Math.Floor(y);
        var fx = x - ix;
        var fy = y - iy;
        var sx = fx * fx * (3.0 - 2.0 * fx);
        var sy = fy * fy * (3.0 - 2.0 * fy);
        double c00 = Hash2(ix, iy);
        double c10 = Hash2(ix + 1, iy);
        double c01 = Hash2(ix, iy + 1);
        double c11 = Hash2(ix + 1, iy + 1);
        var top = c00 + (c10 - c00) * sx;
        var bottom = c01 + (c11 - c01) * sx;
        return top + (bottom - top) * sy;
    }

    private static double Hash2(double ix, double iy)
    {
        var value = System.Math.Sin(ix * 127.1 + iy * 311.7) * 43758.5453123;
        return value - System.Math.Floor(value);
    }

    public static double Fbm(double x, double y, int octaves = 3)
    {
        double total = 0.0;
        double weight = 0.5;
        double frequency = 1.0;
        for (var i = 0; i < octaves; i++)
        {
            total += ValueNoise(x * frequency, y * frequency) * weight;
            frequency *= 2.0;
            weight *= 0.5;
        }
        return total;
    }

    private static double DistanceToSegment(double px, double py, double ax,
        double ay, double bx, double by)
    {
        var abx = bx - ax;
        var aby = by - ay;
        var lengthSq = abx * abx + aby * aby;
        var t = lengthSq <= 1e-9 ? 0.0 : System.Math.Clamp(
            ((px - ax) * abx + (py - ay) * aby) / lengthSq, 0.0, 1.0);
        var cx = ax + abx * t;
        var cy = ay + aby * t;
        return System.Math.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
    }

    /// <summary>(distance to nearest road axis, half width of that axis).</summary>
    public static (double Distance, double HalfWidth) RoadInfo(float x, float z)
    {
        var (distance, halfWidth, _) = SampleRoad(x, z, includeRelief: false);
        return (distance, halfWidth);
    }

    // ---- The travelled lane cut into the snow mass (VIS-077/VIS-079, W2) ----
    //
    // The style recipe makes a recessed lane a requirement (W2) and flat snow an
    // explicit anti-example (W3), so the lane is not painted on the field: it is
    // cut into it, and the snow that was displaced stands back up on both sides.
    // The cut lives in the same analytic function the traversal triangles come
    // from, so the driven surface, the collider and every conforming road ribbon
    // are one and the same surface - there is no second mesh to clip against the
    // first, which is what produced the triangular seam VIS-010 reports.
    //
    // The base mesh is a <see cref="Step"/> = 2 m grid. Carriageway profiles
    // settle across several cells; the narrowest walking route remains an
    // analytic relief blended into this shared surface.
    // Measured from the axis of the nearest segment, for a carriageway of half
    // width hw (hw 2.25 m, the main street):
    //
    //   |d| <= 0.80 hw        flat packed floor, LaneDepthCarriageway below the
    //                         untouched mass                       (d 0 -> -0.17)
    //   0.80 hw .. hw + 0.95  the wall out of the trough, ~11 deg   (d 2 -> -0.15)
    //   hw + 1.45             crest of the windward bank            (d 4 -> +0.17)
    //   hw + 1.45 .. hw + 5.2 the bank settles back into the mass   (d 6 ->  0)
    //
    // Both parts are smoothstep, so the field is C1 across a cell. The wheel ruts
    // themselves are narrower than the grid and are deliberately left to the
    // trample layer (VehicleSnowTracks presses them into the same mask the
    // shader displaces with), not faked by a sub-cell feature here.
    public const double LaneDepthFootTrack = 0.07;
    public const double LaneDepthCarriageway = 0.17;
    public const double BankRiseFootTrack = 0.02;
    public const double BankRiseCarriageway = 0.20;
    /// <summary>How far the lane's own relief can reach from an axis; the widest
    /// profile settles back to the natural field inside this reach.</summary>
    public const double LaneInfluence = 5.3;

    /// <summary>0 for a trodden foot track, 1 for a driven carriageway.</summary>
    private static double LaneClass(double halfWidth)
        => System.Math.Clamp((halfWidth - 0.8) / 1.5, 0.0, 1.0);

    /// <summary>Depth of the cut: 7 cm of packed track to 17 cm of driven lane.</summary>
    public static double LaneDepth(double halfWidth)
        => LaneDepthFootTrack + (LaneDepthCarriageway - LaneDepthFootTrack) * LaneClass(halfWidth);

    /// <summary>Height the displaced snow stands above the untouched mass.</summary>
    public static double BankRise(double halfWidth)
        => BankRiseFootTrack + (BankRiseCarriageway - BankRiseFootTrack) * LaneClass(halfWidth);

    private static double FloorEdge(double halfWidth) => halfWidth * 0.80;
    private static double WallTop(double halfWidth) => halfWidth + 0.55 + 0.40 * LaneClass(halfWidth);
    private static double CrestEdge(double halfWidth) => halfWidth + 1.05 + 0.40 * LaneClass(halfWidth);
    private static double SettleEdge(double halfWidth) => CrestEdge(halfWidth) + 1.05 + 0.45 * LaneClass(halfWidth);

    private static double Smooth(double from, double to, double value)
    {
        var t = System.Math.Clamp((value - from) / (to - from), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    /// <summary>1 on the crest of the bank a lane threw out, 0 inside and beyond.</summary>
    private static double CrestOccupancy(double distance, double halfWidth)
        => Smooth(FloorEdge(halfWidth), CrestEdge(halfWidth), distance)
            * (1.0 - Smooth(CrestEdge(halfWidth), SettleEdge(halfWidth), distance));

    /// <summary>
    /// Snow relief of the travelled surface: the distance to the nearest axis,
    /// that axis's half width, and the signed offset to add to the natural
    /// ground - negative inside the lane, positive on its windward bank.
    /// </summary>
    public static (double Distance, double HalfWidth, double Relief) RoadProfile(float x, float z) =>
        SampleRoad(x, z, includeRelief: true);

    private static (double Distance, double HalfWidth, double Relief) SampleRoad(
        float x, float z, bool includeRelief)
    {
        var index = _roadIndex;
        if (index.Segments.Length == 0) return (double.MaxValue, 3.0, 0.0);
        var centre = RoadIndexCell(x, z);
        var sample = new RoadSample();
        // The Niva horizon extends kilometres past the road grid. Start at the
        // first square that can touch a bucket and clip each edge to occupied
        // bounds. Keep the original paired edge order for equal-distance ties.
        var left = index.MinCell.X - centre.X;
        var right = index.MaxCell.X - centre.X;
        var top = index.MinCell.Y - centre.Y;
        var bottom = index.MaxCell.Y - centre.Y;
        var firstRing = Math.Max(0, Math.Max(Math.Max(left, -right), Math.Max(top, -bottom)));
        var maxRing = Math.Max(Math.Max(-left, right), Math.Max(-top, bottom));
        var queryX = x / RoadIndexCellSize;
        var queryZ = z / RoadIndexCellSize;
        for (var ring = firstRing; ring <= maxRing; ring++)
        {
            if (ring == 0) SampleRoadCell(index, centre, centre, x, z, includeRelief, ref sample);
            else
            {
                var endX = Math.Min(ring, right);
                for (var offset = Math.Max(-ring, left); offset <= endX; offset++)
                {
                    if (-ring >= top && -ring <= bottom)
                        SampleRoadCell(index, new(centre.X + offset, centre.Y - ring), centre, x, z, includeRelief, ref sample);
                    if (ring >= top && ring <= bottom)
                        SampleRoadCell(index, new(centre.X + offset, centre.Y + ring), centre, x, z, includeRelief, ref sample);
                }
                // The horizontal edges already own all four corners.
                var endZ = Math.Min(ring - 1, bottom);
                for (var offset = Math.Max(1 - ring, top); offset <= endZ; offset++)
                {
                    if (-ring >= left && -ring <= right)
                        SampleRoadCell(index, new(centre.X - ring, centre.Y + offset), centre, x, z, includeRelief, ref sample);
                    if (ring >= left && ring <= right)
                        SampleRoadCell(index, new(centre.X + ring, centre.Y + offset), centre, x, z, includeRelief, ref sample);
                }
            }

            var nearestUnsearched = Math.Min(
                Math.Min(queryX - (centre.X - ring), centre.X + ring + 1 - queryX),
                Math.Min(queryZ - (centre.Y - ring), centre.Y + ring + 1 - queryZ)) * RoadIndexCellSize;
            var nearestDistance = Math.Sqrt(sample.BestDistanceSquared);
            var completeRadius = includeRelief ? index.ReliefRadius : 0.0;
            if (nearestUnsearched > nearestDistance && nearestUnsearched > completeRadius) break;
            if (centre.X - ring <= index.MinCell.X && centre.X + ring >= index.MaxCell.X
                && centre.Y - ring <= index.MinCell.Y && centre.Y + ring >= index.MaxCell.Y) break;
        }

        var best = Math.Sqrt(sample.BestDistanceSquared);
        if (!includeRelief || sample.BestDistanceSquared == double.MaxValue)
            return (best, sample.NearestHalfWidth, 0.0);
        var width = sample.DepthWeight > 0.0 ? sample.WidthTotal / sample.DepthWeight : sample.NearestHalfWidth;
        var depth = sample.DepthWeight > 0.0 ? sample.DepthTotal / sample.DepthWeight : 0.0;
        // Every route contributes to the same union cross-section. The shared
        // trough never doubles at crossings, and the bank crest is suppressed
        // by the union lane so no branch raises a berm across its neighbour.
        var relief = -depth * sample.Lane + sample.Bank * (1.0 - sample.Lane);
        return (best, width, relief);
    }

    /// <summary>
    /// VIS-077/079: how far a point stands outside the packed carriageway it is nearest to,
    /// in metres. Snow relief is planted from this number rather than from a per-object
    /// distance, so a verge, a bank and a drift all respect the same road edge.
    /// </summary>
    public static double RoadVergeClearance(float x, float z)
    {
        var info = RoadInfo(x, z);
        return info.Distance - info.HalfWidth;
    }

    /// <summary>Whether any published carriageway or walk lane covers this point.</summary>
    internal static bool IsVillageRoadAt(float x, float z, float edgeTolerance = .08f)
    {
        if (!float.IsFinite(x) || !float.IsFinite(z) || !float.IsFinite(edgeTolerance)) return false;
        var index = _roadIndex;
        var tolerance = Math.Max(0f, edgeTolerance);
        var radius = MaxRoadHalfWidth + tolerance;
        var centre = RoadIndexCell(x, z);
        var cellRadius = Mathf.CeilToInt((float)(radius / RoadIndexCellSize)) + 1;
        for (var cellZ = centre.Y - cellRadius; cellZ <= centre.Y + cellRadius; cellZ++)
        for (var cellX = centre.X - cellRadius; cellX <= centre.X + cellRadius; cellX++)
        {
            var cell = new Vector2I(cellX, cellZ);
            if (!index.Cells.TryGetValue(cell, out var bucket)) continue;
            foreach (var segmentIndex in bucket)
            {
                var segment = index.Segments[segmentIndex];
                var ownerX = Mathf.Clamp(centre.X, segment.MinCell.X, segment.MaxCell.X);
                var ownerZ = Mathf.Clamp(centre.Y, segment.MinCell.Y, segment.MaxCell.Y);
                if (cell.X != ownerX || cell.Y != ownerZ) continue;
                var px = x - segment.AX; var pz = z - segment.AZ;
                var t = (px * segment.DX + pz * segment.DZ) / segment.LengthSquared;
                t = Mathf.Clamp(t, 0f, 1f);
                var ox = px - segment.DX * t; var oz = pz - segment.DZ * t;
                var reach = segment.HalfWidth + tolerance;
                if ((double)ox * ox + (double)oz * oz <= reach * reach) return true;
            }
        }
        return false;
    }

    /// <summary>VIS-077: the ground gradient (rise per metre) over a short reach, sampled
    /// from the traversal surface itself. Relief that needs a flat base — a drift, a
    /// trodden channel, a shovel heap — is planted only where this stays small, instead of
    /// being buried or floated by a fixed offset.</summary>
    public static float GroundSlope(float x, float z, float reach = .8f)
    {
        var here = CollisionGround(x, z);
        var east = CollisionGround(ClampToGridX(x + reach), z);
        var north = CollisionGround(x, ClampToGridZ(z + reach));
        return Mathf.Max(Mathf.Abs(east - here), Mathf.Abs(north - here)) / reach;
    }

    /// <summary>VIS-015/077: the two cuts the village ends in — the southern gorge and the
    /// ravine that splits it. Their channel value is non-zero only inside the cut.</summary>
    public static bool InsideGorgeOrRavine(float x, float z) => RiverChannel(x, z) != 0.0 || RavineChannel(x, z) != 0.0;

    private static float ClampToGridX(float x) => System.Math.Clamp(x, MinX + 1f, MaxX - 1f);
    private static float ClampToGridZ(float z) => System.Math.Clamp(z, MinZ + 1f, MaxZ - 1f);

    private static double TerrainJitterMargin(double distance, double halfWidth)
        => distance < halfWidth + 1.2 ? Step * .375 : Step * .11;

    private static Vector2 ClosestRoadPoint(float x, float z)
    {
        var p = new Vector2(x,z); var best = float.MaxValue; var result=p;
        foreach (var (points, _) in RoadAxes)
        for (var i=1; i<points.Length; i++)
        {
            var a=new Vector2(points[i-1].X,points[i-1].Z); var b=new Vector2(points[i].X,points[i].Z);
            var ab=b-a; var t=ab.LengthSquared()<.000001f ? 0 : Mathf.Clamp((p-a).Dot(ab)/ab.LengthSquared(),0,1);
            var q=a+ab*t; var distance=p.DistanceSquaredTo(q);
            if(distance<best){best=distance;result=q;}
        }
        return result;
    }

    public static double Terrain(float x, float z) => LevelPlaza(x, z, RawTerrain(x, z));

    private static double? _plazaLevel;

    /// <summary>
    /// The paved square Мәйдан is level, and so are the plots of the civic buildings that open
    /// onto it from the rising west side (the DK and the mosque): inside these rectangles the
    /// ground is the mean of the unlevelled terrain of the square, blended back to the natural
    /// slope over 5 m outside them. Without it the DK portico stood 2.4 m above the square.
    /// </summary>
    private static readonly (float X0, float X1, float Z0, float Z1)[] CivicTerrace =
    {
        AgentBAct1Layout.PlazaRect,
        (-46f, -28f, 37f, 59f),    // house of culture
        (-48f, -26f, 18f, 33f),    // mosque hall and courtyard (south edge kept clear of the babai yard)
    };

    private static double LevelPlaza(float x, float z, double h)
    {
        var outside = double.MaxValue;
        foreach (var r in CivicTerrace)
        {
            var dx = System.Math.Max(System.Math.Max(r.X0 - x, x - r.X1), 0.0);
            var dz = System.Math.Max(System.Math.Max(r.Z0 - z, z - r.Z1), 0.0);
            outside = System.Math.Min(outside, System.Math.Sqrt(dx * dx + dz * dz));
        }
        if (outside >= 5.0) return h;
        var plaza = AgentBAct1Layout.PlazaRect;
        _plazaLevel ??= Enumerable.Range(0, 25).Average(i =>
            RawTerrain(plaza.X0 + (plaza.X1 - plaza.X0) * (i % 5) / 4f, plaza.Z0 + (plaza.Z1 - plaza.Z0) * (i / 5) / 4f));
        var t = outside / 5.0;
        t = t * t * (3.0 - 2.0 * t);
        return _plazaLevel.Value + (h - _plazaLevel.Value) * t;
    }

    private static double RawTerrain(float x, float z)
    {
        var h = (Fbm(x * 0.03 + 40.0, z * 0.03, 3) - 0.5) * 1.5;
        var west = System.Math.Clamp((-12.0 - x) / 34.0, 0.0, 1.0);
        h += west * (1.2 + Fbm(x * 0.05, z * 0.05 + 11.0, 2) * 0.9);
        var east = System.Math.Clamp((x - 40.0) / 24.0, 0.0, 1.0);
        h -= east * 0.7;
        var kara = System.Math.Clamp((-90.0 - z) / 20.0, 0.0, 1.0);
        h -= kara * 0.55;
        h += kara * (Fbm(x * 0.16, z * 0.16, 2) - 0.5) * 0.5;
        // Match the authored low forest shoulders; preserve x +/-3 m route.
        if (z < -90f)
        {
            var edge = System.Math.Clamp((System.Math.Abs(x) - 3.0) / 3.0, 0.0, 1.0);
            edge *= edge * (3.0 - 2.0 * edge);
            var approach = System.Math.Clamp((-z - 90.0) / 8.0, 0.0, 1.0);
            approach *= approach * (3.0 - 2.0 * approach);
            foreach (var (cx, cz, rx, rz, rise) in ForestShoulders)
                h += edge * approach * rise * System.Math.Exp(
                    -System.Math.Pow((x - cx) / rx, 2) - System.Math.Pow((z - cz) / rz, 2));
        }
        h += (Fbm(x * 0.23, z * 0.23, 2) - 0.5) * 0.22;
        var dx = x - 6.5;
        var dz = z - (-70.0);
        h += System.Math.Exp(-(dx * dx + dz * dz) / 60.0) * 0.55;
        foreach (var (cx, cz, radius) in Yards)
        {
            var d = System.Math.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz));
            if (d < radius)
            {
                var blend = (System.Math.Cos(
                    System.Math.Min(1.0, d / radius) * System.Math.PI) + 1.0)
                    * 0.5 * 0.85;
                h *= 1.0 - blend;
            }
        }
        h += ReverseFieldRise(x, z);
        // Same watershed grades as the authored Blender terrain; all starts
        // lie outside the yards and the final playable route endpoint.
        var westRim = System.Math.Clamp((-x - 40.0) / 24.0, 0.0, 1.0);
        var eastRim = System.Math.Clamp((x - 131.0) / 16.0, 0.0, 1.0);
        // The far bank stands a little higher than the village side, so the
        // second half is seen across the ravine rather than hidden by its lip.
        var farBank = System.Math.Clamp((x - RavineCentre(z) - 4.6) / 2.5, 0.0, 1.0);
        h += farBank * farBank * (3.0 - 2.0 * farBank) * 1.1;
        var forestRim = System.Math.Clamp((-z - 128.0) / 24.0, 0.0, 1.0);
        h += RimGrade(westRim, x, z, 0.7);
        h += RimGrade(eastRim, x, z, 2.1);
        h += RimGrade(forestRim, x, z, 4.3);
        return h;
    }

    private static double RimGrade(double rim, double x, double z, double phase)
        => rim * rim * (3.0 - 2.0 * rim)
            * (5.5 + 1.3 * System.Math.Sin(z * 0.055 + x * 0.035 + phase));

    private static double ReverseFieldRise(double x, double z)
    {
        // The grade starts 36 m before the terrain's north edge (it began at
        // z 52 when the edge was 104); the centre square lies south of it.
        // Square slice: the public buildings of the former sovkhoz centre stand up to
        // z 210, so the hill starts 20 m before the edge (was 36) and stays behind them.
        const double riseStart = MaxZ - 20.0;
        var along = System.Math.Clamp((z - riseStart) / 20.0, 0.0, 1.0);
        along *= along * (3.0 - 2.0 * along);
        var centre = -8.0 + (z - riseStart) * 0.10;
        var lateral = System.Math.Clamp(1.0 - System.Math.Abs(x - centre) / 52.0,
            0.0, 1.0);
        lateral *= lateral * (3.0 - 2.0 * lateral);
        var variation = Fbm(x * 0.035 + 19.0, z * 0.035 - 7.0, 2);
        return along * (0.65 + 0.35 * lateral) * (5.0 + 3.0 * variation);
    }

    /// <summary>
    /// Canon river channel between the village and the forest. Carved into the
    /// terrain so the boundary is visible and physical instead of an invisible
    /// wall: a meandering ravine about 2.6 m deep and 13 m wide, flattened to zero
    /// across the road corridor where the authored culvert carries the route over
    /// the water (author-confirmed canon, 2026-09-14). Frozen bed and snow banks are
    /// presentation; the slopes themselves stop the player.
    /// </summary>
    public static double RiverChannel(float x, float z)
    {
        // Relayout v3 (author, 2026-10-01): no river. A wide, deep gorge closes the
        // village from the Kara-Urman forest: a flat frozen bottom and walls far past
        // the controller's floor limit. Only the suspension bridge spans it.
        var distance = System.Math.Abs(z - RiverMeander(x));
        if (distance >= GorgeHalfWidth) return 0.0;
        var t = distance / GorgeHalfWidth;
        var wall = t <= .5 ? 1.0 : 1.0 - Mathf.SmoothStep(.5f, 1f, (float)t);
        return -GorgeDepth * wall;
    }

    /// <summary>Half the gorge width, rim to centre (metres).</summary>
    public const double GorgeHalfWidth = 8.0;
    /// <summary>Gorge depth below the surrounding ground (metres).</summary>
    public const double GorgeDepth = 9.0;

    /// <summary>
    /// The ravine with a stream that splits the village (author, 2026-09-25).
    /// It runs north from the river east of the FAP; the accessible half of
    /// Act I lies west of it, the second half on the far bank. Same profile as
    /// the river channel: 3.4 m deep over 9.2 m, so its sides are past the
    /// controller's floor limit. Only the collapsed bridge spans it.
    /// </summary>
    public static double RavineCentre(double z)
        => 50.5 + 1.6 * System.Math.Sin(z / 11.0) + 0.7 * System.Math.Sin(z / 4.1);

    public const double RavineHalfWidth = 4.6;

    public static double RavineChannel(float x, float z)
    {
        if (z < -92f) return 0.0;
        var distance = System.Math.Abs(x - RavineCentre(z));
        if (distance >= RavineHalfWidth) return 0.0;
        return -3.4 * System.Math.Cos(System.Math.PI * 0.5 * distance / RavineHalfWidth);
    }

    /// <summary>Centre line of the southern gorge (the name is kept from the former river).</summary>
    public static double RiverMeander(float x)
        => -97.0 + 1.2 * System.Math.Sin(x / 14.0) + .5 * System.Math.Sin(x / 5.3);

    public static double Ground(float x, float z)
    {
        var ground = AuthoredGround(x, z);
        // Relayout v3 stage 5: the babai yard was moved whole to the main street. Under its
        // new footprint the ground is the old yard's own ground carried with it, so every
        // authored step, plinth and path keeps its contact; it feathers out over 2.5 m and
        // never lifts the carriageway.
        var outside = BabaiRelocation.OutsideNewYard(x, z);
        if (outside >= 2.5f) return ground;
        var blend = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp(outside / 2.5f, 0f, 1f));
        // The main street's carriageway and first verge metre stay the street's own.
        var toMain = double.MaxValue;
        for (var i = 0; i < MainAxis.Length - 1; i++)
            toMain = System.Math.Min(toMain, DistanceToSegment(x, z, MainAxis[i].X, MainAxis[i].Z, MainAxis[i + 1].X, MainAxis[i + 1].Z));
        blend *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp(((float)toMain - (MainHalfWidth + .4f)) / 1.2f, 0f, 1f));
        // The generated parking support owns this small level patch. Fade the
        // relocated yard's contribution out across the same support feather.
        blend *= 1f - NivaParking.Blend(x, z);
        if (blend <= 0) return ground;
        var old = BabaiRelocation.Inverse(new Vector2(x, z));
        return ground + (AuthoredGround(old.X, old.Y) + BabaiRelocation.Lift - ground) * blend;
    }

    private static double AuthoredGround(float x, float z)
    {
        var generated = GeneratedGround(x, z);
        return Strokes.Length == 0 ? generated : ApplyStrokes(x, z, generated, GeneratedGround);
    }

    /// <summary>The generator's ground before author strokes.</summary>
    public static double GeneratedGround(float x, float z)
    {
        var height = GeneratedGroundWithoutHouseholdPads(x, z);
        // Real level yard platforms share the adjacent street grade. Author
        // strokes remain the final override in Ground; the river/ravine stay cut.
        if (RiverChannel(x, z) != 0 || RavineChannel(x, z) != 0) return height;
        foreach (var pad in HouseholdPads.At(x, z))
        {
            var outside = pad.Outside(x, z);
            if (outside >= pad.Feather) continue;
            if (double.IsNaN(pad.Target)) pad.Target = FieldSurface(pad.AnchorX, pad.AnchorZ, withLaneRelief: false);
            var blend = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp(outside / pad.Feather, 0f, 1f));
            // The plot feather must not raise a ramp through the carriageway.
            // The real parcel stays level; its exterior blend ends at the verge.
            if (outside > 0)
            {
                var road = RoadInfo(x, z);
                blend *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp(((float)road.Distance - ((float)road.HalfWidth + .7f)) / (pad.Feather - .7f), 0f, 1f));
            }
            height += (pad.Target - height) * blend;
        }
        var parkingOutside = NivaParking.Outside(x, z);
        if (parkingOutside < NivaParking.Feather)
        {
            if (double.IsNaN(NivaParking.Target))
                NivaParking.Target = FieldSurface(NivaParkingAnchorX, NivaParkingAnchorZ, withLaneRelief: false);
            var blend = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp(parkingOutside / NivaParking.Feather, 0f, 1f));
            height += (NivaParking.Target - height) * blend;
        }
        var cartOutside = HorseCartParking.Outside(x, z);
        if (cartOutside < HorseCartParking.Feather)
        {
            if (double.IsNaN(HorseCartParking.Target))
                HorseCartParking.Target = FieldSurface(HorseCartParkingAnchorX, HorseCartParkingAnchorZ, withLaneRelief: false);
            var blend = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp(cartOutside / HorseCartParking.Feather, 0f, 1f));
            height += (HorseCartParking.Target - height) * blend;
        }
        return height;
    }

    private static double GeneratedGroundWithoutHouseholdPads(float x, float z)
        => FieldSurface(x, z, withLaneRelief: true);

    /// <summary>
    /// The generated field without the household pads. <paramref name="withLaneRelief"/>
    /// is off when a pad reads the street grade it has to match: a level yard is the
    /// mass the lane is cut into, so it must keep the field height and not inherit
    /// the trough that belongs to the carriageway.
    /// </summary>
    private static double FieldSurface(float x, float z, bool withLaneRelief)
    {
        var baseHeight = Terrain(x, z);
        var (distance, halfWidth, relief) = RoadProfile(x, z);
        if (!withLaneRelief) relief = 0.0;
        var channel = System.Math.Min(RiverChannel(x, z), RavineChannel(x, z));
        if (channel != 0.0)
        {
            return baseHeight + channel;
        }

        // The 2m terrain triangles also need a graded verge around the northern
        // hairpin. Otherwise an outer grid corner imports the forest bank into
        // the carriageway between samples, even while the road centre is level.
        var gradedWidth = halfWidth + (z > 194f ? 1.5 : 0.0);
        var shoulder = z > 194f ? 4.0 : 3.0;
        if (distance >= gradedWidth + shoulder)
        {
            return baseHeight + relief;
        }
        // Cut the northern loop into the foot of the forest hill rather than
        // sending the inhabited street up its steep shoulder. This is the
        // actual visual/collision height field, including the roadside blend.
        var crown = baseHeight - 0.02;
        if (z > 194f)
        {
            var roadCentre = ClosestRoadPoint(x,z);
            // A road has a graded cross-section. Sample its centreline, not
            // the forest shoulder under the outer wheel, and keep a shallow crown.
            var foot = Terrain(roadCentre.X, Mathf.Min(roadCentre.Y, 204f)) - .02 - distance * .012;
            crown += (foot - crown) * Mathf.SmoothStep(194f, 208f, z);
        }
        // The lane profile is applied after the roadside blend, which only owns
        // the old 2 cm crown flattening; damping the trough with it would halve
        // the crest of every bank and leave the lane reading as a painted stripe.
        if (distance <= gradedWidth)
        {
            return crown + relief;
        }
        var blend = 1.0 - (distance - gradedWidth) / shoulder;
        return baseHeight * (1.0 - blend) + crown * blend + relief;
    }

    /// <summary>Ground with the same grid jitter as the authored mesh, so the collider hugs the visual terrain.</summary>
    public static double GroundWithJitter(float x, float z)
    {
        var (distance, halfWidth) = RoadInfo(x, z);
        var margin = TerrainJitterMargin(distance, halfWidth);
        var jx = (ValueNoise(x * 0.9, z * 0.77) - 0.5) * 2.0 * margin;
        var jy = (ValueNoise(z * 0.9 + 3.1, x * 0.77) - 0.5) * 2.0 * margin;
        return Ground(x + (float)jx, z + (float)-jy * -1f);
    }

    /// <summary>Presentation support sampled from the unchanged traversal triangles.</summary>
    public static float CollisionGround(float x, float z)
    {
        var columns = GridColumns;
        var rows = GridRows;
        var column = (int)System.Math.Floor((x - MinX) / Step);
        var row = (int)System.Math.Floor((z - MinZ) / Step);
        var faces = TerrainFaces;
        // Jitter is bounded below one grid cell; only these nine cells can
        // contain the query. This is the collider's actual diagonal/winding.
        for (var iy = System.Math.Max(0, row - 1); iy <= System.Math.Min(rows - 1, row + 1); iy++)
        for (var ix = System.Math.Max(0, column - 1); ix <= System.Math.Min(columns - 1, column + 1); ix++)
        for (var triangle = 0; triangle < 2; triangle++)
        {
            var index = (iy * columns + ix) * 6 + triangle * 3;
            var a = faces[index]; var b = faces[index + 1]; var c = faces[index + 2];
            var denominator = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            var u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / denominator;
            var v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / denominator;
            if (u >= -.00001f && v >= -.00001f && u + v <= 1.00001f)
                return u * a.Y + v * b.Y + (1f - u - v) * c.Y;
        }
        // Beyond the physical terrain the existing analytic field supports
        // the presentation-only horizon; no traversal surface is invented.
        if (x > MinX + Step && x < MaxX - Step && z > MinZ + Step && z < MaxZ - Step)
            throw new System.InvalidOperationException($"Terrain triangle missing at {x}, {z}");
        return (float)Ground(x, z);
    }

    private static Vector3[] BuildTerrainFaces()
    {
        var cols = GridColumns + 1;
        var rows = GridRows + 1;
        var verts = new Vector3[rows * cols];
        for (var iy = 0; iy < rows; iy++)
        {
            var z = MinZ + iy * Step;
            for (var ix = 0; ix < cols; ix++)
            {
                var x = MinX + ix * Step;
                var (distance, halfWidth) = RoadInfo(x, z);
                var margin = TerrainJitterMargin(distance, halfWidth);
                var jx = (float)((ValueNoise(x * 0.9, z * 0.77) - 0.5) * 2.0 * margin);
                var jy = (float)((ValueNoise(z * 0.9 + 3.1, x * 0.77) - 0.5) * 2.0 * margin);
                var xj = x + jx;
                var zj = z + jy;
                verts[iy * cols + ix] = new Vector3(xj, (float)Ground(xj, zj), zj);
            }
        }
        var faces = new Vector3[(rows - 1) * (cols - 1) * 6];
        var p = 0;
        for (var iy = 0; iy < rows - 1; iy++)
        {
            for (var ix = 0; ix < cols - 1; ix++)
            {
                var a = iy * cols + ix;
                // Match the authored winding (up-facing quads).
                faces[p++] = verts[a];
                faces[p++] = verts[a + cols + 1];
                faces[p++] = verts[a + cols];
                faces[p++] = verts[a];
                faces[p++] = verts[a + 1];
                faces[p++] = verts[a + cols + 1];
            }
        }
        return faces;
    }
}
