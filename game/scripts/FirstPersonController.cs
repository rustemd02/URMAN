using Godot;
using Urman.Core.Persistence;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class FirstPersonController : CharacterBody3D, IAccessibilitySettingsTarget
{
    private const string InteractionAction = "interact";
    // A player more than this far below the terrain height at their own X/Z has
    // left the walkable surface (world edge, hole in collision) and is put back
    // on the ground instead of falling through the world.
    private const float FallRecoveryDepth = 2.5f;
    // ponytail: two physics frames keep overlapping targets stable; replace
    // with measured dwell/angle selection if authored target density grows.
    private const int FocusSwitchFrames = 2;

    [Export(PropertyHint.Range, "1,8,0.1")]
    public float WalkSpeed { get; set; } = 2.2f;

    [Export(PropertyHint.Range, "0.02,1,0.01")]
    public float MouseSensitivity { get; set; } = 0.16f;

    [Export(PropertyHint.Range, "30,240,1")]
    public float GamepadLookSpeed { get; set; } = 105f;

    private Node3D _head = null!;
    private Camera3D _camera = null!;
    private RayCast3D _interactionRay = null!;
    private ColorRect _reticle = null!;
    private Color? _reticleTintBeforeModal;
    private Label _interactionPrompt = null!;
    private ActionPromptUi? _useCue;
    private ActionPromptUi? _walkCue;
    private InteractionTarget? _focusedTarget;
    private InteractionTarget? _focusCandidate;
    private int _focusCandidateFrames;
    private InteractionTarget? _promptTarget;
    private bool _promptTargetAvailable;
    private string _promptHint = string.Empty;
    private string _promptLabel = string.Empty;
    private Tween? _interactionPromptTween;
    private float _pitch;
    private float _gravity;
    private bool _modalOpen;
    private bool _sessionTransition;
    private bool _worldInteractionNeedsRelease;
    // One-shot actions must be released after a modal; continuous movement
    // modifiers such as sprint must not keep the whole interaction gate closed.
    private static readonly string[] ReleaseRequiredActions =
        { InteractionAction, "carry_use", "carry_place", "carry_rotate", "crouch", "jump" };
    private bool _motionBlur;
    private bool _headBob;
    private string _graphicsPreset = GraphicsQuality.DefaultPreset();
    // VIS-006 §5.6: the preset the player chose (or the adapter default) is the only
    // value that persists. Safe mode and the startup performance rescue lower the
    // effective preset for this session only and never reach UserSettingsStore.
    private string _preferredGraphicsPreset = GraphicsQuality.DefaultPreset();
    private string? _sessionGraphicsOverride;
    private string _inputDevice = "keyboard-mouse";
    /// <summary>ACT1-LANG.5: chosen starting Tatar knowledge level (none/some/fluent).</summary>
    public string TatarLanguageLevel
    {
        get => _tatarLanguageLevel;
        set => _tatarLanguageLevel = NormalizeTatarLanguageLevel(value);
    }

    private string _tatarLanguageLevel = "none";
    private string _keyboardInteractionHint = "[E]";
    private string _gamepadInteractionHint = "[A]";
    private AccessibilitySettingsSnapshot _accessibility = AccessibilitySettingsSnapshot.Default;
    private Vector3 _headBasePosition;
    private Vector3 _headStancePresentationPosition;
    private float _headBobOffset;
    private float _headSwayOffset;
    private float _cameraRoll;
    private float _fovKick;
    private float _printLensTime, _printLensFov;
    private float _baseFov = 75f;
    internal float ConfiguredFieldOfView => _baseFov;
    private float _landingDip;
    private float _landingDipTarget;
    private bool _headWasGrounded = true;
    private bool _smoothStancePresentation;
    private CarryCoordinator? _carryCoordinator;

    private void RefreshCarryCoordinator()
    {
        if (_carryCoordinator is { } current
            && GodotObject.IsInstanceValid(current)
            && current.IsInsideTree()
            && !current.IsQueuedForDeletion()) return;

        _carryCoordinator = null;
        foreach (var node in GetTree().GetNodesInGroup("carry_coordinator"))
        {
            if (node is not CarryCoordinator candidate
                || !GodotObject.IsInstanceValid(candidate)
                || !candidate.IsInsideTree()
                || candidate.IsQueuedForDeletion()) continue;
            _carryCoordinator = candidate;
            return;
        }
    }

    public bool ModalOpen => _modalOpen || _sessionTransition;
    // Presentation owners can keep a session transition held while their own
    // camera/input remain live. A real UI still pauses those presentations.
    internal bool UiModalOpen => _modalOpen;
    internal bool SessionTransitionActive => _sessionTransition;
    internal string ModalDiagnostic => $"modalFlag={_modalOpen} sessionTransition={_sessionTransition}";
    internal bool InIntro => GetParent()?.GetParent() is Act1DemoRoot { IntroVisible: true };
    internal bool InteractionNoticeActive => Time.GetTicksMsec() < _traversalNoticeUntil;
    internal string FocusedInteractionId => _focusedTarget is not null && GodotObject.IsInstanceValid(_focusedTarget)
        ? _focusedTarget.InteractionId : string.Empty;
    internal bool ShowingInteractionPrompt(string? interactionId) =>
        !string.IsNullOrEmpty(interactionId) && _promptTargetAvailable && _promptTarget is { } target
        && GodotObject.IsInstanceValid(target) && target.InteractionId == interactionId
        && _interactionPrompt.IsVisibleInTree() && !string.IsNullOrEmpty(_interactionPrompt.Text);

    /// <summary>Times the player was pushed back inside the authored world window.</summary>
    public int EdgeClamps { get; private set; }

    /// <summary>Times the player was recovered after leaving the walkable surface.</summary>
    public int FallRecoveries { get; private set; }
    internal int PresentationTransformRevision { get; private set; }

    public string CurrentInputDevice => _inputDevice;

    public string InteractionHint => FormatInteractionHint();

    public string GraphicsPreset => _graphicsPreset;

    /// <summary>"safe-mode" or "performance-rescue" while a session-only preset is active; otherwise null.</summary>
    public string? SessionGraphicsOverride => _sessionGraphicsOverride;

    public bool HeadBobEnabled => _headBob && !_accessibility.ReducedMotion;
    internal Vector3 StepEyeOffset => new(_headSwayOffset, _headBobOffset, 0);

    /// <summary>UIUX-010: presentation owners gate nonessential motion on this.</summary>
    public bool ReducedMotion => _accessibility.ReducedMotion;

    public AccessibilitySettingsSnapshot Accessibility => _accessibility;

    /// <summary>
    /// The target the interaction ray chooses. A target that is only open for
    /// a repeat (reread a finished source) must not shadow a live action
    /// behind it: the old PC's finished document boxes sit in front of its
    /// power button, and a later "switch the PC on" step was unreachable.
    /// </summary>
    internal InteractionTarget? PeekRayTarget()
    {
        _interactionRay.ForceRaycastUpdate();
        var first = _interactionRay.IsColliding() ? _interactionRay.GetCollider() as InteractionTarget : null;
        if (first is null || !first.IsRepeatOnly) return first;
        var skipped = new List<CollisionObject3D>();
        try
        {
            var current = first;
            // Up to four finished documents can share the glass of Mansur's CRT.
            for (var depth = 0; depth < 4 && current is { IsRepeatOnly: true }; depth++)
            {
                _interactionRay.AddException(current);
                skipped.Add(current);
                _interactionRay.ForceRaycastUpdate();
                current = _interactionRay.IsColliding() ? _interactionRay.GetCollider() as InteractionTarget : null;
                if (current is { IsLiveAvailable: true }) return current;
            }
            return first;
        }
        finally
        {
            foreach (var body in skipped) _interactionRay.RemoveException(body);
            _interactionRay.ForceRaycastUpdate();
        }
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        _accessibility = settings;
        if (_interactionPrompt is null)
        {
            return;
        }

        // ACT1-UI.3: prompt type and colour come from the shared theme tokens.
        UrmanUiTheme.ApplyWorldText(_interactionPrompt, settings, UrmanUiTheme.Size.WorldPrompt);
        _interactionPrompt.SetMeta("accessibilityTextScale", settings.TextScale);
        _interactionPrompt.SetMeta("accessibilityHighContrast", settings.HighContrast);
        _interactionPrompt.SetMeta("accessibilityReducedMotion", settings.ReducedMotion);
        PainterlyMaterialLibrary.SetWindMotion(!settings.ReducedMotion);
        ApplyRemarkAccessibility(settings);
        _useCue?.ApplySettings(settings);
        _walkCue?.ApplySettings(settings);
        if (settings.ReducedMotion)
        {
            _interactionPromptTween?.Kill();
            _interactionPrompt.Modulate = new Color(
                1,
                1,
                1,
                string.IsNullOrEmpty(_interactionPrompt.Text) ? 0 : 1);
        }

        if (_reticle is not null)
        {
            _reticle.Color = UrmanUiTheme.ReticleColour(settings);
            _reticle.SetMeta("accessibilityHighContrast", settings.HighContrast);
        }
    }

    /// <summary>
    /// Presentation-only rescue for machines that cannot sustain the default
    /// medium profile. It is intentionally session-scoped: the player can
    /// choose a graphics preset again in Settings, and no save/narrative state
    /// is changed by the automatic guard.
    /// </summary>
    public bool ActivateLowPerformanceFallback()
    {
        if (_graphicsPreset == "low")
        {
            return false;
        }

        _graphicsPreset = "low";
        _sessionGraphicsOverride ??= "performance-rescue";
        ApplyGraphicsPreset();
        return true;
    }

    // Dialogue shots never move the player's head or the interaction ray.
    internal Camera3D? OpenReplyView(Node3D stage, float focusDistance)
    {
        if (DisplayServer.GetName() == "headless" || !_camera.Current || VehicleControlled) return null;
        var view = new Camera3D
        {
            Name = "ReplyView", Near = .035f, Far = _camera.Far, CullMask = _camera.CullMask,
            Attributes = GraphicsQuality.Low ? null : new CameraAttributesPractical
            {
                DofBlurFarEnabled = true, DofBlurFarDistance = focusDistance,
                DofBlurFarTransition = 4f, DofBlurAmount = .22f
            }
        };
        stage.AddChild(view);
        SetCaptureBodyHidden(true);
        view.MakeCurrent();
        return view;
    }

    internal void CloseReplyView(Camera3D? view)
    {
        SetCaptureBodyHidden(false);
        if (!IsInstanceValid(view)) return;
        if (view!.IsInsideTree() && view.Current && IsInstanceValid(_camera) && _camera.IsInsideTree())
            _camera.MakeCurrent();
        view.QueueFree();
    }

    public override void _Ready()
    {
        AddToGroup("player_controller");
        AddToGroup(AccessibilityPresentation.TargetGroup);
        // UIUX-008: snapshot pristine bindings before any rebind or stored
        // settings can mutate the input map, so restore-defaults is honest.
        InputBindingService.InitializeDefaults();
        _head = GetNode<Node3D>("Head");
        _camera = GetNode<Camera3D>("Head/Camera3D");
        _interactionRay = GetNode<RayCast3D>("Head/Camera3D/InteractionRay");
        _reticle = GetNode<ColorRect>("Hud/Reticle");
        _interactionPrompt = GetNode<Label>("Hud/InteractionPrompt");
        // Keep the bottom safe margin when a result wraps to several lines.
        // Default downward growth let the final action line leave a 720p view.
        _interactionPrompt.GrowVertical = Control.GrowDirection.Begin;
        _interactionPrompt.VerticalAlignment = VerticalAlignment.Bottom;
        RefreshInteractionHints();
        // Eyes sit in front of the neck, inside the existing head capsule.
        // Keeping them over the hip axis makes even a correctly shaped coat
        // hide both boots when the player looks down. Stance and carried-object
        // movement share this head anchor, including save/vehicle restoration.
        _head.Position += Vector3.Forward * .18f;
        _headBasePosition = _head.Position;
        _headStancePresentationPosition = _headBasePosition;
        InitializeStance();
        InitializeStepMotion();
        InitializeVisibleBody();
        _gravity = (float)ProjectSettings.GetSetting("physics/3d/default_gravity").AsDouble();
        _camera.Fov = _baseFov = 75;
        Input.MouseMode = Input.MouseModeEnum.Captured;
        var safeMode = OS.GetCmdlineArgs().Contains("--urman-safe-mode", StringComparer.Ordinal);
        if (!safeMode)
        {
            ApplyGraphicsPreset();
        }
        // UIUX-007: user preferences survive cold launches independently of
        // any story save slot.
        if (UserSettingsStore.TryLoad() is { } storedSettings)
        {
            ApplySettings(storedSettings);
        }
        // Safe mode is applied after stored preferences so a saved "high" cannot
        // defeat it, and it stays session-only so it never overwrites them.
        if (safeMode)
        {
            _graphicsPreset = "low";
            _sessionGraphicsOverride = "safe-mode";
            ApplyGraphicsPreset();
        }
        AccessibilityPresentation.ApplyToTree(GetTree(), _accessibility);
    }

    public PlayerTransform CapturePortableTransform() => new(
        new(GlobalPosition.X, GlobalPosition.Y, GlobalPosition.Z),
        new(_pitch, RotationDegrees.Y, 0));

    public void ApplyPortableTransform(PlayerTransform transform)
    {
        ReleaseLadderForPlacement();
        ClearLocomotionMomentum();
        ResetStepMotion();
        PresentationTransformRevision++;
        GlobalPosition = new Vector3(
            (float)transform.Position.X,
            (float)transform.Position.Y,
            (float)transform.Position.Z);
        RotationDegrees = new Vector3(0, (float)transform.RotationDegrees.Y, 0);
        _pitch = Mathf.Clamp((float)transform.RotationDegrees.X, -82f, 82f);
        _head.RotationDegrees = new Vector3(_pitch, 0, 0);
        _head.Position = _headBasePosition;
        _headStancePresentationPosition = _headBasePosition;
        _smoothStancePresentation = false;
        Velocity = Vector3.Zero;
        // Start small until the destination's restored collision has reached
        // the physics server. A save underneath a deck must not stand up inside it.
        RestoreStanceAtDestination();
        ResetVisibleBodyMotion();
    }

    /// <summary>
    /// Applies the presentation-facing transform used when a compact zone
    /// transition places the player at a new doorway or route entrance. The
    /// destination owns the yaw so a player is not silently turned back toward
    /// the door they just used; narrative state and the saved transform remain
    /// owned by RuntimeBridge/SaveGameV3.
    /// </summary>
    public void ApplyZoneSpawn(Vector3 position, float yawDegrees)
    {
        ApplyPortableTransform(new PlayerTransform(
            new(position.X, position.Y, position.Z),
            new(0, yawDegrees, 0)));
    }

    /// <summary>
    /// Applies a physical traversal discontinuity while retaining the caller's
    /// transformed momentum and the player's current local view and stance.
    /// World-space foot plants, step interpolation, and focus belong to the
    /// source side and must not follow the player through a passage.
    /// </summary>
    internal void ApplyTraversalTransform(Transform3D destination, Vector3 velocity)
    {
        GlobalTransform = destination;
        Velocity = velocity;
        PresentationTransformRevision++;
        ResetStepMotion();
        ResetVisibleBodyMotion();

        _worldInteractionNeedsRelease = true;
        _focusedTarget = _focusCandidate = _promptTarget = null;
        _focusCandidateFrames = 0;
        SetInteractionPrompt(string.Empty);
    }

    /// <summary>
    /// Test-only look setter for Godot smoke scenes that have no real mouse
    /// device. It deliberately leaves position, velocity and collision state
    /// untouched; production input remains the only player-facing look path.
    /// </summary>
    internal void ApplySmokeLook(float pitchDegrees, float yawDegrees)
    {
        RotationDegrees = new Vector3(0, yawDegrees, 0);
        _pitch = Mathf.Clamp(pitchDegrees, -82f, 82f);
        _head.RotationDegrees = new Vector3(_pitch, 0, 0);
    }

    public GameSettingsSnapshot CaptureSettings() => new(
        _baseFov,
        MouseSensitivity,
        MotionBlur: _motionBlur,
        HeadBob: _headBob,
        GraphicsPreset: _graphicsPreset,
        InputDevice: _inputDevice,
        InputBindings: InputBindingService.Capture())
    {
        Accessibility = _accessibility,
        TatarLanguageLevel = TatarLanguageLevel
    };

    public void ApplySettings(GameSettingsSnapshot settings)
    {
        var tatarLanguageLevel = NormalizeTatarLanguageLevel(settings.TatarLanguageLevel);
        _baseFov = (float)Mathf.Clamp(settings.FieldOfView, 65, 90);
        UpdateWalkLens();
        MouseSensitivity = (float)settings.MouseSensitivity;
        _motionBlur = settings.MotionBlur;
        _headBob = settings.HeadBob;
        // Settings echo the effective preset back (CaptureSettings shows what is
        // running). An unchanged echo keeps a session-only override; picking any
        // other preset is an explicit player choice and ends it.
        if (_sessionGraphicsOverride is null
            || !string.Equals(settings.GraphicsPreset, _graphicsPreset, StringComparison.Ordinal))
        {
            _sessionGraphicsOverride = null;
            _preferredGraphicsPreset = settings.GraphicsPreset;
            _graphicsPreset = settings.GraphicsPreset;
        }
        _inputDevice = settings.InputDevice;
        // ACT1-LANG.5: this is a profile choice only. RuntimeBridge reads it
        // while creating the next New Game; applying settings never reseeds
        // the vocabulary in the active session.
        TatarLanguageLevel = tatarLanguageLevel;
        _accessibility = settings.Accessibility ?? AccessibilitySettingsSnapshot.Default;
        InputBindingService.Apply(settings.InputBindings);
        RefreshInteractionHints();
        ApplyGraphicsPreset();
        AccessibilityPresentation.ApplyToTree(GetTree(), _accessibility);
        // UIUX-007: the latest applied preferences persist for the next cold
        // launch, independent of any story save slot.
        UserSettingsStore.Save(settings with
        {
            TatarLanguageLevel = tatarLanguageLevel,
            GraphicsPreset = _preferredGraphicsPreset
        });
    }

    private static string NormalizeTatarLanguageLevel(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "some" => "some",
        "fluent" => "fluent",
        _ => "none"
    };

    internal void ObserveInputDevice(InputEvent inputEvent)
    {
        if (inputEvent is InputEventJoypadButton
            || inputEvent is InputEventJoypadMotion joypadMotion && Math.Abs(joypadMotion.AxisValue) >= 0.18f)
        {
            if (_inputDevice != "gamepad")
            {
                // AUDIO-004 diagnostics: log the switch so spurious gamepad
                // events are traceable in headless evidence runs.
                GD.Print($"input-device: gamepad via {inputEvent.AsText()} from {inputEvent.Device}");
            }

            _inputDevice = "gamepad";
        }
        else if (inputEvent is InputEventKey or InputEventMouseButton or InputEventMouseMotion)
        {
            _inputDevice = "keyboard-mouse";
        }
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (_sessionTransition) return;
        ObserveInputDevice(inputEvent);

        if (inputEvent is InputEventMouseMotion mouseMotion && Input.MouseMode == Input.MouseModeEnum.Captured && !_modalOpen && !VehicleControlled)
        {
            // Captured aiming uses physical screen motion. Relative is scaled
            // by the viewport stretch and changes sensitivity with resolution.
            RotateView(-mouseMotion.ScreenRelative.X * MouseSensitivity, -mouseMotion.ScreenRelative.Y * MouseSensitivity);
        }
    }

#if DEBUG
    // Keep the command from the same physics tick as the slide contacts.
    // A render-frame input poll can already describe a different direction.
    internal (Vector2 Input, Vector3 Feet, Vector3 Velocity, ulong PriorStepAttempt)? LastWalkRequest { get; private set; }
#endif

    public override void _PhysicsProcess(double delta)
    {
#if DEBUG
        LastWalkRequest = null;
#endif
        RefreshPhotoBookGrip();
        // RuntimeBridge may need multiple physics frames to project saved world
        // contacts. Hold the exact supplied pose until that transaction finishes.
        if (_sessionTransition)
        {
            Velocity = Vector3.Zero;
            IsSprinting = false;
            SetInteractionPrompt(string.Empty);
            return;
        }
        // The vehicle owns its seat transform and camera while occupied. Running
        // the pedestrian world clamp here would drag a moving seat onto terrain.
        if (VehicleControlled)
        {
            Velocity = Vector3.Zero;
            SetInteractionPrompt(string.Empty);
            return;
        }
        // The world guard runs before the modal gate: a modal (dialogue, menu,
        // ending) suspends movement, and a player parked outside the world during
        // one of those must still be brought back instead of waiting for input.
        RefreshCarryCoordinator();
        ClampToAuthoredWorld();
        ResolveRestoredStance();
        if (_modalOpen)
        {
            Velocity = Vector3.Zero;
            UpdateVisibleBody(delta, moving: false);
            UpdateHeadBob(delta, moving: false);
            SetInteractionPrompt(string.Empty);
            return;
        }

        var look = Input.GetVector("look_left", "look_right", "look_up", "look_down");
        RotateView(-look.X * GamepadLookSpeed * (float)delta, -look.Y * GamepadLookSpeed * (float)delta);

        if (UpdateLadderMotion(delta))
        {
            UpdateVisibleBody(delta, moving: false);
            return;
        }

        var input = Input.GetVector("move_left", "move_right", "move_forward", "move_backward");
        // GetVector already limits diagonals. Keep analogue stick strength so
        // a small deflection can also make a small movement near an address.
        var direction = Transform.Basis * new Vector3(input.X, 0, input.Y);
        var sprintRequested = !_worldInteractionNeedsRelease && Input.IsActionPressed("sprint")
            && input.LengthSquared() > .01f;
        var wantsSlide = sprintRequested && direction.Dot(Velocity) > 0f && !HasPhotoBookGrip
            && _carryCoordinator is not { HeldItem: not null } and not { ActionInProgress: true };
        if (!_worldInteractionNeedsRelease && Input.IsActionJustPressed("crouch"))
        {
            // Last tick's sprint alone must not launch a player stopping to crouch.
            var running = IsSprinting && !IsCrouching && wantsSlide;
            ToggleCrouch();
            if (running && IsCrouching) BeginSlide();
        }
        if (IsSliding && !wantsSlide) EndSlide(IsOnFloor());

        IsSprinting = !IsCrouching && sprintRequested;
        var speed = IsCrouching ? WalkSpeed * .58f : IsSprinting ? WalkSpeed * SprintMultiplier : WalkSpeed;
        ApplyHorizontalMovement(new Vector2(direction.X, direction.Z), speed, (float)delta, IsOnFloor());
        TryJumpFromGround((float)delta);
        if (!IsOnFloor()) ApplyAirGravity((float)delta);

        RefreshCarryCoordinator();
        if (_carryCoordinator is not null)
        {
            var requested = Velocity;
            Velocity = _carryCoordinator.ConstrainCarriedMovement(Velocity, (float)delta);
            _carryCoordinator.ObserveCarriedMovement(requested, Velocity);
        }
        KeepCrouchCameraClearBeforeMove(new Vector2(Velocity.X, Velocity.Z), (float)delta);
        var velocityBeforeMove = Velocity;
        var feetBeforeMove = GlobalPosition;
#if DEBUG
        LastWalkRequest = (input, feetBeforeMove, velocityBeforeMove, LastStepAttemptFrame);
#endif
        _bodyVerticalSpeedBeforeMove = velocityBeforeMove.Y;
        bool startedOnFloor = IsOnFloor() && velocityBeforeMove.Y <= .05f;
        bool climbed = velocityBeforeMove.Y <= .05f && TryWalkUpStep((float)delta);
        if (!climbed) MoveAndSlide();
        if (climbed || (startedOnFloor && IsOnFloor()))
            RecordStepTravel(GlobalPosition.Y - feetBeforeMove.Y, climbed);
        ClampToAuthoredWorld();
        KeepCrouchCameraClearAfterMove();
        UpdateVisibleBody(delta, moving: false);
        UpdateHeadBob(delta, _bodyTraveling && IsOnFloor());
        UpdateInteraction();
    }

    /// <summary>
    /// Keeps the player inside the authored terrain window and on its surface.
    /// That window is the only place with walkable collision, so without this a
    /// curious player walks off the grid, passes the end of the ground and falls
    /// through the world. The same guard recovers from any unforeseen hole
    /// instead of leaving a player falling forever.
    /// </summary>
    /// <summary>
    /// A presentation location outside the village terrain (the prologue's deep
    /// forest) owns its own walkable window while it is active: it returns the
    /// clamped position and the ground height under it. Null restores the
    /// village terrain guard.
    /// </summary>
    internal static Func<Vector3, (Vector3 Position, float Ground)>? DetachedWorldGuard { get; set; }

    /// <summary>
    /// A sealed interior volume authored below the terrain (the house wing) owns
    /// its own floor: inside it the terrain fall guard must not lift the player.
    /// </summary>
    internal static Func<Vector3, bool>? SealedInteriorVolume { get; set; }

    private void ClampToAuthoredWorld()
    {
        const float edgeMargin = 3f;
        var position = GlobalPosition;
        if (SealedInteriorVolume?.Invoke(position) == true) return;
        if (DetachedWorldGuard is { } detached)
        {
            var (inside, detachedGround) = detached(position);
            if (inside.X != position.X || inside.Z != position.Z)
            {
                GlobalPosition = inside with { Y = position.Y };
                EdgeClamps++;
            }
            if (GlobalPosition.Y < detachedGround - FallRecoveryDepth)
            {
                GlobalPosition = GlobalPosition with { Y = detachedGround + 0.05f };
                Velocity = Vector3.Zero;
                ResetVisibleBodyMotion();
                FallRecoveries++;
            }
            return;
        }
        // The west mosque courtyard wall is inside the terrain, past the old 3 m clamp.
        var clampedX = Mathf.Clamp(position.X, AgentBAct1HeightField.MinX + 1.5f, AgentBAct1HeightField.MaxX - edgeMargin);
        var clampedZ = Mathf.Clamp(position.Z, AgentBAct1HeightField.MinZ + edgeMargin, AgentBAct1HeightField.MaxZ - edgeMargin);
        if (clampedX != position.X || clampedZ != position.Z)
        {
            position = new Vector3(clampedX, position.Y, clampedZ);
            GlobalPosition = position;
            EdgeClamps++;
        }

        var ground = (float)AgentBAct1HeightField.Ground(position.X, position.Z);
        if (position.Y < ground - FallRecoveryDepth)
        {
            GlobalPosition = new Vector3(position.X, ground + 0.05f, position.Z);
            Velocity = Vector3.Zero;
            ResetVisibleBodyMotion();
            FallRecoveries++;
            GD.Print(
                $"act1-fall-recovery: count={FallRecoveries} was=({position.X:0.0},{position.Y:0.0},{position.Z:0.0}) "
                + $"ground={ground:0.0}");
        }
    }

    internal void SetSessionTransition(bool active)
    {
        if (active) ClearPhotoBookGrip();
        _sessionTransition = active;
        RefreshModalHud();
        _worldInteractionNeedsRelease = true;
        Velocity = Vector3.Zero;
        IsSprinting = false;
        _focusedTarget = _focusCandidate = _promptTarget = null;
        _focusCandidateFrames = 0;
        SetInteractionPrompt(string.Empty);
    }

    public void SetModalOpen(bool open)
    {
        if (_modalOpen != open)
            _worldInteractionNeedsRelease = true;
        _modalOpen = open;
        RefreshModalHud();
        RefreshInteractionHints();
        if (open)
        {
            SetInteractionPrompt(string.Empty);
        }

        Input.MouseMode = open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
    }

    private bool _prologueHudHidden;

    // Leave ray selection and action dispatch live. Vehicle visibility, modal
    // tint and accessibility changes can still update independently.
    internal void SetPrologueHudHidden(bool hidden)
    {
        _prologueHudHidden = hidden;
        _walkCue?.Hide();
        if (GodotObject.IsInstanceValid(_interactionPrompt)) _interactionPrompt.Visible = !hidden;
        RefreshReticleVisibility();
    }

    private void RefreshReticleVisibility()
    {
        if (GodotObject.IsInstanceValid(_reticle))
            _reticle.Modulate = _prologueHudHidden || ShowingWaterReturn ? Colors.Transparent : Colors.White;
    }

    private void RefreshModalHud()
    {
        // A load can overlap a reader or menu. The vehicle owns Reticle.Visible,
        // cinematics own Hud.Visible and accessibility owns the reticle colour.
        if (ModalOpen == _reticleTintBeforeModal.HasValue) return;
        if (_reticleTintBeforeModal is { } tint)
        {
            if (_reticle.SelfModulate == Colors.Transparent) _reticle.SelfModulate = tint;
            _reticleTintBeforeModal = null;
        }
        else
        {
            _reticleTintBeforeModal = _reticle.SelfModulate;
            _reticle.SelfModulate = Colors.Transparent;
        }
        if (ModalOpen) _walkCue?.Hide();
        SetRemarkPaused(ModalOpen);
    }

    private void RotateView(float yawDegrees, float pitchDegrees)
    {
        RotateY(Mathf.DegToRad(yawDegrees));
        _pitch = Mathf.Clamp(_pitch + pitchDegrees, -82f, 82f);
        _head.RotationDegrees = new Vector3(_pitch, 0, 0);
    }

    internal void MatchPrintLens(float fov, float? pitch = null)
    {
        if (ReducedMotion) return;
        if (pitch.HasValue) RotateView(0f, pitch.Value - _pitch);
        _printLensTime = 1.45f + LoadingScreenUi.PrintRevealSeconds;
        _printLensFov = fov;
        _camera.Fov = fov;
    }

    // The same lens eases back to the configured FOV when the house leaves the view.
    internal void FrameHillPrint(double delta)
    {
        if (ReducedMotion || ModalOpen) return;
        _printLensFov = 20f;
        _printLensTime = Mathf.Min(1.45f, _printLensTime + 2.65f * Mathf.Min(.06f, (float)delta));
    }

    private void UpdateWalkLens() => _camera.Fov = Mathf.Lerp(_baseFov + _fovKick, _printLensFov,
        Mathf.SmoothStep(0f, 1.45f, _printLensTime));

    private void UpdateHeadBob(double delta, bool moving)
    {
        SmoothStepHeight((float)delta);
        if (_smoothStancePresentation)
        {
            _headStancePresentationPosition = _headStancePresentationPosition.MoveToward(
                _headBasePosition, (float)delta * 2.8f);
            if (_headStancePresentationPosition.DistanceTo(_headBasePosition) < .001f)
            {
                _headStancePresentationPosition = _headBasePosition;
                _smoothStancePresentation = false;
            }
        }
        else _headStancePresentationPosition = _headBasePosition;

        // The restrained vertical cue follows the same measured ground path as
        // the feet. It stops after real travel stops and remains fully disabled
        // by the player's reduced-motion preference.
        var dt = (float)delta;
        var sprint = moving && (IsSprinting || IsSliding) ? 1f : 0f;
        var bobHeight = Mathf.Lerp(WalkBobHeight, SprintBobHeight, sprint) * (IsCrouching ? .5f : 1f);
        // Two dips per stride (one per foot contact) and one side sway per stride.
        var bobTarget = HeadBobEnabled && moving && !IsSliding && _stepBlendTime <= 0f
            ? -Mathf.Abs(Mathf.Sin(StridePhase * Mathf.Tau)) * bobHeight + bobHeight * .5f : 0f;
        var swayTarget = HeadBobEnabled && moving && _stepBlendTime <= 0f ? Mathf.Sin(StridePhase * Mathf.Tau) * BobSway : 0f;
        _headBobOffset = Mathf.Lerp(_headBobOffset, bobTarget, Mathf.Clamp(dt * 14f, 0f, 1f));
        _headSwayOffset = Mathf.Lerp(_headSwayOffset, swayTarget, Mathf.Clamp(dt * 10f, 0f, 1f));

        // Landing: a short dip of the head proportional to the fall speed.
        var grounded = IsOnFloor();
        if (grounded && !_headWasGrounded && !ReducedMotion && _bodyVerticalSpeedBeforeMove < -1.5f)
            _landingDipTarget = Mathf.Min(LandingDipMax, -_bodyVerticalSpeedBeforeMove * LandingDipPerMeterSecond);
        _headWasGrounded = grounded;
        _landingDip = Mathf.Lerp(_landingDip, _landingDipTarget, Mathf.Clamp(dt * 22f, 0f, 1f));
        _landingDipTarget = Mathf.MoveToward(_landingDipTarget, 0f, dt * .45f);

        _head.Position = _headStancePresentationPosition - Vector3.Up * (_stepEyeDrop + _landingDip) + StepEyeOffset;

        // Strafe lean and sprint FOV. Mouse look itself is never smoothed.
        var motion = !ReducedMotion && moving;
        var lateral = motion ? Transform.Basis.X.Dot(Velocity) / Mathf.Max(WalkSpeed, .1f) : 0f;
        var rollTarget = -Mathf.Clamp(lateral, -1f, 1f) * Mathf.DegToRad(StrafeRollDegrees);
        var horizontalSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
        var kickTarget = motion && IsSliding ? SprintFovKick * 1.4f : motion && IsSprinting
            ? SprintFovKick * Mathf.Clamp((horizontalSpeed - WalkSpeed) / Mathf.Max(WalkSpeed * (SprintMultiplier - 1f), .1f), 0f, 1f)
            : 0f;
        var roll = Mathf.Lerp(_cameraRoll, rollTarget, Mathf.Clamp(dt * 7f, 0f, 1f));
        var kick = Mathf.Lerp(_fovKick, kickTarget, Mathf.Clamp(dt * 5f, 0f, 1f));
        if (Mathf.Abs(roll) < .0002f && rollTarget == 0f) roll = 0f;
        if (kick < .01f && kickTarget == 0f) kick = 0f;
        if (roll != _cameraRoll)
        {
            _cameraRoll = roll;
            _camera.Rotation = new Vector3(_camera.Rotation.X, _camera.Rotation.Y, roll);
        }
        if (kick != _fovKick || _printLensTime > 0f)
        {
            _fovKick = kick;
            // The print blends into the current walking or sprint lens, even
            // if the player changes pace halfway through the reveal.
            if (ReducedMotion) _printLensTime = 0f;
            else if (!ModalOpen) _printLensTime = Mathf.Max(0f, _printLensTime - dt * (moving ? 2f : 1f));
            UpdateWalkLens();
        }
    }

    private void ApplyGraphicsPreset()
    {
        PainterlyMaterialLibrary.SetGraphicsPreset(_graphicsPreset);
        GraphicsQuality.Apply(GetViewport(), _graphicsPreset);
        // Readback for capture receipts: a frame taken under a session override is
        // not a frame of the player's chosen preset.
        SetMeta("graphicsPreset", _graphicsPreset);
        SetMeta("graphicsPreferredPreset", _preferredGraphicsPreset);
        SetMeta("graphicsSessionOverride", _sessionGraphicsOverride ?? string.Empty);
    }

    // A press on the first frame of a focus change belongs only to that
    // candidate. Never replay it on a different action, even on the same node.
    private readonly record struct FocusPress(InteractionTarget Node, string Id, string Prompt,
        string Document, string Dialogue, string Journal, string Zone, string Spawn, bool Repeat, ulong Frame)
    {
        public static FocusPress Capture(InteractionTarget node) => new(node, node.InteractionId,
            node.Prompt, node.DocumentId, node.DialogueId, node.JournalEntryId, node.TargetZoneId, node.TargetSpawnPointId,
            node.IsRepeatOnly, Engine.GetPhysicsFrames());

        public bool Matches(InteractionTarget node) => ReferenceEquals(Node, node)
            && Engine.GetPhysicsFrames() == Frame + 1 && Id == node.InteractionId
            && Prompt == node.Prompt && Document == node.DocumentId && Dialogue == node.DialogueId
            && Journal == node.JournalEntryId && Zone == node.TargetZoneId
            && Spawn == node.TargetSpawnPointId && Repeat == node.IsRepeatOnly;
    }

    private FocusPress? _focusPress;

    private void UpdateInteraction()
    {
        var previousPress = _focusPress;
        _focusPress = null;
        if (InIntro)
        {
            _worldInteractionNeedsRelease = true;
            SetInteractionPrompt(string.Empty);
            return;
        }
        // UI accept and world interaction can share E or the gamepad A button.
        // Input's action state survives GUI event consumption. Require a neutral
        // physics frame after a modal closes before offering any world action,
        // so the closing press cannot also repair, pick up or enter a ladder.
        if (_worldInteractionNeedsRelease)
        {
            var actions = ReleaseRequiredActions;
            if (actions.All(action => !Input.IsActionPressed(action) && !Input.IsActionJustPressed(action)))
                _worldInteractionNeedsRelease = false;
            SetInteractionPrompt(string.Empty);
            return;
        }
        RefreshCarryCoordinator();
        if (OfferLadderInteraction()) return;
        if (Time.GetTicksMsec() < _traversalNoticeUntil)
        {
            // A rejected vehicle entry or a read address uses the same brief
            // notice as traversal. Refresh the target after it expires even
            // when the player has kept looking at the same door or plaque.
            _promptTarget = null;
            // A new deliberate object action may dismiss the notice immediately;
            // a failed jump must not make the player wait before setting a box down.
            if (Input.IsActionJustPressed(InteractionAction) || Input.IsActionJustPressed("carry_use")
                || Input.IsActionJustPressed("carry_place") || Input.IsActionJustPressed("carry_rotate"))
                _traversalNoticeUntil = 0;
            else
            {
                // A short result message must not freeze the old door's focus
                // while the player looks at another object. Otherwise the next
                // deliberate press only begins the two-frame focus change and
                // its JustPressed edge is lost. Keep passive focus current;
                // the notice still displays and no action is performed here.
                ResolveFocusedTarget(PeekRayTarget());
                SetInteractionPrompt(_traversalNotice);
                return;
            }
        }
        if (_carryCoordinator is not null && _carryCoordinator.HandlePlayerInput(this, _camera, out var carryPrompt))
        {
            _focusedTarget = null;
            _focusCandidate = null;
            _promptTarget = null;
            SetInteractionPrompt(carryPrompt);
            return;
        }
        var candidate = PeekRayTarget();
        if (candidate is null && GetTree().GetFirstNodeInGroup(PhotoWorldEpiloguePresence.PhotoContextGroup)
                is PhotoWorldEpiloguePresence familyPhoto)
            candidate = familyPhoto.FamilyPhotoContextTarget(this);
        var target = ResolveFocusedTarget(candidate);
        if (target is null)
        {
            SetInteractionPrompt(string.Empty);
            return;
        }

        if (candidate is not null && candidate != target && candidate == _focusCandidate
            && Input.IsActionJustPressed(InteractionAction) && candidate.IsAvailable())
            _focusPress = FocusPress.Capture(candidate);

        var available = target.IsAvailable();
        var hint = InteractionHint;
        var completed = !available && target.GetMeta("discoveryCompleted", false).AsBool();
        if (!available && !completed)
        {
            // A shut world gate is not "nothing here": the place is authored and
            // the player is looking straight at it, so name what is missing.
            var reason = target.HeldByGate
                ? target.PresentationGateHint
                : target.IsSemanticallyAvailable() && target.HasMeta("observationBlockedHint")
                    ? target.GetMeta("observationBlockedHint").AsString()
                    : string.Empty;
            if (string.IsNullOrEmpty(reason) && _carryCoordinator is { HeldItem: not null } carry && target.IsRepeatOnly)
                reason = carry.HeldPlacementFallback();
            SetInteractionPrompt(reason);
            _promptTarget = null;
            return;
        }
        var label = available ? target.Prompt : "Осмотрено";
        if (target != _promptTarget
            || available != _promptTargetAvailable
            || !string.Equals(hint, _promptHint, StringComparison.Ordinal)
            || !string.Equals(label, _promptLabel, StringComparison.Ordinal))
        {
            _promptTarget = target;
            _promptTargetAvailable = available;
            _promptHint = hint;
            _promptLabel = label;
            SetInteractionPrompt(completed ? label : $"{hint} {label}", available ? target : null);
        }

        if (candidate == target && available
            && (Input.IsActionJustPressed(InteractionAction) || previousPress?.Matches(target) == true))
        {
            target.Interact();
        }
    }

    private InteractionTarget? ResolveFocusedTarget(InteractionTarget? candidate)
    {
        if (candidate is null || !GodotObject.IsInstanceValid(candidate))
        {
            if (_focusedTarget is { } unavailable
                // A zone change frees the previous zone's targets, so the cached
                // reference can be disposed before this branch reads it.
                && GodotObject.IsInstanceValid(unavailable)
                && string.IsNullOrEmpty(unavailable.JournalEntryId)
                && !unavailable.IsAvailable()
                && unavailable.GetMeta("discoveryCompleted", false).AsBool()
                && IsStillFocused(unavailable))
            {
                _focusCandidate = null;
                _focusCandidateFrames = 0;
                return unavailable;
            }

            _focusedTarget = null;
            _focusCandidate = null;
            _focusCandidateFrames = 0;
            return null;
        }

        if (_focusedTarget is null || !GodotObject.IsInstanceValid(_focusedTarget))
        {
            _focusedTarget = candidate;
            _focusCandidate = null;
            _focusCandidateFrames = 0;
            return _focusedTarget;
        }

        if (candidate == _focusedTarget)
        {
            _focusCandidate = null;
            _focusCandidateFrames = 0;
            return _focusedTarget;
        }

        if (candidate != _focusCandidate)
        {
            _focusCandidate = candidate;
            _focusCandidateFrames = 1;
        }
        else
        {
            _focusCandidateFrames++;
        }

        if (_focusCandidateFrames >= FocusSwitchFrames)
        {
            _focusedTarget = candidate;
            _focusCandidate = null;
            _focusCandidateFrames = 0;
        }

        return _focusedTarget;
    }

    internal bool WithinInteractionReach(Vector3 center, float radius)
    {
        var reach = _interactionRay.TargetPosition.Length() + radius;
        return _interactionRay.GlobalPosition.DistanceSquaredTo(center) <= reach * reach;
    }

    private bool IsStillFocused(InteractionTarget target)
    {
        if (!GodotObject.IsInstanceValid(target) || !target.IsInsideTree())
        {
            return false;
        }

        var toTarget = target.GlobalPosition - _camera.GlobalPosition;
        var maxDistance = _interactionRay.TargetPosition.Length() + 0.3f;
        if (toTarget.LengthSquared() > maxDistance * maxDistance)
        {
            return false;
        }

        return (-_camera.GlobalTransform.Basis.Z).Normalized().Dot(toTarget.Normalized()) >= 0.9f;
    }

    internal void ShowWalkCue(bool visible, bool facingTrail = true)
    {
        if (!visible || ModalOpen || !_prologueHudHidden || _interactionPrompt.Visible)
        {
            _walkCue?.Hide();
            return;
        }
        if (_walkCue is null)
        {
            _walkCue = new ActionPromptUi { Name = "WalkCue", OffsetTop = -116, OffsetBottom = -60 };
            GetNode<CanvasLayer>("Hud").AddChild(_walkCue);
            _walkCue.ApplySettings(_accessibility);
        }
        if (facingTrail)
            _walkCue.Present(InputBindingService.ActionHint("move_forward", _inputDevice == "gamepad"),
                "Идти по следам", ActionPromptUi.Symbol.Walk);
        else
            _walkCue.Present(string.Empty, "Найдите свет в окне за дорогой", ActionPromptUi.Symbol.Look);
    }

    private void SetInteractionPrompt(string text, InteractionTarget? action = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            _promptTarget = null;
            _promptTargetAvailable = false;
            _promptHint = string.Empty;
            _promptLabel = string.Empty;
        }

        if (_prologueHudHidden)
            _interactionPrompt.Visible = _promptTarget is { ShowPromptInPrologue: true } && _promptTargetAvailable;

        // Retain the complete readable label and its visibility/tween contract.
        // SelfModulate hides only its ink, leaving the formatted child visible.
        if (action is not null)
        {
            if (_useCue is null)
            {
                _useCue = new ActionPromptUi { Name = "UseCue" };
                _interactionPrompt.AddChild(_useCue);
                _useCue.ApplySettings(_accessibility);
            }
            _walkCue?.Hide();
            _useCue.Present(_promptHint, _promptLabel, ActionPromptUi.ForTarget(action.InteractionId, action.Prompt));
            _interactionPrompt.SelfModulate = Colors.Transparent;
        }
        else if (_useCue is { Visible: true })
        {
            _useCue.Hide();
            _interactionPrompt.SelfModulate = Colors.White;
        }
        if (string.Equals(_interactionPrompt.Text, text, StringComparison.Ordinal)) return;

        var wasVisible = !string.IsNullOrEmpty(_interactionPrompt.Text);
        var isVisible = !string.IsNullOrEmpty(text);
        _interactionPrompt.Text = text;
        _interactionPromptTween?.Kill();

        if (!isVisible)
        {
            _interactionPrompt.Modulate = new Color(1, 1, 1, 0);
            return;
        }

        if (ReducedMotion || wasVisible)
        {
            _interactionPrompt.Modulate = new Color(1, 1, 1, 1);
            return;
        }

        _interactionPrompt.Modulate = new Color(1, 1, 1, 0);
        _interactionPromptTween = CreateTween();
        _interactionPromptTween.TweenProperty(
            _interactionPrompt,
            "modulate",
            new Color(1, 1, 1, 1),
            0.1f);
    }

    private string FormatInteractionHint()
    {
        return _inputDevice == "gamepad" ? _gamepadInteractionHint : _keyboardInteractionHint;
    }

    // InputMap has no change signal; existing settings/modal boundaries are
    // the invalidation points, keeping the physics prompt path allocation-free.
    private void RefreshInteractionHints()
    {
        _keyboardInteractionHint = InputBindingService.ActionHint(InteractionAction, false);
        _gamepadInteractionHint = InputBindingService.ActionHint(InteractionAction, true);
    }
}
