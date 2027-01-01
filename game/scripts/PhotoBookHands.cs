using Godot;

namespace Urman.Godot;

// Book-space grip, in metres. The two poses share the album's existing clip
// contract, but never translate a whole arm when the left cover opens.
internal static class PhotoBookHands
{
    private const float CoverEdge = .110f, OpenLeftEdge = -.335f, Hinge = -.1125f;
    private const float ClosedTop = .019f, LeftPaper = -.014625f, RightPaper = .013725f;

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
        // The album's cloth texture is already dyed dark brown. Use the same
        // yarn and jacket swatches as the seated player for the unpainted kit.
        var skin = W01Controller.PrologueTextureSlot("aidar_glove_knit_albedo", null) is null
            ? VillageFabric.ForPlayer("72796e", "knit") : GloveMaterial();
        var coat = VillageFabric.ForPlayer("454949", "canvas");
        var knit = VillageFabric.ForPlayer("46534b", "knit");
        var contact = new PlaneMesh
        {
            Size = new Vector2(.022f, .033f),
            Material = new StandardMaterial3D
            {
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(.08f, .052f, .04f, .54f),
                AlbedoTexture = new GradientTexture2D
                {
                    Width = 32, Height = 32, Fill = GradientTexture2D.FillEnum.Radial,
                    FillFrom = new Vector2(.5f, .5f), FillTo = new Vector2(1f, .5f),
                    Gradient = new Gradient { Colors = [Colors.White, new Color(1f, 1f, 1f, 0f)], Offsets = [0f, 1f] }
                }
            }
        };
        foreach (var open in new[] { false, true })
        {
            var pose = new Node3D { Name = open ? "OpenGrip" : "ClosedGrip", Visible = !open };
            root.AddChild(pose);
            BuildHand(pose, -1, open, skin, coat, knit, contact, passenger);
            BuildHand(pose, 1, open, skin, coat, knit, contact, passenger);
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

    private static Vector3 ThumbBase(int side) => new(side * .035f, -.005f, .068f);

    private static void BuildHand(Node3D parent, int side, bool open,
        Material skin, Material coat, Material knit, Mesh contact, PassengerSleeves? passenger)
    {
        var edge = open && side < 0 ? OpenLeftEdge : side * CoverEdge;
        var top = open ? (side < 0 ? LeftPaper : RightPaper) : ClosedTop;
        var suffix = side < 0 ? "L" : "R";
        var grip = new Node3D { Name = $"BookGrip_{suffix}", Position = Vector3.Right * edge };
        parent.AddChild(grip);
        Vector3 P(float outwards, float y, float z) => new(side * outwards, y, z);
        var wrist = P(.066f, -.032f, .117f);
        using var hand = new SurfaceTool();
        hand.Begin(Mesh.PrimitiveType.Triangles);

        // Palm up. The fleshy heel straddles the near corner, then the
        // knuckles flatten under the lower board. Thickness is along +Y.
        Sweep(hand, [
            new(P(.072f,-.036f,.129f), .015f,.024f),
            new(wrist, .021f,.029f),
            new(P(.059f,-.028f,.105f), .024f,.032f),
            new(P(.052f,-.023f,.094f), .025f,.036f),
            new(P(.043f,-.020f,.085f), .025f,.039f),
            new(P(.033f,-.021f,.078f), .023f,.041f),
            new(P(.023f,-.025f,.074f), .020f,.043f),
            new(P(.013f,-.030f,.073f), .016f,.042f),
            new(P(.004f,-.033f,.073f), .013f,.039f),
            new(P(-.004f,-.034f,.073f), .010f,.034f)
        ], Vector3.Up, 20, cloth: true);

        // The pad below the thumb fills the web between the wrist and the
        // index finger. It stays outside the edge even on the thin left board.
        Sweep(hand, [
            new(P(.058f,-.023f,.099f), .018f,.016f),
            new(P(.048f,-.017f,.084f), .026f,.022f),
            new(P(.038f,-.014f,.071f), .029f,.024f),
            new(P(.029f,-.013f,.061f), .027f,.022f),
            new(P(.022f,-.016f,.055f), .021f,.018f),
            new(P(.016f,-.022f,.051f), .013f,.011f)
        ], Vector3.Back, 18, cloth: true);

        // Keep the four pads under Y = -19 mm. The small stagger and changes
        // in thickness let the outer fingers read separately in side view.
        ReadOnlySpan<float> lengths = [.067f, .075f, .070f, .057f];
        ReadOnlySpan<float> widths = [.0095f, .0099f, .0093f, .0084f];
        for (var finger = 0; finger < 4; finger++)
        {
            var z = .041f + finger * .0215f;
            var fan = (finger - 1.5f) * .0024f;
            var length = lengths[finger];
            var r = widths[finger];
            Section Pad(float along, float depth, float breadth, float thickness) =>
                new(P(.021f - along * length, -.019f - depth, z + fan * along), r * breadth, r * thickness);
            Sweep(hand, [
                Pad(0f, .014f, 1.07f, 1f), Pad(.13f, .015f, 1.08f, 1.04f),
                Pad(.28f, .014f, 1f, 1f), Pad(.45f, .012f, .96f, .94f),
                Pad(.59f, .010f, .97f, .91f), Pad(.73f, r * .84f, .89f, .83f),
                Pad(.86f, r * .78f, .88f, .78f), Pad(.95f, r * .71f, .76f, .71f),
                Pad(1f, r * .72f, .53f, .50f), Pad(1.03f, r * .72f, .20f, .20f)
            ], Vector3.Back, 12, cloth: true);
        }
        AddMesh(grip, $"GlovePalm.{suffix}", hand, skin);

        // The thumb crosses diagonally from the broad web to the paper.
        // On the right the print stops at X=.0725 and the leaf at X=.0975.
        // Seat the flattened pad at X=.085–.093, clear of all four pockets.
        using var digit = new SurfaceTool();
        digit.Begin(Mesh.PrimitiveType.Triangles);
        var pivot = ThumbBase(side);
        Section Thumb(float u, float y, float z, float w, float d) => new(P(u, y, z) - pivot, w, d);
        Sweep(digit, [
            Thumb(.035f,-.005f,.068f,.015f,.012f),
            Thumb(.032f, .001f,.060f,.022f,.018f),
            Thumb(.028f, .009f,.053f,.023f,.017f),
            Thumb(.023f, .016f,.047f,.021f,.015f),
            Thumb(.017f, .022f,.042f,.018f,.013f),
            Thumb(.010f, .027f,.037f,.016f,.011f),
            Thumb(.003f, .030f,.033f,.014f,.0107f),
            Thumb(-.005f,.030f,.030f,.0138f,.0104f),
            Thumb(-.013f,.029f,.027f,.013f,.010f),
            Thumb(-.020f,.0283f,.024f,.0122f,.0095f),
            Thumb(-.025f,.028f,.022f,.0105f,.009f),
            Thumb(-.029f,.028f,.021f,.0072f,.0066f),
            Thumb(-.031f,.028f,.021f,.003f,.0028f)
        ], Vector3.Back, 18, cloth: true);
        var thumb = AddMesh(grip, $"GloveThumb.{suffix}", digit, skin);
        thumb.Position = pivot + Vector3.Up * (top - ClosedTop);
        var shade = new MeshInstance3D
        {
            Name = $"ThumbContact_{suffix}", Mesh = contact,
            Position = P(-.0215f, top + .00045f, .026f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        grip.AddChild(shade);

        // The journal and carrying poses stay in book space. Only the ride
        // needs a movable wrist target and a separate, seat-relative elbow.
        var bodyCentre = open ? Hinge : 0f;
        var elbow = new Vector3(bodyCentre + side * .20f, -.18f, .35f);
        var shoulder = new Vector3(bodyCentre + side * .19f, .18f, .49f);
        if (passenger is not null)
        {
            if (!open) passenger.BindClosedGrip(side, grip, thumb, shade);
            parent = passenger.Add(parent, side, wrist, coat, grip);
            wrist = Vector3.Zero;
            elbow = Vector3.Back * PassengerSleeves.ForearmLength;
        }
        else wrist += grip.Position;
        var forearm = elbow - wrist;
        var alongSleeve = forearm.Normalized();
        Section Ring(float distance, float width, float depth) => new(wrist + alongSleeve * distance, width, depth);
        using var sleeve = new SurfaceTool();
        sleeve.Begin(Mesh.PrimitiveType.Triangles);
        Section[] end = passenger is null
            ? [new(elbow.Lerp(shoulder, .35f), .057f, .050f), new(shoulder, .060f, .053f)]
            : [new(elbow + Vector3.Back * .017f, .052f, .046f),
               new(elbow + Vector3.Back * .035f, .039f, .034f),
               new(elbow + Vector3.Back * .048f, .021f, .018f),
               new(elbow + Vector3.Back * .052f, .007f, .006f)];
        Sweep(sleeve, [
            Ring(.026f,.033f,.029f), Ring(.031f,.039f,.034f), Ring(.038f,.043f,.037f),
            Ring(.047f,.043f,.037f), Ring(.058f,.041f,.035f), Ring(.079f,.046f,.040f),
            Ring(.095f,.044f,.039f), new(wrist + forearm * .54f,.048f,.042f),
            new(wrist + forearm * .8f,.053f,.046f), new(elbow,.056f,.049f), ..end
        ], Vector3.Right, 16, cloth: true);
        AddMesh(parent, $"Sleeve.{suffix}", sleeve, coat);

        using var cuff = new SurfaceTool();
        cuff.Begin(Mesh.PrimitiveType.Triangles);
        Sweep(cuff, [
            Ring(-.016f,.024f,.020f), Ring(-.008f,.030f,.025f), Ring(-.002f,.033f,.028f),
            Ring(.003f,.033f,.028f), Ring(.006f,.031f,.027f), Ring(.012f,.032f,.028f),
            Ring(.024f,.035f,.030f), Ring(.032f,.037f,.031f), Ring(.041f,.033f,.028f)
        ], Vector3.Right, 16, cloth: true);
        AddMesh(parent, $"CuffBand.{suffix}", cuff, knit);
    }

    internal sealed class PassengerSleeves
    {
        internal const float ForearmLength = .274f;
        private const float UpperLength = .285f;
        private readonly List<(int Side, Vector3 Wrist, Node3D Lower, Node3D Upper, Node3D? Grip)> _arms = new(4);
        private Transform3D? _lastPose;
        private float _lastClosure = 1f;
        private sealed record BookGrip(Node3D Anchor, MeshInstance3D Thumb, MeshInstance3D Shade);
        private BookGrip? _left, _right;

        internal void BindClosedGrip(int side, Node3D grip, MeshInstance3D thumb, MeshInstance3D shade)
        {
            if (side < 0) _left = new(grip, thumb, shade);
            else _right = new(grip, thumb, shade);
        }

        internal Node3D Add(Node3D pose, int side, Vector3 wrist, Material coat, Node3D? grip = null)
        {
            var suffix = side < 0 ? "L" : "R";
            var lower = new Node3D { Name = $"Forearm_{suffix}" };
            var upper = new Node3D { Name = $"UpperArm_{suffix}" };
            pose.AddChild(lower);
            pose.AddChild(upper);
            _arms.Add((side, wrist, lower, upper, grip));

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
            ], Vector3.Right, 14, cloth: grip is not null);
            AddMesh(upper, $"Coat_{suffix}", sleeve, coat);
            return lower;
        }

        private void Regrip(float closure)
        {
            if (_left is not { } left || _right is not { } right) return;
            // Closure is the sampled hinge angle divided by pi. Support the
            // outer edge past vertical, until the board can fall on its own.
            const float letGo = .575f;
            var carry = Mathf.Min(letGo, closure) * Mathf.Pi;
            var pivot = Vector3.Right * Hinge;
            var raised = pivot + new Basis(Vector3.Back, -carry) * (Vector3.Right * OpenLeftEdge - pivot);
            // Clear the rim with the thumb, then arc outside the spine before
            // sliding the four supporting fingers under the closed album.
            var around = Mathf.SmoothStep(letGo, .875f, closure);
            var under = Mathf.SmoothStep(.875f, 1f, closure);
            var clearRim = Mathf.SmoothStep(letGo, .635f, closure) * (1f - Mathf.SmoothStep(.635f, .76f, closure));
            var freeHand = raised.Lerp(new Vector3(-.174f, -.009f, .024f), around)
                + Vector3.Up * (.028f * clearRim) + Vector3.Left * (.045f * 4f * around * (1f - around));
            left.Anchor.Position = freeHand.Lerp(Vector3.Left * CoverEdge, under);
            left.Anchor.Rotation = new Vector3(0, 0, -carry * (1f - around));

            static void Pinch(BookGrip grip, int side, float top, float angle)
            {
                grip.Thumb.Position = ThumbBase(side) + Vector3.Up * (top - ClosedTop);
                grip.Thumb.Rotation = new Vector3(0, 0, -side * angle);
                grip.Shade.Position = new Vector3(-side * .0215f, top + .00045f, .026f);
                grip.Shade.Visible = angle < .045f;
            }
            var release = Mathf.SmoothStep(.535f, .635f, closure);
            Pinch(left, -1, Mathf.Lerp(LeftPaper, ClosedTop, release),
                .84f * release * (1f - Mathf.SmoothStep(.84f, 1f, closure)));
            // The right hand keeps taking the weight. Its thumb lifts to
            // clear the moving board and lands on the higher cloth surface.
            var lift = Mathf.SmoothStep(.53f, .78f, closure);
            Pinch(right, 1, Mathf.Lerp(RightPaper, ClosedTop, lift),
                lift * Mathf.Min(.98f, (1f - closure) * Mathf.Pi * 6f));
        }

        internal void Fit(Transform3D book, Vector3 seat, float closure = 1f)
        {
            // Both poses are fitted together. The animation can swap grips
            // while the book is stationary, including on reduced motion.
            if (_lastClosure != closure)
            {
                Regrip(closure);
                _lastClosure = closure;
            }
            else if (_lastPose is { } last && last.IsEqualApprox(book)) return;
            _lastPose = book;
            var toBook = book.AffineInverse();
            foreach (var (side, contact, lower, upper, grip) in _arms)
            {
                var shoulder = seat + new Vector3(side * .18f, -.22f, .075f);
                var wrist = book * (grip is null ? contact : grip.Transform * contact);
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
    internal static void Sweep(SurfaceTool tool, Section[] rings, Vector3 reference, int sides = 12, bool cloth = false)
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

        // VillageFabric repeats 2.4 times per UV unit. Keep the same yarn
        // density on a fingertip and a forearm, including across the seam.
        const float uvPerMetre = 5f;
        var circumference = cloth ? Mathf.Tau * rings.Max(s => (s.Width + s.Depth) * .5f) * uvPerMetre : 1f;
        var v = 0f;
        var vertices = new Vertex[rings.Length, sides];
        for (var ring = 0; ring < rings.Length; ring++)
        for (var side = 0; side < sides; side++)
        {
            if (cloth && side == 0 && ring > 0) v += rings[ring - 1].Centre.DistanceTo(rings[ring].Centre) * uvPerMetre;
            var along = points[Math.Min(ring + 1, rings.Length - 1), side]
                - points[Math.Max(ring - 1, 0), side];
            var around = points[ring, (side + 1) % sides] - points[ring, (side + sides - 1) % sides];
            var normal = along.Cross(around).Normalized();
            if (normal.Dot(points[ring, side] - rings[ring].Centre) < 0) normal = -normal;
            vertices[ring, side] = new(points[ring, side], normal,
                new(circumference * side / sides, cloth ? v : ring / (float)(rings.Length - 1)));
        }
        for (var ring = 0; ring < rings.Length - 1; ring++)
        for (var side = 0; side < sides; side++)
        {
            var next = (side + 1) % sides;
            var a = vertices[ring, next];
            var b = vertices[ring + 1, next];
            if (cloth && next == 0)
            {
                a = a with { Uv = new(circumference, a.Uv.Y) };
                b = b with { Uv = new(circumference, b.Uv.Y) };
            }
            Triangle(tool, vertices[ring, side], vertices[ring + 1, side], b);
            Triangle(tool, vertices[ring, side], b, a);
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

    internal static MeshInstance3D AddMesh(Node3D parent, string name, SurfaceTool tool, Material material)
    {
        tool.Index();
        var part = new MeshInstance3D
        {
            Name = name, Mesh = tool.Commit(), MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(part);
        return part;
    }
}
