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
            // Sample each nine-point cross section once. The draw mesh and
            // the foot support share the same triangles without a GPU readback.
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var uv2 = new List<Vector2>();
            var indices = new List<int>();
            var local = GlobalTransform.AffineInverse();
            var walked = 0f;
            void Triangle(int a, int b, int c)
            {
                var n = (vertices[c] - vertices[a]).Cross(vertices[b] - vertices[a]);
                normals[a] += n; normals[b] += n; normals[c] += n;
                indices.Add(a); indices.Add(b); indices.Add(c);
            }
            // VIS-078: the path is a trodden channel, not a decal on the snow. Its floor
            // stays ~1 cm over the ground and dishes only slightly; the snow kicked out of
            // it forms a soft rounded lip either side (crest 3.5–5.5 cm, by route) that
            // falls by smoothstep to the untouched snow 0.3–0.45 m beyond the floor edge,
            // with no vertical face anywhere. The shoulder width wanders a little along the
            // route (stable per id) so the edge is never a ruled line.
            var hash = TimberHomeStyle.StableHash(id);
            var crest = VillageSeason.Winter ? .035f + .02f * (hash % 100) / 100f : .012f;
            var shoulder = VillageSeason.Winter ? .30f + .15f * (hash / 100 % 100) / 100f : .14f;
            var phase = (hash % 628) / 100f;
            const float floorY = .010f, outerY = -.004f;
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
            // Both spans use the same end section, including the snow lip.
            // Short turns cannot grow spikes beyond 1.5 times the path width.
            var routeLength = 0f;
            var joints = new Vector3[path.Length];
            Vector3 previousSide = Vector3.Zero;
            int previousEnd = 0;
            for (int i = 1; i < path.Length; i++)
            {
                var delta = path[i] - path[i-1];
                var side = new Vector3(delta.Z, 0, -delta.X);
                var length = side.Length();
                if (length < .01f) continue;
                routeLength += length;
                side /= length;
                var bisector = (previousSide + side).Normalized();
                var joint = bisector == Vector3.Zero ? side : bisector / Mathf.Max(2f/3f, bisector.Dot(side));
                for (int j = previousEnd; j < i; j++) joints[j] = joint;
                joints[i] = previousSide = side;
                previousEnd = i;
            }
            for (var segment = 0; segment < path.Length - 1; segment++)
            {
                var a = path[segment]; var b = path[segment + 1];
                var flat = new Vector2(b.X - a.X, b.Z - a.Z);
                if (flat.LengthSquared() < .0001f) continue;
                var count = Mathf.Max(1, Mathf.CeilToInt(flat.Length() / .45f));
                var segmentStart = walked;
                var segmentLength = flat.Length();
                void Vertex(float t, int column)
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
                    var across = joints[segment].Lerp(joints[segment+1], t);
                    var p = a.Lerp(b, t) + across * lateral;
                    // Blend the lip into the verge before the path reaches the lane.
                    // Keep the verified route and its snow exclusion corridor intact.
                    var clearance = StreetClearance(p);
                    var rise = Mathf.Lerp(-.018f, Height(lateral, half, width),
                        Mathf.SmoothStep(-.30f, .22f, clearance));
                    p.Y = AgentBAct1HeightField.CollisionGround(p.X, p.Z) + rise;
                    vertices.Add(local * p);
                    normals.Add(Vector3.Zero);
                    uv.Add(new((lateral / half + 1) * .5f, along));
                    if (!VillageSeason.Winter) uv2.Add(new(clearance, routeLength - along));
                }
                int Row(float t)
                {
                    int start = vertices.Count;
                    for (int column = -4; column <= 4; column++) Vertex(t, column);
                    return start;
                }
                int lastSection = -2, previousRow = -1;
                for (var i = 0; i < count; i++)
                {
                    var t0 = i / (float)count; var t1 = (i + 1) / (float)count;
                    var centre = a.Lerp(b, (t0 + t1) * .5f);
                    if (StreetClearance(centre) < -1.32f) continue;
                    var ground = AgentBAct1HeightField.CollisionGround(centre.X, centre.Z);
                    // Do not paint a terrain strip over a raised porch, tread,
                    // interior floor or bridge which owns its own surface.
                    if (Mathf.Abs(centre.Y - .035f - ground) > .12f) continue;
                    int start = lastSection == i - 1 ? previousRow : Row(t0);
                    int end = Row(t1);
                    for (int j = 0; j < 8; j++)
                    {
                        Triangle(start+j, end+j+1, end+j);
                        Triangle(start+j, start+j+1, end+j+1);
                    }
                    previousRow = end;
                    lastSection = i;
                }
                walked += segmentLength;
            }
            if (indices.Count == 0) continue;
            for (int i = 0; i < normals.Count; i++) normals[i] = normals[i].Normalized();
            using var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
            if (uv2.Count > 0) arrays[(int)Mesh.ArrayType.TexUV2] = uv2.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
            var surface = new ArrayMesh();
            surface.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            var mesh = new MeshInstance3D { Name = "WinterPath_" + id, Mesh = surface,
                MaterialOverride = VillageSeason.Winter ? PainterlyMaterialLibrary.ForPath("c9cdcd")
                    : (_warmFootpath ??= CompactedSoil(true)),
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
            NpcStreets.AddIndexed(mesh.GlobalTransform, vertices, indices, id);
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

    private static void BuildNorthWinterRoads(Node3D core)
    {
        var root = new Node3D { Name = "NorthContinuousWinterRoads" };
        core.AddChild(root);
        root.SetMeta("supportOwner", nameof(AgentBAct1HeightField));
        root.SetMeta("surfacePolicy", "continuous metre UV road ribbons, sampled against actual collision ground; no independent collision slab");
        var lane = new MeshInstance3D { Name = "Main", Mesh = StreetSurface(Transform3D.Identity, true, AgentBAct1HeightField.TerrainFaces),
            MaterialOverride = PainterlyMaterialLibrary.ForColor("c2c8c9", "snow_road") };
        root.AddChild(lane);
        NpcWalkSurface.For(root)?.Add(lane, NorthLaneSupport);
    }
}
