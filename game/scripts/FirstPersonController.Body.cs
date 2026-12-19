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
    private int _bodyWaist;
    private Transform3D _bodyUpperCoatRest;
    private MeshInstance3D? _bodyCoatMesh;
    private Transform3D? _standingBodyTransform;
    private Transform3D _nivaBodyInCabin, _nivaCabinToRig;
    private float _nivaPedalReach, _nivaBrakeBlend;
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
        _bodyWaist = AddBodyBone("AidarWaist", _bodySpine, new(Basis.Identity, new(0, .82f, 0)));
        PrepareBodyCoat(selected.Single(mesh => mesh.Name == "CouncilWitness_Body_LOD0"),
            selected.Single(mesh => mesh.Name == "CouncilWitness_CoatHem_LOD0"));
        foreach (var side in new[] { "Left", "Right" })
            PrepareBodyLeg(selected.Single(mesh => mesh.Name == $"{BodyPrefix}_Trouser{side}_LOD0"),
                selected.Single(mesh => mesh.Name == $"{BodyPrefix}_Boot{side}_LOD0"), side);
        InitializeFootwearPresentation(selected);
        // The indoor pair shares the fitted last. Add the outdoor trim only
        // after that copy is made, so a sock never inherits laces or eyelets.
        for (var i = 0; i < _bodyFootwear.Count; ++i)
            LaceBodyBoot(_bodyFootwear[i].Boots, _bodyLegs[i].Sole, i == 0 ? -1 : 1);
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

    // All pieces of one finish are sewn into one indexed surface. Zipper
    // teeth, cord tips and stitches do not add nodes or individual draws.
    // The CPU constructs these only once, then the existing bones move them.
    private sealed class GarmentPanel
    {
        private readonly List<Vector3> _points = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<Vector2> _uv = new();
        private readonly List<float> _weights = new();
        private readonly List<int> _indices = new();

        public void Grid(int rows, int columns, Func<int, int, ClothPoint> sample,
            bool mirror = false, bool closeBottom = false, bool wrap = false)
        {
            var start = _points.Count;
            for (var r = 0; r < rows; ++r)
            for (var c = 0; c < columns; ++c)
            {
                var point = sample(r,c);
                _points.Add(point.Position);
                _normals.Add(Vector3.Zero);
                _uv.Add(point.Uv);
                for (var i = 0; i < 4; ++i) _weights.Add(point.Weights[i]);
                if (r == 0 || c == 0) continue;
                var d = _points.Count - 1;
                var a = d - columns - 1;
                Face(a, mirror ? a + 1 : d - 1, d);
                Face(a, d, mirror ? d - 1 : a + 1);
            }
            if (closeBottom)
                for (int c = 1; c < columns - 2; ++c) Face(start, start+c, start+c+1);
            if (!wrap) return;
            for (int r = 0; r < rows; ++r)
            {
                // Duplicate UVs at the inseam without splitting its normals.
                var a = start + columns*r;
                var b = a + columns - 1;
                _normals[a] = _normals[b] = _normals[a] + _normals[b];
            }
        }

        private void Face(int a, int b, int c)
        {
            // Clockwise is front in Godot. Sum unit normals so a narrow
            // turned edge keeps its influence against a broad cloth panel.
            var n = (_points[c] - _points[a]).Cross(_points[b] - _points[a]).Normalized();
            _normals[a] += n;
            _normals[b] += n;
            _normals[c] += n;
            _indices.Add(a); _indices.Add(b); _indices.Add(c);
        }

        public void Sew(ArrayMesh mesh, Material material)
        {
            var binds = new int[_weights.Count];
            for (var i = 0; i < binds.Length; ++i) binds[i] = i % 4;
            using var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _points.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.Select(v => v.Normalized()).ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = _uv.ToArray();
            arrays[(int)Mesh.ArrayType.Bones] = binds;
            arrays[(int)Mesh.ArrayType.Weights] = _weights.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = _indices.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
        }
    }

    private static Material BodyFabric(string dye) => PainterlyMaterialLibrary.ForMovingCloth(dye);

    private static Material BodyHardware(string color) => new StandardMaterial3D
    {
        AlbedoColor = new Color(color), Metallic = .58f, Roughness = .46f
    };

    // Both the sole and indoor derivative retain the original ankle, cuff
    // height, width limits and 20 mm welt. The arch is deeper on the inside.
    private static readonly (float Y, float Half, float Back, float Toe)[] BootLast =
    {
        (0,.036f,-.060f,.060f), (0,.069f,-.136f,.136f), (.003f,.074f,-.139f,.139f),
        (.016f,.074f,-.139f,.139f), (.020f,.075f,-.140f,.140f), (.022f,.071f,-.136f,.138f),
        (.036f,.071f,-.135f,.136f), (.051f,.069f,-.133f,.129f), (.061f,.067f,-.131f,.107f),
        (.077f,.064f,-.130f,.063f), (.096f,.061f,-.129f,.035f), (.118f,.057f,-.126f,.015f),
        (.134f,.056f,-.126f,.010f), (.141f,.059f,-.128f,.013f),
        (.145f,.055f,-.124f,.009f), (.145f,.045f,-.114f,-.001f)
    };

    private static ClothPoint BootSurface(Vector3 sole, float height, int side, float row, float angle, float lift = 0)
    {
        var i = Mathf.Min((int)row, BootLast.Length - 2);
        var a = BootLast[i];
        var b = BootLast[i+1];
        float Mix(float x, float y) => Mathf.Lerp(x,y,row-i);
        var h = Mix(a.Y,b.Y);
        h += (height - .145f) * Mathf.SmoothStep(.118f, .134f, h);
        var s = Mathf.Sin(angle);
        var c = Mathf.Cos(angle);
        var u = .5f + .5f * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), .78f);
        var arch = (.15f - .065f * side * s) * Mathf.Exp(-Mathf.Pow((u-.35f)/.18f, 2));
        var reach = row == 0 ? 0f : 1 - Mathf.SmoothStep(.07f, .13f, h);
        var x = Mix(a.Half,b.Half) * Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), .73f)
            * (1 + reach * (.069f*c - arch)) - side * .005f * u*u*u * reach;
        var pos = sole + new Vector3(x, h + lift, Mathf.Lerp(Mix(a.Back,b.Back), Mix(a.Toe,b.Toe), u) + lift);
        return new(pos, new(angle * .092f, h), new(1,0,0,0));
    }

    private static ArrayMesh ShapeBodyBoot(Vector3 sole, float height, int side)
    {
        const int steps = 32;
        ClothPoint Row(int r, int c) => BootSurface(sole,height,side,r,Mathf.Tau*c/steps);
        var boot = new ArrayMesh();
        var soleBand = new GarmentPanel();
        var leather = new GarmentPanel();
        soleBand.Grid(6, steps+1, Row, closeBottom: true, wrap: true);
        leather.Grid(BootLast.Length-5, steps+1, (r,c) => Row(r+5,c), wrap: true);
        soleBand.Sew(boot, BodyFabric("28282a"));
        leather.Sew(boot, PainterlyMaterialLibrary.ForColor("49392f", "leather"));
        return boot;
    }

    private static void LaceBodyBoot(ArrayMesh boot, Vector3 sole, int side)
    {
        var leather = new GarmentPanel();
        var laces = new GarmentPanel();
        var metal = new GarmentPanel();
        var height = boot.GetAabb().Size.Y;
        ClothPoint At(float row, float angle, float lift) => BootSurface(sole,height,side,row,angle,lift);
        // Rolled toe seam, tongue and the two leather facings.
        leather.Grid(4,17,(r,c) =>
        {
            var t = (c-8)*.127f;
            return At(7.78f + .36f*t*t + .055f*r, t, r is 1 or 2 ? .0019f : .0003f);
        });
        laces.Grid(2,17,(r,c) =>
        {
            var t = (c-8)*.127f;
            return At(7.84f + .36f*t*t + .039f*r, t, .0021f);
        });
        leather.Grid(10,11,(r,c) => At(8f + .485f*r, (c-5)*.084f, .0015f));
        for (var edge = -1; edge <= 1; edge += 2)
        {
            leather.Grid(10,5,(r,c) => At(8.15f+.45f*r, edge*(.325f+.086f*c),
                c switch { 0 => .0005f, 1 => .0035f, 4 => .0003f, _ => .0027f }), mirror: edge < 0);
            for (int level = 0; level < 4; level++)
            {
                var row = 8.44f + .98f*level;
                // Rim in the tangent plane of the instep. Each upper
                // crossing arches just above the lower tape in its middle.
                metal.Grid(2,9,(r,c) =>
                {
                    float t = Mathf.Tau*c/8;
                    float radius = r == 0 ? .0044f : .0021f;
                    var p = At(row, edge*.435f, .0043f);
                    return p with { Position = p.Position + new Vector3(
                        Mathf.Cos(t), .707f*Mathf.Sin(t), -.707f*Mathf.Sin(t)) * radius };
                }, wrap: true);
                if (level == 3) continue;
                laces.Grid(3,13,(r,c) =>
                {
                    float u = c/12f;
                    var t = .435f * (2*u-1);
                    var v = row + .98f * (edge > 0 ? u : 1-u) + (r-1)*.095f;
                    var lift = .0042f + (.001f + .001f*edge)*Mathf.Sin(Mathf.Pi*u);
                    return At(v,t,lift + (r==1 ? .0008f : 0));
                });
            }
        }
        leather.Sew(boot, PainterlyMaterialLibrary.ForColor("352c27", "leather"));
        laces.Sew(boot, BodyFabric("927953"));
        metal.Sew(boot, BodyHardware("726254"));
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
        var shell = new GarmentPanel();
        var hoodie = new GarmentPanel();
        var facing = new GarmentPanel();
        var binding = new GarmentPanel();
        var brass = new GarmentPanel();
        var cords = new GarmentPanel();

        // Cross sections in metres. The lower front opens over each thigh.
        // Narrow the waist, then build out the yoke and roll the collar back.
        (float Y, float Width, float Depth)[] cut = {
            (.772f,.218f,.146f), (.777f,.219f,.148f), (.785f,.218f,.147f),
            (.799f,.216f,.146f), (.824f,.214f,.144f), (.846f,.210f,.143f),
            (.869f,.207f,.142f), (.890f,.203f,.141f), (.914f,.198f,.139f),
            (.935f,.195f,.135f), (.951f,.194f,.135f), (.968f,.192f,.133f),
            (.987f,.190f,.131f), (1.004f,.190f,.133f), (1.021f,.190f,.135f),
            (1.040f,.190f,.136f), (1.060f,.191f,.135f), (1.085f,.192f,.136f),
            (1.110f,.194f,.139f), (1.134f,.196f,.141f), (1.151f,.198f,.142f),
            (1.174f,.200f,.144f), (1.195f,.202f,.146f), (1.216f,.204f,.147f),
            (1.237f,.205f,.148f), (1.258f,.207f,.147f), (1.280f,.209f,.146f),
            (1.302f,.211f,.145f), (1.323f,.213f,.144f), (1.343f,.214f,.142f),
            (1.363f,.211f,.139f), (1.384f,.192f,.131f), (1.399f,.154f,.112f),
            (1.415f,.119f,.096f), (1.427f,.099f,.083f), (1.442f,.074f,.065f)
        };
        (float Width, float Depth) SizeAt(float h)
        {
            var i = 1;
            while (i < cut.Length-1 && h > cut[i].Y) ++i;
            var a = cut[i-1];
            var b = cut[i];
            var t = Mathf.Clamp((h-a.Y)/(b.Y-a.Y),0f,1f);
            return (Mathf.Lerp(a.Width,b.Width,t), Mathf.Lerp(a.Depth,b.Depth,t));
        }

        // A raised ridge with a shorter compression shadow on one side.
        static float Fold(float distance, float width)
        {
            var t = distance / width;
            return Mathf.Exp(-t*t) - .58f*Mathf.Exp(-1.6f*(t+1.32f)*(t+1.32f));
        }

        ClothPoint Shell(float h, float angle, float lift = 0f)
        {
            var (width,depth) = SizeAt(h);
            var x = Mathf.Sin(angle);
            var z = Mathf.Cos(angle);
            var side = Mathf.Abs(x);
            var loose = 1f - Mathf.SmoothStep(.772f,.982f,h);
            var ease = .004f*Mathf.Cos(7*angle + 5*h) + .0035f*Mathf.Sin(11*angle - 7*h);
            // Diagonal buckles from pocket corners and elbows fade away
            // towards the stiffer centre tape. Keep the two sides distinct.
            var tension = Mathf.SmoothStep(.04f,.46f,side);
            var folds = loose*ease + tension * (
                .0080f * Fold(h - .932f + .116f*side - .024f*x, .021f)
              + .0065f * Fold(h - .968f - .066f*side + .025f*x, .020f)
              + .0090f * Fold(h - 1.056f + .101f*side + .018f*x, .025f)
              + .0050f * Fold(h - 1.188f + .085f*side - .040f*x, .032f)
              + .0060f * Fold(h - 1.218f - .074f*side + .018f*x, .037f));
            var y = h + loose*(.015f*x*x + .018f*z + .004f*Mathf.Sin(5*angle+.3f))
                - .022f*x*x*Mathf.SmoothStep(1.25f,1.36f,h);
            var point = new Vector3(x*(width+folds+lift), y, z*(depth+folds+lift));
            var ride = .74f * loose * Mathf.SmoothStep(.08f,.50f,side) * Mathf.SmoothStep(-.28f,.42f,z);
            // Crouching shortens the upper torso. Distribute that compression
            // over the waist without inverting closely spaced zipper rows.
            var upper = 1f - Mathf.Exp(-Mathf.Max(0,h-.85f)/.065f);
            ride *= 1f - upper;
            return new(point, new(angle*.169f, 1.442f-h),
                new(1f-upper-ride, upper, x < 0 ? ride : 0f, x > 0 ? ride : 0f));
        }

        const float stop = 1.151f;
        float Opening(float h)
        {
            var open = Mathf.SmoothStep(stop,1.405f,h);
            return .0072f + .081f*open - .044f*Mathf.SmoothStep(1.383f,1.442f,h)
                + .014f*(1f-Mathf.SmoothStep(.772f,.815f,h));
        }
        float Angle(float h, float x) => Mathf.Asin(Mathf.Clamp(x/SizeAt(h).Width,-.98f,.98f));
        ClothPoint Front(float h, float x, float lift) => Shell(h, Angle(h,x), lift);
        const int steps = 52;
        ClothPoint Outer(int row, int column)
        {
            var h = cut[row].Y;
            var a = Angle(h,Opening(h));
            return Shell(h, Mathf.Lerp(a,Mathf.Tau-a,(float)column/steps));
        }
        shell.Grid(cut.Length-2, steps+1, (r,c) => Outer(r+2,c));
        facing.Grid(3,steps+1,Outer);

        // Independent, softer knit behind both zip tapes. It bunches under
        // the opening and turns in at the collar instead of capping the neck.
        ClothPoint Knit(float h, float x, float lift = 0f)
        {
            var angle = Angle(h, x*(Opening(h)+.014f));
            var knit = .0065f*Fold(h-1.223f+.025f*x,.022f)
                     + .0070f*Fold(h-1.312f-.042f*x,.029f)
                     + .0045f*Fold(h-1.355f+.013f*x,.016f)
                     + .0025f*Mathf.Sin(8*x+7*h);
            return Shell(h,angle,-.014f+knit*(1-x*x)+lift);
        }
        hoodie.Grid(cut.Length,17,(r,c) => Knit(cut[r].Y,(c-8)/8f));
        // Raised ribbed neck, turned back on itself at the throat.
        float[] rib = { -.003f,.002f,.004f,.003f,.006f,.009f,.009f,.005f,-.003f };
        hoodie.Grid(rib.Length,25,(r,c) =>
        {
            var x = (c-12)/12f;
            return Knit(1.386f+.0058f*r+.011f*x*x,x,rib[r]);
        });
        binding.Grid(2,25,(r,c) =>
        {
            var x = (c-12)/12f;
            return Knit(1.395f+.0013f*r+.011f*x*x,x,.0043f);
        });

        // Turned collar, with a different lining on the inside. The root
        // of the roll enters the shoulder directly under the facing.
        (float Height, float Lift)[] collar = {
            (1.365f,-.004f), (1.369f,.004f), (1.375f,.011f), (1.392f,.017f),
            (1.409f,.024f), (1.421f,.029f), (1.424f,.024f), (1.417f,.014f)
        };
        ClothPoint Collar(int row, int column)
        {
            var (h,lift) = collar[row];
            var a = Angle(h, Opening(h)+.012f);
            var angle = Mathf.Lerp(a, Mathf.Tau-a, column/40f);
            var p = Shell(h,angle,lift);
            var roll = Mathf.SmoothStep(1.365f,1.421f,h);
            return p with { Position = p.Position + Vector3.Up*(roll*(.035f-.054f*Mathf.Cos(angle))) };
        }
        shell.Grid(6,41,Collar);
        facing.Grid(3,41,(r,c) => Collar(r+5,c));

        for (int side = -1; side <= 1; side += 2)
        {
            // Pocket welts follow the same folds and weights as the shell.
            // A recessed centre and raised lips leave a narrow shadow line.
            float[] welt = { -.004f,.003f,.006f,.004f,.001f,.002f,.006f,.005f,-.003f };
            ClothPoint Pocket(int r, float offset, float lift)
            {
                float u = r/14f;
                var h = .849f + .157f*u - .22f*offset;
                var angle = side*(.552f+.426f*u+offset/.175f);
                return Shell(h,angle,lift*Mathf.SmoothStep(0,.1f,Mathf.Min(u,1-u))+.0015f);
            }
            facing.Grid(15,9,(r,c) => Pocket(r,(c-4)*.0037f,welt[c]), mirror: side < 0);
            binding.Grid(15,2,(r,c) => Pocket(r,-.009f+c*.0014f,.0069f), mirror: side < 0);

            // Tape, placket and a narrow line of topstitching.
            (float X, float Z)[] tape = {
                (-.0073f,-.017f),(-.0073f,-.005f),(-.0068f,-.001f),(-.002f,.001f),(.001f,.004f),
                (.005f,.005f),(.012f,.004f),(.015f,.002f),(.017f,-.002f)
            };
            facing.Grid(cut.Length,tape.Length,(r,c) =>
            {
                var h = cut[r].Y;
                var fold = Front(h, side*(Opening(h)+tape[c].X), tape[c].Z);
                if (c != 0) return fold;
                return Knit(h,side*(Opening(h)-.0073f)/(Opening(h)+.014f),-.0007f);
            }, mirror: side < 0);
            binding.Grid(cut.Length,2,(r,c) =>
            {
                var h = cut[r].Y;
                return Front(h, side*(Opening(h)+.010f+c*.0011f),.0051f);
            }, mirror: side < 0);

            // Stagger the short teeth so the two rows meet up to the slider.
            for (float tooth = .814f+side*.00135f; tooth < 1.391f; tooth += .0054f)
                brass.Grid(3,3,(r,c) =>
                {
                    var h = tooth+r*.00132f;
                    return Front(h,side*(Opening(h)-.0076f+c*.00255f),
                        .0004f + (r==1 ? .0013f : 0) - (c==2 ? .001f : 0));
                }, mirror: side < 0);

            // Drawcords fall from the inner neck. Ends differ in length and
            // sit forward of the knit. Each short metal ferrule covers a knot.
            const float eye = 1.378f;
            float tip = side < 0 ? 1.229f : 1.248f;
            var eyeAt = Knit(eye,side*.475f);
            brass.Grid(4,17,(r,c) =>
            {
                var t = c*Mathf.Tau/16;
                var radius = r switch { 0 => .0090f, 1 => .0078f, 2 => .0048f, _ => .0042f };
                return Knit(eye+Mathf.Sin(t)*radius,side*.475f+Mathf.Cos(t)*radius/.096f,
                    r is 1 or 2 ? .0032f : -.001f);
            },wrap:true);
            ClothPoint Cord(float h, int column, float radius)
            {
                var t = column*Mathf.Tau/8;
                var u = (h-tip)/(eye-tip);
                var bend = Mathf.SmoothStep(.75f,1f,u);
                var x = side*(.022f+.018f*u+.006f*Mathf.Sin(5*u+side));
                var p = Front(h,x,.002f+.005f*(1-u));
                // Turn the cord through the eyelet rather than leaving a
                // horizontal cut facing the camera at its upper end.
                var centre = p.Position;
                centre.X = Mathf.Lerp(centre.X,eyeAt.Position.X,bend);
                centre.Z = Mathf.Lerp(centre.Z,eyeAt.Position.Z-.002f,bend);
                var arc = bend*1.25f;
                var normal = new Vector3(Mathf.Sin(t),Mathf.Cos(t)*Mathf.Sin(arc),Mathf.Cos(t)*Mathf.Cos(arc));
                return p with { Position = centre + normal*radius, Uv = new(t*radius,h) };
            }
            cords.Grid(20,9,(r,c) => Cord(Mathf.Lerp(tip,eye,r/19f),c,.0036f),wrap:true);
            brass.Grid(5,9,(r,c) => Cord(tip-.001f+.0035f*r,c,
                r switch { 0 => .0006f, 1 or 2 or 3 => .0046f, _ => .0039f }),wrap:true);
        }

        // Form a recessed pull loop around an opening. It hangs slightly to
        // one side, with the bridge resting on the two interlocked rows.
        brass.Grid(5,5,(r,c) => Front(stop+(r-2)*.005f,(c-2)*.0046f,
            .005f + (c is 1 or 2 or 3 ? .003f : -.002f)));
        brass.Grid(4,17,(r,c) =>
        {
            var angle = Mathf.Tau*c/16;
            var rx = r is 0 or 1 ? .008f : .004f;
            var ry = r is 0 or 1 ? .019f : .013f;
            var h = stop-.017f + ry*Mathf.Sin(angle);
            var x = rx*Mathf.Cos(angle) + (h-stop)*.145f;
            return Front(h,x,r is 1 or 2 ? .012f : .008f);
        },wrap:true);

        shell.Sew(jacket, VillageFabric.ForPlayer("454949","canvas"));
        hoodie.Sew(jacket, VillageFabric.ForPlayer("4b6154","knit"));
        facing.Sew(edging, VillageFabric.ForPlayer("333b3d","canvas"));
        binding.Sew(edging, BodyFabric("6e746d"));
        cords.Sew(edging, BodyFabric("92937c"));
        brass.Sew(edging, BodyHardware("9b8767"));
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
        // and waistband. Both seam halves follow one spine child, independent
        // of either step, so the band can tuck under the seated jacket.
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
        // Sample each seven-point contour once. Densest rows sit just below
        // the kneecap and above the shoe, where moving cloth breaks sharply.
        var sign = side == "Left" ? -1f : 1f;
        const int sides = 28;
        float[] levels = { .99f, .714f, .680f, .650f, .624f, .592f, .566f, .539f,
            .513f, .493f, .473f, .456f, .439f, .423f, .407f, .392f, .375f, .354f,
            .330f, .300f, .267f, .243f, .223f, .207f, .193f, .181f, .169f, .155f,
            .144f, .131f, .119f, .110f, .105f, .098f, .095f };
        var shape = new ArrayMesh();
        var sections = new Vector3[sides, 4];
        var angles = new float[sides + 1];
        for (var c = 0; c <= sides; ++c)
        {
            var a = (c - sides / 2) * Mathf.Tau / sides;
            if (Math.Abs(c - sides / 2) == 1) a *= .24f;
            if (Math.Abs(c - sides / 2) == 2) a *= .39f;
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
            // Fit the thigh under the jacket and take excess width out
            // of the calf. Leave enough fabric for the bent knee.
            var seat = Mathf.SmoothStep(.49f, .714f, h);
            var calf = 1f - Mathf.SmoothStep(.03f,.16f,Mathf.Abs(h-.28f));
            v.X -= sign * (seat * (.037f + x * .022f) + .008f*calf*x);
            v.Z *= 1f - .12f * seat - .073f*calf;
            v.Y += h - Mathf.Min(h, .65f);
            var kneeFold = 1f - Mathf.SmoothStep(.02f,.101f,Mathf.Abs(h-.434f));
            var bootFold = 1f - Mathf.SmoothStep(.016f,.085f,Mathf.Abs(h-.173f));
            // Stretch across the patella and gather in the hollow behind
            // it. Two different pitches break up the folds at the ankle.
            var diagonal = h - .034f*x + .018f*z + .011f*sign;
            var wrinkle = kneeFold * (.006f-.0038f*z) * Mathf.Sin(98*diagonal)
                + bootFold * (.0068f*Mathf.Sin(128*h - 2.2f*x + sign)
                    + .0034f*Mathf.Sin(93*h + 3*z - 1.7f*sign))
                + .0022f*Mathf.Cos(4*a+3*h+sign)
                + seat * .0045f*Mathf.Sin(72*h + 3.9f*x + sign);
            // The broad break over the top of the thigh remains visible in
            // first person on a raised knee. Bias the pulls to the outseam.
            var pull = (h-.590f+.052f*x-.022f*z+.011f*sign)/.022f;
            var release = (h-.550f-.021f*x-.014f*z)/.018f;
            wrinkle += (.004f + .004f*z) * (Mathf.Exp(-pull*pull) - .81f*Mathf.Exp(-release*release));
            var seam = j == sides / 2 ? .0032f : Math.Abs(j - sides / 2) == 1 ? -.0015f : 0f;
            var cuff = h is .098f or .105f ? .0028f : 0f;
            var breakAtShoe = 1f - Mathf.SmoothStep(.118f,.178f,h);
            var relief = wrinkle + seam + cuff + .006f*bootFold + .008f*breakAtShoe;
            v += new Vector3(sign*x,0,z)*relief;
            v.Z += .010f * breakAtShoe;
            v.Y += .011f * breakAtShoe * Mathf.Max(0,z);
            v.X = sign * Mathf.Max(.010f, v.X * sign);
            var upper = Mathf.SmoothStep(.405f, .546f, v.Y);
            return new(v, uv, new(upper, 1f - upper, 0, 0));
        }

        var denim = new GarmentPanel();
        var stitching = new GarmentPanel();
        denim.Grid(levels.Length, sides+1, Leg, mirror: sign < 0, wrap: true);
        // Flat-felled outer seam, including a narrow second row of thread.
        for (var edge = -1; edge <= 1; edge += 2)
            stitching.Grid(levels.Length-2,2,(r,c) =>
            {
                var p = Leg(r+1,sides/2);
                var q = Leg(r+1,sides/2+edge);
                return p with { Position = p.Position.Lerp(q.Position, .32f + .29f*c)
                    + new Vector3(sign*.001f,0,edge*.0005f) };
            }, mirror: edge*sign < 0);
        denim.Sew(shape, VillageFabric.ForPlayer("384654","denim"));
        stitching.Sew(shape, BodyFabric("746553"));
        trouser.MaterialOverride = null;
        trouser.Mesh = shape;
        trouser.Skin = BodyClothSkin(thigh, knee, _bodyWaist, _bodyUpperCoat);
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

    // Called after the Niva has seated its actual driver and whenever the
    // suspended shell or pedal hinges move. Never move the pedestrian capsule.
    internal void PoseNivaDriver(VehicleVisualFactory.Visual car, float delta)
    {
        if (!VehicleControlled || _bodyLegs.Count != 2 || !IsInsideTree() || !car.Root.IsInsideTree()
            || car.ThrottlePedal is not { } gas || car.BrakePedal is not { } brake) return;

        var pelvis = (_bodyLegs[0].ThighRest.Origin + _bodyLegs[1].ThighRest.Origin) * .5f;
        var entering = _standingBodyTransform is null;
        if (entering)
        {
            _standingBodyTransform = _visibleBody.Transform;
            _bodySkeleton.ResetBonePoses();
            var rigInBody = _visibleBody.GlobalTransform.AffineInverse() * _bodySkeleton.GlobalTransform;
            var facing = new Basis(Vector3.Up, Mathf.Pi);
            // Cushion top .760 m. Settle the hips toward the seat back and
            // leave room for the bent knees below the bottom of the wheel.
            var hips = new Vector3(-.40f, .815f, .245f);
            var rigInCabin = new Transform3D(facing, hips - facing * pelvis);
            _nivaBodyInCabin = rigInCabin * rigInBody.AffineInverse();
            _nivaCabinToRig = rigInCabin.AffineInverse();
            // The same upper-coat bone folds the jacket during a crouch.
            // Recline it here so the standing collar stays clear of the lens.
            var jacket = new Basis(Vector3.Right, Mathf.DegToRad(-14f))
                * Basis.FromScale(new Vector3(1f, .70f, .63f));
            SetBodyGlobalPose(_bodyUpperCoat, new(jacket, _bodyUpperCoatRest.Origin + Vector3.Forward * .035f));
            // Fold the shared waistband inside the shortened coat. Leaving it
            // upright exposes the open top of both legs when looking down.
            SetBodyGlobalPose(_bodyWaist, new(Basis.FromScale(new Vector3(.94f, .66f, .48f)),
                pelvis + Vector3.Forward * .045f));
        }
        _visibleBody.GlobalTransform = car.Root.GlobalTransform * _nivaBodyInCabin;

        // Follow the rendered pedals, including their return travel and the
        // brake during a direction change. There is no second input sampler.
        var braking = brake.Rotation.X > .001f;
        var pressing = braking || gas.Rotation.X > .001f;
        var step = entering || ReducedMotion || delta <= 0f ? 1f : delta * 9f;
        _nivaPedalReach = Mathf.MoveToward(_nivaPedalReach, pressing ? 1f : 0f, step);
        if (pressing)
            _nivaBrakeBlend = Mathf.MoveToward(_nivaBrakeBlend, braking ? 1f : 0f, step);

        const float mat = .515f;
        const float halfSole = .136f;
        var shift = Mathf.SmoothStep(0f, 1f, _nivaBrakeBlend);
        var reach = Mathf.SmoothStep(0f, 1f, _nivaPedalReach);
        // Pad faces relative to their upper hinges. Pivot the right boot on
        // its heel and pull the toe clear while crossing between pedals.
        var contact = (gas.Transform * new Vector3(0, -.176f, .088f))
            .Lerp(brake.Transform * new Vector3(.012f, -.176f, .088f), shift);
        contact.Z += .035f * 4f * shift * (1f - shift);
        var toe = new Vector3(-.32f, mat, -.481f).Lerp(contact, reach);
        var pitch = Mathf.Asin(Mathf.Clamp((toe.Y - mat) / (halfSole * 2f), -1f, 1f));
        var rotation = new Basis(Vector3.Up, .25f * reach * shift) * new Basis(Vector3.Right, pitch);
        var ankle = toe + rotation * new Vector3(0, .095f, halfSole);
        foreach (var leg in _bodyLegs)
        {
            // The kit faces +Z. Identify the driver's sides after its half turn.
            var left = leg.ThighRest.Origin.X > pelvis.X;
            var foot = left ? new Vector3(-.57f, mat + .095f, -.345f) : ankle;
            var footBasis = left ? Basis.Identity : _nivaCabinToRig.Basis * rotation * _nivaCabinToRig.Basis.Inverse();
            var pole = _nivaCabinToRig.Basis * new Vector3(left ? -.16f : .48f, 1, 0);
            PoseBodyLeg(leg, leg.ThighRest.Origin, _nivaCabinToRig * foot, footBasis, pole);
        }
        PoseNivaGrip(car);
        _visibleBody.Visible = true;
    }

    private void LeaveNivaSeat()
    {
        if (_standingBodyTransform is not { } standing) return;
        ReleaseNivaGrip();
        _standingBodyTransform = null;
        _nivaPedalReach = _nivaBrakeBlend = 0f;
        _visibleBody.Transform = standing;
        _bodySkeleton.ResetBonePoses();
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
            PoseBodyLeg(leg, leg.ThighRest.Origin + hipShift, foot, footBasis, Vector3.Back);
        }
    }

    private void PoseBodyLeg(BodyLeg leg, Vector3 hip, Vector3 foot, Basis footBasis, Vector3 pole)
    {
        var offset = foot - hip;
        var reach = Mathf.Clamp(offset.Length(), .05f, leg.UpperLength + leg.LowerLength - .001f);
        var direction = offset.Normalized();
        var along = (leg.UpperLength * leg.UpperLength - leg.LowerLength * leg.LowerLength + reach * reach) / (2 * reach);
        var bend = (pole - direction * direction.Dot(pole)).Normalized();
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
