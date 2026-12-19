using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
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
        if (poses.Count == 0) return;
        var group = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = pine, InstanceCount = poses.Count };
        for (var i = 0; i < poses.Count; i++) group.SetInstanceTransform(i, poses[i]);
        trail.AddChild(new MultiMeshInstance3D { Name = "ClearingPines", Multimesh = group,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = .25f });
    }
}
