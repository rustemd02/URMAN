using Godot;

namespace Urman.Godot;

/// <summary>
/// Session-only immersion details around the driven Niva: winter exhaust
/// vapor, snow sliding off the roof when the car first pulls away, snow
/// carried into the driver's footwell, live dashboard lamps/backlight, and
/// the quiet tick of the cooling exhaust after shutdown. Presentation only:
/// no collision, no save or story state. Reads only public VehicleController
/// state (EngineRunning, Speed, TotalTravelMetres, ParkingBrake, Headlights) plus the
/// inside/outside flag handed to Tick.
///
/// Wiring: the node locates its VehicleController through the parent chain
/// and drives itself from _PhysicsProcess, so one line is enough --
///   root.AddChild(new VehicleImmersionDetails { Name = "ImmersionDetails" });
/// in VehicleVisualFactory.Niva(), or inside VehicleController.Configure after
/// AddChild(_visual.Root). Explicit owners may instead call
/// Initialize(vehicleRoot, vehicle) once and Tick(delta, inside) per tick;
/// the self-driven path then stops on its own.
/// </summary>
public partial class VehicleImmersionDetails : Node3D
{
    private const float StepMax = .05f;
    private const float TeleportDistance = 3f;
    private const float RoofSnowTriggerSpeed = 1f;
    private const float ColdVaporSeconds = 18f;
    private const float FootSnowMeltSeconds = 95f;
    private const float CoolingSeconds = 12f;
    private const int TickMixRate = 22050;
    private static readonly Vector3 ExhaustTip = new(-.419f, .39f, 2.014f);
    private static readonly Color FootSnowTint = new("a9b5b7");

    private VehicleController? _vehicle;
    private Node3D? _visual;
    private bool _initialized;
    private bool _externallyDriven;

    private CpuParticles3D? _vaporIdle;
    private CpuParticles3D? _vaporCold;
    private CpuParticles3D? _roofSnow;
    private MeshInstance3D? _footSnow;
    private StandardMaterial3D? _footSnowMaterial;
    private MeshInstance3D? _brakeLamp;
    private readonly List<StandardMaterial3D> _gaugeInk = new();
    private Label3D? _kmDrums, _tenthDrum;
    private int _lastTenths = -1;
    private AudioStreamPlayer3D? _tickAudio;
    private AudioStreamGeneratorPlayback? _tickPlayback;
    private Vector2[][] _tickBuffers = Array.Empty<Vector2[]>();
    private Vector2[] _silence = Array.Empty<Vector2>();
    private Vector2[] _pendingTick = Array.Empty<Vector2>();

    private bool _wasRunning;
    private bool _wasInside;
    private bool _roofSnowArmed = true;
    private bool _dashGlowOn;
    private float _engineOnSeconds;
    private float _melt;
    private float _footSnowAlpha;
    private float _footSnowWrittenMelt;
    private float _coolingLeft;
    private float _nextTick;
    private int _tickVariant;
    private int _pendingTickOffset;
    private uint _rng = 0x6d2b79f5u;
    private Vector3 _lastPosition = new(float.NaN, 0f, 0f);

    public override void _Ready()
    {
        SetMeta("presentationOnly", true);
        SetMeta("visualOnly", true);
        SetMeta("collisionOwner", "none");
        SetMeta("savePolicy", "session-only detail state; never serialized");
        SetProcess(false);
        if (_vehicle is null) LocateVehicle();
        // The visual parent is still adding children during _Ready. Build the
        // sibling presentation nodes on the existing first physics tick below.
    }

    public override void _ExitTree()
    {
        if (_tickAudio is not null && GodotObject.IsInstanceValid(_tickAudio))
        {
            _tickAudio.Stop();
            _tickAudio.Stream = null;
        }
        _tickPlayback = null;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_externallyDriven) return;
        if (_vehicle is null || !GodotObject.IsInstanceValid(_vehicle))
        {
            _vehicle = null;
            LocateVehicle();
            if (_vehicle is null) return;
        }
        if (!_initialized) Initialize(VisualRoot(), _vehicle);
        Update(delta, _vehicle.Driver is not null);
    }

    /// <summary>
    /// Builds the presentation nodes under the authored visual root. Idempotent
    /// and Niva-only; any other vehicle kind leaves the node inert.
    /// </summary>
    public void Initialize(Node3D vehicleRoot, VehicleController vehicle)
    {
        if (_initialized || vehicle is null) return;
        _initialized = true;
        if (vehicle.Definition is null || vehicle.Definition.Kind != VehicleKind.Niva) return;
        _vehicle = vehicle;
        _visual = vehicleRoot ?? this;
        BuildVapor();
        if (VillageSeason.Winter) BuildRoofSnow();
        BuildDash();
        BuildCoolingTicks();
        SetMeta("detailNodes", "vapor, roof snow, footwell snow, dash lamps, cooling ticks");
    }

    /// <summary>Owner-driven update; switches the node off its own physics tick.</summary>
    public void Tick(double delta, bool inside)
    {
        _externallyDriven = true;
        if (!_initialized)
        {
            if (_vehicle is null || !GodotObject.IsInstanceValid(_vehicle))
            {
                _vehicle = null;
                LocateVehicle();
            }
            if (_vehicle is not null) Initialize(VisualRoot(), _vehicle);
        }
        Update(delta, inside);
    }

    private void Update(double delta, bool inside)
    {
        var vehicle = _vehicle;
        if (!_initialized || vehicle is null || !GodotObject.IsInstanceValid(vehicle)) return;
        var dt = Mathf.Min((float)delta, StepMax);
        if (dt <= 0f) return;
        var position = vehicle.GlobalPosition;
        if (!float.IsNaN(_lastPosition.X)
            && new Vector2(position.X - _lastPosition.X, position.Z - _lastPosition.Z).LengthSquared()
                > TeleportDistance * TeleportDistance)
            ResetForSession(inside);
        _lastPosition = position;

        var running = vehicle.EngineRunning;
        if (_wasRunning && !running) BeginCooling();
        else if (!_wasRunning && running) StopCooling();
        _wasRunning = running;
        _engineOnSeconds = running ? _engineOnSeconds + dt : 0f;

        UpdateVapor(running);
        UpdateRoofSnow(Mathf.Abs(vehicle.Speed));
        UpdateFootSnow(dt, inside);
        UpdateDash(vehicle.ParkingBrake, vehicle.Headlights, vehicle.TotalTravelMetres);
        UpdateCooling(dt);
        _wasInside = inside;
    }

    private void ResetForSession(bool inside)
    {
        _roofSnowArmed = true;
        _melt = 0f;
        _wasRunning = false;
        _wasInside = inside;
        _engineOnSeconds = 0f;
        StopCooling();
    }

    private void LocateVehicle()
    {
        for (var node = GetParent(); node is not null; node = node.GetParent())
        {
            if (node is not VehicleController controller) continue;
            _vehicle = controller;
            return;
        }
    }

    private Node3D VisualRoot()
        => _vehicle?.GetNodeOrNull<Node3D>("VehicleVisual") ?? (Node3D?)_vehicle ?? this;

    private void UpdateVapor(bool running)
    {
        if (_vaporIdle is null || _vaporCold is null) return;
        SetEmitting(_vaporIdle, running);
        SetEmitting(_vaporCold, running && _engineOnSeconds < ColdVaporSeconds);
    }

    private static void SetEmitting(CpuParticles3D emitter, bool value)
    {
        // Attach queues AddChild during the first physics tick. Starting a
        // world-space emitter before then requests an invalid global pose.
        if (emitter.IsInsideTree() && emitter.Emitting != value) emitter.Emitting = value;
    }

    private void UpdateRoofSnow(float speed)
    {
        if (!_roofSnowArmed || _roofSnow is null || speed < RoofSnowTriggerSpeed
            || !_roofSnow.IsInsideTree()) return;
        _roofSnowArmed = false;
        _roofSnow.Emitting = true;
    }

    private void UpdateFootSnow(float dt, bool inside)
    {
        if (!VillageSeason.Winter) _melt = 0f;
        else if (inside && !_wasInside)
        {
            if (_footSnow is null) BuildFootSnow();
            _melt = 1f;
        }
        if (_footSnow is null || _footSnowMaterial is null) return;
        if (_melt <= 0f)
        {
            if (_footSnow.Visible) _footSnow.Visible = false;
            return;
        }
        _melt = Mathf.Max(0f, _melt - dt / FootSnowMeltSeconds);
        var alpha = .68f * Mathf.Min(1f, _melt * 1.5f);
        if (Mathf.Abs(alpha - _footSnowAlpha) > .01f)
        {
            _footSnowAlpha = alpha;
            _footSnowMaterial.AlbedoColor = new Color(FootSnowTint, alpha);
        }
        if (Mathf.Abs(_melt - _footSnowWrittenMelt) > .01f)
        {
            _footSnowWrittenMelt = _melt;
            // Settle into the grooves without sliding the two tracks together.
            _footSnow.Scale = new Vector3(1f, .2f + .8f * _melt, 1f);
        }
        if (!_footSnow.Visible) _footSnow.Visible = true;
    }

    private void UpdateDash(bool parkingBrake, bool headlights, float travelledMetres)
    {
        if (_brakeLamp is not null && _brakeLamp.Visible != parkingBrake) _brakeLamp.Visible = parkingBrake;
        // The pale roller reads tenths of a kilometre. Mileage is the controller's
        // saved wheel travel, including reversing, with no second trip accumulator.
        var tenths = (int)(travelledMetres / 100f % 100000f);
        if (_kmDrums is not null && _tenthDrum is not null && tenths != _lastTenths)
        {
            _kmDrums.Text = (tenths / 10).ToString("D4");
            _tenthDrum.Text = (tenths % 10).ToString();
            _lastTenths = tenths;
        }
        if (_dashGlowOn == headlights) return;
        _dashGlowOn = headlights;
        foreach (var ink in _gaugeInk) ink.EmissionEnabled = headlights;
    }

    private void BeginCooling()
    {
        if (_visual is null) return;
        _coolingLeft = CoolingSeconds;
        _nextTick = .3f + Random01() * .6f;
        _pendingTick = Array.Empty<Vector2>();
        _pendingTickOffset = 0;
        if (_tickAudio is null) return;
        if (!_tickAudio.Playing) _tickAudio.Play();
        _tickPlayback = _tickAudio.GetStreamPlayback() as AudioStreamGeneratorPlayback;
    }

    private void StopCooling()
    {
        _coolingLeft = 0f;
        _pendingTick = Array.Empty<Vector2>();
        _pendingTickOffset = 0;
        if (_tickAudio is null)
        {
            _tickPlayback = null;
            return;
        }
        if (_tickAudio.Playing) _tickAudio.Stop();
        _tickPlayback = null;
    }

    private void UpdateCooling(float dt)
    {
        if (_coolingLeft <= 0f) return;
        _coolingLeft -= dt;
        var playback = _tickPlayback;
        var available = playback?.GetFramesAvailable() ?? 0;
        if (playback is not null && available > 0)
        {
            if (_pendingTick.Length > 0)
            {
                var count = Math.Min(_pendingTick.Length - _pendingTickOffset, available);
                if (count > 0)
                {
                    playback.PushBuffer(_pendingTick.AsSpan(_pendingTickOffset, count));
                    _pendingTickOffset += count;
                }
                if (_pendingTickOffset >= _pendingTick.Length)
                {
                    _pendingTick = Array.Empty<Vector2>();
                    _pendingTickOffset = 0;
                    _nextTick = NextTickDelay();
                }
            }
            else
            {
                _nextTick -= dt;
                if (_nextTick <= 0f && _tickBuffers.Length > 0)
                {
                    _pendingTick = _tickBuffers[_tickVariant];
                    _tickVariant = (_tickVariant + 1) % _tickBuffers.Length;
                    _pendingTickOffset = 0;
                }
                else
                {
                    var fill = Math.Min(Math.Min(available, Math.Max(1, (int)(dt * TickMixRate) + 2)), _silence.Length);
                    playback.PushBuffer(_silence.AsSpan(0, fill));
                }
            }
        }
        if (_coolingLeft <= 0f) StopCooling();
    }

    private float NextTickDelay()
        => (.35f + Random01() * 1.1f) * (1f + (CoolingSeconds - _coolingLeft) / CoolingSeconds);

    private float Random01()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (_rng & 0xFFFFFFu) / 16777215f;
    }

    /// <summary>
    /// Attaches a presentation child to the vehicle visual. The node is often
    /// built while the visual root is still setting up its own children (the
    /// factory runs inside that window), where a direct AddChild is refused by
    /// the engine; inside the tree the attach is deferred to the next idle
    /// frame, outside it stays direct.
    /// </summary>
    private void Attach(Node child)
    {
        if (_visual is null || !GodotObject.IsInstanceValid(_visual)) return;
        if (_visual.IsInsideTree()) _visual.CallDeferred(Node.MethodName.AddChild, child);
        else _visual.AddChild(child);
    }

    private void BuildVapor()
    {
        if (_visual is null) return;
        _vaporIdle = VaporEmitter("ExhaustVaporIdle", 10, 1.7f, .75f, .11f);
        _vaporIdle.Position = ExhaustTip;
        Attach(_vaporIdle);
        _vaporCold = VaporEmitter("ExhaustVaporCold", 12, 1.15f, 1.15f, .16f);
        _vaporCold.Position = ExhaustTip;
        Attach(_vaporCold);
    }

    private static CpuParticles3D VaporEmitter(string name, int amount, float lifetime, float scale, float opacity)
        => new()
        {
            Name = name,
            Emitting = false,
            Amount = amount,
            Lifetime = lifetime,
            LifetimeRandomness = .45f,
            Preprocess = .1f,
            LocalCoords = false,
            Mesh = WinterParticleSurfaces.Snow(.22f + scale * .1f, opacity),
            Direction = new Vector3(0f, .34f, .8f),
            Spread = 18f,
            Gravity = new Vector3(0f, .09f, .03f),
            InitialVelocityMin = .2f * scale,
            InitialVelocityMax = .6f * scale,
            ScaleAmountMin = .55f * scale,
            ScaleAmountMax = 1.15f * scale,
            ScaleAmountCurve = GrowthCurve(),
            ColorRamp = WinterParticleSurfaces.Fade(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };

    private void BuildRoofSnow()
    {
        if (_visual is null) return;
        _roofSnow = new CpuParticles3D
        {
            Name = "RoofSnowSlip",
            Emitting = false,
            OneShot = true,
            Explosiveness = .92f,
            Amount = 30,
            Lifetime = 1.6f,
            LocalCoords = false,
            Mesh = WinterParticleSurfaces.Snow(.085f, .55f),
            ColorRamp = WinterParticleSurfaces.Fade(),
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(.64f, .04f, .78f),
            Direction = new Vector3(0f, -.55f, .84f),
            Spread = 55f,
            Gravity = new Vector3(0f, -6.5f, 0f),
            InitialVelocityMin = .3f,
            InitialVelocityMax = 1.1f,
            ScaleAmountMin = .6f,
            ScaleAmountMax = 1.2f,
            Position = new Vector3(0f, 1.72f, .62f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        Attach(_roofSnow);
    }

    private void BuildFootSnow()
    {
        if (_visual is null) return;
        // Broken bits of snow shed from each heel onto the ribbed rubber.
        // One surface, dimensions in millimetres. The mat top is at .512 m
        // and the ribs reach .515 m. Even the thickest crumb rises just 7 mm.
        using var flake = new SphereMesh { Radius = .5f, Height = 1f, RadialSegments = 7, Rings = 3 };
        using var snow = new SurfaceTool();
        snow.Begin(Mesh.PrimitiveType.Triangles);
        void Crumb(int x, int z, int width, int depth, int rise, float angle)
        {
            var shape = new Basis(Vector3.Up, angle) * Basis.FromScale(new Vector3(width, rise * 2, depth) * .001f);
            snow.AppendFrom(flake, 0, new Transform3D(shape, new Vector3(x, 0, z) * .001f));
        }
        Crumb(-574, -284, 23, 12, 5, -.34f);
        Crumb(-557, -291, 15, 17, 7, .23f);
        Crumb(-543, -288, 10,  7, 4, .40f);
        Crumb(-570, -316, 12, 18, 5, .15f);
        Crumb(-516, -305,  8,  8, 3, .11f);
        Crumb(-538, -339, 17,  8, 4, -.52f);
        Crumb(-580, -358,  7,  9, 3, .36f);
        Crumb(-377, -300, 12, 13, 4, -.23f);
        Crumb(-365, -310, 29, 13, 6, .35f);
        Crumb(-349, -314, 11,  8, 5, .15f);
        Crumb(-331, -316,  8,  7, 3, .08f);
        Crumb(-345, -339, 14,  8, 4, .49f);
        Crumb(-375, -351,  9,  9, 5, .24f);
        Crumb(-328, -376, 11, 16, 5, -.39f);
        _footSnowMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(FootSnowTint, .68f),
            Roughness = .9f,
            Metallic = 0f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        _footSnow = new MeshInstance3D
        {
            Name = "FootwellSnow",
            Mesh = RegisterMesh(snow.Commit()),
            MaterialOverride = _footSnowMaterial,
            Position = Vector3.Up * .512f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        Attach(_footSnow);
    }

    private void BuildDash()
    {
        if (_visual is null) return;
        _brakeLamp = new MeshInstance3D
        {
            Name = "HandbrakeTelltale",
            Mesh = RegisterMesh(new QuadMesh { Size = new Vector2(.0125f, .0095f) }),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, .15f, .1f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            },
            Position = new Vector3(-.509f, 1.024f, -.393f),
            Visible = false
        };
        Attach(_brakeLamp);

        if (_visual.GetNodeOrNull<Node3D>("Speedometer") is { } speedometer)
            (_kmDrums, _tenthDrum) = VehicleVisualFactory.BuildNivaOdometer(speedometer);

        // These dial materials are local to the instrument batches. Backlight
        // the print and needles without a translucent disc over the reading.
        foreach (var dial in new[] { "Speedometer", "Tachometer" })
        foreach (var part in new[] { "ScaleInk", "Needle/NeedleMesh" })
        {
            if (_visual.GetNodeOrNull<MeshInstance3D>(dial + "/" + part) is not { } mesh) continue;
            for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(i) is not StandardMaterial3D ink || ink.Metallic > 0) continue;
                ink.Emission = ink.AlbedoColor * new Color(.92f, 1f, .73f);
                ink.EmissionEnergyMultiplier = .78f;
                _gaugeInk.Add(ink);
            }
        }
    }

    private void BuildCoolingTicks()
    {
        _tickBuffers = BuildTickBuffers();
        _silence = new Vector2[TickMixRate / 20];
        if (DisplayServer.GetName() == "headless" || _visual is null) return;
        AudioSettingsService.EnsureBuses();
        _tickAudio = new AudioStreamPlayer3D
        {
            Name = "ExhaustCoolingTicks",
            Bus = AudioSettingsService.SfxBus,
            VolumeDb = -18f,
            UnitSize = 2.4f,
            MaxDistance = 16f,
            Stream = new AudioStreamGenerator { MixRate = TickMixRate, BufferLength = .35f },
            Autoplay = false,
            Position = new Vector3(-.45f, .42f, 1.35f)
        };
        Attach(_tickAudio);
    }

    private static Vector2[][] BuildTickBuffers()
    {
        var buffers = new Vector2[6][];
        var seed = 0x2545f491u;
        for (var variant = 0; variant < buffers.Length; variant++)
        {
            var length = (int)(TickMixRate * (.018f + variant * .004f));
            var buffer = new Vector2[length];
            var frequency = 1450f + variant * 320f;
            for (var frame = 0; frame < length; frame++)
            {
                var progress = (float)frame / length;
                var envelope = (1f - progress) * (1f - progress);
                seed ^= seed << 13;
                seed ^= seed >> 17;
                seed ^= seed << 5;
                var noise = (seed & 65535) / 32767.5f - 1f;
                var sample = (Mathf.Sin(frame * frequency * Mathf.Tau / TickMixRate) * .6f + noise * .4f)
                    * envelope * .55f;
                buffer[frame] = new Vector2(sample, sample);
            }
            buffers[variant] = buffer;
        }
        return buffers;
    }

    private static Curve GrowthCurve()
    {
        var curve = new Curve();
        curve.AddPoint(new Vector2(0f, .55f));
        curve.AddPoint(new Vector2(1f, 1.5f));
        return curve;
    }

    /// <summary>
    /// The vehicle smoke audit walks every MeshInstance3D under the vehicle and
    /// requires the same triangle bookkeeping the factory meshes publish: the
    /// exact triangle corner count of the primitive in expectedTriangleCorners
    /// and the authored-corner count in manualTriangleCorners.
    /// </summary>
    private static Mesh RegisterMesh(Mesh mesh)
    {
        var corners = 0;
        for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
        {
            using var arrays = mesh.SurfaceGetArrays(surface);
            var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            corners += indices.Length > 0 ? indices.Length : arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length;
        }
        mesh.SetMeta("expectedTriangleCorners", corners);
        mesh.SetMeta("manualTriangleCorners", 0);
        return mesh;
    }
}
