using Godot;

namespace Urman.Godot;

public partial class FirstPersonController
{
    private const string BodyPrefix = "CouncilWitness";
    private Node3D _visibleBody = null!;
    private Skeleton3D _bodySkeleton = null!;
    private readonly List<BodyLeg> _bodyLegs = new();
    private int _bodySpine;
    private Vector3 _bodySpineRest;
    private int _bodyUpperCoat;
    private Transform3D _bodyUpperCoatRest;
    private MeshInstance3D? _bodyCoatMesh;
    private Vector3 _bodyPreviousFeet;
    private float _bodyGait;
    private float _bodyCrouch;
    private float _bodyLocomotionDip;
    private float _bodyAirBlend;
    private float _bodyLandingCompression;
    private float _bodyVerticalSpeedBeforeMove;
    private double _bodyGroundTravelMeters;
    private double _bodyLastFootContactTravelMeters;
    private double _bodyFootContactIntervalMeters;
    private ulong _bodyFootContactCount;
    private int _bodyNextSwingLegIndex;
    private bool _bodyWasGrounded;
    private bool _bodyTraveling;
    private global::Godot.Collections.Array<Rid> _bodyFloorExclude = null!;

    private sealed record BodyLeg(int Thigh, int Knee, int Ankle, Transform3D ThighRest,
        Transform3D KneeRest, Transform3D AnkleRest, Vector3 Sole, float UpperLength, float LowerLength)
    {
        public Transform3D? TurnPlant;
        public Transform3D TurnFrom, TurnTarget;
        public float TurnProgress = 1f;
        public Transform3D? GaitPlant;
        public Transform3D SwingFrom, SwingTarget;
        public Vector2 SwingDirection;
        public float SwingStartRock, SwingStartLift;
        public Transform3D? LastFootPose;
        public float FootRockRadians, FootLiftMeters;
        public bool IsFootSettling;
        public float SettleProgress = 1f;
        public Transform3D SettleTargetFoot;
        public Vector3 SettleFromSole, SettleTargetSole;
        public float SettleStartRock, SettleStartLift;
        public Transform3D AirPoseFrom;
        public float AirPoseProgress = 1f;
        public bool AirPoseBlendActive, AirPoseJustStarted;
        public double SwingStartTravel;
        public float SwingTravelMeters;
        public float StanceTravelMeters;
        public double PlantStartTravel;
        public bool IsSwinging;
    }

    internal int VisibleBodyMeshCount { get; private set; }
    internal double BodyGroundTravelMeters => _bodyGroundTravelMeters;
    internal ulong BodyFootContactCount => _bodyFootContactCount;
    internal double BodyFootContactIntervalMeters => _bodyFootContactIntervalMeters;
    internal Vector3[] VisibleBodySoles => _bodyLegs.Select(leg =>
        _bodySkeleton.GlobalTransform * _bodySkeleton.GetBoneGlobalPose(leg.Ankle)
        * (leg.AnkleRest.AffineInverse() * leg.Sole)).ToArray();

    // A free capture camera looks at the street from beside the parked player; the
    // first-person body exists only for the player's own camera and would otherwise
    // stand in the middle of the frame as a headless figure.
    internal void SetCaptureBodyHidden(bool hidden)
    {
        if (_visibleBody is not null && IsInstanceValid(_visibleBody) && !VehicleControlled)
            _visibleBody.Visible = !hidden;
    }

    private void InitializeVisibleBody()
    {
        // Reuse the project's shaped winter trousers, boots and coat surfaces.
        // The source kit and NPC skins are immutable; knees/ankles and tailoring
        // belong only to this first-person instance, with no new collision owner.
        _visibleBody = GeneratedCharacterKitDressing.Attach(this, "aidar-first-person", BodyPrefix, Vector3.Zero, sheltered: true);
        _visibleBody.Name = "AidarLowerBody";
        _visibleBody.RotationDegrees = new(0, 180, 0);
        // The hips are slightly behind the capsule/neck axis. This is a fixed
        // anatomical offset, not a camera-facing overlay; the real boot soles
        // still resolve their own support points inside the same player body.
        _visibleBody.Position += new Vector3(0, 0, .06f);
        GeneratedCharacterKitDressing.GroundSolesOnAnchor(_visibleBody);
        foreach (var animation in _visibleBody.FindChildren("*", nameof(AnimationPlayer), true, false).OfType<AnimationPlayer>())
        {
            animation.Stop();
            animation.QueueFree();
        }
        var all = _visibleBody.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().ToArray();
        var selected = all.Where(mesh => mesh.Name.ToString() is
            "CouncilWitness_TrouserLeft_LOD0" or "CouncilWitness_TrouserRight_LOD0"
            or "CouncilWitness_BootLeft_LOD0" or "CouncilWitness_BootRight_LOD0"
            or "CouncilWitness_Body_LOD0" or "CouncilWitness_CoatHem_LOD0").ToArray();
        var firstBoot = selected.Single(mesh => mesh.Name == "CouncilWitness_BootLeft_LOD0");
        _bodySkeleton = firstBoot.GetNode<Skeleton3D>(firstBoot.Skeleton);
        _bodySkeleton.ResetBonePoses();
        foreach (var mesh in all)
        {
            if (!selected.Contains(mesh)) { mesh.Visible = false; mesh.QueueFree(); continue; }
            mesh.Visible = true;
            mesh.VisibilityRangeBegin = mesh.VisibilityRangeEnd = 0;
            mesh.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled;
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            mesh.ExtraCullMargin = .8f;
        }
        // Other characters' rigs/anchors are not kept hidden and ticking inside
        // the player. Shared imported mesh resources remain with their NPCs.
        foreach (var child in _visibleBody.GetChildren().OfType<Node3D>().ToArray())
            if (child != _bodySkeleton && !child.IsAncestorOf(_bodySkeleton)) child.QueueFree();

        _bodySpine = _bodySkeleton.FindBone("Spine");
        _bodySpineRest = _bodySkeleton.GetBonePosePosition(_bodySpine);
        PrepareBodyCoat(selected.Single(mesh => mesh.Name == "CouncilWitness_Body_LOD0"),
            selected.Single(mesh => mesh.Name == "CouncilWitness_CoatHem_LOD0"));
        foreach (var side in new[] { "Left", "Right" })
            PrepareBodyLeg(selected.Single(mesh => mesh.Name == $"{BodyPrefix}_Trouser{side}_LOD0"),
                selected.Single(mesh => mesh.Name == $"{BodyPrefix}_Boot{side}_LOD0"), side);
        InitializeFootwearPresentation(selected);
        _bodyFloorExclude = new() { GetRid() };
        VisibleBodyMeshCount = selected.Length;
        _visibleBody.SetMeta("sourcePolicy", "project character kit; continuous trouser pelvis, articulated coat, knee and ankle skinning");
        _visibleBody.SetMeta("collisionPolicy", "presentation only; existing player capsule owns all contact");
        ResetVisibleBodyMotion();
    }

    private static int BodyBind(Skin skin, Skeleton3D skeleton, int bone)
    {
        for (var bind = 0; bind < skin.GetBindCount(); bind++)
        {
            var name = skin.GetBindName(bind).ToString();
            if ((name.Length > 0 ? skeleton.FindBone(name) : skin.GetBindBone(bind)) == bone) return bind;
        }
        throw new InvalidOperationException("The first-person garment has no matching source bone.");
    }

    private int AddBodyBone(string name, int parent, Transform3D globalRest)
    {
        _bodySkeleton.AddBone(name);
        var bone = _bodySkeleton.FindBone(name);
        _bodySkeleton.SetBoneParent(bone, parent);
        _bodySkeleton.SetBoneRest(bone, _bodySkeleton.GetBoneGlobalRest(parent).AffineInverse() * globalRest);
        _bodySkeleton.ResetBonePose(bone);
        return bone;
    }

    private void PrepareBodyLeg(MeshInstance3D trouser, MeshInstance3D boot, string side)
    {
        var thigh = _bodySkeleton.FindBone(side == "Left" ? "Leg.L" : "Leg.R");
        var thighRest = _bodySkeleton.GetBoneGlobalRest(thigh);
        var bootSourceSkin = boot.GetSkinReference()?.GetSkin() ?? boot.Skin;
        var bootBind = BodyBind(bootSourceSkin, _bodySkeleton, thigh);
        var bootToSkeleton = thighRest * bootSourceSkin.GetBindPose(bootBind);
        // SurfaceGetArrays() builds a new caller-owned Array; AsVector3Array()
        // already copied the Variant out of it, so the returned boot profile is
        // identical whether or not this wrapper is released after the read.
        using var bootArrays = boot.Mesh.SurfaceGetArrays(0);
        var vertices = bootArrays[(int)Mesh.ArrayType.Vertex].AsVector3Array()
            .Select(point => bootToSkeleton * point).ToArray();
        var bottom = vertices.Min(point => point.Y);
        var soles = vertices.Where(point => point.Y <= bottom + .0002f).Distinct().ToArray();
        var sole = soles.Aggregate(Vector3.Zero, (sum, point) => sum + point) / soles.Length;
        var kneeRest = new Transform3D(Basis.Identity, new(thighRest.Origin.X, .47f, .025f));
        var ankleRest = new Transform3D(Basis.Identity, sole + Vector3.Up * .095f);
        var knee = AddBodyBone("AidarKnee" + side, thigh, kneeRest);
        var ankle = AddBodyBone("AidarAnkle" + side, knee, ankleRest);

        // Fit the upper to this ankle without moving the gait's contact point.
        boot.Mesh = ShapeBodyBoot(sole, vertices.Max(p => p.Y) - bottom, side == "Left" ? -1 : 1);
        boot.MaterialOverride = null;
        boot.Skin = BodyClothSkin(ankle, knee, thigh, _bodySpine);

        var sourceSkin = trouser.GetSkinReference()?.GetSkin() ?? trouser.Skin;
        var thighBind = BodyBind(sourceSkin, _bodySkeleton, thigh);
        var modelToSkeleton = thighRest * sourceSkin.GetBindPose(thighBind);
        TailorBodyTrousers(trouser, modelToSkeleton, thigh, knee, side);
        _bodyLegs.Add(new(thigh, knee, ankle, thighRest, kneeRest, ankleRest, sole,
            thighRest.Origin.DistanceTo(kneeRest.Origin), kneeRest.Origin.DistanceTo(ankleRest.Origin)));
    }

    // Panels live in skeleton space. Give the player private bind tables so
    // both sides of a sewn edge can use precisely the same pose and weights.
    private Skin BodyClothSkin(params int[] bones)
    {
        var skin = new Skin();
        for (var i = 0; i < bones.Length; ++i)
        {
            skin.AddNamedBind(_bodySkeleton.GetBoneName(bones[i]), _bodySkeleton.GetBoneGlobalRest(bones[i]).AffineInverse());
            skin.SetBindBone(i, bones[i]);
        }
        return skin;
    }

    private readonly record struct ClothPoint(Vector3 Position, Vector2 Uv, Vector4 Weights);

    // One indexed surface per fabric. Generate in the rest pose only. Columns
    // run around the garment, rows towards the neck (or towards the shoe).
    // Reverse the mirrored leg to retain Godot's clockwise exterior faces.
    private static void SewPanel(ArrayMesh mesh, string dye, int rows, int columns,
        Func<int, int, ClothPoint> sample, bool mirror = false, Material? finish = null, bool closeBottom = false)
    {
        using var panel = new SurfaceTool();
        panel.Begin(Mesh.PrimitiveType.Triangles);
        panel.SetSmoothGroup(0);
        panel.SetMaterial(finish ?? PainterlyMaterialLibrary.ForMovingCloth(dye));
        int[] bones = { 0, 1, 2, 3 };
        var weights = new float[4];

        for (var r = 0; r < rows; ++r)
        for (var c = 0; c < columns; ++c)
        {
            var p = sample(r, c);
            for (var i = 0; i < 4; ++i) weights[i] = p.Weights[i];
            panel.SetBones(bones);
            panel.SetWeights(weights);
            panel.SetUV(p.Uv);
            panel.AddVertex(p.Position);
        }
        for (var r = 1; r < rows; ++r)
        for (var c = 1; c < columns; ++c)
        {
            var d = r * columns + c;
            var a = d - columns - 1;
            var b = mirror ? a + 1 : d - 1;
            var e = mirror ? d - 1 : a + 1;
            panel.AddIndex(a); panel.AddIndex(b); panel.AddIndex(d);
            panel.AddIndex(a); panel.AddIndex(d); panel.AddIndex(e);
        }
        if (closeBottom)
            for (int c = 1; c < columns - 2; c++)
            {
                panel.AddIndex(0); panel.AddIndex(c); panel.AddIndex(c+1);
            }
        panel.GenerateNormals();
        panel.Commit(mesh);
    }

    private static ArrayMesh ShapeBodyBoot(Vector3 sole, float height, int side)
    {
        // Keep the 20 mm welt used for the indoor sock. The last narrows
        // at the inside arch, then opens towards the ball of the foot.
        (float Y, float Half, float Back, float Toe)[] last = {
            (0,.036f,-.060f,.060f), (0,.069f,-.136f,.136f), (.003f,.074f,-.139f,.139f),
            (.016f,.074f,-.139f,.139f), (.020f,.075f,-.140f,.140f), (.022f,.071f,-.136f,.138f),
            (.036f,.071f,-.135f,.136f), (.051f,.069f,-.133f,.129f), (.061f,.067f,-.131f,.107f),
            (.077f,.064f,-.130f,.063f), (.096f,.061f,-.129f,.035f), (.118f,.057f,-.126f,.015f),
            (height-.011f,.056f,-.126f,.010f), (height-.004f,.059f,-.128f,.013f),
            (height,.055f,-.124f,.009f), (height,.045f,-.114f,-.001f)
        };
        const int steps = 32;
        ClothPoint Point(int row, float angle, float lift = 0)
        {
            var (h, half, back, toe) = last[row];
            var s = Mathf.Sin(angle);
            var c = Mathf.Cos(angle);
            var u = .5f + .5f * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), .78f);
            var arch = (.15f - .065f * side * s) * Mathf.Exp(-Mathf.Pow((u-.35f)/.18f, 2));
            var reach = row == 0 ? 0f : 1 - Mathf.SmoothStep(.07f, .13f, h);
            var x = half * Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), .73f)
                * (1 + reach * (.069f*c - arch)) - side * .005f * u*u*u * reach;
            var pos = sole + new Vector3(x, h + lift, Mathf.Lerp(back, toe, u) + lift);
            return new(pos, new(angle * .092f, h), new(1,0,0,0));
        }
        ClothPoint Row(int r, int c) => Point(r, Mathf.Tau * c / steps);
        var boot = new ArrayMesh();
        SewPanel(boot, "28282a", 6, steps + 1, Row, closeBottom: true);
        SewPanel(boot, "49392f", last.Length - 5, steps + 1, (r,c) => Row(r+5,c),
            finish: PainterlyMaterialLibrary.ForColor("49392f", "leather"));
        // Narrow laces sit across the curved instep. Keep them on the
        // ankle so that toe roll and the stored pair use identical geometry.
        for (int row = 8; row <= 11; row++)
            SewPanel(boot, "877861", 2, 9, (r,c) =>
            {
                var point = Point(row, (c - 4) * .14f, .003f);
                return point with { Position = point.Position + new Vector3(0, .003f, -.003f) * r };
            });
        return boot;
    }

    private void PrepareBodyCoat(MeshInstance3D coat, MeshInstance3D hem)
    {
        _bodyCoatMesh = coat;
        _bodyUpperCoatRest = new(Basis.Identity, new(0, .85f, 0));
        _bodyUpperCoat = AddBodyBone("AidarUpperCoat", _bodySpine, _bodyUpperCoatRest);
        var skin = BodyClothSkin(_bodySpine, _bodyUpperCoat,
            _bodySkeleton.FindBone("Leg.L"), _bodySkeleton.FindBone("Leg.R"));
        var jacket = new ArrayMesh();
        var edging = new ArrayMesh();
        // Keep the source collar height and front envelope for the grip.
        // Narrow the waist, then let the shell fall loose over the hips.
        (float Y, float Width, float Depth)[] cut = {
            (.772f,.218f,.149f), (.777f,.219f,.150f), (.785f,.218f,.149f),
            (.799f,.216f,.148f), (.824f,.214f,.146f), (.856f,.210f,.144f),
            (.900f,.201f,.139f), (.935f,.195f,.135f), (.957f,.194f,.138f),
            (.987f,.190f,.131f), (1.020f,.190f,.136f), (1.060f,.191f,.135f),
            (1.130f,.196f,.143f), (1.210f,.203f,.149f), (1.300f,.207f,.146f),
            (1.363f,.211f,.141f), (1.399f,.154f,.112f), (1.421f,.097f,.080f),
            (1.442f,.074f,.063f)
        };
        ClothPoint Shell(int row, float angle, float lift = 0)
        {
            var (h, width, depth) = cut[row];
            var x = Mathf.Sin(angle);
            var z = Mathf.Cos(angle);
            var loose = 1f - Mathf.SmoothStep(.772f, .982f, h);
            var side = Mathf.Abs(x);
            var slack = .004f * Mathf.Cos(7 * angle + 5 * h)
                      + .0035f * Mathf.Sin(11 * angle - 7 * h);
            var folds = loose * slack + side * .0035f * Mathf.Cos(3 * angle + h * 42)
                * (1f - Mathf.SmoothStep(.93f, 1.15f, h));
            var y = h + loose * (.015f * x*x + .018f*z + .004f * Mathf.Sin(5*angle+.3f))
                - .020f * x*x * Mathf.SmoothStep(1.25f,1.36f,h);
            var point = new Vector3(x * (width + folds + lift), y, z * (depth + folds + lift));
            // The outside front of each skirt rides lightly on the matching
            // thigh during a step. Keep the centre zipped to the spine.
            var ride = .31f * loose * Mathf.SmoothStep(.04f, .63f, side) * Mathf.SmoothStep(-.2f, .5f, z);
            var upper = Mathf.SmoothStep(.85f, 1.23f, h);
            return new(point, new(angle * .169f, 1.442f - h),
                new(1f - upper - ride, upper, x < 0 ? ride : 0f, x > 0 ? ride : 0f));
        }

        // Two front edges roll in towards a visible strip of the hoodie.
        // Both openings meet at the back, without a flat plate across the waist.
        float Opening(int row) => .070f + .41f * Mathf.SmoothStep(1.13f, 1.42f, cut[row].Y)
            + .105f * (1f - Mathf.SmoothStep(.772f, .88f, cut[row].Y));
        const int steps = 48;
        ClothPoint Outer(int row, int column) =>
            Shell(row, Mathf.Lerp(Opening(row), Mathf.Tau - Opening(row), (float)column / steps));
        SewPanel(jacket, "414549", cut.Length - 2, steps + 1, (r, c) => Outer(r + 2, c));
        SewPanel(edging, "34393b", 3, steps + 1, Outer);
        SewPanel(jacket, "495d54", cut.Length, 9, (r, c) =>
            Shell(r, (Opening(r) + .11f) * (c / 4f - 1f), -.009f));
        // Fold the shell around the zip tape. Its narrow peaks catch light
        // down the front when viewed almost vertically in first person.
        for (var side = -1; side <= 1; side += 2)
        {
            float[] relief = { -.012f, -.002f, .003f, .0035f, .001f };
            SewPanel(edging, "545956", cut.Length, relief.Length, (r,c) =>
            {
                var j = side > 0 ? c : relief.Length - 1 - c;
                return Shell(r, side * (Opening(r) + .020f * (j - 1)), relief[j]);
            });
        }
        coat.MaterialOverride = hem.MaterialOverride = null;
        coat.Mesh = jacket;
        hem.Mesh = edging;
        coat.Skin = hem.Skin = skin;
    }

    private void TailorBodyTrousers(MeshInstance3D trouser, Transform3D toSkeleton, int thigh, int knee, string side)
    {
        // The NPC asset uses separately closed trouser tubes hidden beneath its
        // coat. In first person those caps are visible. Retain its knee, calf and
        // ankle profiles, then join the two upper halves at a common crotch seam
        // and waistband. Both seam halves use Spine, independent of either step.
        // As*Array() below copies each Variant out of the freshly built surface
        // Array before this scope ends, so the retargeted trouser mesh and its
        // skin are unchanged; only the temporary native Array is released.
        using var arrays = trouser.Mesh.SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Select(point => toSkeleton * point).ToArray();
        var source = vertices.Distinct().ToArray();
        var sourceRings = new[] { .65f, .47f, .30f, .095f }.Select(height =>
            source.Where(point => Math.Abs(point.Y - height) < .035f).ToArray()).ToArray();
        if (sourceRings.Any(ring => ring.Length != 7))
            throw new InvalidOperationException("Aidar's source trouser profile no longer matches the imported character kit.");
        // Sample each seven-point source contour just once. The extra rows
        // put fabric at the kneecap and the boot break even at full extension.
        var sign = side == "Left" ? -1f : 1f;
        const int sides = 24;
        float[] levels = { .99f, .714f, .65f, .600f, .557f, .532f, .510f, .489f,
            .470f, .454f, .437f, .418f, .393f, .360f, .300f, .249f, .218f, .198f,
            .179f, .166f, .155f, .144f, .131f, .118f, .095f };
        var shape = new ArrayMesh();
        var sections = new Vector3[sides, 4];
        // Split UVs along the inseam. Closely spaced columns on either
        // side of the outseam form a pressed double fold.
        var angles = new float[sides + 1];
        for (var c = 0; c <= sides; ++c)
        {
            var a = (c - sides / 2) * Mathf.Tau / sides;
            if (Math.Abs(c - sides / 2) == 1) a *= .19f;
            angles[c] = a;
            if (c == sides) break;
            var direction = Mathf.Atan2(Mathf.Sin(a), sign * Mathf.Cos(a));
            for (var i = 0; i < 4; ++i)
                sections[c, i] = SampleBodyClothRing(sourceRings[i], direction);
        }

        ClothPoint Leg(int row, int column)
        {
            var j = column % sides;
            var a = angles[j];
            var x = Mathf.Cos(a);
            var z = Mathf.Sin(a);
            var uv = new Vector2(angles[column] * .089f, 1f - levels[row]);
            if (row == 0)
            {
                var waist = new Vector3(sign * .166f * Mathf.Max(0, x),
                    .99f - .25f * Mathf.Max(0, -x), .110f * z);
                return new(waist, uv, new(0, 0, 1, 0));
            }
            var h = levels[row];
            var span = h > .47f ? 0 : h > .30f ? 1 : 2;
            var t = span switch
            {
                0 => (.65f - h) / .18f,
                1 => (.47f - h) / .17f,
                _ => (.30f - h) / .205f
            };
            var v = sections[j, span].Lerp(sections[j, span + 1], Mathf.Max(0f, t));
            // Bring the upper leg in to the hip rather than continuing the
            // boot's wider stance straight through the jacket.
            var seat = Mathf.SmoothStep(.49f, .714f, h);
            v.X -= sign * seat * (.037f + x * .022f);
            v.Z *= 1f - .12f * seat;
            v.Y += h - Mathf.Min(h, .65f);
            // Diagonal compression folds below the knee, shorter, staggered
            // creases where the cuff settles on the upper. Keep the front
            // of the kneecap smooth so crouching stretches it naturally.
            var kneeFold = 1f - Mathf.SmoothStep(.018f, .105f, Mathf.Abs(h - .466f));
            var bootFold = 1f - Mathf.SmoothStep(.015f, .081f, Mathf.Abs(h - .162f));
            var wrinkle = kneeFold * (.0045f - .0025f * z) * Mathf.Sin(92*h + 2.6f*x + sign)
                + bootFold * (.005f * Mathf.Sin(126*h - 2*x + .75f*sign)
                    + .0025f * Mathf.Sin(78*h + 3*z))
                + .002f * Mathf.Cos(4*a + 3*h + sign);
            var seam = j == sides / 2 ? .0032f : Math.Abs(j - sides / 2) == 1 ? -.0015f : 0f;
            var relief = wrinkle + seam + .0055f * bootFold;
            v += new Vector3(sign*x, 0, z) * relief;
            v.X = sign * Mathf.Max(.010f, v.X * sign);
            var upper = Mathf.SmoothStep(.405f, .546f, v.Y);
            return new(v, uv, new(upper, 1f - upper, 0, 0));
        }

        SewPanel(shape, "363e48", levels.Length, sides + 1, Leg, mirror: sign < 0);
        trouser.MaterialOverride = null;
        trouser.Mesh = shape;
        trouser.Skin = BodyClothSkin(thigh, knee, _bodySpine, _bodyUpperCoat);
        trouser.SetMeta("waistPolicy", "shared spine-weighted crotch seam and waistband; source knee/calf/ankle profiles");
    }

    private static Vector3 SampleBodyClothRing(Vector3[] source, float angle)
    {
        var centre = source.Aggregate(Vector3.Zero, (sum, point) => sum + point) / source.Length;
        var ordered = source.OrderBy(point => Mathf.Atan2(point.Z - centre.Z, point.X - centre.X)).ToArray();
        var angles = ordered.Select(point => Mathf.Atan2(point.Z - centre.Z, point.X - centre.X)).ToArray();
        if (angle < angles[0]) angle += Mathf.Tau;
        for (var index = 0; index < ordered.Length; index++)
        {
            var end = index + 1 == ordered.Length ? angles[0] + Mathf.Tau : angles[index + 1];
            if (angle > end) continue;
            var weight = (angle - angles[index]) / (end - angles[index]);
            return ordered[index].CubicInterpolate(ordered[(index + 1) % ordered.Length],
                ordered[(index + ordered.Length - 1) % ordered.Length], ordered[(index + 2) % ordered.Length], weight);
        }
        throw new InvalidOperationException("Source trouser ring does not enclose its profile centre.");
    }

    /// <summary>
    /// VIS-047: the carried thing must be held by this body, not hover in front of
    /// the camera. The grip envelope is measured from the coat that is actually
    /// skinned and drawn here — its own surface extreme along the direction the
    /// player is looking — so a heavier coat moves the grip with it instead of
    /// leaving the item at a hard-coded distance. Presentation only: no collision,
    /// no custody and no interaction identity is created or moved by this query.
    /// </summary>
    internal readonly record struct CarryGrip(Vector3 Chest, Vector3 CoatFront);

    internal bool TryGetCarryGrip(Vector3 facingHorizontal, out CarryGrip grip)
    {
        grip = default;
        if (_bodyCoatMesh is not { } coat || !IsInstanceValid(coat) || coat.IsQueuedForDeletion()) return false;
        if (_visibleBody is null || !IsInstanceValid(_visibleBody) || VehicleControlled) return false;
        if (facingHorizontal.LengthSquared() < .000001f) return false;
        var facing = facingHorizontal.Normalized();
        var chest = _bodySkeleton.GlobalTransform
            * _bodySkeleton.GetBoneGlobalPose(_bodyUpperCoat).Origin;
        var bounds = coat.GetAabb();
        var front = float.NegativeInfinity;
        for (var index = 0; index < 8; index++)
        {
            var corner = coat.ToGlobal(bounds.GetEndpoint(index)) - chest;
            front = Math.Max(front, corner.Dot(facing));
        }
        if (!float.IsFinite(front)) return false;
        grip = new CarryGrip(chest, chest + facing * Math.Max(front, 0f));
        return true;
    }

    private void ResetVisibleBodyMotion()
    {
        _bodyPreviousFeet = GlobalPosition;
        _bodyGait = 0;
        _bodyLocomotionDip = 0;
        _bodyGroundTravelMeters = 0;
        _bodyLastFootContactTravelMeters = 0;
        _bodyFootContactIntervalMeters = 0;
        _bodyFootContactCount = 0;
        _bodyNextSwingLegIndex = 0;
        _bodyTraveling = false;
        _bodyWasGrounded = false;
        _bodyAirBlend = _bodyLandingCompression = 0;
        foreach (var leg in _bodyLegs)
        {
            leg.TurnPlant = leg.GaitPlant = leg.LastFootPose = null;
            leg.IsSwinging = false;
            leg.IsFootSettling = false;
            leg.FootRockRadians = leg.FootLiftMeters = 0;
            leg.SettleProgress = 1;
            leg.AirPoseProgress = 1;
            leg.AirPoseBlendActive = leg.AirPoseJustStarted = false;
            leg.SwingTravelMeters = leg.StanceTravelMeters = 0;
            leg.SwingDirection = Vector2.Zero;
            leg.SwingStartRock = leg.SwingStartLift = 0;
            leg.PlantStartTravel = 0;
            leg.TurnProgress = 1;
        }
    }

    private void SetBodyGlobalPose(int bone, Transform3D pose)
    {
        var parent = _bodySkeleton.GetBoneParent(bone);
        var parentPose = parent >= 0 ? _bodySkeleton.GetBoneGlobalPose(parent) : Transform3D.Identity;
        _bodySkeleton.SetBonePose(bone, parentPose.AffineInverse() * pose);
    }

    private void UpdateTurnPlants(bool stationary)
    {
        foreach (var leg in _bodyLegs)
        {
            if (!stationary) { leg.TurnPlant = null; leg.TurnProgress = 1; continue; }
            if (leg.TurnPlant is null)
            {
                leg.TurnPlant = leg.LastFootPose ?? leg.GaitPlant
                    ?? _bodySkeleton.GlobalTransform * new Transform3D(Basis.Identity, ProjectBodyFoot(leg.AnkleRest.Origin));
                leg.TurnProgress = 1;
            }
        }
        if (!stationary || _bodyLegs.Any(leg => leg.TurnProgress < 1)) return;
        // Keep one foot planted in the world while the other catches up with
        // the torso. A small look adjustment needs no step; a real pivot does.
        BodyLeg? next = null;
        var largestTurn = Mathf.DegToRad(25f);
        foreach (var leg in _bodyLegs)
        {
            var turn = Mathf.Acos(Mathf.Clamp(leg.TurnPlant!.Value.Basis.Z.Normalized()
                .Dot(_bodySkeleton.GlobalBasis.Z.Normalized()), -1f, 1f));
            if (turn <= largestTurn) continue;
            next = leg; largestTurn = turn;
        }
        if (next is null) return;
        next.TurnFrom = next.TurnPlant!.Value;
        next.TurnTarget = _bodySkeleton.GlobalTransform * new Transform3D(Basis.Identity, ProjectBodyFoot(next.AnkleRest.Origin));
        next.TurnProgress = 0;
    }

    private Vector3 ProjectBodyFoot(Vector3 foot)
    {
        var at = _bodySkeleton.ToGlobal(foot);
        using var query = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * .22f,
            at - Vector3.Up * .38f, CollisionMask, _bodyFloorExclude);
        // IntersectRay() hands out a fresh caller-owned Dictionary; the query is
        // already disposed. Only the normal and position are read from it, so
        // releasing it here cannot change a projected foot height.
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count > 0 && hit["normal"].AsVector3().Y > .70f)
            foot.Y = _bodySkeleton.ToLocal(hit["position"].AsVector3()).Y + .095f;
        return foot;
    }

    private Vector3 BodyDirectionInSkeleton(Vector2 movement)
    {
        if (movement.LengthSquared() < .000001f) return Vector3.Back;
        var direction = _bodySkeleton.GlobalBasis.Inverse() * new Vector3(movement.X, 0, movement.Y).Normalized();
        direction.Y = 0;
        return direction.LengthSquared() > .000001f ? direction.Normalized() : Vector3.Back;
    }

    private float BodyStanceTravel(BodyLeg leg, Vector3 hipShift, Vector3 direction)
    {
        var foot = leg.GaitPlant is { } plant
            ? (_bodySkeleton.GlobalTransform.AffineInverse() * plant).Origin
            : leg.AnkleRest.Origin;
        var hip = leg.ThighRest.Origin + hipShift;
        // Use the same physical reach limit as the final two-bone solve. The
        // stance factor below keeps a quarter of the resulting travel window
        // in reserve for slopes and steps; subtracting another 35 mm here can
        // collapse that window to the 20 mm minimum step length.
        var reach = Math.Max(.05f, leg.UpperLength + leg.LowerLength - .001f);
        var vertical = foot.Y - hip.Y;
        var planarReach = Mathf.Sqrt(Math.Max(0, reach * reach - vertical * vertical));
        var horizontalDirection = new Vector2(direction.X, direction.Z).Normalized();
        if (horizontalDirection.LengthSquared() < .000001f) horizontalDirection = Vector2.Up;
        var offset = new Vector2(foot.X - hip.X, foot.Z - hip.Z);
        var along = offset.Dot(horizontalDirection);
        var across = offset - horizontalDirection * along;
        var available = along + Mathf.Sqrt(Math.Max(0, planarReach * planarReach - across.LengthSquared()));
        // Stance consumes only three quarters of the measured leg reach. The
        // remaining margin lets the existing two-bone IK absorb slopes/steps
        // without stretching the imported trousers or boot. This is a per-foot
        // reachable travel window, not a fixed cadence shared by every direction.
        return Mathf.Clamp(available * .75f, .02f, .65f);
    }

    private void BeginBodyFootSettle(BodyLeg leg)
    {
        if (leg.LastFootPose is not { } last)
        {
            leg.IsSwinging = false;
            return;
        }

        var soleOffset = leg.AnkleRest.AffineInverse() * leg.Sole;
        var fromSole = last * soleOffset;
        var neutralBasis = last.Basis * new Basis(Vector3.Right, -leg.FootRockRadians);
        var neutralOrigin = fromSole - neutralBasis * soleOffset;
        var neutralLocal = _bodySkeleton.GlobalTransform.AffineInverse()
            * new Transform3D(neutralBasis, neutralOrigin);
        var targetOrigin = ProjectBodyFoot(neutralLocal.Origin);
        leg.SettleTargetFoot = _bodySkeleton.GlobalTransform
            * new Transform3D(neutralLocal.Basis, targetOrigin);
        leg.SettleFromSole = fromSole;
        leg.SettleTargetSole = leg.SettleTargetFoot * soleOffset;
        leg.SettleStartRock = leg.FootRockRadians;
        leg.SettleStartLift = leg.FootLiftMeters;
        leg.SettleProgress = 0;
        leg.IsFootSettling = true;
        leg.IsSwinging = false;
        leg.GaitPlant = null;
    }

    private static float BodyForwardLead(BodyLeg leg, Vector3 hipShift, Vector3 direction)
    {
        var alongDirection = direction.Normalized();
        // Match BodyStanceTravel and the final IK reach. The former 4 cm
        // deduction exceeded the moving hip's 2 cm dip, made the square-root
        // negative on the imported nearly straight legs, and erased all lead.
        var safeReach = Math.Max(.05f, leg.UpperLength + leg.LowerLength - .001f);
        var offset = leg.AnkleRest.Origin - (leg.ThighRest.Origin + hipShift);
        var along = offset.Dot(alongDirection);
        var across = offset - alongDirection * along;
        var maximumAlong = Mathf.Sqrt(Math.Max(0, safeReach * safeReach - across.LengthSquared()));
        // Keep a small but visible lead at touchdown, bounded by the actual
        // leg envelope at the lowered moving hip. The final two-bone solve still
        // clamps to the exact imported thigh and shin lengths.
        return Mathf.Clamp(maximumAlong - along, 0f, .26f);
    }

    private void RecordBodyFootContact()
    {
        if (_bodyFootContactCount > 0)
            _bodyFootContactIntervalMeters = Math.Max(0, _bodyGroundTravelMeters - _bodyLastFootContactTravelMeters);
        _bodyLastFootContactTravelMeters = _bodyGroundTravelMeters;
        _bodyFootContactCount++;
    }

    private void UpdateGroundFootCycle(Vector3 hipShift, Vector3 travelDirection, Vector2 actualMovement)
    {
        if (_bodyLegs.Count != 2 || !_bodyTraveling || _bodyLegs.Any(leg => leg.IsFootSettling)) return;
        var activeSwingIndex = _bodyLegs.FindIndex(leg => leg.IsSwinging);
        if (activeSwingIndex >= 0)
        {
            var swinging = _bodyLegs[activeSwingIndex];
            var travel = (float)Math.Max(0, _bodyGroundTravelMeters - swinging.SwingStartTravel);
            var actualDirection = actualMovement.Normalized();
            if (swinging.SwingDirection.LengthSquared() > .000001f
                && actualDirection.LengthSquared() > .000001f
                && swinging.SwingDirection.Dot(actualDirection) < 0f)
            {
                var reversalSupportWindow = BodyStanceTravel(_bodyLegs[1 - activeSwingIndex], hipShift, travelDirection);
                var reversalDistance = Mathf.Max(.02f, Math.Min(.55f, reversalSupportWindow * .85f));

                // Start the reversed arc from the ankle pose the skeleton is
                // displaying now. Remove this swing's lift/rock from its base
                // pose, then carry those offsets into the new arc exactly once.
                var visibleFoot = _bodySkeleton.GlobalTransform
                    * _bodySkeleton.GetBoneGlobalPose(swinging.Ankle);
                var visibleLocal = _bodySkeleton.GlobalTransform.AffineInverse() * visibleFoot;
                var soleOffset = swinging.AnkleRest.AffineInverse() * swinging.Sole;
                var neutralBasis = visibleLocal.Basis
                    * new Basis(Vector3.Right, -swinging.FootRockRadians);
                var neutralOrigin = visibleLocal.Origin + visibleLocal.Basis * soleOffset
                    - neutralBasis * soleOffset - Vector3.Up * swinging.FootLiftMeters;
                swinging.SwingFrom = _bodySkeleton.GlobalTransform
                    * new Transform3D(neutralBasis, neutralOrigin);
                swinging.SwingStartLift = swinging.FootLiftMeters;
                swinging.SwingStartRock = swinging.FootRockRadians;
                swinging.SwingStartTravel = _bodyGroundTravelMeters;
                swinging.SwingTravelMeters = reversalDistance;
                swinging.SwingDirection = actualDirection;
                var reversalLead = BodyForwardLead(swinging, hipShift, travelDirection);
                var reversalTargetLocal = swinging.AnkleRest.Origin + travelDirection * (reversalDistance + reversalLead);
                swinging.SwingTarget = _bodySkeleton.GlobalTransform
                    * new Transform3D(Basis.Identity, ProjectBodyFoot(reversalTargetLocal));
                travel = 0;
            }
            var progress = Mathf.Clamp(travel / Math.Max(.02f, swinging.SwingTravelMeters), 0f, 1f);
            if (progress < 1f) return;

            swinging.IsSwinging = false;
            swinging.GaitPlant = swinging.SwingTarget;
            swinging.PlantStartTravel = _bodyGroundTravelMeters;
            swinging.StanceTravelMeters = BodyStanceTravel(swinging, hipShift, travelDirection);
            _bodyNextSwingLegIndex = 1 - activeSwingIndex;
            RecordBodyFootContact();
            return;
        }

        var step = _bodyLegs[_bodyNextSwingLegIndex];
        var support = _bodyLegs[1 - _bodyNextSwingLegIndex];
        if (step.GaitPlant is null || support.GaitPlant is null) return;
        var travelFromPlant = (float)Math.Max(0, _bodyGroundTravelMeters - step.PlantStartTravel);
        var stepFootLocal = _bodySkeleton.GlobalTransform.AffineInverse() * step.GaitPlant.Value;
        var stepHip = step.ThighRest.Origin + hipShift;
        var stepReach = step.UpperLength + step.LowerLength - .04f;
        var stepNearReach = (stepFootLocal.Origin - stepHip).Length() >= stepReach * .94f;
        var supportWindow = BodyStanceTravel(support, hipShift, travelDirection);
        // Start the first foot transfer as soon as actual movement begins; the
        // opposite sole stays planted while the torso moves through its reach.
        var firstTransfer = _bodyFootContactCount == 0;
        if (!firstTransfer && travelFromPlant < step.StanceTravelMeters && !stepNearReach) return;

        // Land before the opposite planted leg reaches its safe IK envelope.
        // The small margin also gives the next foot a grounded contact frame.
        var swingDistance = Mathf.Max(.02f, Math.Min(.55f, supportWindow * .85f));
        step.SwingFrom = step.GaitPlant.Value;
        step.SwingStartTravel = _bodyGroundTravelMeters;
        step.SwingTravelMeters = swingDistance;
        step.SwingDirection = actualMovement.Normalized();
        step.SwingStartLift = step.SwingStartRock = 0;
        var lead = BodyForwardLead(step, hipShift, travelDirection);
        var targetLocal = step.AnkleRest.Origin + travelDirection * (swingDistance + lead);
        step.SwingTarget = _bodySkeleton.GlobalTransform
            * new Transform3D(Basis.Identity, ProjectBodyFoot(targetLocal));
        step.GaitPlant = null;
        step.StanceTravelMeters = 0;
        step.IsSwinging = true;
    }

    private void UpdateVisibleBody(double delta, bool moving)
    {
        if (_visibleBody is null || VehicleControlled) return;
        var movement = new Vector2(GlobalPosition.X - _bodyPreviousFeet.X, GlobalPosition.Z - _bodyPreviousFeet.Z);
        _bodyPreviousFeet = GlobalPosition;
        var distance = movement.Length();
        if (distance > .6f) { movement = Vector2.Zero; distance = 0; }
        var grounded = IsOnFloor() && !IsClimbingLadder;
        _bodyTraveling = grounded && distance > .0005f;
        if (grounded && distance > .0001f)
        {
            _bodyGroundTravelMeters += distance;
        }
        AdvanceStride(grounded ? distance : 0f, (float)delta);
        if (_bodyFootContactIntervalMeters > .001f)
        {
            var intervalProgress = Mathf.Clamp((float)((_bodyGroundTravelMeters - _bodyLastFootContactTravelMeters)
                / _bodyFootContactIntervalMeters), 0f, 1f);
            _bodyGait = (_bodyFootContactCount & 1) == 0
                ? intervalProgress * .5f
                : .5f + intervalProgress * .5f;
        }
        var wasGrounded = _bodyWasGrounded;
        var tookOff = wasGrounded && !grounded;
        if (grounded && !wasGrounded)
            _bodyLandingCompression = Mathf.Clamp(-_bodyVerticalSpeedBeforeMove * .006f, 0, .025f);
        if (_modalOpen || grounded)
        {
            foreach (var leg in _bodyLegs)
            {
                leg.AirPoseBlendActive = leg.AirPoseJustStarted = false;
                leg.AirPoseProgress = 1;
            }
        }
        else if (tookOff)
        {
            foreach (var leg in _bodyLegs)
            {
                leg.AirPoseBlendActive = false;
                leg.AirPoseProgress = 0;
                if (leg.LastFootPose is not { } last) continue;
                var priorLocal = _bodySkeleton.GlobalTransform.AffineInverse() * last;
                var offset = priorLocal.Origin - leg.AnkleRest.Origin;
                if (offset.Length() > .35f) offset = offset.Normalized() * .35f;
                // A short, local transition preserves the launch pose without
                // pinning the boot to its takeoff world position during flight.
                var priorRotation = priorLocal.Basis.Orthonormalized().GetRotationQuaternion();
                var priorAngle = priorRotation.GetAngle();
                var priorAxis = priorRotation.GetAxis();
                var boundedBasis = priorAngle > .18f && priorAxis.LengthSquared() > .000001f
                    ? new Basis(new Quaternion(priorAxis.Normalized(), .18f))
                    : priorLocal.Basis.Orthonormalized();
                leg.AirPoseFrom = new Transform3D(boundedBasis, leg.AnkleRest.Origin + offset);
                leg.AirPoseBlendActive = true;
                leg.AirPoseJustStarted = true;
            }
        }
        _bodyWasGrounded = grounded;
        _bodyAirBlend = Mathf.MoveToward(_bodyAirBlend, grounded ? 0f : 1f,
            (float)delta * (grounded ? 8f : 5f));
        _bodyLandingCompression = Mathf.MoveToward(_bodyLandingCompression, 0f, (float)delta * .20f);
        _bodyCrouch = Mathf.MoveToward(_bodyCrouch, IsCrouching ? 1 : 0, (float)delta * 3.8f);
        // Keep a subtle gait dip through takeoff/stop; planted-foot reach is
        // recalculated from this same hip shift during the transition.
        _bodyLocomotionDip = Mathf.MoveToward(_bodyLocomotionDip,
            _bodyTraveling && !IsCrouching ? 1f : 0f, (float)delta * 7f);
        var hipShift = new Vector3(0, -.27f * _bodyCrouch - .02f * _bodyLocomotionDip
                - .018f * _bodyAirBlend - _bodyLandingCompression,
            -.10f * _bodyCrouch);
        var localTravelDirection = BodyDirectionInSkeleton(movement);

        if (grounded)
        {
            foreach (var leg in _bodyLegs)
            {
                if (!_bodyTraveling)
                {
                    // Bring a mid-swing sole to the floor while its rocker
                    // unwinds. Keep the other foot's existing world plant.
                    if (leg.IsSwinging && !leg.IsFootSettling)
                    {
                        _bodyNextSwingLegIndex = 1 - _bodyLegs.IndexOf(leg);
                        BeginBodyFootSettle(leg);
                    }
                    if (!leg.IsFootSettling)
                    {
                        if (leg.LastFootPose is { } last) leg.GaitPlant = last;
                        if (leg.GaitPlant is null)
                            leg.GaitPlant = _bodySkeleton.GlobalTransform
                                * new Transform3D(Basis.Identity, ProjectBodyFoot(leg.AnkleRest.Origin));
                        leg.IsSwinging = false;
                        leg.FootRockRadians = leg.FootLiftMeters = 0;
                        leg.StanceTravelMeters = 0;
                        leg.PlantStartTravel = _bodyGroundTravelMeters;
                    }
                }
                else if (leg.GaitPlant is null && !leg.IsSwinging && !leg.IsFootSettling)
                {
                    leg.GaitPlant = _bodySkeleton.GlobalTransform
                        * new Transform3D(Basis.Identity, ProjectBodyFoot(leg.AnkleRest.Origin));
                    leg.PlantStartTravel = _bodyGroundTravelMeters;
                    leg.StanceTravelMeters = BodyStanceTravel(leg, hipShift, localTravelDirection);
                }
                else if (_bodyTraveling && leg.GaitPlant is not null && leg.StanceTravelMeters <= 0)
                {
                    leg.PlantStartTravel = _bodyGroundTravelMeters;
                    leg.StanceTravelMeters = BodyStanceTravel(leg, hipShift, localTravelDirection);
                }
            }
        }
        else
        {
            foreach (var leg in _bodyLegs)
            {
                leg.GaitPlant = null;
                leg.TurnPlant = null;
                leg.IsSwinging = false;
                leg.IsFootSettling = false;
                leg.StanceTravelMeters = 0;
            }
        }

        UpdateTurnPlants(grounded && !_bodyTraveling && !_bodyLegs.Any(leg => leg.IsFootSettling)
            && _bodyCrouch < .001f && !_modalOpen);
        // A world-space plant must also fit when the capsule moves or steps
        // upward. Previously only turning plants lowered the visual pelvis;
        // walking plants were pulled off the floor by the final IK clamp.
        foreach (var leg in _bodyLegs.Where(leg => grounded && (leg.TurnPlant is not null || leg.GaitPlant is not null)))
        {
            var plant = leg.TurnPlant ?? leg.GaitPlant;
            var foot = _bodySkeleton.ToLocal(plant!.Value.Origin);
            var flat = new Vector2(foot.X - leg.ThighRest.Origin.X, foot.Z - leg.ThighRest.Origin.Z);
            var reach = leg.UpperLength + leg.LowerLength - .01f;
            var height = Mathf.Sqrt(Math.Max(0, reach * reach - flat.LengthSquared()));
            hipShift.Y = Math.Min(hipShift.Y, foot.Y + height - leg.ThighRest.Origin.Y);
        }
        _bodySkeleton.SetBonePosePosition(_bodySpine, _bodySpineRest + hipShift);
        SetBodyGlobalPose(_bodyUpperCoat, new(Basis.Identity.Scaled(new Vector3(1, 1f - .60f * _bodyCrouch, 1)),
            _bodyUpperCoatRest.Origin + hipShift));
        if (grounded) UpdateGroundFootCycle(hipShift, localTravelDirection, movement);
        foreach (var leg in _bodyLegs)
        {
            var footBasis = Basis.Identity;
            var foot = leg.AnkleRest.Origin;
            var soleOffset = leg.AnkleRest.AffineInverse() * leg.Sole;
            var turnLift = 0f;
            var projectedByPose = false;
            if (leg.TurnPlant is { } plant)
            {
                if (leg.TurnProgress < 1)
                {
                    leg.TurnProgress = Math.Min(1, leg.TurnProgress + (float)delta / .20f);
                    plant = leg.TurnFrom.InterpolateWith(leg.TurnTarget, Mathf.SmoothStep(0, 1, leg.TurnProgress));
                    leg.TurnPlant = plant;
                    turnLift = Mathf.Sin(leg.TurnProgress * Mathf.Pi) * .045f / _bodySkeleton.GlobalBasis.Scale.Y;
                }
                var localPlant = _bodySkeleton.GlobalTransform.AffineInverse() * plant;
                foot = localPlant.Origin;
                footBasis = localPlant.Basis;
                leg.FootRockRadians = leg.FootLiftMeters = 0;
                projectedByPose = true;
            }

            if (grounded && leg.TurnPlant is null)
            {
                if (leg.IsFootSettling)
                {
                    leg.SettleProgress = Math.Min(1, leg.SettleProgress + (float)delta / .12f);
                    var eased = Mathf.SmoothStep(0, 1, leg.SettleProgress);
                    var sole = leg.SettleFromSole.Lerp(leg.SettleTargetSole, eased);
                    leg.FootRockRadians = Mathf.Lerp(leg.SettleStartRock, 0, eased);
                    leg.FootLiftMeters = Mathf.Lerp(leg.SettleStartLift, 0, eased);
                    var worldBasis = leg.SettleTargetFoot.Basis
                        * new Basis(Vector3.Right, leg.FootRockRadians);
                    var worldOrigin = sole - worldBasis * soleOffset;
                    var localPose = _bodySkeleton.GlobalTransform.AffineInverse()
                        * new Transform3D(worldBasis, worldOrigin);
                    foot = localPose.Origin;
                    footBasis = localPose.Basis;
                    projectedByPose = true;
                    if (leg.SettleProgress >= 1)
                    {
                        leg.GaitPlant = leg.SettleTargetFoot;
                        leg.IsFootSettling = false;
                        leg.FootRockRadians = leg.FootLiftMeters = 0;
                        leg.PlantStartTravel = _bodyGroundTravelMeters;
                        leg.StanceTravelMeters = 0;
                        RecordBodyFootContact();
                    }
                }
                else if (leg.IsSwinging)
                {
                    var travel = (float)Math.Max(0, _bodyGroundTravelMeters - leg.SwingStartTravel);
                    var progress = Mathf.Clamp(travel / Math.Max(.02f, leg.SwingTravelMeters), 0f, 1f);
                    var eased = Mathf.SmoothStep(0, 1, progress);
                    var swingWorld = leg.SwingFrom.InterpolateWith(leg.SwingTarget, eased);
                    var neutralLocal = _bodySkeleton.GlobalTransform.AffineInverse() * swingWorld;
                    // Both endpoints already have ground support. Re-projecting
                    // this moving point every frame jumped its baseline to the
                    // next tread at the ray's edge, even during a smooth arc.
                    var sine = Mathf.Sin(progress * Mathf.Pi);
                    var liftWave = sine * sine;
                    var rockWave = Mathf.Sin(progress * Mathf.Tau) * sine;
                    var rise = Mathf.Max(0, leg.SwingTarget.Origin.Y - leg.SwingFrom.Origin.Y)
                        / _bodySkeleton.GlobalBasis.Scale.Y;
                    leg.FootLiftMeters = liftWave * (.065f + rise * .25f) + leg.SwingStartLift
                        * (1f - progress) * (1f - Mathf.Abs(liftWave));
                    leg.FootRockRadians = rockWave * .10f + leg.SwingStartRock
                        * (1f - progress) * (1f - Mathf.Abs(rockWave));
                    var sole = neutralLocal.Origin + neutralLocal.Basis * soleOffset
                        + Vector3.Up * leg.FootLiftMeters;
                    footBasis = neutralLocal.Basis * new Basis(Vector3.Right, leg.FootRockRadians);
                    foot = sole - footBasis * soleOffset;
                    projectedByPose = true;
                }
                else if (leg.GaitPlant is { } gaitPlant)
                {
                    var localPlant = _bodySkeleton.GlobalTransform.AffineInverse() * gaitPlant;
                    foot = localPlant.Origin;
                    footBasis = localPlant.Basis;
                    leg.FootRockRadians = leg.FootLiftMeters = 0;
                    projectedByPose = true;
                }
            }

            if (grounded && !projectedByPose)
                foot = ProjectBodyFoot(foot);
            else if (!grounded)
            {
                leg.FootRockRadians = Mathf.MoveToward(leg.FootRockRadians, 0, (float)delta * 1.5f);
                leg.FootLiftMeters = Mathf.MoveToward(leg.FootLiftMeters, 0, (float)delta * .55f);
                footBasis *= new Basis(Vector3.Right, leg.FootRockRadians);
                var sole = foot + footBasis * soleOffset
                    + Vector3.Up * (.035f * _bodyAirBlend + leg.FootLiftMeters);
                foot = sole - footBasis * soleOffset;
                if (leg.AirPoseBlendActive)
                {
                    if (leg.AirPoseJustStarted)
                        leg.AirPoseJustStarted = false;
                    else
                        leg.AirPoseProgress = Math.Min(1, leg.AirPoseProgress + (float)delta / .12f);
                    var eased = Mathf.SmoothStep(0, 1, leg.AirPoseProgress);
                    var airPose = leg.AirPoseFrom.InterpolateWith(new Transform3D(footBasis, foot), eased);
                    footBasis = airPose.Basis;
                    foot = airPose.Origin;
                    if (leg.AirPoseProgress >= 1) leg.AirPoseBlendActive = false;
                }
            }
            foot.Y += turnLift;
            var hip = leg.ThighRest.Origin + hipShift;
            var offset = foot - hip;
            var reach = Mathf.Clamp(offset.Length(), .05f, leg.UpperLength + leg.LowerLength - .001f);
            var direction = offset.Normalized();
            var along = (leg.UpperLength * leg.UpperLength - leg.LowerLength * leg.LowerLength + reach * reach) / (2 * reach);
            var bend = (Vector3.Back - direction * direction.Dot(Vector3.Back)).Normalized();
            var knee = hip + direction * along + bend * Mathf.Sqrt(Math.Max(0, leg.UpperLength * leg.UpperLength - along * along));
            // Clamp an unreachable foot to the leg length instead of stretching
            // its imported trouser mesh while stepping near a raised edge.
            foot = hip + direction * reach;
            var thighTurn = new Quaternion((leg.KneeRest.Origin - leg.ThighRest.Origin).Normalized(), (knee - hip).Normalized());
            var shinTurn = new Quaternion((leg.AnkleRest.Origin - leg.KneeRest.Origin).Normalized(), (foot - knee).Normalized());
            SetBodyGlobalPose(leg.Thigh, new(new Basis(thighTurn) * leg.ThighRest.Basis, hip));
            SetBodyGlobalPose(leg.Knee, new(new Basis(shinTurn), knee));
            SetBodyGlobalPose(leg.Ankle, new(footBasis, foot));
            leg.LastFootPose = _bodySkeleton.GlobalTransform * new Transform3D(footBasis, foot);
        }
    }
}
