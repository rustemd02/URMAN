using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Urman.Godot;

/// <summary>
/// W02 «Мостки» — the summer bank inside the water print. One river lies west
/// of the walking bank: dry piers, a bay platform, a reflection outcrop, the
/// reed curtain the place grew over, the ruined old approach, the far pier
/// where the water answers, and the summer meadow that opens back to the
/// winter bank. Presentation only — every knowledge commitment stays in the
/// compiled graph.
/// </summary>
public partial class W02Controller : Node3D
{
    private const string RiverSceneId = "urman.fullgame:scene/pw-river";
    private const string ReflectionInteractionId = "urman.fullgame:interaction/pw-water-reflection";
    private const string BypassInteractionId = "urman.fullgame:interaction/pw-water-bypass";
    internal const string OldApproachInteractionId = "urman.fullgame:interaction/pw-water-old-approach";
    private const string EncounterInteractionId = "urman.fullgame:interaction/pw-water-encounter";
    private const string DampPrintInteractionId = "urman.fullgame:interaction/pw-water-damp-print";
    private const string ReturnInteractionId = "urman.fullgame:interaction/pw-water-return";
    private const string EncounterLabelTextId = "urman.fullgame:text/pw-label-water-encounter";
    private const string DampPrintLabelTextId = "urman.fullgame:text/pw-label-water-damp-print";
    private const string RiverExitFallback = "Выйти из снимка";
    private const string SummerWillowScenePath = "res://assets/photoworlds/W02/summer-willow-near-2k-v1.glb";
    private const string SummerWillowFarScenePath = "res://assets/photoworlds/W02/summer-willow-far-impostor-2k-v1.glb";

    internal static IEnumerable<string> DynamicResourcePaths()
    {
        yield return SummerWillowScenePath;
        yield return SummerWillowFarScenePath;
        yield return "res://assets/generated/village_bench.glb";
        yield return MeadowGrassPath;
        yield return MeadowSoilPath;
        // The editor may still be importing these one-shots. In that case
        // UiFoley reads the raw WAV when needed, without blocking the scene.
        if (ResourceLoader.Exists(BoardContactAudioPath)) yield return BoardContactAudioPath;
        if (ResourceLoader.Exists(WaterAnswerAudioPath)) yield return WaterAnswerAudioPath;
        foreach (var path in PainterlyMaterialLibrary.DynamicResourcePaths(new[]
            { "grass", "wood_cut", "grass_tuft", "wood_carved", "leaf_birch", "cloth", "paper" }))
            yield return path;
    }

    // Authored placement from the W02 passport (§2). Y is the walking surface.
    private static readonly Vector3[] RouteNodes =
    [
        new(0f, 1.2f, 0f),      // Old dry-pier geometry branch start; R00 spawn is authored in the scene.
        new(0f, 1.2f, 14f),     // R01 dry piers, vista
        new(-16f, 0.5f, 25f),   // R02 quiet bay
        new(10f, 1.2f, 30f),    // R03 reflection window
        new(25f, 1f, 42f),      // R04 reed turn
        new(40f, 1.3f, 63f),    // R05 old approach
        new(48f, 1.3f, 83f),    // R06 far piers, encounter
        new(66f, 2f, 103f),     // R07 summer bank
        new(78f, 2f, 117f)      // R08 opening to the source place
    ];

    private static readonly int[] MainRoute = [0, 1, 3, 4, 5, 6, 7, 8];
    private const int SpurA = 1;
    private const int SpurB = 2;
    private const float FarPierWidth = 1.8f;
    private static readonly Vector3[] FarPierRoute =
    [
        new(48f, 1.36f, 83f),
        new(42f, 1.36f, 83.2f),
        new(36.5f, 1.36f, 83.6f),
        new(33.2f, 1.36f, 83.9f)
    ];

    private const float WaterLevel = 0.15f;
    private const float WaterBed = -1.9f;
    private const float FarBank = 4.2f;
    private const float ShoreReach = 3f;
    private const float RenderStep = 1.5f;
    private const float TerrainMinX = -72f;
    private const float TerrainMaxX = 96f;
    private const float TerrainMinZ = -28f;
    private const float TerrainMaxZ = 148f;
    private static readonly Vector3 ReflectionStandCenter = new(9.4f, 1.26f, 29.8f);
    private static readonly Vector2 ReflectionStandSize = new(3.2f, 2.6f);

    private RuntimeBridge? _bridge;
    private Node3D? _world;
    private ShaderMaterial _bankGrass = null!;
    private readonly Vector3[] _oldApproachTops = new Vector3[7];
    private const float OldApproachTargetRadius = .90f;
    private Vector3 _exitPrintWitness;
    private MeshInstance3D? _exitPrint;
    private PhotoSceneReference? _raisedDampPrint;
    internal bool InspectingDampPrint => _raisedDampPrint is { } print && GodotObject.IsInstanceValid(print) && print.Visible;
    private readonly List<StaticBody3D> _worldBodies = [];
    private readonly List<InteractionTarget> _targets = [];
    private InteractionTarget? _encounterTarget;
    private Node3D? _reedCurtainLeft;
    private Node3D? _reedCurtainRight;
    private StaticBody3D? _reedCurtainBody;
    private Node3D? _suAnasy;
    private MeshInstance3D? _looseBoard;
    private MeshInstance3D? _boardMark;
    private readonly List<(MeshInstance3D Crest, Vector3 Source)> _encounterRings = [];
    private ShaderMaterial _postReflection = null!;
    private bool _boardLifted;
    private bool _encounterWasResolved;
    private bool _reedCurtainOpened;
    private bool _reedPushHeld;
    private bool _reedCurtainProjectionInitialized;
    private bool _reedCurtainOpening;
    private object? _reedCurtainSessionIdentity;
    private Tween? _reedCurtainTween;
    private int _reedCurtainTweenGeneration;
    private float _suAnasyY = -1.35f;
    private float _ringClock;

    public override void _Ready()
    {
        if (GetNodeOrNull<WorldEnvironment>("WorldEnvironment")?.Environment is { } sky)
        {
            GraphicsQuality.ApplyWinterPalette(sky);
            VillageSeason.LightPhoto(sky, GetNodeOrNull<DirectionalLight3D>("Daylight"), false);
        }
        AddToGroup("w02_presentation");
        _world = new Node3D { Name = "W02World", Visible = true };
        AddChild(_world);
        var riverDepth = BuildTerrain();
        BuildWater(riverDepth);
        BuildWalkingRibbon();
        BuildDryBoardwalk();
        BuildViewPlatform();
        BuildBaySpur();
        BuildReflectionOutcrop();
        BuildReedTurn();
        BuildOldApproach();
        BuildFarPier();
        BuildSummerBank();
        BuildBankRushes();
        BuildExitStand();
        BuildFieldDressing();
        BuildWaterAnswer();
        TryBindRuntimeBridge();
        ApplyProjection();
    }

    public override void _Process(double delta)
    {
        TryBindRuntimeBridge();
        ProcessWaterResponseAudio();
        // This is the loose sheet on the lid, not another album page.
        if (InspectingDampPrint && _raisedDampPrint!.GetParent() is FirstPersonController reader
            && reader.GlobalPosition.DistanceSquaredTo(ToGlobal(_exitPrintWitness)) > 3.5f * 3.5f)
            _raisedDampPrint.Dismiss();
        ProcessEncounterPresentation(delta);
        UpdateEncounterRipples((float)delta);
    }

    public override void _PhysicsProcess(double delta)
    {
        ProcessWaterSafety();
        ProcessReedContact();
        ProcessReflectionObservation(delta);
        ProcessReflectionContextCue();
    }

    public override void _ExitTree()
    {
        SetProcess(false);
        SetPhysicsProcess(false);
        if (_bridge is { } bridge && GodotObject.IsInstanceValid(bridge))
            bridge.RuntimeStateChanged -= ApplyProjection;
        CancelReedCurtainTween();
        _reedCurtainSessionIdentity = null;
        _reedCurtainProjectionInitialized = false;
        ResetReflectionObservation(null);
        ExitEncounterPresentation();
        ReleaseWaterSafety();
        _bridge = null;
    }

    private void TryBindRuntimeBridge()
    {
        if (_bridge is { } current && GodotObject.IsInstanceValid(current))
            return;

        if (!IsInsideTree()
            || GetTree().GetFirstNodeInGroup("runtime_bridge") is not RuntimeBridge bridge)
            return;

        _bridge = bridge;
        bridge.RuntimeStateChanged += ApplyProjection;
        ApplyProjection();
    }

    private void ApplyProjection()
    {
        // Without a bridge (the visual capture harness) the authored building
        // stays visible exactly as built.
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge))
            return;

        var sessionIdentity = bridge.PhotoWorldPresentationIdentity;
        if (!ReferenceEquals(_reedCurtainSessionIdentity, sessionIdentity))
        {
            ResetReedCurtainSession(sessionIdentity);
            ResetReflectionObservation(sessionIdentity);
        }

        var projection = bridge.CurrentW02WaterProjection();
        if (projection is not null && !ReferenceEquals(projection.SessionIdentity, sessionIdentity))
            projection = null;
        var visible = projection is not null && projection.ActiveSceneId == RiverSceneId;
        if (!visible && _reflectionComparisonActive)
            CancelReflectionComparison(restoreTarget: false);
        SetWorldPresentationVisible(visible);
        ApplyWaterSafetyProjection(projection, visible);
        ApplyReflectionDiscoveryProjection(bridge.PhotoWorldFactObserved(ReflectionFactId));
        if (projection is not null) EnsureTargets(bridge);
        foreach (var target in _targets)
        {
            if (!GodotObject.IsInstanceValid(target)) continue;
            if (visible && target.InteractionId == ReturnInteractionId)
                target.Prompt = projection?.EncounterResolved == true
                    && !bridge.PhotoWorldFactObserved("water_damp_print")
                    && bridge.IsInteractionAvailable(DampPrintInteractionId)
                    ? "Выйти, не осматривая снимок" : RiverExitPrompt(bridge);
            var alreadyCommitted = target.InteractionId switch
            {
                ReflectionInteractionId => bridge.PhotoWorldFactObserved(ReflectionFactId),
                BypassInteractionId => bridge.PhotoWorldFactObserved("water_reed_opened"),
                OldApproachInteractionId => bridge.PhotoWorldFactObserved("water_old_approach_seen"),
                _ => false
            };
            target.SetPresentationEnabled(visible && !alreadyCommitted
                && (!ReferenceEquals(target, _reflectionTarget) || !_reflectionComparisonActive));
        }
        foreach (var (ring, _) in _encounterRings)
            if (GodotObject.IsInstanceValid(ring)) ring.Visible = visible;

        if (projection is null)
        {
            SnapReedCurtain(_reedCurtainProjectionInitialized && _reedCurtainOpened);
            ApplyEncounterProjection(null, visible);
            return;
        }

        // The reeds answer the authored fact once; a restored save stands open.
        ApplyReedCurtainProjection(projection.ReedOpened);

        ApplyEncounterProjection(projection, visible);
    }

    private void SetWorldPresentationVisible(bool visible)
    {
        if (_world is { } world && GodotObject.IsInstanceValid(world)) world.Visible = visible;
        foreach (var body in _worldBodies)
        {
            if (!GodotObject.IsInstanceValid(body)) continue;
            var reedCanBlock = !ReferenceEquals(body, _reedCurtainBody)
                || !_reedCurtainOpened || _reedCurtainOpening;
            body.CollisionLayer = visible && reedCanBlock ? 1u : 0u;
        }
    }

    private void ResetReedCurtainSession(object? sessionIdentity)
    {
        _reedCurtainSessionIdentity = sessionIdentity;
        _reedCurtainProjectionInitialized = false;
        _reedCurtainOpened = false;
        _reedPushHeld = false;
        SnapReedCurtain(opened: false);
    }

    private void ApplyReedCurtainProjection(bool opened)
    {
        if (!_reedCurtainProjectionInitialized)
        {
            _reedCurtainProjectionInitialized = true;
            _reedCurtainOpened = opened;
            SnapReedCurtain(opened);
            return;
        }

        if (_reedCurtainOpened == opened) return;

        _reedCurtainOpened = opened;
        if (opened)
            PartReedCurtain(animated: !CurrentPlayerUsesReducedMotion());
        else
            SnapReedCurtain(opened: false);
    }

    private void SnapReedCurtain(bool opened)
    {
        CancelReedCurtainTween();
        var leftGoal = opened ? new Vector3(-1.35f, 0f, 1.15f) : Vector3.Zero;
        var rightGoal = opened ? new Vector3(1.35f, 0f, 1.15f) : Vector3.Zero;
        if (_reedCurtainLeft is { } left && GodotObject.IsInstanceValid(left))
        {
            left.Position = leftGoal;
            left.RotationDegrees = opened ? new Vector3(0f, -14f, -6f) : Vector3.Zero;
        }
        if (_reedCurtainRight is { } right && GodotObject.IsInstanceValid(right))
        {
            right.Position = rightGoal;
            right.RotationDegrees = opened ? new Vector3(0f, 14f, 6f) : Vector3.Zero;
        }

        SetReedCurtainCollision(blocking: !opened);
    }

    private void SetReedCurtainCollision(bool blocking)
    {
        if (_reedCurtainBody is not { } body || !GodotObject.IsInstanceValid(body)) return;
        body.CollisionLayer = blocking && _world is { } world && GodotObject.IsInstanceValid(world) && world.Visible
            ? 1u
            : 0u;
        foreach (var child in body.GetChildren())
            if (child is CollisionShape3D shape && GodotObject.IsInstanceValid(shape))
                shape.Disabled = !blocking;
    }

    private StaticBody3D TrackBody(StaticBody3D body)
    {
        _worldBodies.Add(body);
        return body;
    }

    // ------------------------------------------------------------------
    // Terrain
    // ------------------------------------------------------------------

    private static float Smooth(float value)
    {
        var t = Mathf.Clamp(value, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float Relief(float x, float z) =>
        0.30f * MathF.Sin(x * 0.213f + z * 0.131f)
        + 0.26f * MathF.Sin(x * 0.071f - z * 0.093f + 1.7f)
        + 0.15f * MathF.Sin(x * 0.53f + z * 0.41f + 4.1f)
        + 0.12f * MathF.Sin(x * 0.017f + z * 0.023f - 2.4f);

    private readonly record struct RouteSample(float Distance, float Side, float Height);

    private static RouteSample SampleRoute(float x, float z)
    {
        var best = new RouteSample(float.MaxValue, 0f, 0f);
        for (var leg = 0; leg + 1 < MainRoute.Length; leg++)
        {
            var sample = SampleSegment(RouteNodes[MainRoute[leg]], RouteNodes[MainRoute[leg + 1]], x, z);
            if (sample.Distance < best.Distance) best = sample;
        }

        return best;
    }

    private static RouteSample SampleSpur(float x, float z) =>
        SampleSegment(RouteNodes[SpurA], RouteNodes[SpurB], x, z);

    private static RouteSample SampleSegment(Vector3 a, Vector3 b, float x, float z)
    {
        var dx = b.X - a.X;
        var dz = b.Z - a.Z;
        var lengthSquared = dx * dx + dz * dz;
        var t = lengthSquared <= 0.0001f
            ? 0f
            : Mathf.Clamp(((x - a.X) * dx + (z - a.Z) * dz) / lengthSquared, 0f, 1f);
        var px = a.X + dx * t;
        var pz = a.Z + dz * t;
        var distance = Mathf.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz));
        // Right of travel (positive side) is the water side of this route.
        var side = dx * (z - a.Z) - dz * (x - a.X);
        return new RouteSample(distance, side, Mathf.Lerp(a.Y, b.Y, t));
    }

    /// <summary>Authored summer bank height at one world point.</summary>
    private static float TerrainHeight(float x, float z)
    {
        var route = SampleRoute(x, z);
        var d = route.Distance;
        var height = route.Height - 0.12f * d;
        if (d > ShoreReach)
        {
            if (route.Side >= 0f)
            {
                // Water side: bank slope, river bed, then the far wooded shore.
                if (d <= 6f)
                    height = Mathf.Lerp(route.Height - 0.36f, WaterBed, Smooth((d - ShoreReach) / 3f));
                else if (d <= 46f)
                    height = WaterBed + Relief(x, z) * 0.35f;
                else if (d <= 66f)
                    height = Mathf.Lerp(WaterBed + 0.3f, FarBank, Smooth((d - 46f) / 20f))
                        + Relief(x, z) * 0.5f;
                else
                    height = FarBank + Relief(x, z) * 0.85f;
            }
            else
            {
                // Land side: the walking bank rises to the summer meadow.
                var rise = Smooth((d - ShoreReach) / 33f);
                var reliefWeight = Smooth((d - 4f) / 8f);
                height = route.Height - 0.36f + 2.9f * rise + Relief(x, z) * 0.32f * reliefWeight;
            }
        }

        // The bay spur keeps its own ledge over the quiet water.
        var spur = SampleSpur(x, z);
        var spurReach = Smooth((spur.Distance - 1.2f) / 7.5f);
        if (spurReach < 1f)
        {
            var ledge = spur.Height - 0.10f * spur.Distance;
            height = Mathf.Lerp(height, ledge, (1f - spurReach) * (1f - spurReach));
        }

        return height;
    }

    private static float EastEdgeLift(float x, float z)
    {
        var depth = Mathf.Max(0f, x - TerrainMaxX);
        var envelope = Smooth(depth / 18f) * (1f - Smooth((depth - 74f) / 80f));
        var warpedZ = z + depth * (0.10f + 0.05f * MathF.Sin(z * 0.027f));
        var roll = 1.4f
            + 0.9f * MathF.Sin(warpedZ * 0.045f + 0.4f)
            + 0.5f * MathF.Sin(warpedZ * 0.096f - 1.2f);
        // A second crest behind the meadow breaks the flat skyline on the
        // approach to the reeds. Let it die away before the bend past R08.
        var shoulder = Smooth((depth - 4f) / 29f) * (1f - Smooth((z - 100f) / 35f));
        var crest = 3.2f
            + 1.3f * MathF.Sin(warpedZ * .07f - 1.8f)
            + .8f * MathF.Sin(warpedZ * .146f + .8f);
        return envelope * (MathF.Max(.18f, roll) + shoulder * crest);
    }

    private static float EastEdgeHeight(float x, float z) => HorizonHeight(x, z) + EastEdgeLift(x, z);

    private static Vector3 AnalyticNormal(float x, float z)
    {
        const float e = 1.2f;
        var dx = (TerrainHeight(x + e, z) - TerrainHeight(x - e, z)) / (2f * e);
        var dz = (TerrainHeight(x, z + e) - TerrainHeight(x, z - e)) / (2f * e);
        return new Vector3(-dx, 1f, -dz).Normalized();
    }

    // Broad washes continue across all three pieces of the floodplain. The
    // bank dries from dark wet silt through sedge green into sunlit hay.
    private static Color BankPigment(Vector3 point)
    {
        var x = point.X;
        var z = point.Z;
        var patch = Relief(x, z);
        var dry = Smooth(.4f + .48f * patch + .23f * MathF.Sin(.053f * x - .078f * z)
            + .12f * (point.Y - 2f));
        var meadow = new Color(.36f, .58f, .41f).Lerp(new Color(.98f, .91f, .55f), dry);
        var wet = new Color(.26f, .29f, .27f).Lerp(new Color(.65f, .48f, .36f),
            Smooth(.6f + patch * .65f));
        return wet.Lerp(meadow, Smooth((point.Y - WaterLevel + patch * .36f) / .86f));
    }

    private Texture2D BuildTerrain()
    {
        var columns = Mathf.CeilToInt((TerrainMaxX - TerrainMinX) / RenderStep) + 1;
        var rows = Mathf.CeilToInt((TerrainMaxZ - TerrainMinZ) / RenderStep) + 1;
        var heights = new float[columns * rows];
        for (var row = 0; row < rows; row++)
        for (var column = 0; column < columns; column++)
            heights[row * columns + column] =
                TerrainHeight(TerrainMinX + column * RenderStep, TerrainMinZ + row * RenderStep);

        Vector3 Point(int column, int row) => new(
            TerrainMinX + column * RenderStep,
            heights[row * columns + column],
            TerrainMinZ + row * RenderStep);

        // Root the bay grasses on the displayed triangles, not the analytic
        // bank, which can differ substantially on a steep 1.5 m grid.
        float GroundAt(Vector2 point)
        {
            var uv = (point - new Vector2(TerrainMinX, TerrainMinZ)) / RenderStep;
            var x = Mathf.FloorToInt(uv.X);
            var z = Mathf.FloorToInt(uv.Y);
            var u = uv.X - x;
            var v = uv.Y - z;
            var middle = u > v ? Point(x + 1, z) : Point(x, z + 1);
            return Point(x, z).Y * (1f - Mathf.Max(u, v)) + middle.Y * Mathf.Abs(u - v)
                + Point(x + 1, z + 1).Y * Mathf.Min(u, v);
        }
        BuildBayGrasses(GroundAt);

        // One sample per terrain vertex doubles as the depth map for the
        // water. No screen copy, depth prepass or second camera.
        var depths = new byte[heights.Length];
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        for (var row = 0; row < rows; row++)
        for (var column = 0; column < columns; column++)
        {
            var p = Point(column, row);
            depths[row * columns + column] = (byte)Mathf.RoundToInt(
                Mathf.Clamp(.5f + (WaterLevel - p.Y) / 5f, 0f, 1f) * 255f);
            surface.SetNormal(AnalyticNormal(p.X, p.Z));
            var pigment = BankPigment(p);
            // Continue the worn verge where a fold in the real terrain rises
            // through the ribbon. The distant rolls keep their opaque alpha.
            var pathDistance = Mathf.Min(SampleRoute(p.X, p.Z).Distance, SampleSpur(p.X, p.Z).Distance);
            pigment.A = Mathf.Min(1f, pathDistance / 3f);
            surface.SetColor(pigment);
            surface.SetUV(new Vector2(p.X, p.Z) * .06f);
            surface.AddVertex(p);
        }
        var faces = new List<Vector3>((columns - 1) * (rows - 1) * 6);
        void Emit(int index)
        {
            surface.AddIndex(index);
            faces.Add(Point(index % columns, index / columns));
        }

        for (var row = 0; row + 1 < rows; row++)
        for (var column = 0; column + 1 < columns; column++)
        {
            // Upward-facing quads keep the engine's clockwise front-face order
            // established by the shipped interior lining: (a, d, b), (a, c, d).
            var a = row * columns + column;
            var b = a + columns;
            var c = a + 1;
            var d = b + 1;
            Emit(a); Emit(d); Emit(b);
            Emit(a); Emit(c); Emit(d);
        }

        _meadowGround = GroundAt;
        _bankGrass = MeadowMaterial();
        var terrain = new MeshInstance3D
        {
            Name = "W02Terrain",
            Mesh = surface.Commit(),
            MaterialOverride = _bankGrass
        };
        terrain.SetMeta("presentationRole", "walking summer bank; one river west of the route");
        terrain.SetMeta("footstepSurface", "grass");
        _world!.AddChild(terrain);

        var body = TrackBody(new StaticBody3D
        {
            Name = "W02TerrainContact",
            CollisionLayer = 1u,
            CollisionMask = 1u
        });
        body.SetMeta("footstepSurface", "grass");
        _world.AddChild(body);
        body.AddChild(new CollisionShape3D
        {
            Name = "W02TerrainTriangles",
            Shape = new ConcavePolygonShape3D
            {
                BackfaceCollision = true,
                Data = faces.ToArray()
            }
        });
        GD.Print($"w02-terrain: {columns}x{rows} rendered, {faces.Count / 3} collision triangles");
        using var image = Image.CreateFromData(columns, rows, false, Image.Format.R8, depths);
        return ImageTexture.CreateFromImage(image);
    }

    private void BuildBayGrasses(Func<Vector2, float> ground)
    {
        var shore = new SummerVerge();
        var random = new Random(6021);
        var line = new[] { new Vector2(0, 14.8f), new Vector2(-6.5f, 18.2f),
            new Vector2(-12.5f, 21.7f), new Vector2(-16, 25) };
        for (var leg = 1; leg < line.Length; leg++)
        {
            var run = line[leg] - line[leg - 1];
            var across = run.Orthogonal().Normalized();
            for (var i = 0; i < 80; i++)
            {
                var point = line[leg - 1] + run * random.NextSingle();
                var side = i % 2 == 0 ? 1f : -1f;
                var spread = .98f + random.NextSingle() * 1.38f;
                for (var j = 0; j < 5; j++)
                {
                    var p = point + across * side * (spread + .36f * random.NextSingle())
                        + run.Normalized() * random.NextSingle() * .55f;
                    if (p.DistanceTo(line[^1]) < 2.25f || p.DistanceTo(line[0]) < 2.1f) continue;
                    var y = ground(p);
                    if (y < WaterLevel - .09f) continue;
                    var height = .15f + (spread - .9f) * .28f * random.NextSingle();
                    shore.Add(random, new Vector3(p.X, y, p.Y), height, random.NextSingle() * .73f);
                }
            }
        }
        shore.Plant(_world!, "BaySedge");
    }

    private void BuildWater(Texture2D depth)
    {
        var material = new ShaderMaterial { Shader = new Shader { Code = WaterShaderCode } };
        material.SetShaderParameter("river_depth", depth);
        material.SetShaderParameter("grid_origin", new Vector2(TerrainMinX, TerrainMinZ));
        material.SetShaderParameter("grid_step", RenderStep);
        var water = new MeshInstance3D
        {
            Name = "W02Water",
            Position = new Vector3(12f, WaterLevel, 60f),
            Mesh = new PlaneMesh { Size = new Vector2(340f, 340f), SubdivideWidth = 2, SubdivideDepth = 2 },
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        water.SetMeta("presentationRole", "jade river; calm shelf tint through fresnel");
        _world!.AddChild(water);
    }

    private const string WaterShaderCode = """
        shader_type spatial;
        render_mode blend_mix, cull_disabled, specular_schlick_ggx;

        uniform sampler2D river_depth : filter_linear, repeat_disable;
        uniform vec2 grid_origin;
        uniform float grid_step = 1.5;
        uniform vec3 deep_color : source_color = vec3(0.09, 0.31, 0.33);
        uniform vec3 shelf_color : source_color = vec3(0.46, 0.61, 0.45);
        uniform vec3 sky_color : source_color = vec3(0.32, 0.58, 0.65);
        uniform float alpha_base : hint_range(0.0, 1.0) = 0.71;
        uniform float alpha_fresnel : hint_range(0.0, 1.0) = 0.34;
        uniform float flow_speed : hint_range(0.0, 0.5) = 0.18;

        varying vec3 world_position;

        void vertex() {
            world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }

        void fragment() {
            vec2 p = world_position.xz;
            float t = TIME * flow_speed;
            // Overlapping sinusoidal swells keep the whole river on one
            // continuous surface; cell-based value noise made large square
            // colour and highlight patches visible from the R03/R04 banks.
            float phase_a = dot(p, vec2(0.14, 0.075)) + t * 1.2;
            float phase_b = dot(p, vec2(-0.065, 0.17)) - t * 0.76;
            float phase_c = dot(p, vec2(0.23, -0.12)) + t * 0.48;
            float phase_d = dot(p, vec2(-0.19, -0.085)) - t * 0.31;
            float broad_ripple = 0.5
                + 0.23 * sin(phase_a)
                + 0.17 * sin(phase_b)
                + 0.10 * sin(phase_c)
                + 0.06 * sin(phase_d);
            vec2 ripple_slope = vec2(
                0.23 * cos(phase_a) * 0.14 - 0.17 * cos(phase_b) * 0.065
                    + 0.10 * cos(phase_c) * 0.23 - 0.06 * cos(phase_d) * 0.19,
                0.23 * cos(phase_a) * 0.075 + 0.17 * cos(phase_b) * 0.17
                    - 0.10 * cos(phase_c) * 0.12 - 0.06 * cos(phase_d) * 0.085);
            vec2 grid_uv = ((p - grid_origin) / grid_step + 0.5) / vec2(textureSize(river_depth, 0));
            float depth = (texture(river_depth, grid_uv).r - 0.5) * 5.0;
            float shallows = 1.0 - smoothstep(0.02, 1.95, depth);

            // Keep the mirrored board, the three posts and the responding rings
            // in sheltered water. Filter the short waves before they alias.
            vec2 along_glare = vec2(-0.81, 0.59);
            vec2 from_posts = p - vec2(5.8, 33.4);
            float bay = length(from_posts - along_glare * clamp(dot(from_posts, along_glare), 0.0, 3.8));
            float shelter = 1.0 - smoothstep(2.4, 5.6,
                min(bay, min(distance(p, vec2(32.4, 84.9)), distance(p, vec2(32.8, 65.8)))));
            float lee = 1.0 - smoothstep(2.4, 5.6, bay);
            float detail = (1.0 - shelter + .30 * lee) * (1.0 - smoothstep(0.055, 0.24, length(fwidth(p))));
            // Bend the wave fronts with the slower current. The gust pattern
            // breaks up long highlights and leaves patches of quieter water.
            vec2 q = p + 0.21 * sin(p.yx * vec2(1.9, 2.4) + t * vec2(1.1, -0.8));
            float gust = 0.61 + 0.26 * cos(dot(p, vec2(1.1, 0.7)) - t)
                + 0.13 * sin(dot(p, vec2(-2.2, 1.9)) + t * 1.4);
            float swell = dot(q, vec2(4.5, 6.8)) - t * 5.5 + broad_ripple * 7.0;
            float wind = dot(q, vec2(-8.6, 11.8)) - t * 8.0 + 1.7 * sin(swell * 0.37);
            float capillary = dot(q, vec2(23.4, 17.9)) - t * 12.0 + 1.8 * cos(wind);
            vec2 chop = gust * (vec2(0.036, 0.051) * cos(swell)
                + vec2(-0.037, 0.053) * cos(wind) + vec2(0.031, 0.024) * sin(capillary)
                * (1.0 - smoothstep(0.025, 0.10, length(fwidth(p)))));
            vec2 slope = ripple_slope * (1.0 - 0.7 * shelter) + chop * detail;
            vec3 wave = normalize(vec3(-slope.x, 1.0, -slope.y));
            // Lighting and VIEW use view space. The current stays fixed in the world.
            NORMAL = (VIEW_MATRIX * vec4(wave, 0.0)).xyz;
            float fresnel = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
            vec3 sky_ray = reflect(-(INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz, wave);
            float open_sky = smoothstep(0.02, 0.23, sky_ray.y + (broad_ripple - 0.5) * 0.15);
            vec3 bank = vec3(0.033, 0.085, 0.045) * (0.65 + broad_ripple);
            vec3 reflection = mix(bank, sky_color, open_sky);
            float shelf = clamp(0.10 + 0.72 * shallows + 0.20 * broad_ripple, 0.0, 1.0);
            vec3 bottom = mix(deep_color, shelf_color, shelf);
            bottom += lee * (vec3(.11, .073, .005) * broad_ripple + vec3(.24, .20, .09) * chop.y);
            ALBEDO = mix(bottom, reflection, fresnel * 0.74);
            ALPHA = clamp(alpha_base + fresnel * alpha_fresnel - 0.15 * shallows - 0.13 * shelter, 0.0, 0.94);
            ROUGHNESS = mix(0.36, 0.24, detail) + 0.12 * shelter;
            SPECULAR = mix(0.34, 0.045, shelter);
        }
        """;

    // ------------------------------------------------------------------
    // Wooden structures
    // ------------------------------------------------------------------

    /// <summary>
    /// W02 is the summer inside the water print. The shared painterly library
    /// carries the campaign's winter snow; asking it for the same finish
    /// "without snow" keeps this bank green while every other scene keeps its
    /// own weather, and never mutates a material another scene is using.
    /// </summary>
    private static Material Snowless(string htmlColor, string surface, bool sheltered = false)
    {
        var source = PainterlyMaterialLibrary.ForColor(htmlColor, surface, sheltered);
        return source is ShaderMaterial shader ? PainterlyMaterialLibrary.WithoutSnow(shader) : source;
    }

    private static Material DeckMaterial() => Snowless("9f805f", "wood");
    private static Material WetPostMaterial() => Snowless("64513b", "wood_fence");
    private static Material OldPlankMaterial() => Snowless("7f725c", "wood_prop");

    private void BuildDryBoardwalk() =>
        BuildBoardwalk("DryPiers", [new Vector3(0f, 1.26f, 0f), new Vector3(0f, 1.26f, 14f)], 1.9f, DeckMaterial());

    private void BuildViewPlatform()
    {
        var center = new Vector3(0f, 1.26f, 14.8f);
        BuildPlatform("PiersViewPlatform", center, 3.4f, 2.8f, DeckMaterial());
        BuildRailing("PiersViewRail", center, 3.4f, 2.8f, ["west"], WetPostMaterial());
    }

    private void BuildBaySpur()
    {
        BuildBoardwalk("BaySpur", [
            new Vector3(0f, 1.26f, 14.8f),
            new Vector3(-6.5f, 1.02f, 18.2f),
            new Vector3(-12.5f, 0.72f, 21.7f),
            new Vector3(-16f, 0.56f, 25f)
        ], 1.6f, DeckMaterial());
        var center = new Vector3(-16f, 0.56f, 25f);
        BuildPlatform("BayPlatform", center, 2.9f, 2.9f, DeckMaterial());
        BuildRailing("BayRail", center, 2.9f, 2.9f, ["west", "south", "north"], WetPostMaterial());
    }

    private void BuildReflectionOutcrop()
    {
        // Stand beside the composition rather than covering its low supports.
        // R03 and the incoming bank remain on this physical, supported pad.
        var standCenter = ReflectionStandCenter;
        var standSize = ReflectionStandSize;
        BuildPlatform("ReflectionOutcrop", standCenter, standSize.X, standSize.Y, DeckMaterial());
        _reflectionObservationStand = new Marker3D
        {
            Name = "ReflectionObservationStand",
            Position = standCenter
        };
        _world!.AddChild(_reflectionObservationStand);
        // Keep the complete player capsule on the actual pad, with 5cm margin.
        _reflectionObservationStandHalfExtents = standSize * 0.5f - Vector2.One * 0.4f;

        // The source composition: chipped left post, two standing posts and a
        // diagonal board, with the old approach kept outside the frame to the left.
        // Keep the nominal cylinders and beam for the reflected geometry.
        // Only the sunlit originals lose fibres at the cut face.
        var timber = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            uniform sampler2D wood : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
            uniform float river_y;
            uniform float half_length;
            instance uniform float post_height = 0.0;
            varying vec3 stock;
            varying vec3 face;
            varying float above;
            void vertex() {
                stock = VERTEX;
                face = NORMAL;
                if (post_height > 0.0) {
                    float rim = step(post_height * .5 - .001, stock.y) * smoothstep(.03, .078, length(stock.xz));
                    float nick = sin(stock.x * 127.0 + stock.z * 68.0 + MODEL_MATRIX[3].x * 9.0);
                    VERTEX.y -= rim * (.004 + .019 * max(nick, 0.0));
                } else {
                    float tip = step(half_length - .001, abs(stock.z));
                    float splinter = .5 + .5 * sin(stock.x * 151.0 + stock.z * 5.0);
                    VERTEX.z -= sign(stock.z) * tip * (.003 + .026 * splinter * splinter);
                    float edge = step(.109, abs(stock.x)) * step(.032, stock.y);
                    VERTEX.y -= edge * (.004 + .008 * max(sin(stock.z * 47.0 + stock.x * 30.0), 0.0));
                }
                above = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y - river_y;
            }
            void fragment() {
                // Leave a centimetre of overlap at the surface. The mirror
                // has its own material and supplies the submerged silhouette.
                if (post_height > 0.0 && above < -.01) discard;
                vec2 uv;
                float cut;
                if (post_height > 0.0) {
                    float depth = post_height * .5 - stock.y;
                    uv = vec2(.54 - depth * .81 + post_height * .68,
                        .402 + dot(stock.xz, vec2(.39, .59)));
                    cut = max(face.y, 1.0 - smoothstep(.003, .026, depth));
                } else {
                    uv = vec2(.5 + stock.z * .52, abs(face.y) > .5 ? .583 + stock.x * .64 : .77 + stock.y);
                    cut = max(abs(face.z), 1.0 - smoothstep(.002, .025, half_length - abs(stock.z)));
                }
                vec3 grain = texture(wood, uv).rgb;
                float damp = 1.0 - smoothstep(.012, .21, above + (grain.g - .18) * .28);
                vec3 dry = grain * mix(vec3(1.04, .98, .93), vec3(1.43, 1.24, 1.02), cut);
                ALBEDO = dry * mix(vec3(1.0), vec3(.38, .48, .43), damp);
                ROUGHNESS = mix(.86, .47, damp);
                SPECULAR = mix(.15, .32, damp);
            }
            """ } };
        if (WetPostMaterial() is ShaderMaterial wood)
            timber.SetShaderParameter("wood", wood.GetShaderParameter("albedo_texture"));
        timber.SetShaderParameter("river_y", _world.ToGlobal(Vector3.Up * WaterLevel).Y);
        var chippedPost = WaterPost("ReflectionPostChipped", 6.18f, 33.0f, 0.72f, timber, chipped: true);
        var midPost = WaterPost("ReflectionPostMid", 5.8f, 32.3f, 0.55f, timber);
        var outerPost = WaterPost("ReflectionPostOuter", 5.42f, 31.6f, 0.66f, timber);
        Vector3 PostTop(MeshInstance3D post) => post.Position
            + post.Basis.Y * (((CylinderMesh)post.Mesh).Height * 0.5f);
        var boardStart = PostTop(chippedPost);
        var boardEnd = PostTop(outerPost);
        var boardDirection = boardEnd - boardStart;
        var boardBasis = Basis.LookingAt(boardDirection.Normalized(), Vector3.Up);
        const float boardThickness = 0.065f;
        var boardLength = boardDirection.Length() + .16f;
        timber.SetShaderParameter("half_length", boardLength * .5f);
        var board = new MeshInstance3D
        {
            Name = "ReflectionDiagonalBoard",
            Mesh = new BoxMesh { Size = new Vector3(0.22f, boardThickness, boardLength),
                SubdivideWidth = 10, SubdivideDepth = 35 },
            Transform = new Transform3D(boardBasis,
                (boardStart + boardEnd) * 0.5f + boardBasis.Y * (boardThickness * 0.5f)),
            MaterialOverride = timber
        };
        _world!.AddChild(board);

        // The reflection tableau: the same supports and the hidden old-approach
        // line read only under the water surface, aligned to the R03 view.
        // Disturb only the reflected wood, at the point where each sightline
        // crosses the surface. The drowned walkway is a real object below it.
        _postReflection = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode unshaded, world_vertex_coords, cull_disabled;
            uniform float river_y;
            uniform float clock;
            varying float gleam;
            void vertex() {
                vec3 ray = CAMERA_POSITION_WORLD - VERTEX;
                float depth = max(0.0, river_y - VERTEX.y);
                vec2 at = VERTEX.xz + ray.xz * depth / max(.1, ray.y);
                float a = dot(at, vec2(19.0, -31.0)) - 2.8 * clock;
                float b = dot(at, vec2(-44.0, 27.0)) + 3.4 * clock + .7 * sin(a);
                float ripple = sin(a) + .62 * sin(b) + .29 * cos(2.3 * b);
                vec2 across = vec2(-ray.z, ray.x) / max(.1, length(ray.xz));
                VERTEX.xz += across * ripple * depth * .093;
                gleam = smoothstep(.1, .6, depth) * (.56 + .4 * cos(b));
            }
            void fragment() {
                ALBEDO = mix(vec3(.026, .035, .028), vec3(.24, .28, .18), gleam);
            }
            """ } };
        _postReflection.SetShaderParameter("river_y", _world.ToGlobal(Vector3.Up * WaterLevel).Y);
        float Mirrored(float top) => WaterLevel - (top - WaterLevel);
        MeshInstance3D MirrorPost(string name, MeshInstance3D source)
        {
            var sourceMesh = (CylinderMesh)source.Mesh;
            var top = PostTop(source);
            var axis = source.Basis.Y.Normalized();
            var length = (top.Y - WaterLevel) / axis.Y;
            var waterline = top - axis * length;
            var mirroredTop = new Vector3(top.X, Mirrored(top.Y), top.Z);
            var post = new MeshInstance3D
            {
                Name = name,
                Mesh = new CylinderMesh
                {
                    TopRadius = Mathf.Lerp(sourceMesh.TopRadius, sourceMesh.BottomRadius, length / sourceMesh.Height),
                    BottomRadius = sourceMesh.TopRadius,
                    Height = length,
                    RadialSegments = sourceMesh.RadialSegments, Rings = 27
                },
                Transform = new Transform3D(Basis.Identity.Rotated(Vector3.Up, Mathf.Pi) * source.Basis,
                    (waterline + mirroredTop) * 0.5f),
                MaterialOverride = _postReflection,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _world.AddChild(post);
            return post;
        }

        var chippedReflection = MirrorPost("MirrorPostChipped", chippedPost);
        var midReflection = MirrorPost("MirrorPostMid", midPost);
        var outerReflection = MirrorPost("MirrorPostOuter", outerPost);
        _world.AddChild(new MeshInstance3D
        {
            Name = "MirrorDiagonalBoard",
            Mesh = board.Mesh,
            Transform = new Transform3D(
                Basis.LookingAt(new Vector3(boardDirection.X, -boardDirection.Y, boardDirection.Z).Normalized(), Vector3.Up),
                new Vector3(board.Position.X, Mirrored(board.Position.Y), board.Position.Z)),
            MaterialOverride = _postReflection,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // The hidden line: the old approach the winter eyes never saw. It runs
        // toward the ruined piles and stays below the surface entirely.
        var drownedWood = Snowless("514d38", "wood_fence");
        var firstHead = new Vector3(5f, WaterLevel - .08f, 33.2f);
        var headStep = new Vector3(.42f, -.04f, .78f);
        for (var step = 0; step < 5; step++)
        {
            var head = firstHead + headStep * step;
            var tilt = Basis.Identity.Rotated(Vector3.Back, Mathf.DegToRad(-4f + step * 2f));
            var bed = _meadowGround!(new(head.X, head.Z));
            var length = (head.Y - bed + .3f) / tilt.Y.Y;
            var hiddenPile = new MeshInstance3D
            {
                Name = $"HiddenApproachPile{step + 1}",
                Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.10f, Height = length, RadialSegments = 10 },
                Transform = new Transform3D(tilt, head - tilt.Y * (length * .5f)),
                MaterialOverride = drownedWood,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _world.AddChild(hiddenPile);
            _reflectionClueMeshes.Add(hiddenPile);
        }

        // The beam falls with the five supports. Its crown stays submerged,
        // even at the high end. Only a few cross boards still cling to it.
        var slope = Basis.LookingAt(headStep.Normalized(), Vector3.Up);
        var approachReflection = new MeshInstance3D
        {
            Name = "HiddenApproachWalkway",
            Mesh = new BoxMesh { Size = new Vector3(.23f, .05f, headStep.Length() * 4f + .2f) },
            Transform = new Transform3D(slope, firstHead + headStep * 2f + slope.Y * .024f),
            MaterialOverride = drownedWood,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _world.AddChild(approachReflection);
        _reflectionClueMeshes.Add(approachReflection);
        foreach (var offset in new[] { .82f, 1.06f, 1.30f, 2.35f, 2.61f, 3.65f })
        {
            var plank = RuralPropGeometry.Block(_world, "DrownedTread",
                new Vector3(.76f + .12f * Mathf.Cos(offset * 5f), .04f, .19f),
                firstHead + headStep * offset + slope.Y * .069f, drownedWood, .005f);
            plank.Basis = slope * Basis.Identity.Rotated(Vector3.Up, .05f * Mathf.Sin(offset * 6f));
            plank.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            _reflectionClueMeshes.Add(plank);
        }
        _reflectionObservationPoints =
        [
            chippedReflection.GlobalPosition,
            midReflection.GlobalPosition,
            outerReflection.GlobalPosition,
            approachReflection.GlobalPosition
        ];

        // This close photo needs slender stems and folded leaves, not scaled cones.
        using var leafSurface = new SurfaceTool();
        leafSurface.Begin(Mesh.PrimitiveType.Triangles);
        Vector3[] leafVertices =
        [
            Vector3.Zero, new(-0.023f, 0.06f, 0.16f), new(0f, 0.075f, 0.17f),
            new(0.023f, 0.06f, 0.16f), new(0f, 0.08f, 0.42f)
        ];
        int[] leafTriangles = [0, 1, 2, 0, 2, 3, 1, 4, 2, 2, 4, 3];
        for (var triangle = 0; triangle < leafTriangles.Length; triangle += 3)
        {
            for (var vertex = 0; vertex < 3; vertex++)
                leafSurface.AddVertex(leafVertices[leafTriangles[triangle + vertex]]);
            for (var vertex = 2; vertex >= 0; vertex--)
                leafSurface.AddVertex(leafVertices[leafTriangles[triangle + vertex]]);
        }
        leafSurface.GenerateNormals();
        var reedLeafMesh = leafSurface.Commit();
        var reedStemMesh = new CylinderMesh { TopRadius = 0.004f, BottomRadius = 0.008f, Height = 1f, RadialSegments = 6 };
        var reedMaterial = Snowless("62744d", "grass_tuft");
        var reedLeafMaterial = Snowless("75824c", "grass_tuft");
        void AddPhotoReeds(string name, Vector3 at, float visibleHeight, int count, int seed)
        {
            var clump = new Node3D { Name = name, Position = at };
            _world.AddChild(clump);
            var random = new Random(seed);
            for (var stem = 0; stem < count; stem++)
            {
                var x = (float)random.NextDouble() * 0.42f - 0.21f;
                var z = (float)random.NextDouble() * 0.42f - 0.21f;
                var ground = TerrainHeight(at.X + x, at.Z + z);
                var heightAboveWater = visibleHeight * (0.85f + (float)random.NextDouble() * 0.2f);
                var length = WaterLevel + heightAboveWater - ground;
                var stalk = new Node3D
                {
                    Name = $"Stem{stem + 1}",
                    Position = new Vector3(x, ground, z),
                    RotationDegrees = new Vector3((float)random.NextDouble() * 6f - 3f,
                        stem * 137f, (float)random.NextDouble() * 4f - 2f)
                };
                clump.AddChild(stalk);
                stalk.AddChild(new MeshInstance3D
                {
                    Name = "Stalk",
                    Mesh = reedStemMesh,
                    Position = Vector3.Up * (length * 0.5f),
                    Scale = new Vector3(1f, length, 1f),
                    MaterialOverride = reedMaterial
                });
                for (var leaf = 0; leaf < 2; leaf++)
                    stalk.AddChild(new MeshInstance3D
                    {
                        Name = $"Leaf{leaf + 1}",
                        Mesh = reedLeafMesh,
                        Position = Vector3.Up * (WaterLevel - ground + heightAboveWater * (0.35f + leaf * 0.35f)),
                        RotationDegrees = new Vector3(0f, leaf * 145f, 0f),
                        MaterialOverride = reedLeafMaterial
                    });
            }
        }
        AddPhotoReeds("ReflectionReedTall", new Vector3(6.9f, 0f, 34.1f), 1.15f, 6, 77);
        AddPhotoReeds("ReflectionReedShort", new Vector3(4.6f, 0f, 31.2f), 0.65f, 5, 78);
        _reflectionClueMaterial = drownedWood;
        _reflectionDiscoveredClueMaterial = Snowless("ab9867", "wood_fence");
    }

    private void BuildReedTurn()
    {
        // Reed curtain across the walk; it moves aside when the place allows it.
        var curtainRoot = new Node3D { Name = "ReedCurtain", Position = new Vector3(25f, 1.06f, 42f) };
        curtainRoot.RotationDegrees = new Vector3(0f, -125f, 0f);
        _world!.AddChild(curtainRoot);
        _reedCurtainLeft = new Node3D { Name = "ReedCurtainLeft" };
        _reedCurtainRight = new Node3D { Name = "ReedCurtainRight" };
        curtainRoot.AddChild(_reedCurtainLeft);
        curtainRoot.AddChild(_reedCurtainRight);
        var reeds = ReedSprays(close: true);
        var material = ReedLeafMaterial();
        var groundAt = _meadowGround!;
        float Footing(Vector3 local)
        {
            var p = curtainRoot.Transform * local;
            return groundAt(new Vector2(p.X, p.Z)) - curtainRoot.Position.Y;
        }
        var random = new Random(20261016);
        // Two staggered rows overlap at the seam. Narrow the spread there
        // so the existing parting motion clears both edges of the old walk.
        // Keep the original draw order for the six planks below.
        for (var bundle = 0; bundle < 16; bundle++)
        {
            var side = bundle < 8 ? _reedCurtainLeft : _reedCurtainRight;
            var sign = bundle < 8 ? -1f : 1f;
            var band = bundle % 4;
            var height = 1.67f + (float)random.NextDouble() * .45f + (band == 0 ? .16f : 0f);
            var across = .11f + band * .42f + (float)random.NextDouble() * .12f;
            var depth = (bundle % 8 < 4 ? -.16f : .16f) + (float)random.NextDouble() * .14f - .07f;
            // The stand thins out towards the dry meadow. Sweep the wet edge
            // towards the bank, keeping the two centre bundles over the planks.
            var fringe = band / 3f;
            height *= 1f - (sign < 0f ? .46f : .13f) * fringe;
            depth += sign * fringe * fringe * .36f;
            var spread = .12f + (float)random.NextDouble() * .11f;
            var phase = (float)random.NextDouble() * Mathf.Tau;
            var fade = (float)random.NextDouble();
            var count = 2 + random.Next(3);
            var shoots = new List<(Transform3D, Color)>(count);
            var opened = new Transform3D(Basis.FromEuler(new Vector3(0f, sign * Mathf.DegToRad(14f),
                sign * Mathf.DegToRad(6f))), new Vector3(sign * 1.35f, 0f, 1.15f));
            for (var i = 0; i < count; i++)
            {
                var rise = height * (.84f + (float)random.NextDouble() * .23f);
                var drift = Vector2.FromAngle(phase + i * 2.4f) * spread * (.55f + (float)random.NextDouble() * .45f);
                var heading = (float)random.NextDouble() * Mathf.Tau;
                var shade = (float)random.NextDouble();
                var x = band == 0 && i == 0 ? .026f : Mathf.Max(.018f, across + drift.X);
                var foot = new Vector3(sign * x, 0f, depth + drift.Y);
                // The side rolls as it retreats onto the slope. Extend each
                // heel below both terrain triangles, including that roll.
                var moved = opened * foot;
                var closedY = Footing(foot);
                var openY = (Footing(moved) - moved.Y) / opened.Basis.Y.Y;
                foot.Y = Mathf.Min(closedY, openY) - .04f;
                var width = Mathf.Min(.41f + x, .82f + shade * .24f);
                var basis = Basis.Identity.Rotated(Vector3.Up, heading)
                    .Scaled(new Vector3(width, rise + (closedY - foot.Y) * .5f, width));
                shoots.Add((new Transform3D(basis, foot),
                    new Color(.76f + fade * .24f, .78f + shade * .22f, .72f + shade * .23f)));
            }
            AddReedClump(side, $"CurtainStalk{bundle + 1:00}", reeds[(bundle * 7 + bundle / 4) % 3],
                material, shoots, shadows: true);
        }

        _reedCurtainBody = TrackBody(new StaticBody3D
        {
            Name = "ReedCurtainContact",
            CollisionLayer = 1u,
            CollisionMask = 1u,
            Position = new Vector3(25f, 1.06f, 42f),
            RotationDegrees = new Vector3(0f, -125f, 0f)
        });
        _world.AddChild(_reedCurtainBody);
        _reedCurtainBody.AddChild(new CollisionShape3D
        {
            Name = "ReedCurtainBox",
            Position = new Vector3(0f, 1f, 0f),
            Shape = new BoxShape3D { Size = new Vector3(3.6f, 2f, 0.5f) }
        });

        // The old, half-buried walkway the reeds grew over.
        var oldPlanks = new Node3D { Name = "ReedTurnOldWalkway", Position = new Vector3(25f, 1.02f, 42f) };
        oldPlanks.RotationDegrees = new Vector3(0f, -125f, 0f);
        _world.AddChild(oldPlanks);
        for (var plank = 0; plank < 6; plank++)
            oldPlanks.AddChild(new MeshInstance3D
            {
                Name = $"OldPlank{plank + 1}",
                Mesh = new BoxMesh { Size = new Vector3(1.5f, 0.05f, 0.22f) },
                Position = new Vector3((float)random.NextDouble() * 0.3f - 0.15f, 0f, -1.1f + plank * 0.42f),
                RotationDegrees = new Vector3(0f, (float)random.NextDouble() * 5f - 2.5f,
                    (float)random.NextDouble() * 3f - 1.5f),
                MaterialOverride = OldPlankMaterial()
            });
    }

    private void ProcessReedContact()
    {
        if (!_waterSafetyActive || _reedCurtainOpened || _reedCurtainOpening
            || _waterSafetyPlayer is not { } player || _reedCurtainBody is not { } curtain) return;

        // Only a step into the stems over the planks counts. Loading beside
        // the curtain or brushing its meadow end must leave the path alone.
        var feet = curtain.ToLocal(player.GlobalPosition);
        if (Mathf.Abs(feet.X) > .75f + player.BodyRadius || Mathf.Abs(feet.Z) > .32f + player.BodyRadius
            || Mathf.Abs(feet.Y) > .6f || !player.IsOnFloor())
        {
            _reedPushHeld = false;
            return;
        }
        var input = Input.GetVector("move_left", "move_right", "move_forward", "move_backward");
        var movement = player.GlobalBasis * new Vector3(input.X, 0f, input.Y);
        if (movement.Dot(curtain.GlobalBasis.Z) * Mathf.Sign(feet.Z) >= -.05f)
        {
            _reedPushHeld = false;
            return;
        }
        if (_reedPushHeld) return;
        for (var slide = 0; slide < player.GetSlideCollisionCount(); slide++)
        {
            var contact = player.GetSlideCollision(slide);
            for (var i = 0; i < contact.GetCollisionCount(); i++)
            {
                if (contact.GetCollider(i) != curtain) continue;
                _reedPushHeld = true;
                _ = TryPartReedsAsync();
                return;
            }
        }
    }

    private async Task TryPartReedsAsync()
    {
        if (_reedCurtainOpened || _reedCurtainOpening || !_reedCurtainProjectionInitialized
            || !_waterSafetyActive || _waterSafetyPlayer is not { } player
            || _bridge is not { } bridge || !IsCurrentRiverObjective(_reedCurtainSessionIdentity)
            || GetTree().Paused || player.InIntro || IsWaterSafetySuspended(bridge, player)
            || GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator
                { HeldItem: not null } or CarryCoordinator { ActionInProgress: true }
            || !bridge.IsInteractionAvailable(BypassInteractionId)) return;

        // Both walking and E use this one checkpoint. A committed projection
        // takes over the opening lock and changes the tween generation.
        var generation = _reedCurtainTweenGeneration;
        _reedCurtainOpening = true;
        try
        {
            await bridge.DispatchInteractionAsync(BypassInteractionId);
        }
        catch (Exception error)
        {
            GD.PushWarning($"W02 reed passage failed: {error.Message}");
        }
        finally
        {
            // A rejected step can be retried by pressing E or stepping again.
            if (generation == _reedCurtainTweenGeneration) _reedCurtainOpening = false;
        }
    }

    private void PartReedCurtain(bool animated)
    {
        var leftGoal = new Vector3(-1.35f, 0f, 1.15f);
        var rightGoal = new Vector3(1.35f, 0f, 1.15f);
        if (!animated)
        {
            SnapReedCurtain(opened: true);
            return;
        }

        CancelReedCurtainTween();
        if (_reedCurtainLeft is not { } left || !GodotObject.IsInstanceValid(left)
            || _reedCurtainRight is not { } right || !GodotObject.IsInstanceValid(right))
        {
            SnapReedCurtain(opened: true);
            return;
        }

        _reedCurtainOpening = true;
        SetReedCurtainCollision(blocking: true);
        var generation = _reedCurtainTweenGeneration;
        var sessionIdentity = _reedCurtainSessionIdentity;
        var tween = CreateTween();
        _reedCurtainTween = tween;
        const float duration = .42f;
        tween.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(left, "position", leftGoal, duration);
        tween.Parallel().TweenProperty(left, "rotation_degrees", new Vector3(0f, -14f, -6f), duration);
        tween.Parallel().TweenProperty(right, "position", rightGoal, duration);
        tween.Parallel().TweenProperty(right, "rotation_degrees", new Vector3(0f, 14f, 6f), duration);
        tween.Finished += () => FinishReedCurtainOpening(tween, generation, sessionIdentity);
    }

    private void FinishReedCurtainOpening(Tween tween, int generation, object? sessionIdentity)
    {
        if (generation != _reedCurtainTweenGeneration || !ReferenceEquals(_reedCurtainTween, tween)) return;

        _reedCurtainTween = null;
        _reedCurtainOpening = false;
        var bridge = _bridge;
        var projection = bridge is { } currentBridge && GodotObject.IsInstanceValid(currentBridge)
            ? currentBridge.CurrentW02WaterProjection()
            : null;
        if (bridge is null || !GodotObject.IsInstanceValid(bridge))
        {
            SnapReedCurtain(_reedCurtainProjectionInitialized && _reedCurtainOpened);
            return;
        }

        if (sessionIdentity is null
            || !ReferenceEquals(sessionIdentity, bridge.SessionIdentity)
            || projection is null
            || !ReferenceEquals(projection.SessionIdentity, sessionIdentity)
            || !projection.ReedOpened)
        {
            ApplyProjection();
            return;
        }

        SetReedCurtainCollision(blocking: false);
    }

    private void CancelReedCurtainTween()
    {
        _reedCurtainTweenGeneration++;
        if (_reedCurtainTween is { } tween && GodotObject.IsInstanceValid(tween) && tween.IsValid())
            tween.Kill();
        _reedCurtainTween = null;
        _reedCurtainOpening = false;
    }

    private void BuildOldApproach()
    {
        var piles = new Node3D { Name = "OldApproachPiles" };
        _world!.AddChild(piles);
        var random = new Random(20261017);
        var timbers = new Act1ConnectedWorld.BankTimbers(Vector3.Right);
        var postWood = WetPostMaterial();
        var boards = OldPlankMaterial();
        // The surviving side beam sags through the waterline. Attach it
        // to the actual leaning posts rather than their points on the bed.
        var runner = new Vector3[4];
        var riverSide = new Vector3(-.85f, 0f, -.62f).Normalized();
        for (var pile = 0; pile < _oldApproachTops.Length; pile++)
        {
            var x = 34.6f - 0.62f * pile;
            var z = 63.5f + 0.85f * pile;
            var above = 0.28f + (float)random.NextDouble() * 0.34f;
            var ground = TerrainHeight(x, z);
            var top = WaterLevel + above;
            var bottom = ground - 0.25f;
            var height = top - bottom;
            var pillar = new MeshInstance3D
            {
                Name = $"OldApproachPile{pile + 1}",
                MaterialOverride = postWood,
                Position = new Vector3(x, bottom + height * 0.5f, z),
                RotationDegrees = new Vector3(4f * ((pile % 3) - 1), 20f * pile, 5f + 4f * ((pile % 4) - 1.5f))
            };
            pillar.Mesh = timbers.Pile(pillar.Transform, height);
            piles.AddChild(pillar);
            _oldApproachTops[pile] = ToLocal(pillar.ToGlobal(Vector3.Up * (height * .5f)));
            if (pile < runner.Length)
            {
                var drop = WaterLevel + .14f - .095f * pile - pillar.Position.Y;
                runner[pile] = pillar.Position + pillar.Basis.Y * (drop / pillar.Basis.Y.Y) + riverSide * .17f;
            }
        }

        void Beam(string name, Vector3 start, Vector3 end)
        {
            var timber = RuralPropGeometry.Block(piles, name, new Vector3(.125f, .14f, start.DistanceTo(end) + .05f),
                start.Lerp(end, .5f), postWood, .008f);
            timber.Basis = Basis.LookingAt((end - start).Normalized(), Vector3.Up);
        }

        for (var i = 1; i < runner.Length; i++)
            Beam($"OldApproachStringer{i}", runner[i - 1], runner[i]);

        var edge = new Vector3[4];
        for (var plank = 0; plank < 4; plank++)
        {
            var remnant = new MeshInstance3D
            {
                Name = $"OldApproachPlank{plank + 1}",
                Position = new Vector3(33.2f - plank * 0.55f, WaterLevel + 0.10f + plank * 0.04f,
                    64.1f + 0.35f * plank),
                RotationDegrees = new Vector3(56f + plank * 6f, 24f - plank * 9f, 14f),
                MaterialOverride = boards
            };
            remnant.Mesh = timbers.Board(remnant.Transform, new Vector3(.17f, .05f, 1.5f));
            piles.AddChild(remnant);
            edge[plank] = remnant.Transform * new Vector3(0f, .08f, .115f + .082f * plank);
        }
        Beam("OldApproachOuterRail", edge[0], edge[^1]);
        Beam("OldApproachCrossTie", runner[1], edge[0]);
        Beam("OldApproachFallenTie", runner[2], edge[3]);
        timbers.AddCuts(piles, Snowless("a37c54", "wood_cut"));
    }

    private bool IsCurrentRiverObjective(object? identity) => identity is not null
        && _bridge is { } bridge && GodotObject.IsInstanceValid(bridge)
        && bridge.CurrentW02WaterProjection() is { ActiveSceneId: RiverSceneId } route
        && ReferenceEquals(route.SessionIdentity, identity) && ReferenceEquals(bridge.SessionIdentity, identity);

    internal bool TryGetOldApproachObjectiveTarget(object? identity, FirstPersonController player, Vector3 witnessPosition,
        out Vector3 point, out string label, out bool inspectionTarget)
    {
        point = default;
        label = string.Empty;
        inspectionTarget = false;
        if (!IsCurrentRiverObjective(identity)) return false;

        var feet = ToLocal(player.GlobalPosition);
        var position = new Vector2(feet.X, feet.Z);
        // The old piles are over water. Stop within ray reach on the dry shelf.
        var stance = new Vector2(36.85f, 63.55f);
        // Approaching from the side can put the player within reach well
        // before the nominated stance. Never send them back up the bank
        // while the same ray can already hit the nearest timber.
        for (var i = 0; i < _oldApproachTops.Length; i++)
        {
            var top = i == 0 ? witnessPosition : ToGlobal(_oldApproachTops[i]);
            if (!player.WithinInteractionReach(top, OldApproachTargetRadius - .1f)) continue;
            point = top;
            label = "Осмотрите старые сваи";
            inspectionTarget = true;
            return true;
        }

        var bank = new Vector2(RouteNodes[5].X, RouteNodes[5].Z);
        var towardsStance = (stance - bank).Normalized();
        var fromBank = position - bank;
        var onApproach = fromBank.Dot(towardsStance) >= -.65f && Mathf.Abs(fromBank.Cross(towardsStance)) <= 1.2f;
        var destination = onApproach ? stance : bank;
        point = ToGlobal(new Vector3(destination.X, TerrainHeight(destination.X, destination.Y), destination.Y));
        label = onApproach ? "Точка осмотра на берегу" : "Тропа вдоль берега";
        return true;
    }

    internal bool TryGetFarPierObjectiveTarget(object? identity, FirstPersonController player, bool approachingBoard,
        out Vector3 point, out string label, out bool inspectionTarget)
    {
        point = default;
        label = string.Empty;
        inspectionTarget = false;
        if (!IsCurrentRiverObjective(identity)) return false;

        var feet = ToLocal(player.GlobalPosition);
        var mouth = FarPierRoute[0];
        var farEnd = FarPierRoute[^1];
        var position = new Vector2(feet.X, feet.Z);
        var bank = new Vector2(mouth.X, mouth.Z);
        var inward = (new Vector2(farEnd.X, farEnd.Z) - bank).Normalized();
        var offset = position - bank;
        var pierDistance = SampleSegment(mouth, farEnd, feet.X, feet.Z).Distance;
        var alongPier = offset.Dot(inward);
        const float mouthRadius = .55f;
        var inPierCorridor = pierDistance <= FarPierWidth * .5f + .25f;
        if (approachingBoard)
        {
            if (offset.LengthSquared() <= mouthRadius * mouthRadius || (alongPier > mouthRadius && inPierCorridor))
                return TryGetEncounterObjectiveTarget(identity, player, out point, out label, out inspectionTarget);
            point = ToGlobal(mouth);
            label = "Вход на дальние мостки";
            return true;
        }

        if (alongPier > -.35f && inPierCorridor)
        {
            // Clear the end of the railing before turning down the bank.
            var offPier = bank - inward * .75f;
            point = ToGlobal(new Vector3(offPier.X, TerrainHeight(offPier.X, offPier.Y), offPier.Y));
            label = "Сойдите с мостков";
            return true;
        }

        var meadow = RouteNodes[7];
        var meadowPoint = new Vector2(meadow.X, meadow.Z);
        if ((position - meadowPoint).Dot((meadowPoint - bank).Normalized()) >= -mouthRadius)
            return false;

        point = ToGlobal(meadow);
        label = "Тропа вдоль берега";
        return true;
    }

    private void BuildFarPier()
    {
        BuildBoardwalk("FarPier", FarPierRoute, FarPierWidth, DeckMaterial());
        BuildLegRailing("FarPierRail", FarPierRoute, FarPierWidth, south: true, WetPostMaterial());
        BuildLegRailing("FarPierRailNorth", FarPierRoute, FarPierWidth, south: false, WetPostMaterial());

        // Rest across the second plank from the end. Both cleats bridge
        // three deck boards. The player's footing stays on the fixed deck.
        var inland = (FarPierRoute[^2] - FarPierRoute[^1]).Normalized();
        var rest = new Basis(inland, Vector3.Up, inland.Cross(Vector3.Up));
        var centre = FarPierRoute[^1] + inland * .315f;
        const float planksTop = .015f + .045f / 2f;
        const float cleatHeight = .057f;
        var cleatWood = WetPostMaterial();
        var iron = Snowless("433b32", "metal");
        foreach (var end in new[] { -.43f, .43f })
        {
            var cleat = RuralPropGeometry.Block(_world!, end < 0f ? "FarPierBoardSupportNear" : "FarPierBoardSupportFar",
                new(.424f, cleatHeight, .119f), centre + rest * new Vector3(0, planksTop + cleatHeight * .5f, end),
                cleatWood, .005f);
            cleat.Basis = rest;
            RuralPropGeometry.Block(cleat, "BackStop", new(BoardStopWidth, BoardStopHeight, .102f),
                new(-BoardStopDistance, (cleatHeight + BoardStopHeight) * .5f, 0f), cleatWood, .002f);
            foreach (var x in new[] { -BoardStopDistance, BoardStopDistance })
            {
                var at = new Vector3(x, cleatHeight * .5f + (x < 0f ? BoardStopHeight : 0f), 0f);
                RuralPropGeometry.Tube(cleat, "NailHead", at, at + Vector3.Up * .003f, .009f, iron, 8);
            }
        }

        _boardRest = new Transform3D(rest, centre + Vector3.Up * (planksTop + cleatHeight + BoardHalfThickness));
        // Use the knot in the first full strip of the deck atlas. The mark
        // faces down, so turn its coordinates back into the board's frame.
        var looseWood = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            uniform sampler2D timber : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
            instance uniform vec3 mark_origin = vec3(0.0);
            varying vec3 stock;
            void vertex() {
                stock = mark_origin.y < 0.0 ? mark_origin + VERTEX * vec3(1.0, -1.0, -1.0) : VERTEX;
            }
            void fragment() {
                vec2 uv = vec2(.5 + .74 * stock.z, .247 + .63 * (stock.x + .26 * stock.y));
                vec3 grain = texture(timber, uv).rgb;
                float pore = 1.0 - smoothstep(.08, .27, grain.r);
                float ends = smoothstep(.45, .59, abs(stock.z) + .038 * pore);
                vec3 resin = grain * vec3(1.09, .69, .43) * (1.0 - .28 * ends);
                float wet = 0.0;
                if (mark_origin.y < 0.0) {
                    // The damp front runs farther down open fibres, with
                    // separate broken tongues at each end of the contact.
                    float z = stock.z - mark_origin.z;
                    float x = stock.x + .009 * sin(18.0 * z) - .006;
                    float strand = sin(282.0 * stock.x + 2.4 * sin(64.0 * stock.x) + 4.0 * z);
                    float reach = .164 + .083 * pore + .045 * strand + .032 * sin(78.0 * x);
                    float width = .036 + .024 * pore + .008 * sin(31.0 * z);
                    wet = (1.0 - smoothstep(width - .014, width, abs(x)))
                        * (1.0 - smoothstep(reach - .052, reach, abs(z)));
                }
                ALBEDO = resin * mix(vec3(1.0), vec3(.19, .37, .49), wet);
                ROUGHNESS = mix(.62 + .14 * pore, .22, wet);
                SPECULAR = mix(.29, .55, wet);
            }
            """ } };
        if (DeckMaterial() is ShaderMaterial wood)
            looseWood.SetShaderParameter("timber", wood.GetShaderParameter("albedo_texture"));
        var board = RuralPropGeometry.Block(_world!, "FarPierLooseBoard",
            new(BoardHalfWidth * 2f, BoardHalfThickness * 2f, 1.15f), _boardRest.Origin, looseWood, .003f);
        board.Transform = _boardRest;
        _looseBoard = board;
        // The wet trace travels on the underside, clear of the two bearers.
        var mark = new MeshInstance3D
        {
            Name = "FarPierBoardMark",
            Mesh = new PlaneMesh { Size = new(.18f, .65f) },
            Position = new(0f, -BoardHalfThickness - .0006f, .025f),
            RotationDegrees = new(180f, 0f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = looseWood,
            Visible = false
        };
        board.AddChild(mark);
        mark.SetInstanceShaderParameter("mark_origin", mark.Position);
        _boardMark = mark;
    }

    private void BuildSummerBank()
    {
        // A rest on the inland verge, parallel to the path, facing the river.
        var benchSite = new Vector2(67.92f, 101.34f);
        var bench = TrackBody(new StaticBody3D
        {
            Name = "SummerBankBench",
            Position = new(benchSite.X, _meadowGround!(benchSite) - .035f, benchSite.Y),
            RotationDegrees = new(0, -49f, 0)
        });
        _world!.AddChild(bench);
        RuralPropModels.SlattedBench(bench, "Seat", Vector3.Zero, 0f, 1.65f, .49f, .44f);
        bench.AddChild(new CollisionShape3D
        {
            Name = "BenchSeatContact", Position = new(0, .455f, 0),
            Shape = new BoxShape3D { Size = new(1.65f, .07f, .44f) }
        });
        bench.AddChild(new CollisionShape3D
        {
            Name = "BenchBackContact", Position = new(0, .683f, -.225f),
            Shape = new BoxShape3D { Size = new(1.65f, .386f, .072f) }
        });

        // The opening between the trees: two willow groups flanking R08.
        var willowScene = ResourceLoader.Load<PackedScene>(SummerWillowScenePath)
            ?? throw new InvalidOperationException($"W02 is missing its summer willow: {SummerWillowScenePath}");
        var ground = _meadowGround!;
        Vector3 Root(float x, float z, float size)
        {
            // The imported root flare spans about 80 cm. Bury its downhill
            // edge in the displayed triangles, including on the river lip.
            var p = new Vector2(x, z);
            var dx = Vector2.Right * (.36f * size);
            var dz = Vector2.Down * (.36f * size);
            var edge = Mathf.Min(Mathf.Min(ground(p - dx), ground(p + dx)),
                Mathf.Min(ground(p - dz), ground(p + dz)));
            return new Vector3(x, Mathf.Min(ground(p), edge) - .04f, z);
        }
        for (var side = -1; side <= 1; side += 2)
        {
            var x = 78f + side * 3.6f;
            var size = side < 0 ? .86f : 1f;
            var group = new Node3D
            {
                Name = $"OpeningWillows{side}",
                Position = Root(x, 114f, size)
            };
            _world.AddChild(group);
            var willow = willowScene.Instantiate<Node3D>();
            willow.Name = "SummerWillowNear";
            willow.RotationDegrees = new Vector3(0, side < 0 ? 136f : 23f, 0);
            willow.Scale = Vector3.One * size;
            group.AddChild(willow);
        }

        // Uneven singles and pairs on the shoulders, clear of the reflection,
        // reed curtain, old piles and approach to the far boards.
        (float X, float Z, float Size, float Yaw)[] trees =
        [
            (4.5f, 26f, .94f, 21f), (15.4f, 24f, 1.18f, 153f),
            (16f, 38f, .79f, 263f), (26.5f, 35f, 1.05f, 85f),
            (29.5f, 53f, .88f, 134f), (45f, 60f, 1.22f, 307f),
            (49f, 68f, .82f, 38f), (42.7f, 77f, .92f, 201f),
            (63.7f, 95.8f, 1.03f, 254f), (84.2f, 122.6f, .94f, 114f)
        ];
        var low = GraphicsQuality.Low;
        foreach (var (x, z, size, yaw) in trees)
        {
            var willow = willowScene.Instantiate<Node3D>();
            willow.Name = $"BankWillow{(int)z}";
            willow.Position = Root(x, z, size);
            willow.RotationDegrees = new Vector3(0f, yaw, 0f);
            willow.Scale = Vector3.One * size;
            foreach (var visual in willow.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
            {
                visual.VisibilityRangeEnd = low ? 34f : 52f;
                visual.VisibilityRangeEndMargin = 6f;
                visual.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
                if (low) visual.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
            _world.AddChild(willow);
        }
    }

    private static ArrayMesh CreateMarshLeafMesh()
    {
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        surface.SetSmoothGroup(uint.MaxValue); // Opposite faces must not average their normals.
        var sectionY = new[] { 0f, 0.24f, 0.52f, 0.79f, 1f };
        var halfWidths = new[] { 0.018f, 0.082f, 0.068f, 0.035f, 0.004f };
        var centerZ = new[] { 0f, 0.035f, 0.11f, 0.17f, 0.20f };
        var left = new Vector3[sectionY.Length];
        var right = new Vector3[sectionY.Length];
        for (var section = 0; section < sectionY.Length; section++)
        {
            left[section] = new Vector3(-halfWidths[section], sectionY[section], centerZ[section]);
            right[section] = new Vector3(halfWidths[section], sectionY[section], centerZ[section]);
        }

        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            surface.AddVertex(a);
            surface.AddVertex(b);
            surface.AddVertex(c);
            surface.AddVertex(c);
            surface.AddVertex(b);
            surface.AddVertex(a);
        }

        for (var section = 0; section + 1 < sectionY.Length; section++)
        {
            Face(left[section], left[section + 1], right[section + 1]);
            Face(left[section], right[section + 1], right[section]);
        }
        surface.GenerateNormals();
        return surface.Commit();
    }

    // ------------------------------------------------------------------
    // Ground cover
    // ------------------------------------------------------------------

    private static readonly (float X, float Z, float Radius)[] ReedExclusionCircles =
    [
        (0f, 14.8f, 2.8f),
        (-16f, 25f, 2.8f),
        (5.8f, 32.3f, 2.8f),
        (31.2f, 85.6f, 2.6f)
    ];

    private static readonly (Vector2 A, Vector2 B)[] ReedExclusionSegments =
    [
        (new Vector2(0f, 0f), new Vector2(0f, 14f)),
        (new Vector2(0f, 14.8f), new Vector2(-16f, 25f)),
        (new Vector2(8.9f, 30.6f), new Vector2(5.8f, 32.3f)),
        (new Vector2(48f, 83f), new Vector2(33.2f, 83.9f))
    ];

    private static bool ReedBlocked(float x, float z)
    {
        if (Math.Abs(x - ReflectionStandCenter.X) < ReflectionStandSize.X * 0.5f + 0.5f
            && Math.Abs(z - ReflectionStandCenter.Z) < ReflectionStandSize.Y * 0.5f + 0.5f)
            return true;

        foreach (var (cx, cz, radius) in ReedExclusionCircles)
            if ((x - cx) * (x - cx) + (z - cz) * (z - cz) < radius * radius) return true;
        foreach (var (a, b) in ReedExclusionSegments)
        {
            var dx = b.X - a.X;
            var dz = b.Y - a.Y;
            var lengthSquared = dx * dx + dz * dz;
            var t = lengthSquared <= 0.001f
                ? 0f
                : Mathf.Clamp(((x - a.X) * dx + (z - a.Y) * dz) / lengthSquared, 0f, 1f);
            var px = a.X + dx * t;
            var pz = a.Y + dz * t;
            if ((x - px) * (x - px) + (z - pz) * (z - pz) < 2.4f) return true;
        }

        return false;
    }

    // Keep the old stem's centred, one-metre envelope. Four tapered,
    // two-sided blades cost sixteen triangles per existing instance.
    private static ArrayMesh BuildGrassFan(float width, float spread)
    {
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        surface.SetSmoothGroup(uint.MaxValue);
        for (var blade = 0; blade < 4; blade++)
        {
            var angle = blade * 2.4f;
            var outward = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
            var across = outward.Cross(Vector3.Up) * width;
            var root = Vector3.Down * .5f + outward * spread * .08f;
            var bend = outward * spread * (.09f + blade * .08f);
            var tip = Vector3.Up * (.5f - blade * .075f) + outward * spread * (.22f + blade * .26f);
            var left = bend - across;
            var right = bend + across;
            foreach (var point in new[] { root, left, right, right, left, tip, root, right, left, left, right, tip })
                surface.AddVertex(point);
        }
        surface.GenerateNormals();
        return surface.Commit();
    }

    private void BuildBankRushes()
    {
        var sprays = ReedSprays(close: false);
        var nearSprays = ReedSprays(close: true);
        var material = ReedLeafMaterial();
        var groundAt = _meadowGround!;
        var random = new Random(20261018);
        List<(Transform3D, Color)>[] plants = [new(), new(), new()];
        List<(Transform3D, Color)>[] nearPlants = [new(), new(), new()];
        // Only the landward fringe between the photo stand and the bend
        // passes close to the camera. At most 32 × 180 extra triangles.
        var nearRemaining = 32;

        void Patch(Vector2 bank, Vector2 along, Vector2 water, float low, float high, float baseHeight)
        {
            // Follow the visible waterline even where the bank bends. Spread
            // the roots along it in uneven colonies with lower outside shoots.
            for (var step = 0; step < 5; step++)
            {
                var reach = (low + high) * .5f;
                if (groundAt(bank + water * reach) > WaterLevel) low = reach;
                else high = reach;
            }
            var centre = bank + water * (low - .08f + random.NextSingle() * .23f);
            var radius = .43f + random.NextSingle() * 1.03f;
            var height = baseHeight + random.NextSingle() * .75f;
            var count = 6 + (int)(radius * 6f);
            var dry = random.NextSingle();
            for (var i = 0; i < count; i++)
            {
                var offset = Vector2.FromAngle(random.NextSingle() * Mathf.Tau) * MathF.Sqrt(random.NextSingle());
                var p = centre + along * (offset.X * radius) + water * (offset.Y * .62f);
                if (ReedBlocked(p.X, p.Y) || SampleRoute(p.X, p.Y).Distance < 2.8f) continue;
                // Keep the entire submerged line at R03 and the sight line
                // from the R05 bank to its first leaning pile unobstructed.
                if (p.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(p, new(8.9f, 30.6f), new(6.7f, 36.3f))) < 4f
                    || p.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(p, new(40f, 63f), new(34.6f, 63.5f))) < 3.24f)
                    continue;
                var ground = groundAt(p);
                if (ground < WaterLevel - .39f || ground > WaterLevel + .66f) continue;
                var foot = new Vector3(p.X, ground - .035f, p.Y);
                var variant = random.Next(5) switch { 0 => 2, 1 or 2 => 1, _ => 0 };
                var rise = height * (1.01f - .33f * offset.LengthSquared() + random.NextSingle() * .22f);
                var spread = .66f + random.NextSingle() * .42f;
                var basis = Basis.Identity.Rotated(Vector3.Up, random.NextSingle() * Mathf.Tau)
                    .Scaled(new Vector3(spread, rise, spread));
                var tint = new Color(.71f + dry * .29f, .8f + random.NextSingle() * .2f, .94f - dry * .31f);
                var close = nearRemaining > 0 && SampleSegment(RouteNodes[3], RouteNodes[4], p.X, p.Y).Distance <= 3.8f;
                if (close) nearRemaining--;
                (close ? nearPlants : plants)[variant].Add((new Transform3D(basis, foot), tint));
            }
        }

        for (var leg = 0; leg + 1 < MainRoute.Length; leg++)
        {
            var a = RouteNodes[MainRoute[leg]];
            var b = RouteNodes[MainRoute[leg + 1]];
            var run = new Vector2(b.X - a.X, b.Z - a.Z);
            var direction = run.Normalized();
            var water = new Vector2(-direction.Y, direction.X);
            for (var along = random.NextSingle() * 2f; along < run.Length(); along += 1.65f + random.NextSingle() * 3.5f)
                Patch(new Vector2(a.X, a.Z) + direction * along, direction, water, 2.85f, 5.7f, 1.04f);
        }

        // Two irregular fringes beside the quiet spur leave its deck clear.
        var start = new Vector2(RouteNodes[SpurA].X, RouteNodes[SpurA].Z);
        var spur = new Vector2(RouteNodes[SpurB].X, RouteNodes[SpurB].Z) - start;
        var axis = spur.Normalized();
        foreach (var side in new[] { -1f, 1f })
            for (var s = 2f + random.NextSingle(); s < spur.Length(); s += 1.4f + random.NextSingle() * 2.1f)
                Patch(start + axis * s, axis, axis.Orthogonal() * side, 1.65f, 5.2f, .82f);

        // Beyond the print the bank turns back onto the extended route
        // axis. Follow the actual triangles there, leaving the view from
        // the box to the open water clear.
        var end = new Vector2(RouteNodes[^1].X, RouteNodes[^1].Z);
        var forward = (end - new Vector2(RouteNodes[^2].X, RouteNodes[^2].Z)).Normalized();
        var river = new Vector2(-forward.Y, forward.X);
        foreach (var s in new[] { 5.4f, 6.6f, 8.1f, 11.8f, 13.3f, 16.9f })
            Patch(end + forward * s, forward, river, -1.5f, 1.5f, 1.22f);

        for (var i = 0; i < plants.Length; i++)
        {
            AddReedClump(_world!, $"BankRushes{i}", sprays[i], material, plants[i], shadows: false);
            AddReedClump(_world!, $"BankRushesNear{i}", nearSprays[i], material, nearPlants[i], shadows: false);
        }
        BuildLandMeadowFringe();
    }

    private void BuildLandMeadowFringe()
    {
        // A few low, broad-leaved clumps break up the bare uphill side while
        // leaving the walking line and every authored crossing untouched.
        var random = new Random(20261117);
        var leafMesh = CreateMarshLeafMesh();
        var placements = new List<(Transform3D Transform, int Variant)>();
        for (var leg = 2; leg <= 4; leg++)
        {
            var a = RouteNodes[MainRoute[leg]];
            var b = RouteNodes[MainRoute[leg + 1]];
            var dx = b.X - a.X;
            var dz = b.Z - a.Z;
            var length = new Vector2(dx, dz).Length();
            var direction = new Vector2(dx, dz) / length;
            var landSide = new Vector2(direction.Y, -direction.X);
            for (var along = 4.2f; along < length - 2.5f; along += 4.2f)
            {
                if (random.Next(5) == 0) continue;
                var t = along / length;
                var baseX = Mathf.Lerp(a.X, b.X, t);
                var baseZ = Mathf.Lerp(a.Z, b.Z, t);
                var clumpCount = random.Next(4) == 0 ? 2 : 1;
                for (var clump = 0; clump < clumpCount; clump++)
                {
                    var reach = 4.2f + (float)random.NextDouble() * 3.6f + clump * 1.3f;
                    var drift = (float)random.NextDouble() * 1.5f - 0.75f;
                    var centerX = baseX + landSide.X * reach + direction.X * drift;
                    var centerZ = baseZ + landSide.Y * reach + direction.Y * drift;
                    if (ReedBlocked(centerX, centerZ) || SampleRoute(centerX, centerZ).Side >= 0f) continue;

                    var blades = 3 + random.Next(2);
                    for (var blade = 0; blade < blades; blade++)
                    {
                        var spread = 0.08f + (float)random.NextDouble() * 0.24f;
                        var angle = (float)random.NextDouble() * Mathf.Tau;
                        var x = centerX + MathF.Cos(angle) * spread;
                        var z = centerZ + MathF.Sin(angle) * spread;
                        var ground = TerrainHeight(x, z);
                        if (ground < WaterLevel + 0.35f) continue;
                        var height = 0.42f + (float)random.NextDouble() * 0.38f;
                        var basis = Basis.Identity
                            .Rotated(Vector3.Up, angle)
                            .Rotated(new Vector3(-MathF.Sin(angle), 0f, MathF.Cos(angle)),
                                ((float)random.NextDouble() * 34f + 8f) * Mathf.Pi / 180f)
                            .Scaled(new Vector3(0.9f + (float)random.NextDouble() * 0.35f, height, 1f));
                        placements.Add((new Transform3D(basis, new Vector3(x, ground, z)), blade % 3));
                    }
                }
            }
        }

        var fresh = Snowless("6f8f4f", "grass_tuft");
        var deep = Snowless("55743f", "grass_tuft");
        var straw = Snowless("93894f", "grass_tuft");
        foreach (var group in placements.GroupBy(entry => entry.Variant))
        {
            var multimesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = leafMesh,
                InstanceCount = group.Count()
            };
            var index = 0;
            foreach (var entry in group) multimesh.SetInstanceTransform(index++, entry.Transform);
            _world!.AddChild(new MultiMeshInstance3D
            {
                Name = $"LandMeadowLeaves{group.Key}",
                Multimesh = multimesh,
                MaterialOverride = group.Key == 0 ? fresh : group.Key == 1 ? deep : straw,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        GD.Print($"w02-land-meadow: leaves={placements.Count} triangles={placements.Count * 16} batches={placements.Select(entry => entry.Variant).Distinct().Count()} collisions=0");
    }

    private static StandardMaterial3D ReedLeafMaterial() => new()
    {
        VertexColorUseAsAlbedo = true, Roughness = .94f, MetallicSpecular = .06f,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled
    };

    private ArrayMesh[]? _foldedReeds;

    private ArrayMesh[] ReedSprays(bool close)
    {
        if (close && _foldedReeds is not null) return _foldedReeds;
        ArrayMesh[] sprays = [ReedSpray(0, close), ReedSpray(1, close), ReedSpray(2, close)];
        if (close) _foldedReeds = sprays;
        return sprays;
    }

    // Root, narrow sheath, arching blades and an occasional branching seed
    // head share one opaque surface. The curtain and near bank share folded leaves.
    private static ArrayMesh ReedSpray(int variant, bool close)
    {
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        var random = new Random(7103 + variant * 23);
        var vertex = 0;
        void Point(Vector3 point, Vector3 normal, Color color)
        {
            surface.SetNormal(normal);
            surface.SetColor(color);
            surface.AddVertex(point);
            vertex++;
        }
        void Face(int a, int b, int c)
        {
            surface.AddIndex(a);
            surface.AddIndex(b);
            surface.AddIndex(c);
        }

        static Color Paint(string code) => Color.FromHtml(code).SrgbToLinear();
        var foot = Vector3.Down * .046f;
        var tip = new Vector3(.093f - variant * .064f, variant == 0 ? .83f : .96f, .046f + variant * .02f);
        var sheath = Paint("514b2a");
        var green = Paint(variant == 0 ? "7c994a" : "9aa259");
        var straw = Paint("b59654");
        var stalk = variant == 0 ? green : straw;
        var sides = close ? 5 : 3;
        for (var i = 0; i < sides; i++)
        {
            var axis = Vector2.FromAngle(Mathf.Tau * i / sides);
            var radial = new Vector3(axis.X, 0, axis.Y);
            Point(foot + radial * .012f, radial, sheath);
            Point(tip + radial * .0025f, radial, stalk);
        }
        for (var i = 0; i < sides; i++)
        {
            var here = i * 2;
            var next = (i + 1) % sides * 2;
            Face(here, next, here + 1);
            Face(here + 1, next, next + 1);
        }

        var blades = close ? 12 : 8;
        // Spend the close mesh on the silhouette at eye level. Edge normals
        // model the fold without a third row of vertices down each blade.
        var sections = close ? 9 : 3;
        for (var blade = 0; blade < blades; blade++)
        {
            var basal = blade < blades / 2;
            var knot = basal ? .025f : .12f + (blade - blades / 2) * (.63f / (blades / 2 - 1));
            var root = foot.Lerp(tip, knot);
            var angle = blade * 2.4f + random.NextSingle() * .72f;
            var aim = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
            var side = new Vector3(-aim.Z, 0f, aim.X);
            var rise = basal ? .57f + random.NextSingle() * .32f : .44f - knot * .19f + random.NextSingle() * .1f;
            var length = .19f + random.NextSingle() * .28f;
            var arch = .13f + random.NextSingle() * .44f;
            var width = .021f + random.NextSingle() * .016f;
            var twist = (random.NextSingle() - .5f) * 1.2f;
            var dry = basal && (blade + variant) % 4 == 0;
            var pigment = dry ? straw : green.Lerp(Paint("536f38"), random.NextSingle() * .85f);
            var baseColor = basal ? sheath : pigment.Darkened(.22f);
            var tipColor = pigment.Lerp(Paint("dbc87d"), dry ? .54f : .26f);
            for (var step = 0; step <= sections; step++)
            {
                var t = (float)step / sections;
                var outward = length * t * (.29f + .71f * t);
                var up = rise * t * (1.55f - .55f * t - arch * t * t);
                var centre = root + aim * outward + Vector3.Up * up;
                var normal = (Vector3.Up * (length * (.29f + 1.42f * t))
                    - aim * (rise * (1.55f - 1.1f * t - 3f * arch * t * t))).Normalized();
                var start = vertex;
                if (step == sections)
                {
                    Point(centre, normal, tipColor);
                    Face(start - 2, start, start - 1);
                    continue;
                }
                var cross = (side + normal * (twist * t)).Normalized();
                var wing = cross * (width * (.3f + 3f * t) * (1f - t));
                var tint = baseColor.Lerp(pigment, Mathf.Min(1f, 2.5f * t));
                Point(centre - wing, (normal - cross * .32f).Normalized(), tint.Darkened(.09f));
                Point(centre + wing, (normal + cross * .32f).Normalized(), tint);
                if (step == 0) continue;
                Face(start - 2, start, start - 1);
                Face(start - 1, start, start + 1);
            }
        }

        if (variant == 2)
        {
            var grain = Paint("e2be76");
            var husk = Paint("916038");
            var count = close ? 13 : 7;
            for (var i = 0; i < count; i++)
            {
                var t = (float)i / count;
                var axis = Vector2.FromAngle(i * 2.4f);
                var radial = new Vector3(axis.X, 0f, axis.Y);
                var start = foot.Lerp(tip, .81f + .19f * t);
                var end = start + radial * (.092f - .073f * t) + Vector3.Up * (.064f + random.NextSingle() * .05f);
                var wide = new Vector3(-axis.Y, 0f, axis.X) * (.011f + random.NextSingle() * .007f);
                var centre = start.Lerp(end, .61f) + Vector3.Up * .016f;
                var normal = (radial + Vector3.Up).Normalized();
                var first = vertex;
                Point(start, normal, husk);
                Point(centre - wide, normal, straw);
                Point(centre + wide, normal, grain);
                Point(end, normal, grain);
                Face(first, first + 1, first + 2);
                Face(first + 1, first + 3, first + 2);
            }
        }
        return surface.Commit();
    }

    private static void AddReedClump(Node3D owner, string name, Mesh spray, Material material,
        List<(Transform3D Placement, Color Tint)> shoots, bool shadows)
    {
        if (shoots.Count == 0) return;
        var plants = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true, Mesh = spray, InstanceCount = shoots.Count
        };
        for (var i = 0; i < shoots.Count; i++)
        {
            plants.SetInstanceTransform(i, shoots[i].Placement);
            plants.SetInstanceColor(i, shoots[i].Tint);
        }
        owner.AddChild(new MultiMeshInstance3D
        {
            Name = name, Multimesh = plants, MaterialOverride = material,
            CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On
                : GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private void BuildFieldDressing()
    {
        DressMeadow(_meadowGround!);
        _meadowGround = null;

        // All distant trees share the same four-triangle cutout and atlas.
        var farScene = ResourceLoader.Load<PackedScene>(SummerWillowFarScenePath)
            ?? throw new InvalidOperationException($"W02 is missing its far willow: {SummerWillowFarScenePath}");
        var farSource = farScene.Instantiate<Node3D>();
        ArrayMesh farMesh;
        try
        {
            var visual = farSource as MeshInstance3D
                ?? farSource.GetNodeOrNull<MeshInstance3D>("SummerWillow_Far_LOD2");
            farMesh = visual?.Mesh as ArrayMesh
                ?? throw new InvalidOperationException("W02 far willow has no SummerWillow_Far_LOD2 ArrayMesh.");
            if (farMesh.GetSurfaceCount() != 1 || farMesh.GetFaces().Length != 12
                || farMesh.SurfaceGetMaterial(0) is not StandardMaterial3D
                    { Transparency: BaseMaterial3D.TransparencyEnum.AlphaScissor, AlbedoTexture: not null })
                throw new InvalidOperationException("W02 far willow requires four triangles and one imported cutout atlas material.");
        }
        finally
        {
            farSource.Free();
        }
        var farBounds = farMesh.GetAabb();
        if (farBounds.Size.Y <= 0f || farBounds.Size.X <= 0f
            || Mathf.Abs(farBounds.Position.Y) > .0001f
            || Mathf.Abs(farBounds.Size.X - farBounds.Size.Z) > .0001f)
            throw new InvalidOperationException("W02 far willow lost its rooted square crosscard envelope.");
        // Light both atlas views as one rounded crown. The flat card normals
        // otherwise produce a bright wedge wherever the two planes cross.
        var cutout = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_disabled, diffuse_lambert_wrap;
            uniform sampler2D atlas : source_color, filter_linear_mipmap, repeat_disable;
            uniform float card_radius;
            varying vec3 crown_normal;
            void vertex() {
                UV.y *= COLOR.a;
                vec2 eye = CAMERA_POSITION_WORLD.xz - MODEL_MATRIX[3].xz;
                eye /= max(.001, length(eye));
                vec2 side = vec2(eye.y, -eye.x);
                vec2 offset = (mat3(MODEL_MATRIX) * vec3(VERTEX.x, 0.0, VERTEX.z)).xz;
                float radius = card_radius * max(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[2].xyz));
                vec2 arc = eye * .82 + side * dot(offset, side) / radius;
                crown_normal = mat3(VIEW_MATRIX) * vec3(arc.x, 1.08 - 2.7 * UV.y, arc.y);
            }
            void fragment() {
                vec4 leaf = texture(atlas, UV);
                ALPHA = leaf.a;
                ALPHA_SCISSOR_THRESHOLD = .24;
                NORMAL = normalize(crown_normal);
                ALBEDO = leaf.rgb * COLOR.rgb * (1.06 - .32 * smoothstep(.08, .53, UV.y));
                ROUGHNESS = .94;
                SPECULAR = .1;
            }
            """ } };
        var atlas = ((StandardMaterial3D)farMesh.SurfaceGetMaterial(0)).AlbedoTexture;
        cutout.SetShaderParameter("atlas", atlas);
        cutout.SetShaderParameter("card_radius", farBounds.Size.X * .5f);
        // Project each mirrored crown onto the river itself. The bed otherwise
        // hides the virtual image, and a second camera would redraw the whole bank.
        var mirror = new ShaderMaterial { RenderPriority = 1, Shader = new Shader { Code = """
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
            uniform sampler2D atlas : source_color, filter_linear_mipmap, repeat_disable;
            uniform float river_y;
            varying vec3 projected;
            varying vec2 surface;
            varying flat float half_atlas;
            void vertex() {
                half_atlas = abs(VERTEX.x) > abs(VERTEX.z) ? 0.0 : 0.5;
                vec3 tree = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                float eye = max(.01, CAMERA_POSITION_WORLD.y - river_y);
                float k = eye / (eye + max(.0, tree.y - river_y));
                surface = mix(CAMERA_POSITION_WORLD.xz, tree.xz, k);
                // Keep the original perspective across the two triangles of each card.
                projected = vec3(UV.x, UV.y * COLOR.a, 1.0) * k;
                POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(surface.x, river_y, surface.y, 1.0);
            }
            void fragment() {
                vec2 uv = projected.xy / projected.z;
                vec2 dx = dFdx(uv), dy = dFdy(uv);
                float span = length(surface - CAMERA_POSITION_WORLD.xz);
                float wave = dot(surface, vec2(5.3, -3.2)) - TIME * 1.15;
                float chop = sin(wave + 2.4 * sin(dot(surface, vec2(1.3, .7)) + TIME * .46));
                float detail = 1.0 - smoothstep(.16, .95, length(fwidth(surface)));
                vec2 shift = vec2(.011 * chop, .037 * sin(wave * .73 + chop)) * detail;
                uv.x = clamp(uv.x + shift.x, half_atlas + .012, half_atlas + .488);
                uv.y += shift.y;
                vec4 leaf = textureGrad(atlas, uv, dx, dy);
                float shade = smoothstep(7.0, 15.0, span) * (.36 + .13 * chop * detail);
                ALBEDO = vec3(.024, .061, .054) + leaf.rgb * COLOR.rgb * .17;
                ALPHA = leaf.a * shade * smoothstep(.0, .08, uv.y);
            }
            """ } };
        mirror.SetShaderParameter("atlas", atlas);
        mirror.SetShaderParameter("river_y", _world!.ToGlobal(Vector3.Up * WaterLevel).Y);
        cutout.NextPass = mirror;
        var zs = FloodplainRows();
        const int willowLimit = 120;
        var willowPlacements = new List<(Transform3D Pose, Color Tint)>(willowLimit);
        var farRandom = new Random(20261118);
        float Range(float min, float max) => Mathf.Lerp(min, max, farRandom.NextSingle());

        void Plant(Vector2 site, float height, float clearance, float spread = 1f)
        {
            if (willowPlacements.Count >= willowLimit) return;
            // Place cards on actual mesh vertices, including the coarse rows
            // beyond either end of the water. Their bases overlap the soil.
            var x = TerrainMinX + RenderStep * Mathf.Round((site.X - TerrainMinX) / RenderStep);
            if (x < TerrainMinX || x > TerrainMaxX + 42f) return;
            // BuildEastEdgeContinuation switches to six-metre columns here.
            if (x > TerrainMaxX + 12f)
                x = TerrainMaxX + 6f * Mathf.Round((x - TerrainMaxX) / 6f);
            var z = zs.MinBy(row => Mathf.Abs(row - site.Y));
            foreach (var (pose, _) in willowPlacements)
            {
                var dx = pose.Origin.X - x;
                var dz = pose.Origin.Z - z;
                if (dx * dx + dz * dz < clearance * clearance) return;
            }
            var ground = x > TerrainMaxX ? EastEdgeHeight(x, z) : HorizonHeight(x, z);
            if (ground < WaterLevel + .45f) return;
            var yaw = Range(0f, Mathf.Tau);
            var horizontal = height * spread * Range(.77f, 1.21f) / farBounds.Size.X;
            // Keep the low thickets dense. Expose different lengths of bole
            // on mature trees without advancing the placement random stream.
            var crop = spread > 1.7f || height < 3.6f ? .56f : .73f + .09f * Mathf.Sin(2.19f * x + 1.07f * z);
            var visibleSourceHeight = farBounds.Size.Y * (1f - .01f / (1.01f * crop));
            var basis = new Basis(Vector3.Up, yaw) * Basis.FromScale(
                new Vector3(horizontal, height / visibleSourceHeight, horizontal * Range(.77f, 1.14f)));
            var tint = new Color(.64f, .77f, .69f).Lerp(new Color(1f, .98f, .76f), Range(0, 1));
            tint.A = crop; // Opacity comes entirely from the atlas.
            willowPlacements.Add((new Transform3D(basis, new Vector3(x, ground - .16f, z)), tint));
        }

        // The mature trees follow the shoulder of each bend. Short broad
        // clumps climb from the lip in front, breaking up the bases of the
        // taller crowns; the two layers separate as the player walks the pier.
        void Grove(Vector2 start, Vector2 end, float height, int count)
        {
            var along = (end - start).Normalized();
            var inland = new Vector2(-along.Y, along.X);
            var crest = Range(.24f, .76f);
            for (var i = 0; i < count; i++)
            {
                var t = (i + Range(.08f, .92f)) / count;
                var site = start.Lerp(end, t);
                var crown = height * (1f - .74f * Mathf.Abs(t - crest)) * Range(.78f, 1.12f);
                Plant(site + inland * Range(-1.6f, 5.3f), crown, 2.1f, Range(1.11f, 1.49f));
                if (i % 2 == 0)
                    Plant(site - inland * Range(3.5f, 6.7f) + along * Range(-2f, 2f),
                        Range(2.4f, 4.6f), 1.8f, Range(1.8f, 2.7f));
            }
        }

        Grove(new(-10, -62), new(-36, -51), 7.6f, 4);
        Grove(new(-50, -37), new(-64, -14), 9.2f, 6);
        Grove(new(-66, -6), new(-64, 14), 10.5f, 5);
        Grove(new(-65, 23), new(-57, 41), 7.3f, 4);
        Grove(new(-55, 52), new(-35, 73), 10.7f, 7);
        Grove(new(-32, 74), new(-22, 91), 8.2f, 6);
        Grove(new(-20, 94), new(-12, 103), 6.1f, 4);
        // Keep the low saddle opposite the sunlit water at R06.
        Grove(new(-5, 124), new(12, 138), 9.5f, 5);
        Grove(new(23, 151), new(37, 167), 8.1f, 3);
        Grove(new(43, 173), new(74, 180), 9.4f, 3);

        // Low growth just above the waterline on the far side of the channel.
        (float X, float Z, float Height)[] thickets =
        [
            (-51f, 38f, 2.1f), (-47f, 43f, 2.9f), (-45f, 46f, 1.8f),
            (-35f, 64f, 2.7f), (-33f, 67f, 3.3f), (-30f, 70f, 1.9f),
            (-18f, 81f, 3.1f), (-15f, 83f, 2.1f), (-12f, 87f, 3.5f),
            (-9f, 96f, 2.8f), (-6f, 101f, 2.2f), (-3f, 105.5f, 1.8f),
            (1.5f, 116f, 1.7f), (0f, 119f, 2.7f)
        ];
        foreach (var (x, z, height) in thickets)
            Plant(new(x, z), height, 1.5f, 2.45f);

        // The meadow side is visible at a grazing angle from the far pier.
        // Separate trunks in depth and leave the print's sightline open.
        (float X, float Z, float Height)[] meadowEdge =
        [
            (3f, -61f, 5.2f), (21f, -15f, 6.4f), (26f, 5f, 3.2f), (34f, 13f, 5.6f),
            (36f, 25f, 4.1f), (49f, 29f, 7.3f), (55f, 39f, 4.4f), (64f, 55f, 6.3f),
            (72f, 60f, 3.8f), (78f, 70f, 5.4f), (91f, 74f, 3.3f), (80f, 84f, 6.1f),
            (94f, 90f, 4.2f), (89f, 101f, 5.1f), (95f, 113f, 3.1f),
            (91.5f, 128f, 4.6f), (96f, 135f, 2.8f)
        ];
        foreach (var (x, z, height) in meadowEdge)
            Plant(new(x, z), height, 7.5f);

        // Overlap low, wide crowns under a few taller trees. Keep the gaps
        // across the water behind the keeper and the sun's reflection open.
        (float X, float Z, float Height)[] copses =
        [
            (126f, 19f, 2.8f), (132f, 22f, 4.7f), (126f, 23f, 3.1f),
            (120f, 48f, 2.3f), (126f, 51f, 4.8f), (120f, 52f, 3.3f),
            (126f, 55f, 5.7f), (126f, 58f, 2.7f),
            (132f, 78f, 3.1f), (138f, 80f, 4.4f), (132f, 82f, 2.6f),
            (114f, 106f, 2.1f), (120f, 108f, 3.6f), (114f, 109f, 2.8f),
            (120f, 111f, 4.7f), (120f, 113f, 2.4f)
        ];
        foreach (var (x, z, height) in copses)
            Plant(new(x, z), height, 1.5f, height < 3.5f ? 1.45f : 1.05f);

        var willowMultimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = farMesh,
            UseColors = true,
            InstanceCount = willowPlacements.Count
        };
        for (var index = 0; index < willowPlacements.Count; index++)
        {
            willowMultimesh.SetInstanceTransform(index, willowPlacements[index].Pose);
            willowMultimesh.SetInstanceColor(index, willowPlacements[index].Tint);
        }
        _world!.AddChild(new MultiMeshInstance3D
        {
            Name = "HorizonWillows",
            Multimesh = willowMultimesh,
            MaterialOverride = cutout,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        GD.Print($"w02-horizon-willows: instances={willowPlacements.Count} triangles={willowPlacements.Count * 4} "
            + $"maxInstances={willowLimit} maxTriangles={willowLimit * 4} batches=1 surfaces=1 shadows=off reflectionPass=1");
        BuildFarBankBackdrop(zs);
        BuildEastEdgeContinuation(zs);
    }

    private static float[] FloodplainRows()
    {
        // BuildTerrain rounds up to the last full cell (currently Z = 149).
        // Match every boundary vertex, then widen the spacing past both ends.
        var cells = Mathf.CeilToInt((TerrainMaxZ - TerrainMinZ) / RenderStep);
        var lastZ = TerrainMinZ + cells * RenderStep;
        var zs = new List<float> { TerrainMinZ - 90f, TerrainMinZ - 68f, TerrainMinZ - 54f };
        for (var i = 14; i > 0; i--) zs.Add(TerrainMinZ - i * 2f * RenderStep);
        for (var i = 0; i <= cells; i++) zs.Add(TerrainMinZ + i * RenderStep);
        for (var i = 1; i <= 14; i++) zs.Add(lastZ + i * 2f * RenderStep);
        zs.AddRange([lastZ + 54f, lastZ + 69f, lastZ + 90f, lastZ + 118f, lastZ + 151.5f]);
        return zs.ToArray();
    }

    // All four visual edges share the terrain's winding, material coordinates
    // and indexed vertices within each patch. No additional physics surface.
    private static void AddFloodplainGrid(SurfaceTool surface, IReadOnlyList<float> xs,
        ReadOnlySpan<float> zs, Func<float, float, float> height, ref int offset)
    {
        const float e = 1.2f;
        foreach (var z in zs)
        foreach (var x in xs)
        {
            var p = new Vector3(x, height(x, z), z);
            var dx = height(x + e, z) - height(x - e, z);
            var dz = height(x, z + e) - height(x, z - e);
            surface.SetNormal(new Vector3(-dx, 2f * e, -dz).Normalized());
            surface.SetColor(BankPigment(p));
            surface.SetUV(new Vector2(x, z) * .06f);
            surface.AddVertex(p);
        }

        for (var row = 0; row + 1 < zs.Length; row++)
        for (var column = 0; column + 1 < xs.Count; column++)
        {
            var a = offset + row * xs.Count + column;
            var b = a + xs.Count;
            surface.AddIndex(a); surface.AddIndex(b + 1); surface.AddIndex(b);
            surface.AddIndex(a); surface.AddIndex(a + 1); surface.AddIndex(b + 1);
        }
        offset += xs.Count * zs.Length;
    }

    // The final route segment ends at the print. Beyond the physical grid
    // its signed side would cut the distant pool straight across. Round the
    // bend on both adjoining backdrop meshes, preserving every shared edge.
    private static float HorizonHeight(float x, float z)
    {
        var original = TerrainHeight(x, z);
        var lastZ = TerrainMinZ + Mathf.Ceil((TerrainMaxZ - TerrainMinZ) / RenderStep) * RenderStep;
        // Past the pool's outer radius, the existing backdrop rows used
        // to end in a level line behind the print. Roll the dry ground up
        // and back down, matching the west strip and the outermost row.
        var depth = z - lastZ - 45f;
        if (depth > 0f)
        {
            var envelope = Smooth(depth / 30f) * (1f - Smooth((depth - 42f) / 58f))
                * Smooth((x - TerrainMinX) / 32f) * (1f - Smooth((x - TerrainMaxX - 12f) / 68f));
            var along = x + depth * .23f;
            var crest = 7.4f + 3.2f * MathF.Sin(along * .052f + .6f)
                + 1.5f * MathF.Sin(along * .116f - 1.1f);
            return original + envelope * crest;
        }
        var outside = Mathf.Max(x - TerrainMaxX, z - lastZ);
        if (outside <= 0f || z < RouteNodes[^1].Z) return original;
        var end = RouteNodes[^1];
        var leg = end - RouteNodes[^2];
        var p = new Vector2(x - end.X, z - end.Z);
        var inland = p.Dot(new Vector2(leg.Z, -leg.X).Normalized());
        var radius = p.Length();
        var weight = Smooth(outside / 8f) * Smooth(p.Y / 14f) * (1f - Smooth((Mathf.Abs(inland) - 13f) / 14f))
            * (1f - Smooth((radius - 65f) / 12f));
        if (weight <= 0f) return original;
        var bend = 4.1f * MathF.Sin(.19f * p.Y) + 1.6f * MathF.Sin(.29f * p.X + .11f * p.Y);
        var pool = Mathf.Lerp(WaterBed + .3f, FarBank, Smooth((radius - 46f + bend * .62f) / 20f));
        var bank = Mathf.Lerp(pool, FarBank + .22f, Smooth((inland + bend + 6f) / 14f));
        return Mathf.Lerp(original, bank + Relief(x, z) * .55f, weight);
    }

    private void BuildFarBankBackdrop(float[] zs)
    {
        // This is a presentation-only roll behind the authored terrain edge;
        // the route and its matching terrain collider remain unchanged.
        float Lift(float x, float z)
        {
            var depth = Mathf.Max(0f, -x - 72f);
            var envelope = Smooth(depth / 15f) * (1f - Smooth((depth - 46f) / 30f));
            var warpedZ = z + depth * (0.16f + 0.06f * MathF.Sin(z * 0.03f));
            var ridge = 4.1f
                + 2.4f * MathF.Sin(warpedZ * 0.045f + 0.6f)
                + 1.1f * MathF.Sin(warpedZ * 0.117f - 0.9f)
                + 0.5f * MathF.Sin(warpedZ * 0.19f + 0.2f);
            return envelope * ridge;
        }

        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        var xs = new[] { -148f, -128f, -114f, -104f, -96f, -90f, -84f, -78f, TerrainMinX };
        var offset = 0;
        AddFloodplainGrid(surface, xs, zs, (x, z) => TerrainHeight(x, z) + Lift(x, z), ref offset);

        // Close only the open ends outside the walkable grid. Follow the
        // existing river bed until it climbs above the distant water plane.
        var columns = Mathf.CeilToInt((TerrainMaxX - TerrainMinX) / RenderStep) + 1;
        var across = new float[columns];
        for (var i = 0; i < columns; i++) across[i] = TerrainMinX + i * RenderStep;
        var first = Array.IndexOf(zs, TerrainMinZ);
        var last = first + Mathf.CeilToInt((TerrainMaxZ - TerrainMinZ) / RenderStep);
        AddFloodplainGrid(surface, across, zs.AsSpan(0, first + 1), TerrainHeight, ref offset);
        AddFloodplainGrid(surface, across, zs.AsSpan(last), HorizonHeight, ref offset);

        _world!.AddChild(new MeshInstance3D
        {
            Name = "SummerFloodplainFarRoll",
            Mesh = surface.Commit(),
            MaterialOverride = _bankGrass,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        var cells = (xs.Length - 1) * (zs.Length - 1) + (columns - 1) * (first + zs.Length - 1 - last);
        GD.Print($"w02-far-bank-roll: columns={xs.Length} rows={zs.Length} triangles={cells * 2} collisions=0");
    }

    private void BuildEastEdgeContinuation(float[] zs)
    {
        // Join the existing terrain at its exact east-edge samples. The soft
        // rise continues the land visually; collision remains the authored mesh.
        var xs = new List<float>(28) { TerrainMaxX };
        for (var x = TerrainMaxX + RenderStep; x <= TerrainMaxX + 12f; x += RenderStep)
            xs.Add(x);
        for (var x = TerrainMaxX + 18f; x <= TerrainMaxX + 42f; x += 6f)
            xs.Add(x);
        for (var x = TerrainMaxX + 54f; x < TerrainMaxX + 204f; x += 12f)
            xs.Add(x);
        xs.Add(TerrainMaxX + 204f);

        var rows = zs.Length;
        var offset = 0;
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        AddFloodplainGrid(surface, xs, zs, EastEdgeHeight, ref offset);
        _world!.AddChild(new MeshInstance3D
        {
            Name = "SummerEastLandContinuation",
            Mesh = surface.Commit(),
            MaterialOverride = _bankGrass,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var random = new Random(20261119);
        var leaves = CreateMarshLeafMesh();
        var cover = new List<(Transform3D Transform, int Variant)>();
        for (var patch = 0; patch < 18; patch++)
        {
            var centerX = 104f + (float)random.NextDouble() * 42f;
            var centerZ = 94f + (float)random.NextDouble() * 48f;
            if (ReedBlocked(centerX, centerZ) || SampleRoute(centerX, centerZ).Side >= 0f) continue;
            var leafCount = 3 + random.Next(3);
            for (var leaf = 0; leaf < leafCount; leaf++)
            {
                var spread = 0.12f + (float)random.NextDouble() * 0.42f;
                var angle = (float)random.NextDouble() * Mathf.Tau;
                var x = centerX + MathF.Cos(angle) * spread;
                var z = centerZ + MathF.Sin(angle) * spread;
                var ground = EastEdgeHeight(x, z);
                if (ground < WaterLevel + 0.35f) continue;
                var height = 0.55f + (float)random.NextDouble() * 0.42f;
                var basis = Basis.Identity
                    .Rotated(Vector3.Up, angle)
                    .Rotated(new Vector3(-MathF.Sin(angle), 0f, MathF.Cos(angle)),
                        ((float)random.NextDouble() * 34f + 8f) * Mathf.Pi / 180f)
                    .Scaled(new Vector3(0.9f + (float)random.NextDouble() * 0.35f, height, 1f));
                cover.Add((new Transform3D(basis, new Vector3(x, ground, z)), leaf % 3));
            }
        }

        var fresh = Snowless("6f8f4f", "grass_tuft");
        var deep = Snowless("55743f", "grass_tuft");
        var straw = Snowless("93894f", "grass_tuft");
        foreach (var group in cover.GroupBy(entry => entry.Variant))
        {
            var multimesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = leaves,
                InstanceCount = group.Count()
            };
            var index = 0;
            foreach (var entry in group) multimesh.SetInstanceTransform(index++, entry.Transform);
            _world.AddChild(new MultiMeshInstance3D
            {
                Name = $"EastLandLeaves{group.Key}",
                Multimesh = multimesh,
                MaterialOverride = group.Key == 0 ? fresh : group.Key == 1 ? deep : straw,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        GD.Print($"w02-east-land-continuation: columns={xs.Count} rows={rows} triangles={(xs.Count - 1) * (rows - 1) * 2} "
            + $"leafInstances={cover.Count} leafTriangles={cover.Count * 16} collisions=0");
    }

    // ------------------------------------------------------------------
    // The water answer
    // ------------------------------------------------------------------

    // A single crest with a dark trough, losing its reflection in short
    // stretches. The same thin surface drifts and settles with the current.
    private static ArrayMesh WaterCrest()
    {
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        const int steps = 72;
        ReadOnlySpan<float> radii = [.333f, .352f, .371f, .38f, .4f];
        ReadOnlySpan<Color> colors =
        [
            new(.03f, .10f, .11f, 0), new(.02f, .07f, .09f, .35f),
            new(.54f, .72f, .66f, .23f), new(.95f, 1f, .91f, .72f), new(.63f, .82f, .75f, 0)
        ];
        for (var i = 0; i <= steps; i++)
        {
            var angle = (i % steps) * Mathf.Tau / steps;
            var axis = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            var drift = .012f * Mathf.Sin(3f * angle) + .006f * Mathf.Sin(7f * angle)
                + .003f * Mathf.Sin(13f * angle);
            var glint = Mathf.SmoothStep(.35f, .9f, .48f + .34f * Mathf.Sin(5f * angle)
                + .28f * Mathf.Cos(3f * angle) + .16f * Mathf.Sin(11f * angle));
            for (var j = 0; j < radii.Length; j++)
            {
                surface.SetColor(new Color(colors[j], colors[j].A * glint));
                surface.SetNormal(Vector3.Up);
                surface.AddVertex(axis * (radii[j] + drift));
                if (i == 0 || j == 0) continue;
                var b = i * radii.Length + j;
                var a = b - radii.Length;
                surface.AddIndex(a - 1); surface.AddIndex(a); surface.AddIndex(b);
                surface.AddIndex(a - 1); surface.AddIndex(b); surface.AddIndex(b - 1);
            }
        }
        return surface.Commit();
    }

    private void BuildWaterAnswer()
    {
        var presence = new WaterKeeper
        {
            Name = "SuAnasyPresence",
            Position = AnswerAtWater with { Y = EncounterPresenceRestY }
        };
        presence.Build(this);
        _world!.AddChild(presence);
        _suAnasy = presence;

        // The first ripples stir under the loose board.
        var ringRandom = new Random(20261021);
        var crest = WaterCrest();
        for (var ring = 0; ring < 3; ring++)
        {
            var ringMaterial = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.82f, 0.9f, 0.86f, 0.3f),
                VertexColorUseAsAlbedo = true,
                RenderPriority = 1,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };
            var mesh = new MeshInstance3D
            {
                Name = $"CurrentRing{ring + 1}",
                Mesh = crest,
                Rotation = new Vector3(0f, ring * 2.13f, 0f),
                Position = new Vector3(33f + (float)ringRandom.NextDouble() * 2f - 1f, WaterLevel + .004f,
                    84.5f + (float)ringRandom.NextDouble() * 2f - 1f),
                Scale = new Vector3(1f, 0.35f, 1f),
                MaterialOverride = ringMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _world.AddChild(mesh);
            _encounterRings.Add((mesh, mesh.Position));
        }
    }

    // ------------------------------------------------------------------
    // Interaction targets
    // ------------------------------------------------------------------

    private InteractionTarget EnsureTarget(string name, string interactionId, string prompt, Vector3 at, float radius,
        Node3D? parent = null)
    {
        var target = new InteractionTarget
        {
            Name = name,
            InteractionId = interactionId,
            Prompt = prompt,
            Position = at,
            CollisionLayer = 4u,
            CollisionMask = 0u
        };
        target.ConfigureRayOnly();
        target.AddChild(new CollisionShape3D
        {
            Name = name + "Ray",
            Shape = new SphereShape3D { Radius = radius }
        });
        (parent ?? this).AddChild(target);
        _targets.Add(target);
        return target;
    }

    internal static string RiverExitPrompt(RuntimeBridge bridge) =>
        bridge.PhotoBookReturnDestination() is { } destination ? $"Вернуться {destination}" : RiverExitFallback;

    private void EnsureTargets(RuntimeBridge bridge)
    {
        if (_targets.Count == 0)
        {
            if (_reflectionObservationStand is { } reflectionStand
                && GodotObject.IsInstanceValid(reflectionStand))
            {
                _reflectionTarget = EnsureTarget("WaterReflectionTarget", ReflectionInteractionId,
                    bridge.ResolveText(ReflectionLabelTextId),
                    ToLocal(reflectionStand.GlobalPosition + Vector3.Up * 0.45f), 0.72f);
                _reflectionTarget.PresentationBeforeDispatch = BeginReflectionComparison;
            }
            var reeds = EnsureTarget("WaterBypassTarget", BypassInteractionId,
                "Раздвинуть камыш", new Vector3(25f, 2.2f, 42f), 0.7f);
            reeds.PresentationBeforeDispatch = () =>
            {
                _ = TryPartReedsAsync();
                return false;
            };
            var piles = EnsureTarget("WaterOldApproachTarget", OldApproachInteractionId,
                "Осмотреть сваи", _oldApproachTops[0], OldApproachTargetRadius);
            // One ray target for the surviving row, never an enlarged volume
            // over the open water. The player's usual reach still applies.
            var top = new SphereShape3D { Radius = OldApproachTargetRadius };
            for (var i = 1; i < _oldApproachTops.Length; i++)
                piles.AddChild(new CollisionShape3D { Position = _oldApproachTops[i] - piles.Position, Shape = top });
            piles.AfterDispatch = () =>
            {
                if (_waterSafetyPlayer is { } player && _waterSafetyActive && !IsWaterSafetySuspended(bridge, player)
                    && bridge.PhotoWorldFactObserved("water_old_approach_seen"))
                    player.ShowRemark("Айдар", "Так вот где они к воде спускались…");
                return Task.FromResult(true);
            };
            if (_looseBoard is { } board && GodotObject.IsInstanceValid(board))
            {
                // The grip stays between the fixed cleats. A player at the
                // edge of reach must be able to put the board back from there.
                _encounterTarget = EnsureTarget("WaterEncounterTarget", EncounterInteractionId,
                    "Осмотреть край дощечки", _boardRest.Origin + Vector3.Up * .08f, .55f, parent: _world);
            }
            var print = EnsureTarget("WaterDampPrintTarget", DampPrintInteractionId,
                bridge.ResolveText(DampPrintLabelTextId), _exitPrintWitness, .38f);
            // The quest stays completed. Re-examining the print must not
            // submit another observation or change the visit checkpoint.
            print.PresentationBeforeDispatch = () =>
            {
                if (!bridge.PhotoWorldFactObserved("water_damp_print")) return true;
                ShowDampPrint(bridge, print);
                return false;
            };
            print.AfterDispatch = () =>
            {
                if (bridge.PhotoWorldFactObserved("water_damp_print")) ShowDampPrint(bridge, print);
                return Task.FromResult(true);
            };
            EnsureTarget("WaterReturnTarget", ReturnInteractionId, RiverExitFallback,
                new Vector3(78f, TerrainHeight(78f, 118.6f) + 1.5f, 118.6f), 0.8f);
        }

        if (_encounterTarget is { } encounter)
        {
            encounter.PresentationBeforeDispatch = BeginEncounterAction;
        }

        UpdateEncounterPrompt(_encounterWasResolved);
    }

    private void ShowDampPrint(RuntimeBridge bridge, InteractionTarget target)
    {
        if (bridge.ActiveSceneId != RiverSceneId || bridge.SessionIdentity is not { } session
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.ModalOpen || player.SessionTransitionActive) return;
        if (_raisedDampPrint is { } raised && GodotObject.IsInstanceValid(raised)
            && raised.IsRaisedFor(player, bridge, session, "P-WATER"))
        {
            raised.Dismiss();
            return;
        }
        if (JournalUi.PhotoBookFrontTexture("P-WATER") is not { } front
            || !player.TryShowPhotoSceneReference(bridge, session, "P-WATER", front, loosePrint: true)
            || player.GetChildren().OfType<PhotoSceneReference>()
                .FirstOrDefault(photo => photo.IsRaisedFor(player, bridge, session, "P-WATER")) is not { } reference)
        {
            player.ShowRemark("Айдар", "Уголок мокрый. А ящик под ним сухой…");
            return;
        }
        UiFoley.PlayWorld(this, ToGlobal(_exitPrintWitness), "prints");
        _raisedDampPrint = reference;
        if (GodotObject.IsInstanceValid(_exitPrint)) _exitPrint!.Hide();
        var inspect = target.Prompt;
        target.Prompt = "Положить снимок на ящик";
        reference.TreeExiting += () =>
        {
            if (!ReferenceEquals(reference, _raisedDampPrint)) return;
            _raisedDampPrint = null;
            if (GodotObject.IsInstanceValid(_exitPrint)) _exitPrint!.Show();
            if (GodotObject.IsInstanceValid(target)) target.Prompt = inspect;
        };
    }

    private void UpdateEncounterPrompt(bool encounterResolved)
    {
        if (_encounterTarget is not { } target || !GodotObject.IsInstanceValid(target)) return;
        if (encounterResolved)
        {
            target.Prompt = "Дощечка на месте";
            return;
        }

        target.Prompt = _boardLifted
            ? _bridge?.ResolveText(EncounterLabelTextId) ?? "Вернуть дощечку на место"
            : _encounterBoardInterrupted ? "Снова осмотреть край дощечки" : "Осмотреть край дощечки";
    }

    private void BuildExitStand()
    {
        var site = new Vector2(79.3f, 117.4f);
        var stand = TrackBody(new StaticBody3D
        {
            Name = "ExitPrintStand", Position = new(site.X, _meadowGround!(site), site.Y),
            RotationDegrees = new(0, -155f, 0)
        });
        _world!.AddChild(stand);
        // BuildFieldDressing releases the height sampler before the bridge can
        // bind the interactions. Keep the actual lid position for that later bind.
        _exitPrintWitness = ToLocal(stand.ToGlobal(Vector3.Up * .72f));
        var planks = OldPlankMaterial();
        var battens = WetPostMaterial();
        var lid = DeckMaterial();
        for (var i = 0; i < 6; i++)
        {
            var wood = i % 3 == 1 ? battens : planks;
            RuralPropGeometry.Block(stand, $"StandBoard{i}", new(.50f, .108f, .42f),
                new(0, .024f + i * .109f, 0), wood, .002f);
        }
        foreach (var x in new[] { -.205f, .205f })
            foreach (var z in new[] { -.222f, .222f })
                RuralPropGeometry.Block(stand, "StandBatten", new(.05f, .653f, .024f),
                    new(x, .2965f, z), battens, .002f);
        for (var i = -1; i <= 1; i++)
            RuralPropGeometry.Block(stand, $"Lid{i + 1}", new(.58f, .047f, .164f),
                new(0, .6465f, i * .167f), lid, .002f);
        stand.AddChild(new CollisionShape3D
        {
            Name = "CrateContact", Position = new(0, .32f, 0),
            Shape = new BoxShape3D { Size = new(.53f, .70f, .465f) }
        });
        if (WaterPrint.Create() is not { } print) return;
        _exitPrint = print;
        print.Name = "ExitPrint";
        print.Position = new Vector3(0f, .671f, 0f);
        print.RotationDegrees = new Vector3(-90f, 0f, 4f);
        stand.AddChild(print);
    }

    // ------------------------------------------------------------------
    // Structure helpers
    // ------------------------------------------------------------------

    private void BuildWalkingRibbon()
    {
        var ribbon = new Node3D { Name = "WalkingRibbon" };
        _world!.AddChild(ribbon);
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        var halfWidth = 0.95f;
        void Strip(Vector3[] nodes)
        {
            for (var leg = 0; leg + 1 < nodes.Length; leg++)
            {
                var a = nodes[leg];
                var b = nodes[leg + 1];
                var flat = new Vector2(b.X - a.X, b.Z - a.Z);
                var length = flat.Length();
                var direction = flat / length;
                var across = new Vector2(-direction.Y, direction.X);
                var stations = Mathf.Max(1, Mathf.RoundToInt(length / 1.4f));
                Vector3 Corner(float t, float side, float yOffset = 0.035f)
                {
                    var cx = Mathf.Lerp(a.X, b.X, t) + across.X * side * halfWidth;
                    var cz = Mathf.Lerp(a.Z, b.Z, t) + across.Y * side * halfWidth;
                    return new Vector3(cx, TerrainHeight(cx, cz) + yOffset, cz);
                }

                void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
                {
                    var normal = AnalyticNormal(p0.X, p0.Z);
                    foreach (var vertex in new[] { p0, p2, p1, p0, p3, p2 })
                    {
                        surface.SetNormal(normal);
                        surface.SetUV(new Vector2(vertex.X, vertex.Z) * 0.4f);
                        surface.AddVertex(vertex);
                    }
                }

                for (var station = 0; station < stations; station++)
                {
                    var t0 = station / (float)stations;
                    var t1 = (station + 1) / (float)stations;
                    var p0 = Corner(t0, -1f);
                    var p1 = Corner(t1, -1f);
                    var p2 = Corner(t1, 1f);
                    var p3 = Corner(t0, 1f);
                    Quad(p0, p1, p2, p3);
                }
            }
        }

        var main = MainRoute.Select(index => RouteNodes[index]).ToArray();
        Strip(main);
        Strip([RouteNodes[SpurA], RouteNodes[SpurB]]);
        ribbon.AddChild(new MeshInstance3D
        {
            Name = "WalkingRibbonMesh",
            Mesh = surface.Commit(),
            MaterialOverride = Snowless("8b7a58", "grass"),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private Material? _deckPlankFinish;

    // The treads run along local X, including on the bends. The wood atlas
    // already has painted joints: take just one intact strip per real plank.
    private static Material PlankFinish(Material deckMaterial)
    {
        if (deckMaterial is not ShaderMaterial source || !source.GetShaderParameter("has_albedo_texture").AsBool())
            return deckMaterial;
        var material = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            uniform sampler2D timber : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
            varying vec2 grain_uv;
            varying vec3 board;
            void vertex() {
                float span = VERTEX.x * INSTANCE_CUSTOM.w;
                float cut = INSTANCE_CUSTOM.x;
                float along = (cut < .5 ? -span : span) * .78 + .41 + .18 * fract(cut * 2.0);
                float across = VERTEX.z + (VERTEX.y - .0225) * sign(VERTEX.z);
                grain_uv = vec2(along, INSTANCE_CUSTOM.y + across * .55);
                board = vec3(span * 2.0, VERTEX.z, INSTANCE_CUSTOM.z);
            }
            void fragment() {
                vec3 grain = texture(timber, grain_uv).rgb;
                float value = dot(grain, vec3(.299, .587, .114));
                float fade = board.z;
                vec3 dry = mix(grain * vec3(1.09, 1.04, .97), vec3(value) * vec3(1.0, 1.04, 1.10), .12 + .55 * fade);
                // Moisture wicks into the ends and the sheltered edges.
                // Darker fibres carry the stain farther towards the worn centre.
                float wick = (.15 - value) * 1.7 + (fade - .5) * board.x * .31;
                float ends = smoothstep(.60, 1.01, abs(board.x) + wick);
                float edge = smoothstep(.093, .110, abs(board.y));
                float damp = clamp(.75 * ends + .32 * edge, 0.0, 1.0);
                ALBEDO = dry * (.88 + .35 * fade) * mix(vec3(1.0), vec3(.54, .62, .68), damp);
                ROUGHNESS = mix(.87, .49, damp);
                SPECULAR = mix(.15, .31, damp);
            }
            """ } };
        material.SetShaderParameter("timber", source.GetShaderParameter("albedo_texture"));
        return material;
    }

    private void AddDeckPlanks(Node3D root, string name, float width, List<Transform3D> planks, Material deckMaterial)
    {
        var batch = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = RuralPropGeometry.ChamferBox(new(width, .045f, .22f), .003f),
            UseCustomData = true,
            InstanceCount = planks.Count
        };
        // V centres between the seams of weathered_wood_boards_v4. The
        // 22 cm face samples ±.0605 in V. Keep neighbouring cuts distinct.
        ReadOnlySpan<float> rows = [.236f, .418f, .606f, .789f];
        var random = new Random(7319 + planks.Count);
        var row = 0;
        for (var i = 0; i < planks.Count; i++)
        {
            row = (row + random.Next(1, rows.Length)) % rows.Length;
            batch.SetInstanceTransform(i, planks[i]);
            batch.SetInstanceCustomData(i, new Color((float)random.NextDouble(), rows[row],
                (float)random.NextDouble(), 1f / width));
        }
        root.AddChild(new MultiMeshInstance3D
        {
            Name = name + "Planks",
            Multimesh = batch,
            MaterialOverride = _deckPlankFinish ??= PlankFinish(deckMaterial)
        });
    }

    private void BuildBoardwalk(string name, Vector3[] nodes, float width, Material deckMaterial)
    {
        var root = new Node3D { Name = name };
        _world!.AddChild(root);
        var planks = new List<Transform3D>();
        var posts = new List<Transform3D>();
        var body = TrackBody(new StaticBody3D { Name = name + "Contact", CollisionLayer = 1u, CollisionMask = 1u });
        body.SetMeta("footstepSurface", "wood");
        _world.AddChild(body);
        RegisterWaterSafetyDeck(body);
        var postMesh = new CylinderMesh { TopRadius = 0.07f, BottomRadius = 0.085f, Height = 1f, RadialSegments = 6 };
        for (var leg = 0; leg + 1 < nodes.Length; leg++)
        {
            var a = nodes[leg];
            var b = nodes[leg + 1];
            var flat = new Vector2(b.X - a.X, b.Z - a.Z);
            var length = flat.Length();
            var direction = flat / length;
            var right = new Vector2(-direction.Y, direction.X);
            var yaw = Mathf.RadToDeg(MathF.Atan2(direction.X, direction.Y));
            var pitch = -Mathf.RadToDeg(MathF.Atan2(b.Y - a.Y, length));
            // Yaw first, then the slope tilt about the leg's own right axis.
            var legBasis = Basis.Identity.Rotated(Vector3.Up, Mathf.DegToRad(yaw))
                * new Basis(Vector3.Right, Mathf.DegToRad(pitch));
            var midpoint = (a + b) * 0.5f;
            for (var along = 0.18f; along < length - 0.05f; along += 0.235f)
            {
                var t = along / length;
                planks.Add(new Transform3D(legBasis,
                    a + (b - a) * t + new Vector3(0f, .015f, 0f)));
            }

            for (var post = 0.4f; post < length; post += 2.3f)
            {
                var t = post / length;
                var at = a + (b - a) * t;
                foreach (var side in new[] { -1f, 1f })
                {
                    var px = at.X + right.X * side * (width * 0.5f - 0.12f);
                    var pz = at.Z + right.Y * side * (width * 0.5f - 0.12f);
                    var ground = TerrainHeight(px, pz);
                    var top = at.Y - 0.03f;
                    var bottom = Mathf.Min(ground - 0.55f, top - 0.3f);
                    var height = top - bottom;
                    posts.Add(new Transform3D(
                        Basis.Identity.Scaled(new Vector3(1f, height, 1f)),
                        new Vector3(px, bottom + height * 0.5f, pz)));
                }
            }

            // One physical board per leg keeps walking real over water.
            body.AddChild(new CollisionShape3D
            {
                Name = $"{name}Leg{leg + 1}Contact",
                Transform = new Transform3D(legBasis, midpoint + new Vector3(0f, -0.012f, 0f)),
                Shape = new BoxShape3D { Size = new Vector3(width, 0.09f, length + 0.18f) }
            });
            root.AddChild(new MeshInstance3D
            {
                Name = $"{name}Stringer{leg + 1}",
                Mesh = new BoxMesh { Size = new Vector3(width, 0.055f, length) },
                Transform = new Transform3D(legBasis, midpoint + new Vector3(0f, -0.035f, 0f)),
                MaterialOverride = WetPostMaterial()
            });
        }

        AddDeckPlanks(root, name, width, planks, deckMaterial);

        var postMultimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = postMesh,
            InstanceCount = posts.Count
        };
        for (var index = 0; index < posts.Count; index++)
            postMultimesh.SetInstanceTransform(index, posts[index]);
        root.AddChild(new MultiMeshInstance3D
        {
            Name = name + "Posts",
            Multimesh = postMultimesh,
            MaterialOverride = WetPostMaterial()
        });
    }

    private void BuildPlatform(string name, Vector3 center, float sizeX, float sizeZ, Material deckMaterial)
    {
        var root = new Node3D { Name = name };
        _world!.AddChild(root);
        var planks = new List<Transform3D>();
        for (var z = -sizeZ * 0.5f + 0.11f; z < sizeZ * 0.5f; z += 0.235f)
            planks.Add(new Transform3D(Basis.Identity, center + new Vector3(0f, .015f, z)));
        AddDeckPlanks(root, name, sizeX, planks, deckMaterial);
        root.AddChild(new MeshInstance3D
        {
            Name = name + "Stringer",
            Mesh = new BoxMesh { Size = new Vector3(sizeX, 0.055f, sizeZ) },
            Position = center + new Vector3(0f, -0.035f, 0f),
            MaterialOverride = WetPostMaterial()
        });

        var posts = new List<Transform3D>();
        foreach (var corner in new[]
                 {
                     new Vector2(-1f, -1f), new Vector2(1f, -1f),
                     new Vector2(-1f, 1f), new Vector2(1f, 1f)
                 })
        {
            var px = center.X + corner.X * (sizeX * 0.5f - 0.14f);
            var pz = center.Z + corner.Y * (sizeZ * 0.5f - 0.14f);
            var ground = TerrainHeight(px, pz);
            var top = center.Y - 0.03f;
            var bottom = Mathf.Min(ground - 0.55f, top - 0.3f);
            var height = top - bottom;
            posts.Add(new Transform3D(
                Basis.Identity.Scaled(new Vector3(1f, height, 1f)),
                new Vector3(px, bottom + height * 0.5f, pz)));
        }

        var postMultimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new CylinderMesh { TopRadius = 0.07f, BottomRadius = 0.085f, Height = 1f, RadialSegments = 6 },
            InstanceCount = posts.Count
        };
        for (var index = 0; index < posts.Count; index++)
            postMultimesh.SetInstanceTransform(index, posts[index]);
        root.AddChild(new MultiMeshInstance3D
        {
            Name = name + "Posts",
            Multimesh = postMultimesh,
            MaterialOverride = WetPostMaterial()
        });

        var body = TrackBody(new StaticBody3D { Name = name + "Contact", CollisionLayer = 1u, CollisionMask = 1u });
        body.SetMeta("footstepSurface", "wood");
        _world.AddChild(body);
        RegisterWaterSafetyDeck(body);
        body.AddChild(new CollisionShape3D
        {
            Name = name + "Pad",
            Position = center + new Vector3(0f, -0.012f, 0f),
            Shape = new BoxShape3D { Size = new Vector3(sizeX, 0.09f, sizeZ) }
        });
    }

    private void BuildRailing(string name, Vector3 center, float sizeX, float sizeZ, string[] sides, Material material)
    {
        var root = new Node3D { Name = name };
        _world!.AddChild(root);
        foreach (var side in sides)
        {
            var horizontal = side is "north" or "south";
            var length = horizontal ? sizeX : sizeZ;
            var offset = side switch
            {
                "north" => new Vector3(0f, 0f, -sizeZ * 0.5f + 0.05f),
                "south" => new Vector3(0f, 0f, sizeZ * 0.5f - 0.05f),
                "west" => new Vector3(-sizeX * 0.5f + 0.05f, 0f, 0f),
                _ => new Vector3(sizeX * 0.5f - 0.05f, 0f, 0f)
            };
            var along = horizontal ? Vector3.Right : Vector3.Back;
            for (var position = -length * 0.5f + 0.25f; position <= length * 0.5f - 0.25f; position += 1.35f)
                root.AddChild(new MeshInstance3D
                {
                    Name = $"{name}Post{side}{position:F1}",
                    Mesh = new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.055f, Height = 1.02f, RadialSegments = 5 },
                    Position = center + offset + along * position + new Vector3(0f, 0.51f, 0f),
                    MaterialOverride = material
                });
            root.AddChild(new MeshInstance3D
            {
                Name = $"{name}Top{side}",
                Mesh = new BoxMesh
                {
                    Size = horizontal
                        ? new Vector3(length, 0.06f, 0.09f)
                        : new Vector3(0.09f, 0.06f, length)
                },
                Position = center + offset + new Vector3(0f, 1f, 0f),
                MaterialOverride = material
            });
        }
    }

    private void BuildLegRailing(string name, Vector3[] nodes, float width, bool south, Material material)
    {
        var root = new Node3D { Name = name };
        _world!.AddChild(root);
        for (var leg = 0; leg + 1 < nodes.Length; leg++)
        {
            var a = nodes[leg];
            var b = nodes[leg + 1];
            var flat = new Vector2(b.X - a.X, b.Z - a.Z);
            var length = flat.Length();
            var direction = flat / length;
            var right = new Vector2(-direction.Y, direction.X);
            var side = south ? 1f : -1f;
            var yaw = Mathf.RadToDeg(MathF.Atan2(direction.X, direction.Y));
            // End each run on a post. The last handrail used to overhang
            // by more than a metre directly in the player's sightline.
            var spans = Math.Max(1, Mathf.CeilToInt((length - .36f) / 1.5f));
            for (var index = 0; index <= spans; index++)
            {
                var along = Mathf.Lerp(.18f, length - .18f, (float)index / spans);
                var t = along / length;
                var at = a + (b - a) * t;
                var px = at.X + right.X * side * (width * 0.5f - 0.08f);
                var pz = at.Z + right.Y * side * (width * 0.5f - 0.08f);
                root.AddChild(new MeshInstance3D
                {
                    Name = $"{name}Post{leg}{along:F1}",
                    Mesh = new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.055f, Height = 1.05f, RadialSegments = 5 },
                    Position = new Vector3(px, at.Y + 0.52f, pz),
                    MaterialOverride = material
                });
            }

            var midpoint = (a + b) * 0.5f;
            RuralPropGeometry.Block(root, $"{name}Top{leg}", new(.09f, .06f, length),
                midpoint + new Vector3(right.X * side * (width * .5f - .08f), 1.02f,
                    right.Y * side * (width * .5f - .08f)), material, .008f, new Vector3(0, yaw, 0));
        }
    }

    private MeshInstance3D WaterPost(string name, float x, float z, float aboveWater, Material timber, bool chipped = false)
    {
        var ground = TerrainHeight(x, z);
        var top = WaterLevel + aboveWater * (chipped ? 0.72f : 1f);
        var bottom = Mathf.Min(ground - 0.3f, WaterLevel - 0.8f);
        var height = top - bottom;
        var post = new MeshInstance3D
        {
            Name = name,
            Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.10f, Height = height, RadialSegments = 16 },
            Position = new Vector3(x, bottom + height * 0.5f, z),
            MaterialOverride = timber
        };
        post.SetInstanceShaderParameter("post_height", height);
        if (chipped)
        {
            post.RotationDegrees = new Vector3(-3f, 0f, 7f);
        }

        _world!.AddChild(post);
        return post;
    }

    /// <summary>Capture-only state switch; the running game always projects runtime facts.</summary>
    internal void ApplyCaptureFacts(bool reedOpened, bool encounterResolved)
    {
        _reedCurtainOpened = reedOpened;
        _reedCurtainProjectionInitialized = true;
        SnapReedCurtain(reedOpened);
        if (encounterResolved)
        {
            _encounterWasResolved = true;
            _departureElapsed = WakeEnd;
            _boardLifted = false;
            SetEncounterBoardRestPose();
            ProjectDeparture();
            UpdateEncounterPrompt(encounterResolved: true);
        }
    }
}
