using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>
/// One fence system for every household lot (author 2026-10-02: «пересобери все заборы»).
/// The two banks share a network of surveyed lot corners. Split edges at T junctions,
/// build each length just once and seat adjoining rails on the same upright.
/// Nothing is fenced on a carriageway, in the babai yard (its authored fences carry the yard
/// mechanics) or on Tamara's plot (her broken fence is a quest). The parcels' own short rails
/// and the old layout's leftover rails are retired.
/// </summary>
public partial class Act1ConnectedWorld
{
    internal sealed record YardLot(string Id, string Kind, Vector2 Centre, float Yaw, Vector2 Size, string SourcePath = "")
    {
        // Front left, front right, rear right, rear left in world X/Z.
        public Vector2[] Corners { get; init; } = [];
        public Vector2? GatePoint { get; init; }
        public IReadOnlyDictionary<string, int[]> FenceAlignment { get; init; }
            = new Dictionary<string, int[]>(StringComparer.Ordinal);
    }

    private YardLot[]? _builtYardLots;

    /// <summary>
    /// VIS-088: one fence family is one construction, not one colour. Every value
    /// here is a carpentry measurement the author can edit: board thickness stays
    /// in the 20–40 mm range the card requires, bay length is the real distance
    /// between supporting posts, and the lean of a post is bounded (typically ≤4°,
    /// a settled post of a repaired run up to 8°). Nothing here randomises per
    /// board: within a family every board is the same piece, and only the authored
    /// hand-cut profiles vary by a fixed three-step pattern.
    /// </summary>
    internal sealed record FenceDesign
    {
        public required string Id { get; init; }
        /// <summary>Kept for the existing collision meta consumers (timberStyle).</summary>
        public required int Style { get; init; }
        public required float Height { get; init; }
        public required float BoardThickness { get; init; }
        public required float BoardWidth { get; init; }
        public required float BoardSpacing { get; init; }
        public required float BayLength { get; init; }
        public required float PostSection { get; init; }
        public required float RailThickness { get; init; }
        public required float RailDepth { get; init; }
        /// <summary>Height of the lower bearing rail above this bay's own ground.</summary>
        public required float LowerRailHeight { get; init; }
        /// <summary>How far below the fence crown the upper bearing rail runs.</summary>
        public required float UpperRailDrop { get; init; }
        public required float LeanDegrees { get; init; }
        /// <summary>Settled post of a repaired run; applied to one post, never to all.</summary>
        public float SettledLeanDegrees { get; init; }
        /// <summary>Wide/narrow boards alternate, as on a fence repaired from what was left.</summary>
        public bool MixedBoards { get; init; }
        /// <summary>Horizontal withies woven through dense uprights (плетень).</summary>
        public bool Woven { get; init; }
        /// <summary>Thin uprights hung between open rails instead of a closed run.</summary>
        public bool RailWithUprights { get; init; }
        public bool CapRail { get; init; }
        public bool RepairBay { get; init; }
        /// <summary>The painterly surface the family's own timber is read as. A woven
        /// or railed fence is not painted, so it takes the weathered board surface and
        /// only a wash of the authored colour; the closed picket families keep the
        /// painted trim surface. Swap to "wattle" here once
        /// `assets/textures/painterly/wattle_weave_v1_albedo.png` exists (surface is
        /// already declared in PainterlyMaterialLibrary, the file is not).</summary>
        public string Surface { get; init; } = "wood_painted_trim";
        /// <summary>Pointed (sharpened) picket crowns.</summary>
        public bool PointedTops { get; init; }
        /// <summary>Rounded scalloped palisadnik crowns.</summary>
        public bool ScallopedTops { get; init; }
        /// <summary>Extra horizontal rails beyond the two bearing rails.</summary>
        public float[] ExtraRailHeights { get; init; } = [];
    }

    /// <summary>Five street constructions. Each lot takes one in street order, so a
    /// neighbour is always read as a different fence even before its paint.</summary>
    private static readonly FenceDesign[] StreetDesigns =
    [
        new() { Id = "rough-picket", Style = 0, Height = 1.18f, BoardThickness = .028f, BoardWidth = .095f,
            BoardSpacing = .17f, BayLength = 2.35f, PostSection = .12f, RailThickness = .045f, RailDepth = .075f,
            LowerRailHeight = .27f, UpperRailDrop = .23f, LeanDegrees = 1.2f, PointedTops = true },
        new() { Id = "painted-palisadnik", Style = 1, Height = 1.10f, BoardThickness = .026f, BoardWidth = .095f,
            BoardSpacing = .17f, BayLength = 2.10f, PostSection = .11f, RailThickness = .04f, RailDepth = .07f,
            LowerRailHeight = .26f, UpperRailDrop = .21f, LeanDegrees = .8f, ScallopedTops = true, CapRail = true },
        new() { Id = "repaired-mixed-board", Style = 2, Height = 1.24f, BoardThickness = .034f, BoardWidth = .115f,
            BoardSpacing = .165f, BayLength = 2.45f, PostSection = .13f, RailThickness = .045f, RailDepth = .08f,
            LowerRailHeight = .28f, UpperRailDrop = .24f, LeanDegrees = 2.4f, SettledLeanDegrees = 8f,
            MixedBoards = true, RepairBay = true, PointedTops = true },
        new() { Id = "wattle", Style = 3, Height = 1.20f, BoardThickness = .030f, BoardWidth = .075f,
            BoardSpacing = .16f, BayLength = 2.25f, PostSection = .12f, RailThickness = .032f, RailDepth = .05f,
            LowerRailHeight = .30f, UpperRailDrop = .10f, LeanDegrees = 1.6f, Woven = true,
            Surface = "wood_fence", ExtraRailHeights = [.48f, .92f, 1.10f] },
        new() { Id = "simple-rail", Style = 4, Height = 1.30f, BoardThickness = .024f, BoardWidth = .070f,
            BoardSpacing = .26f, BayLength = 2.60f, PostSection = .14f, RailThickness = .06f, RailDepth = .14f,
            LowerRailHeight = .42f, UpperRailDrop = .10f, LeanDegrees = 3.2f, RailWithUprights = true,
            Surface = "wood_fence", CapRail = true, ExtraRailHeights = [.84f, 1.20f] },
    ];

    /// <summary>The working yard boundary: plain weathered boards, uneven hand-cut
    /// crowns and one repaired bay. Not a street design, so it never appears on the
    /// street face (VIS-019).</summary>
    private static readonly FenceDesign YardBoundaryDesign = new()
    {
        Id = "yard-boundary-board", Style = 5, Height = 1.38f, BoardThickness = .034f, BoardWidth = .11f,
        BoardSpacing = .16f, BayLength = 2.35f, PostSection = .12f, RailThickness = .045f, RailDepth = .075f,
        LowerRailHeight = .27f, UpperRailDrop = .23f, LeanDegrees = 1f, SettledLeanDegrees = 6f,
        RepairBay = true, Surface = "wood_fence"
    };

    private static readonly Regex LegacyFenceName = new(
        @"Fence|Rail|Picket|Paling|Palisade|Wattle|Holding\w*(Shed|Post)|^Gate_House|^(Woodpile_House|WoodpileBanya)|^HouseA\d",
        RegexOptions.Compiled);
    private static readonly Regex NotAFence = new(@"Window|Portal|Stair|Porch|Balcony|Shelf|Bridge|Guard|Bed|Ladder|Bench|Sign|Rim", RegexOptions.Compiled);

    private static readonly string[] YardFenceProtectedRoots =
    [
        "AuthoredWorldDirector", "YardFences", "TamaraFenceQuest", "VillageRavine", "VillageForestGorge",
        "ZiratRoadsideAuthoredKitPresentation", "AgentB_ZiratKit", "SovkhozSquare", "VillageMosqueComplex",
        "FapClinicAuthoredKitPresentation", "FapServiceExplorationPresentation", "RearYardGate",
        "BabaiYardSideGateExploration", "AgentB_TerrainRoadKit", "AgentB_TerrainCollision", "MainStreetSnowBanks",
        "VillageVehicles", "Act1People", "SettlementAddressPresentation", "WetVillageRoadKitPresentation",
    ];

    internal static IReadOnlyList<YardLot> YardLots(IReadOnlyDictionary<string, string>? sourceTexts = null)
    {
        var lots = new List<YardLot>();
        foreach (var path in new[] { AgentBAct1Layout.OpenPartPlotPath, AgentBAct1HeightField.FarBankPlotPath })
        {
            string? sourceText = null;
            var hasSourceText = false;
            if (sourceTexts is not null)
                foreach (var source in sourceTexts)
                    if (string.Equals(source.Key, path, StringComparison.Ordinal))
                    {
                        sourceText = source.Value;
                        hasSourceText = true;
                        break;
                    }
            if (hasSourceText && sourceText is null)
                throw new InvalidDataException($"Source text for '{path}' is null.");
            if (!hasSourceText)
            {
                if (!global::Godot.FileAccess.FileExists(path)) continue;
                sourceText = global::Godot.FileAccess.GetFileAsString(path);
            }
            using var doc = JsonDocument.Parse(sourceText ?? throw new InvalidDataException($"Source text for '{path}' is unavailable."));
            if (!doc.RootElement.TryGetProperty("lots", out var items)) continue;
            foreach (var lot in items.EnumerateArray())
            {
                var parcel = new YardLot(lot.GetProperty("id").GetString()!, lot.GetProperty("kind").GetString()!,
                    new Vector2(lot.GetProperty("position")[0].GetSingle(), lot.GetProperty("position")[1].GetSingle()),
                    lot.GetProperty("yawDegrees").GetSingle(),
                    new Vector2(lot.GetProperty("size")[0].GetSingle(), lot.GetProperty("size")[1].GetSingle()), path)
                {
                    FenceAlignment = ParseFenceAlignment(lot),
                    GatePoint = lot.TryGetProperty("gatePoint", out var gate) ? ReadFencePoint(gate) : null
                };
                var corners = lot.TryGetProperty("corners", out var polygon)
                    ? polygon.EnumerateArray().Select(ReadFencePoint).ToArray()
                    : RectangularFenceCorners(parcel);
                if (corners.Length != 4 || Enumerable.Range(0, 4).Any(i =>
                        (corners[(i + 1) % 4] - corners[i]).Cross(corners[(i + 2) % 4] - corners[i]) >= 0f))
                    throw new InvalidDataException($"Invalid fence outline in {path} lot {parcel.Id}.");
                lots.Add(parcel with { Corners = corners });
            }
        }
        return lots;
    }

    private static Vector2 ReadFencePoint(JsonElement point)
    {
        var result = new Vector2(point[0].GetSingle(), point[1].GetSingle());
        if (!result.IsFinite()) throw new InvalidDataException("A fence point must be finite.");
        return result;
    }

    private static Vector2[] RectangularFenceCorners(YardLot lot)
    {
        var face = new Vector2(Mathf.Sin(Mathf.DegToRad(lot.Yaw)), Mathf.Cos(Mathf.DegToRad(lot.Yaw)));
        var side = new Vector2(face.Y, -face.X);
        var front = lot.Centre + face * (lot.Size.Y * .5f);
        var back = lot.Centre - face * (lot.Size.Y * .5f);
        var left = -side * (lot.Size.X * .5f);
        // The pre-contour open-part plot needed this clearance to the office plinth.
        var right = -left - (lot.Id == "ADR-H020" ? side * .55f : Vector2.Zero);
        return [front + left, front + right, back + right, back + left];
    }

    private const float CartGatePostOffset = 1.72f;
    private const float WicketPostOffset = .62f;

    private float? FrontGateDistance(YardLot lot)
    {
        if (AddressRegistry is not { } registry || !registry.Addresses.TryGetValue(lot.Id, out var address)
            || !registry.AccessPoints.TryGetValue(address.AccessId, out var access)) return null;
        var target = lot.GatePoint ?? new Vector2((float)access.Position.X, (float)access.Position.Z);
        var delta = lot.Corners[1] - lot.Corners[0];
        var length = delta.Length();
        if (length <= 4.4f) return null;
        var margin = Mathf.Min(length * .5f, length > 5f ? 2.6f : 1.6f);
        return Mathf.Clamp((target - lot.Corners[0]).Dot(delta / length), margin, length - margin);
    }

    private static IReadOnlyDictionary<string, int[]> ParseFenceAlignment(JsonElement lot)
    {
        var result = new Dictionary<string, int[]>(StringComparer.Ordinal);
        if (!lot.TryGetProperty("fenceAlignment", out var alignment)) return result;
        if (alignment.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("fenceAlignment must be an object mapping run IDs to post-index arrays.");
        foreach (var run in alignment.EnumerateObject())
        {
            if (string.IsNullOrWhiteSpace(run.Name) || result.ContainsKey(run.Name)
                || run.Value.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("fenceAlignment contains a duplicate/empty run ID or a non-array value.");
            var indices = new List<int>();
            var seen = new HashSet<int>();
            foreach (var item in run.Value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out var index) || !seen.Add(index))
                    throw new InvalidDataException($"fenceAlignment run '{run.Name}' contains a non-integer or duplicate post index.");
                indices.Add(index);
            }
            result.Add(run.Name, indices.ToArray());
        }
        return result;
    }

    private void RebuildYardFences()
    {
        var lots = YardLots();
        RebuildYardFences(lots, new Node3D { Name = "YardFences" }, studioPreview: false);
        _builtYardLots = lots.ToArray();
    }

    private void RebuildYardFences(IReadOnlyList<YardLot> lots, Node3D root, bool studioPreview)
    {
        var core = GetNode<Node3D>("Act1CoreWorldGreybox");
        var keep = lots.Where(lot => lot.Kind == "keep").ToArray();
        bool InLot(YardLot lot, Vector2 p, float grow)
        {
            var f = new Vector2(Mathf.Sin(Mathf.DegToRad(lot.Yaw)), Mathf.Cos(Mathf.DegToRad(lot.Yaw)));
            var s = new Vector2(f.Y, -f.X);
            var d = p - lot.Centre;
            return Mathf.Abs(d.Dot(s)) <= lot.Size.X * .5f + grow && Mathf.Abs(d.Dot(f)) <= lot.Size.Y * .5f + grow;
        }

        // 1. Retire every older yard fence: the street frontage runs, the old layout's rails and
        //    any fence-like piece standing on a lot line.
        var retired = 0;
        if (!studioPreview)
        {
            if (GetNodeOrNull("StreetFrontages") is { } frontages) { HidePresentationNode(frontages); retired++; }
            if (core.GetNodeOrNull("StreetFrontages") is { } coreFrontages) { HidePresentationNode(coreFrontages); retired++; }
            void Retire(Node node)
            {
                var name = node.Name.ToString();
                if (YardFenceProtectedRoots.Contains(name) || node.HasMeta("babaiRelocated") || node is InteractionTarget) return;
                if (node is Node3D spatial && spatial.Visible && LegacyFenceName.IsMatch(name) && !NotAFence.IsMatch(name))
                {
                    var at = spatial.GlobalPosition;
                    var box = spatial is VisualInstance3D visual ? visual.GlobalTransform * visual.GetAabb() : new Aabb(at, Vector3.Zero);
                    var centre = box.Size == Vector3.Zero ? new Vector2(at.X, at.Z) : new Vector2(box.GetCenter().X, box.GetCenter().Z);
                    var open = centre.X > -64 && centre.X < 46 && centre.Y > -95 && centre.Y < 160;
                    if (open || lots.Any(lot => InLot(lot, centre, .8f)))
                    {
                        HidePresentationNode(node);
                        node.SetMeta("suppressionReason", "yard fences rebuilt along lot lines (2026-10-02)");
                        retired++;
                        return;
                    }
                }
                foreach (var child in node.GetChildren().ToArray()) Retire(child);
            }
            foreach (var child in core.GetChildren().ToArray()) Retire(child);
            if (_zoneInstances.TryGetValue("village_day", out var street))
                foreach (var child in street.GetChildren().ToArray()) Retire(child);
        }

        // 2. Edges, front edges first so a shared corner keeps its street face.
        root.Visible = !studioPreview;
        root.SetMeta("presentationRole", "village yard fences along the real lot lines; five timber designs, open street gates and permeable yard boundaries");
        core.AddChild(root);
        var body = new StaticBody3D { Name = "YardFenceBody", CollisionLayer = 2, CollisionMask = 0 };
        body.SetMeta("collisionOwner", "authored-kit-blocker");
        root.AddChild(body);
        var nodes = lots.Where(l => l.Kind != "keep").SelectMany(l => l.Corners).Distinct().ToArray();
        var claimed = new HashSet<(Vector2 Start, Vector2 End)>();
        var jointPosts = new HashSet<Vector2>();
        var sharedLengths = 0;
        var sharedPosts = 0;
        // A single garden can border two smaller ones. Cut the long edge at
        // their common post before checking ownership, in either direction.
        IEnumerable<(Vector2 Start, Vector2 End)> Spans(Vector2 a, Vector2 b)
        {
            var length = a.DistanceTo(b);
            var axis = (b - a) / length;
            var joints = new List<(float T, Vector2 Point)>();
            foreach (var point in nodes)
            {
                var t = (point - a).Dot(axis);
                if (t > .03f && t < length - .03f && Mathf.Abs((point - a).Cross(axis)) <= .03f)
                    joints.Add((t, point));
            }
            var prev = a;
            foreach (var joint in joints.OrderBy(j => j.T))
            {
                yield return (prev, joint.Point);
                prev = joint.Point;
            }
            yield return (prev, b);
        }
        // Fences that stay (ravine rim, cemetery, Tamara's quest fence, the FAP service yard,
        // the mosque yard, the babai yard) and every building: a lot line stops short of them.
        var standing = new List<Rect2>();
        void Standing(Node node, bool fenceOnly)
        {
            foreach (var mesh in FindDescendants<MeshInstance3D>(node))
            {
                if (!mesh.IsVisibleInTree() || mesh.Mesh is null) continue;
                if (fenceOnly && !LegacyFenceName.IsMatch(mesh.Name.ToString()) && !mesh.Name.ToString().Contains("Wall", StringComparison.Ordinal)) continue;
                var box = mesh.GlobalTransform * mesh.GetAabb();
                if (box.Size.Length() > 60) continue;
                standing.Add(new Rect2(box.Position.X - .5f, box.Position.Z - .5f, box.Size.X + 1f, box.Size.Z + 1f));
            }
        }
        foreach (var name in new[] { "VillageRavine", "TamaraFenceQuest", "ZiratMemoryField", "FapExterior", "VillageMosqueComplex", "SovkhozSquare" })
            if (core.GetNodeOrNull(name) is { } fixedRoot) Standing(fixedRoot, true);
        foreach (var moved in FindDescendants<Node3D>(core).Where(n => n.HasMeta("babaiRelocated")).ToArray()) Standing(moved, true);
        // The registry stores a world-aligned box, which overhangs its own
        // plot at bends. The plot generator fits the main catalog houses to
        // these edges. Keep their conservative boxes for internal access only.
        var fitted = lots.Where(l => l.Kind == "parcel" && l.GatePoint.HasValue)
            .Select(l => l.Id).ToHashSet(StringComparer.Ordinal);
        var footprints = new List<(string Address, Vector2[] Polygon)>();
        var houseBounds = new Dictionary<string, Vector2[]>(StringComparer.Ordinal);
        if (AddressRegistry is { } reg)
            foreach (var building in reg.Buildings.Values)
            {
                if (building.Footprint.Count < 3) continue;
                var polygon = building.Footprint.Select(q => new Vector2((float)q.X, (float)q.Z)).ToArray();
                if (building.AddressId is { } id && fitted.Contains(id) &&
                    reg.Addresses.TryGetValue(id, out var owner) && owner.BuildingId == building.BuildingId)
                    houseBounds[id] = polygon;
                else footprints.Add((building.AddressId ?? building.BuildingId, polygon));
            }
        static bool InPolygon(Vector2[] poly, Vector2 p)
        {
            var c = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                if ((poly[i].Y > p.Y) != (poly[j].Y > p.Y)
                    && p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y + 1e-6f) + poly[i].X) c = !c;
            return c;
        }
        string currentLot = "", currentKind = "";
        bool Blocked(Vector2 p)
        {
            var (distance, halfWidth) = AgentBAct1HeightField.RoadInfo(p.X, p.Y);
            if (distance < halfWidth + .35) return true;
            if (BabaiRelocation.OutsideNewYard(p.X, p.Y) < .4f) return true;
            if (keep.Any(lot => InLot(lot, p, .4f))) return true;
            if (standing.Any(r => r.HasPoint(p))) return true;
            // A kit lot is only nominal: its real building may reach past it, so it is never crossed.
            return footprints.Any(fp => (fp.Address != currentLot || currentKind != "parcel") && InPolygon(fp.Polygon, p));
        }
        // Clip only around protected geometry and public travel. Endpoints of
        // intact segments stay exact, including non-integer lengths and gates.
        IEnumerable<(Vector2 Start, Vector2 End)> ClearSpans(Vector2 a, Vector2 b)
        {
            var count = Mathf.Max(1, Mathf.CeilToInt(a.DistanceTo(b) / .32f));
            var previous = a;
            var start = a;
            var blocked = Blocked(a);
            for (var i = 1; i <= count; i++)
            {
                var point = i == count ? b : a.Lerp(b, (float)i / count);
                var next = Blocked(point);
                if (blocked != next)
                {
                    var lo = previous;
                    var hi = point;
                    for (var j = 0; j < 5; j++)
                    {
                        var mid = (lo + hi) * .5f;
                        if (Blocked(mid) == blocked) lo = mid;
                        else hi = mid;
                    }
                    if (blocked) start = hi;
                    else yield return (start, lo);
                    blocked = next;
                }
                previous = point;
            }
            if (!blocked) yield return (start, b);
        }

        // A garden path can serve the back of a yard. Only admit an exit
        // where a narrow public trail runs just outside, parallel to the
        // fence. A neighbour's boundary must never become a shortcut.
        bool GardenExit(YardLot lot, Vector2 a, Vector2 b, out Vector2 exit)
        {
            exit = default;
            if (lot.Kind != "parcel" || lot.GatePoint is not { } entry || a.DistanceTo(b) < 6f)
                return false;
            var axis = (b - a).Normalized();
            var inward = new Vector2(-axis.Y, axis.X);
            var t = Mathf.Clamp((entry - a).Dot(axis), 2f, a.DistanceTo(b) - 2f);
            exit = a + axis * t;
            foreach (var u in new[] { -1f, 0f, 1f })
            {
                var at = exit + axis * u;
                var outside = at - inward * 1.65f;
                var (d, half) = AgentBAct1HeightField.RoadInfo(outside.X, outside.Y);
                if (half > .9 || d > half * .7 || Blocked(at)) return false;
                for (var k = 1; k <= 4; k++)
                {
                    var step = at + inward * (.45f * k);
                    if (Blocked(step) || (houseBounds.TryGetValue(lot.Id, out var box) && InPolygon(box, step))
                        || footprints.Any(fp => fp.Address == lot.Id && InPolygon(fp.Polygon, step)))
                        return false;
                }
            }
            return true;
        }
        string[] streetColours = ["5f7d5a", "4f6f8c", "a8854a", "8a8f86", "6b8a7a", "7d5a4a"];
        // author photo reference T1 (09.10.2026): painted picket fences — ochre, faded green, faded sky blue, old white.
        string[] paintedStreetColours = ["c9874a", "7f9a74", "8fb0c4", "dcd6c8"];
        // VIS-088: the construction of a street fence is handed out in street order
        // on each frontage, so two neighbouring lots never read as the same build.
        // The phase comes from the frontage itself, which keeps the sequence stable
        // across rebuilds and stops the whole village starting on the same family.
        var designOf = new Dictionary<string, FenceDesign>(StringComparer.Ordinal);
        foreach (var group in lots.Where(l => l.Kind != "keep")
                     .GroupBy(l => Mathf.RoundToInt(l.Yaw / 15f)))
        {
            var ordered = group.OrderBy(l =>
            {
                var front = new Vector2(Mathf.Sin(Mathf.DegToRad(l.Yaw)), Mathf.Cos(Mathf.DegToRad(l.Yaw)));
                return l.Centre.Dot(new Vector2(front.Y, -front.X));
            }).ToArray();
            var phase = ordered.Length == 0 ? 0 : (int)(TimberHomeStyle.StableHash(ordered[0].Id) % (uint)StreetDesigns.Length);
            for (var i = 0; i < ordered.Length; i++) designOf[ordered[i].Id] = StreetDesigns[(i + phase) % StreetDesigns.Length];
        }
        CheckFenceDesignContract();
        var pickets = new Dictionary<string, List<Transform3D>>();
        var builtRunIds = new HashSet<string>(StringComparer.Ordinal);
        var builtRunIdsByLot = new Dictionary<(string SourcePath, string LotId), HashSet<string>>();
        int runs = 0, gates = 0, wickets = 0, openings = 0;
        foreach (var front in new[] { true, false })
        foreach (var lot in lots.Where(lot => lot.Kind != "keep"))
        {
            currentLot = lot.Id; currentKind = lot.Kind;
            var corners = lot.Corners;
            var edges = front
                ? new[] { (corners[0], corners[1], "front", "front") }
                : new[] { (corners[3], corners[2], "back", "back"),
                          (corners[3], corners[0], "side", "side-minus"),
                          (corners[2], corners[1], "side", "side-plus") };
            var design = designOf.TryGetValue(lot.Id, out var assigned) ? assigned : StreetDesigns[0];
            // VIS-019: colour came from the same hash as the design, so the design
            // predicted the paint; draw it from independent bits.
            var colour = streetColours[(int)((TimberHomeStyle.StableHash(lot.Id) >> 8) % (uint)streetColours.Length)];
            // About 45% of the closed picket/board street fences are painted; woven and
            // rail-with-upright families keep the weathered wash. Separate hash strings
            // keep the paint decision per lot and independent of the design and weathered colour.
            if (!design.Woven && !design.RailWithUprights && TimberHomeStyle.StableHash(lot.Id + ":painted") % 100 < 45)
                colour = paintedStreetColours[(int)((TimberHomeStyle.StableHash(lot.Id + ":painted-colour") >> 8) % (uint)paintedStreetColours.Length)];
            foreach (var (a, b, kind, edgeRole) in edges)
            {
                var length = a.DistanceTo(b);
                var dir = (b - a) / length;
                var sides = new List<(Vector2 Start, Vector2 End)>(2);
                if (front && FrontGateDistance(lot) is { } opening)
                {
                    var gate = a + dir * opening;
                    // Work in the actual street line, including skewed frontages.
                    var inward = new Vector2(dir.Y, -dir.X);
                    var half = length > 5f ? CartGatePostOffset : WicketPostOffset;
                    var left = gate - dir * half;
                    var right = gate + dir * half;
                    jointPosts.Add(left);
                    jointPosts.Add(right);
                    sides.Add((a, left));
                    sides.Add((right, b));
                    openings++;
                    if (length > 5f)
                    {
                        BuildTimberStreetGate(root, body, gate, dir, inward, colour, design, pickets, lot.Id);
                        gates++;
                    }
                    else
                    {
                        BuildYardWicket(root, body, gate, dir, inward, design, colour, pickets, lot.Id);
                        wickets++;
                    }
                }
                else if (kind == "back" && GardenExit(lot, a, b, out var exit))
                {
                    var left = exit - dir * WicketPostOffset;
                    var right = exit + dir * WicketPostOffset;
                    jointPosts.Add(left);
                    jointPosts.Add(right);
                    sides.Add((a, left));
                    sides.Add((right, b));
                    BuildYardWicket(root, body, exit, -dir, new(-dir.Y, dir.X), design, colour,
                        pickets, lot.Id, garden: true);
                    wickets++;
                    openings++;
                }
                else sides.Add((a, b));

                foreach (var side in sides)
                foreach (var (start, end) in Spans(side.Start, side.End))
                {
                    if (claimed.Contains((end, start)) || !claimed.Add((start, end)))
                    {
                        sharedLengths++;
                        continue;
                    }
                    foreach (var (runStart, runEnd) in ClearSpans(start, end))
                    {
                        // A clipped orphan shorter than a bay reads as loose debris.
                        // Keep short returns that actually join two known uprights.
                        if (runStart.DistanceTo(runEnd) < (start == runStart && end == runEnd ? .30f : 1.15f))
                            continue;
                        var mid = (runStart + runEnd) * .5f;
                        var (rd, rh) = AgentBAct1HeightField.RoadInfo(mid.X, mid.Y);
                        var runId = System.FormattableString.Invariant(
                            $"{lot.SourcePath}|{lot.Id}|{edgeRole}|{runStart.X:R},{runStart.Y:R}|{runEnd.X:R},{runEnd.Y:R}");
                        if (!builtRunIds.Add(runId))
                            throw new InvalidDataException($"Duplicate generated fence run ID '{runId}'.");
                        var lotRunIds = builtRunIdsByLot.GetValueOrDefault((lot.SourcePath, lot.Id));
                        if (lotRunIds is null)
                            builtRunIdsByLot[(lot.SourcePath, lot.Id)] = lotRunIds = new HashSet<string>(StringComparer.Ordinal);
                        lotRunIds.Add(runId);
                        var alignedPosts = lot.FenceAlignment.TryGetValue(runId, out var posts) ? posts : Array.Empty<int>();
                        var firstPost = jointPosts.Add(runStart);
                        var lastPost = jointPosts.Add(runEnd);
                        if (!firstPost) sharedPosts++;
                        if (!lastPost) sharedPosts++;
                        BuildFenceRun(body, runStart, runEnd, firstPost, lastPost, front || rd - rh < 3.2,
                            colour, pickets, design, TimberHomeStyle.StableHash(runId), lot.SourcePath,
                            lot.Id, edgeRole, runId, alignedPosts);
                        runs++;
                    }
                }
            }
        }
        foreach (var lot in lots)
            foreach (var runId in lot.FenceAlignment.Keys)
                if (!builtRunIds.Contains(runId)
                    || !builtRunIdsByLot.TryGetValue((lot.SourcePath, lot.Id), out var lotRunIds)
                    || !lotRunIds.Contains(runId))
                    throw new InvalidDataException($"fenceAlignment refers to unknown run '{runId}' in {lot.SourcePath} lot {lot.Id}.");
        // Share the material, not one map-wide culling bound. Reserve at most
        // 32 additional surfaces across the entire village, weighted by cost.
        var totalPieces = pickets.Values.Sum(items => items.Count);
        var batchCount = 0;
        var materialCount = 0;
        void Publish(string name, Material material, List<FenceTimber> pieces)
        {
            var extra = 32 * pieces.Count / Math.Max(1, totalPieces);
            batchCount += PublishFenceBatches(root, name, material, pieces, extra);
            materialCount++;
        }
        foreach (var (key, transforms) in pickets.Where(part => !part.Key.StartsWith(PaintedPalisadnikBatchPrefix, StringComparison.Ordinal)))
        {
            var parts = key[4..].Split('|');
            Publish("FenceParts_" + parts[0] + "_" + parts[1], PainterlyMaterialLibrary.ForColor(parts[0], parts[1]),
                transforms.ConvertAll(t => new FenceTimber(t, null, Colors.White)));
        }
        var palisadnikParts = pickets.Where(part => part.Key.StartsWith(PaintedPalisadnikBatchPrefix, StringComparison.Ordinal)).ToArray();
        if (palisadnikParts.Length > 0)
        {
            var material = ResourceLoader.Load<ShaderMaterial>(PaintedPalisadnikMaterialPath)
                ?? throw new InvalidDataException("The painted-palisadnik atlas material is missing.");
            var painted = new List<FenceTimber>();
            foreach (var (key, transforms) in palisadnikParts)
            {
                var fields = key[PaintedPalisadnikBatchPrefix.Length..].Split('|');
                var member = fields[0];
                if (!material.HasMeta(member))
                    throw new InvalidDataException($"The painted-palisadnik atlas has no UV mapping for '{member}'.");
                var uv = material.GetMeta(member).AsVector2Array();
                if (uv.Length != 24)
                    throw new InvalidDataException($"The painted-palisadnik member '{member}' must map six box faces.");
                // Only the green source role carries a lot colour. Pale cap and
                // post-cap keys have no suffix and retain their paid atlas pigment.
                var pigment = Colors.White;
                if (fields.Length == 2)
                {
                    var target = Color.FromHtml(fields[1]).SrgbToLinear();
                    pigment = new Color(target.R / PaintedPalisadnikSourcePigment.R,
                        target.G / PaintedPalisadnikSourcePigment.G, target.B / PaintedPalisadnikSourcePigment.B);
                }
                foreach (var transform in transforms) painted.Add(new FenceTimber(transform, uv, pigment));
            }
            Publish("FenceParts_PaintedPalisadnikPbr", material, painted);
        }
        GD.Print($"act1-fence-render: pieces={totalPieces} materials={materialCount} batches={batchCount}");
        if (!studioPreview)
        {
            MountTimberGateAddressPlates(root);
            // The deck seating and the yard biography run here because this is the first
            // structural pass after the tool barn was built (and before the kit blockers
            // are baked), so both see their final world poses.
            SeatYardPropsOnSupportDecks(core);
            ComposeEastHoldingWorkYard(core);
        }
        root.SetMeta("entranceOpenings", openings);
        root.SetMeta("entranceBuilt", gates + wickets);
        root.SetMeta("entranceUnbuiltHoles", Mathf.Max(0, openings - gates - wickets));
        GD.Print($"act1-yard-fences: lots={lots.Count} runs={runs} gates={gates} wickets={wickets} "
            + $"openings={openings} holes={Mathf.Max(0, openings - gates - wickets)} retired={retired} "
            + $"designs={StreetDesigns.Length} sharedEdges={sharedLengths} reusedPosts={sharedPosts}");
    }

    public void RefreshYardFencesForStudio(IReadOnlyDictionary<string, string> sourceTexts)
    {
        ArgumentNullException.ThrowIfNull(sourceTexts);
        var requiredSources = new[] { AgentBAct1Layout.OpenPartPlotPath, AgentBAct1HeightField.FarBankPlotPath };
        if (sourceTexts.Count != requiredSources.Length)
            throw new InvalidDataException("Studio fence preview requires exactly the two built plot sources.");
        foreach (var path in requiredSources)
            if (!sourceTexts.Keys.Any(key => string.Equals(key, path, StringComparison.Ordinal)))
                throw new InvalidDataException($"Studio fence preview requires the exact source key '{path}'.");

        var baseline = _builtYardLots
            ?? throw new InvalidOperationException("The live yard fences have no captured source baseline.");
        var lots = YardLots(sourceTexts);
        if (lots.Count != baseline.Length)
            throw new InvalidDataException("Studio fence preview cannot change the number or order of built lots.");
        for (var i = 0; i < baseline.Length; i++)
            if (!SameFenceLotStructure(baseline[i], lots[i]))
                throw new InvalidDataException($"Studio fence preview cannot change lot geometry or identity at index {i}.");

        var core = GetNode<Node3D>("Act1CoreWorldGreybox");
        var oldRoot = core.GetNodeOrNull<Node3D>("YardFences")
            ?? throw new InvalidOperationException("The live YardFences root is missing; preview was not applied.");
        var oldRootIndex = oldRoot.GetIndex();
        if (SameFenceAlignments(baseline, lots)) return;

        var previousRuns = FenceRunBayCounts(oldRoot);
        var previousBays = FenceBayShapes(oldRoot);
        var previousAnchors = FenceGateAnchors(oldRoot);
        var acceptedLots = lots.ToArray();
        Node3D[] replacementsToFree = [];
        var candidate = new Node3D
        {
            Name = "YardFences_StudioCandidate", Transform = oldRoot.Transform, Visible = false
        };
        try
        {
            RebuildYardFences(lots, candidate, studioPreview: true);
            var candidateRuns = FenceRunBayCounts(candidate);
            if (previousRuns.Count != candidateRuns.Count
                || previousRuns.Any(pair => !candidateRuns.TryGetValue(pair.Key, out var count) || count != pair.Value))
                throw new InvalidDataException("Studio fence preview changed generated run boundaries or bay counts.");
            var candidateBays = FenceBayShapes(candidate);
            if (previousBays.Count != candidateBays.Count
                || previousBays.Any(pair => !candidateBays.TryGetValue(pair.Key, out var next)
                    || !SameFenceBaySupport(pair.Value, next)))
                throw new InvalidDataException("Studio fence preview changed a generated bay's collision or terrain support; reload the world first.");

            var candidateAnchors = FenceGateAnchors(candidate);
            if (previousAnchors.Count != candidateAnchors.Count
                || previousAnchors.Any(pair => !candidateAnchors.TryGetValue(pair.Key, out var replacement)
                    || pair.Value.Name != replacement.Name || pair.Value.Transform != replacement.Transform))
                throw new InvalidDataException("Studio fence preview changed a gate or wicket address, variant, name, or transform.");

            var anchorPairs = oldRoot.GetChildren().OfType<Node3D>()
                .Where(IsFenceGateAnchor)
                .Select(anchor => (Old: anchor, Replacement: candidateAnchors[FenceGateAnchorKey(anchor)]))
                .ToArray();
            var backings = new List<Node>();
            foreach (var sign in _addressSigns.Where(sign => GodotObject.IsInstanceValid(sign) && sign.HasMeta("addressSignSupport")))
            {
                var backingPath = sign.GetMeta("addressSignSupport").AsString();
                var backing = sign.GetNodeOrNull<Node3D>(backingPath);
                if (backing is null || backing.GetParent() != oldRoot)
                    throw new InvalidDataException($"Address plate {sign.AddressId} has no live fence support to preserve.");
                if (!backings.Contains(backing)) backings.Add(backing);
            }
            if (candidate.GetChildCount() + backings.Count != oldRoot.GetChildCount())
                throw new InvalidDataException("Studio fence preview found unrecognized live YardFences children and refused to discard them.");
            var originalIndices = anchorPairs.Select(pair => (Node: (Node)pair.Old, Index: pair.Old.GetIndex()))
                .Concat(backings.Select(backing => (Node: backing, Index: backing.GetIndex())))
                .ToArray();
            if (backings.Any(backing => candidate.GetChildren().Any(child => child.Name == backing.Name)))
                throw new InvalidDataException("Studio fence preview cannot preserve the existing address-plate supports safely.");
            replacementsToFree = anchorPairs.Select(pair => pair.Replacement).ToArray();

            try
            {
                core.RemoveChild(oldRoot);
                candidate.Name = "YardFences";
                foreach (var (oldAnchor, replacement) in anchorPairs)
                {
                    candidate.RemoveChild(replacement);
                    oldRoot.RemoveChild(oldAnchor);
                    candidate.AddChild(oldAnchor);
                }
                foreach (var backing in backings)
                {
                    oldRoot.RemoveChild(backing);
                    candidate.AddChild(backing);
                }
                foreach (var (node, index) in originalIndices.OrderBy(pair => pair.Index))
                    candidate.MoveChild(node, Math.Clamp(index, 0, candidate.GetChildCount() - 1));

                candidate.Visible = oldRoot.Visible;
                core.MoveChild(candidate, Math.Clamp(oldRootIndex, 0, core.GetChildCount() - 1));
            }
            catch
            {
                foreach (var (oldAnchor, replacement) in anchorPairs)
                {
                    if (oldAnchor.GetParent() == candidate) candidate.RemoveChild(oldAnchor);
                    if (oldAnchor.GetParent() is null) oldRoot.AddChild(oldAnchor);
                    if (replacement.GetParent() is null) candidate.AddChild(replacement);
                }
                foreach (var backing in backings)
                {
                    if (backing.GetParent() == candidate) candidate.RemoveChild(backing);
                    if (backing.GetParent() is null) oldRoot.AddChild(backing);
                }
                foreach (var (node, index) in originalIndices.OrderBy(pair => pair.Index))
                    if (node.GetParent() == oldRoot)
                        oldRoot.MoveChild(node, Math.Clamp(index, 0, oldRoot.GetChildCount() - 1));
                if (candidate.GetParent() == core) core.RemoveChild(candidate);
                candidate.Name = "YardFences_StudioCandidate";
                if (oldRoot.GetParent() is null) core.AddChild(oldRoot);
                if (oldRoot.GetParent() == core)
                    core.MoveChild(oldRoot, Math.Clamp(oldRootIndex, 0, core.GetChildCount() - 1));
                throw;
            }
            _builtYardLots = acceptedLots;
        }
        catch
        {
            if (GodotObject.IsInstanceValid(candidate))
            {
                candidate.GetParent()?.RemoveChild(candidate);
                candidate.Free();
            }
            throw;
        }

        oldRoot.Free();
        foreach (var replacement in replacementsToFree) replacement.Free();
    }

    private static bool SameFenceLotStructure(YardLot first, YardLot second)
        => first.Id == second.Id && first.Kind == second.Kind && first.Centre == second.Centre
           && first.Yaw == second.Yaw && first.Size == second.Size && first.SourcePath == second.SourcePath
           && first.GatePoint == second.GatePoint && first.Corners.SequenceEqual(second.Corners);

    private static bool SameFenceAlignments(IReadOnlyList<YardLot> first, IReadOnlyList<YardLot> second)
    {
        for (var i = 0; i < first.Count; i++)
        {
            var left = first[i].FenceAlignment;
            var right = second[i].FenceAlignment;
            if (left.Count != right.Count) return false;
            foreach (var pair in left)
                if (!right.TryGetValue(pair.Key, out var indices) || !pair.Value.SequenceEqual(indices)) return false;
        }
        return true;
    }

    private static Dictionary<string, int> FenceRunBayCounts(Node3D root)
    {
        var body = root.GetNodeOrNull<StaticBody3D>("YardFenceBody")
            ?? throw new InvalidDataException("Generated yard fence body is missing.");
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var shape in body.GetChildren().OfType<CollisionShape3D>().Where(child => child.HasMeta("runId")))
        {
            var runId = shape.GetMeta("runId").AsString();
            var bayCount = shape.GetMeta("bayCount").AsInt32();
            if (result.TryGetValue(runId, out var existing) && existing != bayCount)
                throw new InvalidDataException($"Generated fence run '{runId}' has inconsistent bay counts.");
            result[runId] = bayCount;
        }
        return result;
    }

    private static Dictionary<string, CollisionShape3D> FenceBayShapes(Node3D root)
    {
        var body = root.GetNodeOrNull<StaticBody3D>("YardFenceBody")
            ?? throw new InvalidDataException("Generated yard fence body is missing.");
        var result = new Dictionary<string, CollisionShape3D>(StringComparer.Ordinal);
        foreach (var shape in body.GetChildren().OfType<CollisionShape3D>().Where(child => child.HasMeta("runId")))
        {
            var bayId = shape.GetMeta("bayId").AsString();
            if (!result.TryAdd(bayId, shape))
                throw new InvalidDataException($"Generated fence bay ID '{bayId}' is duplicated.");
        }
        return result;
    }

    private static bool SameFenceBaySupport(CollisionShape3D first, CollisionShape3D second)
        => first.Transform == second.Transform
           && first.Shape is BoxShape3D firstBox && second.Shape is BoxShape3D secondBox && firstBox.Size == secondBox.Size
           && first.GetMeta("footStart").AsVector3() == second.GetMeta("footStart").AsVector3()
           && first.GetMeta("footEnd").AsVector3() == second.GetMeta("footEnd").AsVector3()
           && first.GetMeta("groundStartY").AsSingle() == second.GetMeta("groundStartY").AsSingle()
           && first.GetMeta("groundEndY").AsSingle() == second.GetMeta("groundEndY").AsSingle();

    private static bool IsFenceGateAnchor(Node node)
        => node.HasMeta("addressId") || node.HasMeta("gateVariant") || node.HasMeta("wicketVariant");

    private static Dictionary<(string Address, string Type, string Variant), Node3D> FenceGateAnchors(Node3D root)
    {
        var result = new Dictionary<(string Address, string Type, string Variant), Node3D>();
        foreach (var node in root.GetChildren().Where(IsFenceGateAnchor))
        {
            if (node is not Node3D anchor || (!anchor.HasMeta("addressId") && !anchor.HasMeta("gardenOf"))
                || anchor.HasMeta("gateVariant") == anchor.HasMeta("wicketVariant"))
                throw new InvalidDataException("Generated fence entrance is missing a unique address and gate/wicket type.");
            if (!result.TryAdd(FenceGateAnchorKey(anchor), anchor))
                throw new InvalidDataException("Generated fence entrances contain a duplicate address/type/variant.");
        }
        return result;
    }

    private static (string Address, string Type, string Variant) FenceGateAnchorKey(Node3D anchor)
        => anchor.HasMeta("gateVariant")
            ? (anchor.GetMeta("addressId").AsString(), "gate", anchor.GetMeta("gateVariant").AsString())
            : (anchor.GetMeta(anchor.HasMeta("gardenOf") ? "gardenOf" : "addressId").AsString(),
                anchor.HasMeta("gardenOf") ? "garden" : "wicket", anchor.GetMeta("wicketVariant").AsString());

    /// <summary>VIS-088: the card's numbers are a contract, not a suggestion. A drift
    /// outside it fails loudly in the run log instead of quietly becoming slop.</summary>
    internal static void CheckFenceDesignContract()
    {
        foreach (var design in StreetDesigns.Append(YardBoundaryDesign))
        {
            if (design.BoardThickness is < .020f or > .040f)
                GD.PushError($"VIS-088: fence family {design.Id} has board thickness {design.BoardThickness * 1000f:F0} mm, "
                    + "outside the authored 20–40 mm range");
            if (design.LeanDegrees > 4f || design.SettledLeanDegrees > 8f)
                GD.PushError($"VIS-088: fence family {design.Id} leans {design.LeanDegrees:F1}° "
                    + $"(settled {design.SettledLeanDegrees:F1}°); the contract allows 4° typical, 8° rare");
            var gap = design.BoardSpacing - design.BoardWidth;
            if (gap < .045f)
                GD.PushError($"VIS-088: fence family {design.Id} leaves only {gap * 1000f:F0} mm of daylight "
                    + "between boards; that reads as one solid sheet");
        }
    }

    /// <summary>Lowest terrain under a post footprint (centre and four corners) — the visible support.</summary>
    private static float SupportBase(Vector2 centre, Basis basis, float halfX, float halfZ)
    {
        var lowest = AgentBAct1HeightField.CollisionGround(centre.X, centre.Y);
        foreach (var sx in new[] { -1f, 1f })
        foreach (var sz in new[] { -1f, 1f })
        {
            var corner = basis * new Vector3(sx * halfX, 0f, sz * halfZ);
            lowest = Mathf.Min(lowest, AgentBAct1HeightField.CollisionGround(centre.X + corner.X, centre.Y + corner.Z));
        }
        return lowest;
    }

    private static void FencePart(Dictionary<string, List<Transform3D>> parts, string material, Vector3 size, Transform3D at)
    {
        if (!parts.TryGetValue("box:" + material, out var list)) parts["box:" + material] = list = [];
        list.Add(at * new Transform3D(Basis.Identity.Scaled(size), Vector3.Zero));
    }

    private const string PaintedPalisadnikPartPrefix = "painted-palisadnik:";
    private const string PaintedPalisadnikBatchPrefix = "box:" + PaintedPalisadnikPartPrefix;
    private const string PaintedPalisadnikMaterialPath = "res://assets/materials/act1/painted_palisadnik_pbr_v1/painted_palisadnik.tres";
    private static readonly Color PaintedPalisadnikSourcePigment = Color.FromHtml("7f9a74").SrgbToLinear();

    private readonly record struct FenceTimber(Transform3D Pose, Vector2[]? Atlas, Color Pigment);

    private static int PublishFenceBatches(Node3D root, string name, Material material,
        List<FenceTimber> pieces, int extra)
    {
        // One stable child per material keeps the Studio replacement contract
        // independent of splits. Rendering and shadow passes cull each leaf.
        var group = new Node3D { Name = name };
        root.AddChild(group);
        var painted = pieces[0].Atlas is not null;
        var batches = 0;
        void Emit(int first, int count, int budget)
        {
            if (budget > 1 && count >= 800)
            {
                var min = pieces[first].Pose.Origin;
                var max = min;
                for (var i = first + 1; i < first + count; i++)
                {
                    var point = pieces[i].Pose.Origin;
                    min = min.Min(point);
                    max = max.Max(point);
                }
                var extent = max - min;
                if (Mathf.Max(extent.X, extent.Z) > 56f)
                {
                    // Split along the widest axis at the median. Dense streets
                    // cost more than empty fields even at the same map scale.
                    var axis = extent.X > extent.Z ? 0 : 2;
                    pieces.Sort(first, count, Comparer<FenceTimber>.Create((a, b) =>
                        a.Pose.Origin[axis].CompareTo(b.Pose.Origin[axis])));
                    var left = count / 2;
                    Emit(first, left, budget / 2);
                    Emit(first + left, count - left, budget - budget / 2);
                    return;
                }
            }
            using var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            // RGBFloat preserves the original lot tint ratios above one.
            if (painted) tool.SetCustomFormat(0, SurfaceTool.CustomFormat.RgbFloat);
            // Each leaf owns an independent vertex buffer, including median splits.
            var nextVertex = 0;
            for (var i = first; i < first + count; i++)
                nextVertex = AppendFenceBox(tool, pieces[i], nextVertex);
            if (painted) tool.GenerateTangents();
            group.AddChild(new MeshInstance3D
            {
                Name = "FenceSection" + batches++, Mesh = tool.Commit(), MaterialOverride = material
            });
        }
        Emit(0, pieces.Count, 1 + extra);
        return batches;
    }

    // Both finishes share AppendMetricBox's winding. Compute each normal
    // once per face, and keep the atlas islands independent of metric UVs.
    private static readonly (Vector3 Normal, Vector3 U, Vector3 V)[] FenceBoxFaces = {
        (Vector3.Right, Vector3.Back, Vector3.Up), (Vector3.Left, Vector3.Forward, Vector3.Up),
        (Vector3.Up, Vector3.Right, Vector3.Back), (Vector3.Down, Vector3.Right, Vector3.Forward),
        (Vector3.Back, Vector3.Left, Vector3.Up), (Vector3.Forward, Vector3.Right, Vector3.Up)
    };

    private static int AppendFenceBox(SurfaceTool tool, FenceTimber piece, int firstVertex)
    {
        var transform = piece.Pose;
        var normalMatrix = transform.Basis.Inverse().Transposed();
        var uv = piece.Atlas;
        if (uv is not null) tool.SetCustom(0, piece.Pigment);
        var face = 0;
        foreach (var (normal, u, v) in FenceBoxFaces)
        {
            tool.SetNormal((normalMatrix * normal).Normalized());
            var width = uv is null ? (transform.Basis * u).Length() : 0f;
            var height = uv is null ? (transform.Basis * v).Length() : 0f;
            void Vertex(float x, float y, int corner)
            {
                tool.SetUV(uv is null ? new Vector2(x * width, y * height) : uv[face * 4 + corner]);
                tool.AddVertex(transform * (normal * .5f + u * x + v * y));
            }
            Vertex(-.5f, -.5f, 0); Vertex(.5f, -.5f, 1); Vertex(.5f, .5f, 2);
            Vertex(-.5f, .5f, 3);
            tool.AddIndex(firstVertex);
            tool.AddIndex(firstVertex + 1);
            tool.AddIndex(firstVertex + 2);
            tool.AddIndex(firstVertex);
            tool.AddIndex(firstVertex + 2);
            tool.AddIndex(firstVertex + 3);
            firstVertex += 4;
            face++;
        }
        return firstVertex;
    }

    /// <summary>A point on a leaning post at height <paramref name="y"/> above its
    /// own foot. Rails and boards hang from these, so a settled post moves the whole
    /// bay with it instead of leaving the timber floating next to an empty post.</summary>
    private static Vector3 PostPointAt(Vector3 foot, Vector3 along, float leanRadians, float y)
        => foot + Vector3.Up * y + along * (y * Mathf.Tan(leanRadians));

    /// <summary>A basis whose local Z follows a real 3D member direction: yaw around
    /// up first, then the pitch that follows the slope of the two bearing points.</summary>
    private static Basis BeamBasis(Vector3 from, Vector3 to)
    {
        var delta = to - from;
        var horizontal = new Vector2(delta.X, delta.Z).Length();
        return new Basis(Vector3.Up, Mathf.Atan2(delta.X, delta.Z))
             * new Basis(Vector3.Right, -Mathf.Atan2(delta.Y, horizontal));
    }

    // Five real carpentry constructions, with daylight between boards on every
    // boundary. No solid sheet pretending to be wood; the metric UV follows each
    // individual piece.
    private static void BuildFenceRun(StaticBody3D body, Vector2 a, Vector2 b, bool firstPost, bool lastPost,
        bool street, string colour,
        Dictionary<string, List<Transform3D>> parts, FenceDesign authored, uint seed, string sourcePath, string lotId,
        string edgeRole, string runId, int[] alignedPosts)
    {
        // VIS-019: a yard boundary is a working fence, not a copy of the owner's
        // street palisadnik: plain weathered boards with uneven crowns and one bay
        // that was repaired with fresher timber and a patch rail.
        var design = street ? authored : YardBoundaryDesign;
        var length = a.DistanceTo(b);
        var dir = (b - a) / length;
        var along = new Vector3(dir.X, 0f, dir.Y);
        var basis = new Basis(Vector3.Up, Mathf.Atan2(dir.X, dir.Y));
        var bays = Mathf.Max(1, Mathf.CeilToInt(length / design.BayLength));
        var bay = length / bays;
        var aligned = alignedPosts.ToHashSet();
        if (aligned.Any(index => index <= 0 || index >= bays))
            throw new InvalidDataException($"fenceAlignment run '{runId}' contains a post outside the interior range 1..{bays - 1}.");
        var repairBay = design.RepairBay && bays >= 2 ? (int)(seed % (uint)bays) : -1;
        // One settled post per run, and only where the biography says the fence was
        // repaired and had time to settle. Never a random tilt on every board.
        var settled = design.RepairBay && bays >= 3 ? 1 + (int)((seed >> 3) % (uint)(bays - 1)) : -1;
        // The street colour is an authored wash over the family's own timber: a
        // painted palisadnik takes the painted trim surface, a wattle or a rail fence
        // stays weathered board and only borrows a little of that colour. A yard
        // boundary is never painted: it is the working fence behind the street face.
        var paint = (street ? colour : "9b886b") + "|" + design.Surface;
        var palisadnik = design.Id == "painted-palisadnik";

        var foot = new Vector3[bays + 1];
        var lean = new float[bays + 1];
        var groundY = new float[bays + 1];
        for (var i = 0; i <= bays; i++)
        {
            var p = a + dir * (i * bay);
            groundY[i] = AgentBAct1HeightField.CollisionGround(p.X, p.Y);
            // VIS-009: the foot follows the lowest corner of the post's own footprint
            // (sunk 1.5 cm) instead of a fixed 5 cm below its centre sample, so a
            // post on a cross-slope neither floats at one corner nor sinks deep.
            foot[i] = new Vector3(p.X, SupportBase(p, basis, design.PostSection * .5f, design.PostSection * .5f) - .015f, p.Y);
            // The rails terminate on the common post centreline. End posts
            // stay plumb even where the interior bays have settled.
            var terminal = i == 0 || i == bays;
            lean[i] = terminal || aligned.Contains(i) ? 0f :
                Mathf.DegToRad(i == settled ? design.SettledLeanDegrees : design.LeanDegrees);
            if ((i == 0 && !firstPost) || (i == bays && !lastPost)) continue;
            // The post: real section, real height, leaning from its own foot. Its
            // length along the tilted axis is the vertical rise over cos(lean), so
            // the crown lands exactly where the rails are hung.
            var rise = groundY[i] + (terminal ? YardBoundaryDesign.Height : design.Height) + .11f - foot[i].Y;
            var centre = PostPointAt(foot[i], along, lean[i], rise * .5f);
            FencePart(parts, palisadnik ? PaintedPalisadnikPartPrefix + $"Palisadnik_Post_{i % 2}|{colour}" : paint,
                new(design.PostSection, rise / Mathf.Cos(lean[i]), design.PostSection),
                new(basis * new Basis(Vector3.Right, lean[i]), centre));
            FencePart(parts, palisadnik ? PaintedPalisadnikPartPrefix + $"Palisadnik_PostCap_{i % 2}" : "e6dfc6|wood_painted_trim",
                new(design.PostSection + .04f, .045f, design.PostSection + .04f),
                new(basis, PostPointAt(foot[i], along, lean[i], rise + .0225f)));
        }

        // Bearing courses above this bay's own ground: the two load-bearing rails
        // plus whatever the family adds (a woven set, a third rail). No continuous
        // horizontal member crosses the readable middle band of the fence: the
        // daylight there is what makes the run read as separate timber.
        var courses = new List<float>();
        foreach (var y in new[] { design.LowerRailHeight, design.Height - design.UpperRailDrop }
                     .Concat(design.ExtraRailHeights))
            if (!courses.Any(existing => Mathf.Abs(existing - y) < .01f)) courses.Add(y);
        for (var i = 0; i < bays; i++)
        {
            var p0 = a + dir * (i * bay); var p1 = a + dir * ((i + 1) * bay);
            var mid = (p0 + p1) * .5f;
            var gm = (groundY[i] + groundY[i + 1]) * .5f;
            foreach (var (y, courseIndex) in courses.Select((height, index) => (height, index)))
            {
                var from = PostPointAt(foot[i], along, lean[i], y);
                var to = PostPointAt(foot[i + 1], along, lean[i + 1], y);
                // Wattle has no separate rails: every course is a woven withy that
                // passes in front of one upright and behind the next.
                FencePart(parts, palisadnik ? PaintedPalisadnikPartPrefix + $"Palisadnik_BearingRail_{courseIndex}|{colour}" : paint,
                    new(design.RailThickness, design.RailDepth, from.DistanceTo(to)),
                    new(BeamBasis(from, to), (from + to) * .5f));
            }

            // The boards, stakes or uprights of this bay.
            // Leave room for the post, including the near face of an entrance
            // jamb. Boards meet the rails on their face rather than passing
            // through them, and continue below the bottom rail.
            var clearBay = bay - .17f;
            var count = Mathf.Max(1, Mathf.FloorToInt(clearBay / design.BoardSpacing));
            for (var k = 0; k < count; k++)
            {
                var t = (.085f + (k + .5f) * clearBay / count) / bay;
                var q = p0.Lerp(p1, t);
                var ground = Mathf.Lerp(groundY[i], groundY[i + 1], t);
                var crownBase = ground + design.Height;
                var bottom = ground + (street ? .105f : .07f);
                var top = design switch
                {
                    // Scalloped palisadnik: one smooth low-high-low wave across the bay.
                    { ScallopedTops: true } => crownBase - .16f * Mathf.Sin(t * Mathf.Pi),
                    // Repaired run: replaced boards stand to the rail, the surviving
                    // old ones were cut shorter by hand — three deterministic lengths.
                    { MixedBoards: true } => crownBase - (k % 2 == 0 ? 0f : .10f)
                                             - ((k * 7 + (int)(seed % 5)) % 3) * .02f,
                    // Woven stakes are cut level and stay under the top withy.
                    { Woven: true } => crownBase - .04f,
                    // A rail-and-stake bay carries its uprights between the two lower rails.
                    { RailWithUprights: true } => crownBase - .34f,
                    // Hand-cut boards: three deterministic lengths, never a smooth curve.
                    _ => crownBase - ((k * 7 + (int)(seed % 5)) % 3) * .025f
                };
                if (design.RailWithUprights) bottom = ground + design.LowerRailHeight - .06f;
                // Wattle uprights are driven into the ground, not hung on a rail.
                if (design.Woven) bottom = ground - .04f;
                var width = design.MixedBoards && k % 2 == 1 ? design.BoardWidth * .65f : design.BoardWidth;
                var repaired = i == repairBay && k >= count / 3 && k < count / 3 + 4;
                // The piece stays plumb: it is nailed to rails that follow the posts,
                // so only the two ends of a leaning bay move. A woven stake steps
                // across the fence line by half its own thickness, front and back.
                var across = (design.RailThickness + design.BoardThickness) * .5f - .002f;
                if (design.Woven && k % 2 != 0) across = -across;
                var offset = basis * new Vector3(across, 0f, 0f);
                FencePart(parts, palisadnik ? PaintedPalisadnikPartPrefix + $"Palisadnik_Picket_{k % 12:D2}|{colour}"
                        : repaired ? "b9ab8e|wood_fence" : paint,
                    new(design.BoardThickness, top - bottom, width),
                    new(basis, new(q.X + offset.X, (top + bottom) * .5f, q.Y + offset.Z)));
                if (design.PointedTops && !(design.MixedBoards && k % 2 == 1))
                    FencePart(parts, paint, new(.035f, .068f, .068f),
                        new(basis * new Basis(Vector3.Right, Mathf.Pi / 4),
                            new(q.X + offset.X, top, q.Y + offset.Z)));
            }
            if (design.CapRail)
            {
                var capFrom = PostPointAt(foot[i], along, lean[i], design.Height);
                var capTo = PostPointAt(foot[i + 1], along, lean[i + 1], design.Height);
                FencePart(parts, palisadnik ? PaintedPalisadnikPartPrefix + "Palisadnik_CapRail" : "e3d6b8|wood_painted_trim",
                    new(.055f, .06f, capFrom.DistanceTo(capTo)),
                    new(BeamBasis(capFrom, capTo), (capFrom + capTo) * .5f));
            }
            if (i == repairBay)
            {
                // The patch rail is nailed across the replaced boards on the yard side.
                var patchT = (count / 3 + 2f) / count;
                var seat = design.Height * .55f;
                var patchFrom = PostPointAt(foot[i], along, lean[i], seat);
                var patchTo = PostPointAt(foot[i + 1], along, lean[i + 1], seat);
                var centre = patchFrom.Lerp(patchTo, patchT);
                var side = basis * new Vector3(design.RailThickness * .5f + design.BoardThickness + .012f, 0f, 0f);
                FencePart(parts, "b9ab8e|wood_fence", new(.03f, .09f, .62f),
                    new(BeamBasis(patchFrom, patchTo), centre + side));
            }
            var contact = new CollisionShape3D {
                Name = $"FenceBay_{body.GetChildCount()}", Shape = new BoxShape3D { Size = new(.14f, design.Height, bay) },
                Transform = new Transform3D(basis, new(mid.X, gm + design.Height * .5f, mid.Y)) };
            contact.SetMeta("timberStyle", design.Style); contact.SetMeta("streetFence", street);
            contact.SetMeta("fenceFamily", design.Id); contact.SetMeta("boardThicknessM", design.BoardThickness);
            contact.SetMeta("bayLengthM", bay); contact.SetMeta("postLeanDegrees", lean[i]);
            contact.SetMeta("sourcePath", sourcePath); contact.SetMeta("lotId", lotId); contact.SetMeta("edgeRole", edgeRole);
            contact.SetMeta("runId", runId); contact.SetMeta("bayId", System.FormattableString.Invariant($"{runId}/bay-{i:D3}"));
            contact.SetMeta("bayIndex", i); contact.SetMeta("bayCount", bays);
            contact.SetMeta("alignedStartPost", aligned.Contains(i)); contact.SetMeta("alignedEndPost", aligned.Contains(i + 1));
            contact.SetMeta("footStart", foot[i]); contact.SetMeta("footEnd", foot[i + 1]);
            contact.SetMeta("groundStartY", groundY[i]); contact.SetMeta("groundEndY", groundY[i + 1]);
            contact.SetMeta("runStartXZ", a); contact.SetMeta("runEndXZ", b);
            body.AddChild(contact);
        }
    }

    // Keep the entire openwork transom above the existing cart header. Its
    // flanking posts and the two open leaves still own the passage collision.
    private static void TimberGateCrown(Dictionary<string,List<Transform3D>> parts,
        Basis basis, Vector3 at, string paint, string addressId)
    {
        var seed = TimberHomeStyle.StableHash(addressId);
        var rise = .32f + ((seed >> 13) % 6)*.052f;
        const float span = 1.89f;
        const string bone = "eadcc0|wood_painted_trim";
        var length = Mathf.Sqrt(span*span+rise*rise);
        var pitch = Mathf.Atan2(rise,span);
        void Cut(string finish, Vector3 size, float x, float y, float z, float rake = 0f)
        {
            FencePart(parts,finish,size,new(basis * new Basis(Vector3.Back,rake),at+basis*new Vector3(x,y,z)));
        }
        // Thin vertical staves follow the two rakes. Their alternating cut
        // shoulders and open bays are visible from either side of the road.
        var bays = 6 + (int)((seed >> 4)%4);
        var step = span/bays;
        var width = step * (.24f + ((seed >> 19)%3)*.07f);
        foreach (var side in new[] {-1f,1f})
        {
            var centre = side*span*.5f;
            Cut(paint,new(length+.034f,.096f,.28f),centre,rise*.5f,0,-side*pitch);
            Cut("4a4d4a|metal",new(length+.123f,.032f,.368f),centre,rise*.5f+.056f,0,-side*pitch);
            Cut(bone,new(length,.055f,.036f),centre,rise*.5f-.023f,.153f,-side*pitch);
            for (var i = 1; i < bays; i++)
            {
                var x = step*i;
                var h = rise*(1f-x/span)-.025f;
                if (h < .052f) break;
                Cut(i%2==0?bone:paint,new(width,h+.01f,.095f),side*x,h*.5f,0);
                if (h > .16f && i%2==1)
                {
                    var shoulder = Math.Min(.085f,step*.37f);
                    Cut(bone,new(shoulder,shoulder,.115f),side*x,h*.54f,0,Mathf.Pi*.25f);
                }
            }
            // The sawn border overlays the street face of the solid lintel.
            // No pendants extend below it, even over the wheel tracks.
            for (var i=0; i<bays; i++)
            {
                var x = (i+.5f)*step;
                Cut(bone,new(step*.43f,.064f,.028f),side*x,-.128f,.105f);
            }
        }
        Cut(paint,new(.123f,rise+.12f,.134f),0,(rise+.12f)*.5f,0);
        Cut(bone,new(.17f,.062f,.185f),0,rise+.145f,0);
    }

    private static void BuildTimberStreetGate(Node3D root, StaticBody3D body, Vector2 centre, Vector2 along,
        Vector2 inward, string colour, FenceDesign design, Dictionary<string, List<Transform3D>> parts, string addressId)
    {
        var right = new Vector3(along.X, 0, along.Y);
        var back = new Vector3(inward.X, 0, inward.Y);
        var basis = new Basis(right, Vector3.Up, -back);
        var ground = AgentBAct1HeightField.CollisionGround(centre.X, centre.Y);
        var at = new Vector3(centre.X, ground, centre.Y);
        // The gate belongs to the same authored fence family as its frontage:
        // weathered families keep weathered timber, while painted families keep
        // the lot's existing wash.
        var paint = colour + "|" + design.Surface;
        // The passage is measured from the two posts' own inner faces, not from the
        // distance between their centres: a cart gate has to clear a person plus the
        // authored 0.15 m (VIS-089), and here it clears a cart.
        const float postHalf = .085f;
        const float postSpacing = CartGatePostOffset;
        var clearWidth = (postSpacing - postHalf) * 2f;
        // A pair must actually span the opening when shut. Leave a small
        // centre gap. Keep field gates open above for vehicle clearance.
        var leafWidth = clearWidth * .5f - .012f;
        var framed = design.ScallopedTops || design.MixedBoards;
        var postTopHeight = framed ? 2.14f : 1.80f;
        var anchor = new Node3D { Name = "TimberGate_" + root.GetChildCount(), Position = at };
        anchor.SetMeta("clearWidth", clearWidth);
        anchor.SetMeta("inward", back);
        anchor.SetMeta("along", right);
        anchor.SetMeta("addressId", addressId);
        anchor.SetMeta("timberStyle", design.Style);
        anchor.SetMeta("fenceFamily", design.Id);
        anchor.SetMeta("gateVariant", "cart-double-leaf");
        anchor.SetMeta("minPassageM", clearWidth);
        anchor.SetMeta("pathTarget", at - back * .6f);
        anchor.AddToGroup("authored_routine_street_gate");
        root.AddChild(anchor);
        foreach (var sign in new[] { -1f, 1f })
        {
            var post = at + right * sign * postSpacing;
            // VIS-009: each gate post stands on its own ground. Both used the
            // centre sample, so on a slope one post hung 1.72 m away from it.
            var postBase = SupportBase(new Vector2(post.X, post.Z), basis, postHalf, postHalf) - .015f;
            var postTop = ground + postTopHeight;
            FencePart(parts, paint, new(.17f, postTop - postBase, .17f), new(basis, new(post.X, (postTop + postBase) * .5f, post.Z)));
            if (!framed)
                FencePart(parts, "eadcc0|wood_painted_trim", new(.23f, .055f, .23f), new(basis, post + Vector3.Up * (postTopHeight + .0275f)));
            body.AddChild(new CollisionShape3D { Name = $"GateJamb{body.GetChildCount()}",
                Shape = new BoxShape3D { Size = new(.17f, postTop - postBase, .17f) },
                Transform = new(basis, new(post.X, (postTop + postBase) * .5f, post.Z)) });
            // Leaves folded 90 degrees into the yard: the street access stays fully open.
            var hinge = post + back * postHalf;
            var leaf = hinge + back * (leafWidth * .5f);
            var leafBasis = new Basis(back, Vector3.Up, right);
            var railHeights = new[] { design.LowerRailHeight, 1.38f }
                .Concat(design.ExtraRailHeights).Where(y => y < 1.48f).Distinct().OrderBy(y => y).ToArray();
            foreach (var y in railHeights)
                FencePart(parts, paint, new(leafWidth, .09f, .065f), new(leafBasis, leaf + Vector3.Up*y));
            var boardCount = Mathf.Max(7, Mathf.FloorToInt(leafWidth / design.BoardSpacing));
            for (var k = 0; k < boardCount; k++)
            {
                var t = k / (float)(boardCount - 1);
                var boardWidth = design.MixedBoards && k % 2 == 1 ? design.BoardWidth * .65f : design.BoardWidth;
                var faceOffset = right * (-sign * (.031f + design.BoardThickness * .5f));
                FencePart(parts, paint, new(boardWidth, 1.48f, design.BoardThickness),
                    new(leafBasis, hinge + back * (.06f + t * (leafWidth - .12f)) + Vector3.Up * .82f + faceOffset));
            }
            if (design.CapRail)
                FencePart(parts, "eadcc0|wood_painted_trim", new(leafWidth, .06f, .12f),
                    new(leafBasis, leaf + Vector3.Up * 1.53f));
            var horizontal = leafWidth - .1f;
            var rise = 1.38f - design.LowerRailHeight;
            FencePart(parts, "6f5b45|wood_fence", new(Mathf.Sqrt(horizontal * horizontal + rise * rise), .085f, .05f),
                new(leafBasis * new Basis(Vector3.Back, Mathf.Atan2(rise, horizontal)),
                    leaf + Vector3.Up * (1.38f - rise * .5f) + right * (.056f * sign)));
            // Two iron hinge straps wrap the post and bite onto the leaf frame.
            foreach (var y in new[] { .46f, 1.44f })
            {
                FencePart(parts, "4a4d4a|metal", new(.34f, .07f, .02f),
                    new(leafBasis, hinge + Vector3.Up * y + back * .09f - right * (sign * .068f)));
                FencePart(parts, "4a4d4a|metal", new(.022f, .055f, .09f), new(basis, post + Vector3.Up * y + right * (-sign * .075f)));
            }
            FencePart(parts, "4a4d4a|metal", new(.045f, .19f, .045f), new(basis,
                hinge + back * (leafWidth - .06f) + Vector3.Up * 1.06f + right * (-sign * (.05f + design.BoardThickness))));
            body.AddChild(new CollisionShape3D { Name=$"OpenGateLeaf{body.GetChildCount()}",
                Shape=new BoxShape3D {Size=new(leafWidth,1.55f,.165f)}, Transform=new(leafBasis,leaf+Vector3.Up*.80f) });
        }
        if (framed)
        {
            FencePart(parts, paint, new(3.62f,.14f,.19f), new(basis, at + Vector3.Up * (postTopHeight + .07f)));
            FencePart(parts, "eadcc0|wood_painted_trim", new(3.74f,.065f,.25f),
                new(basis, at + Vector3.Up * (postTopHeight + .1725f)));
            TimberGateCrown(parts,basis,at+Vector3.Up*(postTopHeight+.205f),paint,addressId);
            anchor.SetMeta("carvedHeader",true);
        }
    }

    /// <summary>
    /// VIS-089: a wicket is a physical entrance, not a gap in the fence line. One
    /// leaf on two jamb posts, hinged at the near post, braced diagonally, with two
    /// iron straps, a latch pin on the closing jamb and a handle; the leaf stands
    /// open along the yard side so the passage reads and walks as an entrance. The
    /// clear width is measured from the jamb inner faces and is kept at least
    /// 0.15 m wider than the player capsule (0.35 m radius → 0.70 m, so 0.85 m).
    /// The leaf is a real node under a hinge, so the mechanism owner can swing it
    /// without touching the geometry.
    /// </summary>
    private static void BuildYardWicket(Node3D root, StaticBody3D body, Vector2 centre, Vector2 along,
        Vector2 inward, FenceDesign design, string colour, Dictionary<string, List<Transform3D>> parts, string addressId,
        bool garden = false)
    {
        var right = new Vector3(along.X, 0, along.Y);
        var back = new Vector3(inward.X, 0, inward.Y);
        var basis = new Basis(right, Vector3.Up, -back);
        var ground = AgentBAct1HeightField.CollisionGround(centre.X, centre.Y);
        var at = new Vector3(centre.X, ground, centre.Y);
        var paint = colour + "|" + design.Surface;
        const float jambHalf = .07f;
        const float jambSpacing = WicketPostOffset;
        var clearWidth = (jambSpacing - jambHalf) * 2f;
        if (clearWidth < .85f)
            GD.PushError($"VIS-089: wicket on {addressId} clears only {clearWidth:F2} m; the contract wants the "
                + "player capsule plus 0.15 m (0.85 m)");
        var jambTop = ground + 2.12f;
        var anchor = new Node3D { Name = "YardWicket_" + root.GetChildCount(), Position = at };
        anchor.SetMeta("presentationRole", "yard wicket: the lot's real entrance, hinged leaf with brace, straps, latch and handle");
        anchor.SetMeta("clearWidth", clearWidth);
        anchor.SetMeta("inward", back);
        anchor.SetMeta("along", right);
        // The street gate owns the address, routine route and lantern.
        anchor.SetMeta(garden ? "gardenOf" : "addressId", addressId);
        if (!garden) anchor.AddToGroup("authored_routine_street_gate");
        anchor.SetMeta("timberStyle", design.Style);
        anchor.SetMeta("fenceFamily", design.Id);
        anchor.SetMeta("wicketVariant", design.Woven ? "wattle-wicket" : design.RailWithUprights ? "rail-wicket"
            : design.MixedBoards ? "repaired-board-wicket" : design.ScallopedTops ? "palisadnik-wicket" : "board-wicket");
        anchor.SetMeta("minPassageM", clearWidth);
        // The snow path has to end here, not at the fence line (VIS-078/089).
        anchor.SetMeta("pathTarget", at - back * .35f);
        root.AddChild(anchor);

        foreach (var sign in new[] { -1f, 1f })
        {
            var jamb = at + right * sign * jambSpacing;
            var footY = SupportBase(new Vector2(jamb.X, jamb.Z), basis, jambHalf, jambHalf) - .015f;
            FencePart(parts, paint, new(jambHalf * 2f, jambTop - footY, jambHalf * 2f),
                new(basis, new(jamb.X, (jambTop + footY) * .5f, jamb.Z)));
            body.AddChild(new CollisionShape3D { Name = $"WicketJamb{body.GetChildCount()}",
                Shape = new BoxShape3D { Size = new(jambHalf * 2f, jambTop - footY, jambHalf * 2f) },
                Transform = new Transform3D(basis, new(jamb.X, (jambTop + footY) * .5f, jamb.Z)) });
        }
        // Lintel across the entrance and a worn sill under the feet: the opening
        // has a top and a floor, so it reads as a doorway rather than a hole.
        var lintel = new Vector3(at.X, jambTop + .07f, at.Z);
        FencePart(parts, paint, new(jambSpacing * 2f + .20f, .14f, .15f), new(basis, lintel));
        FencePart(parts, "8d8577|stone_foundation", new(clearWidth + .10f, .05f, .30f),
            new(basis, new(at.X, ground + .025f, at.Z)));

        // The hinged leaf. Authored in the hinge's own frame: local +X is the
        // direction the open leaf travels (into the yard), local Y is up, local Z is
        // its thickness and the hinge line itself is local X = 0. The hinge node
        // sits on the near jamb's inner face, so a rotation about its own Y is a
        // real swing: 0° open against the yard, -90° closed across the entrance.
        var hinge = new Node3D { Name = "WicketHinge" + root.GetChildCount() };
        hinge.Position = -right * (jambSpacing - jambHalf);
        hinge.Basis = new Basis(back, Vector3.Up, right);
        anchor.AddChild(hinge);
        var leafWidth = clearWidth - .02f;
        var leafHeight = design.Height + .04f;
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        void LeafBox(Vector3 size, Vector3 at2, Basis? rotated = null)
            => TimberHomeStyle.AppendMetricBox(tool, new Transform3D((rotated ?? Basis.Identity) * Basis.Identity.Scaled(size), at2));
        // Two bearing rails and the boards of this family's own construction.
        foreach (var y in new[] { .30f, leafHeight - .26f })
            LeafBox(new(leafWidth, .07f, design.RailThickness), new(leafWidth * .5f + .01f, y, 0f));
        var boards = Mathf.Max(1, Mathf.FloorToInt(leafWidth / design.BoardSpacing));
        for (var k = 0; k < boards; k++)
        {
            var x = .02f + (k + .5f) * (leafWidth - .04f) / boards;
            var width = design.MixedBoards && k % 2 == 1 ? design.BoardWidth * .65f : design.BoardWidth;
            var crown = leafHeight - ((k * 5 + design.Style) % 3) * .02f;
            LeafBox(new(width, crown - .10f, design.BoardThickness),
                new(x, .05f + (crown - .10f) * .5f, -(design.RailThickness + design.BoardThickness) * .5f));
        }
        // The diagonal brace is what keeps a narrow leaf from racking: it runs from
        // the hinge corner up to the far top rail, on the yard face of the boards.
        var rise = leafHeight - .56f;
        var braceLength = Mathf.Sqrt(leafWidth * leafWidth + rise * rise);
        LeafBox(new(braceLength, .075f, .028f),
            new(leafWidth * .5f + .01f, .30f + rise * .5f, design.RailThickness * .5f + .016f),
            new Basis(Vector3.Back, Mathf.Atan2(rise, leafWidth)));
        // Ironwork: two straps clamped over the hinge post, a latch plate on the
        // closing edge and a handle bar at a standing hand height.
        foreach (var y in new[] { .34f, leafHeight - .34f })
        {
            LeafBox(new(.30f, .06f, .018f), new(.15f, y, design.RailThickness * .5f + .02f));
            LeafBox(new(.055f, .055f, .19f), new(.022f, y, design.RailThickness * .5f + .10f));
        }
        LeafBox(new(.10f, .055f, .05f), new(leafWidth - .04f, leafHeight - .55f, design.RailThickness * .5f + .026f));
        LeafBox(new(.05f, .18f, .05f), new(leafWidth - .06f, 1.05f, -(design.BoardThickness * .5f + .045f)));
        var leaf = new MeshInstance3D { Name = "WicketLeaf", Mesh = tool.Commit(),
            MaterialOverride = PainterlyMaterialLibrary.ForColor(colour, design.Surface) };
        hinge.AddChild(leaf);
        leaf.SetMeta("wicketJoinery",
            "two rails, family boards, diagonal brace, two hinge straps, latch plate, handle; metric UV per piece");
        var leafBody = new StaticBody3D { Name = "WicketLeafContact", CollisionLayer = 1, CollisionMask = 0 };
        leafBody.SetMeta("collisionOwner", "authored-kit-blocker");
        leafBody.SetMeta("footstepSurface", "wood");
        leaf.AddChild(leafBody);
        var leafContact = new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new(leafWidth, leafHeight, design.RailThickness + .06f) },
            Position = new(leafWidth * .5f + .01f, leafHeight * .5f, 0f)
        };
        leafContact.SetMeta("authoredSourceMesh", leaf.GetPath().ToString());
        leafBody.AddChild(leafContact);
        body.AddChild(new CollisionShape3D { Name = $"WicketHeader{body.GetChildCount()}",
            Shape = new BoxShape3D { Size = new(jambSpacing * 2f + .20f, .14f, .15f) },
            Transform = new Transform3D(basis, lintel) });
        // Open against the yard: the passage between the jambs stays completely
        // free, which is what makes the entrance read as an entrance before any
        // interaction prompt appears.
        anchor.SetMeta("hingePoint", hinge.GlobalPosition);
        anchor.SetMeta("leafWidthM", leafWidth);
        anchor.SetMeta("leafOpenDegrees", 0f);
        anchor.SetMeta("leafClosedDegrees", -90f);
        anchor.SetMeta("leafNode", leaf.GetPath().ToString());
    }
}
