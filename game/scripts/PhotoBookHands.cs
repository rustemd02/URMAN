using Godot;

namespace Urman.Godot;

// Book-space grip, in metres. The two poses share the album's existing clip
// contract, but never translate a whole arm when the left cover opens.
internal static class PhotoBookHands
{
    internal static StandardMaterial3D GloveMaterial(Texture2D? weave = null)
    {
        // Winter, an unheated bus and a cold car: he has not taken his gloves off.
        // Dark knitted wool reads as a hand at this distance far better than bare skin did.
        var skin = Material(weave is null ? "3d4347" : "454d4b", 1f, weave);
        if (W01Controller.PrologueTextureSlot("aidar_glove_knit_albedo", null) is { } knitTexture)
        {
            skin.AlbedoColor = Colors.White;
            skin.AlbedoTexture = knitTexture;
            skin.Uv1Triplanar = true;
            skin.Uv1Scale = Vector3.One * 9f;
            if (W01Controller.PrologueTextureSlot("aidar_glove_knit_normal", null) is { } knitNormal)
            {
                skin.NormalEnabled = true;
                skin.NormalTexture = knitNormal;
            }
        }
        return skin;
    }

    public static Node3D Create(PassengerSleeves? passenger = null)
    {
        var root = new Node3D { Name = "BookHands_Root" };
        root.SetMeta("assetSource", "procedural-book-grip");
        // Same project weave, 80 mm tile and winter dyes as urman_book_hands.py.
        var weave = ResourceLoader.Load<Texture2D>("res://assets/textures/painterly/urman_t01_v02_basecolor.png");
        var skin = GloveMaterial(weave);
        var coat = Material("3c4546", .98f, weave);
        var knit = Material("4a514e", 1f, weave);
        foreach (var open in new[] { false, true })
        {
            var pose = new Node3D { Name = open ? "OpenGrip" : "ClosedGrip", Visible = !open };
            root.AddChild(pose);
            BuildHand(pose, -1, open, skin, coat, knit, passenger);
            BuildHand(pose, 1, open, skin, coat, knit, passenger);
        }

        var library = new AnimationLibrary();
        foreach (var clip in new[] { "hold_closed", "hold_open", "return" })
        {
            var animation = new Animation { Length = .1f };
            foreach (var open in new[] { false, true })
            {
                var track = animation.AddTrack(Animation.TrackType.Value);
                animation.TrackSetPath(track, new NodePath($"{(open ? "OpenGrip" : "ClosedGrip")}:visible"));
                animation.ValueTrackSetUpdateMode(track, Animation.UpdateMode.Discrete);
                animation.TrackInsertKey(track, 0, open == (clip == "hold_open"));
            }
            library.AddAnimation(clip, animation);
        }
        var player = new AnimationPlayer { Name = "AnimationPlayer", RootNode = new NodePath("..") };
        player.AddAnimationLibrary("", library);
        root.AddChild(player);
        return root;
    }

    private static StandardMaterial3D Material(string color, float roughness, Texture2D? weave = null) => new()
    {
        AlbedoColor = new Color(color), Roughness = roughness, MetallicSpecular = .22f,
        AlbedoTexture = weave, Uv1Triplanar = weave is not null,
        Uv1Scale = weave is null ? Vector3.One : Vector3.One / .080f
    };

    private static void BuildHand(Node3D parent, int side, bool open,
        Material skin, Material coat, Material knit, PassengerSleeves? passenger)
    {
        // family-book-v1: underside Y=-.019, closed top +.019, left opened
        // board top -.014625. The right page stack ends at +.013725.
        var edge = side < 0 ? (open ? -.335f : -.110f) : .110f;
        var top = open ? (side < 0 ? -.014625f : .013725f) : .019f;
        var suffix = side < 0 ? "L" : "R";
        Vector3 P(float outward, float y, float z) => new(edge + side * outward, y, z);
        using var hand = new SurfaceTool();
        hand.Begin(Mesh.PrimitiveType.Triangles);
        // Flattened palm and tapered wrist, rather than a scaled glove block.
        Sweep(hand, new[]
        {
            new Section(P(.092f, -.040f, .113f), .024f, .013f),
            new Section(P(.074f, -.034f, .090f), .029f, .016f),
            new Section(P(.045f, -.031f, .065f), .040f, .018f),
            new Section(P(.018f, -.031f, .064f), .039f, .015f),
            new Section(P(.010f, -.032f, .064f), .033f, .011f)
        }, Vector3.Back);

        // Four individually curled fingers: MCP/PIP/DIP rings have different
        // lengths and radii. Gaps remain between every finger under the board.
        float[] lengths = { .058f, .065f, .061f, .048f };
        float[] widths = { .0078f, .0082f, .0077f, .0065f };
        for (var finger = 0; finger < 4; finger++)
        {
            var z = .030f + finger * .021f;
            var length = lengths[finger];
            var radius = widths[finger];
            var pad = -.019f - radius * .48f;
            Sweep(hand, new[]
            {
                new Section(P(.021f, -.033f, z), radius, radius * .95f),
                new Section(P(.004f, -.034f, z), radius * 1.03f, radius * .96f),
                new Section(P(.021f - length * .54f, -.0295f, z), radius * .91f, radius * .88f),
                new Section(P(.021f - length * .82f, -.0192f - radius * .72f, z), radius * .76f, radius * .72f),
                new Section(P(.021f - length, pad, z), radius * .55f, radius * .48f),
                new Section(P(.018f - length, pad, z), .0014f, .0014f)
            }, Vector3.Back);
        }

        // Thumb comes around the outer edge, then rests on the blank margin.
        // Its top and the lower fingers clamp the cover without crossing it.
        var bend = top + .010f;
        Sweep(hand, new[]
        {
            new Section(P(.058f, -.027f, .033f), .016f, .014f),
            new Section(P(.049f, -.022f, .023f), .015f, .0134f),
            new Section(P(.040f, -.013f, .015f), .013f, .012f),
            new Section(P(.035f, Mathf.Lerp(-.013f, bend, .38f), .010f), .012f, .011f),
            new Section(P(.030f, Mathf.Lerp(-.013f, bend, .80f), .007f), .011f, .010f),
            new Section(P(.022f, top + .0097f, .006f), .0106f, .0093f),
            new Section(P(.014f, top + .0103f, .006f), .0102f, .0091f),
            new Section(P(.006f, top + .0096f, .007f), .0099f, .0089f),
            new Section(P(-.004f, top + .0083f, .009f), .0094f, .0082f),
            new Section(P(-.020f, top + .0076f, .014f), .0085f, .0075f),
            new Section(P(-.025f, top + .0072f, .015f), .0075f, .0072f),
            new Section(P(-.028f, top + .0072f, .016f), .0055f, .0051f),
            new Section(P(-.030f, top + .0072f, .016f), .002f, .002f)
        }, Vector3.Back);
        AddMesh(parent, $"GlovePalm.{suffix}", hand, skin);

        // In the cabin the wrists travel with the album while the shoulders
        // stay at the seat. The journal and carrying poses stay in book space.
        var bodyCentre = open ? -.1125f : 0f;
        var wrist = P(.092f, -.040f, .113f);
        var elbow = new Vector3(bodyCentre + side * .20f, -.18f, .35f);
        var shoulder = new Vector3(bodyCentre + side * .19f, .18f, .49f);
        if (passenger is not null)
        {
            parent = passenger.Add(parent, side, wrist, coat);
            wrist = Vector3.Zero;
            elbow = Vector3.Back * PassengerSleeves.ForearmLength;
        }
        var forearm = elbow - wrist;
        using var sleeve = new SurfaceTool();
        sleeve.Begin(Mesh.PrimitiveType.Triangles);
        Section[] end = passenger is null
            ? [new(elbow.Lerp(shoulder, .35f), .057f, .050f), new(shoulder, .060f, .053f)]
            : [new(elbow + Vector3.Back * .028f, .047f, .041f),
               new(elbow + Vector3.Back * .046f, .027f, .024f),
               new(elbow + Vector3.Back * .052f, .009f, .008f)];
        Sweep(sleeve, [
            new Section(wrist + forearm * .06f, .035f, .030f),
            new Section(wrist + forearm * .14f, .040f, .035f),
            new Section(wrist + forearm * .48f, .047f, .041f),
            new Section(elbow, .056f, .049f),
            ..end
        ], Vector3.Right, 14);
        AddMesh(parent, $"Sleeve.{suffix}", sleeve, coat);

        using var cuff = new SurfaceTool();
        cuff.Begin(Mesh.PrimitiveType.Triangles);
        Sweep(cuff, new[]
        {
            new Section(wrist - forearm * .025f, .028f, .023f),
            new Section(wrist + forearm * .015f, .030f, .025f),
            new Section(wrist + forearm * .09f, .034f, .029f)
        }, Vector3.Right);
        AddMesh(parent, $"CuffBand.{suffix}", cuff, knit);
    }

    internal sealed class PassengerSleeves
    {
        internal const float ForearmLength = .274f;
        private const float UpperLength = .285f;
        private readonly List<(int Side, Vector3 Wrist, Node3D Lower, Node3D Upper)> _arms = new(4);
        private Transform3D? _lastPose;

        internal Node3D Add(Node3D pose, int side, Vector3 wrist, Material coat)
        {
            var suffix = side < 0 ? "L" : "R";
            var lower = new Node3D { Name = $"Forearm_{suffix}" };
            var upper = new Node3D { Name = $"UpperArm_{suffix}" };
            pose.AddChild(lower);
            pose.AddChild(upper);
            _arms.Add((side, wrist, lower, upper));

            // Both pieces overlap inside the rounded elbow. The upper end
            // stays rounded even when the player looks back over a shoulder.
            using var sleeve = new SurfaceTool();
            sleeve.Begin(Mesh.PrimitiveType.Triangles);
            Sweep(sleeve, [
                new(Vector3.Forward * .036f, .022f, .019f),
                new(Vector3.Forward * .019f, .047f, .043f),
                new(Vector3.Back * .010f, .056f, .050f),
                new(Vector3.Back * .102f, .058f, .053f),
                new(Vector3.Back * .228f, .063f, .057f),
                new(Vector3.Back * UpperLength, .061f, .056f),
                new(Vector3.Back * (UpperLength + .032f), .051f, .046f),
                new(Vector3.Back * (UpperLength + .050f), .031f, .028f),
                new(Vector3.Back * (UpperLength + .058f), .008f, .007f)
            ], Vector3.Right, 14);
            AddMesh(upper, $"Coat_{suffix}", sleeve, coat);
            return lower;
        }

        internal void Fit(Transform3D book, Vector3 seat)
        {
            // Both poses are fitted together. The animation can swap grips
            // while the book is stationary, including on reduced motion.
            if (_lastPose is { } last && last.IsEqualApprox(book)) return;
            _lastPose = book;
            var toBook = book.AffineInverse();
            foreach (var (side, contact, lower, upper) in _arms)
            {
                var shoulder = seat + new Vector3(side * .18f, -.22f, .075f);
                var wrist = book * contact;
                var reach = wrist - shoulder;
                var length = Mathf.Max(.001f, reach.Length());
                var axis = reach / length;
                var down = new Vector3(side * .23f, -1, .10f).Slide(axis).Normalized();
                var along = (UpperLength * UpperLength - ForearmLength * ForearmLength
                    + length * length) / (2f * length);
                var bend = Mathf.Sqrt(Mathf.Max(0, UpperLength * UpperLength - along * along));
                var elbow = shoulder + axis * along + down * bend;
                lower.Transform = toBook * Segment(wrist, elbow, ForearmLength);
                upper.Transform = toBook * Segment(elbow, shoulder, UpperLength);
            }
        }

        private static Transform3D Segment(Vector3 start, Vector3 end, float length)
        {
            var direction = (end - start).Normalized();
            var across = Vector3.Right.Slide(direction).Normalized();
            var basis = new Basis(across, direction.Cross(across), (end - start) / length);
            return new Transform3D(basis, start);
        }
    }

    // Both palms support the lower log across its axis. In bundle space
    // the coat is behind +Z and the fingertips curl away from the torso.
    internal static void AddFirewoodGrip(Node3D bundle, float radius, float lowerY)
    {
        using var gloves = new SurfaceTool();
        using var sleeves = new SurfaceTool();
        gloves.Begin(Mesh.PrimitiveType.Triangles);
        sleeves.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var side in new[] { -1, 1 })
        {
            Vector3 P(float outward, float y, float z) =>
                new(side * (.164f + outward), lowerY + y, z);
            var wrist = P(.018f, -radius - .021f, .067f);
            Sweep(sleeves, [
                new Section(P(.097f, -.151f, .303f), .064f, .059f),
                new Section(P(.076f, -.145f, .244f), .061f, .056f),
                new Section(P(.051f, -.120f, .165f), .055f, .049f),
                new Section(P(.031f, -.101f, .108f), .049f, .044f),
                new Section(wrist, .039f, .033f)
            ], Vector3.Right);
            Sweep(gloves, [
                new Section(P(.026f, -.101f, .093f), .034f, .028f),
                new Section(wrist, .032f, .024f),
                new Section(P(.004f, -radius - .015f, .018f), .044f, .018f),
                new Section(P(0, -radius - .011f, -.013f), .045f, .015f),
                new Section(P(0, -radius - .007f, -.027f), .039f, .011f)
            ], Vector3.Right);
            for (var finger = 0; finger < 4; finger++)
            {
                var x = (finger - 1.5f) * .021f;
                var bend = finger switch { 0 => 1.28f, 1 => 1.36f, 2 => 1.26f, _ => 1.04f };
                Section Curl(float angle, float thickness)
                {
                    var r = radius + thickness - .001f;
                    return new Section(P(x, -r * Mathf.Cos(angle), -r * Mathf.Sin(angle)),
                        thickness, thickness);
                }
                Sweep(gloves, [Curl(.19f,.011f), Curl(.44f,.011f), Curl(.74f,.0105f),
                    Curl(bend - .09f,.0095f), Curl(bend,.005f)], Vector3.Right, 8);
            }
            Sweep(gloves, [
                new Section(P(-.019f, -.091f, .040f), .018f, .016f),
                new Section(P(-.042f, -.072f, .059f), .016f, .015f),
                new Section(P(-.056f, -.042f, .077f), .014f, .013f),
                new Section(P(-.061f, -.021f, .085f), .011f, .010f),
                new Section(P(-.061f, -.015f, .084f), .006f, .006f)
            ], Vector3.Right, 10);
        }
        AddMesh(bundle, "FirewoodGloves", gloves, GloveMaterial());
        AddMesh(bundle, "FirewoodSleeves", sleeves, Material("353b37", .98f));
    }

    internal readonly record struct Section(Vector3 Centre, float Width, float Depth);
    private readonly record struct Vertex(Vector3 Point, Vector3 Normal, Vector2 Uv);

    // A capped elliptical loft with smooth normals and explicit clockwise
    // winding, including mirrored hands.
    internal static void Sweep(SurfaceTool tool, Section[] rings, Vector3 reference, int sides = 12)
    {
        var points = new Vector3[rings.Length, sides];
        var axes = new Vector3[rings.Length];
        for (var ring = 0; ring < rings.Length; ring++)
        {
            var axis = (rings[Math.Min(ring + 1, rings.Length - 1)].Centre
                - rings[Math.Max(ring - 1, 0)].Centre).Normalized();
            axes[ring] = axis;
            var across = reference.Slide(axis).Normalized();
            if (across.LengthSquared() < .01f) across = Vector3.Up.Slide(axis).Normalized();
            var depth = axis.Cross(across).Normalized();
            for (var side = 0; side < sides; side++)
            {
                var angle = Mathf.Tau * side / sides;
                points[ring, side] = rings[ring].Centre
                    + across * (Mathf.Cos(angle) * rings[ring].Width)
                    + depth * (Mathf.Sin(angle) * rings[ring].Depth);
            }
        }

        var vertices = new Vertex[rings.Length, sides];
        for (var ring = 0; ring < rings.Length; ring++)
        for (var side = 0; side < sides; side++)
        {
            var along = points[Math.Min(ring + 1, rings.Length - 1), side]
                - points[Math.Max(ring - 1, 0), side];
            var around = points[ring, (side + 1) % sides] - points[ring, (side + sides - 1) % sides];
            var normal = along.Cross(around).Normalized();
            if (normal.Dot(points[ring, side] - rings[ring].Centre) < 0) normal = -normal;
            vertices[ring, side] = new(points[ring, side], normal,
                new(side / (float)sides, ring / (float)(rings.Length - 1)));
        }
        for (var ring = 0; ring < rings.Length - 1; ring++)
        for (var side = 0; side < sides; side++)
        {
            var next = (side + 1) % sides;
            Triangle(tool, vertices[ring, side], vertices[ring + 1, side], vertices[ring + 1, next]);
            Triangle(tool, vertices[ring, side], vertices[ring + 1, next], vertices[ring, next]);
        }
        foreach (var ring in new[] { 0, rings.Length - 1 })
        {
            var normal = axes[ring] * (ring == 0 ? -1 : 1);
            for (var side = 0; side < sides; side++)
                Triangle(tool, new(rings[ring].Centre, normal, Vector2.Zero),
                    new(points[ring, side], normal, Vector2.Zero),
                    new(points[ring, (side + 1) % sides], normal, Vector2.Zero));
        }
    }

    private static void Triangle(SurfaceTool tool, Vertex a, Vertex b, Vertex c)
    {
        if ((b.Point - a.Point).Cross(c.Point - a.Point).Dot(a.Normal + b.Normal + c.Normal) > 0)
            (b, c) = (c, b);
        foreach (var vertex in new[] { a, b, c })
        {
            tool.SetNormal(vertex.Normal);
            tool.SetUV(vertex.Uv);
            tool.AddVertex(vertex.Point);
        }
    }

    internal static void AddMesh(Node3D parent, string name, SurfaceTool tool, Material material)
    {
        tool.Index();
        parent.AddChild(new MeshInstance3D
        {
            Name = name, Mesh = tool.Commit(), MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }
}
