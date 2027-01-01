using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Urman.Godot;

/// <summary>
/// The dread layer of the prologue. A dying hand torch; real eyes in the dark
/// that shine back when the beam crosses them, move when he looks away and
/// stand up when they should not; shapes at the edge of the light that will
/// not hold still long enough to be understood. A second set of footsteps
/// follows him to the headlights. The person who grabs him stays out of sight.
/// It is never named and never fully shown. Presentation only: nothing here
/// writes story state, and every node lives under this scene.
/// </summary>
public partial class W01Controller
{
    // ---- Tuning ---------------------------------------------------------------------------
    private const float TorchEnergy = 1.95f;
    private const float TorchRange = 32f;
    private const float TorchAngle = 25f;
    private const float TorchLag = 9f;
    private const int EyePoolSize = 10;
    private const float EyeNearClose = 9f;
    private const float EyeStareSeconds = .5f;
    private const float EyeMaxAge = 18f;
    private const float EyeRestGlow = .3f;
    private float EyeOwnGlow = EyeRestGlow;
    private const double DreadScareSpacing = 8;
    private const string DreadDroneStream = "res://assets/audio/act1/foley/forest/dread_drone.wav";
    private const string DreadHeartStream = "res://assets/audio/act1/foley/forest/heartbeat.wav";
    private const string DreadCrowsStream = "res://assets/audio/act1/sound_mood/crows.wav";

    // Eyeshine, not drawn eyes: a hot point with a soft bloom round it, the way an
    // animal's eyes come back out of the dark. `open` closes it like a lid.
    private const string EyeShaderCode = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, fog_disabled, shadows_disabled, blend_add, depth_draw_never;
        uniform vec3 tint : source_color = vec3(1.0, 0.74, 0.16);
        uniform float open = 1.0;
        uniform float shine = 0.3;
        uniform float slit = 0.0;
        void fragment() {
            vec2 q = UV * 2.0 - 1.0;
            float lid = max(open, 0.03);
            float d = length(vec2(q.x, q.y / lid));
            float core = smoothstep(0.30, 0.04, d);
            float ring = smoothstep(0.42, 0.26, d) * 0.35;
            float halo = pow(max(0.0, 1.0 - d), 3.0) * 0.3;
            vec3 hot = mix(tint, vec3(1.0, 0.97, 0.86), core * 0.7);
            ALBEDO = hot * (core * (1.2 + shine * 3.6) + ring * (0.5 + shine)) + tint * halo * (0.25 + shine * 0.9) + vec3(slit) * 0.0;
            ALPHA = clamp(core + ring + halo, 0.0, 1.0) * clamp(open * 3.0, 0.0, 1.0);
        }
        """;

    private const float EyeQuadScale = 2.6f; // the quad carries the bloom; the bright point is a third of it

    private enum EyeKind { Watcher, Stalker, Riser }

    private sealed class EyePair
    {
        public Node3D Root = null!;
        public MeshInstance3D Left = null!;
        public MeshInstance3D Right = null!;
        public ShaderMaterial Material = null!;
        public EyeKind Kind;
        public bool Active;
        public float Open;
        public float Shine;
        public float Age;
        public float Stare;
        public float NextBlink;
        public float Blink;
        public bool Closing;
        public bool Pinned;
        public float Size;
        public float RiseTo;
        public float ReopenIn;
        public Vector3 ReopenAt;
        public Vector3 Drift;
    }

    private SpotLight3D? _torch;
    private CpuParticles3D? _trailSnow;
    private float _torchDip;
    private float _torchNextDip;
    private float _torchFailure;
    private float? _torchOverride;
    private readonly List<EyePair> _eyes = new();
    private Shader? _eyeShader;
    private double _eyesNextSpawn;
    private double _dreadNextSound;
    private double _dreadLastScare = -100;
    private readonly bool[] _dreadFired = new bool[17];
    private AudioStreamPlayer? _dreadDrone;
    private AudioStreamPlayer? _dreadHeart;
    private Camera3D? _fallCamera;
    private ProloguePresence? _dreadRunner;
    private ProloguePresence? _lurker;
    private float _lurkerAge = -1f;
    private float _lurkerStare;
    private float _lurkerLeaving;
    private Vector3 _lurkerAway;
    private double _lurkerNext;
    private readonly RandomNumberGenerator _dreadRng = new() { Seed = 0x44524541 };

    // ---- Lifetime -------------------------------------------------------------------------

    private void SetDreadActive(bool active)
    {
        if (active)
        {
            EnsureTorch();
            EnsureEyes();
            EnsureWatchFigure();
            return;
        }
        ReleaseFallCamera(null);
        ResetPursuit();
        if (_torch is { } torch && GodotObject.IsInstanceValid(torch)) torch.Visible = false;
        StopTrailSnow();
        HideDreadActors();
        StopNightmareSound(ref _dreadDrone, 0);
        StopNightmareSound(ref _dreadHeart, 0);
    }

    private void HideDreadActors()
    {
        ClearThresholdVisitor();
        foreach (var pair in _eyes)
        {
            pair.Active = false;
            pair.ReopenIn = 0f;
            if (GodotObject.IsInstanceValid(pair.Root)) pair.Root.Visible = false;
        }
        if (_dreadRunner is { } runner && GodotObject.IsInstanceValid(runner)) runner.Visible = false;
        if (_lurker is { } lurker && GodotObject.IsInstanceValid(lurker)) lurker.Visible = false;
        _lurkerAge = -1f;
        if (_watchFigure is { } figure && GodotObject.IsInstanceValid(figure)) figure.Hide();
    }

    private void ResetDread()
    {
        Array.Clear(_dreadFired);
        _eyesNextSpawn = 8;
        _dreadNextSound = 6;
        _dreadLastScare = -100;
        _lurkerNext = 30;
        _torchDip = 0;
        _torchNextDip = 12;
        _torchFailure = 0;
        _torchOverride = null;
        StopTrailSnow();
        ReleaseFallCamera(null);
        ResetPursuit();
        HideDreadActors();
        if (_torch is { } torch && GodotObject.IsInstanceValid(torch))
        {
            torch.Visible = _nightmareMoodApplied;
            torch.LightEnergy = TorchEnergy;
        }
        if (_nightmareEyeLight is { } sight && GodotObject.IsInstanceValid(sight)) sight.LightEnergy = NightSightEnergy;
        StopNightmareSound(ref _dreadDrone, 0);
        StopNightmareSound(ref _dreadHeart, 0);
    }

    private void EnsureTorch()
    {
        if (_torch is { } existing && GodotObject.IsInstanceValid(existing))
        {
            existing.Visible = true;
            return;
        }
        _torch = new SpotLight3D
        {
            Name = "PrologueHandTorch",
            LightColor = new Color("ffe1b3"),
            LightEnergy = TorchEnergy,
            SpotRange = TorchRange,
            SpotAngle = TorchAngle,
            SpotAngleAttenuation = 1.65f,
            SpotAttenuation = .55f,
            LightSpecular = .015f,
            ShadowEnabled = true,
            ShadowBias = .06f,
            ShadowBlur = 1.4f
        };
        // A real torch throws rings and dust, not a perfect disc.
        if (PrologueTextureSlot("torch_cookie", null) is { } cookie) _torch.LightProjector = cookie;
        _torch.SetMeta("presentationOnly", true);
        AddChild(_torch);
    }

    private ShaderMaterial NewEyeMaterial()
    {
        _eyeShader ??= new Shader { Code = EyeShaderCode };
        return new ShaderMaterial { Shader = _eyeShader };
    }

    private static MeshInstance3D NewEyeQuad(ShaderMaterial material) => new()
    {
        Mesh = new QuadMesh { Size = Vector2.One },
        MaterialOverride = material,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
    };

    private void EnsureEyes()
    {
        if (_eyes.Count > 0) return;
        for (var index = 0; index < EyePoolSize; index++)
        {
            var pair = new EyePair { Root = new Node3D { Name = "PrologueEyes" + index, Visible = false }, Material = NewEyeMaterial() };
            pair.Root.SetMeta("presentationOnly", true);
            pair.Left = NewEyeQuad(pair.Material);
            pair.Right = NewEyeQuad(pair.Material);
            pair.Root.AddChild(pair.Left);
            pair.Root.AddChild(pair.Right);
            AddChild(pair.Root);
            _eyes.Add(pair);
        }
    }

    // ---- Per-frame ------------------------------------------------------------------------

    private void ProcessDread(FirstPersonController player, float progress, double time, float delta)
    {
        var fraction = Mathf.Clamp(progress / Mathf.Max(PrologueRouteLength, 1f), 0f, 1f);
        TickDreadPresentation(player, fraction, time, delta);
        if (_pursuitActive || _nightmareSilence) return;
        // Keep the first call, porch, radio and retreating footfalls in their own sound field.
        if (_loop != Loop.Door || _prologueHutExtinguished || !_stopLeft) return;

        // The bed under everything, rising with the walk.
        if (DreadFire(0, fraction > .28f)) StartNightmareSound(ref _dreadDrone, DreadDroneStream, -29f);

        // Sounds without an owner. Sparse at first, closer and stranger later.
        if (_forestRingPlayer == null && time >= _dreadNextSound)
        {
            _dreadNextSound = time + Mathf.Lerp(9f, 4.5f, fraction) + _dreadRng.Randf() * 5f;
            DreadAmbient(player, fraction);
        }

        // What happens on the trail. Each is small and has no owner he can
        // see; they come closer together and stranger as the prints go on.
        if (VillageSeason.Winter && DreadScare(1, fraction > .10f, time)) SnowFallsFromABough(progress);
        if (DreadScare(3, fraction > .36f, time)) BirdsBreakCover(progress);
        if (DreadScare(4, fraction > .48f, time))
            UiFoley.PlayWorld(this, DreadAround(player, 55f, 75f, 1f), "forest/fox_scream", -10f, 180f, 24f);
        if (DreadScare(6, fraction > .68f, time))
        {
            // The torch nearly goes; every pair of eyes shuts at once.
            _torchFailure = 1.4f;
            foreach (var pair in _eyes) { pair.Closing = true; pair.ReopenIn = 0f; }
            UiFoley.PlayWorld(this, DreadAround(player, 5f, 8f, 1.2f), "forest/strange_clicks", -5f, 30f, 4f);
        }
        if (DreadScare(5, fraction > .75f, time)) RunAcrossTrail(player, progress);
        if (DreadScare(7, fraction > .83f, time))
        {
            // Too many of them, at heights that do not belong to one animal, on the trail itself.
            var heights = new[] { .5f, 1.3f, 2.4f, 3.6f };
            for (var index = 0; index < heights.Length; index++)
            {
                var at = PrologueRoutePoint(Math.Min(progress + 16f + index * 1.4f, PrologueRouteLength - 6f),
                    _dreadRng.RandfRange(-1.6f, 1.6f), heights[index]);
                if (FreeEyePair() is { } pair)
                    SpawnEyes(pair, ToGlobal(at), EyeKind.Watcher, index > 1 ? .13f : .09f, index > 1 ? .11f : .08f, index == 3);
            }
            UiFoley.PlayWorld(this, ToGlobal(PrologueRoutePoint(Math.Min(progress + 16f, PrologueRouteLength - 6f), 0f, 1.2f)),
                "forest/low_moan", -8f, 60f, 8f);
        }
        if (DreadScare(8, fraction > .9f, time))
            StartNightmareSound(ref _dreadHeart, DreadHeartStream, -23f);
        UpdateLurker(player, progress, fraction, time, delta);
    }

    /// <summary>Look, torch and eyes; also runs through the climax, when the walk logic is parked.</summary>
    private void TickDreadPresentation(FirstPersonController player, float fraction, double time, float delta)
    {
        EnforceNightmareLook();
        // A close-up of the handset doesn't move Aidar's torch or snowfall.
        var camera = _fallCamera is { } fall && GodotObject.IsInstanceValid(fall) ? fall
            : _keypadReturn is { } eyes && IsInstanceValid(eyes) ? eyes : GetViewport().GetCamera3D();
        if (camera is null) return;
        UpdateTorch(player, camera, fraction, delta);
        if (VillageSeason.Winter) UpdateTrailSnow(camera.GlobalPosition);
        if (!_pursuitActive && !_nightmareClimax) UpdateEyes(player, camera, fraction, time, delta);
    }

    // The shelter has its own lamp snow. Past the road the same flakes
    // pick up the hand torch, then fall back into blue shadow as it turns.
    // Only the emitter follows Aidar. Falling snow stays in world space.
    private void UpdateTrailSnow(Vector3 centre, bool roadside = false)
    {
        if ((!_stopLeft && !roadside) || GraphicsQuality.Low || _accessibility.ReducedMotion)
        {
            StopTrailSnow();
            return;
        }

        if (_trailSnow is null)
        {
            _trailSnow = new CpuParticles3D
            {
                Name = "PrologueTrailSnow", Amount = 360, Lifetime = 4f, LocalCoords = false,
                Position = ToLocal(centre + Vector3.Up * 1.6f),
                Preprocess = roadside ? 2f : 0,
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(8f, 1.6f, 8f),
                Direction = new Vector3(-.26f, -1f, .12f).Normalized(), Spread = 24f,
                InitialVelocityMin = .45f, InitialVelocityMax = 1.05f,
                Gravity = new Vector3(-.11f, -.26f, .04f),
                ScaleAmountMin = .45f, ScaleAmountMax = 1.25f,
                ColorRamp = WinterParticleSurfaces.Fade(),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Mesh = new QuadMesh
                {
                    Size = new Vector2(.034f, .043f),
                    Material = new StandardMaterial3D
                    {
                        AlbedoTexture = SoftDot(), AlbedoColor = new Color(.96f, .98f, 1f, .8f),
                        VertexColorUseAsAlbedo = true, Roughness = 1f, MetallicSpecular = 0f,
                        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                        BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
                        DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelAlpha,
                        DistanceFadeMinDistance = .7f, DistanceFadeMaxDistance = 1.65f
                    }
                }
            };
            _trailSnow.SetMeta("presentationOnly", true);
            AddChild(_trailSnow);
        }
        _trailSnow.GlobalPosition = centre + Vector3.Up * 1.6f;
    }

    private void StopTrailSnow()
    {
        if (_trailSnow is null) return;
        _trailSnow.QueueFree();
        _trailSnow = null;
    }

    private static Texture2D? _softDot;
    /// <summary>A soft round sprite for flakes and vapour.</summary>
    private static Texture2D SoftDot()
    {
        if (_softDot is not null) return _softDot;
        if (PrologueTextureSlot("snowflake_soft", null) is { } flake) return _softDot = flake;
        var falloff = new Gradient();
        falloff.SetColor(0, Colors.White);
        falloff.SetColor(1, new Color(1f, 1f, 1f, 0f));
        return _softDot = new GradientTexture2D
        {
            Gradient = falloff, Width = 32, Height = 32, Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(.5f, .5f), FillTo = new Vector2(1f, .5f)
        };
    }

    private bool DreadFire(int index, bool condition)
    {
        if (_dreadFired[index] || !condition) return false;
        _dreadFired[index] = true;
        return true;
    }

    private bool DreadScare(int index, bool condition, double time)
    {
        if (_dreadFired[index] || !condition || time - _dreadLastScare < DreadScareSpacing) return false;
        _dreadLastScare = time;
        _dreadNextSound = Math.Max(_dreadNextSound, time + 4);
        _dreadFired[index] = true;
        return true;
    }

    private Vector3 DreadAround(Node3D player, float minDistance, float maxDistance, float height)
    {
        var angle = _dreadRng.RandfRange(0f, Mathf.Tau);
        var distance = _dreadRng.RandfRange(minDistance, maxDistance);
        return player.GlobalPosition + new Vector3(Mathf.Cos(angle) * distance, height, Mathf.Sin(angle) * distance);
    }

    private void DreadAmbient(Node3D player, float fraction)
    {
        var roll = _dreadRng.Randf();
        if (roll < .24f)
            UiFoley.PlayWorld(this, DreadAround(player, 30f, 60f, 14f),
                _dreadRng.Randf() < .5f ? "forest/owl_eagle" : "forest/owl_tawny", -8f, 140f, 16f);
        else if (roll < .48f)
            UiFoley.PlayWorld(this, DreadAround(player, 5f, 12f, .4f), "forest/brush_rustle", -8f, 30f, 4f);
        else if (roll < .66f)
            UiFoley.PlayWorld(this, DreadAround(player, 10f, 28f, 2f), "forest/branch_crack", -8f, 70f, 7f);
        else if (roll < .76f && fraction > .25f)
            UiFoley.PlayWorld(this, DreadAround(player, 80f, 110f, 4f), "forest/wolf_far", -7f, 260f, 40f);
        else if (roll < .88f && fraction > .4f)
            UiFoley.PlayWorld(this, DreadAround(player, 7f, 15f, 1.5f), "forest/strange_clicks", -10f, 45f, 5f);
        else if (roll < .94f && fraction > .6f)
            UiFoley.PlayWorld(this, DreadAround(player, 6f, 10f, 1.6f), "forest/radio_evp", -14f, 30f, 4f);
        else
            UiFoley.PlayWorld(this, player.GlobalPosition + Vector3.Up * 6f, "forest/wind_gust", -13f, 60f, 20f);
    }

    // ---- Torch ----------------------------------------------------------------------------

    private void UpdateTorch(FirstPersonController player, Camera3D camera, float fraction, float delta)
    {
        if (_torch is not { } torch || !GodotObject.IsInstanceValid(torch)) return;
        // Held low in the right hand; the beam trails the look a little.
        var eye = camera.GlobalTransform;
        var hand = eye.Origin + eye.Basis.X * .24f - eye.Basis.Y * .3f - eye.Basis.Z * .1f;
        var walk = new Vector2(player.Velocity.X, player.Velocity.Z).Length();
        var sway = _accessibility.ReducedMotion ? 0f : Mathf.Min(walk, 3f) * .006f;
        var wobble = new Basis(Vector3.Right, Mathf.Sin((float)_nightmareElapsed * 6.1f) * sway)
            * new Basis(Vector3.Up, Mathf.Cos((float)_nightmareElapsed * 3.05f) * sway * 1.4f);
        // The beam is pointed where he looks, not parallel to it from the hip.
        var aim = eye.Origin - eye.Basis.Z * 10f + eye.Basis.Y * .9f - hand;
        // The porch collider stands well forward of the boards. Converge on
        // the actual facade, leaving the choice of door or window to the eye.
        if (_foresterHut is { } hut && _hutRuin is not { Visible: true }
            && eye.Origin.DistanceSquaredTo(hut.GlobalPosition) < 49f)
        {
            var origin = hut.ToLocal(eye.Origin);
            var forward = hut.GlobalBasis.Inverse() * -eye.Basis.Z;
            if (origin.Z > 1.8f && forward.Z < -.2f)
            {
                var distance = (1.76f - origin.Z) / forward.Z;
                var close = 1f - Mathf.SmoothStep(1.7f, 4.2f, distance);
                aim = aim.Normalized().Lerp((eye.Origin - eye.Basis.Z * distance - hand).Normalized(), close);
            }
        }
        var target = Basis.LookingAt(aim.Normalized(), eye.Basis.Y.Normalized()) * wobble;
        var current = torch.GlobalBasis.Orthonormalized();
        var basis = _accessibility.ReducedMotion
            ? target
            : new Basis(current.GetRotationQuaternion().Slerp(target.GetRotationQuaternion(), Mathf.Clamp(delta * TorchLag, 0f, 1f)));
        torch.GlobalTransform = new Transform3D(basis, hand);

        if (_torchOverride is { } forced)
        {
            torch.LightEnergy = TorchEnergy * forced;
            return;
        }
        // A tired battery: short dropouts that come more often deeper in.
        _torchNextDip -= delta;
        if (_torchNextDip <= 0f)
        {
            _torchNextDip = Mathf.Lerp(14f, 3.5f, fraction) * _dreadRng.RandfRange(.6f, 1.4f);
            _torchDip = _dreadRng.RandfRange(.06f, .22f) + fraction * .12f;
        }
        _torchDip = Mathf.Max(0f, _torchDip - delta);
        _torchFailure = Mathf.Max(0f, _torchFailure - delta);
        var level = 1f - fraction * .22f;
        if (_torchDip > 0f) level *= _accessibility.ReducedMotion ? .7f : _dreadRng.RandfRange(.15f, .6f);
        if (_torchFailure > 0f) level *= _accessibility.ReducedMotion ? .25f : _dreadRng.RandfRange(0f, .35f);
        // The torch is at arm's length when looking down, not ten metres
        // away. Keep the small display readable instead of bleaching the snow.
        var near = Mathf.SmoothStep(.43f,.92f,eye.Basis.Z.Y);
        torch.LightEnergy = TorchEnergy * level * Mathf.Lerp(1f,.21f,near);
    }

    private bool TorchReaches(Vector3 point)
    {
        if (_torch is not { } torch || !GodotObject.IsInstanceValid(torch) || torch.LightEnergy < .4f) return false;
        var to = point - torch.GlobalPosition;
        var distance = to.Length();
        return distance < TorchRange + 8f
            && (-torch.GlobalBasis.Z).Dot(to / Mathf.Max(distance, .01f)) > Mathf.Cos(Mathf.DegToRad(TorchAngle * .9f));
    }

    // ---- Eyes -----------------------------------------------------------------------------

    private EyePair? FreeEyePair()
    {
        foreach (var pair in _eyes)
            if (!pair.Active && pair.ReopenIn <= 0f) return pair;
        return null;
    }

    private void UpdateEyes(FirstPersonController player, Camera3D camera, float fraction, double time, float delta)
    {
        var eye = camera.GlobalPosition;
        var look = -camera.GlobalBasis.Z;
        var active = 0;
        foreach (var pair in _eyes)
        {
            if (!pair.Active)
            {
                // Looked at, it shut. Now it opens again somewhere nearer.
                if (pair.ReopenIn > 0f && (pair.ReopenIn -= delta) <= 0f && !_nightmareClimax)
                    SpawnEyes(pair, pair.ReopenAt, EyeKind.Watcher, pair.Size * 1.25f, pair.Size, false);
                continue;
            }
            active++;
            pair.Age += delta;
            if (pair.Kind == EyeKind.Stalker && !pair.Closing)
            {
                // Keeps pace beside the trail, with the small bob of something walking.
                var pace = new Vector3(player.Velocity.X, 0f, player.Velocity.Z);
                pair.Root.GlobalPosition += pace * delta * .92f
                    + Vector3.Up * Mathf.Sin(pair.Age * 5.2f) * .0025f * Mathf.Min(pace.Length(), 2f);
            }
            else if (pair.Kind == EyeKind.Riser && !pair.Closing && pair.Age > 1.6f)
            {
                // It was low to the ground. It is not an animal: it stands up.
                var position = pair.Root.GlobalPosition;
                position.Y = Mathf.MoveToward(position.Y, pair.RiseTo, delta * .85f);
                pair.Root.GlobalPosition = position;
            }
            else if (pair.Drift != Vector3.Zero && !pair.Closing)
                pair.Root.GlobalPosition += pair.Drift * delta;

            var to = pair.Root.GlobalPosition - eye;
            var distance = to.Length();
            // They face whoever is looking, always.
            if (distance > .2f && Mathf.Abs(to.Normalized().Y) < .98f) pair.Root.LookAt(eye, Vector3.Up, true);
            pair.Stare = look.Dot(to / Mathf.Max(distance, .01f)) > .975f ? pair.Stare + delta : 0f;
            if (!pair.Closing && !pair.Pinned && (pair.Stare > EyeStareSeconds || distance < EyeNearClose || pair.Age > EyeMaxAge))
            {
                pair.Closing = true;
                if (pair.Stare > EyeStareSeconds)
                {
                    UiFoley.PlayWorld(this, pair.Root.GlobalPosition, "forest/brush_rustle", -9f, 40f, 5f);
                    if (_dreadRng.Randf() < .5f && distance > 12f)
                    {
                        var flat = new Vector3(to.X, 0f, to.Z);
                        var sideways = flat.Cross(Vector3.Up).Normalized() * (_dreadRng.Randf() < .5f ? -1f : 1f) * _dreadRng.RandfRange(2f, 4.5f);
                        pair.ReopenAt = pair.Root.GlobalPosition - flat * .38f + sideways;
                        pair.ReopenIn = _dreadRng.RandfRange(1f, 2f);
                    }
                }
            }
            pair.Open = Mathf.MoveToward(pair.Open, pair.Closing ? 0f : 1f, delta * (pair.Closing ? 8f : 2.2f));
            if (pair.Closing && pair.Open <= 0f)
            {
                pair.Active = false;
                pair.Root.Visible = false;
                continue;
            }
            pair.NextBlink -= delta;
            if (pair.NextBlink <= 0f)
            {
                pair.NextBlink = _dreadRng.RandfRange(2.2f, 6f);
                pair.Blink = .13f;
            }
            pair.Blink = Mathf.Max(0f, pair.Blink - delta);
            // Eyeshine: they flare when the beam crosses them and smoulder when it does not.
            pair.Shine = Mathf.MoveToward(pair.Shine, TorchReaches(pair.Root.GlobalPosition) ? 1f : EyeOwnGlow, delta * 6f);
            pair.Material.SetShaderParameter("open", pair.Open * (pair.Blink > 0f ? .06f : 1f));
            pair.Material.SetShaderParameter("shine", pair.Shine);
        }
        if (_nightmareClimax || time < _eyesNextSpawn || fraction < .08f) return;
        _eyesNextSpawn = time + Mathf.Lerp(7f, 2.2f, fraction) + _dreadRng.Randf() * 3f;
        var limit = fraction < .25f ? 1 : fraction < .5f ? 2 : fraction < .75f ? 4 : 6;
        if (active >= limit || FreeEyePair() is not { } free) return;
        // Off to the side of where he is looking, between the trunks.
        var side = _dreadRng.Randf() < .5f ? -1f : 1f;
        var angle = side * Mathf.DegToRad(_dreadRng.RandfRange(20f, 80f));
        var ahead = new Vector3(look.X, 0f, look.Z).Normalized();
        if (ahead == Vector3.Zero) ahead = Vector3.Forward;
        var direction = ahead.Rotated(Vector3.Up, angle);
        var roll = _dreadRng.Randf();
        var kind = fraction > .3f && roll < .2f ? EyeKind.Stalker : fraction > .45f && roll < .38f ? EyeKind.Riser : EyeKind.Watcher;
        var range = kind == EyeKind.Stalker ? _dreadRng.RandfRange(11f, 15f) : _dreadRng.RandfRange(14f, 30f);
        var at = ToLocal(player.GlobalPosition + direction * range);
        var shape = _dreadRng.Randf();
        var height = kind == EyeKind.Riser ? .45f
            : shape < .5f ? _dreadRng.RandfRange(.4f, .95f) : shape < .86f ? _dreadRng.RandfRange(1.5f, 2.1f) : _dreadRng.RandfRange(3f, 4.4f);
        var ground = ForestGroundHeight(at.X, at.Z);
        at.Y = ground + height;
        var tall = height > 1.3f;
        SpawnEyes(free, ToGlobal(at), kind, tall ? .13f : .085f, tall ? .1f : .075f, tall && _dreadRng.Randf() < .6f);
        if (kind == EyeKind.Riser) free.RiseTo = ToGlobal(new Vector3(at.X, ground + _dreadRng.RandfRange(2.5f, 3.3f), at.Z)).Y;
        else if (kind == EyeKind.Watcher && _dreadRng.Randf() < .3f)
            free.Drift = direction.Cross(Vector3.Up).Normalized() * _dreadRng.RandfRange(-.5f, .5f);
    }

    private void SpawnEyes(EyePair pair, Vector3 at, EyeKind kind, float separation, float size, bool levelPupil)
    {
        pair.Root.GlobalPosition = at;
        pair.Left.Position = new Vector3(-separation * .5f, 0f, 0f);
        pair.Right.Position = new Vector3(separation * .5f, 0f, 0f);
        pair.Left.Scale = pair.Right.Scale = Vector3.One * size * EyeQuadScale;
        pair.Size = size;
        pair.Kind = kind;
        pair.Active = true;
        pair.Pinned = false;
        pair.Closing = false;
        pair.Open = 0f;
        pair.Shine = EyeOwnGlow;
        pair.Age = 0f;
        pair.Stare = 0f;
        pair.Blink = 0f;
        pair.ReopenIn = 0f;
        pair.Drift = Vector3.Zero;
        pair.NextBlink = _dreadRng.RandfRange(1.5f, 4f);
        var tintRoll = _dreadRng.Randf();
        pair.Material.SetShaderParameter("tint", tintRoll < .55f ? new Color(1f, .74f, .16f)
            : tintRoll < .85f ? new Color(.62f, 1f, .42f) : new Color(1f, .93f, .7f));
        pair.Material.SetShaderParameter("slit", levelPupil ? 1f : 0f);
        pair.Material.SetShaderParameter("open", 0f);
        pair.Material.SetShaderParameter("shine", EyeOwnGlow);
        pair.Root.Visible = true;
    }

    // ---- Things at the edge of the light --------------------------------------------------

    /// <summary>A dark shape leaning out from behind a trunk ahead. It withdraws the moment the beam finds it.</summary>
    private void UpdateLurker(FirstPersonController player, float progress, float fraction, double time, float delta)
    {
        if (_accessibility.ReducedMotion || _nightmareSilence) return;
        var camera = GetViewport().GetCamera3D();
        if (camera is null) return;
        if (_lurkerAge < 0f)
        {
            if (fraction < .3f || time < _lurkerNext || progress > PrologueRouteLength - 30f) return;
            _lurkerNext = time + _dreadRng.RandfRange(15f, 24f);
            if (_lurker is null || !GodotObject.IsInstanceValid(_lurker))
            {
                _lurker = new ProloguePresence { Name = "PrologueLurker" };
                AddChild(_lurker);
            }
            var side = _dreadRng.Randf() < .5f ? -1f : 1f;
            var at = PrologueRoutePoint(progress + _dreadRng.RandfRange(10f, 14f), side * _dreadRng.RandfRange(1.9f, 2.7f));
            _lurker.Position = at;
            _lurker.Scale = new Vector3(1.1f, 1.55f, 1.1f);
            _lurker.Visible = true;
            _lurker.SetVeil(0f, 0f);
            _lurkerAway = ToGlobal(at) - ToGlobal(PrologueRoutePoint(progress + 12f, 0f));
            _lurkerAway = new Vector3(_lurkerAway.X, 0f, _lurkerAway.Z).Normalized();
            _lurkerAge = 0f;
            _lurkerStare = 0f;
            _lurkerLeaving = 0f;
            return;
        }
        if (_lurker is not { } lurker || !GodotObject.IsInstanceValid(lurker)) { _lurkerAge = -1f; return; }
        _lurkerAge += delta;
        var to = lurker.GlobalPosition + Vector3.Up * 1.4f - camera.GlobalPosition;
        var distance = to.Length();
        var facing = new Vector3(camera.GlobalPosition.X, lurker.GlobalPosition.Y, camera.GlobalPosition.Z);
        if (facing.DistanceSquaredTo(lurker.GlobalPosition) > .05f) lurker.LookAt(facing, Vector3.Up, true);
        if (_lurkerLeaving <= 0f)
        {
            // It sways, a little out, a little back.
            lurker.SetVeil(Mathf.Min(_lurkerAge / .7f, 1f) * .8f, _lurkerAge * 2.5f);
            _lurkerStare = (-camera.GlobalBasis.Z).Dot(to / Mathf.Max(distance, .01f)) > .95f ? _lurkerStare + delta : 0f;
            if (_lurkerStare > .22f || distance < 5.5f || _lurkerAge > 10f)
            {
                _lurkerLeaving = .001f;
                UiFoley.PlayWorld(this, lurker.GlobalPosition + Vector3.Up, "forest/brush_rustle", -6f, 30f, 4f);
            }
            return;
        }
        _lurkerLeaving += delta;
        lurker.GlobalPosition += _lurkerAway * delta * 8f;
        lurker.SetVeil(Mathf.Max(0f, .8f * (1f - _lurkerLeaving / .4f)), _lurkerAge * 9f);
        if (_lurkerLeaving >= .4f)
        {
            lurker.Visible = false;
            _lurkerAge = -1f;
        }
    }

    /// <summary>Snow lets go of a bough just ahead: the first, harmless start.</summary>
    private void SnowFallsFromABough(float progress)
    {
        var at = ToGlobal(PrologueRoutePoint(progress + _dreadRng.RandfRange(6f, 8.5f), _dreadRng.RandfRange(-1.4f, 1.4f), 5.5f));
        ShedBoughSnow(at, -4f);
    }

    private void ShedBoughSnow(Vector3 at, float volumeDb)
    {
        UiFoley.PlayWorld(this, at, "forest/brush_rustle", volumeDb, 30f, 5f);
        if (_accessibility.ReducedMotion || !VillageSeason.Winter) return;
        var flakes = new CpuParticles3D
        {
            Name = "PrologueSnowFall",
            Amount = 90, Lifetime = 1.7f, OneShot = true, Explosiveness = .75f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(.7f, .25f, .7f),
            Direction = Vector3.Down, Spread = 25f,
            InitialVelocityMin = .6f, InitialVelocityMax = 2.4f,
            Gravity = new Vector3(0f, -5.5f, 0f),
            ScaleAmountMin = .5f, ScaleAmountMax = 1.4f,
            Mesh = new QuadMesh
            {
                Size = new Vector2(.09f, .09f),
                Material = new StandardMaterial3D
                {
                    AlbedoColor = new Color(.9f, .94f, 1f),
                    AlbedoTexture = SoftDot(),
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
                    Roughness = 1f
                }
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(flakes);
        flakes.GlobalPosition = at;
        flakes.Emitting = true;
        GetTree().CreateTimer(3.5).Timeout += () => { if (GodotObject.IsInstanceValid(flakes)) flakes.QueueFree(); };
    }

    private void KickTrailPowder(Vector3 worldPoint, Vector3 worldDirection)
    {
        if (_trailSnow is not { } snow || !VillageSeason.Winter) return;

        // A low fan of fine powder under the larger, torch-lit crystals.
        Spray(false);
        Spray(true);
        void Spray(bool fine)
        {
            var puff = new CpuParticles3D
            {
                Name = "RunnerPowder", TopLevel = true, LocalCoords = false,
                ProcessMode = Node.ProcessModeEnum.Pausable, OneShot = true, Emitting = false,
                Mesh = fine ? WinterParticleSurfaces.Snow(.34f, .19f) : snow.Mesh,
                Color = fine ? new Color("7898ba") : Colors.White, ColorRamp = snow.ColorRamp,
                Amount = fine ? 16 : 48, Lifetime = fine ? .55 : .68,
                Explosiveness = .94f, LifetimeRandomness = .32f,
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
                EmissionBoxExtents = new(.11f, .025f, .11f), Spread = 33f,
                InitialVelocityMin = fine ? .65f : 1.65f, InitialVelocityMax = fine ? 2f : 4.2f,
                Gravity = new(0, fine ? -3.1f : -9.8f, 0), ScaleAmountMin = .72f, ScaleAmountMax = fine ? 1.6f : 2.6f,
                Direction = (Vector3.Up - worldDirection * (fine ? 1.3f : .65f)).Normalized(),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            snow.AddChild(puff);
            puff.Finished += puff.QueueFree;
            puff.GlobalPosition = worldPoint + Vector3.Up * .055f;
            puff.Emitting = true;
        }
    }

    /// <summary>Birds go up from a low bough and cross the gap above the path.</summary>
    internal sealed class CrowFlight
    {
        internal readonly Node3D Root = new() { Name = "PrologueCrows" };
        private readonly MultiMesh _body, _left, _right;

        internal CrowFlight(int count)
        {
            // Flight LOD from AmbientCrow's body and primary feather sections, in metres.
            // Loading the PackedScene for just these three parts would pull in the entire village kit.
            static ArrayMesh Part(int wing, params (float axis, float y, float height, float lo, float hi)[] rings)
            {
                using var surface = new SurfaceTool();
                surface.Begin(Mesh.PrimitiveType.Triangles);
                Vector3 Point(int row, int column)
                {
                    var (axis, y, height, lo, hi) = rings[row];
                    var angle = column * (Mathf.Tau / 8f);
                    var edge = Mathf.Lerp(lo, hi, .5f + .5f * Mathf.Cos(angle));
                    y += height * Mathf.Sin(angle);
                    return wing == 0 ? new Vector3(edge, y, axis) : new Vector3(axis * wing, y, edge);
                }
                for (var r = 1; r < rings.Length; r++)
                for (var j = 0; j < 8; j++)
                {
                    var a = Point(r - 1, j); var b = Point(r - 1, j + 1);
                    var c = Point(r, j + 1); var d = Point(r, j);
                    surface.AddVertex(a); surface.AddVertex(b); surface.AddVertex(c);
                    surface.AddVertex(a); surface.AddVertex(c); surface.AddVertex(d);
                }
                surface.GenerateNormals();
                return surface.Commit();
            }

            var plumage = new StandardMaterial3D { AlbedoColor = new Color("252a34"), Roughness = 1f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            MultiMesh Batch(Mesh mesh)
            {
                var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = mesh, InstanceCount = count, VisibleInstanceCount = 0 };
                Root.AddChild(new MultiMeshInstance3D { Multimesh = batch, MaterialOverride = plumage,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
                return batch;
            }
            _body = Batch(Part(0, (-.275f, 0, .003f, -.014f, .014f), (-.255f, .005f, .003f, -.068f, .068f),
                (-.155f, .009f, .017f, -.023f, .023f), (-.083f, .004f, .045f, -.056f, .056f),
                (.012f, 0, .070f, -.083f, .083f), (.098f, .005f, .051f, -.053f, .053f),
                (.142f, .020f, .043f, -.045f, .045f), (.166f, .017f, .025f, -.029f, .029f),
                (.235f, .003f, .002f, -.002f, .002f)));
            MultiMesh Wing(int sign) => Batch(Part(sign, (-.051f, -.005f, .015f, -.051f, .051f),
                (.025f, .002f, .020f, -.124f, .064f), (.106f, .032f, .016f, -.141f, .101f),
                (.202f, -.008f, .010f, -.146f, .086f), (.275f, -.025f, .005f, -.103f, .076f),
                (.322f, -.023f, .002f, -.026f, .039f)));
            _left = Wing(-1);
            _right = Wing(1);
        }

        internal void Show(int count)
        {
            if (_body.VisibleInstanceCount != count)
                _body.VisibleInstanceCount = _left.VisibleInstanceCount = _right.VisibleInstanceCount = count;
        }

        internal void Pose(int i, Transform3D pose, float flap, float fold = 0f)
        {
            _body.SetInstanceTransform(i, pose);
            var wing = new Basis(Vector3.Up, fold) * new Basis(Vector3.Back, flap);
            _right.SetInstanceTransform(i, pose * new Transform3D(wing, new Vector3(.066f, .022f, .02f)));
            wing = new Basis(Vector3.Up, -fold) * new Basis(Vector3.Back, -flap);
            _left.SetInstanceTransform(i, pose * new Transform3D(wing, new Vector3(-.066f, .022f, .02f)));
        }
    }

    private async void BirdsBreakCover(float progress, float side = 0f)
    {
        if (side == 0f) side = _dreadRng.Randf() < .5f ? -1f : 1f;
        var bend = progress + 5.8f;
        var origin = PrologueRoutePoint(bend, side * 1.8f, 1.08f);
        var from = ToGlobal(origin);
        PlayNightmareSample(DreadCrowsStream, from, -6f, 80f, 10f);
        UiFoley.PlayWorld(this, from, "forest/branch_crack", -6f, 50f, 6f);
        if (_accessibility.ReducedMotion) return;

        float[] perches = [-1.2f, .25f, 1.4f, -.5f, .9f, 2.1f, .2f];
        var birds = new CrowFlight(perches.Length);
        var flock = birds.Root;
        flock.Position = origin;
        var across = (PrologueRoutePoint(bend, 0f) - origin).Slide(Vector3.Up).Normalized();
        var forward = across.Cross(Vector3.Up) * side;
        var session = _nightmareSession;
        AddChild(flock);
        var elapsed = 0f;
        while (elapsed < 3.6f && GodotObject.IsInstanceValid(this) && IsInsideTree()
               && GodotObject.IsInstanceValid(flock) && ReferenceEquals(session, _nightmareSession)
               && _nightmareMoodApplied && !_accessibility.ReducedMotion)
        {
            var airborne = Math.Min(perches.Length, 1 + (int)(elapsed / .105f));
            for (var i = 0; i < airborne; i++)
            {
                var t = elapsed - i * .105f;
                var phase = t * (22f + (i * 3) % 7) + i * 2.4f;
                var velocity = across * (3.6f + i * .14f) + forward * (1.65f + i % 3 * .35f);
                var position = forward * perches[i] + velocity * t
                    + Vector3.Up * (.16f * (i % 4 - 1) + t * (1.25f + t * .95f) + .045f * Mathf.Sin(phase));
                var pose = new Transform3D(Basis.LookingAt(-velocity - Vector3.Up * (1.25f + 1.9f * t), Vector3.Up), position);
                var flap = .13f + .92f * Mathf.Sin(phase);
                birds.Pose(i, pose, flap);
            }
            birds.Show(airborne);
            do
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            } while (GodotObject.IsInstanceValid(this) && IsInsideTree() && _nightmareMoodApplied
                     && ReferenceEquals(session, _nightmareSession) && ProloguePresentationPaused());
            if (GodotObject.IsInstanceValid(this) && IsInsideTree()) elapsed += (float)GetProcessDeltaTime();
        }
        if (GodotObject.IsInstanceValid(flock)) flock.QueueFree();
    }

    /// <summary>Something tall crosses the trail at the edge of the torch beam.</summary>
    private async void RunAcrossTrail(FirstPersonController player, float progress, float ahead = 14f)
    {
        var from = ToGlobal(PrologueRoutePoint(Math.Min(progress + ahead, PrologueRouteLength - 6f), -7f, 0f));
        var to = ToGlobal(PrologueRoutePoint(Math.Min(progress + ahead + 2f, PrologueRouteLength - 4f), 7f, 0f));
        var rush = UiFoley.PlayWorld(this, from + Vector3.Up, "forest/runner_past", -10f, 50f, 8f);
        if (_accessibility.ReducedMotion) return;
        if (_dreadRunner is null || !GodotObject.IsInstanceValid(_dreadRunner))
        {
            _dreadRunner = new ProloguePresence { Name = "PrologueTrailRunner" };
            AddChild(_dreadRunner);
        }
        var runner = _dreadRunner;
        runner.Visible = true;
        runner.Scale = new Vector3(1.2f, 1.7f, 1.2f);
        var session = _nightmareSession;
        var elapsed = 0f;
        var seconds = ahead < 10f ? 1.24f : .85f;
        while (elapsed < seconds && GodotObject.IsInstanceValid(this) && IsInsideTree()
               && GodotObject.IsInstanceValid(runner) && ReferenceEquals(session, _nightmareSession))
        {
            var t = elapsed / seconds;
            runner.GlobalPosition = from.Lerp(to, t);
            if (rush is not null && GodotObject.IsInstanceValid(rush))
                rush.GlobalPosition = runner.GlobalPosition + Vector3.Up;
            runner.SetVeil(.9f * Mathf.Sin(t * Mathf.Pi), elapsed * 9f);
            if (GodotObject.IsInstanceValid(player))
                runner.LookAt(new Vector3(player.GlobalPosition.X, runner.GlobalPosition.Y, player.GlobalPosition.Z), Vector3.Up, true);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (GodotObject.IsInstanceValid(this) && IsInsideTree() && !ProloguePresentationPaused())
                elapsed += (float)GetProcessDeltaTime();
        }
        if (GodotObject.IsInstanceValid(runner)) runner.Visible = false;
    }

    internal static Texture2D? PrologueTextureSlot(string name, string? fallback)
    {
        var path = $"res://assets/textures/prologue/{name}.png";
        if (ResourceLoader.Exists(path)) return ResourceLoader.Load<Texture2D>(path);
        return fallback is not null && ResourceLoader.Exists(fallback) ? ResourceLoader.Load<Texture2D>(fallback) : null;
    }

    // Keep this instance separate from F14. No interaction target, work prop,
    // physics body, facial details or changes to the shared animation clips.
    private WatchSilhouette? _watch;
    private Node3D? _watchFigure => _watch?.Actor;
    private AnimationPlayer? _watchMotion => _watch?.Motion;
    private ShaderMaterial? _watchShade;
    private StandardMaterial3D? _footShade;
    private float _watchAge, _watchAgainAt;
    private bool _watchAhead, _watchCanAppear;
    private Vector3 _pursuitSource;

    // Both glimpses use the same body and gesture. Only the nightmare owns
    // a torch, a shadow-only pass, or any of the pursuit state.
    internal sealed class WatchSilhouette
    {
        internal readonly Node3D Actor;
        internal readonly MeshInstance3D Skin;
        internal readonly AnimationPlayer? Motion;
        private readonly Skeleton3D _rig;
        private readonly List<(string Part, int Bone, int Child, Vector3 Low, Vector3 Reach)> _joints = new();

        internal WatchSilhouette(string name)
        {
            Actor = LoadScene(ShuraleScenePath).Instantiate<Node3D>();
            Actor.Name = name;
            Actor.Visible = false;
            RequireDescendant<Node3D>(Actor, "ShuraleWorkBranch").Hide();
            RequireDescendant<MeshInstance3D>(Actor, "ShuraleBody_LOD0").Hide();
            Skin = RequireDescendant<MeshInstance3D>(Actor, "ShuraleBody_LOD1");
            Skin.Show();
            Skin.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
            _rig = Skin.GetNode<Skeleton3D>(Skin.Skeleton);
            // Release the working grip from the later scene. The torso folds
            // towards the listener first, the longer arm comes after it.
            void Limb(string start, string end, Vector3 low, Vector3? reach = null)
            {
                int bone = _rig.FindBone("mixamorig_" + start), child = _rig.FindBone("mixamorig_" + end);
                if (bone >= 0 && child >= 0) _joints.Add((start, bone, child, low, reach ?? low));
            }
            Limb("Spine", "Spine1", new(.07f, 1, -.1f), new(.38f, 1, -.69f));
            Limb("Neck", "Head", new(-.08f, 1, -.27f), new(-.52f, .8f, -.49f));
            Limb("LeftArm", "LeftForeArm", new(-.28f, -1, .08f));
            Limb("LeftForeArm", "LeftHand", new(-.12f, -1, -.4f));
            Limb("LeftHand", "LeftHandIndex1", new(-.16f, -1, -.14f));
            Limb("RightArm", "RightForeArm", new(.42f, -1, .12f), new(.58f, -.42f, -.86f));
            Limb("RightForeArm", "RightHand", new(.05f, -1, -.56f), new(-.07f, .16f, -1));
            Limb("RightHand", "RightHandIndex1", new(.18f, -1, -.17f), new(-.09f, -.41f, -.91f));
            foreach (var motion in Descendants<AnimationPlayer>(Actor))
            {
                Motion = motion;
                motion.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
                break;
            }
        }

        internal void Pose(float reach, float stoop = 0f)
        {
            if (Motion is not { } motion) return;
            var rig = _rig;
            // Sample the glance towards the listener, then adjust this instance only.
            motion.Seek((1 - reach) * motion.CurrentAnimationLength, true);
            var axes = rig.GlobalBasis.Inverse() * Actor.GlobalBasis;
            foreach (var joint in _joints)
            {
                var current = rig.GetBoneGlobalPose(joint.Child).Origin - rig.GetBoneGlobalPose(joint.Bone).Origin;
                var axis = rig.GetBoneGlobalPose(rig.GetBoneParent(joint.Bone)).Basis.Inverse();
                var direction = joint.Low.Lerp(joint.Reach, reach);
                // Fold under the lintel with both feet still planted in the prints.
                if (stoop > 0 && joint.Part == "Spine")
                    direction = direction.Lerp(new Vector3(.12f,1,-1.2f).Lerp(new(.20f,1,-1.38f),reach),stoop);
                if (stoop > 0 && joint.Part == "Neck")
                    direction = direction.Lerp(new Vector3(-.28f,.8f,-.65f).Lerp(new(-.37f,.78f,-.67f),reach),stoop);
                var target = axes * direction;
                var turn = new Quaternion((axis * current).Normalized(), (axis * target).Normalized());
                rig.SetBonePoseRotation(joint.Bone, (turn * rig.GetBonePoseRotation(joint.Bone)).Normalized());
            }
        }
    }

    private void EnsureWatchFigure()
    {
        if (_watchFigure is not null || DisplayServer.GetName() == "headless") return;
        _watch = new WatchSilhouette("InTheTrees");
        var actor = _watch.Actor;
        var skin = _watch.Skin;
        _watchShade = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode unshaded, depth_prepass_alpha;
            uniform float density = 0.0;
            uniform vec4 back_light = vec4(0.0);
            uniform vec3 sky_light = vec3(0.0);
            varying vec3 local;
            void vertex(){ local = VERTEX; }
            void fragment() {
                float edge = pow(1.0-clamp(dot(NORMAL,VIEW),0.0,1.0),3.0);
                float ragged = 0.12*sin(local.x*35.+local.y*4.) + 0.07*sin(local.z*26.-local.x*53.);
                float grain = smoothstep(-.16,.19,density-.08+ragged);
                bool doorway = sky_light.y > 0.;
                ALBEDO = vec3(.0013,.0025,.004)+edge*vec3(.029,.048,.081)*(doorway ? .32 : 1.);
                if (doorway) {
                    vec3 world_normal = mat3(INV_VIEW_MATRIX) * NORMAL;
                    float sky = smoothstep(-.06,.96,dot(world_normal,sky_light));
                    float height = (INV_VIEW_MATRIX * vec4(VERTEX,1.)).y - back_light.y;
                    ALBEDO += vec3(.012,.024,.044) * sky * (.25+.75*smoothstep(-.4,.15,height));
                }
                if (back_light.w > 0.) {
                    vec3 light_dir = normalize((VIEW_MATRIX * back_light).xyz - VERTEX);
                    float rim = sqrt(edge) * smoothstep(-.68,.22,dot(NORMAL,light_dir));
                    ALBEDO += vec3(.10,.055,.018) * rim * smoothstep(.7,.96,-dot(VIEW,light_dir)) * (doorway ? .36 : 1.);
                }
                ALPHA = density * grain;
            }
            """ } };
        skin.MaterialOverride = _watchShade;
        _footShade = new StandardMaterial3D
        {
            AlbedoTexture = SoftDot(), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        var imprint = new PlaneMesh { Size = new Vector2(.39f, .63f), Material = _footShade };
        foreach (var side in new[] { -.29f, .29f })
            actor.AddChild(new MeshInstance3D
            {
                Mesh = imprint, Position = new Vector3(side, .122f, -.04f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        AddChild(actor);
    }

    private void ShowWatchFigure(Vector3 at, Vector3 eye, bool ahead)
    {
        if (_watchFigure is not { } actor) return;
        actor.Position = at - Vector3.Up * .09f;
        actor.LookAt(new Vector3(eye.X, actor.GlobalPosition.Y, eye.Z), Vector3.Up);
        _watchAge = 0;
        _watchAhead = ahead;
        _watchShade!.SetShaderParameter("density", 0f);
        var source = ahead && _pursuitLights is { } car
            ? car.ToGlobal(new Vector3(0, .784f, -1.79f)) : _doorSpill?.GlobalPosition;
        _watchShade.SetShaderParameter("back_light", source is { } light
            ? new Vector4(light.X, light.Y, light.Z, 1) : Vector4.Zero);
        _watchShade.SetShaderParameter("sky_light", _doorSpill is { } spill
            ? spill.GlobalBasis * new Vector3(.73f, .65f, -.21f) : Vector3.Zero);
        _footShade!.AlbedoColor = Colors.Transparent;
        _watchMotion?.Play("noticed");
        actor.Show();
    }

    private void PoseWatchFigure(float age, float stoop = 0f) =>
        _watch?.Pose(_accessibility.ReducedMotion ? .64f : Mathf.SmoothStep(.32f, .89f, age), stoop);

    private bool TickWatchFigure(float p, float left, float dt)
    {
        if (_watchFigure is not { } actor || GetViewport().GetCamera3D() is not { } camera) return false;
        var eye = camera.GlobalPosition;
        var fwd = -camera.GlobalBasis.Z;
        var rear = PrologueRoutePoint(p - Mathf.Max(_pursuitGap, 4.2f), _pursuitOffset * .58f);
        float gaze = fwd.Dot(eye.DirectionTo(ToGlobal(rear + Vector3.Up * 1.56f)));
        if (gaze < .05f && p >= _watchAgainAt) _watchCanAppear = true;
        if (!actor.Visible && _watchCanAppear && _pursuitAge > 1.3f && gaze > .5f && left > 35)
        {
            _watchCanAppear = false;
            _watchAgainAt = p + 19;
            ShowWatchFigure(rear, eye, false);
        }
        if (!actor.Visible) return false;
        _watchAge += dt;
        var chest = actor.GlobalPosition + Vector3.Up * 1.48f;
        float distance = eye.DistanceTo(chest);
        // Once noticed, it plants its feet. It never slides along with the camera.
        float hold = _watchAhead ? 1.07f : .9f;
        float dissolve = 1 - Mathf.SmoothStep(hold, hold + .33f, _watchAge);
        float approach = Mathf.SmoothStep(2f, 3.6f, distance);
        if (dissolve <= 0 || approach <= 0 || fwd.Dot(eye.DirectionTo(chest)) < 0)
        {
            actor.Hide();
            return false;
        }
        float reveal = Mathf.SmoothStep(0, .21f, _watchAge);
        PoseWatchFigure(_watchAge);
        var density = reveal * dissolve * approach;
        _watchShade!.SetShaderParameter("density", density);
        _footShade!.AlbedoColor = new Color(.002f, .005f, .012f, .52f * density);
        return true;
    }

    private bool _pursuitActive;
    private float _pursuitStepIn;
    private float _pursuitSide;
    private float _pursuitAge;
    private float _pursuitGap;
    private float _pursuitProgress;
    private float _pursuitSnag;
    private float _roadBest, _roadWait;
    private float _offTrailWait;
    private bool _offTrailCuePlayed;
    private float _pursuitRearm;
    private float _pursuitOffset;
    private int _pursuitStep;
    private int _pursuitOverrun;
    private float _listeningTime;
    private bool _heardBreath;
    private Vector3 _lastFootfall;
    private Node3D? _pursuitLights;
    // Impacts in forest/runner_past.wav. The fifth falls on the trail centre.
    private static readonly float[] PassingStrikes = { .222f, .444f, .649f, .851f, 1.065f, 1.269f, 1.469f, 1.677f, 1.905f };
    private AudioStreamPlayer3D? _passingSound;
    private float _passingAge = -1f;
    private int _passingFoot;
    private Vector3 _passingCentre;
    private Vector3 _passingDirection;
    private Vector2 _fallOffsets;
    private Tween? _grabTween;

    private void ResetPursuit()
    {
        _pursuitActive = false;
        _watchAgainAt = 0;
        _watchCanAppear = true;
        _pursuitAge = _pursuitSnag = _pursuitRearm = 0f;
        _roadWait = 0;
        _offTrailWait = 0f;
        _offTrailCuePlayed = false;
        _pursuitGap = 8.5f;
        _pursuitOffset = -2f;
        _heardBreath = false;
        _listeningTime = 0;
        _pursuitStepIn = .36f;
        _pursuitStep = _pursuitOverrun = 0;
        _pursuitSide = -1f;
        if (_pursuitLights is { } lights && GodotObject.IsInstanceValid(lights)) lights.QueueFree();
        _pursuitLights = null;
        if (_passingSound is { } pass && GodotObject.IsInstanceValid(pass)) pass.QueueFree();
        _passingSound = null;
        _passingAge = -1f;
    }

    // Only metres gained down the trail count. Turning the camera or sprinting
    // against a tree buys no distance. A missed grab gives the player a head start.
    private float AdvancePursuer(FirstPersonController player, float p, float dt)
    {
        _pursuitAge += dt;
        // Render frames can outnumber physics steps. Preserve the whole step
        // even when a short frame receives two ticks of movement.
        var gain = Mathf.Clamp(p - _pursuitProgress, -1f, 1f);
        _pursuitProgress = p;
        _pursuitSnag = Mathf.Max(0f, _pursuitSnag - dt);
        var closing = _pursuitAge < 1.35f ? 0f : _pursuitSnag > 0f ? -3.2f : 2.95f;
        _pursuitGap = Mathf.Clamp(_pursuitGap + gain - closing * dt, 1.12f, 10f);
        var pressure = 1f - Mathf.SmoothStep(1.1f, 10f, _pursuitGap);
        _pursuitOffset = Mathf.MoveToward(_pursuitOffset,
            _pursuitSide * Mathf.Lerp(2.2f, .32f, pressure), dt * 2.5f);
        var at = PrologueRoutePoint(p - _pursuitGap, _pursuitOffset);
        // Follow a sidestep near contact, without leaving the ground or snapping across the lane.
        var local = ToLocal(player.GlobalPosition);
        var across = local - PrologueRoutePoint(p, 0f);
        at += across.Slide(Vector3.Up) * pressure;
        at.Y = ForestGroundHeight(at.X, at.Z);
        _pursuitSource = ToGlobal(at);
        if (TickWatchFigure(p, PrologueRouteLength - p, dt))
        {
            _pursuitSource = _watchFigure!.GlobalPosition;
            _pursuitStepIn = .18f;
            return pressure;
        }

        // One tug per encounter, never a repeated penalty for standing still.
        // No camera override, input lock, health loss or checkpoint reload.
        if (_pursuitGap <= 1.2f && p >= _pursuitRearm && _pursuitSnag <= 0f)
        {
            _pursuitRearm = p + 12f;
            _pursuitSnag = 1.55f;
            var shoulder = _pursuitSource + Vector3.Up * 1.42f;
            // At the shoulder both sources are closer than their reference
            // distance. Leave room for the heartbeat and the footfall underneath.
            var pull = UiFoley.PlayWorld(this, shoulder, "forest/rush_close", -7f, 12f, 1.4f);
            if (pull is not null) pull.MaxDb = -7f;
            var coat = UiFoley.PlayWorld(this, player.GlobalPosition + Vector3.Up, "forest/brush_rustle", -10f, 8f, .8f);
            if (coat is not null) coat.MaxDb = -10f;
            if (!_accessibility.ReducedMotion) _torchFailure = .38f;
        }
        if (_pursuitSnag > 1.22f) player.HoldPaceScale(.58f);
        return pressure;
    }

    // Lower boughs shared by WinterPine_LOD0 and LOD1, in the mesh's own space.
    private static readonly Vector3[] TrailPineBoughs =
    [
        new(.1704f, .3665f, -.0543f), new(.0099f, .3435f, .135f),
        new(-.091f, .3232f, .1065f), new(-.1109f, .3471f, .0625f),
        new(-.0904f, .3181f, -.0966f), new(-.0049f, .3197f, -.1494f),
        new(.0947f, .3476f, -.1253f)
    ];

    private void TickOffTrailCue(float progress, float lateral, float dt)
    {
        if (lateral < 2f) _offTrailCuePlayed = false;
        if (lateral <= 4f || _offTrailCuePlayed)
        {
            _offTrailWait = 0f;
            return;
        }
        _offTrailWait += dt;
        if (_offTrailWait < 3f || _watchFigure is { Visible: true } || _pursuitSnag > 0f) return;
        // Search only on a sustained detour. If no pine reaches the next
        // few prints, try again a second later rather than rustling empty air.
        _offTrailWait = 2f;
        var aim = PrologueRoutePoint(progress + 4.5f, 0f);
        var best = 3f * 3f;
        Vector3? source = null;
        foreach (var cell in _thicketBatchCells)
        {
            if (cell.MeshKey != "PineLod0" || cell.Instance is null) continue;
            foreach (var pine in cell.InstanceTransforms)
            {
                var trunkGap = (cell.Origin + pine.Origin - aim).Slide(Vector3.Up).LengthSquared();
                if (trunkGap > 8f * 8f) continue;
                foreach (var bough in TrailPineBoughs)
                {
                    var point = cell.Origin + pine * bough;
                    var gap = (point - aim).Slide(Vector3.Up).LengthSquared();
                    if (gap >= best || gap >= trunkGap) continue;
                    best = gap;
                    source = point;
                }
            }
        }
        if (source is not { } branch) return;
        _offTrailCuePlayed = true;
        ShedBoughSnow(ToGlobal(branch), -8f);
    }

    private void TickPursuit(FirstPersonController player, double delta)
    {
        if (_nightmareClimax || ProloguePresentationPaused()) return;
        var local = ToLocal(player.GlobalPosition);
        var (p, lateral) = PrologueRouteProgress(new Vector2(local.X, local.Z));
        var left = PrologueRouteLength - p;
        if (_dreadFired[13]) return;
        var dt = (float)delta;
        if (!_pursuitActive)
        {
            _pursuitActive = true;
            _roadBest = _pursuitProgress = p;
            HideDreadActors();
            // A save near the road has already passed these crossings.
            _dreadFired[14] = _dreadFired[9] = left < 88f;
            _dreadFired[10] = left < 46f;
            _pursuitSide = _dreadFired[9] && !_dreadFired[10] ? 1f : -1f;
            _pursuitStepIn = .36f;
            StartNightmareSound(ref _dreadHeart, DreadHeartStream);
        }
        var pressure = AdvancePursuer(player, p, dt);
        if (_dreadHeart is { } pulse && GodotObject.IsInstanceValid(pulse))
            pulse.VolumeDb = Mathf.MoveToward(pulse.VolumeDb, Mathf.Lerp(-23f, -9f, pressure), 14f * Mathf.Min(dt, .1f));

        if (DreadFire(5, !_dreadFired[9] && left > 99f && p > _roadBest + .4f))
        {
            RunAcrossTrail(player, p, 8f);
            UiFoley.PlayWorld(this, ToGlobal(PrologueRoutePoint(p - 4f, -5f, 1f)),
                "forest/branch_crack", -3f, 26f, 6f);
        }
        if (DreadFire(9, left < 88f) || DreadFire(10, left < 46f))
        {
            _pursuitSide *= -1f;
            _passingCentre = PrologueRoutePoint(p + 10f, 0f);
            var forward = (PrologueRoutePoint(p + 14f, 0f) - PrologueRoutePoint(p + 5f, 0f)).Slide(Vector3.Up).Normalized();
            _passingDirection = (forward.Cross(Vector3.Up) * _pursuitSide + forward * .22f).Normalized();
            _passingAge = 0f;
            _passingFoot = 0;
            _passingSound = UiFoley.PlayWorld(this, PassingPoint(0f) + Vector3.Up, "forest/runner_past", -4f, 28f, 6f);
        }
        if (_passingAge is >= 0f and < 2.4f)
        {
            _passingAge += dt;
            if (_passingSound is { } pass && GodotObject.IsInstanceValid(pass))
                pass.GlobalPosition = PassingPoint(_passingAge) + Vector3.Up;
            while (_passingFoot < PassingStrikes.Length && _passingAge >= PassingStrikes[_passingFoot])
            {
                var foot = PassingPoint(PassingStrikes[_passingFoot], (_passingFoot % 2 == 0 ? 1f : -1f) * .11f);
                KickTrailPowder(foot, GlobalBasis * _passingDirection);
                _passingFoot++;
            }
            if (DreadFire(14, _passingAge >= 1.47f)) BirdsBreakCover(p, _pursuitSide);
        }

        Vector3 PassingPoint(float time, float offset = 0f)
        {
            var point = _passingCentre + _passingDirection * ((time - PassingStrikes[4]) * 9f)
                + _passingDirection.Cross(Vector3.Up) * offset;
            point.Y = ForestGroundHeight(point.X, point.Z);
            return ToGlobal(point);
        }

        // Hand the last approach to the passing footsteps, headlamps and voice.
        if (left > 46f && !_dreadFired[10]) TickOffTrailCue(p, lateral, dt);

        // If we lose the trail or stop to look behind us, a single call from
        // the parked car gives us a bearing. No reminder on an uninterrupted run.
        if (p > _roadBest + 1f)
        {
            _roadBest = p;
            _roadWait = 0;
        }
        else _roadWait += dt;
        if (DreadFire(16, !_dreadFired[11] && left > 78f && _roadWait > 6.2f))
            SoundRoadHorn(this, RoadSignalPoint() + Vector3.Up * .8f, distant: true);

        if (DreadFire(11, left < 65f)) SignalFromRoad();
        // On Continue, wait for a step towards the car before spending the one glimpse.
        if (left < 33f && left > 16f && !_dreadFired[15]
            && GetViewport().GetCamera3D() is { } view
            && _pursuitLights is { } car
            && player.Velocity.Dot(player.GlobalPosition.DirectionTo(car.GlobalPosition)) > .55f
            && DreadFire(15, -view.GlobalBasis.Z.Dot(view.GlobalPosition.DirectionTo(car.GlobalPosition)) > .86f))
        {
            var ahead = ToLocal(view.GlobalPosition).Lerp(car.Position, .45f);
            ahead.Y = ForestGroundHeight(ahead.X, ahead.Z);
            ShowWatchFigure(ahead, view.GlobalPosition, true);
            UiFoley.PlayWorld(this, ToGlobal(ahead + Vector3.Up * 1.35f),
                "forest/brush_rustle", -5f, 28f, 8f);
        }
        if (DreadFire(12, left < 27f))
        {
            PlayPrologueForestVoice(new Vector2(PrologueF03.X, PrologueF03.Z), "forest-come-here", -3f, 48f);
            if (_accessibility.Subtitles)
                player.ShowRemark(string.Empty, _accessibility.AudioDescriptions
                    ? "[Голос со стороны дороги] «Айдар. Кил монда…» (Иди сюда…)"
                    : "«Айдар. Кил монда…» (Иди сюда…)");
            else if (_accessibility.AudioDescriptions)
                player.ShowRemark(string.Empty, "[С дороги зовут Айдара подойти]");
        }
        if (DreadFire(13, left < 11f))
        {
            _nightmareSilence = true;
            HideDreadActors();
            ForestAir()?.SetForestHush(true);
            StopNightmareSound(ref _dreadHeart, .28);
            StopNightmareSound(ref _dreadDrone, .38);
        }
        if (_dreadFired[13] || _watchFigure is { Visible: true }) return;

        var speed = new Vector2(player.Velocity.X, player.Velocity.Z).Length();
        var moving = speed > .34f;
        if (moving || _pursuitGap > 1.25f)
        {
            _pursuitOverrun = 2;
            _listeningTime = 0;
        }
        else if (!_heardBreath && _pursuitStep >= 4 && _pursuitOverrun == 0 && left > 18)
        {
            // The last step fixes the source in the world. Turning doesn't drag it round the listener.
            _listeningTime += dt;
            if (_listeningTime > .95f)
            {
                _heardBreath = true;
                var ear = player.GlobalPosition + Vector3.Up * 1.54f;
                var source = ear + ear.DirectionTo(_lastFootfall + Vector3.Up * 1.4f) * 1.15f;
                var breath = UiFoley.PlayWorld(this, source, "forest/gasp", -10, 5, 1);
                if (breath is not null) breath.PitchScale = .71f;
            }
        }
        if (_pursuitOverrun == 0 || (_pursuitStepIn -= dt) > 0) return;
        if (!moving) _pursuitOverrun--;
        _pursuitStepIn = (player.IsSprinting ? .34f : .52f) - .105f * pressure + _dreadRng.RandfRange(-.025f, .025f);
        var at = _pursuitSource + Vector3.Up * .14f
            + _pursuitSource.DirectionTo(player.GlobalPosition).Cross(Vector3.Up).Normalized()
            * (_pursuitStep % 2 == 0 ? .19f : -.19f);
        _lastFootfall = at;
        // The pursuer walks in the pressed trail. Cap the crunch when the
        // source is closer than its five-metre reference distance.
        var surface = VillageSeason.Winter ? "snow_packed" : "grass";
        var sample = $"res://assets/audio/act1/footsteps/step_{surface}_0{_pursuitStep++ % 3}.wav";
        var step = PlayNightmareSample(sample, at, Mathf.Lerp(-7f, -2f, pressure), 26f, 5f);
        if (step is not null)
        {
            step.PitchScale = _dreadRng.RandfRange(.79f, .93f);
            if (VillageSeason.Winter) step.MaxDb = -4f;
        }
    }

    private static Vector3 RoadDirection => (PrologueF03 - PrologueF02).Slide(Vector3.Up).Normalized();

    private Vector3 RoadSignalPoint()
    {
        var at = PrologueF03 + RoadDirection * 4.8f;
        at.Y = ForestGroundHeight(at.X, at.Z);
        return at;
    }

    private void SignalFromRoad()
    {
        var lights = new Node3D
        {
            Name = "RoadSignal", Position = RoadSignalPoint(), Basis = Basis.LookingAt(-RoadDirection, Vector3.Up)
        };
        AddChild(lights);
        _pursuitLights = lights;
        if (DisplayServer.GetName() != "headless" && ResourceLoader.Exists(VehicleVisualFactory.NivaModelPath))
        {
            try { BuildPrologueNiva(lights); }
            catch (Exception e) { GD.PushWarning($"Road silhouette unavailable: {e.Message}"); }
        }
        // The car already has two UV-mapped reflectors. Illuminate the lenses
        // themselves, retaining the grille and the gap between the lamps.
        var body = lights.GetNodeOrNull<MeshInstance3D>("NivaBody");
        if (body is not null && body.HasMeta("NivaHeadlamps")
            && body.GetSurfaceOverrideMaterial(body.GetMeta("NivaHeadlamps").AsInt32()) is StandardMaterial3D optics)
        {
            optics.EmissionEnabled = true;
            optics.EmissionEnergyMultiplier = 4.4f;
        }
        var glow = SoftDot();
        // The headlights face away from the axles. Contact under the chassis
        // must still read against the blue snow when the torch points down.
        var contact = new StandardMaterial3D
        {
            AlbedoTexture = glow, AlbedoColor = new Color(.01f,.016f,.027f,.85f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        void Shade(float x,float z,Vector2 size)
        {
            var point = lights.Position+lights.Basis*new Vector3(x,0,z);
            point.Y = ForestGroundHeight(point.X,point.Z)+.022f;
            lights.AddChild(new MeshInstance3D
            {
                Position = lights.Transform.AffineInverse()*point,
                Mesh = new PlaneMesh { Size=size,Material=contact },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        Shade(0,0,new(3.24f,5.42f));
        foreach (float x in new[]{-.78f,.78f})
        foreach (float z in new[]{-1.18f,1.10f}) Shade(x,z,new(.62f,.93f));
        if (VillageSeason.Winter)
            lights.AddChild(new OmniLight3D
            {
                Name = "SnowBounce", Position = new Vector3(0, .78f, -2.85f),
                LightColor = new Color("ffdfb4"), LightEnergy = .24f, LightSpecular = 0f,
                OmniRange = 2.3f, OmniAttenuation = .65f, ShadowEnabled = false
            });
        foreach (var side in new[] { -.623f, .623f })
        {
            var lamp = new SpotLight3D
            {
                Position = new Vector3(side, .784f, -1.79f), LightColor = new Color(1f, .82f, .54f),
                RotationDegrees = new Vector3(-3.3f, -Mathf.Sign(side) * 2.1f, 0f),
                SpotRange = 46f, SpotAngle = 25f, LightEnergy = 6f, SpotAttenuation = .65f, SpotAngleAttenuation = .74f,
                ShadowEnabled = !GraphicsQuality.Low, ShadowBias = .022f, ShadowNormalBias = .38f, ShadowBlur = .86f
            };
            lights.AddChild(lamp);
            if (side > 0) AddHeadlightMist(lights, lamp);
            lamp.AddChild(new Sprite3D
            {
                Texture = glow, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Modulate = new Color(1.65f, 1.37f, .95f, .34f), PixelSize = .39f / glow.GetWidth()
            });
        }
        SoundRoadHorn(lights, Vector3.Up * .8f, distant: false);
    }

    private static void SoundRoadHorn(Node3D parent, Vector3 offset, bool distant)
    {
        if (DisplayServer.GetName() == "headless") return;
        // Only the held note carries from far away. Up close we hear both taps.
        const int rate = 22050;
        var data = new byte[rate * 2];
        for (var i = 0; i < rate; i++)
        {
            var t = (double)i / rate;
            var second = distant || t >= .39;
            if (second && !distant) t -= .39;
            var edge = Math.Clamp(Math.Min(t, (second ? .49 : .17) - t) / .025, 0, 1);
            var phase = Math.Tau * t;
            var sample = (short)(11200 * edge * (Math.Sin(phase * 405) + Math.Sin(phase * 482)
                + .27 * Math.Sin(phase * 810) + .23 * Math.Sin(phase * 964)));
            data[i * 2] = (byte)(sample & 255);
            data[i * 2 + 1] = (byte)(sample >> 8);
        }
        var horn = new WorldFoleyPlayer
        {
            Name = "RoadHorn", Bus = AudioSettingsService.SfxBus, Position = offset,
            VolumeDb = distant ? -7f : -5f, MaxDistance = distant ? 240f : 150f,
            UnitSize = distant ? 65f : 38f, Stream = new AudioStreamWav
            {
                MixRate = rate, Format = AudioStreamWav.FormatEnum.Format16Bits, Data = data
            }
        };
        parent.AddChild(horn);
        horn.AddToGroup("world_foley");
        horn.Finished += horn.QueueFree;
        horn.RequestPlay(false);
    }

    private async Task<bool> RunDreadAttackAsync(FirstPersonController player, object session)
    {
        HideDreadActors();
        var camera = GetViewport().GetCamera3D();
        var eye = camera?.GlobalPosition ?? player.GlobalPosition + Vector3.Up * 1.6f;
        var right = camera?.GlobalBasis.X ?? Vector3.Right;
        var behind = camera?.GlobalBasis.Z ?? Vector3.Back;
        _torchOverride = 0f;
        UiFoley.PlayWorld(this, eye + behind * 1.6f - right * .6f, "forest/rush_close", -2f, 12f, 3f);
        if (!await NightmareWaitAsync(.32, session)) return false;
        // A grip at the shoulder, in the opposite ear to the rush. No reverse
        // shot: did the driver pull him out of the way, or did it catch up?
        var coat = UiFoley.PlayWorld(this, eye + right * .34f, "forest/brush_rustle", -12f, 8f, 2f);
        if (coat is not null) coat.MaxDb = -12f;
        var gasp = UiFoley.PlayWorld(this, eye, "forest/gasp", -8f, 10f, 3f);
        if (gasp is not null) gasp.MaxDb = -8f;
        if (!_accessibility.ReducedMotion && camera is not null && GodotObject.IsInstanceValid(camera))
        {
            _fallCamera = camera;
            _fallOffsets = new Vector2(camera.HOffset, camera.VOffset);
            _grabTween = camera.CreateTween().SetParallel();
            _grabTween.TweenProperty(camera, "h_offset", camera.HOffset + .18f, .16)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
            _grabTween.TweenProperty(camera, "v_offset", camera.VOffset - .48f, .26)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        }
        if (!await NightmareWaitAsync(.18, session)) return false;
        PrologueDreamCut.Show(GetTree(), fadeSeconds: .08, camera: _accessibility.ReducedMotion ? null : camera,
            signal: _pursuitLights, paused: ProloguePresentationPaused);
        UiFoley.PlayWorld(this, eye, "forest/body_fall", 1f, 10f, 4f);
        if (!await NightmareWaitAsync(.23, session)) return false;
        var ring = UiFoley.PlayWorld(this, eye, "forest/knockout_ring", -10f, 10f, 4f) as WorldFoleyPlayer;
        // A sound at the listener can otherwise reach the spatial gain ceiling.
        if (ring is not null) ring.MaxDb = -10f;
        try
        {
            if (!await NightmareWaitAsync(.45, session, ring)) return false;
            ReleaseFallCamera(player);
            PrologueVoice.StopSpatial(this);
            PrologueDreamCut.PlayVoiceMorph(GetTree());
            return await NightmareWaitAsync(.9, session, ring, voiceMorph: true);
        }
        finally
        {
            if (ring is not null && GodotObject.IsInstanceValid(ring) && !ring.IsQueuedForDeletion())
            {
                ring.Cancel();
                ring.QueueFree();
            }
        }
    }

    private void ReleaseFallCamera(FirstPersonController? player)
    {
        if (_grabTween is { } tween && tween.IsValid()) tween.Kill();
        _grabTween = null;
        if (_fallCamera is { } camera && GodotObject.IsInstanceValid(camera))
        {
            camera.HOffset = _fallOffsets.X;
            camera.VOffset = _fallOffsets.Y;
        }
        _fallCamera = null;
    }
}
