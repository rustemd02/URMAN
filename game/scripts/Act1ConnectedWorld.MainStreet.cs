using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // The imported ribbon turns east beyond Z=40, across today's square.
    // Replace it before NPC registration. Keep the same node and support owner.
    private static void AlignMainStreet(AgentBAct1ExteriorLayer layer)
    {
        var road = layer.GetNode<MeshInstance3D>("AgentB_TerrainRoadKit/URMAN_AgentB_TerrainRoadKit/Road_Main");
        var mesh = StreetSurface(road.GlobalTransform.AffineInverse() * layer.GlobalTransform, false, AgentBAct1HeightField.TerrainFaces);
        mesh.SurfaceSetMaterial(0, road.Mesh.SurfaceGetMaterial(0));
        road.Mesh = mesh;
        road.MaterialOverride = PainterlyMaterialLibrary.ForColor("c2c8c9", "snow_road");
    }

    private static readonly Vector2[] StreetAxis =
        AgentBAct1Layout.MainRoadAxis.Concat(AgentBAct1Layout.ZiratRoadAxis.Skip(1)).ToArray();

    private static float StreetWidthAt(Vector2 point) => point.Y < -54 ? 1.9f : 2.25f;

    // Signed metres outside the same boundary used to cut the pavement.
    private static float StreetClearance(Vector3 p)
    {
        for (int i = 1; i < StreetAxis.Length; i++)
        {
            var a = StreetAxis[i-1]; var b = StreetAxis[i];
            if (p.Z > a.Y || p.Z < b.Y) continue;
            float t = Mathf.InverseLerp(a.Y, b.Y, p.Z);
            return Mathf.Abs(p.X - Mathf.Lerp(a.X, b.X, t))
                - Mathf.Lerp(StreetWidthAt(a), StreetWidthAt(b), t);
        }
        return 2f;
    }

    private const string NorthLaneSupport = "north-main-carriageway";

    // Final grading at the square changes the actual triangles after the
    // initial road pass. Reuse those faces for both rendering and shoe contact.
    private void RefitNorthStreet(Vector3[] ground)
    {
        var lane = GetNode<MeshInstance3D>("Act1CoreWorldGreybox/NorthContinuousWinterRoads/Main");
        var local = lane.GlobalTransform.AffineInverse();
        if (local != Transform3D.Identity)
            for (int i = 0; i < ground.Length; i++) ground[i] = local * ground[i];
        lane.Mesh = StreetSurface(Transform3D.Identity, true, ground);
        NpcStreets.RemovePath(NorthLaneSupport);
        NpcStreets.Add(lane, NorthLaneSupport);
    }

    // Resampling heights on a second grid cuts through the jittered diagonals,
    // even at 30 cm spacing. Clip the original triangles to the road instead.
    private static ArrayMesh StreetSurface(Transform3D local, bool north, ReadOnlySpan<Vector3> faces)
    {
        var axis = StreetAxis;
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < faces.Length; i += 3)
        {
            var a = faces[i]; var b = faces[i+1]; var c = faces[i+2];
            var min = a.Min(b).Min(c); var max = a.Max(b).Max(c);
            if (min.X > 3 || max.X < -4 || (north ? max.Z <= 40 : min.Z >= 40)) continue;
            for (int k = 1; k < axis.Length; k++)
            {
                var start = axis[k-1]; var end = axis[k];
                if ((end.Y >= 40) != north || min.Z >= start.Y || max.Z <= end.Y) continue;
                float T(float z) => (z - start.Y) / (end.Y - start.Y);
                float Across(Vector3 p) => p.X - Mathf.Lerp(start.X, end.X, T(p.Z));
                float Width(Vector3 p) => Mathf.Lerp(StreetWidthAt(start), StreetWidthAt(end), T(p.Z));
                var poly = ClipFoundationTriangle([a,b,c], p => start.Y - p.Z);
                poly = ClipFoundationTriangle(poly, p => p.Z - end.Y);
                poly = ClipFoundationTriangle(poly, p => Width(p) - Across(p));
                poly = ClipFoundationTriangle(poly, p => Width(p) + Across(p));
                void Vertex(Vector3 p)
                {
                    tool.SetColor(Colors.White);
                    tool.SetUV(new(2.25f - Across(p), 150 - p.Z));
                    tool.AddVertex(local * (p + Vector3.Up * .012f));
                }
                for (int j = 2; j < poly.Count; j++)
                {
                    if ((poly[j-1]-poly[0]).Cross(poly[j]-poly[0]).LengthSquared() < 1e-12f) continue;
                    Vertex(poly[0]); Vertex(poly[j-1]); Vertex(poly[j]);
                }
            }
        }
        tool.Index();
        tool.GenerateNormals();
        return tool.Commit();
    }

    private ShaderMaterial? _warmFootpath;

    private static ShaderMaterial CompactedSoil(bool footpath, bool apron = true)
    {
        var soil = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_disabled;
            uniform bool footpath;
            uniform bool apron;
            uniform bool autumn;
            varying vec2 ground;
            void vertex() {
                ground = (MODEL_MATRIX * vec4(VERTEX, 1.)).xz;
            }
            """ + RiverNoise + """
            void fragment() {
                float broad = grain(ground*1.54);
                float fleck = grain(ground*10.);
                float grit = grain(ground*43.);
                float side = abs(UV.x*2.-1.);
                float ragged = .48*(broad-.5)+.28*(fleck-.5)+.24*(grit-.5);
                float rim = side + ragged*(footpath ? .96 : .41);
                if (footpath) {
                    // UV2 holds metres outside the road and metres to the door.
                    // Break up the ends of the short apron at each threshold.
                    if (rim > 1.02 || (apron && (UV2.x < .04+ragged*.51 || UV2.y < .13+ragged*.49))) discard;
                } else if (rim > .96) discard;
                float moss = smoothstep(footpath ? .44 : .72,1.,rim);
                float track = footpath ? 0. : 1.-smoothstep(.05,.21,abs(side-.4+ragged*.1));
                float clod = .46*broad+.28*fleck+.26*grit;
                vec3 soil = mix(vec3(.094,.067,.039),vec3(.32,.23,.139),clod);
                vec3 grass = autumn ? vec3(.24,.124,.046) : vec3(.115,.145,.041);
                ALBEDO = mix(soil,grass,moss*.84)*(1.-track*.16)*(autumn ? .7 : 1.);
                ROUGHNESS = autumn ? .64-.19*track : .91;
                SPECULAR = .21;
            }
            """ } };
        soil.SetShaderParameter("footpath", footpath);
        soil.SetShaderParameter("apron", apron);
        soil.SetShaderParameter("autumn", VillageSeason.Autumn);
        return soil;
    }

    private static void DressMainStreet(Node3D core)
    {
        // The baked strip still leads to the old house, across the asphalt.
        // Warm-season approaches are already laid from the current gates.
        core.GetNode<MeshInstance3D>("AgentBExteriorWorld/AgentB_TerrainRoadKit/URMAN_AgentB_TerrainRoadKit/Road_HousePath").Hide();
        var soil = CompactedSoil(false);
        var pathSoil = CompactedSoil(true, false);
        foreach (var lane in core.GetNode<Node3D>("OpenPartStreets").GetChildren().OfType<MeshInstance3D>())
            lane.MaterialOverride = lane.Name.ToString().Contains("walk", StringComparison.Ordinal)
                ? pathSoil : soil;
        var pavement = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_disabled;
            uniform bool autumn;
            varying vec3 at;
            void vertex() {
                at = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz;
            }
            """ + RiverNoise + """
            void fragment() {
                vec2 p = at.xz;
                float scale = max(length(dFdx(p)),length(dFdy(p)));
                float relief = grain(p*1.72);
                float chips = grain(p*13.7);
                float sand = mix(grain(p*64.),.5,smoothstep(.005,.024,scale));
                float aggregate = mix(grain(p*117.),.5,smoothstep(.002,.012,scale));
                float weather = grain(p*vec2(.68,.24) + .23*relief);
                float across = UV.x - 2.25;
                float wander = .14*(grain(vec2(p.y*.19,8.))-.5);
                float track = abs(abs(across+wander)-.79);
                float polish = 1.-smoothstep(.06,.32,track+.085*(chips-.5));
                float margin = abs(across)+.36*(relief-.5)+.19*(chips-.5)+.17*(sand-.5);
                float verge = smoothstep(1.63,2.18,margin);
                float worn = max(smoothstep(139.,148.,p.y+relief*1.7),1.-smoothstep(-54.,-47.,p.y+relief*1.7));
                float dirt = max(verge,smoothstep(.05,.94,worn+.34*(chips-.5)+.24*(sand-.5)));
                vec3 tar = mix(vec3(.039,.046,.054),vec3(.116,.115,.108),weather);
                float mineral = smoothstep(.60,.84,sand*.66+aggregate*.34);
                tar *= (.54+.24*relief+.22*chips+.48*aggregate+.16*sand)*(1.-.24*polish);
                tar += vec3(.064,.061,.055)*mineral;
                // Discontinuous hairline fractures follow stress near the shoulder.
                float fault = grain(p*vec2(.85,.51)+relief*.32+chips*.054+sand*.018);
                float gap = abs(fault-.47);
                float crack = (1.-smoothstep(.003,.012+min(.025,fwidth(fault)),gap))
                    * smoothstep(.52,.75,grain(p*.84))*(1.-smoothstep(.009,.04,scale));
                tar *= 1.-.69*crack;
                vec3 gravel = mix(vec3(.088,.064,.043),vec3(.35,.28,.18),.38*relief+.33*chips+.29*sand);
                float wet = autumn ? .29+.65*smoothstep(.44,.77,weather+.12*polish) : 0.;
                ALBEDO = mix(tar,gravel,dirt)*(1.-wet*.45);
                ROUGHNESS = clamp(mix(.86-.17*polish,.32,wet)+.16*(sand-.5)+.08*dirt,.18,1.);
                SPECULAR = .29;
                NORMAL = normalize(NORMAL + mat3(VIEW_MATRIX)*vec3(aggregate-.5,0.,sand-.5)*.16);
                // Fade into paired ruts beyond the last gate and narrow the
                // gravel approach onto the actual width of the timber ramp.
                float landing = 1.-smoothstep(-87.,-82.,p.y);
                if (landing > 0. && abs(p.x)+.26*(relief-.5)+.12*(chips-.5) > mix(2.4,.74,landing)) discard;
                float meadow = smoothstep(144.,150.,p.y);
                if (margin > 2.20 || meadow > .45+.27*polish+.17*relief+.11*chips) discard;
            }
            """ } };
        pavement.SetShaderParameter("autumn", VillageSeason.Autumn);
        core.GetNode<MeshInstance3D>("AgentBExteriorWorld/AgentB_TerrainRoadKit/URMAN_AgentB_TerrainRoadKit/Road_Main").MaterialOverride = pavement;
        core.GetNode<MeshInstance3D>("NorthContinuousWinterRoads/Main").MaterialOverride = pavement;
    }

    // Road triangles and the jittered ground grid have different diagonals.
    // Split at those diagonals once, after the last terrain grading pass.
    private readonly record struct RoadPoint(Vector2 Xz, Vector2 Uv, Vector2 Secondary, Color Tint)
    {
        public RoadPoint Between(RoadPoint b, float t) =>
            new(Xz.Lerp(b.Xz,t), Uv.Lerp(b.Uv,t), Secondary.Lerp(b.Secondary,t), Tint.Lerp(b.Tint,t));
    }

    private static Vector2 FlatRoadPoint(Vector3 p) => new(p.X, p.Z);
    private static Vector2I RoadCell(Vector2 p) => new(Mathf.FloorToInt(p.X / 2), Mathf.FloorToInt(p.Y / 2));

    private Vector3[] FitVillageStreets()
    {
        var plazaSurface = GetNode<MeshInstance3D>("Act1CoreWorldGreybox/SovkhozSquare/MaidanPaving");
        DressMaidan(plazaSurface);
        NpcStreets.PendingPaving.Add(plazaSurface);
        var contact = GetNode<CollisionShape3D>(
            "Act1CoreWorldGreybox/AgentBExteriorWorld/AgentB_TerrainCollision/AgentB_TerrainFaces");
        var ground = ((ConcavePolygonShape3D)contact.Shape).GetFaces();
        var world = contact.GlobalTransform;
        if (world != Transform3D.Identity)
            for (int i = 0; i < ground.Length; i++) ground[i] = world * ground[i];
        // A compact index for this build only. Reserve cells for the road
        // bounds, allowing one extra cell for the flared entrances to the square.
        var bounds = NpcStreets.PendingPaving.Select(l => l.GlobalTransform * l.Mesh.GetAabb()).ToArray();
        var extent = bounds.Aggregate((a,b) => a.Merge(b));
        var minCell = RoadCell(FlatRoadPoint(extent.Position)) - Vector2I.One;
        var maxCell = RoadCell(FlatRoadPoint(extent.End)) + Vector2I.One;
        int stride = maxCell.X - minCell.X + 1;
        int Cell(int x, int z) => (z - minCell.Y) * stride + x - minCell.X;
        var cells = new List<int>?[stride * (maxCell.Y - minCell.Y + 1)];
        foreach (var box in bounds)
        {
            var lo = RoadCell(FlatRoadPoint(box.Position)) - Vector2I.One;
            var hi = RoadCell(FlatRoadPoint(box.End)) + Vector2I.One;
            for (int z = lo.Y; z <= hi.Y; z++)
            for (int x = lo.X; x <= hi.X; x++)
                cells[Cell(x,z)] ??= new List<int>(12);
        }
        for (int i = 0; i < ground.Length; i += 3)
        {
            var a = FlatRoadPoint(ground[i]);
            var b = FlatRoadPoint(ground[i+1]);
            var c = FlatRoadPoint(ground[i+2]);
            var lo = RoadCell(a.Min(b).Min(c)).Max(minCell);
            var hi = RoadCell(a.Max(b).Max(c)).Min(maxCell);
            for (int z = lo.Y; z <= hi.Y; z++)
            for (int x = lo.X; x <= hi.X; x++)
                cells[Cell(x,z)]?.Add(i);
        }
        var visited = new int[ground.Length / 3];
        int stamp = 0;
        foreach (var lane in NpcStreets.PendingPaving)
        {
            var source = lane.Mesh;
            var isPlaza = lane.Name == "MaidanPaving";
            float lift = isPlaza ? .022f : lane.Name.ToString().Contains("walk", StringComparison.Ordinal) ? .014f : .018f;
            bool snow = VillageSeason.Winter && !isPlaza;
            using var arrays = source.SurfaceGetArrays(0);
            var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            var uv2 = arrays[(int)Mesh.ArrayType.TexUV2].VariantType == Variant.Type.Nil
                ? Array.Empty<Vector2>() : arrays[(int)Mesh.ArrayType.TexUV2].AsVector2Array();
            var colors = arrays[(int)Mesh.ArrayType.Color].VariantType == Variant.Type.Nil
                ? Array.Empty<Color>() : arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            var indices = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil
                ? Array.Empty<int>() : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            if (indices.Length == 0) indices = Enumerable.Range(0,vertices.Length).ToArray();
            var toWorld = lane.GlobalTransform;
            var local = toWorld.AffineInverse();
            var points = new RoadPoint[vertices.Length];
            // Retain the moulded winter shoulder offset over the new base plane.
            // At the square carry the paving to the two drive entries and the walk.
            var plaza = AgentBAct1Layout.PlazaRect;
            var drive = AgentBAct1Layout.PlazaDriveAxis;
            for (int i = 0; i < points.Length; i++)
            {
                var point = toWorld * vertices[i];
                var tex = uv[i];
                if (isPlaza && Mathf.IsEqualApprox(point.X, plaza.X1))
                {
                    float Entry(Vector2 end, float halfWidth) =>
                        1f - Mathf.SmoothStep(halfWidth, halfWidth + 1f, Mathf.Abs(point.Z - end.Y));
                    var reach = Mathf.Max(Entry(AgentBAct1Layout.PlazaWalkAxis[0], 1f),
                        Mathf.Max(Entry(drive[0], 2f), Entry(drive[^1], 2f)));
                    point.X += reach * StreetClearance(point);
                    tex = FlatRoadPoint(point) * .25f;
                }
                var extra = uv2.Length == 0 ? default : uv2[i];
                if (snow) extra.X = Mathf.Clamp(point.Y - AgentBAct1HeightField.CollisionGround(point.X, point.Z), .01f, .11f);
                points[i] = new(FlatRoadPoint(point), tex, extra, colors.Length == 0 ? Colors.White : colors[i]);
            }
            var output = new List<int>(indices.Length);
            var positions = new List<Vector3>(points.Length);
            var normals = new List<Vector3>(points.Length);
            var texture = new List<Vector2>(points.Length);
            var secondary = new List<Vector2>();
            var tones = new List<Color>();
            var remap = new Dictionary<RoadPoint,int>(points.Length);
            int Vertex(RoadPoint v, Vector3 origin, Vector3 n)
            {
                if (remap.TryGetValue(v, out int index)) return index;
                index = positions.Count;
                remap[v] = index;
                var d = v.Xz - FlatRoadPoint(origin);
                float y = origin.Y - (d.X*n.X + d.Y*n.Z)/n.Y;
                positions.Add(local * new Vector3(v.Xz.X, y + (snow ? v.Secondary.X : lift), v.Xz.Y));
                normals.Add(Vector3.Zero);
                texture.Add(v.Uv);
                if (uv2.Length > 0) secondary.Add(v.Secondary);
                if (colors.Length > 0) tones.Add(v.Tint);
                return index;
            }
            var input = new RoadPoint[8];
            var clipped = new RoadPoint[8];
            for (int k = 0; k < indices.Length; k += 3)
            {
                var a = points[indices[k]];
                var b = points[indices[k+1]];
                var c = points[indices[k+2]];
                var min = a.Xz.Min(b.Xz).Min(c.Xz);
                var max = a.Xz.Max(b.Xz).Max(c.Xz);
                var lo = RoadCell(min);
                var hi = RoadCell(max);
                stamp++;
                for (int z = lo.Y; z <= hi.Y; z++)
                for (int x = lo.X; x <= hi.X; x++)
                {
                    if (cells[Cell(x,z)] is not { } faces) continue;
                    foreach (int i in faces)
                    {
                        if (visited[i/3] == stamp) continue;
                        visited[i/3] = stamp;
                        var p = ground[i];
                        var q = ground[i+1];
                        var r = ground[i+2];
                        var low = p.Min(q).Min(r);
                        var high = p.Max(q).Max(r);
                        if (high.X <= min.X || high.Z <= min.Y || low.X >= max.X || low.Z >= max.Y) continue;
                        var n = (r-p).Cross(q-p);
                        if (Mathf.Abs(n.Y) < .000001f) continue;
                        var sign = Mathf.Sign(n.Y);
                        input[0] = a; input[1] = b; input[2] = c;
                        int count = 3;
                        for (int edge = 0; edge < 3 && count >= 3; edge++)
                        {
                            var start = FlatRoadPoint(ground[i+edge]);
                            var delta = FlatRoadPoint(ground[i+(edge+1)%3]) - start;
                            // Most candidates either miss this edge altogether
                            // or need no new vertices. Keep the polygon in place.
                            var prev = input[count-1];
                            float last = sign * delta.Cross(prev.Xz-start);
                            int inside = 0;
                            for (int j = 0; j < count; j++)
                                if (sign * delta.Cross(input[j].Xz-start) >= 0) inside++;
                            if (inside == count) continue;
                            if (inside == 0) { count = 0; break; }
                            int kept = 0;
                            for (int j = 0; j < count; j++)
                            {
                                var next = input[j];
                                float distance = sign * delta.Cross(next.Xz-start);
                                if (last * distance < 0)
                                    clipped[kept++] = prev.Between(next, last/(last-distance));
                                if (distance >= 0) clipped[kept++] = next;
                                prev = next;
                                last = distance;
                            }
                            count = kept;
                            (input,clipped) = (clipped,input);
                        }
                        for (int j = 2; j < count; j++)
                        {
                            var area = (input[j-1].Xz-input[0].Xz).Cross(input[j].Xz-input[0].Xz);
                            if (Mathf.Abs(area) < 1e-8f) continue;
                            int u = Vertex(input[0],p,n), v = Vertex(input[j-1],p,n), w = Vertex(input[j],p,n);
                            if (area < 0) (v,w) = (w,v);
                            var normal = (positions[w]-positions[u]).Cross(positions[v]-positions[u]);
                            normals[u] += normal; normals[v] += normal; normals[w] += normal;
                            output.Add(u); output.Add(v); output.Add(w);
                        }
                    }
                }
            }
            if (output.Count > 0)
            {
                for (int i = 0; i < normals.Count; i++) normals[i] = normals[i].Normalized();
                using var result = new global::Godot.Collections.Array();
                result.Resize((int)Mesh.ArrayType.Max);
                result[(int)Mesh.ArrayType.Vertex] = positions.ToArray();
                result[(int)Mesh.ArrayType.Normal] = normals.ToArray();
                result[(int)Mesh.ArrayType.TexUV] = texture.ToArray();
                if (secondary.Count > 0) result[(int)Mesh.ArrayType.TexUV2] = secondary.ToArray();
                if (tones.Count > 0) result[(int)Mesh.ArrayType.Color] = tones.ToArray();
                result[(int)Mesh.ArrayType.Index] = output.ToArray();
                var mesh = new ArrayMesh();
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, result);
                mesh.SurfaceSetMaterial(0, source.SurfaceGetMaterial(0));
                lane.Mesh = mesh;
                NpcStreets.AddIndexed(toWorld, positions, output);
            }
            else NpcStreets.Add(lane);
        }
        NpcStreets.PendingPaving.Clear();
        return ground;
    }
}
