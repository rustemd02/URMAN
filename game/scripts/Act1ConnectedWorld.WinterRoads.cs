using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private readonly List<string> _retiredWinterPaths = new();
    private readonly Dictionary<string, MeshInstance3D> _winterAccessMeshes = new(StringComparer.Ordinal);
    // The revision is a pure function of the verified path array, and committing a
    // route stores a freshly built array (Compact returns a new Vector3[]), so the
    // array instance identifies its own contents. Remembering that instance lets an
    // unchanged route skip rebuilding its revision string on every later attach:
    // each published address walks every already verified route, so this removes an
    // O(routes x points) string build and its garbage from every publication.
    private readonly Dictionary<string, (Vector3[] Path, string Revision)> _winterAccessRevisions = new(StringComparer.Ordinal);

    // The physical audit owns the route. A visible path is created only after
    // the standing body and connected street graph have accepted that route.
    private void RefreshVerifiedWinterFootpaths()
    {
        // A verification batch can publish one address at a time. Avoid
        // copying every accepted route on each publication.
        _retiredWinterPaths.Clear();
        foreach (var id in _winterAccessMeshes.Keys)
            if (!_addressVerifiedPaths.ContainsKey(id) || AddressRegistry!.AccessPoints[id].State != "verified")
                _retiredWinterPaths.Add(id);
        foreach (var id in _retiredWinterPaths)
        {
            SnowReliefStandard.RetireCorridors($"winterPath:{id}#");
            NpcStreets.RemovePath(id);
            _winterAccessMeshes[id].QueueFree();
            _winterAccessMeshes.Remove(id);
            _winterAccessRevisions.Remove(id);
        }
        foreach (var (id, path) in _addressVerifiedPaths)
        {
            if (AddressRegistry!.AccessPoints[id].State != "verified") continue;
            if (!_winterAccessRevisions.TryGetValue(id, out var recorded) || !ReferenceEquals(recorded.Path, path))
                _winterAccessRevisions[id] = recorded = (path, string.Join(";", path.Select(point => point.ToString())));
            var revision = recorded.Revision;
            if (_winterAccessMeshes.TryGetValue(id, out var previous))
            {
                if (previous.GetMeta("routeRevision").AsString() == revision) continue;
                NpcStreets.RemovePath(id);
                previous.QueueFree(); _winterAccessMeshes.Remove(id);
                // A re-committed route no longer owns the corridor it published; the next
                // lines publish the new one, so snow relief is never held clear of a path
                // that no longer exists.
                SnowReliefStandard.RetireCorridors($"winterPath:{id}#");
            }
            using var surface = new SurfaceTool(); surface.Begin(Mesh.PrimitiveType.Triangles);
            // Keep the triangle stream only until publication. Asking the new
            // GPU mesh for these faces blocks physics during address checks.
            var vertices = new List<Vector3>();
            var walked = 0f;
            // VIS-078: the path is a trodden channel, not a decal on the snow. Its floor
            // stays ~1 cm over the ground and dishes only slightly; the snow kicked out of
            // it forms a soft rounded lip either side (crest 3.5–5.5 cm, by route) that
            // falls by smoothstep to the untouched snow 0.3–0.45 m beyond the floor edge,
            // with no vertical face anywhere. The shoulder width wanders a little along the
            // route (stable per id) so the edge is never a ruled line.
            var hash = TimberHomeStyle.StableHash(id);
            var crest = .035f + .02f * (hash % 100) / 100f;
            var shoulder = .30f + .15f * (hash / 100 % 100) / 100f;
            var phase = (hash % 628) / 100f;
            const float floorY = .010f, outerY = -.004f;
            var clinicApproach = id is "ACC-ADR-FAP" or "ACC-ADR-H047";
            // Column |k|: 0 centre, 1 floor edge, 2..4 shoulder at 35/70/100 % of its width.
            float Edge(float along, float side) => 1f + .26f * (.6f * Mathf.Sin(along * 1.7f + phase + side * 2.1f)
                + .4f * Mathf.Sin(along * 4.3f + phase * 1.7f - side * 1.3f));
            float Height(float lateralMetres, float half, float width)
            {
                var m = Mathf.Abs(lateralMetres);
                var rim = floorY + (crest - floorY) * .3f;
                if (m <= half) return floorY + (rim - floorY) * Mathf.SmoothStep(0f, 1f, m / half);
                var q = Mathf.Clamp((m - half) / width, 0f, 1f);
                return q < .35f
                    ? Mathf.Lerp(rim, crest, Mathf.SmoothStep(0f, .35f, q))
                    : Mathf.Lerp(crest, outerY, Mathf.SmoothStep(.35f, 1f, q));
            }
            var routeLength = 0f;
            for (var segment = 0; segment < path.Length - 1; segment++)
                routeLength += new Vector2(path[segment + 1].X - path[segment].X, path[segment + 1].Z - path[segment].Z).Length();
            for (var segment = 0; segment < path.Length - 1; segment++)
            {
                var a = path[segment]; var b = path[segment + 1];
                var flat = new Vector2(b.X - a.X, b.Z - a.Z);
                if (flat.LengthSquared() < .0001f) continue;
                var across = new Vector3(flat.Y, 0, -flat.X).Normalized();
                var count = Mathf.Max(1, Mathf.CeilToInt(flat.Length() / .45f));
                var segmentStart = walked;
                var segmentLength = flat.Length();
                (Vector3 Position, float Across) Point(float t, int column)
                {
                    // VIS-012: the last metres before the door are shovelled to a
                    // 1 m working width; the street end stays a 0.64 m trodden line.
                    var along = segmentStart + segmentLength * t;
                    var half = Mathf.Lerp(.32f, .50f, Mathf.SmoothStep(routeLength - 3f, routeLength - 1f, along));
                    var side = Mathf.Sign(column);
                    var width = shoulder * Edge(along, side);
                    var k = Mathf.Abs(column);
                    var metres = k == 0 ? 0f : k == 1 ? half : half + width * (k - 1) / 3f;
                    var lateral = side * metres;
                    var p = a.Lerp(b, t) + across * lateral;
                    return (new(p.X, AgentBAct1HeightField.CollisionGround(p.X, p.Z) + Height(lateral, half, width), p.Z), lateral / half);
                }
                void Vertex(float t, int column)
                {
                    // UV.x beyond 0..1 is the material's fresh-snow side (soft_path_edges).
                    var (position, lateral) = Point(t, column);
                    surface.SetUV(new((lateral + 1) * .5f, walked + flat.Length() * t));
                    var local = ToLocal(position);
                    surface.SetColor(Colors.White); surface.AddVertex(local);
                    vertices.Add(local);
                }
                for (var i = 0; i < count; i++)
                {
                    var t0 = i / (float)count; var t1 = (i + 1) / (float)count;
                    var centre = a.Lerp(b, (t0 + t1) * .5f);
                    // Opposite the clinic both verified walks start on the street axis.
                    // The ploughed surface covers the floor but not the raised lips.
                    // Keep the section straddling the verge and the full audited route.
                    if (clinicApproach && AgentBAct1HeightField.RoadVergeClearance(centre.X, centre.Z)
                        < -segmentLength / (2f * count)) continue;
                    var ground = AgentBAct1HeightField.CollisionGround(centre.X, centre.Z);
                    // Do not paint a terrain strip over a raised porch, tread,
                    // interior floor or bridge which owns its own surface.
                    if (Mathf.Abs(centre.Y - .035f - ground) > .12f) continue;
                    for (var band = -4; band < 4; band++)
                    {
                        var l0 = band; var l1 = band + 1;
                        Vertex(t0, l0); Vertex(t1, l1); Vertex(t1, l0);
                        Vertex(t0, l0); Vertex(t0, l1); Vertex(t1, l1);
                    }
                }
                walked += flat.Length();
            }
            if (vertices.Count == 0) continue;
            surface.GenerateNormals();
            surface.Index();
            var mesh = new MeshInstance3D { Name = "WinterPath_" + id, Mesh = surface.Commit(),
                MaterialOverride = PainterlyMaterialLibrary.ForPath("c9cdcd"),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            mesh.SetMeta("accessId", id); mesh.SetMeta("routeRevision", revision);
            mesh.SetMeta("snowScale", "medium"); // VIS-077 tier: trodden channel with soft lips
            mesh.SetMeta("routeOwner", "AddressAccessVerifier + SettlementGraph");
            // VIS-077: this ribbon is the medium-edge tier of the snow standard — a trodden
            // floor 1 cm over the ground with a 3.5–5.5 cm soft lip, never a flat decal.
            mesh.SetMeta("snowTier", SnowReliefStandard.TierEdge);
            // VIS-079/016: the route is now also a required corridor, so the street banks and
            // the new drifts keep this exact line clear, and SnowTrampleField reads a print
            // inside it as compacted snow rather than as a fresh step.
            if (SnowReliefStandard.PublishPolyline($"winterPath:{id}", path, WinterRouteCorridorHalf) > 0
                && _snowReliefClipped) ReworkStreetSnowBanks();
            AddChild(mesh); _winterAccessMeshes.Add(id, mesh);
            NpcStreets.Add(mesh, id, vertices);
            // The heap is conformed through global transforms, so the path is in the tree first.
            AddShovelHeap(mesh, id, path, routeLength);
        }
    }

    /// <summary>
    /// VIS-012: the snow thrown off the cleared door end lies in one heap beside the
    /// path, 1.6 m short of the door, on whichever side is open ground (not a
    /// building footprint, not a porch or deck). Visual only; it never blocks.
    /// </summary>
    private void AddShovelHeap(Node3D pathMesh, string accessId, Vector3[] path, float routeLength)
    {
        if (!VillageSeason.Winter || routeLength < 3.5f) return;
        var target = routeLength - 1.6f;
        var walked = 0f;
        for (var segment = 0; segment < path.Length - 1; segment++)
        {
            var a = path[segment]; var b = path[segment + 1];
            var flat = new Vector2(b.X - a.X, b.Z - a.Z);
            var length = flat.Length();
            if (length < .01f || walked + length < target) { walked += length; continue; }
            var at = a.Lerp(b, (target - walked) / length);
            var across = new Vector2(flat.Y, -flat.X) / length;
            var pathGround = AgentBAct1HeightField.CollisionGround(at.X, at.Z);
            if (Mathf.Abs(at.Y - .035f - pathGround) > .12f) return;
            var along = flat / length * .6f;
            // Prefer a side by the access id so neighbouring houses do not all
            // throw their snow the same way; fall back to the other side.
            var first = TimberHomeStyle.StableHash(accessId) % 2 == 0 ? 1f : -1f;
            for (int side = 0; side < 2; side++)
            {
                var sign = side == 0 ? first : -first;
                var centre = new Vector2(at.X, at.Z) + across * sign * 1.0f;
                var ground = AgentBAct1HeightField.CollisionGround(centre.X, centre.Y);
                if (Mathf.Abs(ground - pathGround) > .12f) continue;
                if (HeapTouchesBuilding(centre + across * sign * .45f, along)) continue;
                // Near-round footprint: the detail is conformed to the terrain in its
                // own frame, so it is not rotated afterwards.
                var heap = AddYardSnowDetail(pathMesh, "ShovelHeap", new(.85f, .26f, .95f),
                    new Vector3(centre.X, ground, centre.Y), "e4eaee");
                heap.SetMeta("presentationRole", "snow thrown off the shovelled door end of this access path");
                return;
            }
            return;
        }
    }

    private bool HeapTouchesBuilding(Vector2 probe, Vector2 along)
    {
        if (AddressRegistry is not { } registry) return false;
        // Read live footprints: registration may replace a building between paths.
        // Project each edge once for the three original ray-crossing tests.
        var left = probe - along;
        var right = probe + along;
        foreach (var building in registry.Buildings.Values)
        {
            var outline = building.Footprint;
            if (outline.Count < 3) continue;
            var last = outline[outline.Count - 1];
            var previous = new Vector2((float)last.X, (float)last.Z);
            bool middleInside = false, leftInside = false, rightInside = false;
            for (int i = 0; i < outline.Count; i++)
            {
                var p = outline[i];
                var current = new Vector2((float)p.X, (float)p.Z);
                middleInside ^= CrossesSnowFootprint(current, previous, probe);
                leftInside ^= CrossesSnowFootprint(current, previous, left);
                rightInside ^= CrossesSnowFootprint(current, previous, right);
                previous = current;
            }
            if (middleInside || leftInside || rightInside) return true;
        }
        return false;
    }

    private static bool CrossesSnowFootprint(Vector2 a, Vector2 b, Vector2 point) =>
        (a.Y > point.Y) != (b.Y > point.Y)
        && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y + 1e-6f) + a.X;

    private static bool PointInPolygon(Vector2[] polygon, Vector2 point)
    {
        var inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            if (CrossesSnowFootprint(polygon[i], polygon[j], point))
                inside = !inside;
        return inside;
    }

    // A cut is the real footprint of a paved section. A wide road owns its
    // intersection, but never extends beyond its end or into the next apron.
    // The four corners wind clockwise when viewed from above in Godot.
    private sealed class LaneFootprint(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        public readonly Vector2[] Corners = [a, b, c, d];
        public readonly Rect2 Bounds = new Rect2(a, Vector2.Zero).Expand(b).Expand(c).Expand(d);
    }

    private readonly record struct LaneVertex(Vector2 Point, Vector2 UV, float? Ground = null, float Shoulder = 0f)
    {
        public LaneVertex Lerp(LaneVertex b, float weight)
            => new(Point.Lerp(b.Point, weight), UV.Lerp(b.UV, weight), Ground + (b.Ground - Ground) * weight,
                Mathf.Lerp(Shoulder, b.Shoulder, weight));
    }

    private readonly record struct LaneFace(LaneVertex A, LaneVertex B, LaneVertex C)
    {
        public Rect2 Bounds => new Rect2(A.Point, Vector2.Zero).Expand(B.Point).Expand(C.Point);
        public float Area2 => (B.Point - A.Point).Cross(C.Point - A.Point);
    }

    // Both junctions and the terrain use the positive side in XZ. A terrain
    // cut only needs the inside, since the next ground face owns the outside.
    private static int ClipLaneEdge(ReadOnlySpan<LaneVertex> input, Vector2 start, Vector2 direction,
        Span<LaneVertex> inside, Span<LaneVertex> outside, out int discarded)
    {
        var previous = input[^1];
        var dp = direction.Cross(previous.Point - start);
        var kept = 0;
        discarded = 0;
        foreach (var vertex in input)
        {
            var dv = direction.Cross(vertex.Point - start);
            if ((dp < 0 && dv > 0) || (dp > 0 && dv < 0))
            {
                var joint = previous.Lerp(vertex, dp / (dp - dv));
                inside[kept++] = joint;
                if (!outside.IsEmpty) outside[discarded++] = joint;
            }
            if (dv >= 0f) inside[kept++] = vertex;
            if (dv <= 0f && !outside.IsEmpty) outside[discarded++] = vertex;
            previous = vertex;
            dp = dv;
        }
        return kept;
    }

    // At a junction publish the outside piece and carry just the inside
    // to the next edge. The final inside piece is already paved.
    private static void SubtractLane(LaneFace face, LaneFootprint cut, List<LaneFace> visible)
    {
        if (!face.Bounds.Intersects(cut.Bounds)) { visible.Add(face); return; }
        var corners = cut.Corners;
        var partial = false;
        for (var edge = 0; edge < 4; edge++)
        {
            var a = corners[edge];
            var d = corners[(edge + 1) % 4] - a;
            float Distance(Vector2 p) => d.Cross(p - a);
            var da = Distance(face.A.Point);
            var db = Distance(face.B.Point);
            var dc = Distance(face.C.Point);
            if (da <= 0f && db <= 0f && dc <= 0f) { visible.Add(face); return; }
            partial |= da < 0f || db < 0f || dc < 0f;
        }
        if (!partial) return;

        // A triangle clipped by four half-planes has at most seven corners.
        Span<LaneVertex> input = stackalloc LaneVertex[8];
        Span<LaneVertex> inside = stackalloc LaneVertex[8];
        Span<LaneVertex> outside = stackalloc LaneVertex[8];
        input[0] = face.A; input[1] = face.B; input[2] = face.C;
        var n = 3;
        for (var edge = 0; edge < 4 && n >= 3; edge++)
        {
            var start = corners[edge];
            var direction = corners[(edge + 1) % 4] - start;
            var kept = ClipLaneEdge(input[..n], start, direction, inside, outside, out var discarded);
            for (var i = 2; i < discarded; i++)
            {
                var piece = new LaneFace(outside[0], outside[i - 1], outside[i]);
                if (piece.Area2 > .0000001f) visible.Add(piece);
            }
            n = kept;
            inside[..n].CopyTo(input);
        }
    }

    // The mosque entrance is graded twice, with a terrain reset in between.
    // Hold the clipped street faces at that frontage until the second pass.
    // Include the delivery lane between the market and the mosque. Its
    // far shoulder shares the final terrain triangles with the mosque yard.
    private static readonly Rect2 MosqueStreetGrade = new(-3.5f, 37f, 16.5f, 27f);
    private readonly List<Action<Vector3[]>> _pendingMosqueStreets = [];

    private void FinishMosqueStreets(Vector3[] contact, Transform3D toWorld)
    {
        if (_pendingMosqueStreets.Count == 0) return;
        // Include the complete road triangles straddling the perimeter.
        // Room cuts have changed the order of the contact faces, so they
        // can no longer be addressed by the original height-field indices.
        var bounds = MosqueStreetGrade.Grow(AgentBAct1HeightField.Step);
        var frontage = new List<Vector3>();
        for (var i = 0; i < contact.Length; i += 3)
        {
            var a = toWorld * contact[i];
            var b = toWorld * contact[i + 1];
            var c = toWorld * contact[i + 2];
            var face = new Rect2(new(a.X, a.Z), Vector2.Zero).Expand(new(b.X, b.Z)).Expand(new(c.X, c.Z));
            if (!bounds.Intersects(face)) continue;
            frontage.Add(a); frontage.Add(b); frontage.Add(c);
        }
        var street = frontage.ToArray();
        _marketParkingGround = street;
        foreach (var finish in _pendingMosqueStreets) finish(street);
        _pendingMosqueStreets.Clear();
    }

    // Batch the grid in managed memory, with one upload per surface type on each bank.
    private sealed class LaneBatch(Transform3D toLocal, bool foot, Act1ConnectedWorld? gradingWorld = null,
        bool smoothArrival = false)
    {
        private readonly Dictionary<(Vector2 Point, Vector2 UV), int> _index = new();
        private readonly List<Vector3> _positions = [];
        private readonly List<Vector3> _normals = [];
        private readonly List<Vector2> _uv = [];
        private readonly List<Color> _tones = [];
        private readonly List<int> _indices = [];
        private readonly List<LaneFace> _first = new(8);
        private readonly List<LaneFace> _second = new(8);
        private readonly List<LaneFace> _graded = new(8);
        private readonly Dictionary<Vector2, float> _gradeHeights = new();
        private readonly List<(LaneFace Face, float Width)> _frontage = [];
        private readonly List<(int Index, Vector2 Point)>? _arrivalVertices = smoothArrival ? new() : null;

        // Fit the crown through the bend at Tukay 20 as well as the parking apron.
        // Otherwise isolated triangles of fresh snow break through the wheel lane.
        private static readonly Rect2 ArrivalGrade = new(-5.5f, -12f, 11f, 34.5f);

        // Only expose the snow underneath the outer shoulders of Tukay.
        // Reserve a full row either side of a crossing, less for parallel paths.
        public static float TukayShoulder(Vector2 p, Vector2 side, FarBankRoad[] roads)
        {
            if (p.Y < AgentBAct1Layout.FapBranchAxis[0].Y || p.Y > ArrivalGrade.End.Y) return 0f;
            var clear = 1f;
            foreach (var road in roads)
            {
                if (road.FootOnly || road.Id == "main-axis") continue;
                var half = road.Width * .5f;
                for (var i = 1; i < road.Points.Length; i++)
                {
                    var a = road.Points[i - 1];
                    var b = road.Points[i];
                    var gap = SegmentDistance(p, a, b) - half;
                    if (gap > 1.1f) continue;
                    var crossing = Mathf.Abs((b - a).Normalized().Dot(side));
                    var margin = .025f + .41f * crossing;
                    if (gap <= margin) return 0f;
                    clear = Mathf.Min(clear, Mathf.SmoothStep(margin, margin + .07f + .55f * crossing, gap));
                }
            }
            return clear;
        }

        public void Add(LaneFace face, float width, List<LaneFootprint> cuts)
        {
            if (face.Area2 <= .0000001f) return;
            var input = _first;
            var output = _second;
            input.Clear();
            input.Add(face);
            var bounds = face.Bounds;
            foreach (var cut in cuts)
            {
                if (!bounds.Intersects(cut.Bounds)) continue;
                output.Clear();
                foreach (var piece in input) SubtractLane(piece, cut, output);
                if (output.Count == 0) return;
                (input, output) = (output, input);
            }
            var arrival = ArrivalGrade.Intersects(bounds);
            var mosque = gradingWorld is not null && MosqueStreetGrade.Intersects(bounds);
            foreach (var piece in input)
            {
                if (mosque) _frontage.Add((piece, width));
                else if (arrival) FitGrade(piece, width, ArrivalGrade, null);
                else Emit(piece, width);
            }
        }

        private void Emit(LaneFace piece, float width)
        {
            var a = Vertex(piece.A, width);
            var b = Vertex(piece.B, width);
            var c = Vertex(piece.C, width);
            var normal = (_positions[c] - _positions[a]).Cross(_positions[b] - _positions[a]);
            _normals[a] += normal; _normals[b] += normal; _normals[c] += normal;
            _indices.Add(a); _indices.Add(b); _indices.Add(c);
        }

        private float GradeHeight(Vector2 point, Vector3[]? contact)
        {
            if (!_gradeHeights.TryGetValue(point, out var y))
                _gradeHeights[point] = y = contact is null
                    ? AgentBAct1HeightField.CollisionGround(point.X, point.Y)
                    : MosqueTerrainHeight(contact, point.X, point.Y);
            return y;
        }

        // A lane triangle can bridge a dip or cut through a ridge even when
        // all three corners match CollisionGround. Intersect the visible part
        // with each actual terrain triangle, carrying its original UV and
        // linear height to the crossings. Both planes are linear within each
        // resulting polygon, so their largest difference is at a corner.
        private void FitGrade(LaneFace face, float width, Rect2 grade, Vector3[]? contact)
        {
            static Vector2 Flat(Vector3 p) => new(p.X, p.Z);
            var bounds = face.Bounds;
            var a = face.A with { Ground = GradeHeight(face.A.Point, contact) };
            var b = face.B with { Ground = GradeHeight(face.B.Point, contact) };
            var c = face.C with { Ground = GradeHeight(face.C.Point, contact) };
            _graded.Clear();
            var changed = false;
            var area = 0f;
            if (contact is not null) ClipFaces(contact);
            else
            {
                const int step = AgentBAct1HeightField.Step;
                const int columns = AgentBAct1HeightField.GridColumns;
                const int rows = AgentBAct1HeightField.GridRows;
                // Same one-cell margin as CollisionGround for the jittered grid.
                static int Column(float x) => Mathf.FloorToInt((x - AgentBAct1HeightField.MinX) / step);
                static int Row(float z) => Mathf.FloorToInt((z - AgentBAct1HeightField.MinZ) / step);
                var x0 = Math.Max(0, Column(bounds.Position.X) - 1);
                var x1 = Math.Min(columns - 1, Column(bounds.End.X) + 1);
                var z0 = Math.Max(0, Row(bounds.Position.Y) - 1);
                var z1 = Math.Min(rows - 1, Row(bounds.End.Y) + 1);
                var terrain = AgentBAct1HeightField.TerrainFaces;
                for (var z = z0; z <= z1; z++)
                    ClipFaces(terrain.Slice((z * columns + x0) * 6, (x1 - x0 + 1) * 6));
            }
            // Keep the entire original on gentle grades or incomplete grid coverage.
            if (!changed || _graded.Count == 0 || Mathf.Abs(area - face.Area2) > Mathf.Max(.000001f, face.Area2 * .001f))
            {
                Emit(new(a, b, c), width);
                return;
            }
            foreach (var piece in _graded) Emit(piece, width);

            void ClipFaces(ReadOnlySpan<Vector3> terrain)
            {
                Span<LaneVertex> polygon = stackalloc LaneVertex[8];
                Span<LaneVertex> scratch = stackalloc LaneVertex[8];
                for (var index = 0; index < terrain.Length; index += 3)
                {
                    var u = Flat(terrain[index]);
                    var v = Flat(terrain[index + 1]);
                    var w = Flat(terrain[index + 2]);
                    if (!bounds.Intersects(new Rect2(u, Vector2.Zero).Expand(v).Expand(w))) continue;
                    polygon[0] = a; polygon[1] = b; polygon[2] = c;
                    var n = ClipLaneEdge(polygon[..3], u, v - u, scratch, default, out _);
                    if (n < 3) continue;
                    n = ClipLaneEdge(scratch[..n], v, w - v, polygon, default, out _);
                    if (n < 3) continue;
                    n = ClipLaneEdge(polygon[..n], w, u - w, scratch, default, out _);
                    if (n < 3) continue;
                    for (var i = 0; i < n; i++)
                    {
                        var corner = scratch[i];
                        var p = corner.Point;
                        if (p == a.Point || p == b.Point || p == c.Point) continue;
                        // Fade the correction over the outer metre. The same edge
                        // must meet its neighbour even if only one face is split.
                        var inset = (p - grade.Position).Min(grade.End - p);
                        var delta = (GradeHeight(p, contact) - corner.Ground!.Value)
                            * Mathf.SmoothStep(0f, 1f, Mathf.Min(inset.X, inset.Y));
                        if (Mathf.Abs(delta) <= .002f) continue;
                        scratch[i] = corner with { Ground = corner.Ground + delta };
                        changed = true;
                    }
                    for (var i = 2; i < n; i++)
                    {
                        var piece = new LaneFace(scratch[0], scratch[i - 1], scratch[i]);
                        if (piece.Area2 <= .0000001f) continue;
                        area += piece.Area2;
                        _graded.Add(piece);
                    }
                }
            }
        }

        private int Vertex(LaneVertex vertex, float width)
        {
            var key = (vertex.Point, vertex.UV);
            if (_index.TryGetValue(key, out var saved)) return saved;
            var index = _positions.Count;
            _index.Add(key, index);
            var p = vertex.Point;
            var y = vertex.Ground ?? AgentBAct1HeightField.CollisionGround(p.X, p.Y);
            _positions.Add(toLocal * new Vector3(p.X, y + .019f, p.Y));
            _normals.Add(Vector3.Zero);
            if (_arrivalVertices is not null && ArrivalGrade.HasPoint(p)) _arrivalVertices.Add((index, p));
            _uv.Add(vertex.UV);
            if (foot && _arrivalVertices is not null)
            {
                // The path is clipped at the road. Fade its newly cut end as
                // well as the first footprints beside the bus stop.
                var weight = 1f;
                if (ArrivalGrade.HasPoint(p))
                {
                    var road = AgentBAct1Layout.MainRoadAxis;
                    var distance = float.MaxValue;
                    for (int i = 1; i < road.Length; i++)
                        distance = Mathf.Min(distance, SegmentDistance(p, road[i - 1], road[i]));
                    weight = Mathf.SmoothStep(2.25f, 2.73f, distance) * Mathf.SmoothStep(0f, .52f, vertex.UV.Y);
                }
                _tones.Add(new Color(1f, 1f, 1f, weight));
            }
            else if (!foot)
            {
                // Compact wheel lines, a dry centre and broken grass margins.
                var across = Mathf.Abs(vertex.UV.X - .5f) * width;
                var press = 1f - Mathf.SmoothStep(.025f, .22f, Mathf.Abs(across - .76f));
                var edge = Mathf.SmoothStep(width * .32f, width * .5f, across);
                var worn = .85f + .11f * Mathf.Sin(p.X * 1.7f + p.Y * .74f) + .04f * Mathf.Cos(p.Y * 4.12f);
                var weight = 1f - press * worn * (VillageSeason.Autumn ? .41f : .29f);
                var verge = VillageSeason.Winter ? new Color(.93f, .96f, 1f) :
                    VillageSeason.Autumn ? new Color(.75f, .66f, .47f) : new Color(.62f, .82f, .45f);
                var tone = new Color(weight, weight, weight).Lerp(verge, edge * worn);
                tone.A = 1f - vertex.Shoulder;
                _tones.Add(tone);
            }
            return index;
        }

        public void Publish(Node3D owner, string name, Material material, IEnumerable<string> ids)
        {
            if (_frontage.Count == 0 || gradingWorld is null)
            {
                Upload(owner, name, material, ids);
                return;
            }
            gradingWorld._pendingMosqueStreets.Add(contact =>
            {
                foreach (var (face, width) in _frontage) FitGrade(face, width, MosqueStreetGrade, contact);
                Upload(owner, name, material, ids);
            });
        }

        // The fine road and footpath grids expose individual terrain facets at
        // the parking slope. Light both from the same neighbourhood of snow,
        // keeping the exact clipped surface for footsteps and NPCs.
        private void DressArrivalSnow()
        {
            if (_arrivalVertices is not { Count: > 0 }) return;
            const float reach = 1.6f;
            var normalBasis = toLocal.Basis.Inverse().Transposed();
            static float Height(float x, float z) => AgentBAct1HeightField.CollisionGround(x, z);
            foreach (var (index, p) in _arrivalVertices)
            {
                var gradient = new Vector3(Height(p.X - reach, p.Y) - Height(p.X + reach, p.Y),
                    2f * reach, Height(p.X, p.Y - reach) - Height(p.X, p.Y + reach));
                var inset = (p - ArrivalGrade.Position).Min(ArrivalGrade.End - p);
                var blend = Mathf.SmoothStep(0f, 1f, Mathf.Min(inset.X, inset.Y));
                _normals[index] = _normals[index].Lerp((normalBasis * gradient).Normalized(), blend).Normalized();
            }
        }

        private void Upload(Node3D owner, string name, Material material, IEnumerable<string> ids)
        {
            if (_indices.Count == 0) return;
            for (var i = 0; i < _normals.Count; i++) _normals[i] = _normals[i].Normalized();
            DressArrivalSnow();
            using var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _positions.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = _uv.ToArray();
            if (_tones.Count > 0) arrays[(int)Mesh.ArrayType.Color] = _tones.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = _indices.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            var lane = new MeshInstance3D
            {
                Name = name, Mesh = mesh, MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            lane.SetMeta("roadIds", string.Join("|", ids));
            lane.SetMeta("surfaceOwner", nameof(AgentBAct1HeightField));
            owner.AddChild(lane);
            NpcWalkSurface.For(owner)?.AddIndexed(lane.GlobalTransform, _positions, _indices);
        }
    }

    private static void DrawVillageLanes(Node3D owner, string prefix, IEnumerable<FarBankRoad> source)
    {
        var toLocal = owner.GlobalTransform.AffineInverse();
        // Only the open district builds its lanes before the mosque. The
        // canteen and later yards already have their own surveyed elevations.
        var openPart = prefix == "OpenPartStreet_";
        var gradingWorld = openPart ? owner.GetParent()?.GetParent() as Act1ConnectedWorld : null;
        var smoothArrival = openPart && VillageSeason.Winter;
        var walks = new LaneBatch(toLocal, foot: true, gradingWorld, smoothArrival);
        var street = new LaneBatch(toLocal, foot: false, gradingWorld);
        static bool Asphalt(FarBankRoad road) => !VillageSeason.Winter && road.Id == "main-axis";
        var main = new LaneBatch(toLocal, foot: false, gradingWorld, smoothArrival);
        var lanes = new LaneBatch(toLocal, foot: false, gradingWorld);
        var roads = source.OrderBy(road => road.FootOnly).ThenByDescending(road => road.Width)
            .ThenBy(road => road.Id, StringComparer.Ordinal).ToArray();
        var r = AgentBAct1Layout.PlazaRect;
        var paved = new List<LaneFootprint>
        {
            new(new(r.X0, r.Z0), new(r.X1, r.Z0), new(r.X1, r.Z1), new(r.X0, r.Z1))
        };
        var cuts = new List<LaneFootprint>();
        foreach (var road in roads)
        {
            var batch = Asphalt(road) ? street : road.FootOnly ? walks : road.Width >= 3.5f ? main : lanes;
            var points = road.Points;
            var sides = LaneMiterOffsets(road, roads);
            var half = road.Width * .5f;
            var snowShoulder = smoothArrival && road.Id == "main-axis";
            // Put samples at the wheel tracks, independently of street width.
            // A narrow path only needs a centre, two banks and two shoulders.
            float[] across = road.FootOnly ? [-half, -half * .5f, 0, half * .5f, half]
                : [-half, -.99f, -.76f, -.53f, 0f, .53f, .76f, .99f, half];
            if (half <= .99f && !road.FootOnly)
                across = [-half, -half * .75f, -half * .5f, 0, half * .5f, half * .75f, half];

            var previous = new LaneVertex[across.Length];
            var next = new LaneVertex[across.Length];
            var walked = 0f;
            void Row(LaneVertex[] row, Vector2 centre, Vector2 side, float along)
            {
                for (var k = 0; k < row.Length; k++)
                {
                    var point = centre + side * across[k];
                    var shoulder = snowShoulder && (k == 0 || k == row.Length - 1)
                        ? LaneBatch.TukayShoulder(point, side, roads) : 0f;
                    row[k] = new(point, new(.5f + across[k] / road.Width, along), Shoulder: shoulder);
                }
            }

            Row(previous, points[0], sides[0], 0);
            for (var i = 1; i < points.Length; i++)
            {
                var start = points[i - 1];
                var end = points[i];
                var length = start.DistanceTo(end);
                if (length < .0001f) continue;
                var footprint = new LaneFootprint(previous[0].Point, previous[^1].Point,
                    end + sides[i] * half, end - sides[i] * half);
                cuts.Clear();
                foreach (var other in paved)
                    if (footprint.Bounds.Intersects(other.Bounds)) cuts.Add(other);
                var count = Mathf.Max(1, Mathf.CeilToInt(length / .4f));
                for (var section = 1; section <= count; section++)
                {
                    if (section == count) Row(next, end, sides[i], walked + length);
                    else
                    {
                        var t = section / (float)count;
                        Row(next, start.Lerp(end, t), sides[i - 1].Lerp(sides[i], t), walked + t * length);
                    }
                    for (var k = 1; k < next.Length; k++)
                    {
                        batch.Add(new(previous[k - 1], previous[k], next[k - 1]), road.Width, cuts);
                        batch.Add(new(previous[k], next[k], next[k - 1]), road.Width, cuts);
                    }
                    (previous, next) = (next, previous);
                }
                paved.Add(footprint);
                walked += length;
            }
        }
        walks.Publish(owner, prefix + "Union_Walk", smoothArrival
                ? PainterlyMaterialLibrary.ForTukaySnow(foot: true) : PainterlyMaterialLibrary.ForPath("cbd3d8"),
            roads.Where(r => r.FootOnly).Select(r => r.Id));
        if (roads.Any(Asphalt)) street.Publish(owner, prefix + "MainStreet", MainStreetPavement(), ["main-axis"]);
        main.Publish(owner, prefix + "Union_Carriageway", smoothArrival
                ? PainterlyMaterialLibrary.ForTukaySnow(foot: false) : PainterlyMaterialLibrary.ForColor("cdd6dd", "snow_road"),
            roads.Where(r => !r.FootOnly && r.Width >= 3.5f && !Asphalt(r)).Select(r => r.Id));
        lanes.Publish(owner, prefix + "Union_Lane", PainterlyMaterialLibrary.ForColor("bec8cf", "snow_road"),
            roads.Where(r => !r.FootOnly && r.Width < 3.5f).Select(r => r.Id));
    }

    // At the change of width both street sections and the parking apron
    // need the same bisector. Independent square caps leave a wedge of snow.
    private static Vector2[] LaneMiterOffsets(FarBankRoad road, FarBankRoad[] roads)
    {
        var points = road.Points;
        if (road.Id == "east-lane-market"
            && Array.Find(roads, r => r.Id == "east-lane")?.Points is { Length: > 1 } next
            && points[^1].IsEqualApprox(next[0]))
            return LaneMiterOffsets(points, after: next[1]);
        if (road.Id == "east-lane"
            && Array.Find(roads, r => r.Id == "east-lane-market")?.Points is { Length: > 1 } previous
            && points[0].IsEqualApprox(previous[^1]))
            return LaneMiterOffsets(points, before: previous[^2]);
        return LaneMiterOffsets(points);
    }

    private static Vector2[] LaneMiterOffsets(Vector2[] points, Vector2? before = null, Vector2? after = null)
    {
        var sides = new Vector2[points.Length];
        var closed = points.Length > 2 && points[0].IsEqualApprox(points[^1]);
        for (var index = 0; index < points.Length; index++)
        {
            var point = points[index];
            var previous = index == 0 ? (closed ? points[^2] : before ?? point) : points[index - 1];
            var next = index == points.Length - 1 ? (closed ? points[1] : after ?? point) : points[index + 1];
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
}
