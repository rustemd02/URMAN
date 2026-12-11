using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>
/// Заречье (relayout v3, 2026-10-01): the far-bank quarter. Households are generic
/// authored parcels in <see cref="AgentBAct1HeightField.FarBankPlotPath"/> (built by
/// AuthoredWorldDirector with their addresses); this part draws the quarter's streets,
/// the green with its well and the four public buildings named in the same plot.
/// </summary>
public partial class Act1ConnectedWorld
{
    internal readonly NpcWalkSurface NpcStreets = new();

    internal sealed record FarBankRoad(string Id, string Street, Vector2[] Points, float Width)
    {
        public double TerrainHalfWidth { get; init; } = Width * .5;
        public bool FootOnly => Id.StartsWith("walk-", StringComparison.Ordinal);
    }

    private readonly record struct LaneAxisSegment(Vector2 A, Vector2 Delta, float LengthSquared,
        float MinX, float MaxX, float MinZ, float MaxZ);
    private readonly record struct LaneVertex(Vector3 Position, Vector2 Uv);
    private readonly record struct LaneCut(int Axis, float Boundary, bool KeepLess);

    private sealed record LaneGeometry(FarBankRoad Road, LaneAxisSegment[] Segments,
        float MinX, float MaxX, float MinZ, float MaxZ)
    {
        public float HalfWidth => Road.Width * .5f;
        public int SurfaceClass => Road.FootOnly ? 0 : Road.Width >= 3.5f ? 1 : 2;
    }

    /// <summary>One ribbon builder for both banks. Shared edges are partitioned by
    /// signed distance to the source routes, then all vertices sit on the same
    /// collision field. That removes independently raised, intersecting ribbons.</summary>
    private static void DrawVillageLanes(Node3D owner, string prefix, IEnumerable<FarBankRoad> sourceRoads)
    {
        var roads = BuildLaneGeometries(sourceRoads);
        if (roads.Length == 0) return;

        using var walk = new SurfaceTool();
        using var carriageway = new SurfaceTool();
        using var lane = new SurfaceTool();
        walk.Begin(Mesh.PrimitiveType.Triangles);
        carriageway.Begin(Mesh.PrimitiveType.Triangles);
        lane.Begin(Mesh.PrimitiveType.Triangles);
        var surfaces = new[] { walk, carriageway, lane };
        var triangles = new int[3];
        const int crossSections = 9;
        const float stationSpacing = .4f;

        foreach (var road in roads)
        {
            var points = road.Road.Points;
            var sides = LaneMiterOffsets(points);
            var previous = new LaneVertex[crossSections];
            var next = new LaneVertex[crossSections];
            var walked = 0f;
            var surface = surfaces[road.SurfaceClass];
            for (var segment = 0; segment < points.Length - 1; segment++)
            {
                var start = points[segment];
                var end = points[segment + 1];
                var length = start.DistanceTo(end);
                if (length < .001f) continue;
                var sections = Mathf.Max(1, Mathf.CeilToInt(length / stationSpacing));
                FillLaneRow(start, end, sides[segment], sides[segment + 1], road.Road.Width, 0f, walked, previous);
                for (var section = 0; section < sections; section++)
                {
                    var t = (section + 1f) / sections;
                    FillLaneRow(start, end, sides[segment], sides[segment + 1], road.Road.Width,
                        t, walked + t * length, next);
                    for (var across = 0; across < crossSections - 1; across++)
                    {
                        // Match the clockwise, up-facing front-face winding used by the village meshes.
                        triangles[road.SurfaceClass] += AddLaneTriangle(surface, owner, road, roads,
                            previous[across], previous[across + 1], next[across]);
                        triangles[road.SurfaceClass] += AddLaneTriangle(surface, owner, road, roads,
                            previous[across + 1], next[across + 1], next[across]);
                    }
                    (previous, next) = (next, previous);
                }
                walked += length;
            }
        }

        var colors = new[] { "cbd3d8", "afb9c0", "bec8cf" };
        var names = new[] { "Walk", "Carriageway", "Lane" };
        for (var index = 0; index < surfaces.Length; index++)
        {
            if (triangles[index] == 0) continue;
            var surface = surfaces[index];
            surface.Index();
            surface.GenerateNormals();
            var mesh = surface.Commit();
            var laneMesh = new MeshInstance3D
            {
                Name = prefix + "Union_" + names[index],
                Mesh = mesh,
                MaterialOverride = PainterlyMaterialLibrary.ForPath(colors[index]),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            laneMesh.SetMeta("roadIds", string.Join("|", roads.Where(road => road.SurfaceClass == index)
                .Select(road => road.Road.Id)));
            laneMesh.SetMeta("surfaceOwner", nameof(AgentBAct1HeightField));
            owner.AddChild(laneMesh);
            NpcWalkSurface.For(owner)?.Add(laneMesh);
        }
    }

    private static LaneGeometry[] BuildLaneGeometries(IEnumerable<FarBankRoad> sourceRoads)
    {
        var byId = new Dictionary<string, FarBankRoad>(StringComparer.Ordinal);
        foreach (var road in sourceRoads)
        {
            if (road is null || road.Points is null || road.Points.Length < 2
                || string.IsNullOrWhiteSpace(road.Id) || !float.IsFinite(road.Width) || road.Width <= .05f)
                continue;
            byId.TryAdd(road.Id, road);
        }

        var result = new List<LaneGeometry>(byId.Count);
        foreach (var road in byId.Values.OrderBy(road => road.Id, StringComparer.Ordinal))
        {
            var segments = new List<LaneAxisSegment>(road.Points.Length - 1);
            var minX = float.PositiveInfinity; var maxX = float.NegativeInfinity;
            var minZ = float.PositiveInfinity; var maxZ = float.NegativeInfinity;
            for (var index = 0; index < road.Points.Length; index++)
            {
                var point = road.Points[index];
                minX = Mathf.Min(minX, point.X); maxX = Mathf.Max(maxX, point.X);
                minZ = Mathf.Min(minZ, point.Y); maxZ = Mathf.Max(maxZ, point.Y);
                if (index == 0) continue;
                var a = road.Points[index - 1];
                var delta = point - a;
                var lengthSquared = delta.LengthSquared();
                if (lengthSquared < .000001f) continue;
                segments.Add(new(new(a.X, a.Y), delta, lengthSquared,
                    Mathf.Min(a.X, point.X), Mathf.Max(a.X, point.X),
                    Mathf.Min(a.Y, point.Y), Mathf.Max(a.Y, point.Y)));
            }
            if (segments.Count == 0) continue;
            var half = road.Width * .5f;
            result.Add(new(road, segments.ToArray(), minX - half, maxX + half, minZ - half, maxZ + half));
        }
        return result.ToArray();
    }

    private static Vector2[] LaneMiterOffsets(Vector2[] points)
    {
        var sides = new Vector2[points.Length];
        var closed = points.Length > 2 && points[0].IsEqualApprox(points[^1]);
        for (var index = 0; index < points.Length; index++)
        {
            var point = points[index];
            var previous = index == 0 ? (closed ? points[^2] : point) : points[index - 1];
            var next = index == points.Length - 1 ? (closed ? points[1] : point) : points[index + 1];
            var incoming = (point - previous).Normalized();
            var outgoing = (next - point).Normalized();
            if (incoming == Vector2.Zero) incoming = outgoing;
            if (outgoing == Vector2.Zero) outgoing = incoming;
            var incomingSide = new Vector2(incoming.Y, -incoming.X);
            var outgoingSide = new Vector2(outgoing.Y, -outgoing.X);
            var miter = (incomingSide + outgoingSide).Normalized();
            if (miter == Vector2.Zero) miter = outgoingSide;
            sides[index] = miter / Mathf.Max(.5f, miter.Dot(outgoingSide));
        }
        return sides;
    }

    private static void FillLaneRow(Vector2 start, Vector2 end, Vector2 sideStart, Vector2 sideEnd,
        float width, float t, float walked, LaneVertex[] row)
    {
        var centre = start.Lerp(end, t);
        var side = sideStart.Lerp(sideEnd, t);
        for (var across = 0; across < row.Length; across++)
        {
            var profile = across / (float)(row.Length - 1) - .5f;
            var x = centre.X + side.X * width * profile;
            var z = centre.Y + side.Y * width * profile;
            row[across] = new(new Vector3(x, 0f, z), new Vector2(profile + .5f, walked));
        }
    }

    private static int AddLaneTriangle(SurfaceTool surface, Node3D owner, LaneGeometry road,
        LaneGeometry[] roads, LaneVertex a, LaneVertex b, LaneVertex c)
    {
        if (LaneSignedArea(a.Position, b.Position, c.Position) <= .000001f) return 0;
        Span<LaneVertex> first = stackalloc LaneVertex[128];
        Span<LaneVertex> second = stackalloc LaneVertex[128];
        first[0] = a; first[1] = b; first[2] = c;
        var count = 3;
        var inFirst = true;
        var minX = Mathf.Min(a.Position.X, Mathf.Min(b.Position.X, c.Position.X));
        var maxX = Mathf.Max(a.Position.X, Mathf.Max(b.Position.X, c.Position.X));
        var minZ = Mathf.Min(a.Position.Z, Mathf.Min(b.Position.Z, c.Position.Z));
        var maxZ = Mathf.Max(a.Position.Z, Mathf.Max(b.Position.Z, c.Position.Z));

        foreach (var rival in roads)
        {
            if (ReferenceEquals(rival, road) || rival.Road.Id == road.Road.Id
                || rival.MaxX < minX || rival.MinX > maxX || rival.MaxZ < minZ || rival.MinZ > maxZ)
                continue;
            var input = inFirst ? first : second;
            var output = inFirst ? second : first;
            count = ClipLaneOwnership(input, count, output, road, rival);
            inFirst = !inFirst;
            if (count < 3) return 0;
        }

        var polygon = inFirst ? first : second;
        return EmitOutsidePlaza(surface, owner, polygon, count);
    }

    private static int ClipLaneOwnership(Span<LaneVertex> input, int inputCount, Span<LaneVertex> output,
        LaneGeometry owner, LaneGeometry rival)
    {
        var written = 0;
        var previous = input[inputCount - 1];
        var previousValue = LaneOwnershipValue(previous.Position, owner, rival);
        var previousInside = OwnsLaneBoundary(previousValue, owner, rival);
        for (var index = 0; index < inputCount; index++)
        {
            var current = input[index];
            var currentValue = LaneOwnershipValue(current.Position, owner, rival);
            var currentInside = OwnsLaneBoundary(currentValue, owner, rival);
            if (previousInside != currentInside)
            {
                var denominator = previousValue - currentValue;
                var fraction = Mathf.Abs(denominator) < .000001f ? .5f
                    : Mathf.Clamp(previousValue / denominator, 0f, 1f);
                if (written >= output.Length) return 0;
                output[written++] = LerpLaneVertex(previous, current, fraction);
            }
            if (currentInside)
            {
                if (written >= output.Length) return 0;
                output[written++] = current;
            }
            previous = current;
            previousValue = currentValue;
            previousInside = currentInside;
        }
        return written;
    }

    private static float LaneOwnershipValue(Vector3 point, LaneGeometry owner, LaneGeometry rival)
        => LaneClearance(point, owner) - LaneClearance(point, rival);

    private static bool OwnsLaneBoundary(float value, LaneGeometry owner, LaneGeometry rival)
        => Mathf.Abs(value) <= .00001f
            ? string.CompareOrdinal(owner.Road.Id, rival.Road.Id) <= 0
            : value < 0f;

    private static float LaneClearance(Vector3 point, LaneGeometry road)
    {
        var best = float.PositiveInfinity;
        foreach (var segment in road.Segments)
        {
            if (point.X < segment.MinX - road.HalfWidth || point.X > segment.MaxX + road.HalfWidth
                || point.Z < segment.MinZ - road.HalfWidth || point.Z > segment.MaxZ + road.HalfWidth)
                continue;
            var offset = new Vector2(point.X, point.Z) - segment.A;
            var t = Mathf.Clamp(offset.Dot(segment.Delta) / segment.LengthSquared, 0f, 1f);
            best = Mathf.Min(best, offset.DistanceSquaredTo(segment.Delta * t));
        }
        if (float.IsPositiveInfinity(best))
        {
            // A long, bent route can have a broad overall AABB with empty gaps.
            // Resolve those rare cells exactly instead of letting Infinity-Infinity
            // make the ownership interpolation NaN.
            var position = new Vector2(point.X, point.Z);
            foreach (var segment in road.Segments)
            {
                var offset = position - segment.A;
                var t = Mathf.Clamp(offset.Dot(segment.Delta) / segment.LengthSquared, 0f, 1f);
                best = Mathf.Min(best, offset.DistanceSquaredTo(segment.Delta * t));
            }
        }
        return Mathf.Sqrt(best) - road.HalfWidth;
    }

    private static LaneVertex LerpLaneVertex(LaneVertex a, LaneVertex b, float t)
        => new(a.Position + (b.Position - a.Position) * t, a.Uv + (b.Uv - a.Uv) * t);

    private static int EmitOutsidePlaza(SurfaceTool surface, Node3D owner, Span<LaneVertex> polygon, int count)
    {
        var rect = AgentBAct1Layout.PlazaRect;
        var minX = float.PositiveInfinity; var maxX = float.NegativeInfinity;
        var minZ = float.PositiveInfinity; var maxZ = float.NegativeInfinity;
        for (var index = 0; index < count; index++)
        {
            minX = Mathf.Min(minX, polygon[index].Position.X); maxX = Mathf.Max(maxX, polygon[index].Position.X);
            minZ = Mathf.Min(minZ, polygon[index].Position.Z); maxZ = Mathf.Max(maxZ, polygon[index].Position.Z);
        }
        if (maxX <= rect.X0 || minX >= rect.X1 || maxZ <= rect.Z0 || minZ >= rect.Z1)
            return EmitLanePolygon(surface, owner, polygon, count);

        var emitted = 0;
        emitted += EmitLaneRegion(surface, owner, polygon, count, new(0, rect.X0, true), default, default, 1);
        emitted += EmitLaneRegion(surface, owner, polygon, count, new(0, rect.X1, false), default, default, 1);
        emitted += EmitLaneRegion(surface, owner, polygon, count,
            new(0, rect.X0, false), new(0, rect.X1, true), new(1, rect.Z0, true), 3);
        emitted += EmitLaneRegion(surface, owner, polygon, count,
            new(0, rect.X0, false), new(0, rect.X1, true), new(1, rect.Z1, false), 3);
        return emitted;
    }

    private static int EmitLaneRegion(SurfaceTool surface, Node3D owner, Span<LaneVertex> source, int sourceCount,
        LaneCut firstCut, LaneCut secondCut, LaneCut thirdCut, int cutCount)
    {
        Span<LaneVertex> first = stackalloc LaneVertex[128];
        Span<LaneVertex> second = stackalloc LaneVertex[128];
        source[..sourceCount].CopyTo(first);
        var count = sourceCount;
        var inFirst = true;
        for (var index = 0; index < cutCount; index++)
        {
            var cut = index switch { 0 => firstCut, 1 => secondCut, _ => thirdCut };
            var input = inFirst ? first : second;
            var output = inFirst ? second : first;
            count = ClipLaneHalfPlane(input, count, output, cut);
            inFirst = !inFirst;
            if (count < 3) return 0;
        }
        var polygon = inFirst ? first : second;
        return EmitLanePolygon(surface, owner, polygon, count);
    }

    private static int EmitLanePolygon(SurfaceTool surface, Node3D owner, Span<LaneVertex> polygon, int count)
    {
        var emitted = 0;
        for (var index = 1; index + 1 < count; index++)
        {
            var a = polygon[0]; var b = polygon[index]; var c = polygon[index + 1];
            if (LaneSignedArea(a.Position, b.Position, c.Position) <= .000001f) continue;
            AddLaneVertex(surface, owner, a);
            AddLaneVertex(surface, owner, b);
            AddLaneVertex(surface, owner, c);
            emitted++;
        }
        return emitted;
    }

    private static float LaneSignedArea(Vector3 a, Vector3 b, Vector3 c)
        => (b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X);

    private static int ClipLaneHalfPlane(Span<LaneVertex> input, int inputCount, Span<LaneVertex> output, LaneCut cut)
    {
        var written = 0;
        var previous = input[inputCount - 1];
        var previousValue = (cut.Axis == 0 ? previous.Position.X : previous.Position.Z) - cut.Boundary;
        var previousInside = cut.KeepLess ? previousValue <= 0f : previousValue >= 0f;
        for (var index = 0; index < inputCount; index++)
        {
            var current = input[index];
            var currentValue = (cut.Axis == 0 ? current.Position.X : current.Position.Z) - cut.Boundary;
            var currentInside = cut.KeepLess ? currentValue <= 0f : currentValue >= 0f;
            if (previousInside != currentInside)
            {
                var denominator = previousValue - currentValue;
                var fraction = Mathf.Abs(denominator) < .000001f ? .5f
                    : Mathf.Clamp(previousValue / denominator, 0f, 1f);
                if (written >= output.Length) return 0;
                output[written++] = LerpLaneVertex(previous, current, fraction);
            }
            if (currentInside)
            {
                if (written >= output.Length) return 0;
                output[written++] = current;
            }
            previous = current;
            previousValue = currentValue;
            previousInside = currentInside;
        }
        return written;
    }

    private static void AddLaneVertex(SurfaceTool surface, Node3D owner, LaneVertex vertex)
    {
        var point = vertex.Position;
        point.Y = AgentBAct1HeightField.CollisionGround(point.X, point.Z) + .026f;
        surface.SetUV(vertex.Uv);
        surface.SetColor(Colors.White);
        surface.AddVertex(owner.ToLocal(point));
    }
    internal sealed record FarBankPublic(string Id, string Label, Vector3 Position, float Yaw, Vector2 Size);

    internal static (FarBankRoad[] Roads, FarBankPublic[] Buildings, Vector3 Green) FarBankPlot()
    {
        var district = VillagePlan.Current.Far;
        return (district.Roads, district.Buildings, district.Green);
    }

    private static Vector2[] FapToNearDeckAxis()
    {
        var source = AgentBAct1Layout.FapBranchAxis
            .Concat(AgentBAct1Layout.BridgeApproachAxis.Skip(1)).ToArray();
        var deckStart = (float)AgentBAct1HeightField.RavineCentre(RavineBridgeZ) - 8.2f;
        var result = new List<Vector2>(source.Length) { source[0] };
        for (var index = 1; index < source.Length; index++)
        {
            var previous = source[index - 1];
            var current = source[index];
            if (current.X < deckStart)
            {
                result.Add(current);
                continue;
            }
            var deltaX = current.X - previous.X;
            if (Mathf.Abs(deltaX) > .0001f && previous.X <= deckStart)
                result.Add(previous.Lerp(current, (deckStart - previous.X) / deltaX));
            break;
        }
        return result.ToArray();
    }

    private static FarBankRoad? FarBankBridgeApproach(FarBankRoad[] roads)
    {
        var north = roads.FirstOrDefault(road => road.Id == "yar-north" && road.Points.Length > 0);
        if (north is null) return null;
        var deckEnd = new Vector2((float)AgentBAct1HeightField.RavineCentre(RavineBridgeZ) + 8.2f, RavineBridgeZ);
        var landing = north.Points[0];
        if (deckEnd.DistanceTo(landing) < .05f) return null;
        return new FarBankRoad("bridge-east-approach", north.Street, [deckEnd, landing], Mathf.Min(3.2f, north.Width));
    }

    private static void AddFarBankQuarter(Node3D farBank)
    {
        var (roads, buildings, green) = FarBankPlot();
        var unified = new List<FarBankRoad>(roads);
        var ring = Enumerable.Range(0, 17).Select(index =>
        {
            var angle = Mathf.Tau * index / 16f;
            return new Vector2(green.X + Mathf.Cos(angle) * 3.2f, green.Z + Mathf.Sin(angle) * 3.2f);
        }).ToArray();
        unified.Add(new("walk-well-ring", "yar", ring, 1.6f));
        if (FarBankBridgeApproach(roads) is { } approach) unified.Add(approach);
        DrawVillageLanes(farBank, "FarBankStreet_", unified);
        foreach (var building in buildings) AddFarBankPublicBuilding(farBank, building);
    }

    /// <summary>A small one-storey public building: plastered walls on a plinth, a pitched
    /// roof, a porch with its door toward the street and a painted name board. Solid
    /// collision covers the walls; the board is presentation only.</summary>
    private static void AddFarBankPublicBuilding(Node3D parent, FarBankPublic spec)
    {
        var (width, depth) = (spec.Size.X, spec.Size.Y);
        var ground = new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) }
            .Select(c => new Vector3(spec.Position.X, 0, spec.Position.Z)
                + new Basis(Vector3.Up, Mathf.DegToRad(spec.Yaw)) * new Vector3(c.Item1 * width * .5f, 0, c.Item2 * depth * .5f))
            .Select(p => AgentBAct1HeightField.CollisionGround(p.X, p.Z)).ToArray();
        var floor = ground.Max() + .3f;
        var building = new Node3D
        {
            Name = "FarBankPublic_" + spec.Id.Replace("far-", ""),
            Position = new Vector3(spec.Position.X, floor, spec.Position.Z),
            RotationDegrees = new Vector3(0, spec.Yaw, 0)
        };
        building.SetMeta("publicRole", spec.Label);
        building.SetMeta("plotOwner", AgentBAct1HeightField.FarBankPlotPath);
        parent.AddChild(building);
        if (spec.Id != "far-police")
        {
            AddFarBankWorkshop(building, spec, floor - ground.Min() + .25f);
            return;
        }

        // The police owner replaces this exact shell and disables its first shape.
        const string wall = "b9c3c9", trim = "e8ecee", roofColour = "4f5b61";
        const float height = 3.1f;
        var plinth = floor - ground.Min() + .25f;
        AddVisualBox(building, "Plinth", new(width + .3f, plinth, depth + .3f), new(0, -plinth * .5f, 0), "7d786f", "stone_foundation");
        AddVisualBox(building, "Walls", new(width, height, depth), new(0, height * .5f, 0), wall, "plaster");
        AddVisualPitchedRoof(building, "Roof", width, depth, height, Mathf.Min(width, depth) * .28f, .45f, roofColour);
        AddRoofSnowCap(building, "RoofSnow", width, depth, height, Mathf.Min(width, depth) * .28f, .45f);
        var front = depth * .5f;
        // Windows on the front, either side of the door; the door faces the street (+Z).
        foreach (var x in new[] { -width * .3f, width * .3f })
        {
            AddVisualBox(building, "WindowFrame" + x, new(1.3f, 1.3f, .08f), new(x, 1.7f, front + .04f), trim, "wood_painted_trim");
            AddVisualBox(building, "WindowGlass" + x, new(1.1f, 1.1f, .09f), new(x, 1.7f, front + .05f), "37424c", "frost_window");
        }
        AddVisualBox(building, "Door", new(1.1f, 2.1f, .08f), new(0, 1.05f, front + .05f), "5b4636", "wood");
        // Porch at floor level, then ordinary 17 cm steps down to the actual ground in front.
        var porchDepth = 1.5f;
        var porchHeight = floor - ground.Min() + .3f;
        AddVisualBox(building, "Porch", new(2.6f, porchHeight, porchDepth), new(0, -porchHeight * .5f, front + porchDepth * .5f), "8c877d", "stone_foundation");
        var foot = building.ToGlobal(new Vector3(0, 0, front + porchDepth + 1.2f));
        var drop = floor - (float)AgentBAct1HeightField.CollisionGround(foot.X, foot.Z);
        var steps = drop < .05f ? 0 : Mathf.CeilToInt(drop / .17f);
        // Where a visitor stands before climbing: just past the lowest tread.
        building.SetMeta("porchFoot", building.ToGlobal(new Vector3(0, 0, front + porchDepth + .34f * steps + .6f)));
        var stepShapes = new List<(Vector3 Size, Vector3 At)>();
        for (var i = 0; i < steps; i++)
        {
            var top = -drop + (i + 1) * drop / (steps + 1);
            var run = .34f * (steps - i);
            var size = new Vector3(2.2f, top + drop + .3f, run);
            var at = new Vector3(0, top - size.Y * .5f, front + porchDepth + run * .5f);
            AddVisualBox(building, $"PorchStep{i}", size, at, "8c877d", "stone_foundation");
            stepShapes.Add((size, at));
        }
        AddVisualBox(building, "Canopy", new(2.8f, .1f, 1.4f), new(0, 2.5f, front + .7f), "e6ebef", "snow_roof");
        // Reuse the inventory's ImageGen W05 painted-wood material on the board;
        // exact lettering stays separate (see the far_bank_signs.md passport).
        AddVisualBox(building, "NameBoard", new(Mathf.Min(width - .6f, 3.2f), .62f, .06f), new(0, 2.85f, front + .07f), trim, "wood_painted_trim");
        var label = new Label3D
        {
            Name = "NameBoardText", Text = spec.Label.ToUpperInvariant(), FontSize = 64, PixelSize = .0045f,
            Modulate = new Color(.16f, .17f, .2f), Position = new Vector3(0, 2.85f, front + .105f), DoubleSided = false,
            OutlineSize = 0, Width = 640, AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        building.AddChild(label);
        AddVisualBox(building, "PoliceStripe", new(width + .01f, .22f, depth + .01f), new(0, 2.25f, 0), "2f5d9a", "plaster");

        var body = new StaticBody3D { Name = "FarBankPublicBody", CollisionLayer = 1, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(width, height, depth) }, Position = new(0, height * .5f, 0) });
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(width + .3f, plinth, depth + .3f) }, Position = new(0, -plinth * .5f, 0) });
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(2.6f, porchHeight, porchDepth) }, Position = new(0, -porchHeight * .5f, front + porchDepth * .5f) });
        foreach (var (size, at) in stepShapes)
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = at });
        building.AddChild(body);
    }

    // The trade buildings are closed. The footprint still owns one solid contact.
    // Recesses, joinery and sheet roofs are batched in building space, while glass
    // stays in a +Z-local frame for the village's shared room / frost shader.
    private static void AddFarBankWorkshop(Node3D building, FarBankPublic spec, float foundation)
    {
        var bakery = spec.Id == "far-bakery";
        var dairy = spec.Id == "far-dairy";
        var forestry = spec.Id == "far-forestry";
        var width = spec.Size.X;
        var depth = spec.Size.Y;
        var front = depth * .5f;
        var height = dairy ? 3.84f : bakery ? 3.22f : 3.12f;
        var body = new StaticBody3D { Name = "FarBankPublicBody", CollisionLayer = 1, CollisionMask = 0 };
        building.AddChild(body);
        var batches = new List<(string Name, SurfaceTool Tool, Material Finish)>();
        SurfaceTool Batch(string name, Material finish)
        {
            var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            batches.Add((name, tool, finish));
            return tool;
        }
        var wall = Batch("Walls", forestry ? PainterlyMaterialLibrary.ForColor("8f7456", "wood_facade")
            : CivicSurfaceLibrary.PublicFacade(spec.Id, dairy ? "ccd3c9" : "d9ba8d"));
        var stone = Batch("Plinth", PainterlyMaterialLibrary.ForColor("8a8275", "stone_foundation"));
        var trim = Batch("Joinery", PainterlyMaterialLibrary.ForColor(bakery ? "f1e0bb" : "e2dfcb", "wood_painted_trim"));
        var paint = Batch("PaintedFrames", PainterlyMaterialLibrary.ForColor(
            forestry ? "416054" : dairy ? "547779" : "854c38", "wood_painted_trim"));
        var wood = Batch("SawnTimber", RuralPropMaterials.Surface("wood", "d3b88c"));
        var steel = Batch("Ironwork", RuralPropMaterials.Surface("steel", "666b67"));
        var sheet = Batch("WorkshopRoof", PainterlyMaterialLibrary.ForColor(
            forestry ? "4d6358" : dairy ? "657678" : "8b5748", "roof_metal"));
        var snow = VillageSeason.Winter ? Batch("WorkshopRoofSnow", PainterlyMaterialLibrary.ForColor("e8edf0", "snow_roof")) : null;
        var glass = new List<Transform3D>();

        FarBankContact(body, new(0, height * .5f, 0), new(width, height, depth));
        var footing = new Vector3(width + .18f, foundation, depth + .18f);
        var footCentre = new Vector3(0, -foundation * .5f, 0);
        CivicMember(stone, footCentre, footing, edge: .012f);
        FarBankContact(body, footCentre, footing);

        void Elevation(float angle, float span, float offset, float[] windows, float opening, bool street = false)
        {
            var frame = new Basis(Vector3.Up, angle);
            Vector3 P(float x, float y, float outwards) => frame * new Vector3(x, y, offset + outwards);
            void Part(SurfaceTool group, float x, float y, float z, float w, float h, float d, float bevel = 0)
                => CivicMember(group, P(x, y, z), new(w, h, d), frame, bevel);
            void Fill(float left, float right, float low, float high)
            {
                if (right - left < .005f || high - low < .005f) return;
                var x = (left + right) * .5f;
                Part(wall, x, (low + high) * .5f, -.115f, right - left, high - low, .23f);
                if (!forestry) return;
                // The office has horizontal weatherboards on a framed wall. Keep
                // courses continuous across the piers, cut back around every jamb.
                const float pitch = .16f;
                for (var y = Mathf.Floor(low / pitch) * pitch; y < high; y += pitch)
                {
                    var bottom = Mathf.Max(y, low);
                    var top = Mathf.Min(y + pitch, high);
                    if (top - bottom > .003f)
                        Part(wall, x, (bottom + top) * .5f, .013f, right - left, top - bottom, .03f, .005f);
                }
            }

            var bays = windows.Select(x => (X: x, W: opening, Door: false)).ToList();
            if (street) bays.Add((0f, 1.24f, true));
            var cursor = -span * .5f;
            foreach (var (x, w, door) in bays.OrderBy(bay => bay.X))
            {
                var left = x - w * .5f;
                var right = x + w * .5f;
                var lower = door ? 0f : dairy ? .92f : .96f;
                var upper = door ? 2.26f : dairy ? 2.84f : 2.39f;
                var mid = (lower + upper) * .5f;
                var h = upper - lower;
                Fill(cursor, left, 0, height);
                Fill(left, right, 0, lower);
                Fill(left, right, upper, height);
                cursor = right;
                foreach (var jamb in new[] { left, right })
                {
                    Part(trim, jamb, mid, .033f, .105f, h, .09f, .005f);
                    Part(paint, jamb == left ? left + .04f : right - .04f, mid, -.068f, .08f, h, .136f);
                }
                Part(trim, x, upper + .05f, .037f, w + .23f, .10f, .114f, .006f);
                if (door)
                {
                    // Deep panels, raised rails, kick plate and pull on the closed leaf.
                    Part(paint, 0, mid, -.086f, w, h, .096f);
                    foreach (var stile in new[] { -.46f, .46f })
                        Part(wood, stile, mid, -.018f, .09f, h, .043f, .004f);
                    foreach (var y in new[] { .18f, .91f, 2.17f })
                        Part(wood, 0, y, -.018f, .84f, .105f, .043f, .004f);
                    Part(steel, 0, .068f, -.023f, 1.06f, .125f, .036f);
                    foreach (var y in new[] { .94f, 1.20f })
                        Part(steel, .46f, y, .056f, .036f, .036f, .11f);
                    Part(steel, .46f, 1.07f, .111f, .032f, .30f, .032f, .006f);
                    continue;
                }

                glass.Add(new Transform3D(frame * Basis.FromScale(new(w, h, 1f)), P(x, mid, -.122f)));
                Part(trim, x, lower, .001f, w + .24f, .081f, .345f, .007f);
                Part(paint, x, upper - .034f, -.065f, w, .068f, .14f);
                Part(paint, x, upper - h * .31f, -.074f, w, .055f, .107f, .004f);
                var lights = dairy || w > 1.6f ? 3 : 2;
                for (var j = 1; j < lights; j++)
                    Part(trim, left + w * j / lights, mid, -.078f, .048f, h, .095f, .004f);
            }
            Fill(cursor, span * .5f, 0, height);
            Part(trim, 0, height - .078f, .026f, span + .04f, .155f, .105f, .006f);
            if (dairy && !street) Part(paint, 0, .26f, .012f, span, .52f, .032f);
            foreach (var side in new[] { -1f, 1f })
            {
                Part(paint, side * (span * .5f - .079f), (height - .16f) * .5f, .036f,
                    .18f, height - .16f, .09f, .005f);
                if (dairy && street) Part(paint, side * (span + 1.35f) * .25f, .26f, .012f,
                    (span - 1.35f) * .5f, .52f, .032f);
            }
        }

        // The working bay at the dairy is wider than the offices at the bakery.
        // On the forest office street face the blank eastern bay takes the stock rack.
        float[] streetWindows = dairy ? [-5.62f, -2.72f, 2.72f, 5.62f]
            : bakery ? [-2.7f, 2.7f] : [-5.15f, -2.73f, 2.73f];
        Elevation(0, width, front, streetWindows, dairy ? 2.08f : bakery ? 1.77f : 1.32f, true);
        Elevation(Mathf.Pi, width, front, bakery ? [-2.4f, 1.7f] : [-4.84f, -1.68f, 1.68f, 4.84f],
            dairy ? 2.12f : 1.26f);
        foreach (var side in new[] { -1f, 1f })
            Elevation(side * Mathf.Pi * .5f, depth - .46f, width * .5f,
                bakery ? [-1.52f, 1.52f] : [-3f, 0, 3f], dairy ? 1.88f : 1.28f);
        var panes = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new QuadMesh { Size = Vector2.One }, InstanceCount = glass.Count
        };
        for (var i = 0; i < glass.Count; i++) panes.SetInstanceTransform(i, glass[i]);
        building.AddChild(new MultiMeshInstance3D
        {
            Name = "WindowGlass", Multimesh = panes, MaterialOverride = VillageWindowMaterials.For(spec.Id),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        AddFarBankWorkshopRoof(building, spec, height, sheet, snow, trim, paint, steel);
        AddFarBankWorkshopPorch(building, spec, body, stone, paint, trim, sheet, snow);
        AddFarBankWorkBay(building, spec, body, wood, paint, steel, sheet, snow);
        foreach (var (name, tool, finish) in batches)
        {
            using (tool)
            {
                tool.Index();
                var part = RuralPropGeometry.Part(building, name, tool.Commit(), Vector3.Zero, finish);
                if (tool == snow) part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                if (tool == wood && !forestry || tool == steel && !dairy && !bakery)
                {
                    part.VisibilityRangeEnd = 54f;
                    part.VisibilityRangeEndMargin = 5f;
                }
            }
        }
    }

    private static void FarBankContact(StaticBody3D body, Vector3 centre, Vector3 size)
        => body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = centre });

    private static void AddFarBankWorkshopRoof(Node3D building, FarBankPublic spec, float height,
        SurfaceTool sheet, SurfaceTool? snow, SurfaceTool trim, SurfaceTool paint, SurfaceTool steel)
    {
        var dairy = spec.Id == "far-dairy";
        var bakery = spec.Id == "far-bakery";
        // Turn the ridge along the long plant hall. In the other two buildings
        // the ventilated gable faces the street and the eaves drain to the sides.
        var frame = dairy ? new Basis(Vector3.Up, Mathf.Pi * .5f) : Basis.Identity;
        var half = (dairy ? spec.Size.Y : spec.Size.X) * .5f;
        var run = half + .49f;
        var depth = dairy ? spec.Size.X : spec.Size.Y;
        var length = depth + 1.04f;
        var rise = dairy ? 1.64f : bakery ? 2.12f : 2.54f;
        var ridge = height + rise;
        var slope = rise / half;
        var pitch = Mathf.Atan(slope);
        var rafter = run / Mathf.Cos(pitch);
        var gable = new PrismMesh { Size = new(half * 2f, rise, .21f), LeftToRight = .5f };
        var infill = PainterlyMaterialLibrary.ForColor(dairy ? "b3c2bb" : bakery ? "bb956b" : "84694e",
            dairy ? "plaster" : "wood_facade");
        foreach (var side in new[] { -1f, 1f })
        {
            var end = new Vector3(0, height + rise * .5f, side * (depth * .5f - .105f));
            var face = RuralPropGeometry.Part(building, "Gable" + side, gable, frame * end, infill);
            face.Basis = frame;
            var vent = new Vector3(0, height + .49f * rise, side * depth * .5f);
            CivicMember(paint, frame * (vent + new Vector3(0, 0, side * .025f)), new(1.09f, .68f, .07f), frame);
            for (var i = -2; i <= 2; i++)
                CivicMember(trim, frame * (vent + new Vector3(0, i * .112f, side * .088f)),
                    new(.96f, .057f, .105f), frame * new Basis(Vector3.Right, side * .38f), .003f);

            var plane = frame * new Basis(Vector3.Back, -side * pitch);
            var centre = frame * new Vector3(side * run * .5f, ridge - run * .5f * slope, 0);
            var normal = plane.Y;
            CivicMember(sheet, centre + normal * .067f, new(rafter + .025f, .14f, length), plane);
            CivicMember(trim, frame * new Vector3(side * (run - .046f), ridge - (run - .046f) * slope, 0),
                new(.092f, .198f, length), frame, .006f);
            foreach (var edge in new[] { -1f, 1f })
                CivicMember(trim, centre + frame.Z * (edge * (length * .5f - .037f)),
                    new(rafter + .042f, .19f, .086f), plane, .005f);
            if (snow is not null)
                CivicMember(snow, centre + normal * .187f, new(rafter, .10f, length - .036f), plane, .013f);
            else
                for (var at = -.5f * length + .38f; at < .5f * length - .16f; at += .64f)
                    CivicMember(sheet, centre + normal * .151f + frame.Z * at, new(rafter, .04f, .027f), plane);
        }
        CivicMember(sheet, new(0, ridge + .124f, 0), new(.26f, .11f, length + .03f), frame, .028f);
        if (snow is not null)
            CivicMember(snow, new(0, ridge + .225f, 0), new(.29f, .099f, length - .03f), frame, .029f);

        if (!bakery) return;
        // The oven stack rises from below the roof plane. Apron flashing follows
        // that plane even on the downhill side of the stack.
        var stack = new Vector3(1.64f, height, -1.12f);
        var top = ridge + .88f;
        var brick = PainterlyMaterialLibrary.ForColor("935e49", "stone");
        RuralPropGeometry.Block(building, "BakeryChimney", new(.69f, top - height, .82f),
            stack with { Y = (height + top) * .5f }, brick, .012f);
        CivicMember(steel, stack with { Y = ridge - stack.X * slope + .166f },
            new(1.15f, .065f, 1.17f), new Basis(Vector3.Back, -pitch));
        CivicMember(trim, stack with { Y = top - .095f }, new(.79f, .102f, .93f), edge: .012f);
        CivicMember(steel, stack with { Y = top + .01f }, new(.55f, .04f, .69f));
        foreach (var dx in new[] { -.27f, .27f })
        foreach (var dz in new[] { -.325f, .325f })
            CivicMember(steel, new(stack.X + dx, top + .145f, stack.Z + dz), new(.034f, .3f, .034f));
        CivicMember(sheet, stack with { Y = top + .318f }, new(.87f, .066f, 1f), edge: .012f);
        if (snow is not null)
            CivicMember(snow, stack with { Y = top + .381f }, new(.85f, .07f, .97f), edge: .014f);
    }

    private static void AddFarBankWorkshopPorch(Node3D building, FarBankPublic spec, StaticBody3D body,
        SurfaceTool stone, SurfaceTool paint, SurfaceTool trim, SurfaceTool sheet, SurfaceTool? snow)
    {
        var front = spec.Size.Y * .5f;
        const float landing = 1.38f, tread = .36f;
        float GroundDrop(float z)
        {
            var p = building.ToGlobal(new Vector3(0, 0, z));
            return p.Y - AgentBAct1HeightField.CollisionGround(p.X, p.Z);
        }
        // Sample the nose of the lowest step, not the street several metres
        // away. Each riser shares exactly one top surface with its contact.
        var start = front + landing;
        var count = 0;
        var drop = GroundDrop(start);
        while (drop > (count + 1) * .165f && count < 9)
        {
            count++;
            drop = GroundDrop(start + count * tread);
        }
        var baseY = -Mathf.Max(.22f, drop + .22f);
        void Slab(float z, float w, float d, float top)
        {
            var at = new Vector3(0, (baseY + top) * .5f, z);
            var size = new Vector3(w, top - baseY, d);
            CivicMember(stone, at, size, edge: .006f);
            FarBankContact(body, at, size);
        }
        Slab(front + (landing + .09f) * .5f, 2.56f, landing - .09f, 0);
        for (var step = 0; step < count; step++)
            Slab(start + (step + .5f) * tread, 2.04f, tread, -(step + 1) * drop / (count + 1));
        var approach = building.ToGlobal(new Vector3(0, 0, start + count * tread + .6f));
        approach.Y = AgentBAct1HeightField.CollisionGround(approach.X, approach.Z);
        building.SetMeta("porchFoot", approach);

        // Door head, ledger, outer posts, braces and a folded drip edge.
        foreach (var x in new[] { -1.09f, 1.09f })
        {
            var post = new Vector3(x, 1.165f, front + 1.2f);
            CivicMember(paint, post, new(.131f, 2.33f, .131f), edge: .006f);
            FarBankContact(body, post, new(.131f, 2.33f, .131f));
            CivicMember(trim, new(x, .12f, post.Z), new(.175f, .24f, .175f), edge: .008f);
            CivicMember(paint, new(x, 2.22f, front + .95f),
                new(.093f, .748f, .093f), new Basis(Vector3.Right, -.75f), .005f);
        }
        CivicMember(paint, new(0, 2.341f, front + 1.2f), new(2.68f, .125f, .14f), edge: .005f);
        CivicMember(paint, new(0, 2.541f, front + .07f), new(2.68f, .122f, .14f));
        FarBankLeanRoof(sheet, snow, 0, front, 2.65f, 2.93f, 1.61f);

        // Keep the original label and board node as first-level children.
        // Set the name on the fascia, where the covering cannot hide it.
        var boardAt = new Vector3(0, 2.273f, front + 1.624f);
        CivicMember(paint, boardAt + new Vector3(0, 0, -.057f), new(2.94f, .39f, .08f), edge: .007f);
        var pigment = spec.Id == "far-dairy" ? "eef0ec" : spec.Id == "far-bakery" ? "efe6d4" : "d9c9ad";
        AddVisualBox(building, "NameBoard", new(2.85f, .331f, .055f), boardAt, pigment, "wood_painted_trim");
        building.AddChild(new Label3D
        {
            Name = "NameBoardText", Text = spec.Label.ToUpperInvariant(), FontSize = 64, PixelSize = .0038f,
            Position = boardAt + new Vector3(0, 0, .034f), Modulate = new Color("293431"),
            DoubleSided = false, OutlineSize = 0, Width = 700, AutowrapMode = TextServer.AutowrapMode.WordSmart
        });
    }

    private static void FarBankLeanRoof(SurfaceTool sheet, SurfaceTool? snow, float x, float front,
        float high, float width, float run)
    {
        const float pitch = .17f;
        var frame = new Basis(Vector3.Right, pitch);
        var at = new Vector3(x, high - run * Mathf.Tan(pitch) * .5f, front + run * .5f - .018f);
        var length = run / Mathf.Cos(pitch);
        CivicMember(sheet, at, new(width, .093f, length), frame, .006f);
        if (snow is not null)
            CivicMember(snow, at + frame.Y * .081f, new(width - .026f, .074f, length - .024f), frame, .009f);
        else
            for (var i = 1; i < 6; i++)
                CivicMember(sheet, at + frame.Y * .052f + Vector3.Right * (width * (i / 6f - .5f)),
                    new(.026f, .022f, length), frame);
    }

    private static void AddFarBankWorkBay(Node3D building, FarBankPublic spec, StaticBody3D body,
        SurfaceTool wood, SurfaceTool paint, SurfaceTool steel, SurfaceTool sheet, SurfaceTool? snow)
    {
        var front = spec.Size.Y * .5f;
        var forestry = spec.Id == "far-forestry";
        var dairy = spec.Id == "far-dairy";
        var x = forestry ? 5.18f : dairy ? 5.62f : 2.7f;
        var w = forestry ? 2.54f : dairy ? 2.32f : 1.89f;
        var high = forestry ? 2.37f : dairy ? 3.19f : 2.675f;
        float Foot(float u, float v)
        {
            var p = building.ToGlobal(new Vector3(u, 0, v));
            return AgentBAct1HeightField.CollisionGround(p.X, p.Z) - p.Y - .08f;
        }
        var shelf = forestry ? .09f : dairy ? .745f : .844f;
        var frame = dairy ? steel : paint;
        FarBankLeanRoof(sheet, snow, x, front, high, w + .26f, 1.05f);
        foreach (var side in new[] { -1f, 1f })
        {
            var postX = x + side * (w * .5f - .082f);
            var y = high - .187f;
            var ground = Foot(postX, front + .803f);
            var at = new Vector3(postX, (ground + y) * .5f, front + .803f);
            var post = new Vector3(.081f, y - ground, .081f);
            CivicMember(frame, at, post, edge: .004f);
            FarBankContact(body, at, post);
            CivicMember(frame, new(postX, high - .338f, front + .60f), new(.065f, .62f, .065f),
                new Basis(Vector3.Right, -.75f), .003f);
            var rear = Mathf.Min(Foot(postX, front + .17f), shelf - .1f);
            CivicMember(frame, new(postX, (rear + shelf) * .5f, front + .17f),
                new(.08f, shelf - rear, .08f));
            CivicMember(frame, new(postX, shelf - .118f, front + .49f), new(.084f, .106f, .736f));
        }
        CivicMember(frame, new(x, high - .24f, front + .801f), new(w, .11f, .08f));
        CivicMember(dairy ? steel : wood, new(x, shelf - .035f, front + .494f), new(w, .07f, .794f), edge: .005f);
        FarBankContact(body, new(x, shelf - .035f, front + .494f), new(w, .07f, .794f));

        if (forestry)
        {
            // Stickers between sawn boards let the stock dry. Alternate shorter
            // and longer stacks on the same pair of bearers under the shed.
            for (var layer = 0; layer < 9; layer++)
            {
                var y = shelf + layer * .126f;
                foreach (var gap in new[] { -.72f, .72f })
                    CivicMember(paint, new(x + gap, y + .021f, front + .454f), new(.052f, .042f, .586f));
                for (var row = 0; row < 3; row++)
                {
                    var cut = ((layer * 5 + row * 3) % 7) * .053f;
                    CivicMember(wood, new(x + cut * .34f, y + .084f, front + .248f + row * .193f),
                        new(2.135f - cut, .084f, .178f), edge: .004f);
                }
            }
            FarBankContact(body, new(x, shelf + .567f, front + .444f), new(2.135f, 1.134f, .58f));
            return;
        }

        if (dairy)
        {
            // Rolled foot, taper, short neck and sealed cap. One shared lathe
            // and one draw for all cans. Hand loops and clamps use the iron batch.
            var can = RuralPropGeometry.Lathe("far-bank-milk-churn",
                [new(.169f, 0), new(.182f, .008f), new(.182f, .034f), new(.167f, .04f),
                 new(.167f, .394f), new(.173f, .4f), new(.173f, .423f), new(.163f, .433f),
                 new(.107f, .51f), new(.107f, .567f), new(.122f, .573f), new(.122f, .6f),
                 new(.109f, .606f), new(.001f, .606f)], 20);
            var cans = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = can, InstanceCount = 3 };
            for (var i = 0; i < cans.InstanceCount; i++)
            {
                var at = new Vector3(x + (i - 1) * .572f, shelf, front + (i == 1 ? .391f : .568f));
                cans.SetInstanceTransform(i, new Transform3D(Basis.Identity, at));
                CivicMember(steel, at + new Vector3(0, .619f, 0), new(.29f, .026f, .035f), edge: .004f);
                foreach (var side in new[] { -1f, 1f })
                {
                    foreach (var level in new[] { .331f, .42f })
                        CivicMember(steel, at + new Vector3(side * .193f, level, 0), new(.07f, .018f, .024f));
                    CivicMember(steel, at + new Vector3(side * .224f, .375f, 0), new(.018f, .096f, .024f));
                }
                FarBankContact(body, at + Vector3.Up * .30f, new(.36f, .6f, .36f));
            }
            building.AddChild(new MultiMeshInstance3D
            {
                Name = "DairyCanRack", Multimesh = cans, MaterialOverride = RuralPropMaterials.Surface("zinc", "d3dadd"),
                VisibilityRangeEnd = 54f, VisibilityRangeEndMargin = 5f
            });
            return;
        }

        // Two stacks of slatted bread trays. Recessed grips in the end boards
        // leave actual gaps between the carry rail and the bottom.
        for (var stack = 0; stack < 2; stack++)
        {
            var centre = x + (stack == 0 ? -.38f : .38f);
            var count = stack == 0 ? 3 : 1;
            for (var row = 0; row < count; row++)
            {
                var at = new Vector3(centre, shelf + .175f * row, front + .49f);
                CivicMember(wood, at + Vector3.Up * .014f, new(.654f, .028f, .508f));
                foreach (var sign in new[] { -1f, 1f })
                {
                    CivicMember(wood, at + new Vector3(sign * .31f, .101f, 0), new(.034f, .147f, .508f));
                    var face = at + new Vector3(0, 0, sign * .235f);
                    CivicMember(wood, face + Vector3.Up * .055f, new(.586f, .054f, .038f));
                    CivicMember(wood, face + Vector3.Up * .154f, new(.586f, .042f, .038f), edge: .004f);
                }
            }
            FarBankContact(body, new(centre, shelf + .0875f * count, front + .49f), new(.654f, .175f * count, .508f));
        }
    }
}
