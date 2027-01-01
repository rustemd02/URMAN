using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    // The print has a low, broken line of green between the three bare trunks.
    // Keep that second plane behind the photograph and leave the way to the
    // fallen tree open. Beyond the passage, the same growth frames the clearing.
    private static void BuildSnowboundWoodland(Node3D forest, Mesh pine, IEnumerable<Vector2> roots,
        Func<Vector2, float> routeDistance, Func<Vector2, float, bool> nearPhoto, Vector3 entry, Vector2[] turn)
    {
        var bounds = pine.GetAabb();
        var corner = bounds.Position.Abs().Max(bounds.End.Abs());
        var radius = new Vector2(corner.X, corner.Z).Length();
        var snow = new StandardMaterial3D
        {
            AlbedoTexture = LoadTexture(FreshSnowTexturePath), VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, RenderPriority = -2,
            Roughness = .98f, MetallicSpecular = .04f
        };
        var straw = new StandardMaterial3D { AlbedoColor = new("947250"), Roughness = 1, MetallicSpecular = .04f };
        using var stalk = new CylinderMesh { Height = 1, BottomRadius = 1, TopRadius = .38f, RadialSegments = 4,
            Rings = 0, CapTop = false, CapBottom = false };
        using var ear = new SphereMesh { Radius = 1, Height = 2, RadialSegments = 5, Rings = 2 };
        var entrance = new Vector2(entry.X, entry.Z);
        var encounter = ForestExitRouteNodes[0];
        var positions = new List<Vector2>(roots);
        float Clearance(Vector2 p)
        {
            float distance = routeDistance(p);
            void KeepPath(Vector2 a, Vector2 b) =>
                distance = Mathf.Min(distance, p.DistanceTo(Geometry2D.GetClosestPointToSegment(p, a, b)));
            KeepPath(MainSpawnRouteF11, entrance);
            for (var i = 1; i < turn.Length; i++) KeepPath(turn[i - 1], turn[i]);
            KeepPath(turn[^1], encounter);
            return distance;
        }

        void Grove(string name, Vector2 centre, int seed, (float X, float Z, float Height)[] openings)
        {
            var random = new Random(seed);
            float Range(float min, float max) => Mathf.Lerp(min, max, random.NextSingle());
            var poses = new List<Transform3D>();
            using var drifts = new SurfaceTool();
            using var grass = new SurfaceTool();
            drifts.Begin(Mesh.PrimitiveType.Triangles);
            drifts.SetSmoothGroup(0);
            grass.Begin(Mesh.PrimitiveType.Triangles);
            int vertices = 0, sprays = 0;
            void Vertex(Vector2 p, float lift, float shade, float alpha)
            {
                drifts.SetColor(new(.94f * shade, .97f * shade, .91f * shade, alpha));
                drifts.SetUV(new Vector2(p.X, -p.Y) / 8f);
                drifts.AddVertex(new(p.X, ForestGroundHeight(p.X, p.Y) + lift, p.Y));
                vertices++;
            }
            void Drift(Vector2 basePoint, float span, bool tussock = false)
            {
                // Wind packs a short high lip against the tree and combs out
                // the lee in the same direction as the folds in the snow shader.
                const int spokes = 12;
                var start = vertices;
                var wind = new Vector2(-.941f, .339f).Rotated(Range(-.43f, .43f));
                var height = Range(.105f, .205f) * span;
                Vertex(basePoint, .025f, tussock ? .78f : .33f, .96f);
                for (int i = 0; i < spokes; i++)
                {
                    var ray = Vector2.FromAngle(i * Mathf.Tau / spokes);
                    var lee = .5f + .5f * ray.Dot(wind);
                    var reach = ray * (span * (.74f + .66f * lee) * Range(.85f, 1.06f));
                    var lip = height * (.49f + .51f * lee) * Range(.80f, 1.12f);
                    Vertex(basePoint + reach * .29f, lip * .68f, .60f, .95f);
                    Vertex(basePoint + reach * .57f, lip, .94f, .85f);
                    Vertex(basePoint + reach, .014f, 1, 0);
                }
                for (int i = 0; i < spokes; i++)
                {
                    int a = start + 1 + i * 3, b = start + 1 + (i + 1) % spokes * 3;
                    drifts.AddIndex(start); drifts.AddIndex(a); drifts.AddIndex(b);
                    for (int j = 0; j < 2; j++, a++, b++)
                    {
                        drifts.AddIndex(a); drifts.AddIndex(a + 1); drifts.AddIndex(b + 1);
                        drifts.AddIndex(a); drifts.AddIndex(b + 1); drifts.AddIndex(b);
                    }
                }
                if (!tussock && random.NextSingle() > .54f) return;
                var patch = basePoint + wind.Rotated(Range(-1.6f, 1.6f)) * (span * .70f);
                var h = Range(.25f, .53f);
                for (int i = 0; i < 7; i++)
                {
                    var splay = Vector2.FromAngle(i * 2.4f);
                    var p = patch + splay * Range(.02f, .18f);
                    var foot = new Vector3(p.X, ForestGroundHeight(p.X, p.Y) - .04f, p.Y);
                    var lean = wind * .22f + splay * Range(.11f, .61f);
                    var stem = new Vector3(lean.X, 1, lean.Y) * (h * Range(.7f, 1.28f));
                    var basis = new Basis(new Quaternion(Vector3.Up, stem.Normalized()));
                    grass.AppendFrom(stalk, 0, new(basis.ScaledLocal(new(.009f, stem.Length(), .009f)), foot + stem * .5f));
                    if (i % 3 != 0)
                        grass.AppendFrom(ear, 0, new(basis.ScaledLocal(new(.012f, .046f, .012f)), foot + stem));
                }
                sprays++;
            }

            foreach (var (x, z, height) in openings)
            {
                if (GraphicsQuality.Low && height < 1.24f) continue;
                var p = new Vector2(x, z);
                // The imported lower third is a bare adult bole. Bury it to
                // settle the lowest loaded sprays just into the powder.
                var scale = height / (bounds.Size.Y * .67f);
                var width = scale * Range(.81f, 1.09f);
                var extent = width * radius;
                var room = Clearance(p) - ForestStandingLaneHalfWidth;
                if (room < extent || nearPhoto(p, extent)
                    || positions.Exists(root => root.DistanceSquaredTo(p) < .74f * .74f)) continue;
                var turnTree = new Basis(Vector3.Up, Range(0, Mathf.Tau));
                var y = ForestGroundHeight(x, z) - (bounds.Position.Y + bounds.Size.Y * .33f) * scale;
                poses.Add(new(turnTree.ScaledLocal(new(width, scale, width)), new(x, y, z)));
                Drift(p, Mathf.Min(room * .65f, .52f + height * .32f));
            }
            // The six boot impressions sit between two low tufts, breaking
            // up the edge of the clearing without planting over the photograph.
            if (centre.DistanceSquaredTo(MainSpawnRouteF10) < 24f * 24f)
            {
                Drift(new(2.4f, 40.5f), .69f, true);
                Drift(new(-3.2f, 40.3f), .97f, true);
                Drift(new(-2.6f, 41.1f), .51f, true);
            }
            foreach (var root in positions)
            {
                if (root.DistanceSquaredTo(centre) > 24f * 24f) continue;
                var room = Clearance(root) - ForestStandingLaneHalfWidth;
                if (room < .92f || room > 14f || root.DistanceSquaredTo(encounter) < 25f) continue;
                Drift(root, Mathf.Min(room * .65f, Range(.92f, 1.68f)));
            }
            var grove = new Node3D { Name = name };
            forest.AddChild(grove);
            PublishPines(grove, "YoungPines", pine, poses, 62f);
            void Publish(string part, SurfaceTool surface, Material material) =>
                grove.AddChild(new MeshInstance3D
                {
                    Name = part, Mesh = surface.Commit(), MaterialOverride = material, VisibilityRangeEnd = 62f,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
            if (vertices > 0) { drifts.GenerateNormals(); Publish("WindSlips", drifts, snow); }
            if (sprays > 0) Publish("WinterGrass", grass, straw);
        }

        Grove("ForestPrintEdge", new(9, 48), 511, [
            (-6.3f, 40.1f, 1.35f), (-7, 40.9f, .75f), (-9.7f, 45, 2.65f),
            (-8.98f, 44.1f, 1.1f), (-5.1f, 51, 2.5f), (-3.9f, 50.8f, .89f),
            (-1.6f, 55, 1.46f), (2, 52.3f, 2.3f), (3.3f, 51.2f, 1.18f),
            (7, 54, 3.13f), (7.9f, 52.6f, 1.1f), (9.6f, 52.9f, .8f),
            (11, 36, 2.1f), (11.8f, 36.5f, 1.06f), (15.8f, 40.2f, 2.74f),
            (12.5f, 56.8f, 1.45f), (21.5f, 53.1f, 2.42f), (22.4f, 54.5f, 1.2f),
            (14.2f, 61.2f, 2.1f), (16.1f, 61.9f, .86f), (27, 58.2f, 1.86f),
            // From F10, two overlapping shoulders behind the three bare trunks.
            // Feather out at the birch and keep the sunlit left fork to F12 clear.
            (8.7f, 58.8f, 4.1f), (6.7f, 56.3f, 6.4f), (4.4f, 54.9f, 3.8f),
            (3.3f, 61.5f, 7.9f), (1.3f, 57.6f, 5.2f),
            (-2.8f, 55.8f, 4.4f), (-4.6f, 59.3f, 7.2f), (-6.7f, 54.6f, 5.5f),
            (-8.9f, 57.1f, 6.3f), (-10.2f, 53.1f, 3.7f),
            // Turn behind the arch. From F11 this places the white fork against
            // low branches, with a second glimpse of the field between clumps.
            (-12.8f, 50.1f, 4.2f), (-16.5f, 47.8f, 6.7f),
            (-13.6f, 43.1f, 7.8f), (-16.8f, 41.3f, 5.8f), (-11.6f, 40.2f, 4.6f),
            (-14.4f, 37.6f, 3.8f), (-17.2f, 35.4f, 6.1f)
        ]);
        Grove("OldRootEdge", new(108, 139), 723, [
            (98, 130.3f, 2.6f), (99.5f, 130.6f, 1.12f), (109.3f, 127.5f, 1.82f),
            (110.9f, 129, .94f), (101.5f, 136.5f, 2.4f), (102.5f, 135.9f, 1.34f),
            (112.6f, 136.2f, 2.03f), (114, 137, .85f), (104, 146.6f, 3.15f),
            (105.6f, 145.8f, 1.33f), (106.8f, 147.1f, .76f), (120.1f, 143.5f, 2.31f),
            (120.9f, 145.2f, 1.33f), (110.5f, 155.3f, 2.1f), (111.8f, 155.9f, .84f),
            (124.4f, 151.7f, 2.88f), (123.5f, 152.8f, 1.2f)
        ]);
    }

    private void BuildForestExitTrail()
    {
        if (!VillageSeason.Winter || _forestVisual is not { } forest) return;
        var trail = new Node3D { Name = "HollowToClearing" };
        trail.SetMeta("presentationOnly", true);
        forest.AddChild(trail);

        var start = ForestExitRouteNodes[0];
        var turn = ForestExitRouteNodes[1];
        var exit = ForestExitRouteNodes[2];
        var first = start.DirectionTo(turn);
        var last = turn.DirectionTo(exit);
        var bend = start.DistanceTo(turn);
        var length = bend + turn.DistanceTo(exit);
        // Continue through the crossing plane. The last few metres share its
        // exact axis so following the prints also crosses the exit trigger.
        var end = length + 1.65f;
        Vector2 Centre(float d)
        {
            var p = d < bend ? start + first * d : turn + last * (d - bend);
            var side = d < bend ? new Vector2(first.Y, -first.X) : new Vector2(last.Y, -last.X);
            var wander = .15f * Mathf.Sin(.41f * d) + .065f * Mathf.Sin(1.05f * d);
            return p + side * (wander * TerrainSmoothStep(0, 2, Mathf.Abs(d - bend))
                * TerrainSmoothStep(2, 6, length - d));
        }

        // The F15 hollow fades out within 2 m of the route. Keep the whole
        // cross-section on that protected snow, with only soft raised edges.
        using var snow = new SurfaceTool();
        snow.Begin(Mesh.PrimitiveType.Triangles);
        using var rng = new RandomNumberGenerator { Seed = 0x463136 };
        const int stride = 9;
        int rows = Mathf.CeilToInt(end / .32f);
        for (var row = 0; row <= rows; row++)
        {
            var d = row * end / rows;
            var p = Centre(d);
            var forward = Centre(d - .25f).DirectionTo(Centre(d + .25f));
            var side = new Vector2(forward.Y, -forward.X);
            var width = .64f + .10f * Mathf.Sin(.78f * d) + rng.RandfRange(-.045f, .045f);
            var fade = TerrainSmoothStep(0, 1.35f, d) * TerrainSmoothStep(0, .85f, end - d);
            var worn = rng.RandfRange(.80f, 1f);
            void Point(float offset, float rise, Color pigment)
            {
                var at = p + side * offset;
                pigment.A *= fade;
                snow.SetColor(pigment);
                snow.SetUV(new(offset * .64f, d * .48f));
                snow.AddVertex(new(at.X, ForestGroundHeight(at.X, at.Y) + .008f + rise * fade, at.Y));
            }
            void Edge(float sign, bool outer)
            {
                if (outer) Point(sign * (width + rng.RandfRange(.36f, .61f)), 0, new(.95f, .98f, 1f, 0));
                else
                {
                    var powder = .5f + .5f * Mathf.Sin(.84f * d + 2.3f * sign);
                    Point(sign * (width + rng.RandfRange(.04f, .16f)), .018f + .072f * powder,
                        new(.95f, .98f, 1f, .50f + .32f * powder));
                }
            }
            Edge(-1, true);
            Edge(-1, false);
            Point(-width * .84f, .012f, new(.48f, .59f, .67f, .62f));
            Point(-width * .39f, 0, new(.25f, .34f, .42f, worn));
            Point(0, .003f, new(.36f, .46f, .54f, .74f));
            Point(width * .39f, 0, new(.26f, .35f, .43f, worn));
            Point(width * .84f, .012f, new(.47f, .55f, .64f, .65f));
            Edge(1, false);
            Edge(1, true);
            if (row == 0) continue;
            for (int col = 0; col < stride - 1; col++)
            {
                int a = (row - 1) * stride + col;
                snow.AddIndex(a); snow.AddIndex(a + 1); snow.AddIndex(a + stride);
                snow.AddIndex(a + 1); snow.AddIndex(a + 1 + stride); snow.AddIndex(a + stride);
            }
        }
        snow.GenerateNormals();
        trail.AddChild(new MeshInstance3D
        {
            Name = "PackedSnow", Mesh = snow.Commit(),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = LoadTexture(TrampledSnowTexturePath), VertexColorUseAsAlbedo = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, RenderPriority = -1,
                Roughness = .95f, MetallicSpecular = .06f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // Wind has filled some of these old prints. They are static and never
        // participate in the prologue's moving footsteps or sound cues.
        var soles = new List<Transform3D>();
        var foot = 1f;
        for (var d = .76f; d < end - .45f; d += rng.RandfRange(.57f, .76f))
        {
            foot = -foot;
            if (d < length - 3 && rng.Randf() < .18f) continue;
            var forward = Centre(d - .14f).DirectionTo(Centre(d + .14f));
            var p = Centre(d) + new Vector2(forward.Y, -forward.X) * (foot * rng.RandfRange(.105f, .16f));
            var facing = new Vector3(forward.X, 0, forward.Y).Rotated(Vector3.Up, foot * rng.RandfRange(.055f, .16f));
            soles.Add(new(Basis.LookingAt(facing, Vector3.Up), new(p.X, ForestGroundHeight(p.X, p.Y) + .021f, p.Y)));
        }
        AddBootPrints(trail, soles, false);
        FrameForestExit(forest, trail, exit, last);
    }

    private static void FrameForestExit(Node3D forest, Node3D trail, Vector2 exit, Vector2 forward)
    {
        // Reuse the young-pine tier. Fill only gaps in the existing clumps,
        // keeping even the widest crown outside the standing corridor.
        Mesh? pine = null;
        var roots = new List<Vector2>();
        foreach (var node in forest.FindChildren("PrologueForest_WinterLightPineCell_*", "MultiMeshInstance3D", false, false))
        {
            var cell = (MultiMeshInstance3D)node;
            pine ??= cell.Multimesh.Mesh;
            var origin = new Vector2(cell.Position.X, cell.Position.Z);
            if (origin.DistanceSquaredTo(exit) > 32f * 32f) continue;
            var trees = cell.Multimesh;
            for (var i = 0; i < trees.InstanceCount; i++)
            {
                var local = trees.GetInstanceTransform(i).Origin;
                roots.Add(origin + new Vector2(local.X, local.Z));
            }
        }
        if (pine is null) return;
        var bounds = pine.GetAabb();
        var corner = bounds.Position.Abs().Max(bounds.End.Abs());
        var radius = new Vector2(corner.X, corner.Z).Length();
        var side = new Vector2(forward.Y, -forward.X);
        var poses = new List<Transform3D>();
        foreach (var (along, across, height, yaw) in new[]
                 { (-5.1f, 4.65f, 6.4f, .9f), (-1.6f, -3.75f, 7.8f, 2.2f),
                   (.75f, 3.2f, 4.6f, 4.7f), (3.3f, -4.7f, 5.2f, 3.1f) })
        {
            var point = exit + forward * along + side * across;
            if (roots.Exists(root => root.DistanceSquaredTo(point) < 2.9f * 2.9f)) continue;
            var scale = height / bounds.Size.Y;
            var width = Mathf.Min(.76f * scale, (Mathf.Abs(across) - ForestStandingLaneHalfWidth - .35f) / radius);
            var y = ForestGroundHeight(point.X, point.Y) - bounds.Position.Y * scale - .065f;
            poses.Add(new(new Basis(Vector3.Up, yaw) * Basis.FromScale(new(width, scale, width)), new(point.X, y, point.Y)));
            roots.Add(point);
        }
        PublishPines(trail, "ClearingPines", pine, poses);
    }

    private static void PublishPines(Node3D owner, string name, Mesh pine, List<Transform3D> poses, float range = 0)
    {
        if (poses.Count == 0) return;
        var group = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = pine, InstanceCount = poses.Count };
        for (var i = 0; i < poses.Count; i++) group.SetInstanceTransform(i, poses[i]);
        owner.AddChild(new MultiMeshInstance3D { Name = name, Multimesh = group, VisibilityRangeEnd = range,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = .25f });
    }
}
