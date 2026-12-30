using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Urman.Godot;

/// <summary>
/// One kinematic owner for each vehicle. Steering is bicycle-model motion with
/// swept collision; parked vehicles never receive gravity impulses from players.
/// The horse and shafts belong to the same chassis, avoiding unstable joints.
/// </summary>
public partial class VehicleController : CharacterBody3D
{
    private VehicleFleet _fleet = null!;
    private VehicleVisualFactory.Visual _visual = null!;
    internal IReadOnlyList<SpotLight3D> SnowHeadlamps => _visual.Lamps;
    internal Transform3D SnowCabinFrame => _visual.Root.GlobalTransform;
    internal bool SeparateHatchGlass { get; private set; }
    private Camera3D _camera = null!;
    private Node3D _look = null!;
    private InteractionTarget _entry = null!;
    private VehicleMechanicalAudio _mechanical = null!;
    private VehicleMechanics? _mechanics;
    private float _steering;
    private float _wheelPhase;
    private float _pitch;
    private float _lookYaw;
    private float _appliedDriverFov = float.NaN;
    private float _engineWarmup;
    private WorldFoleyPlayer? _starter;
    private bool MotorRunning => EngineRunning && (Definition.Kind != VehicleKind.Niva || _engineWarmup <= 0f);
    private bool _controlsNeedRelease;
    private bool _rearCheckNeedsRelease;
    private string? _heldControl;
    private float _heldControlSeconds;
    internal string? ReleaseHint { get; private set; }
    private bool _configured;
    private float _noticeSeconds;
    private bool _noticeUntilStopped;
    private float _lightSelectionSeconds;
    private string _notice = string.Empty;
    private double _lastDirtyTime;
    private double _driveTime;
    private CapsuleShape3D _exitShape = null!;
    private float _savedYawDegrees;
    private Basis _savedYawBasis;
    private bool _hasSavedYaw;
    private bool _collisionStopDiagnostics;
    private JsonObject? _firstCollisionStop;
    // Writes driven only by player input are skipped while the value is unchanged.
    private bool? _lampsVisible;
    // The authored visual is built once and its wheel lists never change, so the
    // per-tick wheel pass no longer walks IReadOnlyList through LINQ/boxed
    // enumerators: index -> wheel plus its precomputed front-wheel flag.
    private Node3D[] _visualWheels = Array.Empty<Node3D>();
    private bool[] _visualFrontWheel = Array.Empty<bool>();
    // The horse cart's authored driver figure, resolved once when the visual is
    // built (it does not exist on the other vehicles) instead of per tick.
    private Node3D? _cartDriverFigure;
    private bool? _cartDriverVisible;
    private static readonly string[] ControlReleaseActions = {"interact","carry_use","carry_rotate","carry_place","crouch",
        "jump","move_forward","move_backward","move_left","move_right"};

    public VehicleDefinition Definition { get; private set; } = null!;
    public FirstPersonController? Driver { get; private set; }
    public VehicleRadioPlayer? Radio { get; private set; }
    public bool EngineRunning { get; private set; }
    public bool ParkingBrake { get; private set; } = true;
    public bool Headlights { get; private set; }
    internal bool ServiceBraking => _mechanics?.ServiceBraking == true;
    /// <summary>
    /// High-beam toggle state. Presentation only: the visual lane drives the
    /// actual light nodes (energy/range/angle). Requires Headlights to matter.
    /// </summary>
    public bool HighBeams { get; private set; }
    /// <summary>
    /// Windscreen wiper toggle state. Presentation only, no physics effect; the
    /// visual lane owns the wiper meshes and the windscreen snow.
    /// </summary>
    public bool Wipers { get; private set; }
    public float Speed { get; private set; }
    internal bool AtExitSpeed => Math.Abs(Speed) <= .25f;
    public float TotalTravelMetres { get; private set; }
    public HorseDisposition HorseState { get; private set; }
    public string LastRefusal { get; private set; } = string.Empty;
    public Camera3D VehicleCamera => _camera;
    public InteractionTarget EntryTarget => _entry;
    public int CollisionStops { get; private set; }
    internal void SetCollisionStopDiagnostics(bool enabled)
    {
        _collisionStopDiagnostics = enabled;
        if (enabled) _firstCollisionStop = null;
    }
    internal JsonObject? DescribeFirstCollisionStop() => _firstCollisionStop?.DeepClone() as JsonObject;
    public bool PlacementAvailable { get; private set; }
    public string PlacementFailure { get; private set; } = string.Empty;

    /// <summary>
    /// Fired once per real collision stop with the pre-stop speed and the first
    /// contacted collider. Listeners decide what counts as an impact; this
    /// remains a pure observation of the existing MoveAndSlide result.
    /// </summary>
    public event Action<VehicleController, float, Node?>? HardStop;
    internal Vector2 DriverLookAngles=>new(_lookYaw,_pitch);
    internal JsonObject DescribeDriverLookInput()=>new(){
        ["storedYaw"]=_lookYaw,["storedPitch"]=_pitch,["projectedRotation"]=_look.RotationDegrees.ToString(),
        ["hasDriver"]=Driver is not null,["driverModal"]=Driver?.ModalOpen,["vehicleControlled"]=Driver?.VehicleControlled,
        ["fleetSuspended"]=_fleet.Suspended,["placementAvailable"]=PlacementAvailable,
        ["treePaused"]=GetTree().Paused,["ownerCanProcess"]=CanProcess(),
        ["controlsNeedRelease"]=_controlsNeedRelease,["mouseMode"]=Input.MouseMode.ToString(),
        ["focus"]=DisplayServer.WindowIsFocused(),["physicsFrame"]=Engine.GetPhysicsFrames(),["processFrame"]=Engine.GetProcessFrames()};

    private Node3D? _babayFinish;
    private InteractionTarget? _nivaWash;
    private int _indicators;
    private bool _glove, _autoCancel;
    private float _washer;
    private Vector3 _impactTravel;

    private void NivaSwitch(Key key)
    {
        switch (key)
        {
            case Key.Z: case Key.X: case Key.V:
                var command = key == Key.Z ? -1 : key == Key.X ? 1 : 2;
                _indicators = _indicators == command ? 0 : command;
                _autoCancel = false;
                break;
            case Key.G: _glove = !_glove; break;
            case Key.K: _washer = 2.9f; break;
            default: return;
        }
        GetViewport().SetInputAsHandled();
    }

    private void PresentNiva(float dt, float rpm)
    {
        if (_babayFinish is null) return;
        if (_indicators is -1 or 1)
        {
            if (Math.Abs(_steering) > .21f) _autoCancel = true;
            if (_autoCancel && Math.Abs(_steering)<.04f) _indicators = 0;
        }
        bool driver = Driver is { ModalOpen:false } && !_controlsNeedRelease;
        _washer = Math.Max(0, _washer-dt);
        _impactTravel = _babayFinish.Call("drive", dt, MotorRunning, Speed, rpm, _mechanics?.Gear ?? 0,
            ServiceBraking, driver, _mechanics?.Accelerator ?? 0f, _steering, HighBeams,
            Headlights, _indicators, _glove, VillageSeason.Winter, Wipers, _washer>0,
            driver && Input.IsPhysicalKeyPressed(Key.B), _mechanics?.TractionLoss ?? 0f).AsVector3();
        _look.Position = Definition.Seat + Vector3.Up * .75f + _impactTravel;
        if (_nivaWash is not null)
        {
            bool available = Driver is null && _babayFinish.Call("needs_wash").AsBool();
            if (_nivaWash.PresentationEnabled != available) _nivaWash.SetPresentationEnabled(available);
        }
    }

    internal bool WasherActive => _washer > 0;


    public void Configure(VehicleFleet fleet, VehicleDefinition definition)
    {
        foreach (var stage in ConfigureJobs(fleet, definition)) stage.Build();
    }

    internal IEnumerable<(string Name, Action Build)> ConfigureJobs(VehicleFleet fleet, VehicleDefinition definition)
    {
        VehicleVisualFactory.NivaBuildSession? nivaBuild = null;
        var completed = false;
        try
        {
            yield return ("initialize", () =>
            {
                if (_configured) throw new InvalidOperationException("Vehicle is already configured.");
                _configured = true;
                _fleet = fleet; Definition = definition; Name = definition.Id;
                CollisionLayer = 1; CollisionMask = 3;
                FloorSnapLength = .42f; FloorMaxAngle = Mathf.DegToRad(25f); SafeMargin = .012f;
                FloorStopOnSlope = true; FloorConstantSpeed = true; MaxSlides = 4;
                _exitShape = new CapsuleShape3D { Radius = .35f, Height = 1.8f };
                if (definition.Kind == VehicleKind.Niva)
                    nivaBuild = VehicleVisualFactory.BeginNivaBuild(definition);
            });

            if (definition.Kind == VehicleKind.Niva)
            {
                foreach (var stage in (nivaBuild ?? throw new InvalidOperationException("Niva setup was not initialized.")).Jobs())
                    yield return (stage.Name, stage.Run);
            }

            yield return ("visual-publish", () =>
            {
                _visual = nivaBuild is null ? VehicleVisualFactory.Build(definition) : nivaBuild.TakeVisual();
                AddChild(_visual.Root);
                _babayFinish = _visual.Root.GetNodeOrNull<Node3D>("BabayFinish");
                SeparateHatchGlass = definition.Kind == VehicleKind.Niva && _visual.Root.HasNode("NivaHatch");
                _visualWheels = new Node3D[_visual.Wheels.Count];
                _visualFrontWheel = new bool[_visualWheels.Length];
                for (var index = 0; index < _visualWheels.Length; index++)
                {
                    _visualWheels[index] = _visual.Wheels[index];
                    _visualFrontWheel[index] = _visual.FrontWheels.Contains(_visualWheels[index]);
                }
                _cartDriverFigure = _visual.Root.GetNodeOrNull("CartDriver") as Node3D;
            });
            yield return ("physics-compound", BuildCompoundCollision);
            yield return ("physics-steering", BuildSteeringCollision);
            yield return ("physics-support", BuildSupportTopology);
            yield return ("interaction-and-systems", () =>
            {
                _look = new Node3D { Name = "DriverLook", Position = definition.Seat + Vector3.Up * .75f };
                AddChild(_look);
                _camera = new Camera3D { Name = "VehicleCamera", Fov = 75f, Near = .045f, Current = false };
                _look.AddChild(_camera);
                _entry = new InteractionTarget { Name = "DriverDoor", InteractionId = "vehicle/enter/" + definition.Id,
                    Prompt = definition.Kind switch
                    {
                        VehicleKind.HorseCart => "Сесть на телегу",
                        VehicleKind.Niva => "Сесть за руль Нивы",
                        _ => "Сесть на мотоцикл"
                    },
                    CollisionLayer = 4, CollisionMask = 0,
                    Position = new(-definition.HullSize.X * .5f - .10f, definition.Kind == VehicleKind.HorseCart ? 1.0f : .97f,
                        definition.Kind == VehicleKind.HorseCart ? .39f : .15f),
                    PresentationRepeatAvailable = () => Driver is null,
                    PresentationRepeat = () => _fleet.TryEnter(this) };
                _entry.SetMeta("vehicleId", definition.Id);
                var doorSize = new Vector3(.22f, .76f, .78f);
                if (definition.Kind == VehicleKind.Niva)
                {
                    // Match door_card in generate_niva.py and the window above
                    // it. A standing driver can aim at the glass or the handle.
                    _entry.Position = new(_entry.Position.X, 1.10f, -.08f);
                    doorSize = new(.22f, 1.04f, 1.06f);
                    _entry.PresentationGate = () => _fleet.WithinEntryReach(this);
                }
                _entry.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = doorSize } });
                AddChild(_entry);
                _mechanical = new VehicleMechanicalAudio { Name = "MechanicalAudio" }; AddChild(_mechanical);
                // The Niva gets the real drivetrain (vendored GEVP-derived model); the
                // other authored vehicles keep their existing kinematic character.
                if (definition.Kind == VehicleKind.Niva && definition.Mechanics is { } mechanics)
                    _mechanics = new VehicleMechanics(mechanics, definition.WheelBase, definition.HullSize.X,
                        definition.WheelRadius, definition.MaxForwardSpeed, definition.ReverseSpeed);
                if (definition.HasRadio)
                {
                    Radio = new VehicleRadioPlayer { Name = "Radio" }; AddChild(Radio);
                    Radio.Position = new(.12f, 1.05f, -.39f);
                }
                SetMeta("vehicleId", definition.Id);
                SetMeta("vehicleKind", definition.Kind.ToString());
                SetMeta("stateOwner", "RuntimeBridge world.props; VehicleFleet projects it");
                SetMeta("physicsOwner", "CharacterBody3D; constrained bicycle steering");
                if (Definition.Kind == VehicleKind.Niva) ConfigureNivaPanels();
            });
            completed = true;
        }
        finally
        {
            if (!completed) nivaBuild?.Dispose();
        }
    }

    public override void _Ready()
    {
        if (!_configured) throw new InvalidOperationException("Vehicle must be configured before entering the tree.");
        AddToGroup("act1_vehicles"); ResetAuthored();
    }

    public void ResetAuthored()
    {
        ReleaseForSessionBoundary();
        SetPlacementAvailability(false,"Parking has not been checked for this session.");
        GlobalPosition = Definition.Spawn;
        RotationDegrees = new(0, Definition.YawDegrees, 0);
        RememberSavedYaw(Definition.YawDegrees);
        Velocity = Vector3.Zero; Speed = 0; EngineRunning = false; ParkingBrake = true;
        Headlights = false; HighBeams = false; Wipers = false;
        TotalTravelMetres = 0; HorseState = HorseDisposition.Calm;
        _steering = _pitch = _lookYaw = _engineWarmup = _wheelPhase = _motorcycleLean = 0;
        _mechanics?.Reset();
        _acceptedHorsePose = _pendingHorsePose = null;
        _rejectedHorsePose = null; _horseProjectionFailure = string.Empty;
        LastRefusal = string.Empty; _noticeSeconds = _lightSelectionSeconds = 0;
        Radio?.Restore(null);
        _babayFinish?.Call("restore_wear", string.Empty);
        UpdateVisuals(0);
    }

    internal bool Enter(FirstPersonController player, bool restore = false)
    {
        if (!PlacementAvailable)
        { player.NotifyTraversal("Транспорт зажат. Сейчас сесть в него нельзя."); return false; }
        if (Driver is not null) return false;
        if (!restore && !player.TryBeginVehicleControl(out var reason))
        { player.NotifyTraversal(reason); return false; }
        if (restore) player.SetVehicleControl(true);
        if (Definition.Kind == VehicleKind.Niva) ResetNivaPanels();
        Driver = player; _controlsNeedRelease = true;
        UpdateReleaseHint(null, 0f);
        // Dismount parks the bike without stopping its engine. Ordinary entry
        // releases that parking hold; loading keeps the saved brake state.
        if (!restore && Definition.Kind == VehicleKind.Motorcycle) ParkingBrake = false;
        _pitch = _lookYaw = 0;
        // Project the fresh view before switching cameras, including when
        // the load screen still holds the first driver physics tick.
        _appliedDriverFov = float.NaN;
        AttachDriver();
        if (Definition.Kind == VehicleKind.Niva) player.PoseNivaDriver(_visual, 0f);
        _camera.MakeCurrent(); _entry.CollisionLayer = 0;
        if (!restore && Definition.Kind == VehicleKind.Niva)
            UiFoley.PlayWorld(this, _entry.GlobalPosition, "niva_door");
        _fleet.MarkDirty(); return true;
    }

    public bool TryExit()
    {
        if (Driver is not { } player) return false;
        if (!AtExitSpeed)
        { Notice("Сначала остановитесь.", untilStopped: true); return false; }
        if (!TryFindSafeExit(out var feet))
        { Notice("Рядом негде встать. Переставьте транспорт."); return false; }
        // An empty vehicle is parked; the ignition and radio retain their actual state.
        ParkingBrake = true; Speed = 0; Velocity = Vector3.Zero; _mechanics?.Block();
        Driver = null;
        SyncCartDriverFigure();
        player.ApplyZoneSpawn(feet, RotationDegrees.Y);
        player.SetVehicleControl(false);
        _entry.CollisionLayer = _entry.ActiveCollisionLayer;
        UiFoley.PlayWorld(this, _entry.GlobalPosition, Definition.Kind == VehicleKind.Niva ? "niva_door" : "metal_rattle");
        _fleet.MarkDirty(); return true;
    }

    internal void ReleaseForSessionBoundary()
    {
        ReleaseDriverAndMotion();
        if (Definition.Kind == VehicleKind.Niva) ResetNivaPanels(forSession: true);
    }

    private void ReleaseDriverAndMotion()
    {
        StopStarter();
        _engineWarmup = 0f;
        // A world replacement releases a live player. During whole-scene
        // teardown the player may already have left the tree; restoring its
        // camera/stance then would query a nonexistent global transform.
        if (Driver is { } player && GodotObject.IsInstanceValid(player) && player.IsInsideTree())
            player.SetVehicleControl(false);
        Driver = null;
        if (_entry is not null) _entry.CollisionLayer = _entry.ActiveCollisionLayer;
        Speed = 0; Velocity = Vector3.Zero;
        _indicators=0; _autoCancel=false; _washer=0; _glove=false; _lightSelectionSeconds=0;
        _mechanical?.ResetForSession();
        _mechanics?.Reset();
    }

    private void StopStarter()
    {
        if (_starter is { } sound && IsInstanceValid(sound) && !sound.IsQueuedForDeletion())
        {
            sound.Cancel();
            sound.QueueFree();
        }
        _starter = null;
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (Driver is not { ModalOpen: false } player || _fleet.Suspended
            || Input.MouseMode != Input.MouseModeEnum.Captured) return;
        if (_babayFinish is not null && !_controlsNeedRelease &&
            inputEvent is InputEventKey { Pressed: true, Echo:false, CtrlPressed:false, AltPressed:false, MetaPressed:false } key)
        {
            // The cabin switches consume their event before the player may see it.
            player.ObserveInputDevice(key);
            NivaSwitch(key.PhysicalKeycode);
        }
        if (inputEvent is InputEventMouseMotion motion && !CheckingRear)
        {
            _lookYaw = ClampDriverYaw(_lookYaw - motion.ScreenRelative.X * player.MouseSensitivity);
            _pitch = Mathf.Clamp(_pitch - motion.ScreenRelative.Y * player.MouseSensitivity, -67f, 65f);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_configured) return;
        // A world-props flush can span several physics ticks. Freeze the
        // snapshot pose without idling the drivetrain or latching the release
        // gate. A real pause, a load and a blocked placement still win.
        if (_fleet.HoldingSavePose && PlacementAvailable && Driver is { ModalOpen:false }) return;
        var dt = Math.Min((float)delta, .05f);
        if (_fleet.Suspended || !PlacementAvailable || Driver is null || Driver.ModalOpen || _controlsNeedRelease)
            UpdatePedalVisuals(0, false);
        if (Definition.Kind == VehicleKind.Niva && Driver is { } nivaDriver
            && (_fleet.Suspended || !PlacementAvailable || nivaDriver.ModalOpen || _controlsNeedRelease))
            nivaDriver.PoseNivaDriver(_visual, 0f);
        _noticeSeconds = _noticeUntilStopped && AtExitSpeed ? 0f : Math.Max(0, _noticeSeconds - dt);
        Radio?.SetPaused(_fleet.Suspended || !PlacementAvailable);
        if (_fleet.Suspended || !PlacementAvailable)
        {
            if (!_fleet.Suspended && _horseProjectionFailure.Length != 0
                && Driver is { ModalOpen: false } && Input.IsActionJustPressed("interact")) TryExit();
            _controlsNeedRelease = true;
            UpdateReleaseHint(null, 0f);
            _mechanical.SetState(Definition.Kind, MotorRunning, 0, 0, true);
            _mechanics?.Idle(MotorRunning, dt);
            return;
        }
        if (Definition.Kind == VehicleKind.Niva)
        {
            // Turning the key starts the car even if the driver steps out
            // before the starter has disengaged.
            if (Driver is not { ModalOpen: true }) _engineWarmup = Math.Max(0, _engineWarmup - dt);
            TickNivaPanels(dt);
        }
        if (Driver is not { } player)
        {
            // Parked pose belongs to the snapshot; no drift or uncontrolled animal motion.
            Velocity = Vector3.Zero;
            _mechanics?.Idle(MotorRunning, dt);
            _mechanical.SetState(Definition.Kind, MotorRunning, 0, 0, false, _mechanics?.Rpm);
            UpdateVisuals(dt); return;
        }
        if (player.ModalOpen)
        {
            Speed = 0; Velocity = Vector3.Zero; _mechanics?.Block(); _controlsNeedRelease = true;
            UpdateReleaseHint(null, 0f);
            _mechanical.SetState(Definition.Kind, MotorRunning, 0, 0, true);
            _mechanics?.Idle(MotorRunning, dt);
            return;
        }
        if (_controlsNeedRelease)
        {
            // Same disjunction as All(!HasAction || (!Pressed && !JustPressed)):
            // an available action that is held or pressed right now blocks the
            // release, and HasAction still short-circuits before any input read.
            string? held = null;
            for (var index = 0; index < ControlReleaseActions.Length; index++)
            {
                var action = ControlReleaseActions[index];
                if (!InputMap.HasAction(action)) continue;
                if (!Input.IsActionPressed(action) && !Input.IsActionJustPressed(action)) continue;
                held = action; break;
            }
            if (held is null)
            {
                _controlsNeedRelease = false;
                // Running up to the door must not turn the driver around.
                // Only the shoulder check waits for Shift, not driving or exit.
                _rearCheckNeedsRelease = Definition.Kind == VehicleKind.Niva && Input.IsActionPressed("sprint");
            }
            if (Definition.Kind == VehicleKind.Niva) UpdateReleaseHint(held, dt);
            _mechanics?.Idle(MotorRunning, dt);
            if (Definition.Kind == VehicleKind.Niva)
                _mechanical.SetState(Definition.Kind, MotorRunning, 0, 0, false, _mechanics?.Rpm);
            AttachDriver(); UpdateVisuals(dt); return;
        }
        if (Input.IsActionJustPressed("interact")) { TryExit(); if(Driver is null)return; }
        _lightSelectionSeconds = Mathf.Max(0f, _lightSelectionSeconds - dt);
        if (Input.IsActionJustPressed("carry_use"))
        {
            EngineRunning = !EngineRunning; _engineWarmup = EngineRunning ? .55f : 0;
            if (EngineRunning) ParkingBrake = false;
            if (Definition.Kind == VehicleKind.Niva)
            {
                StopStarter();
                var ignition = ToGlobal(new(0, .94f, -.61f));
                if (EngineRunning)
                    _starter = UiFoley.PlayWorld(this, ignition, "niva_start", -12f, 14f, 2f) as WorldFoleyPlayer;
                else UiFoley.PlayWorld(this, ignition, "switch");
            }
            else UiFoley.PlayWorld(this, GlobalPosition + Vector3.Up, "metal_rattle");
            _fleet.MarkDirty();
        }
        if (Input.IsActionJustPressed("carry_rotate") && Definition.Kind != VehicleKind.HorseCart)
        { Headlights = !Headlights; _fleet.MarkDirty(); }
        if (InputMap.HasAction("vehicle_high_beam") && Input.IsActionJustPressed("vehicle_high_beam")
            && Definition.Kind != VehicleKind.HorseCart)
        {
            HighBeams = !HighBeams;
            _lightSelectionSeconds = Headlights ? 0f : 2.5f;
            _fleet.MarkDirty();
        }
        if (InputMap.HasAction("vehicle_wipers") && Input.IsActionJustPressed("vehicle_wipers")
            && Definition.Kind != VehicleKind.HorseCart)
        { Wipers = !Wipers; _fleet.MarkDirty(); }
        if (Input.IsActionJustPressed("carry_place") && Radio is not null)
        { Radio.SetEnabled(!Radio.Enabled); _fleet.MarkDirty(); }
        if (Input.IsActionJustPressed("radio_station") && Radio is not null && Radio.NextStation())
        {
            // Retuning is its own mechanical click. The new frequency is readable
            // on the dashboard, so the switch does not interrupt the control hint.
            UiFoley.PlayWorld(this, GlobalPosition + Vector3.Up, "ui_click");
            _fleet.MarkDirty();
        }
        if (Input.IsActionJustPressed("crouch"))
        {
            ParkingBrake = !ParkingBrake;
            if (Definition.Kind == VehicleKind.Niva)
                UiFoley.PlayWorld(this, ToGlobal(new(0, .64f, .08f)),
                    ParkingBrake ? "niva_brake_on" : "niva_brake_off", -14f, 4f, 1f);
            _fleet.MarkDirty();
        }
        if (Definition.Kind != VehicleKind.Niva) _engineWarmup = Math.Max(0, _engineWarmup - dt);
        if (_rearCheckNeedsRelease && !Input.IsActionPressed("sprint")) _rearCheckNeedsRelease = false;
        if (!CheckingRear)
        {
            var look = Input.GetVector("look_left", "look_right", "look_up", "look_down");
            _lookYaw = ClampDriverYaw(_lookYaw - look.X * player.GamepadLookSpeed * dt);
            _pitch = Mathf.Clamp(_pitch - look.Y * player.GamepadLookSpeed * dt, -67, 65);
        }
        var throttle = Input.GetAxis("move_backward", "move_forward");
        var brake = InputMap.HasAction("jump") && Input.IsActionPressed("jump");
        Advance(dt, throttle, Input.GetAxis("move_left", "move_right"), brake);
        AttachDriver(); UpdateVisuals(dt);
        _mechanical.SetState(Definition.Kind, MotorRunning, Math.Abs(Speed),
            _mechanics?.Accelerator ?? Math.Abs(throttle), false, _mechanics?.Rpm);
    }

    // Keep full steering lock while parking. At speed the keyboard can demand
    // far more lateral acceleration than the tyres can deliver, particularly
    // on the short-wheelbase bike. Limit curvature using a = v² tan(δ) / L.
    private float SteerToward(float steeringInput, float dt, float corneringLimit)
    {
        var fullLock = Mathf.DegToRad(Definition.SteeringDegrees);
        if (Definition.Kind == VehicleKind.HorseCart)
            return Mathf.MoveToward(_steering, steeringInput * fullLock, dt * 1.6f);
        var pace = Mathf.Clamp(Math.Abs(Speed) / Math.Max(Definition.MaxForwardSpeed, 1f), 0f, 1f);
        var maxTurn = Mathf.Atan2(corneringLimit * Definition.WheelBase, Speed * Speed);
        var target = steeringInput * Math.Min(fullLock * Mathf.Lerp(1f, .58f, pace * pace), maxTurn);
        var rate = Mathf.Lerp(2.9f, 1.15f, pace);
        if (Math.Abs(target) < Math.Abs(_steering) || target * _steering < 0f) rate *= 1.35f;
        // Ease the final few degrees without leaving a residual steering angle.
        rate = Math.Min(rate, .18f + 14f * Math.Abs(target - _steering));
        return Mathf.MoveToward(_steering, target, dt * rate);
    }

    private TyreContacts ReadTyreContacts()
    {
        // Match the visible hubs used for snow ruts, regardless of mesh order.
        Span<VehicleSurfaceKind> samples = stackalloc VehicleSurfaceKind[4];
        int front = 0, rear = 2;
        for (int i = 0; i < _visualWheels.Length; i++)
        {
            if (_visualFrontWheel[i] ? front >= 2 : rear >= 4) break;
            samples[_visualFrontWheel[i] ? front++ : rear++] = _fleet.TyreSurfaceAt(_visualWheels[i].GlobalPosition);
        }
        if (front != 2 || rear != 4)
            return TyreContacts.Uniform(_fleet.SurfaceAt(GlobalPosition, -GlobalBasis.Z));
        return new(samples[0], samples[1], samples[2], samples[3]);
    }

    private void Advance(float dt, float throttle, float steeringInput, bool footBrake)
    {
        var previous = GlobalPosition;
        var diagnosticBeforePose = _collisionStopDiagnostics ? GlobalTransform : default;
        var diagnosticBeforeSpeed = _collisionStopDiagnostics ? Speed : 0;
        var diagnosticBeforeVelocity = _collisionStopDiagnostics ? Velocity : default;
        var diagnosticBeforeFloor = _collisionStopDiagnostics && IsOnFloor();
        // Releasing the pedal while backing up must still check the ground
        // behind us. A direction change first brakes along the current path.
        var cart = Definition.Kind == VehicleKind.HorseCart;
        var direction = !cart && Math.Abs(Speed) > .08f ? Speed : throttle;
        var decision = _fleet.EvaluateTravel(this, previous, previous - GlobalBasis.Z * Math.Max(Math.Abs(Speed)*dt,.12f)
            * (direction < 0 ? -1 : 1));
        var surface = cart ? VehicleSurfaceKind.Road : _fleet.SurfaceAt(previous, -GlobalBasis.Z * (direction < 0 ? -1 : 1));
        var corneringLimit = surface switch
        {
            VehicleSurfaceKind.Ice => 3f,
            VehicleSurfaceKind.Snow => 5.2f,
            _ => 7.5f
        };
        HorseState = Definition.Kind == VehicleKind.HorseCart ? _fleet.HorseMoodAt(previous) : HorseDisposition.Calm;
        var factor = Mathf.Clamp(decision.SpeedFactor, .1f, 1f);
        if (HorseState == HorseDisposition.Wary) factor = Math.Min(factor, .75f);
        if (HorseState == HorseDisposition.Slowing) factor = Math.Min(factor, .45f);
        if (HorseState == HorseDisposition.Refusing && throttle > 0 && -GlobalBasis.Z.Z < 0)
            decision = new(false,"Лошадь упёрлась. Можно отъехать назад или развернуться.");
        var running = EngineRunning && _engineWarmup <= 0;
        var enabled = running && !ParkingBrake && !footBrake;
        var previousSteering=_steering;
        var previousLean=_motorcycleLean;
        float lateral=0;float yaw;float desired;bool braking;
        if (_mechanics is not null)
        {
            // Niva: the vendored drivetrain/tyre model (game/addons/gevp,
            // adapted in VehicleMechanics) produces the planar velocity and
            // yaw; parking, zone gates and collision stops stay unchanged.
            _steering = ConstrainSteering(SteerToward(steeringInput, dt, corneringLimit));
            ApplySteeringCollision();
            _mechanics.StepWithContacts(dt, throttle, _steering, footBrake, ParkingBrake, running,
                factor, ReadTyreContacts());
            UpdatePedalVisuals(_mechanics.Accelerator, _mechanics.ServiceBraking);
            Speed = _mechanics.ForwardSpeed;
            lateral = _mechanics.LateralSpeed;
            yaw = _mechanics.YawDelta;
            braking = footBrake || ParkingBrake || _mechanics.ServiceBraking;
            desired = Speed;
        }
        else
        {
            desired = enabled ? throttle * (throttle < 0 ? Definition.ReverseSpeed : Definition.MaxForwardSpeed) * factor : 0;
            // The cart's reins still check the horse on release. The bike
            // coasts on release and brakes to a stop before changing direction.
            var reversing = cart
                ? Math.Sign(throttle) != Math.Sign(Speed) && Math.Abs(Speed) > .25f
                : throttle * Speed < 0f;
            braking = footBrake || ParkingBrake || reversing;
            if (braking) desired = 0;
            var deceleration = cart ? Definition.BrakeDeceleration : Math.Min(Definition.BrakeDeceleration, corneringLimit);
            Speed = Mathf.MoveToward(Speed, desired, (braking ? deceleration
                : Math.Abs(throttle) < .03f || !enabled ? 1.5f : Definition.Acceleration) * dt);
            _steering = ConstrainSteering(SteerToward(steeringInput, dt, corneringLimit));
            ApplySteeringCollision();
            yaw = -Speed / Definition.WheelBase * Mathf.Tan(_steering) * dt;
        }
        if (!decision.Allowed)
        {
            ReportPoweredStop(throttle, braking, "approach", decision.Reason);
            Speed = 0; lateral = 0; yaw = 0; _mechanics?.BlockMotion(); LastRefusal = decision.Reason;
            if (Math.Abs(throttle) > .05f) Notice(decision.Reason);
        }
        else LastRefusal = string.Empty;
        if (Math.Abs(yaw) <= .00001f || !CanRotate(yaw)) yaw = 0;
        var requestedPose = new Transform3D(new Basis(Vector3.Up, yaw) * GlobalBasis, GlobalPosition);
        requestedPose.Origin -= requestedPose.Basis.Z * Speed * dt;
        var hoofFraction = PrepareHorseMovement(requestedPose, dt);
        if (yaw != 0) RotateY(yaw * hoofFraction);
        var forward = -GlobalBasis.Z;
        // Include side slip when checking the final segment against water,
        // map bounds and story transitions.
        var travel = forward * Speed + GlobalBasis.X * lateral;
        var finalDecision = _fleet.EvaluateTravel(this, previous,
            previous + new Vector3(travel.X, 0, travel.Z) * dt);
        if(!finalDecision.Allowed && (Math.Abs(Speed)>.001f||Math.Abs(lateral)>.001f))
        {
            ReportPoweredStop(throttle, braking, "turn", finalDecision.Reason);
            Speed=0;lateral=0;_mechanics?.BlockMotion();Notice(finalDecision.Reason);
        }
        var vertical = IsOnFloor() ? -.15f : Velocity.Y - 21.6f * dt;
        var planar = _mechanics is not null
            ? GlobalBasis.X * lateral - GlobalBasis.Z * Speed
            : forward * (Speed * hoofFraction);
        Velocity = new(planar.X, vertical, planar.Z);
        var diagnosticRequestedVelocity = _collisionStopDiagnostics ? Velocity : default;
        MoveAndSlide();
        if (IsOnWall() && planar.LengthSquared() > .001f && _babayFinish is not null
            && _babayFinish.Call("observe", this, planar).AsBool())
            _fleet.MarkDirty();
        var actual = new Vector2(GlobalPosition.X-previous.X, GlobalPosition.Z-previous.Z).Length();
        TotalTravelMetres += actual;
        if (_mechanics is not null) _wheelPhase -= _mechanics.WheelSpin * dt;
        else _wheelPhase -= Math.Sign(Speed)*actual/Definition.WheelRadius;
        if (IsOnWall() && actual < Math.Abs(Speed)*dt*.50f)
        {
            // Observe the same MoveAndSlide result before zeroing its commanded
            // speed. No query, movement, collision response or threshold changes.
            if (_collisionStopDiagnostics && _firstCollisionStop is null)
                CaptureCollisionStop(diagnosticBeforePose, diagnosticBeforeSpeed, diagnosticBeforeVelocity,
                    diagnosticBeforeFloor, diagnosticRequestedVelocity, dt, throttle, steeringInput,
                    footBrake, braking, desired, actual, decision, finalDecision);
            if (Math.Abs(Speed) >= 2.0f && GetSlideCollisionCount() > 0)
            {
                var collider = BlockingContact(planar, out var point, out var normal);
                ReportPoweredStop(throttle, braking, "wall", "", collider, point, normal);
                HardStop?.Invoke(this, Math.Abs(Speed), collider);
            }
            Speed = 0; lateral = 0; _mechanics?.BlockMotion(); CollisionStops++;
        }
        if (hoofFraction < 1) Speed = 0;
        // MarkDirty only sets a flag; VehicleFleet retains its two-second commit
        // throttle. A short steering action must not be lost before .8 seconds.
        _driveTime += dt;
        if(Math.Abs(_steering-previousSteering)>.00001f||_motorcycleLean!=previousLean)_fleet.MarkDirty();
        if (actual > .001f && _driveTime-_lastDirtyTime >= .8)
        { _lastDirtyTime = _driveTime; _fleet.MarkDirty(); }
    }

    // The first slide can be the tyre support. Match the impact to the wall
    // opposing the requested motion, including reverse and lateral drift.
    private Node? BlockingContact(Vector3 motion, out Vector3 point, out Vector3 wallNormal)
    {
        point = wallNormal = default;
        var up = UpDirection;
        var wallLimit = Mathf.Cos(FloorMaxAngle);
        var strongest = 0f;
        Node? obstacle = null;
        for (var slide = 0; slide < GetSlideCollisionCount(); slide++)
        {
            var contact = GetSlideCollision(slide);
            for (var i = 0; i < contact.GetCollisionCount(); i++)
            {
                var normal = contact.GetNormal(i);
                if (Mathf.Abs(normal.Dot(up)) >= wallLimit) continue;
                var closing = -motion.Dot(normal);
                if (closing <= strongest || contact.GetCollider(i) is not Node node) continue;
                strongest = closing;
                obstacle = node;
                point = contact.GetPosition(i);
                wallNormal = normal;
            }
        }
        return obstacle;
    }

    private double _nextPoweredStopLog;
    private void ReportPoweredStop(float throttle, bool braking, string cause, string reason, Node? obstacle = null,
        Vector3 point = default, Vector3 normal = default)
    {
        if (_mechanics is null || braking || !EngineRunning || throttle < .1f || Speed < 2f
            || _driveTime < _nextPoweredStopLog) return;
        _nextPoweredStopLog = _driveTime + 1;
        var path = obstacle is { } hit && hit.IsInsideTree() ? hit.GetPath().ToString() : "-";
        var contact = obstacle is null ? string.Empty
            : FormattableString.Invariant($"|yaw={GlobalRotationDegrees.Y:F2}|point={point.X:F3},{point.Y:F3},{point.Z:F3}|normal={normal.X:F3},{normal.Y:F3},{normal.Z:F3}");
        GD.Print(FormattableString.Invariant($"niva-powered-stop|cause={cause}|speed={Speed:F2}|gas={throttle:F2}|x={GlobalPosition.X:F2}|z={GlobalPosition.Z:F2}|obstacle={path}|reason={reason}{contact}"));
    }

    private void CaptureCollisionStop(Transform3D beforePose, float beforeSpeed, Vector3 beforeVelocity,
        bool beforeFloor, Vector3 requestedVelocity, float dt, float throttle, float steeringInput,
        bool footBrake, bool braking, float desiredSpeed, float actualXZ,
        VehicleTravelDecision decision, VehicleTravelDecision finalDecision)
    {
        static JsonArray V(Vector3 value) => new(value.X, value.Y, value.Z);
        static JsonObject Pose(Transform3D value) => new()
        {
            ["origin"] = V(value.Origin), ["basisX"] = V(value.Basis.X),
            ["basisY"] = V(value.Basis.Y), ["basisZ"] = V(value.Basis.Z)
        };
        static JsonObject? Owner(Node? node)
        {
            if (node is null || !GodotObject.IsInstanceValid(node)) return null;
            return new JsonObject
            {
                ["path"] = node.IsInsideTree() ? node.GetPath().ToString() : null,
                ["name"] = node.Name.ToString(), ["class"] = node.GetClass().ToString(),
                ["shapeType"] = (node as CollisionShape3D)?.Shape?.GetClass().ToString(),
                ["authoredSourceMesh"] = node.HasMeta("authoredSourceMesh")
                    ? node.GetMeta("authoredSourceMesh").AsString() : null,
                ["collisionOwner"] = node.HasMeta("collisionOwner")
                    ? node.GetMeta("collisionOwner").AsString() : null,
                ["pose"] = node is Node3D spatial && spatial.IsInsideTree() ? Pose(spatial.GlobalTransform) : null
            };
        }
        var slides = new JsonArray();
        for (var slide = 0; slide < GetSlideCollisionCount(); slide++)
        {
            var hit = GetSlideCollision(slide);
            var contacts = new JsonArray();
            for (var index = 0; index < hit.GetCollisionCount(); index++)
            {
                var collider = hit.GetCollider(index) as Node;
                var shapeIndex = hit.GetColliderShapeIndex(index);
                var shape = hit.GetColliderShape(index) as Node;
                if (shape is null && collider is CollisionObject3D body && shapeIndex >= 0)
                    shape = body.ShapeOwnerGetOwner(body.ShapeFindOwner(shapeIndex)) as Node;
                contacts.Add(new JsonObject
                {
                    ["index"] = index, ["collider"] = Owner(collider), ["shapeIndex"] = shapeIndex,
                    ["colliderShape"] = Owner(shape), ["localShape"] = Owner(hit.GetLocalShape(index) as Node),
                    ["position"] = V(hit.GetPosition(index)), ["normal"] = V(hit.GetNormal(index)),
                    ["colliderVelocity"] = V(hit.GetColliderVelocity(index)),
                    ["nearbyActualTerrainFaces"] = DescribeContactFaces(shape as CollisionShape3D, hit.GetPosition(index))
                });
            }
            slides.Add(new JsonObject
            {
                ["slide"] = slide, ["travel"] = V(hit.GetTravel()), ["remainder"] = V(hit.GetRemainder()),
                ["depth"] = hit.GetDepth(), ["contacts"] = contacts
            });
        }
        _firstCollisionStop = new JsonObject
        {
            ["schema"] = "urman.vehicle_collision_stop.v1", ["vehicleId"] = Definition.Id,
            ["physicsBackend"] = PhysicsServer3D.Singleton.GetClass().ToString(),
            ["configuredPhysicsEngine"] = ProjectSettings.GetSettingWithOverride("physics/3d/physics_engine").AsString(),
            ["physicsFrame"] = Engine.GetPhysicsFrames(), ["processFrame"] = Engine.GetProcessFrames(),
            ["nextCollisionStops"] = CollisionStops + 1, ["deltaSeconds"] = dt,
            ["beforePose"] = Pose(beforePose), ["afterPose"] = Pose(GlobalTransform),
            ["beforeSpeed"] = beforeSpeed, ["desiredSpeed"] = desiredSpeed, ["commandedSpeed"] = Speed,
            ["beforeVelocity"] = V(beforeVelocity), ["requestedVelocity"] = V(requestedVelocity),
            ["requestedMotion"] = V(requestedVelocity * dt), ["resultVelocity"] = V(Velocity),
            ["realVelocity"] = V(GetRealVelocity()), ["positionDelta"] = V(GetPositionDelta()),
            ["actualXZ"] = actualXZ, ["expectedXZ"] = Math.Abs(Speed) * dt,
            ["stopThresholdXZ"] = Math.Abs(Speed) * dt * .50f,
            ["throttle"] = throttle, ["steeringInput"] = steeringInput, ["steeringRadians"] = _steering,
            ["footBrake"] = footBrake, ["braking"] = braking, ["parkingBrake"] = ParkingBrake,
            ["engineRunning"] = EngineRunning, ["engineWarmup"] = _engineWarmup,
            ["horseState"] = HorseState.ToString(), ["wasOnFloor"] = beforeFloor,
            ["onFloor"] = IsOnFloor(), ["onWall"] = IsOnWall(),
            ["floorNormal"] = IsOnFloor() ? V(GetFloorNormal()) : null,
            ["wallNormal"] = IsOnWall() ? V(GetWallNormal()) : null,
            ["floorMaxAngle"] = FloorMaxAngle, ["safeMargin"] = SafeMargin, ["collisionMask"] = CollisionMask,
            ["initialTravelAllowed"] = decision.Allowed, ["initialTravelReason"] = decision.Reason,
            ["finalTravelAllowed"] = finalDecision.Allowed, ["finalTravelReason"] = finalDecision.Reason,
            ["slides"] = slides,
            ["scope"] = "Explicit contact diagnostic only; snapshot before Speed=0; not a performance result."
        };
        GD.Print("act1-vehicle-collision-stop: " + _firstCollisionStop.ToJsonString());
    }

    private float ClampDriverYaw(float yaw) =>
        Mathf.Clamp(yaw, Definition.Kind == VehicleKind.Niva ? -180f : -125f, 125f);

    private bool CheckingRear => Definition.Kind == VehicleKind.Niva && !_controlsNeedRelease
        && !_rearCheckNeedsRelease && !_fleet.Suspended && Driver is { ModalOpen: false }
        && Input.IsActionPressed("sprint");

    private void AttachDriver()
    {
        if (Driver is not { } player) return;
        player.GlobalPosition = ToGlobal(Definition.Seat);
        if (_appliedDriverFov != player.ConfiguredFieldOfView)
            _camera.Fov = _appliedDriverFov = player.ConfiguredFieldOfView;
        var lean = DriverViewLean;
        // A held shoulder check must not replace the driver's own view.
        var checkingRear = CheckingRear;
        var yaw = checkingRear ? -175f : _lookYaw;
        var pitch = checkingRear ? -2f : _pitch;
        _look.RotationDegrees = new(pitch + lean.Y, yaw, lean.X);
        if (Definition.Kind == VehicleKind.Niva)
        {
            // From the road view all three pads line up with the horn and
            // spokes. Sit back only while deliberately looking down at them.
            // Track the player's angles directly, without suspension motion,
            // inertia or a tween that could survive a reset or reduced motion.
            var down = Mathf.SmoothStep(30f, 60f, -pitch);
            var forward = 1f - Mathf.SmoothStep(32f, 68f, Mathf.Abs(yaw));
            // Look between the headrests through the hatch glass.
            var shoulder = new Vector3(.28f, .03f, .09f) * Mathf.SmoothStep(118f, 167f, -yaw);
            _camera.Position = _look.Basis.Inverse() * (shoulder + Vector3.Back * (.16f * down * forward));
        }
    }

    private bool CanRotate(float yaw)
    {
        // Rotation has no linear sweep in MoveAndSlide. Sample the actual hull
        // through the arc; an endpoint test or raised/shrunken proxy misses posts
        // and low fences. The unmodified collision hull retains its floor contact.
        var steps=Math.Max(1,(int)Math.Ceiling(Math.Abs(yaw)/Mathf.DegToRad(.25f)));
        var excluded=Excluded();
        // The array is owned by this call; the queries copy the reference, so releasing
        // our wrapper here cannot invalidate them.
        using var excludedOwner = (global::Godot.Collections.Array)excluded;
        for(var i=1;i<=steps;i++)
        {
            var basis=GlobalBasis.Rotated(Vector3.Up,yaw*i/steps);
            var rotationHits=VolumeOverlaps(new(basis,GlobalPosition),_steering,excluded,1);
            using var rotationHitsOwner=(global::Godot.Collections.Array)rotationHits;
            if(rotationHits.Count>0)return false;
        }
        return true;
    }

    public bool TryFindSafeExit(out Vector3 feet)
    {
        feet = default;
        if (Driver is not { } player) return false;
        return TryFindSafeExit(player, passengerOnly: false, out feet);
    }

    // The authored arrival uses a passenger camera, not vehicle control. It
    // must leave through that same front-right door and use the ordinary checks.
    internal bool TryFindSafePassengerExit(FirstPersonController player, out Vector3 feet)
    {
        feet = default;
        return Definition.Kind == VehicleKind.Niva && Driver is null && PlacementAvailable
            && AtExitSpeed && TryFindSafeExit(player, passengerOnly: true, out feet);
    }

    private bool TryFindSafeExit(FirstPersonController player, bool passengerOnly, out Vector3 feet)
    {
        feet = default;
        var side = Definition.HullSize.X*.5f + player.BodyRadius + .19f;
        var seatZ = Definition.Kind == VehicleKind.HorseCart ? .39f : .15f;
        // Prefer the sides; a motorcycle can also be left behind its rear wheel.
        Span<Vector3> offsets = stackalloc Vector3[5];
        var count = 0;
        if (!passengerOnly) offsets[count++] = new(-side,0,seatZ);
        offsets[count++] = new(side,0,seatZ);
        if (!passengerOnly) offsets[count++] = new(-side,0,seatZ+.7f);
        offsets[count++] = new(side,0,seatZ+.7f);
        if (Definition.Kind == VehicleKind.Motorcycle)
            offsets[count++] = new(0,0,Definition.HullSize.Z*.5f+player.BodyRadius+.19f);
        var bestStep = float.PositiveInfinity;
        var exclude = Excluded();
        if (!ReferenceEquals(Driver, player)) exclude.Add(player.GetRid());
        using var excludeOwner = (global::Godot.Collections.Array)exclude;
        var space = GetWorld3D().DirectSpaceState;
        using var ray = PhysicsRayQueryParameters3D.Create(Vector3.Zero, Vector3.Down, 3);
        ray.Exclude = exclude;
        _exitShape.Height = player.StandingBodyHeight;
        _exitShape.Radius = player.BodyRadius;
        using var sweep = new PhysicsShapeQueryParameters3D {
            Shape = _exitShape, CollisionMask = 3, Exclude = exclude, Margin = .01f };
        foreach (var offset in offsets[..count])
        {
            var candidate = ToGlobal(offset);
            ray.From = candidate + Vector3.Up * 2f;
            ray.To = candidate - Vector3.Up * 2.1f;
            using var hit = space.IntersectRay(ray);
            if (hit.Count == 0 || hit["normal"].AsVector3().Y < .82f) continue;
            var ground = hit["position"].AsVector3();
            var step = Math.Abs(ground.Y - GlobalPosition.Y);
            if (step >= bestStep) continue;
            candidate = ground + Vector3.Up * .035f;
            if (Math.Abs(candidate.Y-GlobalPosition.Y) > .65f || !player.CanStandAt(candidate)) continue;
            var start = offset.X == 0
                ? ToGlobal(new(0,0,Definition.HullSize.Z*.5f+.02f))
                : ToGlobal(new(Math.Sign(offset.X)*(Definition.HullSize.X*.5f+.02f),0,offset.Z));
            start.Y = candidate.Y;
            sweep.Transform = new(Basis.Identity,start+Vector3.Up*(player.StandingBodyHeight*.5f+.025f));
            sweep.Motion = candidate-start;
            // CastMotion explicitly ignores shapes already overlapped at its
            // origin. A thin fence beside the door must not be crossed on exit.
            var overlap = space.IntersectShape(sweep,1);
            using var overlapOwner = (global::Godot.Collections.Array)overlap;
            if(overlap.Count>0)continue;
            var travel = space.CastMotion(sweep);
            if (travel.Length >= 1 && travel[0] < .995f) continue;
            feet = candidate;
            // Keep the first comfortable exit in door order. On a bank, keep
            // the shallowest valid fallback while looking for level ground.
            if (passengerOnly || Definition.Kind != VehicleKind.Niva ||
                step <= FirstPersonController.MaximumStepHeight) return true;
            bestStep = step;
        }
        return float.IsFinite(bestStep);
    }

    private global::Godot.Collections.Array<Rid> Excluded()
    {
        var exclude = new global::Godot.Collections.Array<Rid> { GetRid(), _entry.GetRid() };
        if(Driver is not null)exclude.Add(Driver.GetRid());return exclude;
    }

    private void UpdatePedalVisuals(float throttle, bool footBrake)
    {
        // The authored hinge nodes have identity rest bases; input is the same
        // command used by the drivetrain, not an independent Input poll.
        if (_visual.ThrottlePedal is { } accelerator)
            accelerator.RotationDegrees = new(Mathf.Clamp(Math.Abs(throttle), 0f, 1f) * 12f, 0f, 0f);
        if (_visual.BrakePedal is { } brake)
            brake.RotationDegrees = new(footBrake ? 8f : 0f, 0f, 0f);
    }

    private float _shownWheelPhase = float.NaN, _shownSteering = float.NaN;

    private void UpdateVisuals(float delta)
    {
        if (delta == 0) UpdatePedalVisuals(0, false);
        ApplySteeringCollision();
        if (delta <= 0 || _shownWheelPhase != _wheelPhase || _shownSteering != _steering)
        {
            _shownWheelPhase = _wheelPhase;
            _shownSteering = _steering;
            var yaw = RoadWheelYaw(_steering);
            for (var index = 0; index < _visualWheels.Length; index++)
                _visualWheels[index].Rotation = new(_wheelPhase, _visualFrontWheel[index] ? yaw : 0, 0);
        }
        // Visually switching the lamps is a pure presentation write of the same
        // boolean; the native set only happens when Headlights actually changes.
        if(_lampsVisible!=Headlights)
        { _lampsVisible=Headlights;foreach (var lamp in _visual.Lamps) lamp.Visible = Headlights; }
        if(_visual.SteeringWheel is {} steering)
            steering.RotationDegrees = new(VehicleVisualFactory.NivaSteeringTiltDegrees,0,-Mathf.RadToDeg(_steering)*2f);
        if(_visual.ParkingBrakeLever is {} parkingBrakeLever)
            parkingBrakeLever.RotationDegrees = new(ParkingBrake ? VehicleVisualFactory.NivaParkingBrakeRaisedXDegrees : 0f,0,0);
        if(_visual.Charm is {} charm)SwingCharm(charm,delta);
        if (Definition.Kind == VehicleKind.Niva)
        {
            var rpm = _mechanics?.Rpm ?? (EngineRunning ? VehicleMechanicalAudio.EstimateRpm(Definition.Kind, Speed, 0) : 0f);
            VehicleVisualFactory.SetNivaInstruments(_visual, Speed, rpm);
            PresentNiva(delta, rpm);
        }
        else if (_visual.SpeedNeedle is { } speedNeedle)
            speedNeedle.RotationDegrees = new(0, 0, 130f - Mathf.Clamp(Math.Abs(Speed) * 3.6f / 120f, 0, 1) * 260f);
        if(_visual.RadioDisplay is {} tuning)
        {
            var text=Radio?.Tuning??"— —";
            // Same string value, so an unchanged tuning label is not rewritten.
            if(tuning.Text!=text)tuning.Text=text;
        }
        // Roll around the rider's support, with the handlebar/mirrors staying
        // inside the real one-metre hull even at the maximum permitted bank.
        var visualTransform = MotorcycleLeanTransform() * NivaBodyTransform(delta);
        if (_babayFinish is not null) visualTransform.Origin += _impactTravel;
        if (_visual.Root.Transform != visualTransform) _visual.Root.Transform = visualTransform;
        if (Definition.Kind == VehicleKind.Niva) Driver?.PoseNivaDriver(_visual, delta);
        _visual.HorsePose?.UpdatePose(this,delta,Speed,_steering,HorseState);
        // Occupied-cart driver figure: visible exactly while this cart has a
        // driver, hidden otherwise. Presentation only, no physics or save role.
        // TryExit clears Driver without a following physics tick, so the figure
        // is synced eagerly there too; this call keeps every other path exact.
        SyncCartDriverFigure();
    }

    private Vector2 _charmAngle, _charmRate;
    private float _charmLastSpeed, _charmPhase;

    /// <summary>
    /// The mirror charm is a damped pendulum in the car's frame: it leans back
    /// when the car pulls away, forward under braking and outward in a turn,
    /// and trembles a little with the idling engine. Presentation only.
    /// </summary>
    private void SwingCharm(Node3D charm,float delta)
    {
        if (delta <= 0)
        {
            _charmAngle = _charmRate = Vector2.Zero;
            _charmLastSpeed = Speed;
            _charmPhase = 0f;
            charm.Rotation = Vector3.Zero;
            return;
        }
        const float gravity=9.8f, omegaSquared=38f, damping=1.6f;
        var forwardAccel=Mathf.Clamp((Speed-_charmLastSpeed)/delta,-12f,12f);
        _charmLastSpeed=Speed;
        var yawRate=-Speed/Definition.WheelBase*Mathf.Tan(_steering);
        var lateralAccel=-yawRate*Speed;
        _charmPhase+=delta*31f;
        var tremble=EngineRunning ? .35f*Mathf.Sin(_charmPhase)+.2f*Mathf.Sin(_charmPhase*1.7f) : 0f;
        var target=new Vector2(-forwardAccel/gravity,-lateralAccel/gravity);
        var accel=(target-_charmAngle)*omegaSquared-_charmRate*damping+new Vector2(tremble,tremble*.6f);
        _charmRate+=accel*delta;
        _charmAngle=(_charmAngle+_charmRate*delta).Clamp(new Vector2(-.35f,-.35f),new Vector2(.35f,.35f));
        charm.Rotation=new(_charmAngle.X,0,_charmAngle.Y);
    }

    private void SyncCartDriverFigure()
    {
        // The authored driver figure is built once with the visual and is never
        // replaced, so the name lookup is resolved once instead of every tick. The
        // visible flag is compared like the other presentation writes here.
        if (_cartDriverFigure is null) return;
        var visible = Driver is not null;
        if (_cartDriverVisible == visible) return;
        _cartDriverVisible = visible;
        _cartDriverFigure.Visible = visible;
    }

    private void Notice(string message, bool untilStopped = false)
    {
        _notice = LastRefusal = message;
        _noticeSeconds = 2.5f;
        _noticeUntilStopped = untilStopped;
    }

    internal string? CurrentNotice => _noticeSeconds > 0 ? _notice : null;

    private void UpdateReleaseHint(string? action, float dt)
    {
        // A tap on another control must not displace the one still held.
        if (action != _heldControl)
        {
            if (action is not null && _heldControl is not null && Input.IsActionPressed(_heldControl))
                action = _heldControl;
            else
            {
                _heldControl = action;
                _heldControlSeconds = 0;
                ReleaseHint = null;
            }
        }
        // Let an ordinary tap to enter finish without flashing a warning.
        if (action is null || ReleaseHint is not null) return;
        _heldControlSeconds += dt;
        if (_heldControlSeconds < .3f) return;

        // The last device can be the mouse used to dismiss the pause menu.
        // Resolve the held binding once, even if a different device resumed play.
        var pad = true;
        foreach (var binding in InputMap.ActionGetEvents(action))
        {
            if (binding is InputEventMouseButton { ButtonIndex: MouseButton.Left } && Input.IsMouseButtonPressed(MouseButton.Left))
            {
                ReleaseHint = "Отпустите левую кнопку мыши, чтобы вернуть управление.";
                return;
            }
            if (binding is InputEventKey key && Input.IsPhysicalKeyPressed(key.PhysicalKeycode))
                pad = false;
        }
        ReleaseHint = $"Отпустите {InputBindingService.ActionHint(action, pad)}, чтобы вернуть управление.";
    }

    internal string NivaHelpHint(bool pad)
    {
        if (_lightSelectionSeconds > 0 && !Headlights)
            return (HighBeams ? "Дальний" : "Ближний") + " выбран. "
                + InputBindingService.ActionHint("carry_rotate", pad) + " Включить фары";
        if (pad && !_fleet.HasPadHelp) return string.Empty;
        var key = pad ? InputBindingService.ActionHint("skip_prologue", true) : "[F1]";
        return $"Удерживайте {key} для справки";
    }

    internal enum NivaStep { ReleaseControls, Start, Starting, ReleaseBrake, Drive }

    // Starting releases the brake. Re-entering an idling car or restoring
    // a saved driver keeps the existing handbrake and ignition state.
    internal NivaStep NextNivaStep => _controlsNeedRelease ? NivaStep.ReleaseControls
        : !EngineRunning ? NivaStep.Start
        : !MotorRunning ? NivaStep.Starting
        : ParkingBrake ? NivaStep.ReleaseBrake : NivaStep.Drive;

    internal string NivaSpeedReadout()
    {
        var gear = NextNivaStep == NivaStep.Drive ? " · " + (_mechanics?.GearLabel ?? Definition.DisplayName) : string.Empty;
        var station = Radio is { Enabled: true } radio ? " · " + radio.Display : string.Empty;
        return $"{Mathf.RoundToInt(Math.Abs(Speed) * 3.6f)} км/ч" + gear + station;
    }

    public string ControlHint()
    {
        if(_noticeSeconds>0)return _notice;
        var pad=Driver?.CurrentInputDevice=="gamepad";
        string H(string action)=>InputBindingService.ActionHint(action,pad);
        var engine=Definition.Kind==VehicleKind.HorseCart?(EngineRunning?"остановить лошадь":"тронуться"):(EngineRunning?"заглушить":"завести");
        var state=Definition.Kind==VehicleKind.HorseCart
            ? HorseState switch {HorseDisposition.Wary=>"Лошадь насторожилась",HorseDisposition.Slowing=>"Лошадь сбавляет шаг",
                HorseDisposition.Refusing=>"Лошадь отказывается идти вперёд",_=>"Лошадь спокойна"}
            : $"{Mathf.RoundToInt(Math.Abs(Speed)*3.6f)} км/ч   ·   {(!EngineRunning?"двигатель выключен":MotorRunning?"двигатель работает":"запуск двигателя…")}"
                +(MotorRunning&&_mechanics is not null?" · "+_mechanics.GearLabel:string.Empty);
        var horse=Definition.Kind==VehicleKind.HorseCart;
        var parking=horse?"тормоз телеги":"стояночный тормоз";
        return Definition.DisplayName+" · "+state+(ParkingBrake?" · "+parking:"")
            +"\n"+H("move_forward")+"/"+H("move_backward")+(horse?" вперёд / осадить · ":" газ / тормоз / назад · ")
                +H("move_left")+"/"+H("move_right")+(horse?" направить":" поворот")
            +(Definition.Kind==VehicleKind.Niva?" · "+H("sprint")+" оглянуться":"")
            +"\n"+H("carry_use")+" "+engine+" · "+H("jump")+(horse?" придержать · ":" тормоз · ")
                +H("crouch")+" "+parking+(AtExitSpeed?" · "+H("interact")+" выйти":"")
            +(Definition.Kind!=VehicleKind.HorseCart?" · "+H("carry_rotate")+(Headlights?" выключить фары · ":" включить фары · ")
                +H("vehicle_high_beam")+(HighBeams?" ближний":" дальний"):"")
            +(Definition.Kind==VehicleKind.Niva?" · "+H("vehicle_wipers")+" дворники"+(pad?"":" · K омыватель"):"")
            +(_babayFinish is not null && !pad?"\nZ / X поворотники · V аварийка · G бардачок · B гудок":"")
            +(Radio is null?"":"\n"+H("carry_place")+" радио · "+(Radio.Enabled?Radio.Display:"выключено")
                +(Radio.StationCount>1?" · "+H("radio_station")+" канал":""));
    }

    public JsonObject Capture()
    {
        // A rejected hoof projection gates entry through the live placement check
        // and stays repairable in place, so it must not make the session
        // unsaveable: saving and reloading is how a player recovers from a
        // blocked cart. The record stays a pure function of the persisted state
        // (the articulated pose is re-derived and re-validated on restore), so a
        // repeated indoor round trip cannot compare two different records.
        JsonArray V(Vector3 vector)=>new(vector.X,vector.Y,vector.Z);
        var state = new JsonObject { ["propId"]=Definition.StateId,["version"]=1,["position"]=V(GlobalPosition),
            ["yawDegrees"]=CaptureYawDegrees(),["engineRunning"]=EngineRunning,["parkingBrake"]=ParkingBrake,
            ["headlights"]=Headlights,["highBeams"]=HighBeams,["wipers"]=Wipers,
            ["travelMetres"]=TotalTravelMetres,["radio"]=Radio?.Capture(),
            ["steeringRadians"]=_steering,["leanRadians"]=_motorcycleLean };
        if (Definition.Kind == VehicleKind.Niva)
        {
            if (_lampAtRear) state["workLampAtRear"] = true;
            if (_toyOnDash) state["toyOnDash"] = true;
            if (_hood.IsOpen) state["hoodOpen"] = true;
            if (_hatch.IsOpen) state["hatchOpen"] = true;
        }
        if (_babayFinish is not null)
        {
            var dirt = _babayFinish.Call("dirt_amount").AsDouble();
            if (dirt>0) state["roadDirt"] = dirt;
            var wear = _babayFinish.Call("capture_wear").AsString();
            if (wear.Length > 0) state["paintWearV1"] = wear;
        }
        return state;
    }

    private void RememberSavedYaw(float yawDegrees)
    {
        _savedYawDegrees = yawDegrees;
        _savedYawBasis = Basis;
        _hasSavedYaw = true;
    }

    private float CaptureYawDegrees()
    {
        // Godot's degrees/radians round-trip need not return the input float.
        // Preserve that input only while the actual local rotation is exactly
        // unchanged. Even a one-component change records the new live angle.
        if (!_hasSavedYaw || Basis != _savedYawBasis) RememberSavedYaw(RotationDegrees.Y);
        return _savedYawDegrees;
    }

    public bool Restore(JsonElement record)
    {
        // Validate the complete transform before applying anything from disk.
        if(record.ValueKind!=JsonValueKind.Object || !record.TryGetProperty("version",out var version)
            ||version.ValueKind!=JsonValueKind.Number||!version.TryGetInt32(out var number)||number!=1)return false;
        Vector3 position;
        try{position=VehicleDefinition.ReadVector(record.GetProperty("position"));}catch{return false;}
        if (!record.TryGetProperty("yawDegrees", out var yawValue) || yawValue.ValueKind != JsonValueKind.Number
            || !yawValue.TryGetSingle(out var yaw) || !float.IsFinite(yaw)) return false;
        if(!_fleet.IsWithinTerrain(position))return false;
        var steering=0f;
        if(record.TryGetProperty("steeringRadians",out var steeringValue)
            &&(steeringValue.ValueKind!=JsonValueKind.Number||!steeringValue.TryGetSingle(out steering)
                ||!float.IsFinite(steering)||Math.Abs(steering)>Mathf.DegToRad(Definition.SteeringDegrees)+.000001f))return false;
        var lean=0f;
        if(record.TryGetProperty("leanRadians",out var leanValue)
            &&(leanValue.ValueKind!=JsonValueKind.Number||!leanValue.TryGetSingle(out lean)
                ||!float.IsFinite(lean)||Math.Abs(lean)>.04f
                ||Definition.Kind!=VehicleKind.Motorcycle&&lean!=0))return false;
        ReleaseForSessionBoundary();
        GlobalPosition=position;RotationDegrees=new(0,yaw,0);Speed=0;Velocity=Vector3.Zero;
        RememberSavedYaw(yaw);
        _steering=steering;_motorcycleLean=lean;
        _mechanics?.Reset();
        _acceptedHorsePose = _pendingHorsePose = null;
        _rejectedHorsePose = null; _horseProjectionFailure = string.Empty;
        EngineRunning=record.TryGetProperty("engineRunning",out var engine)&&engine.ValueKind==JsonValueKind.True;
        ParkingBrake=!record.TryGetProperty("parkingBrake",out var park)||park.ValueKind!=JsonValueKind.False;
        Headlights=record.TryGetProperty("headlights",out var lights)&&lights.ValueKind==JsonValueKind.True;
        // Version-1 records written before the lamp/wiper toggles simply leave
        // both off; the optional reads keep every existing save loadable.
        HighBeams=record.TryGetProperty("highBeams",out var high)&&high.ValueKind==JsonValueKind.True;
        Wipers=record.TryGetProperty("wipers",out var wipers)&&wipers.ValueKind==JsonValueKind.True;
        if (Definition.Kind == VehicleKind.Niva)
        {
            bool Enabled(string name) => record.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
            // Restore the endpoint silently without replaying the toy's horn.
            _lampAtRear = Enabled("workLampAtRear");
            _toyOnDash = Enabled("toyOnDash");
            _hood.Reset(Enabled("hoodOpen"));
            _hatch.Reset(Enabled("hatchOpen"));
            AlignNivaItemTargets();
            PlaceToy();
            UpdateWorkLamp();
        }
        TotalTravelMetres = record.TryGetProperty("travelMetres", out var metres)
            && metres.ValueKind == JsonValueKind.Number && metres.TryGetSingle(out var value)
            && float.IsFinite(value) ? Math.Max(0, value) : 0;
        Radio?.Restore(record.TryGetProperty("radio",out var radio)&&radio.ValueKind==JsonValueKind.Object?radio:null);
        _babayFinish?.Call("restore_wear",
            record.TryGetProperty("paintWearV1", out var wear) && wear.ValueKind == JsonValueKind.String
                ? wear.GetString() ?? string.Empty : string.Empty);
        if (_babayFinish is not null && record.TryGetProperty("roadDirt",out var dirt)
            && dirt.ValueKind == JsonValueKind.Number && dirt.TryGetSingle(out var amount) && float.IsFinite(amount))
            _babayFinish.Call("set_dirt",Math.Clamp(amount,0,1));
        _controlsNeedRelease=true;UpdateVisuals(0);return true;
    }

    public bool ValidatePhysicalPlacement(out string reason)
        =>ValidatePhysicalPlacement(GlobalTransform,out reason);

    internal void SetPlacementAvailability(bool available,string reason= "")
    {
        if (available && !TryRepairHorseProjection()) { available = false; reason = _horseProjectionFailure; }
        PlacementAvailable=available;PlacementFailure=available?string.Empty:reason;
        SetMeta("placementAvailable",available);SetMeta("placementFailure",PlacementFailure);
        if(!available){Speed=0;Velocity=Vector3.Zero;_mechanics?.Block();_controlsNeedRelease=true;}
        // VIS-049: an empty body whose placement just became valid is settled onto
        // the surface it stands on. The authored clearance that protects the first
        // physics projection is not a resting pose, and a parked vehicle is never
        // moved by MoveAndSlide, so without this the wheels stay visibly hovering.
        else TrySettleOntoSupport(out _, out _, out _);
    }

    private bool ValidatePhysicalPlacement(Transform3D pose,out string reason,float? steering=null,float? lean=null)
    {
        reason=string.Empty;
        if(!_fleet.IsWithinTerrain(pose.Origin)){reason="outside the authored terrain";return false;}
        var access=_fleet.EvaluateTravel(this,pose.Origin,pose.Origin);
        if(!access.Allowed){reason="the current road graph rejects this parking: "+access.Reason;return false;}
        var exclude=PlacementExcluded();
        using var excludeOwner = (global::Godot.Collections.Array)exclude;
        var horseFrame = _horseProjectionFailure.Length != 0 && _visual.HorsePose is {} horse
            // PreparePose just re-grounded every leg of this plan, so its retained
            // soles are proven for this tick and this HorsePose.Basis; letting
            // SupportedHorseFrame reuse them skips only the duplicate Ground rays.
            ? SupportedHorseFrame(horse, horse.PreparePose(this, pose, 0, 0, _steering, HorseState, rest: true),
                freshlyPrepared: true)
            : HorseFrameForPose(pose);
        if(horseFrame is not null && !HoofEndpointClear(horseFrame,out var hoofContact))
        { reason="the actual articulated hoof pose is blocked or unsupported: "+hoofContact?.ToJsonString();return false; }
        var overlaps=PlacementOverlaps(pose,1,steering,lean);
        using var overlapsOwner=(global::Godot.Collections.Array)overlaps;
        if(overlaps.Count>0)
        {
            var contact=DescribePlacementContact(overlaps[0]);
            reason=$"the actual {contact["vehicleShape"]} intersects {contact["colliderPath"]}; shape={contact["shapePath"]}"
                +$" index={contact["shapeIndex"]}; chassisOrigin={pose.Origin}";
            return false;
        }
        var supports=0;
        foreach(var group in AppliedSupportGroups(steering,lean,pose))
        {
            var bottom=pose*group.Point;
            using var ray=PhysicsRayQueryParameters3D.Create(bottom+Vector3.Up*.24f,bottom-Vector3.Up*.42f,CollisionMask);
            ray.Exclude=exclude;
            using var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
            if(hit.Count==0||hit["normal"].AsVector3().Y<Mathf.Cos(FloorMaxAngle))continue;
            var gap=bottom.Y-hit["position"].AsVector3().Y;
            if(gap>=-.015f&&gap<=.40f)supports++;
        }
        if(supports<MinimumSupportedGroups){reason="the chassis lacks support for the required wheel/hoof groups on the actual ground";return false;}
        return true;
    }

    private IEnumerable<Vector3> SupportPoints(float? steering=null,float? lean=null)
        =>AppliedSupportGroups(steering,lean,restBindings:steering.HasValue&&lean.HasValue).Select(group=>group.Point);

    private global::Godot.Collections.Array<Rid> PlacementExcluded()
    {
        var excluded=Excluded();
        // SaveGameV3 restores the person's seated transform before possession is
        // projected; that temporary player capsule is not a world obstruction.
        if(GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player
            &&!excluded.Contains(player.GetRid()))excluded.Add(player.GetRid());
        return excluded;
    }

    internal bool TryRestoreAuthoredParking()
    {
        var basis=Basis.FromEuler(new(0,Mathf.DegToRad(Definition.YawDegrees),0));
        var exclude=PlacementExcluded();
        using var excludeOwner = (global::Godot.Collections.Array)exclude;
        // A changed object may occupy the saved position or original bay. Use
        // only a short, checked part of the existing road near authored parking.
        foreach(var distance in new[]{0f,6f,-6f,12f,-12f})
        {
            var candidate=Definition.Spawn+basis*new Vector3(0,0,distance);
            var highest=float.NegativeInfinity;var lowest=float.PositiveInfinity;var supports=0;
            foreach(var point in SupportPoints(0,0))
            {
                var sample=candidate+basis*point;
                using var ray=PhysicsRayQueryParameters3D.Create(sample+Vector3.Up*2,sample-Vector3.Up*2,CollisionMask);
                ray.Exclude=exclude;using var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
                if(hit.Count==0||hit["normal"].AsVector3().Y<Mathf.Cos(FloorMaxAngle))continue;
                var floor=hit["position"].AsVector3().Y-point.Y;
                highest=Math.Max(highest,floor);lowest=Math.Min(lowest,floor);supports++;
            }
            if(supports<_supportGroups.Count||highest-lowest>.35f)continue;
            candidate.Y=highest+.025f;
            if(!_fleet.EvaluateTravel(this,candidate,candidate).Allowed)continue;
            var pose=new Transform3D(basis,candidate);
            if(!ValidatePhysicalPlacement(pose,out _,steering:0,lean:0))continue;
            // Restore has already placed the lamp, toy and panels. A blocked
            // bay changes the parking pose without starting a new session.
            ReleaseDriverAndMotion();GlobalTransform=pose;ParkingBrake=true;
            RememberSavedYaw(RotationDegrees.Y);
            _steering=_pitch=_lookYaw=_wheelPhase=_motorcycleLean=0;_controlsNeedRelease=true;
            _acceptedHorsePose = _pendingHorsePose = null;
            _rejectedHorsePose = null; _horseProjectionFailure = string.Empty;
            // Repair only the unsafe pose. The saved ignition, lamps, mileage
            // and radio programme remain the same persistent vehicle state.
            UpdateVisuals(0);return true;
        }
        return false;
    }
}
