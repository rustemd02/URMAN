using System;
using Godot;

namespace Urman.Godot;

public partial class W02Controller
{
    private const string WaterEncounterFactId = "water_encounter_resolved";
    private const float BoardHalfWidth = .097f;
    private const float BoardHalfThickness = .021f;
    private const float BoardStopDistance = .178f;
    private const float BoardStopWidth = .046f;
    private const float BoardStopHeight = .056f;
    private static readonly float BoardLean = Mathf.Atan(
        (BoardStopDistance - .5f * BoardStopWidth - BoardHalfWidth - 2f * BoardHalfThickness) / BoardStopHeight);
    private const float EncounterPresenceRestY = -1.35f;
    private const float EncounterPresenceAnswerY = 0.15f;
    private const float EncounterLiftSeconds = 0.7f;
    private const float EncounterReturnSeconds = 0.9f;
    private const float EncounterCurrentFlowSeconds = 2.6f;
    private const float EncounterCurrentSettleSeconds = 1.1f;
    private const float EncounterCurrentCalmAlpha = 0.12f;
    private const float EncounterPresencePassSeconds = 3.2f;
    private static readonly Vector3 EncounterPresencePassOffset = new(-3.4f, 0f, 1.3f);
    private static readonly Vector3 EncounterCurrentFlowOffset = new(12f, 0f, -0.5f);
    private static readonly Vector3 EncounterCurrentCalmScale = new(1f, 0.35f, 1f);

    private enum EncounterPresentationPhase
    {
        Idle,
        LiftingBoard,
        ReturningBoard,
        AwaitingObservation,
        Committing
    }

    private enum EncounterCurrentPhase
    {
        Ambient,
        Flowing,
        Settling,
        Settled
    }

    private EncounterPresentationPhase _encounterPresentationPhase;
    private object? _encounterActionSession;
    private string? _encounterActionSceneId;
    private object? _encounterProjectionSession;
    private int _encounterActionGeneration;
    private float _encounterActionElapsed;
    private float _encounterActionDuration;
    private Transform3D _boardRest;
    private float _encounterPresenceStartY;
    private float _encounterPresenceEndY;
    private Vector3? _encounterPresenceOrigin;
    private float _encounterPresencePassProgress;
    private bool _watchingWaterAnswer;
    private readonly global::Godot.Collections.Array<Rid> _encounterRayExclusions = new();
    private FirstPersonController? _encounterRayExcludedPlayer;
    private bool? _encounterLastModalOpen;
    private bool _encounterBoardInterrupted;
    private EncounterCurrentPhase _encounterCurrentPhase;
    private object? _encounterCurrentSession;
    private string? _encounterCurrentSceneId;
    private bool _encounterCurrentAnswerArrived;
    private float _encounterCurrentElapsed;
    private Vector3[] _encounterCurrentOrigins = [];
    private Vector3[] _encounterCurrentSettleScales = [];
    private Color[] _encounterCurrentSettleColors = [];

    public bool PhotoBookReturnActionInProgress => _reedCurtainOpening
        || _reflectionComparisonActive
        || _reflectionObservationDispatching
        || (_encounterPresentationPhase is EncounterPresentationPhase.LiftingBoard
            or EncounterPresentationPhase.ReturningBoard
            or EncounterPresentationPhase.Committing);

    // Only the HUD waits for the live pass. The fact, journal and return action
    // follow the normal commit, and restoring an observed visit never replays it.
    internal bool ShowingWaterAnswer(object? identity, FirstPersonController player) =>
        _watchingWaterAnswer && identity is not null && ReferenceEquals(identity, _encounterProjectionSession)
        && !player.Accessibility.ReducedMotion && _suAnasy is { } presence
        && GodotObject.IsInstanceValid(presence) && presence.IsVisibleInTree();

    private bool _encounterCurrentRingsCalming =>
        _encounterCurrentPhase is EncounterCurrentPhase.Settling or EncounterCurrentPhase.Settled;

    /// <summary>
    /// Called by the W02 encounter target before its ordinary interaction
    /// dispatch. Both presses are local until the board is back and the answer
    /// has actually entered the player's view.
    /// </summary>
    private bool BeginEncounterAction()
    {
        if (_encounterPresentationPhase != EncounterPresentationPhase.Idle
            || _encounterWasResolved
            || !TryGetCurrentEncounterProjection(allowModal: false, allowResolved: false, out var projection)
            || projection is null
            || _looseBoard is not { } board || !GodotObject.IsInstanceValid(board))
            return false;

        _encounterBoardInterrupted = false;
        _encounterActionSession = projection.SessionIdentity;
        _encounterActionSceneId = projection.ActiveSceneId;
        _encounterActionGeneration++;
        _encounterActionElapsed = 0f;
        _encounterTarget?.SetPresentationEnabled(false);

        BeginBoardMotion(_boardLifted ? EncounterPresentationPhase.ReturningBoard
            : EncounterPresentationPhase.LiftingBoard);

        return false;
    }

    /// <summary>Called from W02Controller._Process in place of its old free-running answer rise.</summary>
    private void ProcessEncounterPresentation(double delta)
    {
        if (_encounterPresentationPhase == EncounterPresentationPhase.Idle)
        {
            var modalOpen = EncounterModalOpen();
            if (_encounterWasResolved && _suAnasy is { } resolvedPresence
                && GodotObject.IsInstanceValid(resolvedPresence) && resolvedPresence.IsVisibleInTree() && !modalOpen)
            {
                _encounterPresencePassProgress = CurrentPlayerUsesReducedMotion() ? 1f
                    : Mathf.MoveToward(_encounterPresencePassProgress, 1f,
                        (float)Math.Clamp(delta, 0d, .1d) / EncounterPresencePassSeconds);
                SetEncounterPresenceHeight(_suAnasyY);
                var bob = CurrentPlayerUsesReducedMotion()
                    ? 0f
                    : Mathf.Sin((float)Time.GetTicksMsec() * 0.0004f) * 0.045f;
                resolvedPresence.Position = new Vector3(
                    resolvedPresence.Position.X, _suAnasyY + bob, resolvedPresence.Position.Z);
                // Walking on or turning away dismisses the beat for good, even
                // if the player immediately turns back. The figure keeps moving.
                if (_watchingWaterAnswer && (_encounterPresencePassProgress >= 1f
                    || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController observer
                    || !IsStandingStillOnPier(observer)
                    || !TryGetWaterAnswerView(observer, out var camera, out var torso, out var head)
                    || (!camera.IsPositionInFrustum(torso) && !camera.IsPositionInFrustum(head))))
                    _watchingWaterAnswer = false;
            }

            if (_encounterLastModalOpen != modalOpen)
            {
                _encounterLastModalOpen = modalOpen;
                if (modalOpen && _boardLifted)
                    CancelEncounterAction(resetUnresolvedPose: true, interruptedByModal: true);
                else
                    RefreshEncounterTargetAvailability();
            }
            ProcessEncounterCurrentRings(delta);
            return;
        }

        if (_encounterPresentationPhase == EncounterPresentationPhase.Committing)
        {
            if (!TryGetCurrentEncounterProjection(allowModal: true, allowResolved: true, out var committingProjection)
                || committingProjection is null
                || !ReferenceEquals(committingProjection.SessionIdentity, _encounterActionSession)
                || committingProjection.ActiveSceneId != _encounterActionSceneId)
            {
                CancelEncounterAction(resetUnresolvedPose: true);
                return;
            }

            ProcessEncounterCurrentRings(delta);
            if (committingProjection.EncounterResolved)
                ProjectResolvedEncounterPose();
            return;
        }

        if (!TryGetCurrentEncounterProjection(allowModal: false, allowResolved: false, out var projection)
            || projection is null
            || !ReferenceEquals(projection.SessionIdentity, _encounterActionSession)
            || projection.ActiveSceneId != _encounterActionSceneId)
        {
            CancelEncounterAction(resetUnresolvedPose: true, interruptedByModal: EncounterModalOpen());
            return;
        }

        ProcessEncounterCurrentRings(delta);

        if (_encounterPresentationPhase is EncounterPresentationPhase.LiftingBoard
            or EncounterPresentationPhase.ReturningBoard)
        {
            AdvanceEncounterBoardMotion(delta);
            return;
        }

        if (_encounterPresentationPhase == EncounterPresentationPhase.AwaitingObservation
            && IsWaterAnswerFramed())
        {
            BeginEncounterCommit(projection.SessionIdentity, projection.ActiveSceneId);
        }
    }

    /// <summary>
    /// Called by ApplyProjection after the scene's world visibility is set. A
    /// save/load/session change never restores an unfinished local movement.
    /// </summary>
    private void ApplyEncounterProjection(RuntimeBridge.W02WaterProjection? projection, bool visible)
    {
        var projectionSession = projection?.SessionIdentity;
        if (!ReferenceEquals(_encounterProjectionSession, projectionSession))
        {
            _encounterProjectionSession = projectionSession;
            CancelEncounterAction(resetUnresolvedPose: true);
        }

        if (!visible || projection is null || projection.ActiveSceneId != RiverSceneId)
        {
            CancelEncounterAction(resetUnresolvedPose: true);
            _encounterTarget?.SetPresentationEnabled(false);
            return;
        }

        if (projection.EncounterResolved)
        {
            ProjectResolvedEncounterPose();
            return;
        }

        _encounterWasResolved = false;
        if (_encounterPresentationPhase == EncounterPresentationPhase.Idle
            && (_encounterCurrentPhase is EncounterCurrentPhase.Settling or EncounterCurrentPhase.Settled))
            ResetEncounterCurrentRings();
        if (_encounterPresentationPhase != EncounterPresentationPhase.Idle)
        {
            _encounterTarget?.SetPresentationEnabled(false);
            return;
        }

        if (!_boardLifted)
            SetEncounterBoardRestPose();
        SetEncounterPresenceHeight(EncounterPresenceRestY);
        UpdateEncounterPrompt(encounterResolved: false);
        RefreshEncounterTargetAvailability();
    }

    /// <summary>Called from W02Controller._ExitTree before the scene is freed.</summary>
    private void ExitEncounterPresentation()
    {
        CancelWaterResponseAudio();
        CancelEncounterAction(resetUnresolvedPose: false);
        _encounterProjectionSession = null;
        _encounterRayExclusions.Clear();
        _encounterRayExcludedPlayer = null;
        _encounterLastModalOpen = null;
    }

    private void BeginBoardMotion(EncounterPresentationPhase phase)
    {
        _encounterPresentationPhase = phase;
        var returning = phase == EncounterPresentationPhase.ReturningBoard;
        _encounterActionDuration = returning ? EncounterReturnSeconds : EncounterLiftSeconds;
        _encounterActionElapsed = 0f;
        _encounterPresenceStartY = _suAnasyY;
        _encounterPresenceEndY = returning ? EncounterPresenceAnswerY : _suAnasyY;

        if (returning) BeginEncounterCurrentFlow();

        if (phase == EncounterPresentationPhase.LiftingBoard && _boardMark is { } mark)
            mark.Visible = true;

        if (CurrentPlayerUsesReducedMotion())
        {
            ApplyEncounterMotionPose(1f);
            FinishEncounterBoardMotion();
        }
    }

    private void AdvanceEncounterBoardMotion(double delta)
    {
        if (_looseBoard is not { } board || !GodotObject.IsInstanceValid(board))
        {
            CancelEncounterAction(resetUnresolvedPose: true);
            return;
        }

        if (CurrentPlayerUsesReducedMotion())
        {
            _encounterActionElapsed = _encounterActionDuration;
            ApplyEncounterMotionPose(1f);
            FinishEncounterBoardMotion();
            return;
        }

        _encounterActionElapsed = Mathf.Min(
            _encounterActionDuration,
            _encounterActionElapsed + (float)Math.Max(0d, delta));
        var progress = _encounterActionDuration <= 0f
            ? 1f
            : Mathf.Clamp(_encounterActionElapsed / _encounterActionDuration, 0f, 1f);
        ApplyEncounterMotionPose(Mathf.SmoothStep(0f, 1f, progress));
        if (progress >= 1f)
            FinishEncounterBoardMotion();
    }

    private void ApplyEncounterMotionPose(float easedProgress)
    {
        if (_looseBoard is { } board && GodotObject.IsInstanceValid(board))
        {
            // Roll over the short edge on the two cleats. Past vertical
            // the opposite arris becomes the pivot, so the top never sinks
            // through the cleats. At rest it leans against both back stops.
            var lift = _encounterPresentationPhase == EncounterPresentationPhase.LiftingBoard
                ? easedProgress : 1f - easedProgress;
            var angle = (Mathf.Pi * .5f + BoardLean) * lift;
            var tilt = new Basis(Vector3.Back, angle);
            var contact = new Vector3(-BoardHalfWidth, -BoardHalfThickness, 0);
            var pivot = contact;
            if (angle > Mathf.Pi * .5f)
            {
                pivot.Y = BoardHalfThickness;
                contact.X -= 2f * BoardHalfThickness;
            }
            board.Transform = _boardRest * new Transform3D(tilt, contact - tilt * pivot);
        }

        if (_encounterPresentationPhase == EncounterPresentationPhase.ReturningBoard)
        {
            _suAnasyY = Mathf.Lerp(_encounterPresenceStartY, _encounterPresenceEndY, easedProgress);
            SetEncounterPresenceHeight(_suAnasyY);
            if (easedProgress >= 0.8f && _boardMark is { } mark && GodotObject.IsInstanceValid(mark))
                mark.Visible = false;
        }
    }

    private void FinishEncounterBoardMotion()
    {
        if (_encounterPresentationPhase == EncounterPresentationPhase.LiftingBoard)
        {
            PlayEncounterBoardContact();
            _boardLifted = true;
            _encounterPresentationPhase = EncounterPresentationPhase.Idle;
            _encounterActionSession = null;
            _encounterActionSceneId = null;
            _encounterActionElapsed = 0f;
            UpdateEncounterPrompt(encounterResolved: false);
            RefreshEncounterTargetAvailability();
            ShowEncounterBoardRemark("Снизу мокро…");
            return;
        }

        if (_encounterPresentationPhase == EncounterPresentationPhase.ReturningBoard)
        {
            SetEncounterBoardRestPose();
            PlayEncounterBoardContact();
            SetEncounterPresenceHeight(EncounterPresenceAnswerY);
            _boardLifted = false;
            _encounterPresentationPhase = EncounterPresentationPhase.AwaitingObservation;
            _encounterActionElapsed = 0f;
            ShowEncounterBoardRemark(GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player
                && HasSteppedBackFromBoard(player)
                ? "Легла ровно. А по воде круги пошли…"
                : "Легла ровно. Отойду на шаг, дам ей место.");
        }
    }

    private void BeginEncounterCommit(object session, string sceneId)
    {
        if (_encounterPresentationPhase != EncounterPresentationPhase.AwaitingObservation
            || !TryGetCurrentEncounterProjection(allowModal: false, allowResolved: false, out var projection)
            || projection is null
            || !ReferenceEquals(projection.SessionIdentity, session)
            || projection.ActiveSceneId != sceneId
            || !IsWaterAnswerFramed())
            return;

        var bridge = _bridge;
        if (bridge is null || !GodotObject.IsInstanceValid(bridge))
        {
            CancelEncounterAction(resetUnresolvedPose: true);
            return;
        }

        _encounterPresentationPhase = EncounterPresentationPhase.Committing;
        _watchingWaterAnswer = true;
        _encounterActionSession = session;
        _encounterActionSceneId = sceneId;
        _encounterTarget?.SetPresentationEnabled(false);
        _waterAudioSession = session;
        _waterAnswerAudioGeneration = _encounterActionGeneration;
        CommitEncounterAsync(bridge, session, sceneId, _encounterActionGeneration);
    }

    private async void CommitEncounterAsync(RuntimeBridge bridge, object session, string sceneId, int generation)
    {
        bool dispatched;
        try
        {
            dispatched = await bridge.DispatchInteractionAsync(EncounterInteractionId);
        }
        catch (System.Exception exception)
        {
            GD.PushError($"W02 encounter interaction failed: {exception.Message}");
            if (GodotObject.IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion()
                && _waterAnswerAudioGeneration == generation && ReferenceEquals(_waterAudioSession, session))
                CancelWaterResponseAudio();
            if (GodotObject.IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion()
                && generation == _encounterActionGeneration) CancelEncounterAction(resetUnresolvedPose: true);
            return;
        }

        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()
            || !GodotObject.IsInstanceValid(bridge))
            return;

        var projection = bridge.CurrentW02WaterProjection();
        if (projection is { EncounterResolved: true }
            && ReferenceEquals(session, bridge.SessionIdentity)
            && ReferenceEquals(projection.SessionIdentity, session))
        {
            ApplyProjection();
            CompleteWaterAnswerAudio(dispatched, session, generation);
            return;
        }

        if (generation != _encounterActionGeneration)
            return;

        if (!dispatched || !ReferenceEquals(session, bridge.SessionIdentity)
            || projection is null || !ReferenceEquals(projection.SessionIdentity, session)
            || projection.ActiveSceneId != sceneId || projection.EncounterResolved)
        {
            CancelEncounterAction(resetUnresolvedPose: true);
            if (projection is not null && ReferenceEquals(projection.SessionIdentity, session)
                && projection.ActiveSceneId == RiverSceneId)
                ApplyProjection();
        }
    }

    private void ProjectResolvedEncounterPose()
    {
        if (!_encounterWasResolved)
        {
            // A live answer continues past the place the player freed. A loaded
            // fact restores its result, without replaying the encounter.
            _encounterPresencePassProgress = _encounterPresentationPhase == EncounterPresentationPhase.Committing
                && ReferenceEquals(_encounterActionSession, _bridge?.SessionIdentity) ? 0f : 1f;
        }
        CancelEncounterAction(resetUnresolvedPose: false);
        MarkEncounterCurrentAnswerArrived();
        _encounterWasResolved = true;
        _boardLifted = false;
        SetEncounterBoardRestPose();
        SetEncounterPresenceHeight(EncounterPresenceAnswerY);
        UpdateEncounterPrompt(encounterResolved: true);
        _encounterTarget?.SetPresentationEnabled(false);
        if (_encounterCurrentPhase == EncounterCurrentPhase.Settled)
            ApplyEncounterCurrentCalmPose();
        else
            foreach (var ring in _encounterRings)
                if (GodotObject.IsInstanceValid(ring)) ring.Visible = true;
    }

    private void CancelEncounterAction(bool resetUnresolvedPose, bool interruptedByModal = false)
    {
        if (resetUnresolvedPose) CancelWaterResponseAudio();
        _encounterBoardInterrupted = interruptedByModal;
        _encounterActionGeneration++;
        _encounterPresentationPhase = EncounterPresentationPhase.Idle;
        _encounterActionSession = null;
        _encounterActionSceneId = null;
        _encounterActionElapsed = 0f;
        _encounterActionDuration = 0f;

        if (!resetUnresolvedPose) return;

        ResetEncounterCurrentRings();
        _encounterWasResolved = false;
        _watchingWaterAnswer = false;
        _encounterPresencePassProgress = 0f;
        _boardLifted = false;
        SetEncounterBoardRestPose();
        SetEncounterPresenceHeight(EncounterPresenceRestY);
        UpdateEncounterPrompt(encounterResolved: false);
        RefreshEncounterTargetAvailability();
    }

    private void BeginEncounterCurrentFlow()
    {
        ResetEncounterCurrentRings();
        if (_encounterActionSession is null || _encounterActionSceneId != RiverSceneId)
            return;

        CaptureEncounterCurrentOrigins();
        _encounterCurrentSession = _encounterActionSession;
        _encounterCurrentSceneId = _encounterActionSceneId;
        _encounterCurrentPhase = EncounterCurrentPhase.Flowing;
        _encounterCurrentElapsed = 0f;
        if (CurrentPlayerUsesReducedMotion())
        {
            _encounterCurrentElapsed = EncounterCurrentFlowSeconds;
            ApplyEncounterCurrentFlowPose(1f);
        }
    }

    private void ProcessEncounterCurrentRings(double delta)
    {
        if (_encounterCurrentPhase == EncounterCurrentPhase.Ambient)
            return;

        if (EncounterModalOpen())
            return;

        if (_world is not { } world || !GodotObject.IsInstanceValid(world) || !world.Visible
            || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge))
        {
            if (!_encounterWasResolved)
                ResetEncounterCurrentRings();
            return;
        }

        var projection = bridge.CurrentW02WaterProjection();
        if (projection is null
            || !ReferenceEquals(projection.SessionIdentity, _encounterCurrentSession)
            || !ReferenceEquals(projection.SessionIdentity, bridge.SessionIdentity)
            || projection.ActiveSceneId != _encounterCurrentSceneId
            || projection.ActiveSceneId != RiverSceneId)
        {
            if (!_encounterWasResolved)
                ResetEncounterCurrentRings();
            return;
        }

        if (CurrentPlayerUsesReducedMotion())
        {
            if (_encounterCurrentPhase == EncounterCurrentPhase.Flowing)
            {
                _encounterCurrentElapsed = EncounterCurrentFlowSeconds;
                ApplyEncounterCurrentFlowPose(1f);
                if (_encounterCurrentAnswerArrived)
                    BeginEncounterCurrentSettle();
            }
            if (_encounterCurrentPhase == EncounterCurrentPhase.Settling)
                CompleteEncounterCurrentSettle();
            if (_encounterCurrentPhase == EncounterCurrentPhase.Settled)
                ApplyEncounterCurrentCalmPose();
            return;
        }

        if (_encounterCurrentPhase == EncounterCurrentPhase.Flowing)
        {
            _encounterCurrentElapsed = Mathf.Min(
                EncounterCurrentFlowSeconds,
                _encounterCurrentElapsed + (float)Math.Max(0d, delta));
            var progress = Mathf.Clamp(_encounterCurrentElapsed / EncounterCurrentFlowSeconds, 0f, 1f);
            ApplyEncounterCurrentFlowPose(Mathf.SmoothStep(0f, 1f, progress));
            if (progress >= 1f && _encounterCurrentAnswerArrived)
                BeginEncounterCurrentSettle();
            return;
        }

        if (_encounterCurrentPhase == EncounterCurrentPhase.Settling)
        {
            _encounterCurrentElapsed = Mathf.Min(
                EncounterCurrentSettleSeconds,
                _encounterCurrentElapsed + (float)Math.Max(0d, delta));
            var progress = Mathf.Clamp(_encounterCurrentElapsed / EncounterCurrentSettleSeconds, 0f, 1f);
            ApplyEncounterCurrentSettlePose(Mathf.SmoothStep(0f, 1f, progress));
            if (progress >= 1f)
                CompleteEncounterCurrentSettle();
            return;
        }

        if (_encounterCurrentPhase == EncounterCurrentPhase.Settled)
            ApplyEncounterCurrentCalmPose();
    }

    private void MarkEncounterCurrentAnswerArrived()
    {
        if (_encounterCurrentPhase == EncounterCurrentPhase.Ambient
            || !ReferenceEquals(_encounterCurrentSession, _bridge?.SessionIdentity)
            || _encounterCurrentSceneId != RiverSceneId)
        {
            SnapEncounterCurrentSettled();
            return;
        }

        _encounterCurrentAnswerArrived = true;
        if (_encounterCurrentPhase == EncounterCurrentPhase.Flowing
            && _encounterCurrentElapsed >= EncounterCurrentFlowSeconds)
            BeginEncounterCurrentSettle();
    }

    private void BeginEncounterCurrentSettle()
    {
        _encounterCurrentSettleScales = new Vector3[_encounterRings.Count];
        _encounterCurrentSettleColors = new Color[_encounterRings.Count];
        for (var index = 0; index < _encounterRings.Count; index++)
        {
            var ring = _encounterRings[index];
            if (!GodotObject.IsInstanceValid(ring)) continue;
            _encounterCurrentSettleScales[index] = ring.Scale;
            if (ring.MaterialOverride is StandardMaterial3D material)
                _encounterCurrentSettleColors[index] = material.AlbedoColor;
        }

        _encounterCurrentPhase = EncounterCurrentPhase.Settling;
        _encounterCurrentElapsed = 0f;
        if (CurrentPlayerUsesReducedMotion())
            CompleteEncounterCurrentSettle();
    }

    private void ApplyEncounterCurrentFlowPose(float easedProgress)
    {
        for (var index = 0; index < _encounterRings.Count; index++)
        {
            var ring = _encounterRings[index];
            if (!GodotObject.IsInstanceValid(ring) || index >= _encounterCurrentOrigins.Length) continue;
            var origin = _encounterCurrentOrigins[index];
            ring.Position = origin.Lerp(origin + EncounterCurrentFlowOffset, easedProgress);
        }
    }

    private void ApplyEncounterCurrentSettlePose(float easedProgress)
    {
        for (var index = 0; index < _encounterRings.Count; index++)
        {
            var ring = _encounterRings[index];
            if (!GodotObject.IsInstanceValid(ring)) continue;
            ring.Visible = true;
            if (index < _encounterCurrentSettleScales.Length)
                ring.Scale = _encounterCurrentSettleScales[index].Lerp(EncounterCurrentCalmScale, easedProgress);
            if (ring.MaterialOverride is StandardMaterial3D material
                && index < _encounterCurrentSettleColors.Length)
            {
                var start = _encounterCurrentSettleColors[index];
                material.AlbedoColor = new Color(start.R, start.G, start.B,
                    Mathf.Lerp(start.A, EncounterCurrentCalmAlpha, easedProgress));
            }
        }
    }

    private void CompleteEncounterCurrentSettle()
    {
        _encounterCurrentPhase = EncounterCurrentPhase.Settled;
        _encounterCurrentElapsed = EncounterCurrentSettleSeconds;
        ApplyEncounterCurrentCalmPose();
    }

    private void ApplyEncounterCurrentCalmPose()
    {
        CaptureEncounterCurrentOrigins();
        for (var index = 0; index < _encounterRings.Count; index++)
        {
            var ring = _encounterRings[index];
            if (!GodotObject.IsInstanceValid(ring)) continue;
            ring.Visible = true;
            if (index < _encounterCurrentOrigins.Length)
                ring.Position = _encounterCurrentOrigins[index] + EncounterCurrentFlowOffset;
            ring.Scale = EncounterCurrentCalmScale;
            if (ring.MaterialOverride is StandardMaterial3D material)
            {
                var color = material.AlbedoColor;
                material.AlbedoColor = new Color(color.R, color.G, color.B, EncounterCurrentCalmAlpha);
            }
        }
    }

    private void SnapEncounterCurrentSettled()
    {
        CaptureEncounterCurrentOrigins();
        _encounterCurrentSession = _bridge?.SessionIdentity;
        _encounterCurrentSceneId = RiverSceneId;
        _encounterCurrentAnswerArrived = true;
        CompleteEncounterCurrentSettle();
    }

    private void CaptureEncounterCurrentOrigins()
    {
        if (_encounterCurrentOrigins.Length == _encounterRings.Count)
            return;

        _encounterCurrentOrigins = new Vector3[_encounterRings.Count];
        for (var index = 0; index < _encounterRings.Count; index++)
        {
            var ring = _encounterRings[index];
            if (GodotObject.IsInstanceValid(ring))
                _encounterCurrentOrigins[index] = ring.Position;
        }
    }

    private void ResetEncounterCurrentRings()
    {
        for (var index = 0; index < _encounterRings.Count; index++)
        {
            var ring = _encounterRings[index];
            if (!GodotObject.IsInstanceValid(ring)) continue;
            if (index < _encounterCurrentOrigins.Length)
                ring.Position = _encounterCurrentOrigins[index];
        }

        _encounterCurrentPhase = EncounterCurrentPhase.Ambient;
        _encounterCurrentSession = null;
        _encounterCurrentSceneId = null;
        _encounterCurrentAnswerArrived = false;
        _encounterCurrentElapsed = 0f;
        _encounterCurrentSettleScales = [];
        _encounterCurrentSettleColors = [];
    }

    private void SetEncounterBoardRestPose()
    {
        if (_looseBoard is { } board && GodotObject.IsInstanceValid(board))
        {
            board.Transform = _boardRest;
        }

        if (_boardMark is { } mark && GodotObject.IsInstanceValid(mark))
            mark.Visible = false;
    }

    private void SetEncounterPresenceHeight(float y)
    {
        _suAnasyY = y;
        if (_suAnasy is { } presence && GodotObject.IsInstanceValid(presence))
        {
            _encounterPresenceOrigin ??= presence.Position;
            var position = _encounterPresenceOrigin.Value + EncounterPresencePassOffset
                * Mathf.SmoothStep(0f, 1f, _encounterPresencePassProgress);
            presence.Position = new Vector3(position.X, y, position.Z);
        }
    }

    private void ShowEncounterBoardRemark(string text)
    {
        if (!EncounterModalOpen() && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
            player.ShowRemark("Айдар", text);
    }

    private bool HasSteppedBackFromBoard(FirstPersonController player)
    {
        if (_looseBoard is not { } board || !GodotObject.IsInstanceValid(board)) return false;
        var inland = ToGlobal(FarPierRoute[^2]) - ToGlobal(FarPierRoute[^1]);
        inland.Y = 0f;
        inland = inland.Normalized();
        var offset = player.GlobalPosition - board.GlobalPosition;
        offset.Y = 0f;
        return offset.Dot(inland) >= 1.1f;
    }

    private static bool IsStandingStillOnPier(FirstPersonController player) =>
        player.IsOnFloor() && new Vector2(player.Velocity.X, player.Velocity.Z).LengthSquared() <= .09f;

    private bool TryGetEncounterObjectiveTarget(object? identity, FirstPersonController player,
        out Vector3 point, out string label, out bool inspectionTarget)
    {
        point = default;
        label = string.Empty;
        inspectionTarget = false;
        if (_encounterWasResolved || !ReferenceEquals(identity, _encounterProjectionSession)
            || _looseBoard is not { } board || !GodotObject.IsInstanceValid(board))
            return false;

        if (_encounterPresentationPhase == EncounterPresentationPhase.Idle)
        {
            if (!_boardLifted && !_encounterBoardInterrupted) return false;
            point = board.GlobalPosition;
            label = _boardLifted ? "Верните дощечку на оба упора" : "Снова осмотрите край дощечки";
            return true;
        }

        if (_encounterPresentationPhase == EncounterPresentationPhase.LiftingBoard
            || !ReferenceEquals(identity, _encounterActionSession) || _encounterActionSceneId != RiverSceneId)
            return false;

        if (_encounterPresentationPhase == EncounterPresentationPhase.Committing
            && _suAnasy is { } presence && GodotObject.IsInstanceValid(presence))
        {
            point = presence.GlobalPosition;
            label = "Вода у края мостков";
            inspectionTarget = true;
            return true;
        }

        // The last leg's centre is a safe fallback, not an extra observation gate.
        // A player with a clear view elsewhere on the deck may look from there.
        var steppedBack = HasSteppedBackFromBoard(player);
        if (!steppedBack || !TryGetWaterAnswerView(player, out var camera, out var torso, out var head)
            || (_encounterPresentationPhase == EncounterPresentationPhase.AwaitingObservation
                && (BoardBlocksView(board, camera.GlobalPosition, torso.Lerp(head, .5f))
                    || !HasClearWaterAnswerRay(camera, player, torso) || !HasClearWaterAnswerRay(camera, player, head))))
        {
            point = ToGlobal(FarPierRoute[^1].Lerp(FarPierRoute[^2], .55f));
            label = steppedBack ? "К месту обзора на мостках" : "Отступите по настилу к берегу";
            return true;
        }

        point = torso.Lerp(head, .5f);
        inspectionTarget = true;
        label = IsStandingStillOnPier(player) ? "Посмотрите на силуэт у мостков" : "Остановитесь на мостках";
        return true;
    }

    private void RefreshEncounterTargetAvailability()
    {
        if (_encounterTarget is not { } target || !GodotObject.IsInstanceValid(target)) return;
        var modalOpen = EncounterModalOpen();
        _encounterLastModalOpen = modalOpen;
        if (modalOpen && _boardLifted
            && _encounterPresentationPhase == EncounterPresentationPhase.Idle)
        {
            CancelEncounterAction(resetUnresolvedPose: true, interruptedByModal: true);
            return;
        }

        var activeUnresolvedScene = _world is { } world
            && GodotObject.IsInstanceValid(world)
            && world.Visible
            && !_encounterWasResolved;
        var busy = _encounterPresentationPhase != EncounterPresentationPhase.Idle;
        target.SetPresentationEnabled(activeUnresolvedScene && !busy && !modalOpen);
        if (activeUnresolvedScene && !busy && !modalOpen)
            UpdateEncounterPrompt(_encounterWasResolved);
    }

    private bool TryGetCurrentEncounterProjection(
        bool allowModal,
        bool allowResolved,
        out RuntimeBridge.W02WaterProjection? projection)
    {
        projection = null;
        var bridge = _bridge;
        if (bridge is null || !GodotObject.IsInstanceValid(bridge)
            || _world is not { } world || !GodotObject.IsInstanceValid(world) || !world.Visible
            || (!allowModal && EncounterModalOpen()))
            return false;

        projection = bridge.CurrentW02WaterProjection();
        return projection is not null
            && projection.ActiveSceneId == RiverSceneId
            && ReferenceEquals(projection.SessionIdentity, bridge.SessionIdentity)
            && (allowResolved || !projection.EncounterResolved);
    }

    private bool EncounterModalOpen() =>
        MainMenuUi.AnyUndismissed(GetTree())
        || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController { ModalOpen: true };

    private bool CurrentPlayerUsesReducedMotion() =>
        GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player
        && GodotObject.IsInstanceValid(player)
        && player.Accessibility.ReducedMotion;

    private bool IsWaterAnswerFramed()
    {
        if (GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || !GodotObject.IsInstanceValid(player)
            || player.ModalOpen || player.VehicleControlled || player.IsClimbingLadder
            || !IsStandingStillOnPier(player) || !HasSteppedBackFromBoard(player)
            || _looseBoard is not { } board
            || !TryGetWaterAnswerView(player, out var camera, out var torso, out var head))
            return false;

        // From farther back the plank and figure fit in the same view cone.
        // Let the player look at either the face or the body, even crouched.
        var eye = camera.GlobalPosition;
        var forward = -camera.GlobalBasis.Z;
        var centreAlignment = forward.Dot(eye.DirectionTo(torso.Lerp(head, .5f)));
        if (centreAlignment < .97f) return false;
        var answerAlignment = Mathf.Max(centreAlignment,
            Mathf.Max(forward.Dot(eye.DirectionTo(torso)), forward.Dot(eye.DirectionTo(head))));
        if (answerAlignment <= forward.Dot(eye.DirectionTo(board.GlobalPosition))
            || BoardBlocksView(board, eye, eye + forward * eye.DistanceTo(torso)))
            return false;

        return camera.IsPositionInFrustum(torso) && camera.IsPositionInFrustum(head)
            && HasClearWaterAnswerRay(camera, player, torso) && HasClearWaterAnswerRay(camera, player, head);
    }

    // The loose plank is a rotated visual without a physics body. Its ends
    // can cover the reticle even when the centre is off to one side.
    private static bool BoardBlocksView(MeshInstance3D board, Vector3 eye, Vector3 point) =>
        board.GetAabb().IntersectsSegment(board.ToLocal(eye), board.ToLocal(point));

    private bool TryGetWaterAnswerView(FirstPersonController player, out Camera3D camera,
        out Vector3 torso, out Vector3 head)
    {
        camera = player.GetNodeOrNull<Camera3D>("Head/Camera3D")!;
        torso = head = default;
        if (camera is null || !GodotObject.IsInstanceValid(camera) || !camera.Current
            || _suAnasy is not { } presence || !GodotObject.IsInstanceValid(presence)
            || !presence.IsVisibleInTree())
            return false;

        // The current W02 answer is a head and torso silhouette with no
        // collision body. These two points prove both that it is framed and
        // that no layer-1 pier/terrain collider lies in front of it.
        torso = presence.GlobalPosition + Vector3.Up * 0.55f;
        head = presence.GlobalPosition + Vector3.Up * 1.19f;
        return camera.GlobalPosition.DistanceTo(head) <= 8f;
    }

    private bool HasClearWaterAnswerRay(Camera3D camera, FirstPersonController player, Vector3 point)
    {
        if (!ReferenceEquals(_encounterRayExcludedPlayer, player))
        {
            _encounterRayExclusions.Clear();
            _encounterRayExclusions.Add(player.GetRid());
            _encounterRayExcludedPlayer = player;
        }

        using var ray = PhysicsRayQueryParameters3D.Create(
            camera.GlobalPosition, point, 1u, _encounterRayExclusions);
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
        return hit.Count == 0;
    }
}
