using System.Globalization;
using Godot;

namespace Urman.Godot;

/// <summary>
/// Reconstruct a soft, lower-resolution world with a bounded GPU budget. The viewport and its canvas stay
/// at native size for subtitles, controls, the journal and camera overlays.
/// </summary>
public static class GraphicsQuality
{
    public static string Preset { get; private set; } = "medium";
    /// <summary>Interior lamps whose shadows follow the active preset.</summary>
    public const string SoftShadowLampGroup = "urman_soft_shadow_lamp";
    public static bool Low => Preset == "low";

    // VIS-029 readback of the raster/LOD/shadow budget the last Apply() published.
    // These are copies of values Apply already computes: no new writer, no preset
    // number changed, nothing here can alter a frame. The defaults mirror the
    // "medium" tuple so a snapshot taken before any Apply still describes the
    // declared startup contract instead of zeros. A before/after pair on the station
    // must show the same string on both sides, otherwise the two runs measured
    // different budgets and the comparison is void (the card forbids comparing
    // presets against each other).
    private static float _meshLodThreshold = 1.65f;
    private static int _directionalShadowAtlas = 2048;
    private static int _positionalShadowAtlas = 1024;
    private static float _presetShadowDistance = 56f;
    private static float _scaling3DScale = .78f;
    private static string _msaa = "Disabled";
    private static string _shadowFilter = "SoftVeryLow";

    /// <summary>Coarse mesh LOD threshold currently in force for the gameplay viewport.</summary>
    public static float MeshLodThreshold => _meshLodThreshold;

    /// <summary>
    /// One machine-readable line describing the cost budget of the current frame.
    /// Called from measurement sites only (foliage census, receipts); it never
    /// applies anything. The line is assembled from invariant fragments because
    /// joining interpolated strings with <c>+</c> yields a plain string, which does
    /// not bind to <c>FormattableString.Invariant</c> and would print the numbers
    /// in the current culture.
    /// </summary>
    public static string BudgetSnapshot() => string.Concat(
        System.FormattableString.Invariant($"preset={Preset},lod_threshold={_meshLodThreshold:F2},scale={_scaling3DScale:F2},msaa={_msaa},"),
        System.FormattableString.Invariant($"shadow_filter={_shadowFilter},directional_shadow_distance={_presetShadowDistance:F0},"),
        System.FormattableString.Invariant($"directional_shadow_atlas={_directionalShadowAtlas},positional_shadow_atlas={_positionalShadowAtlas},"),
        System.FormattableString.Invariant($"ssao_gate={(Low ? "off" : "authored")},probe={ProbeOverrideSummary()}"));

    /// <summary>
    /// Apple silicon's unified-memory GPU reports IntegratedGpu; that does not
    /// make it a low-end adapter. Other integrated and software GPUs retain low.
    /// </summary>
    public static string DefaultPreset()
    {
        var adapter = RenderingServer.GetVideoAdapterType();
        var appleSilicon = RenderingServer.GetVideoAdapterName().StartsWith("Apple M", StringComparison.Ordinal);
        return adapter == RenderingDevice.DeviceType.Cpu
            || (adapter == RenderingDevice.DeviceType.IntegratedGpu && !appleSilicon) ? "low" : "medium";
    }

    private static readonly HashSet<ulong> HookedViewports = new();

    private static Vector2I RenderSurface(Viewport viewport) =>
        viewport is Window window ? window.Size : (Vector2I)viewport.GetVisibleRect().Size;

    private static float RenderScale(Viewport viewport, int reduction)
    {
        var size = RenderSurface(viewport);
        var (limit, pixels) = Preset switch
        {
            "low" => (.63f, 530_000f),
            "high" => (.94f, 1_800_000f),
            _ => (.78f, 1_020_000f)
        };
        var count = Mathf.Max(1f, (float)size.X * size.Y);
        float cap = Mathf.Sqrt(pixels / count);
        float baseline = Mathf.Min(limit, cap);
        return Mathf.Clamp(baseline - reduction * .07f, .5f, Mathf.Max(.5f, Mathf.Min(1f, cap)));
    }

    private static void ApplyScale(Viewport viewport, int reduction = 0)
    {
        var scale = ProbeScaleOverride() ?? RenderScale(viewport, reduction);
        viewport.Scaling3DMode = Viewport.Scaling3DModeEnum.Fsr;
        viewport.FsrSharpness = Low ? .65f : .28f;
        viewport.Scaling3DScale = scale;
        _scaling3DScale = viewport.Scaling3DScale;
    }

    /// <summary>
    /// Use the GPU time of the 3D viewport, independent of CPU stalls, menus and
    /// v-sync. Short spikes cannot resize the buffers. Restore detail gradually
    /// after several seconds of spare time. Never write the user's preset.
    /// </summary>
    internal sealed class FrameBudget
    {
        private string? _preset;
        private Vector2I _size;
        private double _elapsed;
        private int _step, _busy, _spare;
        private bool _timing;
        private Camera3D? _fogCamera;
        private float _originalFar;
        private float _fogFar;

        // Only shorten the player view where exponential fog has removed
        // over 98% of the contrast. Never alter photo, flyover or preview rigs.
        private void UpdateFogRange(Camera3D? camera, bool inVillage)
        {
            if (_fogCamera != null && (!inVillage || !Low || camera != _fogCamera))
            {
                if (GodotObject.IsInstanceValid(_fogCamera) && Mathf.IsEqualApprox(_fogCamera.Far, _fogFar))
                    _fogCamera.Far = _originalFar;
                _fogCamera = null;
            }
            if (_fogCamera != null || !inVillage || !Low || !VillageSeason.Autumn
                || camera is null || camera.GetParent()?.GetParent() is not FirstPersonController) return;
            _fogFar = VillageSeason.Night ? 86f : 104f;
            if (camera.Far <= _fogFar) return;
            _fogCamera = camera;
            _originalFar = camera.Far;
            camera.Far = _fogFar;
        }

        internal void Tick(Viewport viewport, double delta, bool inVillage)
        {
            _elapsed += delta;
            if (_elapsed < .25) return;
            _elapsed = 0;
            UpdateFogRange(viewport.GetCamera3D(), inVillage);
            var size = RenderSurface(viewport);
            var rid = viewport.GetViewportRid();
            if (!_timing || _preset != Preset || size != _size)
            {
                if (RenderingServer.GetRenderingDevice() is null) return;
                RenderingServer.ViewportSetMeasureRenderTime(rid, true);
                _timing = true;
                _preset = Preset;
                _size = size;
                _step = _busy = _spare = 0;
                return;
            }

            var ms = RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
            if (ms <= 0 || !double.IsFinite(ms)) return;
            _busy = ms > 19 ? _busy + 1 : 0;
            _spare = ms < 11 ? _spare + 1 : 0;
            // Earn up to two extra detail steps only after five seconds with
            // headroom. Keep the preset's pixel budget and fixed probe scale.
            if (ProbeScaleOverride() != null) return;
            var next = _step;
            if (_busy >= 6 && _step < 3) next++;
            if (_spare >= 20 && _step > (Low ? 0 : -2)) next--;
            if (next == _step || Mathf.IsEqualApprox(RenderScale(viewport, next), viewport.Scaling3DScale)) return;
            _step = next;
            _spare = _busy = 0;
            ApplyScale(viewport, _step);
        }

        internal void Suspend(Viewport viewport)
        {
            UpdateFogRange(null, false);
            if (!_timing) return;
            RenderingServer.ViewportSetMeasureRenderTime(viewport.GetViewportRid(), false);
            _timing = false;
            if (_step != 0) ApplyScale(viewport);
        }
    }

    public static void Apply(Viewport viewport, string preset)
    {
        Preset = preset is "low" or "high" ? preset : "medium";
        // FSR sharpens stair steps on window frames and faces. Medium can
        // smooth those silhouettes without multisampling the entire village.
        var (msaa, lodThreshold, atlas, positionalAtlas) = Preset switch
        {
            "low" => (Viewport.Msaa.Disabled, 2.4f, 1024, 1024),
            "high" => (Viewport.Msaa.Msaa2X, 1f, 4096, 2048),
            _ => (Viewport.Msaa.Disabled, AppleWinter ? 2f : 1.65f, 2048, 1024)
        };
        ApplyScale(viewport);
        if (viewport.GetInstanceId() is var id && HookedViewports.Add(id))
        {
            viewport.SizeChanged += () =>
            {
                if (GodotObject.IsInstanceValid(viewport)) ApplyScale(viewport);
            };
            viewport.TreeExited += () => HookedViewports.Remove(id);
        }
        viewport.Msaa3D = msaa;
        viewport.ScreenSpaceAA = Preset == "medium" ? Viewport.ScreenSpaceAAEnum.Smaa : Viewport.ScreenSpaceAAEnum.Disabled;
        viewport.MeshLodThreshold = lodThreshold;
        viewport.PositionalShadowAtlasSize = positionalAtlas;
        RenderingServer.DirectionalShadowAtlasSetSize(atlas, true);
        var filter = Preset switch
        {
            "low" => RenderingServer.ShadowQuality.SoftVeryLow,
            "high" => RenderingServer.ShadowQuality.SoftMedium,
            _ => RenderingServer.ShadowQuality.SoftLow
        };
        RenderingServer.DirectionalSoftShadowFilterSetQuality(filter);
        RenderingServer.PositionalSoftShadowFilterSetQuality(filter);
        // Screen-space effects run at half resolution with the cheapest sample counts
        // below high; high keeps the project defaults.
        if (Preset == "high")
        {
            RenderingServer.EnvironmentSetSsaoQuality(RenderingServer.EnvironmentSsaoQuality.Medium, true, .5f, 2, 2f, 50f);
            RenderingServer.EnvironmentSetSsilQuality(RenderingServer.EnvironmentSsilQuality.Medium, true, .5f, 4, 2f, 50f);
        }
        else
        {
            RenderingServer.EnvironmentSetSsaoQuality(RenderingServer.EnvironmentSsaoQuality.VeryLow, true, .5f, 1, 2f, 50f);
            RenderingServer.EnvironmentSetSsilQuality(RenderingServer.EnvironmentSsilQuality.VeryLow, true, .5f, 1, 2f, 50f);
        }
        // VIS-029 readback: record what this Apply call published. The values are
        // already computed here; storing them adds no writer and changes no preset
        // number. BudgetSnapshot is taken after the probe scale override above so it
        // describes the frame the engine really draws, not only the preset name.
        _meshLodThreshold = lodThreshold;
        _positionalShadowAtlas = positionalAtlas;
        _directionalShadowAtlas = atlas;
        _shadowFilter = filter.ToString();
        _msaa = msaa.ToString();
        _presetShadowDistance = ShadowDistance();
        _scaling3DScale = viewport.Scaling3DScale;
        if (viewport.World3D?.Environment is { } environment) ConfigureEnvironment(environment);
        foreach (var sun in viewport.GetTree().Root.FindChildren("*", nameof(DirectionalLight3D), true, false).OfType<DirectionalLight3D>())
            ConfigureSun(sun);
        // The hall window and pendant use spot maps. Keep cube maps on high only.
        foreach (var lamp in viewport.GetTree().GetNodesInGroup(SoftShadowLampGroup).OfType<Light3D>())
            lamp.ShadowEnabled = Preset == "high" || (!Low && lamp is SpotLight3D
                && (lamp.Name == "WindowFill" || lamp.Name == "RoomFill"));
    }

    private static bool? _appleSilicon;
    internal static bool AppleWinter => VillageSeason.Winter && (_appleSilicon ??=
        OS.GetName() == "macOS" && RenderingServer.GetVideoAdapterName().StartsWith("Apple M", StringComparison.Ordinal));

    private static float ShadowDistance() => Preset switch
    {
        "low" => AppleWinter ? 28f : 36f,
        "high" => 120f,
        _ => AppleWinter ? 32f : 56f
    };

    /// <summary>Sun meta: a scene whose fog hides everything past N metres says so, and the shadow range shrinks to it.</summary>
    public const string ShadowReachMeta = "graphicsShadowReach";

    // Optional, explicitly requested A/B knobs for the existing performance probe.
    // They are read only when the command line carries --urman-perf-probe, they
    // never change a preset, and an ordinary launch cannot reach them, so a
    // shipping frame is untouched. Their purpose is to separate costs that the
    // presets bundle together: render scale isolates pixel/fill cost, and the
    // directional shadow split count or distance isolates the shadow pass.
    private const string ProbeFlag = "--urman-perf-probe";
    private static bool _probeOverridesResolved;
    private static bool _probeOverridesActive;
    private static float _probeScale;
    private static int _probeShadowSplits;
    private static float _probeShadowDistance;

    private static void ResolveProbeOverrides()
    {
        if (_probeOverridesResolved) return;
        _probeOverridesResolved = true;
        // The probe is enabled by --urman-perf-probe or any --urman-perf-probe-*
        // option (the room's runner passes --urman-perf-probe-mode=...), exactly the
        // rule Act1DemoRoot uses to arm the probe.
        foreach (var argument in OS.GetCmdlineArgs())
            if (argument.StartsWith(ProbeFlag, StringComparison.Ordinal)) { _probeOverridesActive = true; break; }
        if (!_probeOverridesActive) return;
        _probeScale = ReadProbeFloat("URMAN_PERF_SCALE", 0f, 1f);
        _probeShadowDistance = ReadProbeFloat("URMAN_PERF_SHADOW_DISTANCE", 0f, 1000f);
        var splits = ReadProbeFloat("URMAN_PERF_SHADOW_SPLITS", 0f, 4f);
        _probeShadowSplits = splits is 2f or 4f ? (int)splits : 0;
    }

    private static float ReadProbeFloat(string name, float minimum, float maximum)
    {
        var raw = OS.GetEnvironment(name);
        if (string.IsNullOrWhiteSpace(raw)) return 0f;
        if (!float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            || !float.IsFinite(value) || value < minimum || value > maximum)
            throw new InvalidOperationException($"{name} must be a number in [{minimum}, {maximum}] for a probe run.");
        return value;
    }

    private static float? ProbeScaleOverride()
    {
        ResolveProbeOverrides();
        return _probeOverridesActive && _probeScale > 0f ? _probeScale : null;
    }

    /// <summary>What an optional probe A/B actually changed, for the receipt.</summary>
    public static string ProbeOverrideSummary()
    {
        ResolveProbeOverrides();
        if (!_probeOverridesActive) return "none";
        var parts = new List<string>(3);
        if (_probeScale > 0f) parts.Add($"scale={_probeScale.ToString("F2", CultureInfo.InvariantCulture)}");
        if (_probeShadowSplits > 0) parts.Add($"shadow_splits={_probeShadowSplits}");
        if (_probeShadowDistance > 0f) parts.Add($"shadow_distance={_probeShadowDistance.ToString("F1", CultureInfo.InvariantCulture)}");
        return parts.Count == 0 ? "none" : string.Join(",", parts);
    }

    private static void ApplyProbeShadowOverride(DirectionalLight3D sun)
    {
        ResolveProbeOverrides();
        if (!_probeOverridesActive) return;
        if (_probeShadowSplits == 2) sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
        else if (_probeShadowSplits == 4) sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
        if (_probeShadowDistance > 0f) sun.DirectionalShadowMaxDistance = _probeShadowDistance;
    }

    /// <summary>Environment effects the preset may switch off; called again whenever a zone rebuilds its environment.</summary>
    /// <param name="authoredSsao">The owner's SSAO intent; passing it also records the owner's ambient energy.</param>
    /// <param name="interiorGi">True for a closed room: SDFGI uses fine, short cascades and no sky light.</param>
    public static void ConfigureEnvironment(global::Godot.Environment environment, bool? authoredSsao = null, bool? interiorGi = null)
    {
        // Remember the scene's intent, not the result of the previous preset.
        const string key = "graphicsAuthoredSsao";
        var enabled = authoredSsao ?? environment.GetMeta(key, environment.SsaoEnabled).AsBool();
        environment.SetMeta(key, enabled);
        environment.SsaoEnabled = enabled && !Low;
        if (environment.SsaoEnabled)
        {
            environment.SsaoLightAffect = .28f;
            environment.SsaoPower = 1.6f;
            environment.SsaoDetail = .58f;
        }

        // P2 / VIS-097/115/116: the frame looked flat because no light bounced at all.
        // The owner writes its values first and then calls here with authoredSsao, so
        // that call records the authored ambient; preset changes reuse the record and
        // never compound the scale.
        const string ambientKey = "graphicsAuthoredAmbient";
        if (authoredSsao is not null || !environment.HasMeta(ambientKey))
            environment.SetMeta(ambientKey, environment.AmbientLightEnergy);
        var authoredAmbient = environment.GetMeta(ambientKey).AsSingle();
        const string scopeKey = "graphicsInteriorGi";
        var interior = interiorGi ?? environment.GetMeta(scopeKey, false).AsBool();
        environment.SetMeta(scopeKey, interior);

        // A painted ambient fill remains stable at low resolutions. Keep a
        // short bounce pass for enclosed rooms at the highest preset only.
        environment.SsilEnabled = Preset == "high" && interior;
        environment.SsilRadius = 3f;
        environment.SsilIntensity = .8f;
        environment.SsilSharpness = .98f;
        environment.SsilNormalRejection = 1f;
        environment.SdfgiEnabled = false;
        environment.AmbientLightEnergy = authoredAmbient;
        ApplyWinterPalette(environment);

        // Reflect the actual nearby lamps and buildings on glass and ice.
        // Low still has the filtered sky reflection and local highlights.
        environment.SsrEnabled = !Low;
        if (environment.SsrEnabled)
        {
            environment.SsrMaxSteps = Preset == "high" ? 40 : AppleWinter && !interior ? 10 : 18;
            environment.SsrFadeIn = .15f;
            environment.SsrFadeOut = 2f;
            environment.SsrDepthTolerance = .2f;
        }
    }

    internal static void ApplyWinterPalette(global::Godot.Environment environment)
    {
        // Shape all three colour channels in the existing tonemapper. Leave
        // absolute black and white intact for camera fades and bright cores.
        environment.AdjustmentColorCorrection ??= ResourceLoader.Load<GradientTexture1D>(
            "res://assets/materials/act1/winter_light.tres");
        environment.AdjustmentEnabled = true;
        environment.GlowEnabled = !Low;
        // A little more falloff around lit panes and the strings of bulbs.
        // Keep the snow below the glow threshold.
        environment.GlowIntensity = VillageSeason.Winter ? .76f : .68f;
        environment.GlowStrength = VillageSeason.Winter ? 1.02f : .94f;
        environment.GlowBloom = 0f;
        environment.GlowHdrThreshold = .92f;
        environment.GlowHdrScale = 1.35f;
        environment.GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Screen;
    }

    public static void ConfigureSun(DirectionalLight3D sun)
    {
        // P2: soft penumbrae instead of razor shadow edges. The angular size of the
        // winter sun disc widens the PCSS blur with distance from the caster (real
        // sun ≈ 0.53°; a hazy winter sky spreads it). Low filters without angular penumbrae.
        // PCSS blocker search is paid per shadowed pixel; only high keeps it.
        sun.LightAngularDistance = Preset == "high" ? .75f : 0f;
        if (!sun.ShadowEnabled) return;
        // A single full atlas covers the short Apple winter range. Drawing the
        // same canopy and fences twice here costs more than the colour pass.
        sun.DirectionalShadowMode = Preset == "high" ? DirectionalLight3D.ShadowMode.Parallel4Splits
            : AppleWinter ? DirectionalLight3D.ShadowMode.Orthogonal
            : DirectionalLight3D.ShadowMode.Parallel2Splits;
        var distance = ShadowDistance();
        if (sun.HasMeta(ShadowReachMeta)) distance = Mathf.Min(distance, sun.GetMeta(ShadowReachMeta).AsSingle());
        sun.DirectionalShadowMaxDistance = distance;
        ApplyProbeShadowOverride(sun);
        // Keep the entire foreground (including the opposite verge) in one
        // cascade. With two splits the default 10% ends just in front of us.
        bool four = sun.DirectionalShadowMode == DirectionalLight3D.ShadowMode.Parallel4Splits;
        // Preserve the first cascade across the road even with a shorter far cascade.
        sun.DirectionalShadowSplit1 = four ? .075f : AppleWinter ? .30f : Low ? .24f : .19f;
        sun.DirectionalShadowSplit2 = .28f;
        sun.DirectionalShadowSplit3 = .49f;
        sun.DirectionalShadowBlendSplits = !Low;
        sun.DirectionalShadowFadeStart = Low ? .71f : .8f;
        sun.ShadowBlur = Low ? 1.18f : 1f;
    }
}
