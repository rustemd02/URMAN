using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W04Controller
{
    private void BuildCommonUphillRidge()
    {
        // Two wooded shoulders, with a lower, open saddle above the C03 frame.
        // Fade the flanks into the river panorama at the shared Z = -10 seam.
        static float Rise(float x, float z)
        {
            var outside = Mathf.Max(Mathf.Abs(x) - GroundMaxX, z - GroundMaxZ);
            if (outside <= 0f || z <= GroundMinZ) return 0f;
            float Hill(float cx, float cz, float width, float depth)
            {
                var u = (x - cx) / width;
                var v = (z - cz) / depth;
                return Mathf.Exp(-u * u - v * v);
            }
            var hills = 23f * Hill(82, 241, 62, 42) + 17f * Hill(-93, 229, 76, 35)
                + 11f * Hill(-19, 266, 59, 29) + 18f * Hill(159, 92, 46, 83)
                + 12f * Hill(-143, 59, 33, 54) + 19f * Hill(-173, 168, 51, 65);
            return Mathf.SmoothStep(0f, 29f, outside) * Mathf.SmoothStep(GroundMinZ, 34f, z)
                * (hills + 1.3f * Mathf.Sin(x * .084f + z * .041f) * Mathf.Cos(z * .093f - x * .027f));
        }
        static float Height(float x, float z) => CommonGroundHeightAt(x, z) + Rise(x, z);

        using var field = new SurfaceTool();
        field.Begin(Mesh.PrimitiveType.Triangles);
        var points = new Dictionary<Vector2I, int>();
        int Vertex(int x, int z)
        {
            var key = new Vector2I(x, z);
            if (points.TryGetValue(key, out var index)) return index;
            index = points.Count;
            points.Add(key, index);
            var dx = Height(x - .2f, z) - Height(x + .2f, z);
            var dz = Height(x, z - .2f) - Height(x, z + .2f);
            var colour = CommonGroundColor(x, z);
            field.SetColor(colour.Lerp(new Color(.19f, .34f, .25f), Mathf.SmoothStep(0f, 18f, Rise(x, z)) * .78f));
            field.SetNormal(new Vector3(dx, .4f, dz).Normalized());
            field.SetUV(new Vector2(x, z));
            field.AddVertex(new Vector3(x, Height(x, z), z));
            return index;
        }
        void Face(int a, int b, int c)
        {
            field.AddIndex(a); field.AddIndex(b); field.AddIndex(c);
        }

        // The apron uses 3 x 4 m cells. Fan the boundary triangles to every
        // metre of the original meadow, including both corners of the summit.
        for (int z = (int)GroundMinZ; z < 290; z += 4)
        for (int x = -216; x < 216; x += 3)
        {
            if (z < GroundMaxZ && x >= GroundMinX && x < GroundMaxX) continue;
            var a = Vertex(x, z);
            var d = Vertex(x + 3, z + 4);
            var west = x + 3 == GroundMinX && z < GroundMaxZ;
            var east = x == GroundMaxX && z < GroundMaxZ;
            var crest = z == GroundMaxZ && x >= GroundMinX && x < GroundMaxX;
            if (east)
                for (int j = 0; j < 4; j++) Face(Vertex(x, z + j), d, Vertex(x, z + j + 1));
            else Face(a, d, Vertex(x, z + 4));
            if (west)
                for (int j = 0; j < 4; j++) Face(a, Vertex(x + 3, z + j), Vertex(x + 3, z + j + 1));
            else if (crest)
                for (int j = 0; j < 3; j++) Face(Vertex(x + j, z), Vertex(x + j + 1, z), d);
            else Face(a, Vertex(x + 3, z), d);
        }
        _world.AddChild(new MeshInstance3D
        {
            Name = "UphillPastures", Mesh = field.Commit(),
            MaterialOverride = _world.GetNode<MeshInstance3D>(CommonGroundSurfaceName).MaterialOverride,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var leaves = _world.GetNodeOrNull<MultiMeshInstance3D>("C00BankBirch/SummerSprays")?.Multimesh.Mesh
            ?? Act1ConnectedWorld.ForestLeafCluster();
        var wood = new CylinderMesh
        {
            Height = 1f, BottomRadius = 1f, TopRadius = .24f, RadialSegments = 5, Rings = 0,
            CapTop = false, CapBottom = false, Material = new StandardMaterial3D
            { AlbedoColor = new Color("665341"), Roughness = .96f }
        };
        var stems = new List<Transform3D>();
        var sprays = new List<Transform3D>();
        var planted = new HashSet<Vector2I>();
        var random = new Random(41037);
        float Range(float low, float high) => Mathf.Lerp(low, high, random.NextSingle());
        void Stem(Vector3 a, Vector3 b, float radius)
        {
            var turn = new Basis(new Quaternion(Vector3.Up, a.DirectionTo(b)));
            stems.Add(new(turn.ScaledLocal(new(radius, a.DistanceTo(b), radius)), (a + b) * .5f));
        }
        void Grove(Vector2 start, Vector2 end, int count, float height, float depth)
        {
            var inward = start.DirectionTo(end).Orthogonal();
            for (int i = 0; i < count; i++)
            {
                var t = (i + random.NextSingle()) / count;
                var site = start.Lerp(end, t) + inward * Range(-depth, depth);
                // Root the stem at a rendered knot, including on steep slopes.
                int x = 3 * Mathf.RoundToInt(site.X / 3f);
                int z = 4 * Mathf.RoundToInt((site.Y + 10f) / 4f) - 10;
                if (Mathf.Max(Mathf.Abs(x) - GroundMaxX, z - GroundMaxZ) < 8f
                    || !points.ContainsKey(new(x, z)) || !planted.Add(new(x, z))) continue;
                var foot = new Vector3(x, Height(x, z) - .18f, z);
                var h = height * Range(.68f, 1.18f) * (.72f + .28f * Mathf.Sin(t * Mathf.Pi));
                var yaw = Range(0, Mathf.Tau);
                var lean = new Basis(Vector3.Up, yaw).X * (h * .09f);
                var crown = foot + Vector3.Up * (.81f * h) + lean;
                Stem(foot, crown, h * .022f);
                var spread = h * Range(.43f, .69f);
                var forks = GraphicsQuality.Low ? 3 : 4;
                for (int j = 0; j <= forks; j++)
                {
                    var turn = new Basis(Vector3.Up, yaw + j * 2.4f);
                    var centre = crown;
                    if (j > 0)
                    {
                        var joint = foot.Lerp(crown, .25f + j * .075f);
                        centre = joint + turn.X * (.37f * spread) + Vector3.Up * (.21f * h);
                        Stem(joint, centre, h * .009f);
                    }
                    sprays.Add(new(turn.ScaledLocal(new(spread, h * .48f, spread * .9f)), centre));
                }
            }
        }
        void Publish(string side)
        {
            void Batch(string name, Mesh mesh, List<Transform3D> poses)
            {
                var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = mesh, InstanceCount = poses.Count };
                for (int i = 0; i < poses.Count; i++) batch.SetInstanceTransform(i, poses[i]);
                _world.AddChild(new MultiMeshInstance3D { Name = side + name, Multimesh = batch,
                    ExtraCullMargin = .35f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
                poses.Clear();
            }
            Batch("Stems", wood, stems);
            Batch("Crowns", leaves, sprays);
        }

        // The front stands trail off into low scrub. Distant crowns cross
        // their gaps at a different speed as the player climbs the footpath.
        Grove(new(-111, 12), new(-127, 91), 28, 12, 9);
        Grove(new(-103, 79), new(-119, 111), 16, 5, 6);
        Grove(new(-148, 87), new(-165, 202), 39, 14, 11);
        Grove(new(-112, 149), new(-101, 193), 18, 9, 8);
        Publish("WestRidge");
        Grove(new(137, 8), new(159, 119), 38, 13, 12);
        Grove(new(99, 44), new(112, 91), 19, 8, 6);
        Grove(new(119, 111), new(101, 177), 24, 12, 9);
        Grove(new(108, 157), new(112, 196), 15, 5, 8);
        Publish("EastRidge");
        Grove(new(-157, 206), new(-54, 236), 42, 13, 10);
        Grove(new(-88, 212), new(-18, 204), 23, 8, 6);
        Grove(new(-47, 261), new(42, 255), 29, 9, 9);
        Grove(new(21, 212), new(108, 222), 36, 11, 12);
        Grove(new(50, 239), new(146, 216), 39, 15, 13);
        Publish("Summit");

        // On the bank the tops hide the porch, but not the roof. From the
        // hill the line of sight to the sill passes above the whole thicket.
        void Spray(float x, float z, float y, float width, float height)
        {
            var centre = new Vector3(x, y, z);
            var foot = new Vector3(x + Range(-.28f, .28f), CommonGroundHeightAt(x, z) - .08f, z);
            Stem(foot, centre, .032f);
            var turn = new Basis(Vector3.Up, Range(0, Mathf.Tau));
            sprays.Add(new(turn.ScaledLocal(new(width, height, width * .78f)), centre));
        }
        Spray(-.86f, -8.7f, 1.39f, 1.72f, 1.52f);
        Spray(-.16f, -8.9f, .99f, 1.35f, 1.56f);
        Spray(-1.39f, -8.53f, .77f, 1.28f, 1.32f);
        foreach (var x in new[] { -12f, -9.7f, -8.5f, -1.6f, -.8f, -.18f, .54f, 3.9f, 5.3f })
        {
            var z = Range(-9.4f, -8.1f);
            var h = Range(.9f, 1.8f);
            Spray(x, z, CommonGroundHeightAt(x, z) + h * .38f, Range(1.34f, 2.26f), h);
        }
        Publish("NearBank");
    }
}
