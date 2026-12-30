using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Environment = Godot.Environment;

namespace Urman.Godot;

/// <summary>
/// A familiar voice leads Aidar through the photograph. The player opens the
/// path and examines the last footprints; the unanswered call becomes the
/// voice waking him in the Niva. Story effects stay in the authored interactions.
/// </summary>
public partial class W01Controller
{
    private const string NightmareStepsStream = "res://assets/audio/act1/sound_mood/boots_snow.wav";

    private static readonly float PrologueRouteLength = ComputePrologueRouteLength();

    private readonly bool[] _nightmareFired = new bool[20];
    private object? _nightmareSession;
    private double _nightmareElapsed;
    // The dream walk is a little heavier than the village walk. Tune here.
    private const float NightmarePaceScale = .90f;
    private bool _nightmareSilence;
    private bool _nightmareClimax;
    private OmniLight3D? _nightmareEyeLight;

    // Daylight resources of the photograph, restored for the later W01 episode.
    private Environment? _daylightEnvironment;
    private Environment? _nightmareEnvironment;
    private float _daylightEnergy = -1f;
    private Color _daylightColor;
    private float _daylightSpecular;
    private DirectionalLight3D.SkyModeEnum _daylightSkyMode;
    private bool _nightmareMoodApplied;

    // The trodden trail. It wanders a few metres either side of the straight
    // authored route (which still owns the terrain) and comes back to it at the
    // branch and for the last stretch, where the story beats are anchored.
    private const float TrailWander = 3.3f;
    private static Vector3[]? _prologueTrailNodes;
    private static Vector3[] PrologueTrailNodes => _prologueTrailNodes ??= BuildPrologueTrail();

    private static Vector3[] BuildPrologueTrail()
    {
        // Literals on purpose: static initialisation order across partial files is not guaranteed.
        var route = new[] { new Vector2(0f, 0f), new Vector2(12f, 50f), new Vector2(45f, 95f), new Vector2(80f, 140f) };
        var lengths = new float[route.Length];
        for (var index = 1; index < route.Length; index++) lengths[index] = lengths[index - 1] + route[index - 1].DistanceTo(route[index]);
        var total = lengths[^1];
        var branchAt = lengths[1];
        float Window(float s)
        {
            var start = Mathf.SmoothStep(3f, 13f, s);
            var branch = Mathf.SmoothStep(3.5f, 12f, Mathf.Abs(s - branchAt));
            var end = 1f - Mathf.SmoothStep(total - 22f, total - 11f, s);
            return start * branch * end;
        }
        var nodes = new List<Vector3>();
        for (var s = 0f; ; s += 2.4f)
        {
            var at = Mathf.Min(s, total);
            var segment = 1;
            while (segment < route.Length - 1 && lengths[segment] < at) segment++;
            var a = route[segment - 1];
            var b = route[segment];
            var direction = (b - a).Normalized();
            var point = a + direction * (at - lengths[segment - 1]);
            var wander = (Mathf.Sin(at * .236f + .8f) * .72f + Mathf.Sin(at * .531f + 2.1f) * .28f) * TrailWander * Window(at);
            point += new Vector2(-direction.Y, direction.X) * wander;
            nodes.Add(new Vector3(point.X, 0f, point.Y));
            if (at >= total) break;
        }
        return nodes.ToArray();
    }

    private static float ComputePrologueRouteLength()
    {
        var total = 0f;
        for (var index = 1; index < PrologueTrailNodes.Length; index++)
            total += new Vector2(PrologueTrailNodes[index].X - PrologueTrailNodes[index - 1].X,
                PrologueTrailNodes[index].Z - PrologueTrailNodes[index - 1].Z).Length();
        return total;
    }

    /// <summary>Metres walked along the authored prologue route and distance from it.</summary>
    private static (float Progress, float Lateral) PrologueRouteProgress(Vector2 feet)
    {
        var bestLateral = float.PositiveInfinity;
        var bestProgress = 0f;
        var walked = 0f;
        for (var index = 1; index < PrologueTrailNodes.Length; index++)
        {
            var a = new Vector2(PrologueTrailNodes[index - 1].X, PrologueTrailNodes[index - 1].Z);
            var b = new Vector2(PrologueTrailNodes[index].X, PrologueTrailNodes[index].Z);
            var segment = b - a;
            var length = segment.Length();
            var t = Mathf.Clamp((feet - a).Dot(segment) / Mathf.Max(length * length, .0001f), 0f, 1f);
            var lateral = feet.DistanceTo(a + segment * t);
            if (lateral < bestLateral)
            {
                bestLateral = lateral;
                bestProgress = walked + t * length;
            }
            walked += length;
        }
        return (bestProgress, bestLateral);
    }

    /// <summary>Local ground point at a distance along the route, pushed sideways.</summary>
    private static Vector3 PrologueRoutePoint(float progress, float side, float lift = 0f)
    {
        var walked = 0f;
        for (var index = 1; index < PrologueTrailNodes.Length; index++)
        {
            var a = new Vector2(PrologueTrailNodes[index - 1].X, PrologueTrailNodes[index - 1].Z);
            var b = new Vector2(PrologueTrailNodes[index].X, PrologueTrailNodes[index].Z);
            var length = a.DistanceTo(b);
            if (walked + length >= progress || index == PrologueTrailNodes.Length - 1)
            {
                var direction = (b - a).Normalized();
                var point = a + direction * Mathf.Clamp(progress - walked, 0f, length)
                    + new Vector2(-direction.Y, direction.X) * side;
                return new Vector3(point.X, ForestGroundHeight(point.X, point.Y) + lift, point.Y);
            }
            walked += length;
        }
        return Vector3.Zero;
    }

    // ---- Mood: the photograph at dusk going to night -------------------------------------

    private void ApplyPrologueMood(bool nightmare)
    {
        if (nightmare == _nightmareMoodApplied) return;
        var world = GetNodeOrNull<WorldEnvironment>("WorldEnvironment");
        var sun = GetNodeOrNull<DirectionalLight3D>("Daylight");
        var moon = GetNodeOrNull<OmniLight3D>("PrologueClearingMoonlight");
        if (world?.Environment is null) return;
        // The guard remembers the authored sun and sky on its first call. Let
        // it see daylight before swapping in the dream on a cold start.
        if (nightmare && _authoredW01Environment is null) ApplyW01AtmosphereProjection(null);
        _nightmareMoodApplied = nightmare;
        if (!nightmare)
        {
            EndKeypadView();
            ForestAir()?.SetForestHush(false);
        }
        SetPrologueThicketVisible(nightmare);
        _daylightEnvironment ??= world.Environment;
        if (sun is not null && _daylightEnergy < 0f)
        {
            _daylightEnergy = sun.LightEnergy;
            _daylightColor = sun.LightColor;
            _daylightSpecular = sun.LightSpecular;
            _daylightSkyMode = sun.SkyMode;
        }

        if (!nightmare)
        {
            ReleasePrologueWaking();
            world.Environment = _daylightEnvironment;
            if (sun is not null && _daylightEnergy >= 0f)
            {
                sun.LightEnergy = _daylightEnergy;
                sun.LightColor = _daylightColor;
                sun.LightSpecular = _daylightSpecular;
                sun.SkyMode = _daylightSkyMode;
                if (sun.HasMeta(GraphicsQuality.ShadowReachMeta))
                {
                    sun.RemoveMeta(GraphicsQuality.ShadowReachMeta);
                    GraphicsQuality.ConfigureSun(sun);
                }
            }
            if (moon is not null) moon.Visible = false;
            SetDreadActive(false);
            if (_nightmareEyeLight is { } eyeLight && GodotObject.IsInstanceValid(eyeLight)) eyeLight.Visible = false;
            if (_nightMoon is { } disc && GodotObject.IsInstanceValid(disc)) disc.Visible = false;
            if (_forestVisual is { } forest && GodotObject.IsInstanceValid(forest) && _groundVisual is { Visible: true }) forest.Visible = true;
            return;
        }

        _nightmareEnvironment ??= BuildNightmareEnvironment(_daylightEnvironment);
        EnforceNightmareLook();
        EnsureNightmareEyeLight();
        SetDreadActive(true);
    }

    // ---- Night look: tune here ------------------------------------------------------------
    // The F00 sightline towards the hut runs 20 degrees east of +Z. The
    // moon sits just to one side of the window, above the far pines.
    private static readonly Vector3 MoonRotation = new(-28f, 24f, 0f);
    private const float NightAmbient = .19f;
    private const float NightMoonlight = .66f;
    private const float NightSightRadius = 5f;
    private const float NightSightEnergy = .3f;
    private const float NightFogEnd = 50f;
    private const float NightShadowReach = 52f;
    private MeshInstance3D? _nightMoon;

    /// <summary>
    /// Two owners write this scene's atmosphere (the W01 profile projection and
    /// this nightmare). While the nightmare is on, its look is re-asserted every
    /// frame so the order of those writers cannot brighten the forest again.
    /// </summary>
    private void EnforceNightmareLook()
    {
        if (!_nightmareMoodApplied || _nightmareEnvironment is null) return;
        if (GetNodeOrNull<WorldEnvironment>("WorldEnvironment") is { } world && world.Environment != _nightmareEnvironment)
            world.Environment = _nightmareEnvironment;
        var sun = GetNodeOrNull<DirectionalLight3D>("Daylight");
        var energy = VillageSeason.Day ? _nightmareSun!.SunEnergy : NightMoonlight;
        if (sun is not null && !Mathf.IsEqualApprox(sun.LightEnergy, energy))
        {
            sun.LightEnergy = energy;
            sun.LightSpecular = VillageSeason.Day ? _daylightSpecular : .08f;
            sun.LightColor = VillageSeason.Day ? _nightmareSun!.SunColor : new Color("a1bde4");
            sun.SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly;
            // Moon shadows of the trunks across the snow are most of the picture.
            sun.ShadowEnabled = true;
            sun.ShadowOpacity = .88f;
            sun.RotationDegrees = VillageSeason.Day ? _nightmareSun!.SunRotation : MoonRotation;
            // Fog swallows everything past this range, so a longer shadow cascade is wasted draw calls.
            sun.SetMeta(GraphicsQuality.ShadowReachMeta, NightShadowReach);
            GraphicsQuality.ConfigureSun(sun);
        }
        if (GetNodeOrNull<OmniLight3D>("PrologueClearingMoonlight") is { } clearing && clearing.Visible)
            clearing.Visible = false;
        // The photograph's daytime trees are replaced by the night stand.
        if (!_prologueThicketFailed && _forestVisual is { } forest && GodotObject.IsInstanceValid(forest) && forest.Visible)
            forest.Visible = false;

        // Normal depth testing lets the branches cut across the disc. Keep
        // the whole quad inside the current camera's far plane (160 m in play).
        if (VillageSeason.Day || GetViewport().GetCamera3D() is not { } camera) return;
        if (_nightMoon is null || !GodotObject.IsInstanceValid(_nightMoon))
        {
            var disc = new Gradient();
            disc.Offsets = new[] { 0f, .3f, .34f, 1f };
            disc.Colors = new[]
            {
                new Color(.95f, .96f, 1f, 1f), new Color(.86f, .9f, 1f, 1f),
                new Color(.5f, .62f, .9f, .22f), new Color(.4f, .5f, .8f, 0f)
            };
            _nightMoon = new MeshInstance3D
            {
                Name = "PrologueMoon",
                Mesh = new QuadMesh { Size = Vector2.One },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    DisableFog = true,
                    AlbedoTexture = PrologueTextureSlot("moon_disc", null) ?? new GradientTexture2D
                    {
                        Gradient = disc, Width = 128, Height = 128,
                        Fill = GradientTexture2D.FillEnum.Radial,
                        FillFrom = new Vector2(.5f, .5f), FillTo = new Vector2(1f, .5f)
                    }
                }
            };
            _nightMoon.SetMeta("presentationOnly", true);
            AddChild(_nightMoon);
        }
        var toMoon = sun is not null ? sun.GlobalBasis.Z.Normalized()
            : Basis.FromEuler(MoonRotation * (Mathf.Pi / 180f)).Z;
        var distance = camera.Far * .86f;
        // The luminous part occupies 37% of the plate. Keep its apparent
        // diameter close to three degrees, even with a different far clip.
        var basis = Basis.LookingAt(toMoon, Vector3.Up).Scaled(Vector3.One * (distance * .14f));
        _nightMoon.Visible = true;
        _nightMoon.GlobalTransform = new Transform3D(basis, camera.GlobalPosition + toMoon * distance);
    }

    private AtmosphereProfile? _nightmareSun;
    private Environment BuildNightmareEnvironment(Environment daylight)
    {
        var night = (Environment)daylight.Duplicate(true);
        if (night.Sky?.SkyMaterial is ProceduralSkyMaterial sky)
        {
            // A sky that is lighter than the forest, so crowns read against it.
            sky.SkyTopColor = new Color("0d142c");
            sky.SkyHorizonColor = new Color("335268");
            sky.SkyCoverModulate = new Color(.27f, .34f, .45f, .48f);
            sky.GroundBottomColor = new Color("070c16");
            sky.GroundHorizonColor = new Color("243a50");
            sky.SunAngleMax = 0f;
        }
        // Screen-space effects read a near-black frame here: all cost, no picture.
        night.SsaoEnabled = false;
        night.SsilEnabled = false;
        night.SsrEnabled = false;
        night.SdfgiEnabled = false;
        night.VolumetricFogEnabled = false;
        night.AmbientLightSource = Environment.AmbientSource.Color;
        night.AmbientLightColor = new Color("536f90");
        night.AmbientLightEnergy = NightAmbient;
        night.AmbientLightSkyContribution = 0f;
        // Leave the boot prints clear, then separate the distant silhouettes
        // with blue-grey air between the trees. The window is 43 m from F00.
        night.FogEnabled = true;
        night.FogMode = Environment.FogModeEnum.Depth;
        night.FogLightColor = new Color("22384e");
        night.FogLightEnergy = 1f;
        night.FogDensity = 1f;
        night.FogDepthBegin = 3.5f;
        night.FogDepthEnd = NightFogEnd;
        night.FogDepthCurve = 1.35f;
        night.FogSkyAffect = 0f;
        night.FogSunScatter = 0f;
        night.FogAerialPerspective = .18f;
        night.AdjustmentEnabled = true;
        night.AdjustmentSaturation = .95f;
        night.AdjustmentContrast = 1.04f;
        night.AdjustmentBrightness = 1f;
        // Only eyes, the moon and the torch's hot spot are bright enough to bloom.
        GraphicsQuality.ApplyWinterPalette(night);
        night.GlowIntensity = .54f;
        night.GlowStrength = .9f;
        night.GlowHdrThreshold = .95f;
        if (VillageSeason.Day || !VillageSeason.Winter)
        {
            _nightmareSun = VillageSeason.Exterior(true);
            night.FogMode = Environment.FogModeEnum.Exponential;
            VillageSeason.LightPhoto(night, null, true);
        }
        return night;
    }

    // Eyes adapted to the dark: a faint cold light that follows the walker so the
    // prints stay readable. No shadows, short range.
    private void EnsureNightmareEyeLight()
    {
        if (_nightmareEyeLight is { } existing && GodotObject.IsInstanceValid(existing))
        {
            existing.Visible = true;
            return;
        }
        _nightmareEyeLight = new OmniLight3D
        {
            Name = "PrologueAdaptedEyes",
            LightColor = new Color("c2d5ed"),
            LightEnergy = NightSightEnergy,
            OmniRange = NightSightRadius,
            OmniAttenuation = 1.6f,
            LightSpecular = 0f,
            ShadowEnabled = false
        };
        AddChild(_nightmareEyeLight);
    }

    // ---- The walk ------------------------------------------------------------------------

    private void ResetNightmare(object? session)
    {
        StopPrologueSamples();
        ReleasePrologueWaking();
        ClearCoach();
        _coachChecked = false;
        _loop = Loop.Door;
        _nightmareSession = session;
        Array.Clear(_nightmareFired);
        _nightmareElapsed = 0;
        _nightmareSilence = false;
        _nightmareClimax = false;
        ForestAir()?.SetForestHush(false);
        ResetDread();
        ResetPrologueStop();
    }

    private void ProcessPrologueNightmare(FirstPersonController player, Vector2 feet, bool branchMoved, double delta)
    {
        if (_nightmareClimax) return;
        _nightmareElapsed += delta;
        UpdateKeypadView();
        var t = _nightmareElapsed;
        player.HoldPaceScale(branchMoved ? 1f : NightmarePaceScale);
        var (p, _) = PrologueRouteProgress(feet);
        // Keep the fill behind the lens. With a trunk against the capsule a
        // forward offset went through the bark, and a light at eye level clipped it white.
        if (_nightmareEyeLight is { } eyeLight && GodotObject.IsInstanceValid(eyeLight)
            && GetViewport().GetCamera3D() is { } eyes)
            eyeLight.GlobalPosition = eyes.GlobalPosition + eyes.GlobalBasis.Z * .38f;

        if (Fire(16, t > .05))
        {
            BeginPrologueWaking(branchMoved);
            RestoreForestLoop(branchMoved);
        }
        ProcessPrologueHut();
        ProcessPrologueStop(player, feet, p, t);
        TickForestLoop(feet, branchMoved);
        if (_interruptedRing is { } ring) RingInForest(ring.Source, ring.Reach);

        ProcessDread(player, p, t, (float)delta);
        if (branchMoved) TickPursuit(player, delta);
    }

    private bool Fire(int index, bool condition)
    {
        if (_nightmareFired[index] || !condition) return false;
        _nightmareFired[index] = true;
        return true;
    }

    private AudioStreamPlayer3D? PlayNightmareSample(string path, Vector3 at, float volumeDb, float maxDistance, float unitSize)
    {
        if (DisplayServer.GetName() == "headless" || !ResourceLoader.Exists(path)
            || ResourceLoader.Load<AudioStream>(path) is not { } stream) return null;
        AudioSettingsService.EnsureBuses();
        var player = new WorldFoleyPlayer
        {
            Stream = stream, Bus = AudioSettingsService.SfxBus, VolumeDb = volumeDb,
            MaxDistance = maxDistance, UnitSize = unitSize
        };
        StartPrologueSample(player, at);
        return player;
    }

    // ---- The end of the prints -----------------------------------------------------------

    /// <summary>The player has examined the last print. The answer comes from behind.</summary>
    private async void RunNightmareClimaxAsync(RuntimeBridge bridge, object session, FirstPersonController player)
    {
        if (_nightmareClimax) return;
        _nightmareClimax = true;
        _prologueExitDispatching = true;
        _prologueEndTarget?.SetPresentationEnabled(false);
        var cut = false;
        var transitionHeld = false;
        var committed = false;
        try
        {
            QuietForest();
            PrologueVoice.StopSpatial(this);
            player.SetSessionTransition(true);
            transitionHeld = true;
            cut = true;
            if (!await RunDreadAttackAsync(player, session)) return;

            // RuntimeBridge owns the actual scene transition and its checkpoint.
            player.SetSessionTransition(false);
            transitionHeld = false;
            committed = await bridge.DispatchInteractionAsync(PrologueEndInteractionId);
        }
        catch (Exception error)
        {
            GD.PushWarning($"W01 prologue exit failed: {error.Message}");
        }
        finally
        {
            var sameSession = GodotObject.IsInstanceValid(bridge) && ReferenceEquals(bridge.SessionIdentity, session);
            if (transitionHeld && sameSession && GodotObject.IsInstanceValid(player))
                player.SetSessionTransition(false);
            if (GodotObject.IsInstanceValid(this)) ReleaseFallCamera(GodotObject.IsInstanceValid(player) ? player : null);
            if (!committed && cut) PrologueDreamCut.Cancel(fadeSeconds: .4);
            if (!committed && GodotObject.IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion()
                && sameSession && bridge.ActiveSceneId == PrologueSceneId)
            {
                _nightmareClimax = false;
                ForestAir()?.SetForestHush(_nightmareSilence);
                _torchOverride = null;
                _prologueExitDispatching = false;
                _prologueEndTarget?.SetPresentationEnabled(true);
            }
        }
    }

    private async Task<bool> NightmareWaitAsync(double seconds, object session,
        WorldFoleyPlayer? ring = null, bool voiceMorph = false)
    {
        var elapsed = 0d;
        var wasPaused = false;
        while (elapsed < seconds)
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return false;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()
                || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
                || !ReferenceEquals(bridge.SessionIdentity, session) || bridge.ActiveSceneId != PrologueSceneId)
                return false;
            var paused = ProloguePresentationPaused()
                || GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController { ModalOpen: true, SessionTransitionActive: false };
            if (paused != wasPaused)
            {
                wasPaused = paused;
                if (voiceMorph) PrologueDreamCut.SetVoicePaused(paused);
                if (ring is not null && GodotObject.IsInstanceValid(ring) && !ring.IsQueuedForDeletion())
                    ring.SetWorldPaused(paused);
            }
            if (paused) continue;
            elapsed += GetProcessDeltaTime();
            // Let the first call take over before the listener moves to the cabin.
            if (voiceMorph && ring is not null && GodotObject.IsInstanceValid(ring) && !ring.IsQueuedForDeletion())
            {
                var gain = 1f - Mathf.SmoothStep(0f, .62f, (float)elapsed);
                ring.MaxDb = ring.VolumeDb = -10f + Mathf.LinearToDb(Mathf.Max(.001f, gain));
            }
        }
        return true;
    }

    internal static readonly bool PrologueCaptureUnattended = DevForestCaptureActive
        || !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("URMAN_SHOT_DIR"));

    private bool ProloguePresentationPaused() => GetTree().Paused || (!DisplayServer.WindowIsFocused() && !PrologueCaptureUnattended)
        || MainMenuUi.AnyUndismissed(GetTree())
        || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("dialogue_ui") is DialogueUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true };

    // ---- Sound beds ----------------------------------------------------------------------

    private AmbientAudioDirector? ForestAir() =>
        GetTree().GetFirstNodeInGroup("ambient_audio") as AmbientAudioDirector;

    private void QuietForest()
    {
        // The forest print already owns the pine recording. Pull that
        // playhead down instead of playing another copy over it.
        ForestAir()?.SetForestHush(true);
        StopNightmareSound(ref _dreadDrone, .85);
        StopNightmareSound(ref _dreadHeart, .55);
    }

    private void StartNightmareSound(ref AudioStreamPlayer? slot, string path, float? volumeDb = null)
    {
        if (DisplayServer.GetName() == "headless" || !ResourceLoader.Exists(path)) return;
        if (slot is { } existing && GodotObject.IsInstanceValid(existing)) return;
        if (ResourceLoader.Load<AudioStreamWav>(path) is not { } source) return;
        var stream = (AudioStreamWav)source.Duplicate();
        stream.LoopBegin = 0;
        stream.LoopEnd = checked((int)Math.Round(stream.GetLength() * stream.MixRate));
        stream.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        AudioSettingsService.EnsureBuses();
        var player = new AudioStreamPlayer
        {
            Name = "Nightmare_" + System.IO.Path.GetFileNameWithoutExtension(path),
            Stream = stream,
            Bus = AudioSettingsService.AmbienceBus,
            VolumeDb = -50f
        };
        AddChild(player);
        player.Play();
        slot = player;
        if (volumeDb is not float targetDb) return;
        // Pursuit takes over the live pulse. Stop clears the slot before fading it out.
        player.CreateTween().TweenMethod(Callable.From<float>(db =>
        {
            if (player == _dreadDrone || (player == _dreadHeart && !_pursuitActive))
                player.VolumeDb = db;
        }), player.VolumeDb, targetDb, 3.0);
    }

    private static void StopNightmareSound(ref AudioStreamPlayer? slot, double fadeSeconds)
    {
        var player = slot;
        slot = null;
        if (player is null || !GodotObject.IsInstanceValid(player)) return;
        if (fadeSeconds <= 0 || !player.IsInsideTree())
        {
            player.QueueFree();
            return;
        }
        var fade = player.CreateTween();
        fade.TweenProperty(player, "volume_db", -60f, fadeSeconds);
        fade.TweenCallback(Callable.From(player.QueueFree));
    }
}
