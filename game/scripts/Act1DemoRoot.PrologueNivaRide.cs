using Godot;
using Urman.Core.Persistence;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1DemoRoot
{
    // N2.2 prologue (beat sheet P3-P4): after the forest teaser cuts to
    // black, Aidar rides the last stretch to Kara-Urman on the Niva's front
    // passenger seat. The car follows the entry road to the stop where the
    // world's parked Niva stands. The player can stay for the full road or
    // arrive by montage; the language conversation is offered voluntarily.
    private Node3D? _rideNiva;
    private Camera3D? _rideCamera;
    private CanvasLayer? _playerHudForRide;
    private bool _playerHudWasVisibleForRide;
    private VehicleController? _parkedNivaForRide;
    private bool _parkedNivaWasVisible;
    private Vector2 _rideLook;
    private Vector2 _rideActionFrom, _rideActionTarget, _rideFramedLook, _rideGateFrom, _rideSpeaker;
    private float _rideActionElapsed = -1f;
    private bool _rideLookManual;
    private int _rideDriverHead = -1;
    private double _rideCaptionRemaining;
    private Label? _rideCaptionCue;
    private static readonly Vector3 RideCameraRest = new(.42f, 1.44f, .30f);

    private const string PrologueRideDialogue = RuntimeBridge.NivaLanguageDialogueId;
    private const string PhotoNivaArrivalScene = "urman.fullgame:scene/pw-niva-arrival";
    private const string PhotoNivaArrivalDialogue = "urman.fullgame:dialogue/pw-niva-arrival-d00";
    private Node3D? _photoNivaPresentation;
    private FirstPersonController? _photoNivaPlayer;
    private object? _photoNivaSession;
    private object? _photoNivaFailedSession;
    private object? _photoNivaPrologueSession;
    private bool _photoNivaLanguageActive;
    private Task<bool> _photoNivaLanguageWrite = Task.FromResult(true);
    private bool _photoNivaPhysicsEnabled, _photoNivaInputEnabled, _photoNivaExitPending;
    private ulong _photoNivaReleasedFrame;
    private AudioStreamPlayer? _photoNivaScore;
    private float _photoNivaScoreElapsed;

    private void UpdatePhotoNivaScore(float delta, bool paused, float metresToStop)
    {
        if (_photoNivaScore is { } playing) playing.StreamPaused = paused;
        if (paused || DisplayServer.GetName() == "headless") return;
        // The fields belong to the radio and the forest to the engine alone;
        // the score rises as the car comes out of the trees onto the village street.
        if (!_photoNivaVillageStarted && _photoNivaApproachDistance < PhotoNivaApproachLength - 45f) return;
        var reprise = _photoNivaRollIn && _photoNivaJourneyCutPlaced;
        _photoNivaScoreElapsed += delta;
        if (_photoNivaScore is null)
        {
            var track = reprise ? "res://assets/audio/act1/foley/coach_score.wav"
                : "res://assets/audio/act1/sound_mood/there-is-a-place-scott-buckley.mp3";
            if (AudioSettingsService.LoadSound(track) is not { } stream) return;
            AudioSettingsService.EnsureBuses();
            _photoNivaScore = new AudioStreamPlayer
            {
                Name = "PhotoNivaScore",
                // The reprise belongs inside the cabin. The exterior bus
                // filters away the upper strings as if behind the glass.
                Bus = reprise ? VehicleCabinAudio.CabinBus : AudioSettingsService.AmbienceBus,
                Stream = stream,
                VolumeDb = reprise ? -10f : -60f
            };
            AddChild(_photoNivaScore);
            _photoNivaScore.Play(reprise ? 16.64f : 0f);
        }
        if (reprise) return;
        // Full under the village reveal, settling under babai's last lines at the gate.
        var gain = Mathf.SmoothStep(0f, 6f, _photoNivaScoreElapsed)
            * Mathf.Lerp(.42f, 1f, Mathf.SmoothStep(0f, 40f, metresToStop));
        _photoNivaScore.VolumeDb = -15f + Mathf.LinearToDb(Mathf.Max(.001f, gain));
    }

    private void ReleasePhotoNivaScore()
    {
        _photoNivaScoreElapsed = 0f;
        if (_photoNivaScore is not { } score) return;
        _photoNivaScore = null;
        if (!IsInstanceValid(score)) return;
        // Let the music breathe out under the arrival conversation instead of cutting.
        score.StreamPaused = false;
        var fade = score.CreateTween();
        fade.TweenProperty(score, "volume_db", -60f, 6.0);
        fade.TweenCallback(Callable.From(score.QueueFree));
    }

    internal bool PhotoNivaArrivalActive => _photoNivaPresentation is { } presentation
        && IsInstanceValid(presentation) && ReferenceEquals(presentation, _rideNiva);

    internal bool PhotoNivaRideInMotion => PhotoNivaArrivalActive && _photoNivaDriving;

    internal bool OwnsPhotoNivaArrival => UsesPhotoWorldsCampaign && !StudioPreviewMode
        && _playerSessionSelected && !_photoWorldReplay
        && _bridge is { } bridge && IsInstanceValid(bridge)
        && bridge.ActiveSceneId == PhotoNivaArrivalScene && bridge.SessionIdentity is { } session
        && !ReferenceEquals(session, _photoNivaFailedSession);

    internal bool CanPauseStagedPhotoNivaArrival(FirstPersonController player) => IsInsideTree()
        && !_orderlyShutdownRequested && !MainMenuVisible && !_menuBusy
        && ReferenceEquals(player, _player) && !player.UiModalOpen && OwnsPhotoNivaArrival
        && _bridge?.SessionIdentity is { } session && _main.TryBeginStagedArrival(session);

    private bool IsCurrentPhotoNivaArrival(object session, bool allowLiveMenu = false) => PhotoNivaArrivalActive
        && IsInsideTree() && !IsQueuedForDeletion() && !_orderlyShutdownRequested
        && ReferenceEquals(session, _photoNivaSession)
        && _bridge is { } bridge && IsInstanceValid(bridge) && bridge.IsInsideTree()
        && ReferenceEquals(session, bridge.SessionIdentity) && bridge.ActiveSceneId == PhotoNivaArrivalScene
        && !bridge.IsPhotoBookProjectionDeferred && !bridge.NeedsPhysicalRecovery
        && _photoNivaPlayer is { } player && IsInstanceValid(player) && player.IsInsideTree()
        && (!player.SessionTransitionActive || _photoNivaStagedArrival)
        && ((!MainMenuVisible && !_menuBusy)
            || (allowLiveMenu && ReferenceEquals(_menuReturnSession, session)
                && ReferenceEquals(_menuReturnBridge, bridge)));

    private void UpdatePhotoNivaArrival(double delta)
    {
        // Only a live passage through the prologue offers this conversation.
        // Continue directly into arrival reconstructs only an earned gate aftermath.
        if (UsesPhotoWorldsCampaign && !StudioPreviewMode && _playerSessionSelected
            && !MainMenuVisible && !_menuBusy && !_photoWorldReplay
            && _bridge is { IsDebugSession: false } openingBridge && IsInstanceValid(openingBridge)
            && !openingBridge.IsPhotoBookProjectionDeferred
            && openingBridge.ActiveSceneId == PhotoWorldPrologueSceneId
            && openingBridge.SessionIdentity is { } prologueSession)
            _photoNivaPrologueSession = prologueSession;

        if (_photoNivaPresentation is not null
            && (_photoNivaSession is not { } activeSession || !IsCurrentPhotoNivaArrival(activeSession, allowLiveMenu: true)))
            ReleasePhotoNivaArrival();
        if (_photoNivaPresentation is not null && !_photoNivaDriving) UpdateParkedPhotoNivaCue((float)delta);

        if (MainMenuVisible && _photoNivaDriving)
        {
            UpdatePhotoNivaDrive((float)delta);
            return;
        }

        if (!UsesPhotoWorldsCampaign || StudioPreviewMode || _orderlyShutdownRequested
            || !_playerSessionSelected || MainMenuVisible || _menuBusy || _photoWorldReplay
            || _bridge is not { } bridge || !IsInstanceValid(bridge) || !bridge.IsInsideTree()
            || bridge.ActiveSceneId != PhotoNivaArrivalScene || bridge.SessionIdentity is not { } session
            || bridge.IsPhotoBookProjectionDeferred || bridge.NeedsPhysicalRecovery
            || ReferenceEquals(session, _photoNivaFailedSession)
            || _player is not { } player || !IsInstanceValid(player) || !player.IsInsideTree()
            || (player.SessionTransitionActive && _photoNivaPresentation is not null && !_photoNivaStagedArrival))
            return;

        if (_photoNivaPresentation is null)
        {
            var staged = _main.TryBeginStagedArrival(session);
            // Let the existing driver's deferred seating finish against its old
            // owner before another session can reuse the ride fields.
            if (_rideNiva is not null || Engine.GetProcessFrames() <= _photoNivaReleasedFrame + 3
                || player.UiModalOpen || (!staged && (player.SessionTransitionActive || !player.IsOnFloor()
                    || !player.CanStandAt(player.GlobalPosition) || _main.ConnectedWorld?.ActiveZoneId != "village_day"))) return;
            var niva = staged ? null : FindParkedPhotoNiva();
            if (!staged && niva is null) return;
            try
            {
                _ = bridge.RequireDialogue(PhotoNivaArrivalDialogue);
                var droveFromPrologue = staged || ReferenceEquals(session, _photoNivaPrologueSession);
                if (GetTree().GetFirstNodeInGroup("dialogue_ui") is not DialogueUi dialogue || dialogue.IsOpen)
                    return;
                var definition = niva?.Definition ?? LoadBabayNivaDefinition()
                    ?? throw new InvalidOperationException("The authored Niva definition is unavailable.");
                var visual = VehicleVisualFactory.Build(definition);
                _photoNivaPresentation = _rideNiva = visual.Root;
                _photoNivaSession = session;
                _photoNivaStagedArrival = staged;
                _photoNivaStagedPlaced = false;
                _photoNivaArrivalFailure = null;
                _photoNivaPrologueSession = null;
                _photoNivaLanguageActive = false;
                _photoNivaLanguageWrite = Task.FromResult(true);
                _photoNivaPhotoInspected = _photoNivaPhotoShown = false;
                _photoNivaBookClosedForHome = false;
                _photoNivaBookInspection = _photoNivaBookShowing = 0f;
                _photoNivaEvidenceClock = -1f;
                var openingProps = bridge.SelectWorldProps();
                _photoNivaMittenTaken = YardMechanism.Flag(openingProps, W01Controller.PrologueMittenKey, "taken");
                _photoNivaGateDone = YardMechanism.Flag(openingProps, W01Controller.PrologueMittenKey, "gateSeen");
                _photoNivaPlayer = player;
                _photoNivaPhysicsEnabled = player.IsPhysicsProcessing();
                _photoNivaInputEnabled = player.IsProcessingUnhandledInput();
                _rideNiva.Name = "PhotoWorldNivaArrival";
                _rideNiva.SetMeta("presentationOnly", true);
                _rideNiva.SetMeta("presentationOwner", nameof(Act1DemoRoot));
                if (VillageSeason.Winter)
                    _rideNiva.GetNode<MeshInstance3D>("NivaBody").SetInstanceShaderParameter("morning_ice", 1f);
                _main.AddChild(_rideNiva);
                _rideNiva.GlobalTransform = niva?.GlobalTransform
                    ?? new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(definition.YawDegrees)), definition.Spawn);
                _rideCamera = new Camera3D { Name = "PhotoWorldPassengerCamera", Position = RideCameraRest,
                    Near = .045f, Fov = Mathf.Min(player.GetNode<Camera3D>("Head/Camera3D").Fov, 62f) };
                _rideNiva.AddChild(_rideCamera);
                BuildPrologueDriver();
                ResetPassengerLook();
                _photoNivaDriverGazeRest = _driverGazeTarget?.Position ?? Vector3.Zero;
                _rideShake = Vector2.Zero;
                _rideLook = new(35f, 0f);
                ApplyPrologueRideLook();
                if (niva is not null) BindParkedPhotoNiva(niva);
                _playerHudForRide = player.GetNodeOrNull<CanvasLayer>("Hud");
                if (_playerHudForRide is { } hud)
                {
                    _playerHudWasVisibleForRide = hud.Visible;
                    hud.Visible = false;
                }
                // The camera travels, the physical player does not. Main supplies
                // the canonical arrival save pose until the village is placed.
                player.Velocity = Vector3.Zero;
                player.SetPhysicsProcess(false);
                player.SetProcessUnhandledInput(false);
                _rideCamera.MakeCurrent();
                DialogueUi.ChoiceAccepted += OnPhotoNivaArrivalChoice;
                if (droveFromPrologue) BeginPhotoNivaDrive(visual);
                else if (PhotoNivaGatePending) BeginPhotoNivaParkedGate(visual);
                else
                {
                    PrologueDreamCut.Release(fadeSeconds: .5);
                    PresentParkedPhotoNiva();
                    _photoNivaFarewellToken = _prologueCaptionToken;
                }
                if (staged) _main.NotifyStagedArrivalCabinReady(session, _photoNivaStagingSun);
                UpdateRouteCue();
                // Migrate saves from the retired pocket-mitten ending without
                // replaying its cinematic. gateSeen remains the durable guard.
                if (_photoNivaMittenTaken && !_photoNivaGateDone) CompletePhotoNivaGate();
            }
            catch (Exception error)
            {
                _photoNivaFailedSession = session;
                PrologueDreamCut.Cancel(fadeSeconds: .5);
                ReleasePhotoNivaArrival();
                GD.PushWarning($"PhotoWorld Niva arrival presentation failed: {error.Message}");
                if (staged)
                {
                    _main.ReportStagedArrivalCabinFailure(session, error.Message);
                    if (!MainMenuVisible) BuildMainMenu();
                    _mainMenu?.ShowStatus("Не удалось подготовить поездку. Загрузите последнее сохранение или начните новую игру.");
                }
                else player.NotifyTraversal("Не удалось открыть разговор в Ниве. Подойдите к машине, чтобы продолжить.");
            }
        }

        if (_photoNivaDriving)
        {
            UpdatePhotoNivaDrive((float)delta);
            return;
        }

        if (_photoNivaLanguageActive && IsCurrentPhotoNivaArrival(session)
            && !player.UiModalOpen && _pauseMenu?.IsOpen != true
            && GetTree().GetFirstNodeInGroup("dialogue_ui") is DialogueUi { IsOpen: false }
            && _photoNivaLanguageWrite.IsCompleted && _shutdownSavesInFlight == 0)
        {
            // ChoiceAccepted follows the language node's existing checkpoint.
            // Esc only ends this live offer; it never manufactures a response.
            PresentParkedPhotoNiva(speak: false);
            FinishPhotoNivaLanguageChoice();
        }

        if (IsCurrentPhotoNivaArrival(session) && !_photoNivaExitPending && !PhotoNivaDrivePaused && !PhotoNivaDialogueOpen)
            UpdateRideLook(false, (float)delta);
    }

    private bool HandlePhotoNivaArrivalInput(InputEvent inputEvent)
    {
        // The passenger owns input while the pedestrian controller is suspended.
        if (PhotoNivaArrivalActive && _photoNivaPlayer is { } passenger && IsInstanceValid(passenger)
            && !passenger.UiModalOpen && !PhotoNivaDrivePaused)
            passenger.ObserveInputDevice(inputEvent);
        if (inputEvent is InputEventMouseMotion motion && !motion.ScreenRelative.IsZeroApprox()
            && Input.MouseMode == Input.MouseModeEnum.Captured && !_photoNivaExitPending
            && _photoNivaSession is { } lookSession && IsCurrentPhotoNivaArrival(lookSession)
            && !PhotoNivaDrivePaused && !PhotoNivaDialogueOpen
            && !PhotoNivaBeforeFirstBlink && (_photoNivaJourneyCut < 0f
                || _photoNivaJourneyCut == 0f && !_photoNivaArrivalRequested && PhotoNivaBookIsClosing
                || _photoNivaRollIn && _photoNivaJourneyCutPlaced)
            && (_photoNivaGateClock < 0f || !_photoNivaDriving))
        {
            var sensitivity = _photoNivaPlayer!.MouseSensitivity;
            TakePassengerLook();
            _rideLook -= motion.ScreenRelative * sensitivity;
            ApplyPrologueRideLook();
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (HandlePhotoNivaEvidenceInput(inputEvent)) return true;
        if (_photoNivaDriving && _photoNivaRideChoiceShown && PhotoNivaRideChoiceDue
            && _photoNivaJourneyCut < 0f && _photoNivaGateClock < 0f && _photoNivaArrivalFailure is null
            && _photoNivaPrimary is { } choice && choice.IsVisibleInTree()
            && !PhotoNivaDrivePaused && !PhotoNivaDialogueOpen
            && inputEvent.IsActionPressed("move_forward") && Input.IsActionJustPressed("move_forward"))
        {
            _photoNivaKeepRiding = true;
            _photoNivaRideChoiceShown = false;
            choice.Hide();
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (_photoNivaDriving && _photoNivaSession is { } driveSession && IsCurrentPhotoNivaArrival(driveSession)
            && !PhotoNivaDrivePaused && !PhotoNivaDialogueOpen
            && inputEvent is not InputEventKey { Echo: true }
            && !inputEvent.IsActionPressed("pause") && inputEvent.IsActionPressed("skip_prologue"))
        {
            if (_photoNivaGateClock >= 0f) CompletePhotoNivaGate();
            else BeginPhotoNivaJourneyCut(requested: true);
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (_photoNivaDriving) return false;
        if (_photoNivaSession is not { } session || !IsCurrentPhotoNivaArrival(session)
            || _photoNivaExitPending || _photoNivaPlayer?.UiModalOpen != false
            || _menuBusy || PhotoNivaDrivePaused || PhotoNivaDialogueOpen || inputEvent is InputEventKey { Echo: true }
            || !inputEvent.IsActionPressed("interact")) return false;
        if (!_photoNivaLanguageActive)
        {
            _photoNivaExitPending = true;
            _ = ExitPhotoNivaArrivalAsync(session);
        }
        GetViewport().SetInputAsHandled();
        return true;
    }

    private void OnPhotoNivaArrivalChoice(string dialogueId, string choiceId)
    {
        if (_photoNivaSession is not { } session || !IsCurrentPhotoNivaArrival(session)) return;
        if (dialogueId == PrologueRideDialogue)
        {
            _photoNivaLanguageWrite = ApplyPhotoNivaLanguageChoiceAsync(_bridge!, session, choiceId, _photoNivaLanguageWrite);
            // The reply WAVs predate the shortened text. Accept the real choice,
            // then close before DialogueUi starts an incompatible recording.
            if (_photoNivaLanguageActive)
                (GetTree().GetFirstNodeInGroup("dialogue_ui") as DialogueUi)?.CloseIfDialogue(PrologueRideDialogue);
            // ChoiceAccepted can arrive after Esc. Still present its write result.
            _photoNivaLanguageActive = true;
            return;
        }
        if (dialogueId != PhotoNivaArrivalDialogue || choiceId != "exit-niva" || _photoNivaExitPending) return;
        _photoNivaExitPending = true;
        _ = ExitPhotoNivaArrivalAsync(session);
    }

    private bool FinishPhotoNivaLanguageChoice()
    {
        _photoNivaLanguageActive = false;
        if (_photoNivaLanguageWrite.GetAwaiter().GetResult()) return true;
        GD.PushWarning("PhotoWorld Niva: the language setting could not be recorded.");
        ShowPrologueCaption("Не удалось сохранить выбор языка. Проверьте его в настройках.", 4);
        return false;
    }

    private async Task<bool> ApplyPhotoNivaLanguageChoiceAsync(RuntimeBridge bridge, object session,
        string choiceId, Task previousWrite)
    {
        try
        {
            // Serialize answers, but a rejected setting must not veto a later choice.
            await previousWrite;
            if (!IsCurrentPhotoNivaArrival(session)) return false;
            var level = PrologueRideLanguageLevelForChoice(choiceId);
            if (level is null || await bridge.SetTatarLanguageLevelAsync(level, session)) return true;
            // The profile is applied before the world prop. Retry once without
            // replaying the dialogue or overriding a subsequent manual edit.
            if (!IsCurrentPhotoNivaArrival(session)) return false;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            return IsCurrentPhotoNivaArrival(session) && _photoNivaPlayer!.TatarLanguageLevel == level
                && await bridge.SetTatarLanguageLevelAsync(level, session);
        }
        catch (Exception error)
        {
            if (IsCurrentPhotoNivaArrival(session))
                GD.PushWarning($"PhotoWorld Niva language choice failed: {error.Message}");
            return false;
        }
    }

    private async Task ExitPhotoNivaArrivalAsync(object session)
    {
        try
        {
            // Let the cabin's input frame finish before the normal interaction
            // dispatch/checkpoint hands control back to the standing player.
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!IsCurrentPhotoNivaArrival(session)) return;
            // Let the optional setting settle before the independent Home checkpoint.
            await _photoNivaLanguageWrite;
            if (!IsCurrentPhotoNivaArrival(session)) return;
            var bridge = _bridge!;
            if (!TryPlacePhotoNivaPassengerExit(session))
            {
                ShowPrologueCaption("У пассажирской двери пока негде встать. Попробуйте ещё раз.", 4);
                return;
            }
            if (!await bridge.DispatchInteractionAsync("urman.fullgame:interaction/pw-niva-stop")
                && IsCurrentPhotoNivaArrival(session))
            {
                PresentParkedPhotoNiva(speak: false);
                ShowPrologueCaption("Не удалось выйти. Попробуйте ещё раз.", 3);
            }
        }
        catch (Exception error)
        {
            GD.PushWarning($"PhotoWorld Niva exit failed: {error.Message}");
            if (IsCurrentPhotoNivaArrival(session))
            {
                PresentParkedPhotoNiva(speak: false);
                ShowPrologueCaption("Не удалось выйти. Попробуйте ещё раз.", 3);
            }
        }
        finally
        {
            // Rejected/cancelled exit restores only this session's hidden body.
            // Main keeps a successful Home intent until deferred route consume.
            if (IsInsideTree()) _main.CancelNivaPassengerExit(session);
            if (ReferenceEquals(session, _photoNivaSession)) _photoNivaExitPending = false;
        }
    }

    private void ReleasePhotoNivaArrival()
    {
        if (_photoNivaPresentation is not { } presentation) return;
        ReleasePhotoNivaDrive();
        ReleasePhotoNivaLapBook();
        ReleasePrologueOverlay();
        var player = _photoNivaPlayer;
        var passengerLanded = _photoNivaSession is not null && ReferenceEquals(_photoNivaSession, _bridge?.SessionIdentity)
            && _bridge?.ActiveSceneId == "urman.fullgame:scene/pw-home";
        var releaseTransition = _photoNivaStagedArrival && _photoNivaStagedPlaced && passengerLanded;
        ReleasePhotoNivaStagingLight();
        _photoNivaStagedArrival = _photoNivaStagedPlaced = false;
        _photoNivaArrivalFailure = null;
        _photoNivaPresentation = null;
        _photoNivaSession = null;
        _photoNivaPlayer = null;
        _photoNivaExitPending = false;
        _photoNivaLanguageActive = false;
        _photoNivaLanguageWrite = Task.FromResult(true);
        _photoNivaReleasedFrame = Engine.GetProcessFrames();
        DialogueUi.ChoiceAccepted -= OnPhotoNivaArrivalChoice;
        if (IsInsideTree())
            (GetTree().GetFirstNodeInGroup("dialogue_ui") as DialogueUi)?.CloseIfDialogue(PhotoNivaArrivalDialogue);
        if (ReferenceEquals(presentation, _rideNiva))
        {
            _driver = null;
            _driverSkeleton = null;
            _driverGazeTarget = null;
            // ApplyZoneSpawn starts crouched. The passenger's physics tick is
            // suspended until after the camera cut, but this landing is live.
            if (passengerLanded && player is not null && IsInstanceValid(player) && player.IsInsideTree()
                && !player.VehicleControlled)
                player.ResolveRestoredStance();
            ReleasePrologueRide(restoreSessionTransition: false);
        }
        else if (IsInstanceValid(presentation)) presentation.QueueFree();
        if (player is not null && IsInstanceValid(player) && player.IsInsideTree())
        {
            if (releaseTransition) player.SetSessionTransition(false);
            player.SetPhysicsProcess(_photoNivaPhysicsEnabled);
            player.SetProcessUnhandledInput(_photoNivaInputEnabled);
            if (IsInsideTree() && (MainMenuVisible || _pauseMenu?.IsOpen == true || _orderlyShutdownRequested
                || GetTree().GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true }))
                player.SetModalOpen(true);
        }
        if (IsInsideTree() && !_orderlyShutdownRequested) UpdateRouteCue();
    }

    // The village leg: the far-bank lane, the bridge and the FAP street, north up the
    // main street, once round Мәйдан and back to the arrival stop. Built from the
    // street axes so it can never drift from the roads it drives on.
    private static readonly Vector3[] PrologueRidePath = BuildPrologueRidePath();

    private const float RideLane = 1.3f;

    /// <summary>The village-leg polyline, for route diagnostics.</summary>
    internal static IReadOnlyList<Vector3> RideRoute => PrologueRidePath;

    private static Vector3[] BuildPrologueRidePath()
    {
        // The old x=69 lane now runs through a moved yard. Follow the same
        // far-bank polyline that owns the visible street and the terrain.
        var path = Act1ConnectedWorld.FarBankPlot().Roads.Single(road => road.Id == "yar-north")
            .Points.Take(3).Reverse().Select(point => new Vector3(point.X, 0, point.Y)).ToList();
        path.AddRange(new Vector3[]
        {
            new(58f, 0, -25f), new(47f, 0, -25f), new(44f, 0, -25f), new(41.5f, 0, -25f), new(38.5f, 0, -25f), new(37f, 0, -24f), new(32f, 0, -24.2f),
        });
        // Offset the real axes to the vehicle's right-hand side.
        void Lane(IReadOnlyList<Vector2> axis, float lateral)
        {
            for (var i = 0; i < axis.Count; i++)
            {
                var incoming = (axis[i] - axis[Math.Max(0, i - 1)]).Normalized();
                var outgoing = (axis[Math.Min(axis.Count - 1, i + 1)] - axis[i]).Normalized();
                if (incoming == Vector2.Zero) incoming = outgoing;
                if (outgoing == Vector2.Zero) outgoing = incoming;
                var n0 = new Vector2(-incoming.Y, incoming.X);
                var n1 = new Vector2(-outgoing.Y, outgoing.X);
                var miter = (n0 + n1).Normalized();
                var at = axis[i] + miter * (lateral / Mathf.Max(.5f, miter.Dot(n1)));
                if (path.Count == 0 || path[^1].DistanceTo(new(at.X, 0, at.Y)) > .05f)
                    path.Add(new(at.X, 0, at.Y));
            }
        }
        // Relayout v3: the straight FAP street (Урман урамы) west to the main street, north
        // along Тукай урамы past the arrival stop to Мәйдан, once round the square's garden
        // (west of the main street, z 33-63) and back south to the stop by the house.
        Lane(AgentBAct1Layout.FapBranchAxis.Reverse().ToArray(), RideLane);
        Lane(new[] { new Vector2(-0.5f, -24f) }.Concat(AgentBAct1Layout.MainRoadAxis
            .Where(p => p.Y > -24f && p.Y <= -1.5f).Reverse()).ToArray(), RideLane);
        // Past the arrival stop on the east half: the sign and bench of the stop stand on the west verge.
        path.Add(new(1.3f, 0, 2f)); path.Add(new(1.3f, 0, 10f)); path.Add(new(-1.3f, 0, 25f));
        Lane(new[] { new Vector2(0f, 25f), new Vector2(0f, 40f), new Vector2(0f, 52f) }, RideLane);
        // Round Мәйдан on its paved carriageway, then south again.
        foreach (var point in AgentBAct1Layout.PlazaDriveAxis) path.Add(new(point.X, 0, point.Y));
        // Back south to the house: babai's yard stands on the street (relayout v3 stage 5), so
        // the Niva pulls over on the west verge just north of the yard, clear of the gate path,
        // Alsu's walk and the arrival-east junction.
        Lane(new[] { new Vector2(0f, 30f), new Vector2(0f, 21f) }, RideLane);
        path.Add(new(-1.3f, 0, 17f));
        return path.ToArray();
    }

    /// <summary>First point of the actual route within reach, including the
    /// middle of long segments, searching forward from <paramref name="after"/>.</summary>
    private static float RideMark(float x, float z, float after = 0f, float reach = 6f)
    {
        var walked = 0f;
        var target = new Vector2(x, z);
        for (var index = 1; index < PrologueRidePath.Length; index++)
        {
            var a = new Vector2(PrologueRidePath[index - 1].X, PrologueRidePath[index - 1].Z);
            var b = new Vector2(PrologueRidePath[index].X, PrologueRidePath[index].Z);
            var direction = b - a; var length = direction.Length();
            if (length < .001f) continue;
            var minimum = Mathf.Max(0, (after - walked) / length);
            if (minimum <= 1)
            {
                if (a.Lerp(b, minimum).DistanceTo(target) <= reach) return walked + minimum * length;
                var from = a - target; var aa = direction.LengthSquared();
                var bb = 2 * from.Dot(direction); var cc = from.LengthSquared() - reach * reach;
                var discriminant = bb * bb - 4 * aa * cc;
                if (discriminant >= 0)
                {
                    var enter = (-bb - Mathf.Sqrt(discriminant)) / (2 * aa);
                    if (enter >= minimum && enter <= 1) return walked + enter * length;
                }
            }
            walked += length;
        }
        return after;
    }

    private async Task RunPrologueNivaRideAsync()
    {
        if (_main is null || _player is null)
        {
            return;
        }

        _main.SwitchZone("village_day", "arrival");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInsideTree() || _prologueSkipRequested) return;
        var definition = LoadBabayNivaDefinition();
        if (definition is null)
        {
            GD.PushError("act1-prologue-ride: the authored Niva definition is unavailable; keeping the arrival opening.");
            return;
        }

        _player.SetSessionTransition(true);
        _playerHudForRide = _player.GetNodeOrNull<CanvasLayer>("Hud");
        if (_playerHudForRide is not null)
        {
            _playerHudWasVisibleForRide = _playerHudForRide.Visible;
            _playerHudForRide.Visible = false;
        }

        var visual = VehicleVisualFactory.Build(definition);
        _rideNiva = visual.Root;
        _rideNiva.Name = "PrologueNivaRide";
        _rideNiva.SetMeta("presentationOnly", true);
        _rideNiva.SetMeta("visualOnly", true);
        _rideNiva.SetMeta("presentationOwner", nameof(Act1DemoRoot));
        _main.AddChild(_rideNiva);
        _rideCamera = new Camera3D
        {
            Name = "PrologueRideCamera",
            // The factory Niva is left-hand drive; the front passenger seat
            // sits on +X, eye height above the seat cushion.
            // A little further back and a narrower lens: at 75+ degrees the cabin read as a
            // wide-angle action-cam shot (author feedback 2026-09-29).
            Position = RideCameraRest,
            Fov = Mathf.Min(_player.GetNodeOrNull<Camera3D>("Head/Camera3D")?.Fov ?? 75f, 62f)
        };
        _rideNiva.AddChild(_rideCamera);
        // A warm dome light: the cabin was a cold grey box against the white road.
        _rideNiva.AddChild(new OmniLight3D
        {
            Name = "PrologueCabinLight",
            Position = new(0f, 1.5f, .05f),
            LightColor = new Color(1f, .86f, .66f),
            LightEnergy = .5f,
            LightSpecular = 0f,
            OmniRange = 2.6f,
            ShadowEnabled = false
        });
        BuildPrologueDriver();
        ResetPassengerLook();
        // Aidar wakes toward the person speaking, then can look out through the windshield.
        _rideLook = new(35f, 0f);
        ApplyPrologueRideLook();
        _player.SetModalOpen(false);

        _parkedNivaForRide = (GetTree().GetFirstNodeInGroup("vehicle_fleet") as VehicleFleet)
            ?.Vehicles.FirstOrDefault(vehicle => vehicle.Definition.Id == definition.Id);
        if (_parkedNivaForRide is not null)
        {
            _parkedNivaWasVisible = _parkedNivaForRide.Visible;
            _parkedNivaForRide.Visible = false;
        }

        _rideCamera.MakeCurrent();
        if (_prologueCaption is not null) _prologueCaption.Visible = false;
        DialogueUi.ChoiceAccepted += OnPrologueRideChoice;
        var rideStarted = Time.GetTicksMsec();
        var dialogueUi = GetTree().GetFirstNodeInGroup("dialogue_ui") as DialogueUi;
        var bridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;

        // Leg A (author feedback 2026-09-29): the long winter road from the
        // district bus stop, through the fields and the forest the road cuts.
        _approachRoad = new PrologueApproachRoad();
        _main.AddChild(_approachRoad);
        var approach = _approachRoad;
        PlaceOnApproach(approach, 18f, snap: true);
        // Jolted awake: slumped against the window, then up with a start.
        var waking = new Vector2(62f, -32f);
        _rideLook = _player.ReducedMotion ? new(35f, -2f) : waking;
        ApplyPrologueRideLook();
        FadePrologueBlackout(visible: false);
        if (!_player.ReducedMotion) DriverShakeAwake();
        var roadTime = 0f;
        var captionFreeAt = 0.0;
        var rememberedDream = false;
        var driven = 0f;
        var speed = 0f;
        var calibrationOpened = false;
        var calibrationCaptioned = false;
        var barkIndex = 0;
        var barks = new (float At, string Id)[]
        {
            (1f, "prologue-ride-bark-nightmare"), (48f, "prologue-ride-bark-wake"), (95f, "prologue-ride-bark-bus"), (122f, "prologue-ride-bark-radio"), (160f, "prologue-ride-bark-kazan"),
            (205f, "prologue-ride-bark-sign"), (ApproachForestAt - 40f, "prologue-ride-bark-field"),
            (ApproachForestAt + 10f, "prologue-ride-bark-forest"), (ApproachForestAt + 150f, "prologue-ride-bark-marat")
        };
        const float calibrationAt = 265f;
        var total = PrologueApproachRoad.RoadLength + 18f;
        while (IsInsideTree() && driven < total - 4f)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!IsInsideTree() || !ReferenceEquals(_rideNiva, visual.Root) || !IsInstanceValid(visual.Root)) return;
            if (_prologueSkipRequested) break;
            var delta = (float)GetProcessDeltaTime();
            var talking = dialogueUi?.IsOpen == true;
            UpdateRideLook(talking, delta);
            roadTime += delta;
            if (!_rideLookManual && !talking && !_player.ReducedMotion)
            {
                var speaker = PassengerSpeakerLook();
                _rideLook = waking.Lerp(speaker, Mathf.SmoothStep(0f, .55f, roadTime))
                    .Lerp(PhotoNivaRoadGaze, Mathf.SmoothStep(4.5f, 7.5f, roadTime));
                ApplyPrologueRideLook();
            }
            var target = talking ? 3f : driven > ApproachForestAt - 20f ? 6.5f : 8.5f;
            speed = Mathf.MoveToward(speed, target, 2.2f * delta);
            driven += speed * delta;
            var before = _rideNiva.GlobalPosition;
            PlaceOnApproach(approach, 18f - driven, snap: false);
            SpinRideWheels(visual, before);
            SetPassengerNivaDrive(visual, speed);
            if (!_player.ReducedMotion) TickRideRoad(delta, speed);
            // The authored metre marks own every voice and radio cue.
            // Put the unvoiced thought in a gap long enough to finish it.
            while (barkIndex < barks.Length && driven >= barks[barkIndex].At)
                captionFreeAt = roadTime + RideBark(bridge, barks[barkIndex++].Id) + .35;
            if (!rememberedDream && !talking && roadTime >= 8.05f && roadTime >= captionFreeAt
                && (calibrationOpened || calibrationAt - driven > 45f)
                && (barkIndex == barks.Length || barks[barkIndex].At - driven > 45f))
            {
                rememberedDream = true;
                ShowPrologueCaption("Сон. Просто сон… Лес, следы на снегу, этот голос за спиной.", 5);
            }
            if (!calibrationOpened && driven >= calibrationAt && bridge is not null)
            {
                calibrationOpened = true;
                bridge.OpenDialogueUi(PrologueRideDialogue);
            }
            if (calibrationOpened && !calibrationCaptioned && dialogueUi?.IsOpen != true)
            {
                calibrationCaptioned = true;
                captionFreeAt = roadTime + 5.25;
                ShowPrologueCaption($"Татарский в разговорах: {LanguageLevelLabel(_player.TatarLanguageLevel)}. Это можно поменять в настройках.", 5);
            }
            if (approach.EdgeFigure is { Visible: true } figure && _rideNiva.GlobalPosition.Z < figure.GlobalPosition.Z + 12f)
                figure.Visible = false;
        }

        GD.Print($"act1-prologue: approach road {driven:0}m {(Time.GetTicksMsec() - rideStarted) / 1000.0:0.0}s skipped={_prologueSkipRequested}");
        var villageLegStarted = Time.GetTicksMsec();
        // Through the trees into the village: a short dip, not a loading screen.
        if (!_prologueSkipRequested && IsInsideTree())
        {
            FadePrologueBlackout(visible: true);
            await PrologueWaitAsync(.45);
        }
        if (!IsInsideTree() || !ReferenceEquals(_rideNiva, visual.Root)) return;
        if (_prologueSkipRequested)
        {
            ReleasePrologueRide();
            return;
        }
        ReleaseApproachRoad();

        // Leg B: the far bank, the whole bridge and the village street home.
        var villageLength = 0f;
        for (var index = 1; index < PrologueRidePath.Length; index++)
            villageLength += PrologueRidePath[index - 1].DistanceTo(PrologueRidePath[index]);
        PlaceRideAt(0);
        if (!_prologueSkipRequested) FadePrologueBlackout(visible: false);
        // Tour of the village: each remark waits for the previous one to finish
        // and for the car to reach its place, so nothing talks over anything.
        var northLeg = RideMark(0f - RideLane, 9f, 60f);
        // Мәйдан is on the right going north (west of the main street, z 33-63); the car goes
        // once round its garden, then back south past Яңа урам (on the right) to the house.
        var squareAt = RideMark(-12f, 58.8f, northLeg, 2f);
        var villageBarks = new (float At, string Id)[]
        {
            (3f, "prologue-ride-bark-bridge"),
            (RideMark(32f, -24.2f), "prologue-ride-bark-fap"),
            (RideMark(0f, -10f), "prologue-ride-bark-street"),
            (northLeg + 6f, "prologue-ride-bark-edge"),
            (RideMark(0f - RideLane, 26f, northLeg), "prologue-ride-bark-square-road"),
            (squareAt, "prologue-ride-bark-square"),
            (RideMark(-21.5f, 48f, squareAt, 2f), "prologue-ride-bark-square-year"),
            (RideMark(-12f, 37.4f, squareAt, 2f), "prologue-ride-bark-fields"),
            (RideMark(0f + RideLane, 30f, squareAt + 20f), "prologue-ride-bark-back"),
            (RideMark(0f + RideLane, 16f, squareAt + 20f), "prologue-ride-bark-lower-street"),
            (RideMark(0f + RideLane, 5f, squareAt + 20f), "prologue-ride-bark-home")
        };
        var villageBark = 0;
        var nextBarkReady = 0.0;
        var along = 0f;
        speed = 4.5f;
        while (IsInsideTree() && along < villageLength)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!IsInsideTree() || !ReferenceEquals(_rideNiva, visual.Root) || !IsInstanceValid(visual.Root)) return;
            if (_prologueSkipRequested) break;
            var delta = (float)GetProcessDeltaTime();
            UpdateRideLook(dialogueUi?.IsOpen == true, delta);
            var remaining = villageLength - along;
            // Slow past the square so it can be seen from the passenger seat.
            var onRing = along >= squareAt - 12f && along <= squareAt + 48f;
            speed = Mathf.MoveToward(speed, remaining < 12f ? 1.6f : onRing ? 3.2f : along > northLeg ? 5.2f : 4.2f, 1.8f * delta);
            along += speed * delta;
            var before = _rideNiva.GlobalPosition;
            PlaceRideAt(MathF.Min(along / villageLength, 1f), eased: false);
            SpinRideWheels(visual, before);
            SetPassengerNivaDrive(visual, speed);
            if (!_player.ReducedMotion) TickRideRoad(delta, speed);
            _prologueElapsed += delta;
            if (villageBark < villageBarks.Length && along >= villageBarks[villageBark].At && _prologueElapsed >= nextBarkReady)
            {
                var id = villageBarks[villageBark++].Id;
                // The next remark waits for this one - its voice clip when there is one.
                nextBarkReady = _prologueElapsed + RideBark(bridge, id) + 1.5;
            }
        }
        if (_rideNiva is not null) SetPassengerNivaDrive(visual, 0f, running: false);
        if (!_prologueSkipRequested) await PrologueWaitAsync(2.2);
        if (!IsInsideTree() || !ReferenceEquals(_rideNiva, visual.Root)) return;
        GD.Print($"act1-prologue: village leg {(Time.GetTicksMsec() - villageLegStarted) / 1000.0:0.0}s");

        FadePrologueBlackout(visible: true);
        await PrologueWaitAsync(.3);
        if (ReferenceEquals(_rideNiva, visual.Root)) ReleasePrologueRide();
    }

    private PrologueApproachRoad? _approachRoad;
    private const float ApproachForestAt = 18f - PrologueApproachRoad.ForestStart;

    // Distance along the approach road (local Z runs toward -Z); the body
    // yaws smoothly into the road's direction and rests on its surface.
    private void PlaceOnApproach(PrologueApproachRoad road, float localZ, bool snap)
    {
        if (_rideNiva is null) return;
        var here = road.RoadPoint(localZ) + Vector3.Right * 1.35f;
        var ahead = road.RoadPoint(localZ - 3f) + Vector3.Right * 1.35f;
        var forward = ahead - here;
        var yaw = Mathf.Atan2(-forward.X, -forward.Z);
        var pitch = Mathf.Atan2(forward.Y, new Vector2(forward.X, forward.Z).Length());
        var smoothing = snap ? 1f : 1f - MathF.Exp(-6f * (float)GetProcessDeltaTime());
        _rideNiva.Rotation = new Vector3(Mathf.LerpAngle(_rideNiva.Rotation.X, pitch, smoothing), Mathf.LerpAngle(_rideNiva.Rotation.Y, yaw, smoothing), 0);
        _rideNiva.GlobalPosition = here;
    }

    // These passenger scenes animate the car along an authored route. Their
    // motor sound supplies the same RPM estimate to the dial, without running
    // a second drivetrain or writing to the parked vehicle's saved mileage.
    private static void SetPassengerNivaDrive(VehicleVisualFactory.Visual? visual, float speed,
        bool running = true, VehicleMechanicalAudio? audio = null, bool paused = false)
    {
        if (!running) speed = 0f;
        var throttle = running ? .35f : 0f;
        var rpm = running ? VehicleMechanicalAudio.EstimateRpm(VehicleKind.Niva, speed, throttle) : 0f;
        audio?.SetState(VehicleKind.Niva, running, speed, throttle, paused, rpm);
        if (visual is not null) VehicleVisualFactory.SetNivaInstruments(visual, speed, rpm);
    }

    private void SpinRideWheels(VehicleVisualFactory.Visual visual, Vector3 before)
    {
        if (_rideNiva is null) return;
        var turn = before.DistanceTo(_rideNiva.GlobalPosition) / .345f;
        foreach (var wheel in visual.Wheels) wheel.RotateX(-turn);
    }

    private void TickPassengerCaption(float delta)
    {
        if (_prologueCaption is not { } caption) return;
        if (_rideCaptionRemaining > 0)
        {
            _rideCaptionRemaining -= delta;
            if (_rideCaptionRemaining <= 0) caption.Visible = false;
        }
        LayoutPhotoNivaControls();
    }

    private void LayoutPhotoNivaControls()
    {
        if (_photoNivaControls is not { } row || !IsInstanceValid(row)
            || _photoNivaEvidenceCue is not { } cue || _photoNivaPrimary is not { } primary) return;
        var settings = _photoNivaPlayer?.Accessibility ?? AccessibilitySettingsSnapshot.Default;
        if (!ReferenceEquals(_rideCaptionCue, cue) || !Equals(_photoNivaCueSettings, settings))
        {
            _rideCaptionCue = cue;
            _photoNivaCueSettings = settings;
            primary.ApplySettings(settings);
            UrmanUiTheme.ApplyWorldText(cue, settings, UrmanUiTheme.Size.Button);
        }
        // Use the lower film bar while it is free. Reserve the actual height
        // of a wrapped subtitle, including at the largest text setting.
        var bottom = _prologueCaption is { Visible: true } caption ? -caption.Size.Y - 42f : -10f;
        var strip = Mathf.Max(56f, GetViewport().GetVisibleRect().Size.Y * PhotoNivaBarShare - 20f);
        var top = bottom - Mathf.Max(strip, row.GetCombinedMinimumSize().Y);
        if (!Mathf.IsEqualApprox(row.OffsetBottom, bottom) || !Mathf.IsEqualApprox(row.OffsetTop, top))
        {
            row.OffsetBottom = bottom;
            row.OffsetTop = top;
        }
    }

    private void ResetPassengerLook()
    {
        _rideDriverHead = _driverSkeleton?.FindBone("Head") ?? -1;
        _rideSpeaker = Vector2.Zero;
        _rideLookManual = false;
        _rideActionElapsed = -1f;
        _rideCaptionRemaining = 0;
    }

    private void TakePassengerLook()
    {
        if (_rideActionElapsed >= 0f) _rideLook = _rideFramedLook;
        _rideLookManual = true;
        _rideActionElapsed = -1f;
        if (_photoNivaDriving) _photoNivaGazeTaken = true;
    }

    // Work in the passenger seat frame. Road vibration belongs to the camera,
    // never to the point it is trying to hold in the composition.
    private static Vector2 PassengerAim(Vector3 at)
    {
        var offset = at - RideCameraRest;
        return new(Mathf.RadToDeg(Mathf.Atan2(-offset.X, -offset.Z)),
            Mathf.RadToDeg(Mathf.Atan2(offset.Y, new Vector2(offset.X, offset.Z).Length())));
    }

    private Vector2 PassengerSpeakerLook()
    {
        // Leave the steering wheel and a strip of road on the other side of
        // the frame. Use the seated head, not the standing character's origin.
        if (_rideSpeaker.X > 0f) return _rideSpeaker;
        if (_rideDriverHead < 0 || _driverSkeleton is not { } rig || !IsInstanceValid(rig)
            || _rideNiva is not { } car || _driverSeatOffset.IsZeroApprox()) return new(54f, -5f);
        var head = car.ToLocal(rig.ToGlobal(rig.GetBoneGlobalPose(_rideDriverHead).Origin));
        var aim = PassengerAim(head);
        // Lock the composition once seated. Following each small motion of
        // his head would transfer the animation's vibration to the viewer.
        _rideSpeaker = new(Mathf.Clamp(aim.X - 18f, 44f, 63f), Mathf.Clamp(aim.Y - 4f, -10f, 1f));
        return _rideSpeaker;
    }

    // A deliberate look at the print is a new starting point, even when the
    // player was already looking out of the side window. Any further real
    // motion takes over from the current angle, including mid-transition.
    private void FramePassengerAction(Vector2 target)
    {
        _rideLookManual = false;
        _rideActionFrom = _rideFramedLook = _rideActionElapsed >= 0f ? _rideFramedLook : _rideLook;
        // The book still sees the requested gaze immediately. Only the
        // camera interpolates, so its availability windows stay unchanged.
        _rideLook = _rideActionTarget = target;
        _rideActionElapsed = _photoNivaPlayer?.ReducedMotion == true ? -1f : 0f;
        ApplyPrologueRideLook();
    }

    private void UpdatePassengerAction(float delta)
    {
        _rideActionElapsed += delta;
        var showing = ShowingPrintToMansur;
        var target = _rideActionTarget;
        if (showing && _photoNivaPlayer?.ReducedMotion != true)
        {
            // His question, the reply, the detail on the print, then the
            // question back. The authored caption clock owns every pause.
            var time = _photoNivaEvidenceClock;
            var page = _photoNivaLapBook is { } book && IsInstanceValid(book)
                ? PassengerAim(book.Position) : new Vector2(30f, -22f);
            var pair = new Vector2(page.X + 8f, page.Y + 6f);
            var speaker = PassengerSpeakerLook();
            var attention = Mathf.SmoothStep(3.55f, 4.95f, time)
                - Mathf.SmoothStep(6.95f, 8.35f, time) + Mathf.SmoothStep(10.2f, 11.85f, time);
            target = _rideLook.Lerp(pair, Mathf.SmoothStep(0f, .45f, time)).Lerp(speaker, attention);
            _rideActionTarget = target;
        }
        var duration = Mathf.Clamp(_rideActionFrom.DistanceTo(_rideLook) / 57f, .52f, 1.65f);
        if (_photoNivaPlayer?.ReducedMotion == true) duration = .01f;
        var blend = Mathf.SmoothStep(0f, duration, _rideActionElapsed);
        _rideFramedLook = _rideActionFrom.Lerp(target, blend);
        if (!showing && blend >= 1f)
        {
            _rideLook = _rideFramedLook;
            _rideActionElapsed = -1f;
        }
        ApplyPrologueRideLook();
    }

    private Vector2 PassengerRoadLook()
    {
        if (_rideNiva is not { } car) return PhotoNivaRoadGaze;
        var view = new Vector2(3f, -3f);
        if (!_photoNivaVillageStarted && _approachRoad is { } road)
        {
            // Lead the bend in the actual road, without ever aiming at the
            // optional forest figure. Looking for it remains the player's act.
            var z = PhotoNivaApproachStartZ - _photoNivaApproachDistance;
            var ahead = road.ToGlobal(PhotoNivaApproachPoint(Mathf.Max(PhotoNivaApproachEndZ, z - 28f)));
            var point = car.ToLocal(ahead + Vector3.Up * 1.35f);
            if (point.Z < -3f)
            {
                var curve = PassengerAim(point);
                view.X += Mathf.Clamp(curve.X, -12f, 12f) * .75f;
                view.Y += Mathf.Clamp(curve.Y, -3f, 3f) * .45f;
            }
            return view;
        }

        // Hold the view through the windscreen on crossing, then let the
        // passenger notice the actual porch through the right-hand window.
        var bridgeZ = Act1ConnectedWorld.RavineBridgeZ;
        var bridgeX = (float)AgentBAct1HeightField.RavineCentre(bridgeZ);
        var destination = _photoNivaVillageLength - _photoNivaVillageDistance < 46f
            ? AgentBAct1Layout.HouseDoorPortalCenter + Vector3.Up * 1.2f
            : new Vector3(bridgeX, car.GlobalPosition.Y + 1.35f, bridgeZ);
        var local = car.ToLocal(destination);
        if (local.Z > -1f) return view;
        var angle = PassengerAim(local);
        var distance = new Vector2(local.X, local.Z).Length();
        var weight = (1f - Mathf.SmoothStep(21f, 38f, distance)) * Mathf.SmoothStep(1f, 10f, -local.Z);
        return view.Lerp(new Vector2(Mathf.Clamp(angle.X, -38f, 24f), Mathf.Clamp(angle.Y - 2f, -6f, 5f)), weight);
    }

    private void UpdateRideLook(bool talking, float delta)
    {
        UpdateRideRadio(delta);
        if (talking || PhotoNivaBeforeFirstBlink) return;
        var look = Input.GetVector("look_left", "look_right", "look_up", "look_down");
        if (look.IsZeroApprox())
        {
            if (_photoNivaDriving && _photoNivaJourneyCut < 0f && _photoNivaGateClock < 0f)
                UpdatePhotoNivaGaze(delta);
            return;
        }
        TakePassengerLook();
        _rideLook -= look * delta * (_photoNivaPlayer?.GamepadLookSpeed ?? _player?.GamepadLookSpeed ?? 105f);
        ApplyPrologueRideLook();
    }

    // Babai's talk on the road: authored lines with Tatar density variants,
    // shown as subtitles; the car keeps going.
    private double RideBark(RuntimeBridge? bridge, string localTextId)
    {
        if (bridge is null) return 0;
        var text = bridge.ResolveText($"urman.chapter1:text/{localTextId}");
        _ = bridge.ObserveVocabularyTextAsync(text, $"urman.chapter1:text/{localTextId}");
        if (localTextId == "prologue-ride-bark-radio") StartRideRadio();
        // The forest closes in: the music thins out and dies before the trees.
        else if (localTextId == "prologue-ride-bark-field") RadioCatchesName();
        var voiced = PrologueVoice.PlayText(this, $"urman.chapter1:text/{localTextId}", bridge.TatarLanguageLevel);
        var shown = Math.Max(Math.Clamp(text.Length / 15.0, 4.5, 11), voiced + .8);
        ShowPrologueCaption("Мансур бабай: " + text, shown);
        return shown;
    }

    private static string LanguageLevelLabel(string level) => level switch
    {
        "fluent" => "свободно — бабай говорит по-татарски",
        "some" => "немного понимаю — вперемешку с русским",
        _ => "почти не знаю — по-русски, татарские слова по одному"
    };

    private void ReleaseApproachRoad()
    {
        PrologueVoice.Stop();
        StopRideRadio(1.5);
        if (_approachRoad is not null && IsInstanceValid(_approachRoad)) _approachRoad.QueueFree();
        var hadRoad = _approachRoad is not null;
        _approachRoad = null;
        // Drain wrappers on the frame after the road is really gone.
        if (hadRoad && IsInsideTree())
            GetTree().CreateTimer(.05).Timeout += ManagedHeap.Quiesce;
    }

    private void ApplyPrologueRideLook()
    {
        _rideLook.X = Mathf.Clamp(_rideLook.X, -95f, 105f);
        _rideLook.Y = Mathf.Clamp(_rideLook.Y, -45f, 40f);
        var look = _rideActionElapsed >= 0f ? _rideFramedLook : _rideLook;
        var shake = _rideLookManual || _player?.ReducedMotion == true ? Vector2.Zero : _rideShake;
        if (_rideCamera is not null) _rideCamera.RotationDegrees = new(look.Y + shake.Y, look.X + shake.X, shake.Y * .6f);
    }

    private static VehicleDefinition? LoadBabayNivaDefinition()
    {
        try
        {
            foreach (var definition in VehicleDefinition.Load("res://content/vehicles/act1_vehicles.v1.json"))
            {
                if (definition.Id == "babay-niva") return definition;
            }
        }
        catch (Exception error)
        {
            GD.PushError($"act1-prologue-ride: vehicle definitions failed to load: {error}");
        }
        return null;
    }

    // Distance-parameterised placement over the authored polyline with
    // smooth ends; the car banks its yaw toward the active segment and the
    // body rests on the terrain like the parked runtime vehicles.
    private void PlaceRideAt(float progress, bool eased = true, IReadOnlyList<Vector3>? route = null)
    {
        if (_rideNiva is null) return;
        route ??= PrologueRidePath;
        var shaped = eased ? progress * progress * (3f - 2f * progress) : progress;
        var total = 0f;
        for (var index = 1; index < route.Count; index++)
        {
            total += route[index - 1].DistanceTo(route[index]);
        }
        var target = shaped * total;
        var walked = 0f;
        var position = route[0];
        var forward = route[1] - route[0];
        var next = 1;
        for (var index = 1; index < route.Count; index++)
        {
            var segment = route[index] - route[index - 1];
            var length = segment.Length();
            if (walked + length >= target || index == route.Count - 1)
            {
                var local = Mathf.Clamp((target - walked) / MathF.Max(length, .0001f), 0f, 1f);
                position = route[index - 1] + segment * local;
                forward = segment;
                next = index;
                break;
            }
            walked += length;
        }
        var yaw = Mathf.Atan2(-forward.X, -forward.Z);
        var bridgeX = (float)AgentBAct1HeightField.RavineCentre(Act1ConnectedWorld.RavineBridgeZ);
        float GroundAt(Vector3 point) => MathF.Abs(point.Z - Act1ConnectedWorld.RavineBridgeZ) < .2f && MathF.Abs(point.X - bridgeX) <= 8f
            ? Act1ConnectedWorld.OpeningBridgeRoadHeight(point.X)
            : AgentBAct1HeightField.CollisionGround(point.X, point.Z);
        // Axle-height samples make the cabin follow a road's real grade. The
        // same terrain/deck drives placement; this never bypasses collisions.
        var heading = forward.Normalized();
        var front = GroundAt(position + heading * 1.225f);
        var rear = GroundAt(position - heading * 1.225f);
        var pitch = Mathf.Atan2(front - rear, 2.45f);
        var smoothing = progress == 0 ? 1f : 1f - MathF.Exp(-7f * (float)GetProcessDeltaTime());
        if (progress > 0f && ReferenceEquals(route, _photoNivaVillagePath)
            && _photoNivaDriveVisual?.SteeringWheel is { } wheel)
            SteerPhotoNivaInVillage(wheel, next, position, _rideNiva.Rotation.Y, smoothing);
        _rideNiva.Rotation = new Vector3(Mathf.LerpAngle(_rideNiva.Rotation.X, pitch, smoothing),
            Mathf.LerpAngle(_rideNiva.Rotation.Y, yaw, smoothing), 0);
        _rideNiva.GlobalPosition = new(position.X, GroundAt(position) + .02f, position.Z);
    }

    // The answer to Mansur sets the starting Tatar density; "skip" keeps
    // whatever the player's profile already says.
    private void OnPrologueRideChoice(string dialogueId, string choiceId)
    {
        if (dialogueId != PrologueRideDialogue) return;
        var level = PrologueRideLanguageLevelForChoice(choiceId);
        if (level is null || GetTree().GetFirstNodeInGroup("runtime_bridge") is not RuntimeBridge bridge) return;
        _ = bridge.SetTatarLanguageLevelAsync(level);
    }

    private string? PrologueRideLanguageLevelForChoice(string choiceId)
    {
        var current = _player?.TatarLanguageLevel ?? "none";
        return choiceId switch
        {
            "answer-none" => "none", "answer-some" => "some", "answer-fluent" => "fluent",
            "level-lower" => current == "fluent" ? "some" : "none",
            "level-raise" => current == "none" ? "some" : "fluent",
            _ => null
        };
    }

    private void ReleasePrologueRide(bool restoreSessionTransition = true)
    {
        DialogueUi.ChoiceAccepted -= OnPrologueRideChoice;
        ReleaseApproachRoad();
        if (IsInsideTree())
        {
            (GetTree().GetFirstNodeInGroup("dialogue_ui") as DialogueUi)?.CloseIfDialogue(PrologueRideDialogue);
        }
        if (restoreSessionTransition && _player is not null && IsInstanceValid(_player)) _player.SetSessionTransition(false);
        if (_player is { } player && IsInstanceValid(player)
            && player.GetNodeOrNull<Camera3D>("Head/Camera3D") is { } playerCamera
            && GodotObject.IsInstanceValid(playerCamera))
        {
            playerCamera.MakeCurrent();
        }
        if (_rideNiva is not null && GodotObject.IsInstanceValid(_rideNiva))
        {
            _rideNiva.QueueFree();
        }
        if (_playerHudForRide is not null && GodotObject.IsInstanceValid(_playerHudForRide))
        {
            _playerHudForRide.Visible = _playerHudWasVisibleForRide;
        }
        if (_parkedNivaForRide is not null && IsInstanceValid(_parkedNivaForRide))
            _parkedNivaForRide.Visible = _parkedNivaWasVisible;
        _parkedNivaForRide = null;
        _rideNiva = null;
        _rideCamera = null;
        _rideDriverHead = -1;
        _rideActionElapsed = -1f;
        _rideCaptionRemaining = 0;
        _rideLookManual = false;
        _playerHudForRide = null;
    }
}
