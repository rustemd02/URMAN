using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    // Both ends of the passage have the same GLB-local break and snow geometry.
    // The world-space snow under the walking ribbon is different at each end.
    private readonly Dictionary<string, Mesh> _rootDetails = new();

    private void DressRootPassage(Node3D visual)
    {
        var trunk = RequireDescendant<MeshInstance3D>(visual, "HeroRoot_Trunk_Center_LOD0");
        var original = (BaseMaterial3D)trunk.Mesh.SurfaceGetMaterial(0);
        var split = (BaseMaterial3D)RequireDescendant<MeshInstance3D>(visual,
            "HeroRoot_Trunk_Center_SplitEndGrain_LOD0").Mesh.SurfaceGetMaterial(0);
        // The last strip of the cylindrical UV unwrap crosses almost four
        // repeats. Align the pine bark and its relief with the fallen local X.
        var bark = (ShaderMaterial)PainterlyMaterialLibrary.PreserveSourceCulling(
            PainterlyMaterialLibrary.ForLocalWoodPiece("cdb79f", Vector3.Zero, "wood_bark"), original).Duplicate();
        bark.SetShaderParameter("texture_scale", new Vector2(.86f, .43f));
        bark.SetShaderParameter("proc_relief_freq", new Vector2(13f, 4f));
        bark.SetShaderParameter("proc_relief", .84f);
        bark.SetShaderParameter("snow_coverage", VillageSeason.Winter ? .81f : 0f);
        bark.SetShaderParameter("snow_settle_band", new Vector2(.58f, .91f));
        var roots = (ShaderMaterial)bark.Duplicate();
        roots.SetShaderParameter("snow_settle_band", new Vector2(.12f, .60f));
        roots.SetShaderParameter("snow_coverage", VillageSeason.Winter ? 1f : 0f);

        // The break has radial UVs. Keep the longitudinal split texture strong
        // only on the splinters, with the wood_cut rings on the exposed end.
        var grain = (ShaderMaterial)PainterlyMaterialLibrary.PreserveSourceCulling(
            PainterlyMaterialLibrary.ForColor("a88b72", "wood_cut", sheltered: true), split).Duplicate();
        grain.SetShaderParameter("albedo_texture", split.AlbedoTexture);
        grain.SetShaderParameter("has_albedo_texture", true);
        grain.SetShaderParameter("authored_uv_texture", true);
        grain.SetShaderParameter("texture_strength", .20f);
        grain.SetShaderParameter("vertex_pigment", true);
        var fibres = (ShaderMaterial)grain.Duplicate();
        fibres.SetShaderParameter("cut_wood_end", false);
        fibres.SetShaderParameter("texture_strength", .84f);
        fibres.SetShaderParameter("proc_relief", .65f);
        fibres.SetShaderParameter("proc_relief_freq", new Vector2(24f, 7f));
        fibres.SetShaderParameter("base_color", new Color("997960"));
        Vector3[]? bole = null;
        foreach (var mesh in Descendants<MeshInstance3D>(visual))
        {
            var name = mesh.Name.ToString();
            if (name.Contains("_SplitEndGrain_", StringComparison.Ordinal))
            {
                if (!_rootDetails.TryGetValue(name, out var end))
                {
                    var boleName = name.Replace("_SplitEndGrain_", "_", StringComparison.Ordinal);
                    var shaft = RequireDescendant<MeshInstance3D>(visual, boleName);
                    _rootDetails[name] = end = RootBreakRim(mesh.Mesh, shaft.Mesh);
                }
                mesh.Mesh = end;
                mesh.MaterialOverride = grain;
            }
            else if (name.Contains("_SplitFibers_", StringComparison.Ordinal))
            {
                if (!_rootDetails.TryGetValue(name, out var splinters))
                    _rootDetails[name] = splinters = SplitRootFibres(mesh.Mesh);
                mesh.Mesh = splinters;
                mesh.MaterialOverride = fibres;
            }
            else if (name.StartsWith("HeroRoot_Trunk_", StringComparison.Ordinal)) mesh.MaterialOverride = bark;
            else if (name.StartsWith("HeroRoot_SnowCap_TrunkCenter_", StringComparison.Ordinal))
            {
                if (!_rootDetails.TryGetValue(name, out var cap))
                    _rootDetails[name] = cap = SettleRootSnow(mesh.Mesh, bole ??= trunk.Mesh.GetFaces());
                mesh.Mesh = cap;
            }
            else if (name.Contains("Buttress", StringComparison.Ordinal)
                || name.Contains("RootPlate", StringComparison.Ordinal)
                || name.EndsWith("_Root_Spur", StringComparison.Ordinal))
            {
                if (name is "HeroRoot_EntryButtress_LOD0" or "HeroRoot_CentralButtress_LOD0" or "HeroRoot_ExitButtress_LOD0")
                    mesh.Mesh = SettleRootButtress(mesh);
                mesh.MaterialOverride = roots;
            }
        }
    }

    // The two copies sit on different grades. Bed the flared rim of each
    // support in its own terrain before the collision mesh is derived.
    private Mesh SettleRootButtress(MeshInstance3D support)
    {
        var source = support.Mesh;
        var toGround = GlobalTransform.AffineInverse() * support.GlobalTransform;
        var bounds = source.GetAabb();
        var centre = bounds.GetCenter();
        var half = bounds.Size * .5f;
        using var arrays = source.SurfaceGetArrays(0);
        var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        for (int i = 0; i < points.Length; i++)
        {
            var relative = (points[i] - centre) / half;
            var radius = new Vector2(relative.X, relative.Z).Length();
            var settle = TerrainSmoothStep(.30f, .83f, radius) * (1f - TerrainSmoothStep(0f, .88f, relative.Y));
            if (settle <= 0f) continue;
            var p = toGround * points[i];
            // Preserve thickness below the lip and leave the crown under the bole intact.
            var bed = ForestGroundHeight(p.X, p.Z) - .05f + Mathf.Min(0f, relative.Y) * .15f;
            points[i].Y -= Mathf.Max(0f, p.Y - bed) * settle;
        }
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        using var reshaped = new ArrayMesh();
        reshaped.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        using var surface = new SurfaceTool();
        surface.CreateFrom(reshaped, 0);
        surface.GenerateNormals();
        surface.SetMaterial(source.SurfaceGetMaterial(0));
        return surface.Commit();
    }

    // Each end and its shaft share a local frame. The last U column of the
    // bark has one matching point per radial spoke, plus the UV seam duplicates.
    private static Mesh RootBreakRim(Mesh source, Mesh shaft)
    {
        using var arrays = source.SurfaceGetArrays(0);
        var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var hub = Vector2.One * .5f;
        var centreIndex = Array.FindIndex(uv, t => t.DistanceSquaredTo(hub) < .000001f);
        if (centreIndex < 0) return source;
        var centre = points[centreIndex];
        using var bark = shaft.SurfaceGetArrays(0);
        var vertices = bark[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var wrap = bark[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var lastU = wrap.Max(t => t.X);
        var rim = Enumerable.Range(0, wrap.Length).Where(i => lastU - wrap[i].X < .005f)
            .Select(i => vertices[i]).Distinct().ToArray();
        // Match directions rather than importer vertex order. The authored
        // rays have five rings at .24, .45, .69, .86 and 1 of their own radius.
        var spokes = Enumerable.Range(0, points.Length).Where(i => i != centreIndex)
            .GroupBy(i => rim.MaxBy(edge => centre.DirectionTo(edge).Dot(points[i] - centre)));
        var tint = new Color[uv.Length];
        Array.Fill(tint, Colors.White);
        foreach (var spoke in spokes)
        {
            var rings = spoke.OrderBy(i => uv[i].DistanceSquaredTo(hub)).ToArray();
            if (rings.Length != 5) return source;
            var inner = rings[2];
            var lip = rings[3];
            var edge = rings[4];
            // Some fourth rings already project beyond the bark. Refit both
            // outer rings together to avoid folding triangles back on themselves.
            const float blend = (.86f - .69f) / (1f - .69f);
            var scale = centre.DistanceTo(spoke.Key) / centre.DistanceTo(points[edge]);
            points[edge] = spoke.Key;
            points[lip] = points[inner].Lerp(spoke.Key, blend);
            uv[edge] = hub + (uv[edge] - hub) * scale;
            uv[lip] = uv[inner].Lerp(uv[edge], blend);
            tint[lip] = new Color(.81f, .74f, .65f);
            tint[edge] = new Color(.22f, .20f, .18f);
        }
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.Color] = tint;
        var result = new ArrayMesh();
        result.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return result;
    }

    // Keep the original cap's footprint. Pull its overhanging edges into the
    // actual upper triangles of the bole, leaving small irregular ridges.
    private static Mesh SettleRootSnow(Mesh source, Vector3[] bole)
    {
        using var arrays = source.SurfaceGetArrays(0);
        var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var bounds = source.GetAabb();
        var centre = bounds.GetCenter();
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            var top = float.NegativeInfinity;
            for (int j = 0; j < bole.Length; j += 3)
            {
                var a = bole[j]; var b = bole[j + 1]; var c = bole[j + 2];
                if (p.X < MathF.Min(a.X, MathF.Min(b.X, c.X)) || p.X > MathF.Max(a.X, MathF.Max(b.X, c.X))
                    || p.Z < MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) || p.Z > MathF.Max(a.Z, MathF.Max(b.Z, c.Z))) continue;
                var det = (b.Z-c.Z)*(a.X-c.X) + (c.X-b.X)*(a.Z-c.Z);
                if (Mathf.Abs(det) < 1e-8f) continue;
                var u = ((b.Z-c.Z)*(p.X-c.X) + (c.X-b.X)*(p.Z-c.Z)) / det;
                var v = ((c.Z-a.Z)*(p.X-c.X) + (a.X-c.X)*(p.Z-c.Z)) / det;
                if (u >= -.00001f && v >= -.00001f && u+v <= 1.00001f)
                    top = Mathf.Max(top, u*a.Y + v*b.Y + (1f-u-v)*c.Y);
            }
            if (!float.IsFinite(top)) continue;
            var cover = (p.Y - centre.Y) * 2f / bounds.Size.Y;
            var drift = .095f + .024f * Mathf.Sin(p.X * 8f + p.Z * 4f) + .019f * Mathf.Cos(p.Z * 14f);
            points[i].Y = Mathf.Min(p.Y, top + drift * cover - .009f);
        }
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        using var reshaped = new ArrayMesh();
        reshaped.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        using var snow = new SurfaceTool();
        snow.CreateFrom(reshaped, 0);
        snow.GenerateNormals();
        snow.SetMaterial(source.SurfaceGetMaterial(0));
        return snow.Commit();
    }

    // Keep the full seam of each paired wedge. The chipped edge tapers
    // within the original prism, with one shared ridge at each strip join.
    private static Mesh SplitRootFibres(Mesh source)
    {
        using var arrays = source.SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var indexData = arrays[(int)Mesh.ArrayType.Index];
        var indices = indexData.VariantType == Variant.Type.Nil ? Array.Empty<int>() : indexData.AsInt32Array();
        var count = indices.Length == 0 ? vertices.Length : indices.Length;
        var pairs = new Dictionary<int, (Vector3 A, Vector3 B, Vector3 Tip)>();
        using var wood = new SurfaceTool();
        wood.Begin(Mesh.PrimitiveType.Triangles);
        int wedges = 0;
        for (int i = 0; i < count; i += 3)
        {
            int a = -1, b = -1, tip = -1;
            for (var k = i; k < i + 3; k++)
            {
                int index = indices.Length == 0 ? k : indices[k];
                if (uv[index].X > .2f) tip = index;
                else if (a < 0) a = index;
                else b = index;
            }
            if (a < 0 || b < 0 || tip < 0 || Mathf.Abs(uv[a].Y - uv[b].Y) < .20f) continue;
            if (uv[a].Y > uv[b].Y) (a, b) = (b, a);
            var key = Mathf.RoundToInt(100f * uv[tip].X);
            if (!pairs.Remove(key, out var face))
            {
                pairs[key] = (vertices[a], vertices[b], vertices[tip]);
                continue;
            }
            wedges++;
            var back = vertices[a] - face.A;
            var length = face.Tip - (face.A + face.B) * .5f;
            var across = face.A.DirectionTo(face.B);
            var along = length.Normalized();
            void Corner(Vector3 v)
            {
                var delta = v - face.A;
                var depth = delta.Dot(along);
                var light = Mathf.Lerp(.57f, 1f, TerrainSmoothStep(0f, .09f, depth));
                wood.SetColor(new Color(light, light, light));
                wood.SetUV(new(delta.Dot(across) * 3f, depth));
                wood.AddVertex(v);
            }
            void Quad(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3)
            {
                if (!v1.IsEqualApprox(v2)) { Corner(v0); Corner(v1); Corner(v2); }
                if (!v0.IsEqualApprox(v3)) { Corner(v0); Corner(v2); Corner(v3); }
            }
            const int strips = 14;
            var phase = key + face.A.Z * 4.7f + face.A.Y * 8.3f;
            var p = face.A;
            var front = p;
            var rear = p + back;
            for (int strip = 1; strip <= strips; strip++)
            {
                var t = strip / (float)strips;
                var q = face.A.Lerp(face.B, t);
                var peak = .24f + .11f * Mathf.Sin(strip * 2.67f + phase)
                    + .07f * Mathf.Sin(strip * 1.15f - phase);
                var reach = (1f - Mathf.Abs(t * 2f - 1f)) * peak;
                var inset = .41f * TerrainSmoothStep(0f, .22f, reach);
                var ridge = q + length * reach;
                var nextFront = ridge + back * inset;
                var nextRear = ridge + back * (1f - inset);
                Quad(p, q, nextFront, front);
                Quad(q + back, p + back, rear, nextRear);
                Quad(front, nextFront, nextRear, rear);
                Quad(q, p, p + back, q + back);
                p = q;
                front = nextFront;
                rear = nextRear;
            }
        }
        if (wedges != 4) return source;
        wood.GenerateNormals();
        return wood.Commit();
    }

    private void BlendRootSnowBank(MeshInstance3D bank)
    {
        var toGround = GlobalTransform.AffineInverse() * bank.GlobalTransform;
        using var arrays = bank.Mesh.SurfaceGetArrays(0);
        var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        // The GLB unwrap measures metres along and across the bank. Its closed
        // sides share the boundary UVs with the lip, even at the two mouths.
        var bounds = new Rect2(uv[0], Vector2.Zero);
        foreach (var t in uv) bounds = bounds.Expand(t);
        var tint = new Color[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            var p = toGround * points[i];
            var lift = p.Y - ForestGroundHeight(p.X, p.Z);
            var edge = (uv[i] - bounds.Position).Min(bounds.End - uv[i]);
            var cover = TerrainSmoothStep(.025f, .18f, lift)
                * TerrainSmoothStep(0f, .55f, edge.X) * TerrainSmoothStep(0f, .46f, edge.Y);
            tint[i] = new(.89f, .93f, .91f, cover);
            uv[i] = new Vector2(p.X, -p.Z) / 8f;
        }
        arrays[(int)Mesh.ArrayType.Color] = tint;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        var snow = new ArrayMesh();
        snow.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        bank.Mesh = snow;
        bank.MaterialOverride = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, AlbedoTexture = LoadTexture(FreshSnowTexturePath),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, RenderPriority = -2,
            Roughness = .98f, MetallicSpecular = .04f
        };
        bank.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
    }

    private void MarkRootWalk(Node3D visual)
    {
        // Both GLB solids already supplied their contact shapes. Let the worn
        // snow below be the only visible track over the continuous forest floor.
        RequireDescendant<MeshInstance3D>(visual, "HeroRoot_WalkRibbon_LOD0").Hide();
        BlendRootSnowBank(RequireDescendant<MeshInstance3D>(visual, "HeroRoot_WashoutBank_West_LOD0"));
        var frame = RequireDescendant<Node3D>(visual, "SpatialLinkFrame");
        var entry = frame.ToLocal(RequireDescendant<Node3D>(visual, "WalkEntry").GlobalPosition);
        var exit = frame.ToLocal(RequireDescendant<Node3D>(visual, "WalkExit").GlobalPosition);
        var toGround = GlobalTransform.AffineInverse() * frame.GlobalTransform;
        Vector3 Centre(float z) => RootPassageRibbonPoint(z < 0 ? entry : exit, Mathf.Abs(z));
        Vector3 Surface(Vector3 p)
        {
            var local = toGround * p;
            p.Y += Mathf.Max(0, ForestGroundHeight(local.X, local.Z) - local.Y);
            return p;
        }
        // The snowfield and the walk ribbon alternately own the higher face.
        // Never paint a straight shortcut through the intervening root plate.
        var trail = new Node3D { Name = "PressedRootTrail" };
        trail.SetMeta("presentationOnly", true);
        frame.AddChild(trail);
        var soles = new List<Transform3D>();
        using var snow = new SurfaceTool();
        snow.Begin(Mesh.PrimitiveType.Triangles);
        var previous = entry;
        float distance = 0, stride = .42f, foot = 1;
        for (var row = 0; row <= 90; row++)
        {
            var z = Mathf.Lerp(entry.Z, exit.Z, row / 90f);
            var point = Centre(z);
            var along = Centre(z + .08f) - Centre(z - .08f);
            var side = Vector3.Up.Cross(along).Normalized();
            distance += previous.DistanceTo(point);
            previous = point;
            var width = .90f + .09f * Mathf.Sin(2.3f * distance) + .05f * Mathf.Sin(5.1f * distance);
            var fade = TerrainSmoothStep(0f, .85f, Mathf.Min(z - entry.Z, exit.Z - z));
            for (var col = 0; col < 5; col++)
            {
                var x = (col - 2) * .5f;
                var offset = x * (width + x * .06f * Mathf.Sin(3.2f * distance));
                snow.SetColor(new(.35f, .45f, .54f, fade * (1f - x * x) * .80f));
                snow.SetUV(new(offset, distance * .53f));
                snow.AddVertex(Surface(point + side * offset) + Vector3.Up * .009f);
                if (row == 0 || col == 0) continue;
                int a = row * 5 + col - 6;
                snow.AddIndex(a); snow.AddIndex(a + 1); snow.AddIndex(a + 5);
                snow.AddIndex(a + 1); snow.AddIndex(a + 6); snow.AddIndex(a + 5);
            }
            if (distance < stride || exit.Z - z < .25f) continue;
            var centre = point + side * (.125f * foot);
            var forward = Surface(centre + along * .5f) - Surface(centre - along * .5f);
            var across = Surface(centre + side * .1f) - Surface(centre - side * .1f);
            var up = forward.Cross(across).Normalized();
            var facing = forward.Normalized().Rotated(up, foot * .09f);
            soles.Add(new(Basis.LookingAt(facing, up), Surface(centre) + Vector3.Up * .021f));
            stride += .64f + .055f * Mathf.Sin(distance * 1.9f);
            foot = -foot;
        }
        snow.GenerateNormals();
        trail.AddChild(new MeshInstance3D
        {
            Name = "WornSnow", Mesh = snow.Commit(),
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true, AlbedoTexture = LoadTexture(TrampledSnowTexturePath),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, RenderPriority = -1,
                Roughness = .98f, MetallicSpecular = .04f
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        AddBootPrints(trail, soles, false);
    }
}
