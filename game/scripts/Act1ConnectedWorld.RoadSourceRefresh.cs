using System.Text.Json;
using Godot;
using Urman.Experiments.AgentBAct1;
using FileAccess = Godot.FileAccess;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // One immutable survey per world build. Mesh jobs, address registration and
    // collision jobs may run on different frames. None may read a newer revision
    // halfway through the build. Studio swaps both banks in one transaction.
    internal sealed record ParcelPad(Vector2 Centre, float Yaw, Vector2 Half, Vector2 Street, float Feather);
    internal sealed record District(FarBankRoad[] Roads, YardLot[] Lots, ParcelPad[] Pads,
        JsonElement[] Entities, FarBankPublic[] Buildings, Vector3 Green);

    internal static class ArrivalPaths
    {
        // The west verge links the family gate and the square. A short crossing
        // comes from the arrival stop. The same junction serves both paths.
        private static Vector2 FamilyPathJunction()
        {
            var a = AgentBAct1Layout.HousePathAxis[0];
            var b = AgentBAct1Layout.HousePathAxis[1];
            return a.Lerp(b, Mathf.Clamp(Mathf.InverseLerp(a.X, b.X, -3.16f), 0f, 1f));
        }

        internal static readonly FarBankRoad WestVerge = new("walk-arrival-square", "tukay",
            [FamilyPathJunction(), new(-3.14f, 5.75f),
             new(-3.01f, 11.6f), new(-3.08f, 19.6f), new(-3.05f, 26.4f),
             new(-3.48f, 30f), new(-4.75f, 33f), AgentBAct1Layout.PlazaWalkAxis[2]], 1.36f);
        internal static readonly FarBankRoad Crossing = new("walk-stop-crossing", "tukay",
            [new(3.15f, 6.35f), new(1.47f, 6.12f), new(-.18f, 5.75f), WestVerge.Points[1]], 1.48f);
        internal static readonly FarBankRoad[] All = [WestVerge, Crossing, BabaiWalkPlan.Path];
        internal static readonly ((float X, float Z)[] Points, double HalfWidth)[] TerrainAxes =
            All.Select(ToTerrainAxis).ToArray();
    }

    private static ((float X, float Z)[] Points, double HalfWidth) ToTerrainAxis(FarBankRoad road)
        => (road.Points.Select(point => (point.X, point.Y)).ToArray(), road.TerrainHalfWidth);

    internal sealed class VillagePlan
    {
        public const string OpenPath = AgentBAct1Layout.OpenPartPlotPath;
        public const string FarPath = AgentBAct1HeightField.FarBankPlotPath;
        private const string NorthPath = "res://content/world/act1_north_street.world.v1.json";
        public static VillagePlan Current { get; private set; } = new();
        public readonly District Open, Far;
        public readonly FarBankRoad WellWalk;
        public readonly YardLot[] Lots;
        public readonly IReadOnlyDictionary<string, YardLot> LotsById;
        public readonly ParcelPad[] Pads;
        public readonly ((float X, float Z)[] Points, double HalfWidth)[] TerrainAxes;
        private readonly JsonElement[] _north;

        private VillagePlan()
        {
            var roadIds = ArrivalPaths.All.Select(road => road.Id).ToHashSet(StringComparer.Ordinal);
            roadIds.UnionWith(["walk-well-ring", "ravine-east-landing", "ravine-bridge-approach",
                "ravine-bridge-span", "bridge-approach-axis", "main-axis", "fap-axis", "house-path",
                "plaza-drive", "plaza-walk", "mosque-walk", "walk-plaza-school", "walk-plaza-club",
                "walk-plaza-office", "walk-plaza-post", "zirat-axis", "kara-axis", "tamara-fence-approach"]);
            var lotsById = new Dictionary<string, YardLot>(StringComparer.Ordinal);
            var entityIds = new HashSet<string>(StringComparer.Ordinal);
            Open = ReadDistrict(OpenPath);
            Far = ReadDistrict(FarPath);
            var ring = new Vector2[17];
            for (var i = 0; i < ring.Length - 1; i++)
            {
                var angle = Mathf.Tau * i / (ring.Length - 1);
                ring[i] = new(Far.Green.X + Mathf.Cos(angle) * 3.2f, Far.Green.Z + Mathf.Sin(angle) * 3.2f);
            }
            ring[^1] = ring[0];
            WellWalk = new("walk-well-ring", "yar", ring, 1.6f);
            _north = FileAccess.FileExists(NorthPath) ? ReadEntities(Read(NorthPath)) : [];
            Lots = [.. Open.Lots, .. Far.Lots];
            LotsById = lotsById;
            Pads = [.. ReadPads(_north), .. Far.Pads, .. Open.Pads];
            TerrainAxes = Far.Roads.Concat(Open.Roads).Append(WellWalk).Select(ToTerrainAxis).ToArray();

            static JsonElement Read(string path)
            {
                if (!FileAccess.FileExists(path)) throw new InvalidDataException($"Missing village plan: {path}");
                using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(path));
                return doc.RootElement.Clone();
            }

            JsonElement[] ReadEntities(JsonElement root)
            {
                if (root.GetProperty("executor").GetString() != "generic")
                    throw new InvalidDataException("A settlement plot must be a generic world plot.");
                var entries = root.GetProperty("entities").EnumerateArray().ToArray();
                foreach (var e in entries)
                    if (e.GetProperty("id").GetString() is not { Length: > 0 } id || !entityIds.Add(id))
                        throw new InvalidDataException("Missing or repeated village entity id.");
                return entries;
            }

            District ReadDistrict(string path)
            {
                var root = Read(path);
                var entities = ReadEntities(root);
                var roads = root.GetProperty("roads").EnumerateArray().Select(row =>
                {
                    var id = row.GetProperty("id").GetString();
                    var street = row.GetProperty("street").GetString();
                    var width = row.GetProperty("width").GetDouble();
                    var points = row.GetProperty("points").EnumerateArray().Select(ReadPlanPoint).ToArray();
                    if (string.IsNullOrWhiteSpace(id) || street is null || !roadIds.Add(id) ||
                        !float.IsFinite((float)width) || width <= 0 || points.Length < 2 ||
                        points.Any(p => !InTerrainEnvelope(p)) ||
                        points.Zip(points.Skip(1)).Any(pair => pair.First.DistanceSquaredTo(pair.Second) < .0001f))
                        throw new InvalidDataException($"Invalid or repeated road '{id}' in {path}.");
                    return new FarBankRoad(id, street, points, (float)width) { TerrainHalfWidth = width * .5 };
                }).ToArray();
                var lots = ReadDistrictLots(root, path);
                foreach (var lot in lots)
                    if (!lotsById.TryAdd(lot.Id, lot)) throw new InvalidDataException($"Duplicate lot: {lot.Id}");
                var buildings = Array.Empty<FarBankPublic>();
                var green = Vector3.Zero;
                if (path == FarPath)
                {
                    if (!roads.Any(road => road.Id == "yar-north"))
                        throw new InvalidDataException("Missing far-bank bridge landing on yar-north.");
                    buildings = root.GetProperty("publicBuildings").EnumerateArray().Select(b => new FarBankPublic(
                        b.GetProperty("id").GetString()!, b.GetProperty("label").GetString()!,
                        AuthoredWorldPlot.ToVector3(b.GetProperty("position")), b.GetProperty("yawDegrees").GetSingle(),
                        ReadPlanPoint(b.GetProperty("size")))).ToArray();
                    var common = root.GetProperty("green");
                    green = new(common.GetProperty("x").GetSingle(), 0, common.GetProperty("z").GetSingle());
                    if (!green.IsFinite() || buildings.Any(b => !b.Position.IsFinite() || !float.IsFinite(b.Yaw)
                        || b.Size.X <= 0 || b.Size.Y <= 0))
                        throw new InvalidDataException("Invalid far bank public footprint.");
                }
                return new(roads, lots, ReadPads(entities).ToArray(), entities, buildings, green);
            }
        }

        // Studio accepts coordinates at the boundary. Do not send an
        // out-of-world segment through an unbounded range of spatial cells.
        private static bool InTerrainEnvelope(Vector2 p)
            => p.X >= AgentBAct1HeightField.MinX && p.X <= AgentBAct1HeightField.MaxX
               && p.Y >= AgentBAct1HeightField.MinZ && p.Y <= AgentBAct1HeightField.MaxZ;

        private static IEnumerable<ParcelPad> ReadPads(IEnumerable<JsonElement> entities)
        {
            foreach (var entity in entities)
            {
                var p = entity.GetProperty("params");
                if (!p.TryGetProperty("terrainPad", out var pad)) continue;
                var at = AuthoredWorldPlot.ToVector3(p.GetProperty("position"));
                var half = ReadPlanPoint(pad.GetProperty("halfSize"));
                var anchor = ReadPlanPoint(pad.GetProperty("streetAnchor"));
                var yaw = p.GetProperty("yawDegrees").GetSingle();
                var feather = pad.GetProperty("feather").GetSingle();
                if (!at.IsFinite() || !float.IsFinite(yaw) || !float.IsFinite(feather) || feather <= .7f ||
                    half.X <= 0 || half.Y <= 0)
                    throw new InvalidDataException($"Invalid terrain pad for {entity.GetProperty("id")}.");
                yield return new(new(at.X, at.Z), yaw, half, anchor, feather);
            }
        }

        // Preserve the director's support for extra Studio plots and alternate
        // directories. The two districts and the northern lots already live here.
        public static IEnumerable<JsonElement> EntitiesAt(string path)
        {
            if (path == OpenPath) return Current.Open.Entities;
            if (path == FarPath) return Current.Far.Entities;
            if (path == NorthPath) return Current._north;
            using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(path));
            var root = doc.RootElement;
            if (!root.TryGetProperty("executor", out var executor) || executor.GetString() != "generic") return [];
            return root.GetProperty("entities").Clone().EnumerateArray().ToArray();
        }

        public static Action Reload()
        {
            var previous = Current;
            var next = new VillagePlan();
            var restoreTerrain = AgentBAct1HeightField.ReplacePlotRoadAxesForStudio(next.TerrainAxes, next.Pads);
            Current = next;
            return () =>
            {
                if (!ReferenceEquals(Current, next)) return;
                Current = previous;
                restoreTerrain();
            };
        }
    }

    internal static Action ReloadRoadSourcesForStudio() => VillagePlan.Reload();
}
