using System;
using System.Collections.Generic;
using System.Linq;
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
    private const string BypassLabelTextId = "urman.fullgame:text/pw-label-water-bypass";
    private const string OldApproachLabelTextId = "urman.fullgame:text/pw-label-water-old-approach";
    private const string EncounterLabelTextId = "urman.fullgame:text/pw-label-water-encounter";
    private const string DampPrintLabelTextId = "urman.fullgame:text/pw-label-water-damp-print";
    private const string ReturnLabelTextId = "urman.fullgame:text/pw-label-water-return";
    private const string SummerWillowScenePath = "res://assets/photoworlds/W02/summer-willow-near-2k-v1.glb";
    private const string SummerWillowFarScenePath = "res://assets/photoworlds/W02/summer-willow-far-impostor-2k-v1.glb";

    internal static IEnumerable<string> DynamicResourcePaths()
    {
        yield return SummerWillowScenePath;
        yield return SummerWillowFarScenePath;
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
    private Vector3 _oldApproachWitness;
    private readonly List<StaticBody3D> _worldBodies = [];
    private readonly List<InteractionTarget> _targets = [];
    private InteractionTarget? _encounterTarget;
    private Node3D? _reedCurtainLeft;
    private Node3D? _reedCurtainRight;
    private StaticBody3D? _reedCurtainBody;
    private Node3D? _suAnasy;
    private MeshInstance3D? _looseBoard;
    private MeshInstance3D? _boardMark;
    private readonly List<MeshInstance3D> _encounterRings = [];
    private bool _boardLifted;
    private bool _encounterWasResolved;
    private bool _reedCurtainOpened;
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
        BuildFieldDressing();
        BuildWaterAnswer();
        BuildExitStand();
        TryBindRuntimeBridge();
        ApplyProjection();
    }

    public override void _Process(double delta)
    {
        TryBindRuntimeBridge();
        ProcessWaterResponseAudio();
        var dt = (float)delta;

        ProcessEncounterPresentation(delta);

        if (!_encounterCurrentRingsCalming)
        {
            _ringClock += dt;
            for (var index = 0; index < _encounterRings.Count; index++)
            {
                var ring = _encounterRings[index];
                if (!GodotObject.IsInstanceValid(ring)) continue;
                var cycle = Mathf.PosMod(_ringClock * 0.22f + index * 0.37f, 1f);
                var scale = Mathf.Lerp(0.5f, 2.6f, cycle);
                ring.Scale = new Vector3(scale, 1f, scale);
                if (ring.MaterialOverride is StandardMaterial3D material)
                    material.AlbedoColor = new Color(material.AlbedoColor, (1f - cycle) * 0.30f);
            }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        ProcessWaterSafety();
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
        ApplyReflectionDiscoveryProjection(visible, bridge.PhotoWorldFactObserved(ReflectionFactId));
        if (projection is not null) EnsureTargets(bridge);
        foreach (var target in _targets)
        {
            if (!GodotObject.IsInstanceValid(target)) continue;
            var alreadyCommitted = target.InteractionId switch
            {
                ReflectionInteractionId => bridge.PhotoWorldFactObserved(ReflectionFactId),
                BypassInteractionId => bridge.PhotoWorldFactObserved("water_reed_opened"),
                OldApproachInteractionId => bridge.PhotoWorldFactObserved("water_old_approach_seen"),
                DampPrintInteractionId => bridge.PhotoWorldFactObserved("water_damp_print"),
                _ => false
            };
            target.SetPresentationEnabled(visible && !alreadyCommitted
                && (!ReferenceEquals(target, _reflectionTarget) || !_reflectionComparisonActive));
        }
        foreach (var ring in _encounterRings)
            if (GodotObject.IsInstanceValid(ring)) ring.Visible = visible && projection?.EncounterResolved != true;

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
            PartReedCurtain(animated: true);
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
        return envelope * MathF.Max(0.18f, roll);
    }

    private static float EastEdgeHeight(float x, float z) => TerrainHeight(x, z) + EastEdgeLift(x, z);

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
            surface.SetColor(BankPigment(p));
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

        _bankGrass = (ShaderMaterial)Snowless("9f9e70", "grass").Duplicate();
        _bankGrass.SetShaderParameter("vertex_pigment", true);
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
            float shelter = 1.0 - smoothstep(2.4, 5.6,
                min(distance(p, vec2(5.8, 33.4)), distance(p, vec2(32.4, 84.9))));
            float detail = (1.0 - shelter) * (1.0 - smoothstep(0.055, 0.24, length(fwidth(p))));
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
            ALBEDO = mix(mix(deep_color, shelf_color, shelf), reflection, fresnel * 0.74);
            ALPHA = clamp(alpha_base + fresnel * alpha_fresnel - 0.15 * shallows - 0.05 * shelter, 0.0, 0.94);
            ROUGHNESS = mix(0.31, 0.21, detail);
            SPECULAR = mix(0.47, 0.19, shelter);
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

    private static Material DeckMaterial() => Snowless("8a6d47", "wood_cut");
    private static Material WetPostMaterial() => Snowless("5b4a36", "wood_cut");
    private static Material OldPlankMaterial() => Snowless("6d6552", "wood_cut");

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
        var chippedPost = WaterPost("ReflectionPostChipped", 6.18f, 33.0f, 0.72f, chipped: true);
        var midPost = WaterPost("ReflectionPostMid", 5.8f, 32.3f, 0.55f);
        var outerPost = WaterPost("ReflectionPostOuter", 5.42f, 31.6f, 0.66f);
        Vector3 PostTop(MeshInstance3D post) => post.Position
            + post.Basis.Y * (((CylinderMesh)post.Mesh).Height * 0.5f);
        var boardStart = PostTop(chippedPost);
        var boardEnd = PostTop(outerPost);
        var boardDirection = boardEnd - boardStart;
        var boardBasis = Basis.LookingAt(boardDirection.Normalized(), Vector3.Up);
        const float boardThickness = 0.065f;
        var board = new MeshInstance3D
        {
            Name = "ReflectionDiagonalBoard",
            Mesh = new BoxMesh { Size = new Vector3(0.22f, boardThickness, boardDirection.Length() + 0.16f) },
            Transform = new Transform3D(boardBasis,
                (boardStart + boardEnd) * 0.5f + boardBasis.Y * (boardThickness * 0.5f)),
            MaterialOverride = WetPostMaterial()
        };
        _world!.AddChild(board);

        // The reflection tableau: the same supports and the hidden old-approach
        // line read only under the water surface, aligned to the R03 view.
        var reflected = Snowless("8fa694", "wood_cut");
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
                    RadialSegments = 6
                },
                Transform = new Transform3D(Basis.Identity.Rotated(Vector3.Up, Mathf.Pi) * source.Basis,
                    (waterline + mirroredTop) * 0.5f),
                MaterialOverride = reflected,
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
            MaterialOverride = reflected,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // The hidden line: the old approach the winter eyes never saw. It runs
        // toward the ruined piles and stays below the surface entirely.
        for (var step = 0; step < 5; step++)
        {
            var x = 5.0f + 0.42f * step;
            var z = 33.2f + 0.78f * step;
            var top = WaterLevel - 0.08f - 0.04f * step;
            var length = 0.62f + 0.05f * step;
            var hiddenPile = new MeshInstance3D
            {
                Name = $"HiddenApproachPile{step + 1}",
                Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.10f, Height = length, RadialSegments = 6 },
                Position = new Vector3(x, top - length * 0.5f, z),
                RotationDegrees = new Vector3(0f, step * 14f, -4f + step * 2f),
                MaterialOverride = reflected,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _world.AddChild(hiddenPile);
            _reflectionClueMeshes.Add(hiddenPile);
        }

        var approachReflection = new MeshInstance3D
        {
            Name = "HiddenApproachWalkway",
            Mesh = new BoxMesh { Size = new Vector3(0.36f, 0.06f, 2.9f) },
            Position = new Vector3(5.8f, WaterLevel - 0.16f, 35.1f),
            RotationDegrees = new Vector3(0f, 28f, -3f),
            MaterialOverride = reflected,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _world.AddChild(approachReflection);
        _reflectionClueMeshes.Add(approachReflection);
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
        _reflectionClueMaterial = reflected;
        _reflectionDiscoveredClueMaterial = Snowless("b9c7a7", "wood_cut");
        BuildReflectionComparisonGuide();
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
        var bladeMesh = new CylinderMesh { TopRadius = 0.016f, BottomRadius = 0.045f, Height = 1f, RadialSegments = 5 };
        var leafMesh = CreateMarshLeafMesh();
        var reedMaterial = Snowless("6f8f4f", "grass_tuft");
        var reedLeafMaterial = Snowless("7b8c50", "grass_tuft");
        var strawMaterial = Snowless("93894f", "grass_tuft");
        var random = new Random(20261016);
        for (var blade = 0; blade < 16; blade++)
        {
            var side = blade < 8 ? _reedCurtainLeft : _reedCurtainRight;
            var sideCenter = blade < 8 ? -0.88f : 0.88f;
            var localIndex = blade % 8;
            var height = 1.65f + (float)random.NextDouble() * 0.72f;
            var stalk = new Node3D
            {
                Name = $"CurtainStalk{blade + 1:00}",
                Position = new Vector3(sideCenter + (float)random.NextDouble() * 0.74f - 0.37f, 0f,
                    (float)random.NextDouble() * 0.66f - 0.33f),
                RotationDegrees = new Vector3((float)random.NextDouble() * 6f - 3f,
                    (float)random.NextDouble() * 360f,
                    (float)random.NextDouble() * 8f - 4f)
            };
            side.AddChild(stalk);
            stalk.AddChild(new MeshInstance3D
            {
                Name = "TaperedReedStalk",
                Mesh = bladeMesh,
                Position = Vector3.Up * (height * 0.5f),
                Scale = new Vector3(0.9f, height, 0.9f),
                MaterialOverride = blade % 5 == 0 ? strawMaterial : reedMaterial
            });

            var leafCount = 2 + random.Next(3);
            for (var leaf = 0; leaf < leafCount; leaf++)
            {
                var leafLength = 0.38f + (float)random.NextDouble() * 0.40f;
                var baseHeight = height * (0.18f + leaf * 0.16f);
                var lean = 28f + (float)random.NextDouble() * 28f;
                stalk.AddChild(new MeshInstance3D
                {
                    Name = $"ReedLeaf{localIndex + 1}_{leaf + 1}",
                    Mesh = leafMesh,
                    Position = Vector3.Up * baseHeight,
                    RotationDegrees = new Vector3(lean, (float)random.NextDouble() * 360f,
                        (float)random.NextDouble() * 24f - 12f),
                    Scale = new Vector3(0.85f + (float)random.NextDouble() * 0.3f, leafLength, 1f),
                    MaterialOverride = leaf == 0 && blade % 4 == 0 ? strawMaterial : reedLeafMaterial
                });
            }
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
        tween.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tween.TweenProperty(left, "position", leftGoal, 1.4f);
        tween.Parallel().TweenProperty(left, "rotation_degrees", new Vector3(0f, -14f, -6f), 1.4f);
        tween.Parallel().TweenProperty(right, "position", rightGoal, 1.4f);
        tween.Parallel().TweenProperty(right, "rotation_degrees", new Vector3(0f, 14f, 6f), 1.4f);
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
        for (var pile = 0; pile < 7; pile++)
        {
            var x = 34.6f - 0.62f * pile;
            var z = 63.5f + 0.85f * pile;
            var above = 0.28f + (float)random.NextDouble() * 0.34f;
            piles.AddChild(new MeshInstance3D
            {
                Name = $"OldApproachPile{pile + 1}",
                Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.155f, Height = 1f, RadialSegments = 6 },
                MaterialOverride = WetPostMaterial(),
                Position = new Vector3(x, 0f, z)
            });
            var pillar = (MeshInstance3D)piles.GetChild(pile);
            var ground = TerrainHeight(x, z);
            var top = WaterLevel + above;
            var bottom = ground - 0.25f;
            var height = top - bottom;
            pillar.Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.155f, Height = height };
            pillar.Position = new Vector3(x, bottom + height * 0.5f, z);
            pillar.RotationDegrees = new Vector3(4f * ((pile % 3) - 1), 20f * pile, 5f + 4f * ((pile % 4) - 1.5f));
            if (pile == 0) _oldApproachWitness = ToLocal(pillar.ToGlobal(Vector3.Up * (height * .5f)));
        }

        for (var plank = 0; plank < 4; plank++)
            piles.AddChild(new MeshInstance3D
            {
                Name = $"OldApproachPlank{plank + 1}",
                Mesh = new BoxMesh { Size = new Vector3(0.17f, 0.05f, 1.5f) },
                Position = new Vector3(33.2f - plank * 0.55f, WaterLevel + 0.10f + plank * 0.04f,
                    64.1f + 0.35f * plank),
                RotationDegrees = new Vector3(56f + plank * 6f, 24f - plank * 9f, 14f),
                MaterialOverride = OldPlankMaterial()
            });
    }

    private bool IsCurrentRiverObjective(object? identity) => identity is not null
        && _bridge is { } bridge && GodotObject.IsInstanceValid(bridge)
        && bridge.CurrentW02WaterProjection() is { ActiveSceneId: RiverSceneId } route
        && ReferenceEquals(route.SessionIdentity, identity) && ReferenceEquals(bridge.SessionIdentity, identity);

    internal bool TryGetOldApproachObjectiveTarget(object? identity, Vector3 playerPosition, Vector3 witnessPosition,
        out Vector3 point, out string label, out bool inspectionTarget)
    {
        point = default;
        label = string.Empty;
        inspectionTarget = false;
        if (!IsCurrentRiverObjective(identity)) return false;

        var feet = ToLocal(playerPosition);
        var position = new Vector2(feet.X, feet.Z);
        // The old piles are over water. Stop within ray reach on the dry shelf.
        var stance = new Vector2(36.85f, 63.55f);
        const float stanceRadius = .30f;
        if (position.DistanceSquaredTo(stance) <= stanceRadius * stanceRadius)
        {
            point = witnessPosition;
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

    internal bool TryGetFarPierObjectiveTarget(object? identity, Vector3 playerPosition, bool approachingBoard,
        out Vector3 point, out string label)
    {
        point = default;
        label = string.Empty;
        if (!IsCurrentRiverObjective(identity)) return false;

        var feet = ToLocal(playerPosition);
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
                return false; // The existing board target is reachable from this deck.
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

        var board = new MeshInstance3D
        {
            Name = "FarPierLooseBoard",
            Mesh = new BoxMesh { Size = new Vector3(0.24f, 0.045f, 1.15f) },
            Position = new Vector3(33.4f, 1.42f, 83.9f),
            RotationDegrees = new Vector3(0f, -128f, 0f),
            MaterialOverride = DeckMaterial()
        };
        _world!.AddChild(board);
        _looseBoard = board;
        // The loose plank rests on two real bearers, visible when it is lifted.
        foreach (var end in new[] { -.43f, .43f })
            _world.AddChild(new MeshInstance3D
            {
                Name = end < 0f ? "FarPierBoardSupportNear" : "FarPierBoardSupportFar",
                Mesh = new BoxMesh { Size = new Vector3(.36f, .06f, .12f) },
                Position = board.Position + board.Basis * new Vector3(0f, -.0525f, end),
                RotationDegrees = board.RotationDegrees,
                MaterialOverride = WetPostMaterial()
            });
        var mark = new MeshInstance3D
        {
            Name = "FarPierBoardMark",
            Mesh = new BoxMesh { Size = new Vector3(0.13f, 0.012f, 0.34f) },
            Position = new Vector3(33.4f, 1.392f, 83.9f),
            RotationDegrees = new Vector3(0f, -128f, 0f),
            MaterialOverride = Snowless("3c4a40", "wood_carved"),
            Visible = false
        };
        _world.AddChild(mark);
        _boardMark = mark;
    }

    private void BuildSummerBank()
    {
        // The meadow rest: a plain log bench looking back at the piers.
        var bench = new Node3D
        {
            Name = "SummerBankBench",
            Position = new Vector3(66.5f, TerrainHeight(66.5f, 103f), 103f)
        };
        bench.RotationDegrees = new Vector3(0f, -140f, 0f);
        _world!.AddChild(bench);
        foreach (var x in new[] { -0.55f, 0.55f })
            bench.AddChild(new MeshInstance3D
            {
                Name = $"BenchLeg{x}",
                Mesh = new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.07f, Height = 0.42f, RadialSegments = 6 },
                Position = new Vector3(x, 0.21f, 0f),
                MaterialOverride = WetPostMaterial()
            });
        bench.AddChild(new MeshInstance3D
        {
            Name = "BenchSeat",
            Mesh = new BoxMesh { Size = new Vector3(1.5f, 0.08f, 0.34f) },
            Position = new Vector3(0f, 0.45f, 0f),
            MaterialOverride = DeckMaterial()
        });

        // The opening between the trees: two willow groups flanking R08.
        var willowScene = ResourceLoader.Load<PackedScene>(SummerWillowScenePath)
            ?? throw new InvalidOperationException($"W02 is missing its summer willow: {SummerWillowScenePath}");
        for (var side = -1; side <= 1; side += 2)
        {
            var x = 78f + side * 3.6f;
            var group = new Node3D
            {
                Name = $"OpeningWillows{side}",
                Position = new Vector3(x, TerrainHeight(x, 114f), 114f)
            };
            _world.AddChild(group);
            var willow = willowScene.Instantiate<Node3D>();
            willow.Name = "SummerWillowNear";
            group.AddChild(willow);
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
        var bladeMesh = BuildGrassFan(.035f, .29f);
        var fresh = Snowless("6f8f4f", "grass_tuft");
        var deep = Snowless("55743f", "grass_tuft");
        var straw = Snowless("93894f", "grass_tuft");
        var random = new Random(20261018);
        var placements = new List<(Transform3D Transform, int Variant)>();
        for (var leg = 0; leg + 1 < MainRoute.Length; leg++)
        {
            var a = RouteNodes[MainRoute[leg]];
            var b = RouteNodes[MainRoute[leg + 1]];
            var length = new Vector2(b.X - a.X, b.Z - a.Z).Length();
            var direction = new Vector2(b.X - a.X, b.Z - a.Z) / length;
            var right = new Vector2(-direction.Y, direction.X);
            for (var along = 0f; along < length; along += 1.05f)
            {
                var t = along / length;
                var baseX = Mathf.Lerp(a.X, b.X, t);
                var baseZ = Mathf.Lerp(a.Z, b.Z, t);
                var clumpCount = 2 + random.Next(2);
                for (var clump = 0; clump < clumpCount; clump++)
                {
                    var reach = 3.3f + (float)random.NextDouble() * 3.1f;
                    var drift = (float)random.NextDouble() * 1.2f - 0.6f;
                    var x = baseX + right.X * reach + direction.X * drift;
                    var z = baseZ + right.Y * reach + direction.Y * drift;
                    if (ReedBlocked(x, z)) continue;
                    var ground = TerrainHeight(x, z);
                    if (ground < WaterLevel - 0.45f) continue;
                    var height = 1.25f + (float)random.NextDouble() * 1.05f;
                    var basis = Basis.Identity
                        .Rotated(Vector3.Up, (float)random.NextDouble() * Mathf.Tau)
                        .Rotated(new Vector3(1f, 0f, 0.3f).Normalized(),
                            ((float)random.NextDouble() * 8f - 4f) * Mathf.Pi / 180f);
                    placements.Add((new Transform3D(basis.Scaled(new Vector3(0.9f, height, 0.9f)),
                        new Vector3(x, ground + height * 0.42f, z)), clump % 3));
                }
            }
        }

        // The quiet bay keeps its own dense fringe.
        for (var index = 0; index < 90; index++)
        {
            var angle = (float)random.NextDouble() * Mathf.Tau;
            var radius = 4f + (float)random.NextDouble() * 6.5f;
            var x = -16f + MathF.Cos(angle) * radius;
            var z = 25f + MathF.Sin(angle) * radius;
            if (ReedBlocked(x, z)) continue;
            var ground = TerrainHeight(x, z);
            if (ground < WaterLevel - 0.5f) continue;
            var height = 1.35f + (float)random.NextDouble() * 0.9f;
            var basis = Basis.Identity.Rotated(Vector3.Up, (float)random.NextDouble() * Mathf.Tau);
            placements.Add((new Transform3D(basis.Scaled(new Vector3(0.9f, height, 0.9f)),
                new Vector3(x, ground + height * 0.42f, z)), index % 3));
        }

        foreach (var group in placements.GroupBy(entry => entry.Variant))
        {
            var mesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = bladeMesh,
                InstanceCount = group.Count()
            };
            var index = 0;
            foreach (var entry in group) mesh.SetInstanceTransform(index++, entry.Transform);
            _world!.AddChild(new MultiMeshInstance3D
            {
                Name = $"BankRushes{group.Key}",
                Multimesh = mesh,
                MaterialOverride = group.Key == 0 ? fresh : group.Key == 1 ? deep : straw
            });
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

    private void AddReedClump(string name, Vector3 baseAt, float height, int blades, int seed)
    {
        var random = new Random(seed);
        var clump = new Node3D { Name = name };
        var ground = TerrainHeight(baseAt.X, baseAt.Z);
        clump.Position = new Vector3(baseAt.X, ground, baseAt.Z);
        _world!.AddChild(clump);
        var bladeMesh = new CylinderMesh { TopRadius = 0.018f, BottomRadius = 0.05f, Height = 1f, RadialSegments = 5 };
        for (var blade = 0; blade < blades; blade++)
            clump.AddChild(new MeshInstance3D
            {
                Name = $"Blade{blade + 1}",
                Mesh = bladeMesh,
                Position = new Vector3((float)random.NextDouble() * 0.5f - 0.25f, height * 0.42f,
                    (float)random.NextDouble() * 0.5f - 0.25f),
                RotationDegrees = new Vector3((float)random.NextDouble() * 8f - 4f,
                    (float)random.NextDouble() * 360f, (float)random.NextDouble() * 9f - 4.5f),
                Scale = new Vector3(0.9f, height * (0.85f + (float)random.NextDouble() * 0.3f), 0.9f),
                MaterialOverride = Snowless(
                    blade % 3 == 0 ? "93894f" : "55743f", "grass_tuft")
            });
    }

    private void BuildFieldDressing()
    {
        var random = new Random(20261019);
        var tuftMesh = BuildGrassFan(.023f, .14f);
        var tuftPlacements = new List<Transform3D>();
        var flowerPlacements = new List<Transform3D>();
        for (var leg = MainRoute.Length - 3; leg + 1 < MainRoute.Length; leg++)
        {
            var a = RouteNodes[MainRoute[leg]];
            var b = RouteNodes[MainRoute[leg + 1]];
            for (var sample = 0; sample < 130; sample++)
            {
                var t = (float)random.NextDouble();
                var x = Mathf.Lerp(a.X, b.X, t) + ((float)random.NextDouble() * 30f - 6f);
                var z = Mathf.Lerp(a.Z, b.Z, t) + ((float)random.NextDouble() * 24f - 12f);
                var ground = TerrainHeight(x, z);
                if (ground < WaterLevel + 0.3f) continue;
                var height = 0.18f + (float)random.NextDouble() * 0.3f;
                tuftPlacements.Add(new Transform3D(
                    Basis.Identity.Rotated(Vector3.Up, (float)random.NextDouble() * Mathf.Tau)
                        .Scaled(new Vector3(0.8f, height, 0.8f)),
                    new Vector3(x, ground + height * 0.4f, z)));
                if (random.Next(7) == 0)
                    flowerPlacements.Add(new Transform3D(
                        Basis.Identity.Scaled(new Vector3(0.05f, 0.05f, 0.05f)),
                        new Vector3(x + 0.2f, ground + 0.28f, z + 0.15f)));
            }
        }

        var tuftMultimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = tuftMesh,
            InstanceCount = tuftPlacements.Count
        };
        for (var index = 0; index < tuftPlacements.Count; index++)
            tuftMultimesh.SetInstanceTransform(index, tuftPlacements[index]);
        _world!.AddChild(new MultiMeshInstance3D
        {
            Name = "SummerMeadowGrass",
            Multimesh = tuftMultimesh,
            MaterialOverride = Snowless("748b4c", "grass_tuft")
        });
        var flowerMultimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 5, Rings = 3 },
            InstanceCount = flowerPlacements.Count
        };
        for (var index = 0; index < flowerPlacements.Count; index++)
            flowerMultimesh.SetInstanceTransform(index, flowerPlacements[index]);
        _world.AddChild(new MultiMeshInstance3D
        {
            Name = "SummerMeadowFlowers",
            Multimesh = flowerMultimesh,
            MaterialOverride = Snowless("d8d3a8", "grass_tuft")
        });

        // The far shore uses the paid willow's four-triangle cutout, sharing
        // its imported mesh/material rather than rebuilding or recolouring it.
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
        // The atlas has 1% transparent headroom above the source's visible top.
        var visibleSourceHeight = farBounds.Size.Y / 1.01f;
        var willowPlacements = new List<Transform3D>();
        var farRandom = new Random(20261118);
        var farShoreStands = new[]
        {
            new Vector2(-53f, -8f), new Vector2(-58f, 18f), new Vector2(-50f, 43f),
            new Vector2(-60f, 68f), new Vector2(-52f, 94f), new Vector2(-59f, 119f),
            new Vector2(-50f, 143f)
        };
        for (var tree = 0; tree < 70; tree++)
        {
            var center = farShoreStands[tree / 10];
            var angle = (float)farRandom.NextDouble() * Mathf.Tau;
            var radius = 1.4f + (float)farRandom.NextDouble() * 6.8f;
            var x = center.X + MathF.Cos(angle) * radius;
            var z = center.Y + MathF.Sin(angle) * radius * 1.55f;
            var ground = TerrainHeight(x, z);
            if (ground < WaterLevel + 0.4f) continue;
            var height = 2.1f + (float)farRandom.NextDouble() * 6.7f;
            var yaw = (float)farRandom.NextDouble() * Mathf.Tau;
            // Low spreading crowns overlap along the bank, with taller trees behind.
            var width = height * (0.92f + (float)farRandom.NextDouble() * 0.52f);
            var horizontal = width / (farBounds.Size.X * Mathf.Max(Mathf.Abs(Mathf.Cos(yaw)), Mathf.Abs(Mathf.Sin(yaw))));
            willowPlacements.Add(new Transform3D(
                Basis.Identity.Rotated(Vector3.Up, yaw).Scaled(new Vector3(horizontal, height * 1.06f / visibleSourceHeight, horizontal)),
                new Vector3(x, ground, z)));
        }

        var landStands = new[]
        {
            new Vector2(49f, -12f), new Vector2(78f, 0f),
            new Vector2(53f, 24f), new Vector2(81f, 39f)
        };
        for (var tree = 0; tree < 26; tree++)
        {
            var standIndex = tree < 7 ? 0 : tree < 14 ? 1 : tree < 20 ? 2 : 3;
            var center = landStands[standIndex];
            var angle = (float)farRandom.NextDouble() * Mathf.Tau;
            var radius = 1f + (float)farRandom.NextDouble() * 5f;
            var x = center.X + MathF.Cos(angle) * radius;
            var z = center.Y + MathF.Sin(angle) * radius * 1.25f;
            var ground = TerrainHeight(x, z);
            var height = 3.2f + (float)farRandom.NextDouble() * 3.8f;
            var yaw = (float)farRandom.NextDouble() * Mathf.Tau;
            var width = 1.8f + (float)farRandom.NextDouble() * 1.1f;
            var horizontal = width / (farBounds.Size.X * Mathf.Max(Mathf.Abs(Mathf.Cos(yaw)), Mathf.Abs(Mathf.Sin(yaw))));
            willowPlacements.Add(new Transform3D(
                Basis.Identity.Rotated(Vector3.Up, yaw).Scaled(new Vector3(horizontal, height * 1.06f / visibleSourceHeight, horizontal)),
                new Vector3(x, ground, z)));
        }

        var eastEdgeStands = new[]
        {
            new Vector2(120f, 136f), new Vector2(150f, 139f),
            new Vector2(208f, 230f), new Vector2(252f, 270f)
        };
        for (var tree = 0; tree < 24; tree++)
        {
            var center = eastEdgeStands[tree / 6];
            var angle = (float)farRandom.NextDouble() * Mathf.Tau;
            var radius = 1.2f + (float)farRandom.NextDouble() * 5.2f;
            var x = center.X + MathF.Cos(angle) * radius;
            var z = center.Y + MathF.Sin(angle) * radius * 1.55f;
            var ground = EastEdgeHeight(x, z);
            var height = 3.8f + (float)farRandom.NextDouble() * 4.8f;
            var yaw = (float)farRandom.NextDouble() * Mathf.Tau;
            var width = 2f + (float)farRandom.NextDouble() * 1.3f;
            var horizontal = width / (farBounds.Size.X * Mathf.Max(Mathf.Abs(Mathf.Cos(yaw)), Mathf.Abs(Mathf.Sin(yaw))));
            willowPlacements.Add(new Transform3D(
                Basis.Identity.Rotated(Vector3.Up, yaw).Scaled(new Vector3(horizontal, height * 1.06f / visibleSourceHeight, horizontal)),
                new Vector3(x, ground, z)));
        }

        var willowMultimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = farMesh,
            InstanceCount = willowPlacements.Count
        };
        for (var index = 0; index < willowPlacements.Count; index++)
            willowMultimesh.SetInstanceTransform(index, willowPlacements[index]);
        _world!.AddChild(new MultiMeshInstance3D
        {
            Name = "HorizonWillows",
            Multimesh = willowMultimesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        GD.Print($"w02-horizon-willows: instances={willowPlacements.Count} triangles={willowPlacements.Count * 4} "
            + "maxInstances=120 maxTriangles=480 batches=1 surfaces=1 shadows=off");
        BuildFarBankBackdrop();
        BuildEastEdgeContinuation();
    }

    private void BuildFarBankBackdrop()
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

        Vector3 Point(float x, float z) => new(x, TerrainHeight(x, z) + Lift(x, z), z);

        Vector3 Normal(float x, float z)
        {
            const float e = 0.8f;
            var dx = (Point(x + e, z).Y - Point(x - e, z).Y) / (2f * e);
            var dz = (Point(x, z + e).Y - Point(x, z - e).Y) / (2f * e);
            return new Vector3(-dx, 1f, -dz).Normalized();
        }

        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        var xs = new[] { -72f, -78f, -84f, -90f, -96f, -104f, -114f, -128f, -148f };
        const float startZ = -48f;
        const float endZ = 168f;
        const float stepZ = 3.6f;
        var rows = Mathf.CeilToInt((endZ - startZ) / stepZ) + 1;

        void AddVertex(Vector3 point, Vector3 normal)
        {
            surface.SetNormal(normal);
            surface.SetColor(BankPigment(point));
            surface.SetUV(new Vector2(point.X, point.Z) * 0.06f);
            surface.AddVertex(point);
        }

        void Emit(Vector3 a, Vector3 b, Vector3 c)
        {
            AddVertex(a, Normal(a.X, a.Z));
            AddVertex(b, Normal(b.X, b.Z));
            AddVertex(c, Normal(c.X, c.Z));
        }

        for (var row = 0; row + 1 < rows; row++)
        for (var column = 0; column + 1 < xs.Length; column++)
        {
            var z0 = startZ + row * stepZ;
            var z1 = Mathf.Min(endZ, z0 + stepZ);
            var a = Point(xs[column], z0);
            var b = Point(xs[column], z1);
            var c = Point(xs[column + 1], z0);
            var d = Point(xs[column + 1], z1);
            // This strip runs west, opposite to the terrain grid.
            Emit(a, b, d);
            Emit(a, d, c);
        }

        _world!.AddChild(new MeshInstance3D
        {
            Name = "SummerFloodplainFarRoll",
            Mesh = surface.Commit(),
            MaterialOverride = _bankGrass,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        GD.Print($"w02-far-bank-roll: columns={xs.Length} rows={rows} triangles={(xs.Length - 1) * (rows - 1) * 2} collisions=0");
    }

    private void BuildEastEdgeContinuation()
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

        const float endZ = 300.5f;
        var rows = Mathf.CeilToInt((endZ - TerrainMinZ) / RenderStep) + 1;
        Vector3 Point(float x, int row)
        {
            var z = TerrainMinZ + row * RenderStep;
            return new Vector3(x, EastEdgeHeight(x, z), z);
        }

        Vector3 Normal(float x, float z)
        {
            const float e = 0.8f;
            var dx = (EastEdgeHeight(x + e, z) - EastEdgeHeight(x - e, z)) / (2f * e);
            var dz = (EastEdgeHeight(x, z + e) - EastEdgeHeight(x, z - e)) / (2f * e);
            return new Vector3(-dx, 1f, -dz).Normalized();
        }

        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        void AddVertex(Vector3 point, Vector3 normal)
        {
            surface.SetNormal(normal);
            surface.SetColor(BankPigment(point));
            surface.SetUV(new Vector2(point.X, point.Z) * 0.06f);
            surface.AddVertex(point);
        }

        void Emit(Vector3 a, Vector3 b, Vector3 c)
        {
            AddVertex(a, Normal(a.X, a.Z));
            AddVertex(b, Normal(b.X, b.Z));
            AddVertex(c, Normal(c.X, c.Z));
        }

        for (var column = 0; column + 1 < xs.Count; column++)
        for (var row = 0; row + 1 < rows; row++)
        {
            var a = Point(xs[column], row);
            var b = Point(xs[column], row + 1);
            var c = Point(xs[column + 1], row);
            var d = Point(xs[column + 1], row + 1);
            Emit(a, d, b);
            Emit(a, c, d);
        }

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

    private void BuildWaterAnswer()
    {
        var presence = new Node3D { Name = "SuAnasyPresence", Position = new Vector3(31.2f, -1.35f, 85.6f) };
        _world!.AddChild(presence);
        _suAnasy = presence;

        var skin = Snowless("b9cfc4", "cloth");
        var hairMaterial = Snowless("3f5f58", "cloth");
        presence.AddChild(new MeshInstance3D
        {
            Name = "Silhouette",
            Mesh = new CylinderMesh { TopRadius = 0.13f, BottomRadius = 0.26f, Height = 1.05f, RadialSegments = 10 },
            Position = new Vector3(0f, 0.55f, 0f),
            MaterialOverride = skin
        });
        presence.AddChild(new MeshInstance3D
        {
            Name = "Head",
            Mesh = new SphereMesh { Radius = 0.125f, Height = 0.25f, RadialSegments = 10, Rings = 6 },
            Position = new Vector3(0f, 1.19f, 0f),
            MaterialOverride = skin
        });
        var random = new Random(20261020);
        for (var strand = 0; strand < 9; strand++)
        {
            var angle = strand / 9f * Mathf.Tau;
            presence.AddChild(new MeshInstance3D
            {
                Name = $"HairStrand{strand + 1}",
                Mesh = new PlaneMesh { Size = new Vector2(0.17f, 1.15f) },
                Position = new Vector3(MathF.Cos(angle) * 0.1f, 0.74f, MathF.Sin(angle) * 0.1f),
                RotationDegrees = new Vector3(0f, -angle * 180f / Mathf.Pi, 8f - (float)random.NextDouble() * 16f),
                MaterialOverride = hairMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        for (var layer = 0; layer < 3; layer++)
            presence.AddChild(new MeshInstance3D
            {
                Name = $"StreamingLayer{layer + 1}",
                Mesh = new PlaneMesh { Size = new Vector2(1.25f, 0.55f) },
                Position = new Vector3(0f, 0.18f - layer * 0.07f, 0f),
                RotationDegrees = new Vector3(-70f - layer * 5f, layer * 55f, 0f),
                MaterialOverride = hairMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });

        // The first movement is part of the current: pale rings crossing the
        // far pier until the answer arrives.
        var ringRandom = new Random(20261021);
        for (var ring = 0; ring < 3; ring++)
        {
            var ringMaterial = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.82f, 0.9f, 0.86f, 0.3f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };
            var mesh = new MeshInstance3D
            {
                Name = $"CurrentRing{ring + 1}",
                Mesh = new TorusMesh { InnerRadius = 0.34f, OuterRadius = 0.42f, Rings = 24, RingSegments = 4 },
                Position = new Vector3(33f + (float)ringRandom.NextDouble() * 2f - 1f, WaterLevel + 0.02f,
                    84.5f + (float)ringRandom.NextDouble() * 2f - 1f),
                Scale = new Vector3(1f, 0.35f, 1f),
                MaterialOverride = ringMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _world.AddChild(mesh);
            _encounterRings.Add(mesh);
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
            EnsureTarget("WaterBypassTarget", BypassInteractionId,
                bridge.ResolveText(BypassLabelTextId), new Vector3(25f, 2.2f, 42f), 0.7f);
            EnsureTarget("WaterOldApproachTarget", OldApproachInteractionId,
                bridge.ResolveText(OldApproachLabelTextId), _oldApproachWitness, .90f);
            if (_looseBoard is { } board && GodotObject.IsInstanceValid(board))
            {
                // Attach once at its final owner: reparenting an already-ready
                // target drops its bridge subscription without running _Ready again.
                _encounterTarget = EnsureTarget("WaterEncounterTarget", EncounterInteractionId,
                    "Осмотреть край дощечки", new Vector3(0f, 0.2f, 0f), 0.55f, parent: board);
            }
            EnsureTarget("WaterDampPrintTarget", DampPrintInteractionId,
                bridge.ResolveText(DampPrintLabelTextId),
                new Vector3(79.3f, TerrainHeight(79.3f, 117.4f) + 1.15f, 117.4f), 0.55f);
            EnsureTarget("WaterReturnTarget", ReturnInteractionId,
                bridge.ResolveText(ReturnLabelTextId),
                new Vector3(78f, TerrainHeight(78f, 118.6f) + 1.5f, 118.6f), 0.8f);
        }

        if (_encounterTarget is { } encounter)
        {
            encounter.PresentationBeforeDispatch = BeginEncounterAction;
        }

        UpdateEncounterPrompt(_encounterWasResolved);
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
            ? _bridge?.ResolveText(EncounterLabelTextId) ?? "Положить дощечку на место и заметить ответ"
            : "Осмотреть край дощечки";
    }

    private void BuildExitStand()
    {
        var ground = TerrainHeight(79.3f, 117.4f);
        var stand = new Node3D { Name = "ExitPrintStand", Position = new Vector3(79.3f, ground, 117.4f) };
        stand.RotationDegrees = new Vector3(0f, -155f, 0f);
        _world!.AddChild(stand);
        stand.AddChild(new MeshInstance3D
        {
            Name = "StandCrate",
            Mesh = new BoxMesh { Size = new Vector3(0.5f, 0.62f, 0.42f) },
            Position = new Vector3(0f, 0.31f, 0f),
            MaterialOverride = WetPostMaterial()
        });
        stand.AddChild(new MeshInstance3D
        {
            Name = "StandTop",
            Mesh = new BoxMesh { Size = new Vector3(0.58f, 0.05f, 0.5f) },
            Position = new Vector3(0f, 0.645f, 0f),
            MaterialOverride = DeckMaterial()
        });
        stand.AddChild(new MeshInstance3D
        {
            Name = "ExitPrint",
            Mesh = new QuadMesh { Size = new Vector2(0.21f, 0.26f) },
            Position = new Vector3(0f, 0.675f, 0f),
            RotationDegrees = new Vector3(-90f, 0f, 4f),
            MaterialOverride = Snowless("d6ccb3", "paper")
        });
        stand.AddChild(new MeshInstance3D
        {
            Name = "ExitPrintDampCorner",
            Mesh = new QuadMesh { Size = new Vector2(0.06f, 0.07f) },
            Position = new Vector3(0.065f, 0.677f, 0.09f),
            RotationDegrees = new Vector3(-90f, 0f, 4f),
            MaterialOverride = Snowless("9c9382", "paper")
        });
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
                    a + (b - a) * t + new Vector3(0f, 0.02f, 0f)));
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
                MaterialOverride = deckMaterial
            });
        }

        var plankMultimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new BoxMesh { Size = new Vector3(width, 0.035f, 0.19f) },
            InstanceCount = planks.Count
        };
        for (var index = 0; index < planks.Count; index++)
            plankMultimesh.SetInstanceTransform(index, planks[index]);
        root.AddChild(new MultiMeshInstance3D
        {
            Name = name + "Planks",
            Multimesh = plankMultimesh,
            MaterialOverride = deckMaterial
        });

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
            planks.Add(new Transform3D(Basis.Identity, center + new Vector3(0f, 0.02f, z)));
        var plankMultimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new BoxMesh { Size = new Vector3(sizeX, 0.035f, 0.19f) },
            InstanceCount = planks.Count
        };
        for (var index = 0; index < planks.Count; index++)
            plankMultimesh.SetInstanceTransform(index, planks[index]);
        root.AddChild(new MultiMeshInstance3D
        {
            Name = name + "Planks",
            Multimesh = plankMultimesh,
            MaterialOverride = deckMaterial
        });
        root.AddChild(new MeshInstance3D
        {
            Name = name + "Stringer",
            Mesh = new BoxMesh { Size = new Vector3(sizeX, 0.055f, sizeZ) },
            Position = center + new Vector3(0f, -0.035f, 0f),
            MaterialOverride = deckMaterial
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
            for (var along = 0.3f; along < length - 0.2f; along += 1.5f)
            {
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
            root.AddChild(new MeshInstance3D
            {
                Name = $"{name}Top{leg}",
                Mesh = new BoxMesh { Size = new Vector3(0.09f, 0.06f, length) },
                Position = midpoint + new Vector3(right.X * side * (width * 0.5f - 0.08f), 1.02f,
                    right.Y * side * (width * 0.5f - 0.08f)),
                RotationDegrees = new Vector3(0f, yaw, 0f),
                MaterialOverride = material
            });
        }
    }

    private MeshInstance3D WaterPost(string name, float x, float z, float aboveWater, bool chipped = false)
    {
        var ground = TerrainHeight(x, z);
        var top = WaterLevel + aboveWater * (chipped ? 0.72f : 1f);
        var bottom = Mathf.Min(ground - 0.3f, WaterLevel - 0.8f);
        var height = top - bottom;
        var post = new MeshInstance3D
        {
            Name = name,
            Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.10f, Height = height, RadialSegments = 6 },
            Position = new Vector3(x, bottom + height * 0.5f, z),
            MaterialOverride = WetPostMaterial()
        };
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
            _encounterPresencePassProgress = 1f;
            _boardLifted = false;
            SetEncounterBoardRestPose();
            SetEncounterPresenceHeight(0.15f);
            UpdateEncounterPrompt(encounterResolved: true);
        }
    }
}
