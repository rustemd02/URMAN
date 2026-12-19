using System;
using System.Collections.Generic;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Limestone and crown profiles follow Tatarica, "Надгробия резные татарские".
    // The grove is a fictional composition. Only the family pair carries gameplay text.
    private static (Node3D Low, Node3D Far) BuildZiratGrove(Node3D root)
    {
        Node3D Row(string side)
        {
            var row = new Node3D { Name = "ZiratAuthoredMarkerGroup" + side };
            root.AddChild(row);
            var stones = new Node3D { Name = "ZiratMarkerGroup_" + side };
            row.AddChild(stones);
            return stones;
        }

        var low = Row("Low");
        var far = Row("Far");
        var limestone = new StandardMaterial3D
        {
            AlbedoTexture = GD.Load<Texture2D>("res://assets/textures/act1/zirat_limestone.png"),
            VertexColorUseAsAlbedo = true, Roughness = .94f
        };
        var arabic = new SystemFont
        {
            FontNames = ["Noto Naskh Arabic", "Geeza Pro", "Traditional Arabic", "Arial", "DejaVu Sans"]
        };
        foreach (var site in ZiratPlotLayout.RelocatedStones)
        {
            var seed = ZiratSeed(site.NodeName);
            var family = site.NodeName is "ZiratMarkerGroup_Low_Marker_00_LOD0" or "ZiratMarkerGroup_Low_Marker_01_LOD0";
            var height = family ? 1.08f : .91f + .36f * ZiratJitter(seed, 1);
            var width = family ? .52f : .38f + .07f * ZiratJitter(seed, 2);
            var stone = new MeshInstance3D
            {
                Name = site.NodeName,
                Mesh = CutKabertash(width, height, family, seed, limestone)
            };
            (site.NodeName.StartsWith("ZiratMarkerGroup_Low", StringComparison.Ordinal) ? low : far).AddChild(stone);
            stone.GlobalPosition = new(site.X, AgentBAct1HeightField.CollisionGround(site.X, site.Z), site.Z);
            // The inscriptions face the aisle. Ordinary stones face along the
            // grave. Local -Z of their enclosures points towards the west.
            stone.RotationDegrees = new(0, (family ? 180f : 270f) - MosqueQiblaBearingDegrees, 0);
            MountZiratNames(stone, width, height, arabic);
            if (VillageSeason.Winter) stone.AddChild(BuildZiratSnowCollar(new(width, .15f), seed));
            if (site.Enclosed) stone.AddChild(BuildZiratGraveFence(stone, seed));
        }

        // Leave the gate sightline and the outside investigation route open.
        // Seen from the gate, the two close trunks split the dark gap in the spruces.
        var trees = new Node3D { Name = "ZiratWoodline" };
        root.AddChild(trees);
        trees.GlobalTransform = Transform3D.Identity;
        AddVisualTree(trees, "GateBirch", new(-10.2f, 0, -85.8f), 9.5f, VegetationStyle.Birch);
        AddVisualTree(trees, "WestBirch", new(-21.7f, 0, -81.8f), 11f, VegetationStyle.Birch);
        AddVisualTree(trees, "OldBirch", new(-17.4f, 0, -76.7f), 8.6f, VegetationStyle.Birch);
        AddVisualTree(trees, "ForkWest", new(-15.3f, 0, -88.9f), 10.2f, VegetationStyle.Birch);
        AddVisualTree(trees, "ForkEast", new(-14.8f, 0, -89.4f), 8.4f, VegetationStyle.Birch);
        foreach (var (x, z, h) in new[] { (-12f, -90.3f, 11f), (-16.8f, -91.2f, 14f),
                     (-20f, -89.8f, 10.7f), (-23.8f, -87.1f, 12.5f), (-25f, -91f, 9.6f) })
            AddVisualTree(trees, $"DarkSpruce{trees.GetChildCount()}", new(x, 0, z), h, VegetationStyle.Conifer, "213932");
        BuildZiratPalisade(root);
        var approach = ZiratPlotLayout.ApproachAxis;
        using var path = new Curve3D();
        foreach (var point in approach) path.AddPoint(new(point.X, 0, point.Y));
        path.AddPoint(ZiratPlotLayout.ReadingStand);
        path.AddPoint(new(-14.6f, 0, -80.91f));
        path.AddPoint(new(-17.7f, 0, -80.63f));
        path.AddPoint(new(-20.3f, 0, -80.97f));
        AddVisualLandformSurface(trees, "ZiratGardenPathRibbon", 1.02f, .015f, path.GetBakedLength(),
            new(0, .012f, 0), "c4cbd0", "snow_trampled", 0f, true, path);
        return (low, far);
    }

    // Surviving name fragments, not complete epitaphs. Chistopol stone 299
    // documents the Latin name on an edge beside an Arabic-script front.
    private static void MountZiratNames(MeshInstance3D stone, float width, float height, Font arabic)
    {
        void Line(string text, bool rtl, bool side = false)
        {
            var font = rtl ? arabic : ThemeDB.FallbackFont;
            const int size = 68;
            var depth = stone.Mesh!.GetAabb().End.Z;
            var available = side ? (depth - .02f) * 1.8f : width * .73f;
            var scale = Mathf.Min(rtl ? .00195f : .00128f,
                available / Mathf.Max(1f, font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X));
            stone.AddChild(new Label3D
            {
                Name = rtl ? "ArabicName" : "LatinName",
                Text = text, Font = font, FontSize = size, PixelSize = scale,
                Language = rtl ? "tt-Arab" : "tt-Latn",
                Position = side ? new(width * .5f + .0015f, height * .54f, 0)
                    : new(0, height * .54f, depth + .0015f),
                RotationDegrees = new(0, side ? 90 : 0, 0),
                Modulate = new Color("342f27"), OutlineSize = 0, DoubleSided = false,
                Shaded = true, VisibilityRangeEnd = 15f
            });
        }
        switch (stone.Name.ToString())
        {
            case "ZiratMarkerGroup_Low_Marker_05_LOD0":
                Line("موسى", true);
                Line("Musa", false, side: true);
                break;
            case "ZiratMarkerGroup_Low_Marker_04_LOD0":
                Line("Sattar", false);
                break;
            case "ZiratMarkerGroup_Far_Marker_03_LOD0":
                Line("مريم", true);
                break;
            case "ZiratMarkerGroup_Far_Marker_04_LOD0":
                Line("ستار", true);
                break;
        }
    }

    private static void BuildZiratPalisade(Node3D root)
    {
        var perimeter = new Node3D { Name = "ZiratGardenFence" };
        root.AddChild(perimeter);
        perimeter.GlobalTransform = Transform3D.Identity;
        // Batch each run. Each plank has its own ground sample, with a narrow
        // gabled cut at the tip and paired continuous rails behind the boards.
        void Run(string name, Vector3 start, Vector3 end)
        {
            using var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            var along = (end - start).Normalized();
            var across = along.Cross(Vector3.Up);
            var basis = new Basis(along, Vector3.Up, across);
            var count = Mathf.RoundToInt(start.DistanceTo(end) / .155f);
            var seed = ZiratSeed(name);
            Vector3 Foot(float t)
            {
                var p = start.Lerp(end, t);
                return new(p.X, AgentBAct1HeightField.CollisionGround(p.X, p.Z), p.Z);
            }
            for (int i = 0; i < count; i++)
            {
                var p = Foot((i + .5f) / count);
                var h = .79f + .047f * ZiratJitter(seed, i);
                ZiratBox(tool, basis, p + Vector3.Up * ((h - .10f) * .5f), new(.109f, h + .10f, .036f), true);
                var tip = p + Vector3.Up * h;
                var roof = basis * new Basis(Vector3.Back, Mathf.Pi * .25f);
                ZiratBox(tool, roof, tip, new(.077f, .077f, .036f), true);
            }
            var spans = Mathf.CeilToInt(start.DistanceTo(end) / 1.7f);
            for (int i = 0; i <= spans; i++)
            {
                var a = Foot((float)i / spans) + across * .065f;
                ZiratBox(tool, basis, a + Vector3.Up * .39f, new(.105f, 1.04f, .095f), true);
                if (i == spans) break;
                var b = Foot((i + 1f) / spans) + across * .065f;
                var rail = (b - a).Normalized();
                foreach (var y in new[] { .22f, .64f })
                    ZiratBox(tool, new Basis(rail, across.Cross(rail), across), (a + b) * .5f + Vector3.Up * y,
                        new(a.DistanceTo(b), .065f, .064f), true);
            }
            tool.SetMaterial(PainterlyMaterialLibrary.ForColor("594e44", "wood"));
            perimeter.AddChild(new MeshInstance3D { Name = name, Mesh = tool.Commit() });
        }
        var ne = ZiratPlotLayout.NorthEastCorner;
        var nw = ZiratPlotLayout.NorthWestCorner;
        var se = ZiratPlotLayout.SouthEastCorner;
        var sw = ZiratPlotLayout.SouthWestCorner;
        Run("North", ne, nw);
        Run("West", nw, sw);
        Run("South", sw, se);
        Run("GateSouth", se, new(se.X, 0, -82.15f));
        Run("GateNorth", new(ne.X, 0, -79.85f), ne);
    }

    private static ArrayMesh CutKabertash(float width, float height, bool family, uint seed, Material material)
    {
        // Sweep a closed, bevelled outline. The flat face remains continuous under all three lines.
        var radius = width * .5f;
        var depth = family ? .078f : .065f + .012f * ZiratJitter(seed, 3);
        var arch = family || seed % 3 == 0;
        var rise = arch ? radius : radius * 1.55f;
        var spring = height - rise;
        var profile = new List<Vector2> { new(-radius, -.09f), new(radius, -.09f) };
        for (var i = 0; i <= 20; i++)
        {
            var t = i / 20f;
            var x = Mathf.Cos(t * Mathf.Pi);
            var u = 1f - Mathf.Abs(x);
            var y = arch ? Mathf.Sin(t * Mathf.Pi) : seed % 3 == 1 ? u : .43f * Mathf.Sqrt(u) + .57f * u * u * u;
            profile.Add(new(x * radius, spring + rise * y));
        }
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        tool.SetMaterial(material);
        var tint = family ? 1f : .77f + ZiratJitter(seed, 4) * .19f;
        void Vertex(Vector3 p, Vector3 normal)
        {
            var shade = tint * Mathf.Lerp(.48f, 1f, Mathf.SmoothStep(0f, .34f, p.Y));
            tool.SetColor(new Color(shade, shade, shade));
            tool.SetNormal(normal);
            var uv = Mathf.Abs(normal.Z) > .5f ? new Vector2(p.X, -p.Y)
                : Mathf.Abs(normal.X) > .7f ? new Vector2(p.Z, -p.Y) : new Vector2(p.X, p.Z);
            tool.SetUV(new Vector2(.5f + ZiratJitter(seed, 5) * .23f, .94f) + uv * .68f);
            tool.AddVertex(p);
        }
        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            if ((b - a).Cross(c - a).Dot(normal) > 0) (b, c) = (c, b);
            Vertex(a, normal); Vertex(b, normal); Vertex(c, normal);
        }
        Vector3 Point(Vector2 p, float z, bool inset) =>
            new(p.X * (inset ? .92f : 1f), p.Y - (inset ? .015f : 0f), z);
        var triangles = Geometry2D.TriangulatePolygon(profile.ToArray());
        foreach (var sign in new[] { -1, 1 })
        {
            var normal = Vector3.Back * sign;
            Vector3 Front(int index) => Point(profile[index], sign * depth, true);
            for (var i = 0; i < triangles.Length; i += 3)
                Face(Front(triangles[i]), Front(triangles[i + 1]), Front(triangles[i + 2]), normal);
            for (var i = 0; i < profile.Count; i++)
            {
                var j = (i + 1) % profile.Count;
                var edge = profile[j] - profile[i];
                var side = new Vector3(edge.Y, -edge.X, 0).Normalized();
                var a = Point(profile[i], sign * (depth - .016f), false);
                var b = Point(profile[j], sign * (depth - .016f), false);
                var bevel = (b - a).Cross(Front(i) - a).Normalized() * sign;
                Face(a, b, Front(i), bevel);
                Face(b, Front(j), Front(i), bevel);
                if (sign < 0) continue;
                var c = new Vector3(b.X, b.Y, -b.Z);
                var d = new Vector3(a.X, a.Y, -a.Z);
                Face(a, b, c, side);
                Face(a, c, d, side);
            }
        }
        return tool.Commit();
    }

    private static uint ZiratSeed(string name)
    {
        var hash = 2166136261u;
        foreach (var character in name) hash = (hash ^ character) * 16777619u;
        return hash;
    }

    private static float ZiratJitter(uint seed, int channel)
    {
        var value = seed ^ (uint)(channel * 0x9E3779B9);
        value ^= value >> 15; value *= 0x2C1B3C6D; value ^= value >> 12; value *= 0x297A2D39; value ^= value >> 15;
        return value / (float)uint.MaxValue * 2f - 1f;
    }

    /// <summary>Soft low snow drift banked round the base of a marker.</summary>
    private static MeshInstance3D BuildZiratSnowCollar(Vector2 footprint, uint seed)
    {
        var snow = new SurfaceTool();
        snow.Begin(Mesh.PrimitiveType.Triangles);
        const int segments = 16;
        var rings = new[] { (Scale: 1.0f, Y: -.06f), (Scale: .78f, Y: .045f), (Scale: .52f, Y: .085f) };
        var radiusX = footprint.X * .5f + .16f;
        var radiusZ = footprint.Y * .5f + .22f;
        Vector3 Ring(int ring, int segment)
        {
            var angle = segment / (float)segments * Mathf.Tau;
            var wobble = 1f + ZiratJitter(seed, 40 + segment) * .12f;
            var scale = rings[ring].Scale * (ring == 0 ? wobble : 1f + (wobble - 1f) * .5f);
            return new Vector3(Mathf.Cos(angle) * radiusX * scale, rings[ring].Y, Mathf.Sin(angle) * radiusZ * scale);
        }
        snow.SetSmoothGroup(0);
        for (var ring = 0; ring < rings.Length - 1; ring++)
        for (var segment = 0; segment < segments; segment++)
        {
            var next = (segment + 1) % segments;
            ZiratQuadAuto(snow, Ring(ring, segment), Ring(ring + 1, segment), Ring(ring + 1, next), Ring(ring, next));
        }
        var top = new Vector3(0f, rings[^1].Y + .01f, 0f);
        for (var segment = 0; segment < segments; segment++)
            ZiratTriangleAuto(snow, Ring(rings.Length - 1, segment), top, Ring(rings.Length - 1, (segment + 1) % segments));
        snow.GenerateNormals();
        snow.SetMaterial(PainterlyMaterialLibrary.ForColor("f1f5f9", "snow_ground"));
        var collar = new MeshInstance3D
        {
            Name = "ZiratMarkerSnowCollar",
            Mesh = snow.Commit(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        collar.SetMeta("visualOnly", true);
        return collar;
    }

    /// <summary>
    /// A low painted picket fence round one quiet grave, its posts seated on
    /// the real terrain. The stone stands at the front end, the plot runs back.
    /// </summary>
    private static MeshInstance3D BuildZiratGraveFence(MeshInstance3D marker, uint seed)
    {
        var fence = new SurfaceTool();
        fence.Begin(Mesh.PrimitiveType.Triangles);
        const float frontZ = .42f, backZ = -1.9f, halfX = .62f;
        float Ground(float x, float z)
        {
            var world = marker.ToGlobal(new Vector3(x, 0f, z));
            var ground = (float)AgentBAct1HeightField.CollisionGround(world.X, world.Z);
            return marker.ToLocal(new Vector3(world.X, ground, world.Z)).Y;
        }
        var corners = new[] { new Vector2(halfX, frontZ), new Vector2(-halfX, frontZ), new Vector2(-halfX, backZ), new Vector2(halfX, backZ) };
        var identity = Basis.Identity;
        for (var side = 0; side < 4; side++)
        {
            var a = corners[side];
            var b = corners[(side + 1) % 4];
            var length = a.DistanceTo(b);
            var groundA = Ground(a.X, a.Y);
            var groundB = Ground(b.X, b.Y);
            ZiratBox(fence, identity, new Vector3(a.X, groundA + .30f, a.Y), new Vector3(.05f, .76f, .05f));
            var pickets = Mathf.Max(2, (int)(length / .18f));
            for (var picket = 1; picket < pickets; picket++)
            {
                var t = picket / (float)pickets;
                var at = a.Lerp(b, t);
                var ground = Mathf.Lerp(groundA, groundB, t);
                var tall = .56f + ZiratJitter(seed, 60 + side * 40 + picket) * .015f;
                ZiratBox(fence, identity, new Vector3(at.X, ground + tall * .5f - .06f, at.Y),
                    new Vector3(side % 2 == 0 ? .016f : .055f, tall, side % 2 == 0 ? .055f : .016f));
            }
            foreach (var railHeight in new[] { .16f, .42f })
            {
                var start = new Vector3(a.X, groundA + railHeight, a.Y);
                var end = new Vector3(b.X, groundB + railHeight, b.Y);
                var direction = (end - start).Normalized();
                var up = Vector3.Up;
                var across = direction.Cross(up).Normalized();
                var railBasis = new Basis(direction, across.Cross(direction).Normalized(), across);
                ZiratBox(fence, railBasis, (start + end) * .5f, new Vector3(start.DistanceTo(end), .04f, .022f), worldCentre: true);
            }
        }
        fence.SetMaterial(PainterlyMaterialLibrary.ForColor(ZiratJitter(seed, 8) > 0 ? "415c61" : "406459",
            ZiratJitter(seed, 8) > 0 ? "wood_painted_blue" : "wood_painted_green"));
        var instance = new MeshInstance3D { Name = "ZiratGraveFence", Mesh = fence.Commit() };
        instance.SetMeta("visualOnly", true);
        instance.SetMeta("culturalPlaceholder", "low painted grave fence; orientation awaits consultant");
        return instance;
    }

    private static void ZiratBox(SurfaceTool tool, Basis basis, Vector3 centre, Vector3 size, bool worldCentre = false)
    {
        var half = size * .5f;
        var origin = worldCentre ? centre : basis * centre;
        Vector3 At(float x, float y, float z) => origin + basis * new Vector3(x * half.X, y * half.Y, z * half.Z);
        var faces = new (Vector3 Normal, Vector3 U, Vector3 V)[]
        {
            (Vector3.Right, Vector3.Back, Vector3.Up), (Vector3.Left, Vector3.Forward, Vector3.Up),
            (Vector3.Up, Vector3.Right, Vector3.Forward), (Vector3.Down, Vector3.Right, Vector3.Back), (Vector3.Back, Vector3.Left, Vector3.Up),
            (Vector3.Forward, Vector3.Right, Vector3.Up)
        };
        foreach (var (normal, u, v) in faces)
        {
            var n = (basis * normal).Normalized();
            var c = normal;
            ZiratQuad(tool, At(c.X - u.X - v.X, c.Y - u.Y - v.Y, c.Z - u.Z - v.Z),
                At(c.X + u.X - v.X, c.Y + u.Y - v.Y, c.Z + u.Z - v.Z),
                At(c.X + u.X + v.X, c.Y + u.Y + v.Y, c.Z + u.Z + v.Z),
                At(c.X - u.X + v.X, c.Y - u.Y + v.Y, c.Z - u.Z + v.Z), n, n, n, n);
        }
    }

    // Quads and triangles are wound to face their given normal, so the
    // painterly shader's default back-face culling keeps every face.
    private static void ZiratQuad(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
    {
        ZiratTriangle(tool, a, b, c, na, nb, nc);
        ZiratTriangle(tool, a, c, d, na, nc, nd);
    }

    private static void ZiratTriangle(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
    {
        // Godot front faces are clockwise seen from outside.
        if ((b - a).Cross(c - a).Dot(na + nb + nc) > 0) (b, c, nb, nc) = (c, b, nc, nb);
        tool.SetNormal(na); tool.AddVertex(a);
        tool.SetNormal(nb); tool.AddVertex(b);
        tool.SetNormal(nc); tool.AddVertex(c);
    }

    private static void ZiratQuadAuto(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        ZiratTriangleAuto(tool, a, b, c);
        ZiratTriangleAuto(tool, a, c, d);
    }

    private static void ZiratTriangleAuto(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c)
    {
        // Snow collar faces point outward/upward from the marker's base.
        var centre = (a + b + c) / 3f;
        var outward = new Vector3(centre.X, Mathf.Max(centre.Y + .2f, .05f), centre.Z);
        if ((b - a).Cross(c - a).Dot(outward) > 0) (b, c) = (c, b);
        tool.AddVertex(a); tool.AddVertex(b); tool.AddVertex(c);
    }
}
