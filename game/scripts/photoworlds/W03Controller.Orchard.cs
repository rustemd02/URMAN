using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W03Controller
{
    // At H00 the camera looks along +Z. The near fork enters from the left
    // of the print, reaching over the pickets, clear of the two garden views.
    private void BuildOrchardOverhang()
    {
        var wood = new StaticBody3D { Name = "OrchardOverhang", CollisionLayer = 1u, CollisionMask = 1u };
        _world.AddChild(wood);
        using var crown = new OrchardCrown(3019);
        var foot = new Vector3(6.42f, HouseGroundHeightAt(6.42f, 5.04f), 5.04f);
        var fork = new Vector3(5.76f, 2.12f, 5.08f);
        var crook = new Vector3(4.35f, 3.18f, 4.65f);
        var reach = new Vector3(2.62f, 3.76f, 4.27f);
        var high = new Vector3(5.19f, 4.06f, 5.36f);
        var near = new Vector3(4.77f, 3.69f, 3.12f);
        crown.Bough((foot - Vector3.Up * .19f, .43f), (foot + new Vector3(-.14f, .47f, -.06f), .288f),
            (new(6.02f, 1.27f, 5.11f), .235f), (fork, .25f), (new(5.65f, 2.81f, 5.16f), .174f),
            (high, .112f), (new(5.46f, 5.38f, 5.1f), .025f));
        crown.Bough((fork, .185f), (new(5.08f, 2.50f, 4.77f), .138f), (crook, .14f),
            (new(3.55f, 3.39f, 4.71f), .085f), (reach, .062f), (new(1.41f, 3.84f, 4.62f), .029f));
        crown.Bough((fork, .143f), (new(5.43f, 3.05f, 3.67f), .095f), (near, .068f), (new(4.52f, 4.39f, 2.79f), .018f));
        wood.AddChild(new CollisionShape3D
        {
            Name = "LeaningTrunk", Shape = new CylinderShape3D { Height = foot.DistanceTo(fork), Radius = .25f },
            Transform = new(new Basis(new Quaternion(Vector3.Up, foot.DirectionTo(fork))), (fork + foot) * .5f)
        });

        // Three planes of foliage pass at different speeds on the walk in.
        crown.Spray(near, new(3.87f, 3.97f, 2.43f), new(3.19f, 3.31f, 2.04f), true);
        crown.Spray(near, new(3.59f, 3.65f, 3.21f), new(2.71f, 3.18f, 2.89f), true);
        crown.Spray(near, new(4.59f, 4.55f, 2.67f), new(5.47f, 4.34f, 2.25f));
        crown.Spray(crook, new(3.88f, 3.99f, 3.8f), new(3.11f, 4.47f, 3.37f));
        crown.Spray(crook, new(3.65f, 3.22f, 4.03f), new(3.06f, 2.79f, 4.17f), true);
        crown.Spray(reach, new(2.03f, 3.88f, 3.09f), new(1.46f, 3.49f, 2.85f), true);
        crown.Spray(reach, new(1.53f, 4.46f, 3.89f), new(.48f, 4.23f, 3.66f));
        crown.Spray(reach, new(2.51f, 4.34f, 4.64f), new(1.95f, 4.23f, 5.31f));
        crown.Spray(new(1.41f, 3.84f, 4.62f), new(.89f, 3.69f, 4.7f), new(.49f, 3.25f, 4.42f), true);
        crown.Spray(high, new(4.23f, 4.71f, 5.99f), new(3.83f, 4.11f, 6.56f));
        crown.Spray(high, new(4.17f, 4.55f, 5.28f), new(3.38f, 3.96f, 5.13f), true);
        crown.Spray(high, new(6.1f, 4.63f, 5.41f), new(6.91f, 4.36f, 5.96f));
        crown.Spray(fork, new(6.52f, 3.11f, 5.79f), new(7.36f, 3.18f, 6.78f), true);
        crown.Spray(new(5.46f, 5.38f, 5.1f), new(5.15f, 5.56f, 4.31f), new(4.37f, 5.21f, 4.1f));

        crown.Publish(wood, OrchardLeaves(), 48f);
    }

    private void BuildOrchardAppleCrown(Node3D root, Vector3[] stemTips)
    {
        // Keep the five original sockets, especially the branch the bird sings
        // from. All new growth is visual and local to the same fruit witness.
        Vector3 Socket(string name, Vector3 at)
        {
            root.AddChild(new Marker3D { Name = name, Position = at });
            return at;
        }
        var west = Socket("CrownWest", new(-.78f, 2.62f, .12f));
        var north = Socket("CrownNorth", new(-.28f, 3.20f, -.02f));
        var east = Socket("CrownEast", new(.58f, 2.86f, -.18f));
        var front = Socket("CrownFront", new(-.08f, 2.58f, .46f));
        var high = Socket("CrownHigh", new(.18f, 3.55f, .08f));
        using var crown = new OrchardCrown(3407);
        crown.Bough((new(0, -.13f, 0), .32f), (new(.01f, .30f, .01f), .205f), (new(.02f, .71f, 0), .158f));
        crown.Bough((new(-1.05f, 2.43f, .16f), .093f), (west, .071f), (new(-1.12f, 3.14f, .24f), .034f));
        crown.Bough((new(-.52f, 2.65f, -.08f), .084f), (north, .062f), (new(-.71f, 3.92f, -.48f), .027f));
        crown.Bough((new(.78f, 2.68f, -.16f), .09f), (east, .067f), (new(.87f, 3.28f, -.42f), .032f));
        crown.Bough((new(.07f, 2.10f, -.04f), .102f), (front, .061f), (new(.06f, 3.07f, .81f), .031f));
        crown.Bough((new(.24f, 3.18f, .10f), .073f), (high, .058f), (new(.29f, 4.12f, .47f), .031f));

        // Join each existing stem to living wood. Keep the low red fruit
        // exposed below the central sprays from both sides of the table.
        Vector3[] arms = [front, west, front, east, north, high, north];
        for (int i = 0; i < stemTips.Length; i++)
        {
            var stem = stemTips[i];
            crown.Bough((arms[i], .028f), (arms[i].Lerp(stem, .57f) + Vector3.Up * .14f, .016f), (stem, .007f));
        }

        crown.Spray(west, new(-1.37f, 2.98f, .46f), new(-1.93f, 2.78f, .83f));
        crown.Spray(west, new(-1.31f, 3.14f, -.51f), new(-1.79f, 2.93f, -1.31f));
        crown.Spray(west, new(-1.12f, 3.47f, .23f), new(-1.64f, 3.86f, -.06f));
        crown.Spray(north, new(-.98f, 3.85f, -.72f), new(-1.39f, 3.59f, -1.05f));
        crown.Spray(north, new(-.49f, 3.96f, -.31f), new(-.72f, 4.57f, -.02f));
        crown.Spray(north, new(.08f, 3.54f, -.92f), new(-.18f, 3.15f, -1.57f));
        crown.Spray(high, new(-.34f, 3.95f, .70f), new(-.87f, 3.61f, 1.38f));
        crown.Spray(high, new(.52f, 4.27f, .38f), new(1.05f, 4.02f, .19f));
        crown.Spray(high, new(.87f, 3.55f, -.41f), new(1.16f, 3.89f, -.93f));
        crown.Spray(front, new(.16f, 3.32f, 1.03f), new(.54f, 3.17f, 1.69f));
        crown.Spray(east, new(1.18f, 3.31f, -.86f), new(1.79f, 3.06f, -1.17f));
        crown.Spray(east, new(1.13f, 3.12f, .28f), new(1.76f, 3.47f, .20f));
        crown.Spray(new(.76f, 1.98f, .36f), new(1.26f, 2.77f, .77f), new(1.89f, 2.73f, 1.08f));
        crown.Publish(root, OrchardLeaves(), 0f);
    }

    private static CanvasLayer BuildGardenFinder()
    {
        var layer = new CanvasLayer { Name = "GardenFinder", Layer = 79 };
        var glass = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type canvas_item;
            render_mode unshaded;
            void fragment() {
                // Fit a 36 x 24 mm gate inside the viewport. Only its surround
                // and the etched edge of the focusing spot cover the live view.
                vec2 pixels = 1.0 / SCREEN_PIXEL_SIZE;
                vec2 p = (UV - 0.5) * pixels;
                float h = 0.95 * min(pixels.y, pixels.x / 1.5);
                float hair = max(1.0, h / 900.0);
                vec2 q = abs(p) - vec2(0.728, 0.478) * h;
                float gate = length(max(q, vec2(0.0))) + min(max(q.x, q.y), 0.0) - 0.022 * h;
                float shade = 0.11 * smoothstep(-0.066 * h, 0.0, gate);
                shade += 0.72 * smoothstep(-hair, 1.5 * hair, gate) + 0.14 * smoothstep(0.0, 0.035 * h, gate);
                float lip = 1.0 - smoothstep(0.0, 1.6 * hair, abs(gate - 1.9 * hair));
                vec3 ink = mix(vec3(0.039, 0.035, 0.031), vec3(0.29, 0.25, 0.19), lip * (0.54 + p.y / h));
                float r = (length(p) - 0.052 * h) / hair;
                float etch = 1.0 - smoothstep(0.24, 1.05, abs(r));
                float glint = 1.0 - smoothstep(0.0, 1.1, abs(r + 1.18));
                COLOR = vec4(mix(ink, vec3(0.97, 0.92, 0.79), glint), max(shade, 0.58 * etch + 0.43 * glint));
            }
            """ } };
        layer.AddChild(new ColorRect { Name = "FocusingGlass", AnchorRight = 1, AnchorBottom = 1,
            MouseFilter = Control.MouseFilterEnum.Ignore, Material = glass });
        return layer;
    }

    private static void BuildGardenSnack(Node3D table)
    {
        // The middle plank is flat under all three feet. The summer tea saucer
        // has a 51 mm flat well, 6 mm above its foot.
        const float top = .8225f;
        var spot = new Vector3(.554f, top, .016f);
        RuralPropGeometry.Part(table, "SaltSaucer", RuralPropGeometry.Lathe("yard-saucer",
            [new(0,0), new(.053f,0), new(.079f,.014f), new(.077f,.018f), new(.051f,.006f), new(0,.006f)], 16),
            spot, RuralPropMaterials.Surface("ceramic", "9bbcc0"));
        var well = spot + Vector3.Up * .006f;
        RuralPropGeometry.Part(table, "PinchOfSalt", RuralPropGeometry.Lathe("H04Salt",
            [new(.023f,0), new(.017f,.002f), new(.007f,.0095f), new(.003f,.011f), new(0,.0115f)], 11),
            well + new Vector3(.024f,0,-.004f), SolidMaterial("fffaf0", .95f)).Scale = new(.89f,1,1.08f);

        // Same indented fruit profile as the bowl at Mansur's table.
        Vector2[] profile = [new(0,.004f), new(.02f,0), new(.032f,.009f), new(.04f,.035f),
            new(.039f,.055f), new(.025f,.072f), new(.013f,.072f), new(0,.066f)];
        var apple = RuralPropGeometry.Lathe("H04PickedApple", profile, 20);
        var twig = SolidMaterial("614429", .87f);
        foreach (var (at, size, tint, lean) in new[] {
            (new Vector3(.4f,top,.068f), 1f, "a4b04e", -.009f),
            (new Vector3(.433f,top,-.044f), .89f, "91a449", .006f) })
        {
            var fruit = RuralPropGeometry.Part(table, "Windfall", apple, at, SolidMaterial(tint, .54f));
            fruit.Scale = Vector3.One * size;
            RuralPropGeometry.Tube(fruit, "Stalk", new(0,.064f,0), new(lean,.086f,.005f), .002f, twig, 6);
        }

        // Rest one cut face on the china. The other faces up towards the path (+X).
        using var slice = new SurfaceTool();
        slice.Begin(Mesh.PrimitiveType.Triangles);
        void Face(Vector3 a, Vector3 b, Vector3 c, Color colour)
        {
            var normal = (c-a).Cross(b-a);
            if (normal.LengthSquared() < 1e-14f) return;
            slice.SetNormal(normal.Normalized());
            slice.SetColor(colour);
            slice.AddVertex(a); slice.AddVertex(b); slice.AddVertex(c);
        }
        static Vector3 Edge(Vector2 p, bool raised) => new(p.X * (raised ? -.61f : -1f),
            raised ? p.X * .792f : 0, p.Y - .036f);
        var peel = new Color("99a947");
        for (var i = 1; i < profile.Length; i++)
        {
            var a = Edge(profile[i-1], false); var b = Edge(profile[i], false);
            var c = Edge(profile[i-1], true); var d = Edge(profile[i], true);
            Face(a, c, d, peel); Face(a, d, b, peel);
            Face(Vector3.Zero, d, c, new Color("f6e8b7"));
        }
        var cut = SolidMaterial("ffffff", .67f);
        cut.VertexColorUseAsAlbedo = cut.VertexColorIsSrgb = true;
        RuralPropGeometry.Part(table, "AppleSlice", slice.Commit(), well, cut);
    }

    private void BuildBenchCanopy(Node3D model)
    {
        // The long low fork shades the seat (+X, -Z). The other side lifts
        // clear of the path, leaving the photograph visible beneath it.
        using var tree = new OrchardCrown(3707);
        var fork = new Vector3(.04f, 1.94f, -.02f);
        var seat = new Vector3(1.33f, 2.96f, -1.01f);
        var high = new Vector3(.42f, 3.94f, .34f);
        var path = new Vector3(-1.04f, 3.27f, -.46f);
        var back = new Vector3(-.84f, 3.05f, 1.06f);
        tree.Bough((new(0, -.12f, 0), .35f), (new(.02f, .24f, -.02f), .23f),
            (new(.05f, .73f, .01f), .185f), (new(-.02f, 1.37f, .02f), .166f), (fork, .202f),
            (new(.23f, 2.59f, .28f), .137f), (new(.18f, 3.34f, .49f), .108f), (high, .076f));
        tree.Bough((fork, .147f), (new(.48f, 2.55f, -.53f), .118f),
            (new(.81f, 2.65f, -.84f), .089f), (seat, .063f));
        tree.Bough((fork, .128f), (new(-.43f, 2.51f, -.14f), .098f), (path, .076f));
        tree.Bough((new(.23f, 2.59f, .28f), .115f), (new(-.34f, 2.86f, .78f), .095f), (back, .064f));
        tree.Spray(seat, new(1.84f, 3.16f, -1.37f), new(2.57f, 2.85f, -1.62f));
        tree.Spray(seat, new(1.41f, 3.53f, -1.87f), new(1.91f, 3.06f, -2.52f));
        tree.Spray(seat, new(.87f, 3.62f, -1.41f), new(.32f, 3.36f, -2.10f));
        tree.Spray(seat, new(1.71f, 3.44f, -.65f), new(2.38f, 3.57f, -.31f));
        tree.Spray(path, new(-1.67f, 3.68f, -.71f), new(-2.33f, 3.38f, -1.04f));
        tree.Spray(path, new(-1.21f, 3.58f, -1.29f), new(-.82f, 3.27f, -1.98f));
        tree.Spray(path, new(-.68f, 4.12f, -.89f), new(-1.47f, 4.36f, -.72f));
        tree.Spray(path, new(-1.51f, 3.72f, .33f), new(-1.94f, 3.61f, .88f));
        tree.Spray(back, new(-1.35f, 3.28f, 1.36f), new(-1.94f, 2.97f, 1.69f));
        tree.Spray(back, new(-.44f, 3.51f, 1.93f), new(.18f, 3.27f, 2.44f));
        tree.Spray(back, new(-.23f, 3.77f, 1.33f), new(-.88f, 4.21f, 1.48f));
        tree.Spray(high, new(1.18f, 4.02f, 1.17f), new(1.62f, 3.68f, 1.78f));
        tree.Spray(high, new(1.45f, 4.37f, .24f), new(2.06f, 4.03f, .41f));
        tree.Spray(high, new(.76f, 4.21f, -.62f), new(1.32f, 4.57f, -1.14f));
        tree.Spray(high, new(-.25f, 4.65f, .08f), new(-.88f, 4.69f, .58f));
        tree.Spray(high, new(.55f, 4.78f, .48f), new(.34f, 5.18f, .81f));
        tree.Publish(model, OrchardLeaves(), 0f);
    }

    private Mesh? _orchardLeaves;
    private Mesh OrchardLeaves()
    {
        if (_orchardLeaves is not null) return _orchardLeaves;
        var foliage = Act1ConnectedWorld.ForestLeafCluster();
        if (foliage.SurfaceGetMaterial(0) is ShaderMaterial leaves)
        {
            leaves.SetShaderParameter("shade", new Color("374c26"));
            leaves.SetShaderParameter("sun", new Color("99a444"));
        }
        return _orchardLeaves = foliage;
    }

    private sealed class OrchardCrown : IDisposable
    {
        private readonly SurfaceTool bark = new();
        private readonly Random rng;
        private readonly bool distant;
        private readonly List<Transform3D> sprays = [];
        private readonly List<Transform3D> fruit = [];
        private int next;

        public OrchardCrown(int seed, bool distant = false)
        {
            rng = new Random(seed);
            this.distant = distant;
            bark.Begin(Mesh.PrimitiveType.Triangles);
        }

        public void Dispose() => bark.Dispose();
        private float Range(float a, float b) => Mathf.Lerp(a, b, rng.NextSingle());

        // Carry the section around the bend, keeping the ribs of the bark
        // continuous from the splayed foot to the last narrow fork.
        public void Bough(params (Vector3 At, float Radius)[] knots)
        {
            int sides = distant ? 5 : knots[0].Radius > .07f ? 13 : 6;
            var side = Vector3.Back;
            for (int i = 0; i < knots.Length; i++)
            {
                var axis = knots[Math.Max(0, i - 1)].At.DirectionTo(knots[Math.Min(i + 1, knots.Length - 1)].At);
                side = side.Slide(axis).Normalized();
                var across = axis.Cross(side);
                for (int j = 0; j < sides; j++)
                {
                    float a = Mathf.Tau * j / sides;
                    var radial = side * Mathf.Cos(a) + across * Mathf.Sin(a);
                    float rib = 1f + .085f * Mathf.Sin(5f * a + i * .38f) + .053f * Mathf.Cos(3f * a);
                    bark.SetNormal(radial);
                    bark.AddVertex(knots[i].At + radial * (rib * knots[i].Radius));
                }
                for (int j = 0; i > 0 && j < sides; j++)
                {
                    int k = next + j, l = next + (j + 1) % sides;
                    bark.AddIndex(k - sides); bark.AddIndex(k); bark.AddIndex(l);
                    bark.AddIndex(k - sides); bark.AddIndex(l); bark.AddIndex(l - sides);
                }
                next += sides;
            }
        }

        public void Spray(Vector3 start, Vector3 elbow, Vector3 tip, bool bearing = false)
        {
            Bough((start, .048f), (elbow, .025f), (tip, .007f));
            for (int i = 0; i < 5; i++)
            {
                var side = Vector2.FromAngle(i * 2.4f + tip.X);
                var centre = elbow.Lerp(tip, i * .25f) + new Vector3(side.X, Range(-.6f, .85f), side.Y) * .19f;
                var size = new Vector3(Range(.72f, 1.18f), Range(.54f, .84f), Range(.7f, 1.08f));
                sprays.Add(new(new Basis(Vector3.Up, Range(0, Mathf.Tau)).ScaledLocal(size), centre));
            }
            if (!bearing) return;
            // Stems hang from the wood. The tips of the leaves move independently.
            for (int i = 0; i < 2; i++)
            {
                var joint = elbow.Lerp(tip, i == 0 ? .62f : .95f);
                var at = joint + new Vector3(Range(-.05f, .05f), Range(-.25f, -.14f), -.086f);
                Bough((joint, .009f), (at, .004f));
                fruit.Add(new(Basis.FromScale(new Vector3(1f, 1.07f, .94f) * Range(.041f, .056f)), at));
            }
        }

        // On the far slope each fork carries a single large leaf cluster.
        // Saplings cover the ankles of the stand without a solid understorey.
        public void RidgeTree(Vector3 foot, float height, bool pale)
        {
            bool low = height < 3.15f;
            float yaw = Range(0, Mathf.Tau);
            var lean = new Basis(Vector3.Up, yaw).X * (height * Range(.055f, .18f));
            var fork = foot + Vector3.Up * height * (low ? .17f : Range(.29f, .47f)) + lean * .21f;
            var heart = foot + Vector3.Up * height * .64f + lean * .72f;
            var top = foot + Vector3.Up * height * .91f + lean;
            float radius = height * (pale ? .018f : .024f);
            Bough((foot - Vector3.Up * .18f, radius * 1.32f), (fork, radius), (heart, radius * .62f), (top, .016f));
            float spread = (low ? .54f : pale ? .30f : .39f) * height;
            void Fan(Vector3 at, float width, float rise)
            {
                var basis = new Basis(Vector3.Up, Range(0, Mathf.Tau));
                sprays.Add(new(basis.ScaledLocal(new(width, rise, width * .84f)), at));
            }
            Fan(top, spread, height * .39f);
            int count = low ? 3 : GraphicsQuality.Low ? 4 : 6;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)count;
                var axis = Vector2.FromAngle(yaw + 2.4f * i);
                var stem = fork.Lerp(heart, t);
                var tip = stem + new Vector3(axis.X, 0, axis.Y) * (spread * Range(.39f, .67f))
                    + Vector3.Up * (height * Range(.11f, .24f));
                Bough((stem, radius * .48f), (tip, .012f));
                Fan(tip, spread * Range(.83f, 1.21f), height * (pale ? .49f : .38f));
            }
        }

        public void Publish(Node3D wood, Mesh foliage, float range, Material? finish = null)
        {
            var shadows = distant ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
            wood.AddChild(new MeshInstance3D { Name = "OldBough", Mesh = bark.Commit(), VisibilityRangeEnd = range,
                CastShadow = shadows, MaterialOverride = finish ?? PainterlyMaterialLibrary.ForColor("937960", "bark_spruce", sheltered: true) });
            void Hang(string name, Mesh mesh, List<Transform3D> poses)
            {
                var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = mesh, InstanceCount = poses.Count };
                for (int i = 0; i < poses.Count; i++) batch.SetInstanceTransform(i, poses[i]);
                wood.AddChild(new MultiMeshInstance3D { Name = name, Multimesh = batch, ExtraCullMargin = .12f,
                    VisibilityRangeEnd = range, CastShadow = shadows });
            }
            Hang("SummerSprays", foliage, sprays);
            if (fruit.Count > 0)
                Hang("RipeningFruit", new SphereMesh { Radius = 1, Height = 2, RadialSegments = 9, Rings = 5,
                    Material = SolidMaterial("b94328", .68f) }, fruit);
        }
    }
}
