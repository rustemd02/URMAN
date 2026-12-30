using System;
using System.Collections.Generic;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class W01Controller
{
    // At F10 the people in the print face the lens. Their boots leave six
    // depressions, not another walking trail or a new interaction.
    private static void PlaceGroupPrints(Node3D tableau)
    {
        var soles = new List<Transform3D>(6);
        void Pair(float x, float z, float stance, float yaw, float size)
        {
            for (var foot = -1; foot <= 1; foot += 2)
            {
                var p = new Vector2(stance * foot, foot * .038f).Rotated(yaw) + new Vector2(x, z);
                var sole = new Basis(Vector3.Up, -yaw - foot * .13f).Scaled(Vector3.One * size);
                soles.Add(new(sole, new(p.X, ForestGroundHeight(p.X, p.Y) + .014f, p.Y)));
            }
        }
        Pair(.796f, 39.16f, .121f, .25f, 1.05f);
        Pair(-.093f, 38.98f, .128f, -.19f, 1f);
        Pair(-.951f, 39.10f, .114f, -.31f, .91f);
        AddBootPrints(tableau, soles, false);
    }

    internal static void DressPhotoLandmarks(Node3D tableau, Func<float, float, float>? localGround = null)
    {
        // The sweeps contain positions and normals only. Keep the upright world
        // projection, with a lighter pigment under the blue forest skylight.
        var pine = PainterlyMaterialLibrary.ForColor("a4acb5", "bark_pine");
        var winterPrint = localGround is null && VillageSeason.Winter;
        var landmarkPine = localGround is null
            ? PainterlyMaterialLibrary.ForColor(winterPrint ? "91949c" : "c1a083", "bark_pine") : pine;
        var root = PainterlyMaterialLibrary.ForColor("ad9984", "bark_pine");
        var birch = PainterlyMaterialLibrary.ForColor("d8d1c1", "bark_birch_winter");
        var parts = new Dictionary<string, MeshInstance3D>(StringComparer.Ordinal);
        foreach (var mesh in Descendants<MeshInstance3D>(tableau))
        {
            var name = mesh.Name.ToString();
            parts[name] = mesh;
            if (name.StartsWith("PForest_Birch_bark_mark_", StringComparison.Ordinal))
            {
                // These straight rods were authored at fixed Z, off the leaning stems.
                mesh.Visible = false;
                mesh.SetMeta("photoLandmarkDetail", true);
            }
            else if (name.StartsWith("PForest_SplitBirch_", StringComparison.Ordinal)) mesh.MaterialOverride = birch;
            else if (name.StartsWith("PForest_CentralTrunk_", StringComparison.Ordinal)) mesh.MaterialOverride = landmarkPine;
            else if (name.StartsWith("PForest_RootArch_", StringComparison.Ordinal)) mesh.MaterialOverride = root;
            else if (name == "PForest_LowCrossbar") mesh.MaterialOverride = PainterlyMaterialLibrary.ForColor("b39f89", "wood_bark");
        }

        // W01 uses the authored frame. The village has already planted each
        // sweep separately, including the two arms of the same birch.
        float Ground(float x, float z) => localGround?.Invoke(x, z) ?? ForestGroundHeight(x, z);
        float Lift(string id) => localGround is null ? 0f : tableau.ToLocal(parts["PForest_" + id].GlobalPosition).Y;
        var left = Lift("CentralTrunk_left");
        var middle = Lift("CentralTrunk_middle");
        var right = Lift("CentralTrunk_right");
        var birchLeft = Lift("SplitBirch_left_stem");
        var birchRight = Lift("SplitBirch_right_stem");

        using var wood = new SurfaceTool();
        using var snow = new SurfaceTool();
        wood.Begin(Mesh.PrimitiveType.Triangles);
        snow.Begin(Mesh.PrimitiveType.Triangles);
        using var spur = new CylinderMesh { Height = 1, BottomRadius = 1, TopRadius = .36f, RadialSegments = 7, Rings = 0 };
        using var mound = new SphereMesh { Radius = 1, Height = 2, RadialSegments = 9, Rings = 4 };
        var random = new Random(71011);
        float Range(float min, float max) => Mathf.Lerp(min, max, random.NextSingle());
        void Spur(Vector3 a, Vector3 b, float radius)
        {
            var turn = new Basis(new Quaternion(Vector3.Up, a.DirectionTo(b)));
            wood.AppendFrom(spur, 0, new Transform3D(turn * Basis.FromScale(new(radius, a.DistanceTo(b), radius)), (a + b) * .5f));
        }
        void Cap(Vector3 a, Vector3 b, float width, float height)
        {
            if (!VillageSeason.Winter) return;
            var along = a.DirectionTo(b);
            var across = along.Cross(Vector3.Up).Normalized();
            var axes = new Basis((b - a) * .58f, across.Cross(along) * height, across * width);
            snow.AppendFrom(mound, 0, new Transform3D(axes, (a + b) * .5f));
        }

        // The six original swept boughs start at Z 53–55, several metres
        // behind their trees. Pivot each sweep about its first ring and seat
        // that ring in its own trunk, with a drooping tip and a broken fork.
        void Bough(string id, Vector3 pivot, Vector3 socket, float span, float yaw)
        {
            if (!parts.TryGetValue("PForest_CentralBough_" + id, out var limb)) return;
            var turn = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Back, -.63f * Mathf.Sign(span));
            limb.Transform = new Transform3D(turn, socket - turn * pivot);
            limb.MaterialOverride = landmarkPine;
            limb.SetMeta("photoLandmarkDetail", true);
            var bend = socket + turn * new Vector3(span * .46f, .5f, .1f);
            var end = socket + turn * new Vector3(span, .6f, .2f);
            Spur(bend, bend + turn * new Vector3(span * .23f, -.21f, -.36f), .04f);
            Spur(bend.Lerp(end, .57f), end + new Vector3(0, -.26f, .16f), .024f);
            Cap(socket.Lerp(bend, .22f) + Vector3.Up * .1f, bend + Vector3.Up * .081f, .14f, .077f);
            Cap(bend + Vector3.Up * .083f, bend.Lerp(end, .73f) + Vector3.Up * .04f, .083f, .052f);
        }
        Bough("01", new(-2.3f, 5.8f, 53.2f), new(-2.15f, 4.65f + left, 47.5f), -1.8f, .33f);
        Bough("02", new(-2.1f, 5.8f, 54.1f), new(-2.12f, 5.86f + left, 47.5f), 1.4f, -.28f);
        Bough("03", new(.4f, 5.8f, 54.5f), new(.40f, 5.28f + middle, 48), -1.9f, -.18f);
        Bough("04", new(.5f, 5.8f, 55.1f), new(.37f, 6.43f + middle, 48), 1.7f, .48f);
        Bough("05", new(2.5f, 5.8f, 53.8f), new(2.53f, 4.33f + right, 47.7f), -1.5f, -.53f);
        Bough("06", new(2.7f, 5.8f, 54.2f), new(2.47f, 5.55f + right, 47.7f), 1.3f, .37f);

        // Small branch scars begin inside the actual tapered stem. Keep even
        // the lowest projecting twigs above the F10/F11 sightlines.
        void Stem(Vector3 a, Vector3 b, float bottom, float top, float lift, float first)
        {
            var angle = Range(0, Mathf.Tau);
            for (var y = Mathf.Max(first, a.Y) + Range(.16f, .42f); y < b.Y; y += Range(.26f, .62f))
            {
                var t = (y - a.Y) / (b.Y - a.Y);
                var radius = Mathf.Lerp(bottom, top, t);
                var axis = a.Lerp(b, t) + Vector3.Up * lift;
                var side = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                var collar = axis + side * radius;
                var tip = collar + side * Range(.065f, .36f) + Vector3.Up * Range(-.085f, .21f);
                Spur(axis + side * radius * .53f, tip, Mathf.Min(.076f, radius * .55f));
                if (angle % 3f < 1.3f)
                    Cap(collar + Vector3.Up * .042f, collar.Lerp(tip, .66f) + Vector3.Up * .023f, .063f, .043f);
                angle += Range(1.84f, 3.2f);
            }
        }
        void Foot(float x, float z, float radius, float lift)
        {
            if (localGround is null) return;
            // Close the open bottom ring on the downhill side, including in thaw.
            var low = Mathf.Min(Mathf.Min(Ground(x - radius, z), Ground(x + radius, z)),
                Mathf.Min(Ground(x, z - radius), Ground(x, z + radius))) - .08f;
            Spur(new(x, low, z), new(x, lift + Mathf.Max(.32f, 2f * (lift - low)), z), radius * 1.45f);
        }
        void Pine(float x, float z, float height, float radius, float lean, float lift)
        {
            // The village sight ray ends at the middle stem's bounding centre.
            var first = localGround is not null && x == .45f ? height * .5f + .58f : 2.64f;
            var knee = new Vector3(x + lean * .64f, height * .72f, z);
            Stem(new(x + lean * .2f, height * .27f, z), knee, radius * .83f, radius * .52f, lift, first);
            Stem(knee, new(x + lean, height, z), radius * .52f, radius * .24f, lift, first);
            Foot(x, z, radius, lift);
            var ground = Ground(x, z);
            if (!winterPrint)
                Cap(new(x - radius, ground, z - .12f), new(x + radius * 1.47f, ground + .013f, z), radius * 1.4f, .147f);
        }
        (float X, float Z, float Height, float Radius, float Lean, float Lift)[] pines =
        {
            (-2.25f, 47.5f, 8.2f, .31f, .20f, left),
            (.45f, 48f, 9.1f, .37f, -.12f, middle),
            (2.65f, 47.7f, 8f, .29f, -.28f, right)
        };
        foreach (var tree in pines) Pine(tree.X, tree.Z, tree.Height, tree.Radius, tree.Lean, tree.Lift);
        Foot(4.1f, 45.8f, .22f, Mathf.Max(birchLeft, birchRight));
        // At distance short dark stubs read as detached dashes on the white
        // bark. Start two continuous forks at the actual GLB ring centres.
        void Fork(Vector3 socket, Vector3 reach)
        {
            var elbow = socket + reach;
            Spur(socket, elbow, .05f);
            Spur(elbow, elbow + reach * .46f + Vector3.Up * .29f, .019f);
            Spur(socket.Lerp(elbow, .74f), elbow + Vector3.Up * .37f - Vector3.Back * .14f, .016f);
        }
        Fork(new(4.7f, 4.6f + birchLeft, 46.3f), new(.51f, .39f, .18f));
        Fork(new(2.9f, 4.3f + birchRight, 46.2f), new(-.46f, .48f, -.23f));

        // Low timber in the print. Sink the feet through the real snow,
        // leave its exposed eastern end clear for the side view from F11.
        foreach (var x in new[] { 3.01f, 3.93f })
        {
            var z = 46f - (x - 2.85f) / 30f;
            Spur(new(x, 1.135f, z), new(x - .026f, Ground(x, z) - .07f, z), .069f);
        }
        Cap(new(2.89f, 1.222f, 46f), new(3.52f, 1.223f, 45.98f), .09f, .043f);
        Cap(new(3.38f, 1.218f, 45.98f), new(3.99f, 1.223f, 45.96f), .079f, .054f);

        // The buried toes of the arch emerge as a splinter and a side root.
        Spur(new(-5.71f, .93f, 45.83f), new(-6.08f, 1.65f, 45.89f), .111f);
        Spur(new(-5.96f, 1.31f, 45.95f), new(-6.19f, 1.025f, 45.87f), .102f);
        Spur(new(-6.17f, 1.05f, 45.88f), new(-6.36f, .74f, 45.97f), .053f);
        Spur(new(-4.83f, 1.32f, 46.17f), new(-4.29f, .75f, 46.05f), .078f);
        Cap(new(-6.16f, 2.07f, 46.02f), new(-5.83f, 2.06f, 46.04f), .151f, .102f);
        // A wind-scoured gap below the crest keeps the oblique F11 view open.
        Cap(new(-5.38f, 1.804f, 46.06f), new(-5.03f, 1.605f, 46.09f), .134f, .09f);
        Cap(new(-5.08f, 1.626f, 46.10f), new(-4.40f, 1.05f, 46.17f), .142f, .113f);
        Vector3 Bank(float x, float y, float z) => new(x, localGround is null ? y : Ground(x, z) + .023f, z);
        Cap(Bank(-6.28f, .8f, 45.89f), Bank(-5.46f, .83f, 45.87f), .36f, .20f);
        Cap(Bank(-4.76f, .82f, 46.14f), Bank(-4.1f, .81f, 46.26f), .28f, .155f);

        if (winterPrint)
        {
            // Follow the swept GLB rings. The bark breaks face both the approach
            // (-Z) and the side view (+X), even where the white stems diverge.
            using var scars = new SurfaceTool();
            scars.Begin(Mesh.PrimitiveType.Triangles);
            void BirchBark(Vector3 a, Vector3 b, float bottom, float top)
            {
                var axis = a.DirectionTo(b);
                var angle = Range(-2.4f, -.3f);
                for (float y = Mathf.Max(Ground(a.X, a.Z), a.Y) + Range(.16f, .31f); y < b.Y;
                    y += Range(.16f, .37f))
                {
                    float t = (y - a.Y) / (b.Y - a.Y);
                    float r = Mathf.Lerp(bottom, top, t);
                    var face = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)).Slide(axis).Normalized();
                    var tangent = axis.Cross(face);
                    var seat = a.Lerp(b, t) + face * (r * .91f);
                    var width = r * Range(.41f, .7f);
                    var height = Range(.014f, .049f);
                    var grain = new Basis(tangent, axis, face) * new Basis(Vector3.Back, Range(-.31f, .31f));
                    scars.AppendFrom(mound, 0, new Transform3D(grain.ScaledLocal(new(width, height, r * .19f)), seat));
                    if (Range(0, 1) < .31f)
                    {
                        var lip = seat + axis * height * .78f + tangent * Range(-.025f, .025f);
                        snow.AppendFrom(mound, 0, new Transform3D(grain.ScaledLocal(new(width, .037f, r * .24f)), lip));
                    }
                    angle += Range(1.33f, 3.1f);
                }
            }
            BirchBark(new(4.05f,.7f,45.9f), new(4.25f,2.2f,46.1f), .19f, .15f);
            BirchBark(new(4.25f,2.2f,46.1f), new(4.7f,4.6f,46.3f), .15f, .11f);
            BirchBark(new(3.85f,.7f,45.9f), new(3.5f,2f,46f), .19f, .15f);
            BirchBark(new(3.5f,2f,46f), new(2.9f,4.3f,46.2f), .15f, .10f);

            // A shallow hollow at the bark, a higher wind lip and a feathered
            // edge over the existing ground. Keep the crossbar's exposed end clear.
            using var drifts = new SurfaceTool();
            drifts.Begin(Mesh.PrimitiveType.Triangles);
            drifts.SetSmoothGroup(0);
            int vertices = 0;
            void Drift(float x, float z, float radius, float height)
            {
                const int spokes = 16;
                int start = vertices;
                for (int i = 0; i < spokes; i++)
                {
                    var direction = Vector2.FromAngle(Mathf.Tau * i / spokes);
                    void Rim(float reach, float lift, float shade, float alpha)
                    {
                        var p = new Vector2(x, z) + direction * reach;
                        drifts.SetUV(new Vector2(p.X, -p.Y) / 8f);
                        drifts.SetColor(new Color(.91f * shade, .94f * shade, .98f * shade, alpha));
                        drifts.AddVertex(new(p.X, Ground(p.X, p.Y) + lift, p.Y));
                        vertices++;
                    }
                    float lee = (.71f - .3f * direction.X - .16f * direction.Y) * Range(.83f, 1.17f);
                    Rim(radius * .22f, .018f, .38f, 1f);
                    Rim(radius + height * lee, height * lee, .86f, .98f);
                    Rim(radius + height * (1f + 2.8f * lee), .014f, 1f, 0f);
                }
                for (int i = 0; i < spokes; i++)
                for (int ring = 0; ring < 2; ring++)
                {
                    int a = start + i * 3 + ring, b = start + (i + 1) % spokes * 3 + ring;
                    drifts.AddIndex(a); drifts.AddIndex(a + 1); drifts.AddIndex(b + 1);
                    drifts.AddIndex(a); drifts.AddIndex(b + 1); drifts.AddIndex(b);
                }
            }
            void PineBase(float x, float z, float radius)
            {
                var foot = new Vector3(x, Ground(x, z), z);
                for (int i = 0; i < 5; i++)
                {
                    var outwards = Vector3.Forward.Rotated(Vector3.Up, i * Mathf.Tau / 5 + Range(-.34f, .34f));
                    var toe = foot + outwards * radius * Range(1.5f, 1.96f);
                    toe.Y = Ground(toe.X, toe.Z) - .07f;
                    Spur(foot + outwards * radius * .59f + Vector3.Up * Range(.37f, .58f), toe, radius * .39f);
                }
                Drift(x, z, radius, .22f);
            }
            foreach (var tree in pines) PineBase(tree.X, tree.Z, tree.Radius);
            Drift(3.95f, 45.94f, .32f, .19f);
            Drift(3.01f, 46f, .062f, .09f);
            drifts.GenerateNormals();
            Publish("PForestBarkScars", scars, PainterlyMaterialLibrary.ForColor("514943", "bark_pine", sheltered: true));
            Publish("PForestRootDrifts", drifts, new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true, AlbedoTexture = LoadTexture(FreshSnowTexturePath),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, RenderPriority = -2,
                Roughness = .98f, MetallicSpecular = .04f
            }).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }

        MeshInstance3D Publish(string name, SurfaceTool surface, Material material)
        {
            var detail = new MeshInstance3D { Name = name, Mesh = surface.Commit(), MaterialOverride = material };
            detail.SetMeta("photoLandmarkDetail", true);
            tableau.AddChild(detail);
            return detail;
        }
        Publish("PForestBrokenBranches", wood, pine);
        if (VillageSeason.Winter) Publish("PForestSnowCaps", snow, AgentBKitMaterials.MaterialFor("AB_snow"));
    }
}
