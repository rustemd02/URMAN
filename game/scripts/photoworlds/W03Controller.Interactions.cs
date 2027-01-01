using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W03Controller
{
    private const string ShutterInteractionId = "urman.fullgame:interaction/pw-house-shutter";
    private const string DoorLeftInteractionId = "urman.fullgame:interaction/pw-house-door-left";
    private const string DoorRightInteractionId = "urman.fullgame:interaction/pw-house-door-right";
    private const string TwoViewsInteractionId = "urman.fullgame:interaction/pw-house-two-views";
    private const string CameraPositionInteractionId = "urman.fullgame:interaction/pw-house-camera-position";
    private const string ClothInteractionId = "urman.fullgame:interaction/pw-house-cloth";
    private const string FrameInteractionId = "urman.fullgame:interaction/pw-house-frame";
    private const string ReturnInteractionId = "urman.fullgame:interaction/pw-house-return";

    private const string ShutterFactId = "house_shutter_opened";
    private const string DoorLeftFactId = "house_door_left_seen";
    private const string DoorRightFactId = "house_door_right_seen";
    private const string TwoViewsFactId = "house_two_views_seen";
    private const string CameraPositionFactId = "house_camera_position_seen";
    private const string ClothFactId = "cloth_cleared";
    private const string FrameFactId = "house_frame_seen";

    private enum HousePhysicalPhase { Idle, Moving, Committing }

    private readonly List<InteractionTarget> _houseTargets = [];
    private InteractionTarget? _shutterInteractionTarget;
    private Node3D? _shutterPivot;
    private Node3D? _shutterTargetAnchor;
    private ShaderMaterial? _shutterGlass;
    private SpotLight3D? _shutterBounce;
    private Node3D? _cameraShadowWitness;
    private Node3D? _houseExitAnchor;
    private Transform3D _shutterClosedTransform;
    private Transform3D _shutterOpenTransform;
    private HousePhysicalPhase _housePhysicalPhase;
    private InteractionTarget? _housePhysicalActionTarget;
    private object? _housePhysicalActionSession;
    private string? _housePhysicalActionSceneId;
    private int _housePhysicalActionGeneration;
    private Transform3D _housePhysicalActionStart;
    private Transform3D _housePhysicalActionEnd;
    private double _housePhysicalActionElapsed;
    private double _housePhysicalActionDuration;
    private bool _twoViewsDispatching;
    private object? _twoViewsDispatchSession;
    private object? _twoViewsRemarkSession;
    private object? _housePhotographerObservationSession;
    private int _housePhotographerGeneration;
    private bool _housePhotographerDispatching;
    private bool _houseMissingMarkerWarningSent;

    public bool PhotoBookReturnActionInProgress => _housePhysicalPhase != HousePhysicalPhase.Idle
        || _houseViewDispatching
        || _twoViewsDispatching
        || _housePhotographerDispatching
        || HouseFrameReaderOpen || _finderView is not null;

    private void BuildHouseGameplay()
    {
        _shutterPivot = RequireHouseMarker("W03World/ShutterPivot");
        _shutterTargetAnchor = RequireHouseMarker("W03World/ShutterPivot/ShutterTarget");
        _cameraShadowWitness = RequireHouseMarker("W03World/H05StrapShadowWitness");
        var window = RequireHouseMarker("W03World/H06WindowFrame");
        _houseExitAnchor = RequireHouseMarker("Anchors/H08");

        if (_shutterPivot is { } shutter)
        {
            _shutterClosedTransform = shutter.GlobalTransform;
            _shutterOpenTransform = new Transform3D(
                shutter.GlobalBasis * new Basis(Vector3.Up, Mathf.DegToRad(132f)), shutter.GlobalPosition);
        }

        var bridge = _bridge is { } current && GodotObject.IsInstanceValid(current) ? current : null;
        if (_shutterPivot is not null && _shutterTargetAnchor is not null)
        {
            _shutterInteractionTarget = EnsureHouseTarget(
                "HouseShutterTarget", ShutterInteractionId,
                _shutterTargetAnchor, 0.42f, 0f, bridge);
            if (_shutterInteractionTarget is { } shutterTarget)
                shutterTarget.PresentationBeforeDispatch = BeginHouseShutterAction;
        }

        // Both save revisions point to the same pane. Aiming at either
        // half of the glass reaches the window before the wall contact.
        var frameTarget = EnsureHouseTarget("HouseFrameInspectionTarget", ClothInteractionId,
            window, .32f, 1.70f, bridge);
        if (frameTarget is not null && window is not null)
        {
            frameTarget.GlobalPosition = window.ToGlobal(new(0f, 1.76f, -.17f));
            frameTarget.GetChild<CollisionShape3D>(0).Shape = new BoxShape3D { Size = new(1.27f, 1.04f, .08f) };
            frameTarget.PresentationBeforeDispatch = BeginHouseFrameReading;
        }
        EnsureHouseTarget("HouseReturnTarget", ReturnInteractionId,
            _houseExitAnchor, 0.55f, 1.1f, bridge);
        BuildHouseSpatialLinks();
        BuildHousePhotographerComparison(bridge);
    }

    private Node3D? RequireHouseMarker(string path)
    {
        var marker = GetNodeOrNull<Node3D>(path);
        if (marker is not null) return marker;
        if (!_houseMissingMarkerWarningSent)
        {
            GD.PushWarning($"W03 gameplay needs its authored geometry marker: {path}.");
            _houseMissingMarkerWarningSent = true;
        }
        return null;
    }

    private InteractionTarget? EnsureHouseTarget(
        string name, string interactionId, Node3D? anchor, float radius,
        float verticalOffset, RuntimeBridge? bridge)
    {
        if (anchor is null || !GodotObject.IsInstanceValid(anchor)) return null;
        var target = new InteractionTarget
        {
            Name = name,
            InteractionId = interactionId,
            Prompt = bridge is null ? string.Empty : HousePrompt(bridge, interactionId),
            CollisionLayer = 4u,
            CollisionMask = 0u
        };
        target.ConfigureRayOnly();
        target.AddChild(new CollisionShape3D
        {
            Name = name + "Ray",
            Shape = new SphereShape3D { Radius = radius }
        });
        _world.AddChild(target);
        target.GlobalPosition = anchor.GlobalPosition + Vector3.Up * verticalOffset;
        target.SetPresentationEnabled(false);
        _houseTargets.Add(target);
        return target;
    }

    private void ProcessHouseGameplay(double delta)
    {
        ProcessGardenFinder(delta);
        ProcessHouseFrameReader(delta);
        ProcessHousePhysicalAction(delta);
        TryDispatchHouseTwoViews();
    }

    private void ApplyHouseGameplayProjection(RuntimeBridge.FullGamePhotoWorldRouteProjection? route, bool visible)
    {
        ProjectHouseFrameInscription(visible);
        if (!visible || route is null || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge))
        {
            CloseGardenFinder();
            CancelHousePhysicalAction(restoreCommittedPose: true);
            ResetHouseDoorObservationSession(null);
            ResetHousePhotographerObservationSession(null);
            foreach (var target in _houseTargets)
                if (GodotObject.IsInstanceValid(target)) target.SetPresentationEnabled(false);
            return;
        }

        ResetHouseDoorObservationSession(route.SessionIdentity);
        ResetHousePhotographerObservationSession(route.SessionIdentity);
        if (_housePhysicalPhase != HousePhysicalPhase.Idle
            && (!ReferenceEquals(_housePhysicalActionSession, route.SessionIdentity)
                || _housePhysicalActionSceneId != HouseSceneId))
            CancelHousePhysicalAction(restoreCommittedPose: true);

        foreach (var target in _houseTargets)
        {
            if (!GodotObject.IsInstanceValid(target)) continue;
            if (target.InteractionId is ClothInteractionId or FrameInteractionId)
            {
                var id = HouseWindowInteraction(bridge);
                target.SetAuthoredBinding(id, HousePrompt(bridge, id), string.Empty);
            }
            else target.Prompt = HousePrompt(bridge, target.InteractionId);
            target.SetPresentationEnabled(!ReferenceEquals(target, _housePhysicalActionTarget)
                && (target.InteractionId != ShutterInteractionId || !bridge.PhotoWorldFactObserved(ShutterFactId)));
        }

        var actionStillOwnsPose = _housePhysicalPhase != HousePhysicalPhase.Idle
            && ReferenceEquals(_housePhysicalActionSession, route.SessionIdentity)
            && _housePhysicalActionSceneId == HouseSceneId;
        if (actionStillOwnsPose)
        {
            if (_housePhysicalPhase == HousePhysicalPhase.Committing && bridge.PhotoWorldFactObserved(ShutterFactId))
                ApplyCommittedHousePose();
            return;
        }

        ApplyCommittedHousePose();
    }

    internal static string HousePrompt(RuntimeBridge bridge, string interactionId) => interactionId switch
    {
        ShutterInteractionId => "Открыть ставню",
        DoorLeftInteractionId => bridge.ResolveText("urman.fullgame:text/pw-label-house-door-left"),
        DoorRightInteractionId => bridge.ResolveText("urman.fullgame:text/pw-label-house-door-right"),
        CameraPositionInteractionId => bridge.ResolveText("urman.fullgame:text/pw-label-house-camera-position"),
        ClothInteractionId or FrameInteractionId => "Рассмотреть зарубку на раме",
        ReturnInteractionId => bridge.PhotoBookReturnDestination() is { } place
            ? $"Вернуться {place}" : "Выйти из снимка",
        _ => string.Empty
    };

    private void ExitHouseGameplay()
    {
        CloseGardenFinder();
        ExitHouseFrameReader();
        CancelHousePhysicalAction(restoreCommittedPose: false);
        ResetHouseDoorObservationSession(null);
        ResetHousePhotographerObservationSession(null);
        ExitHouseSpatialLinks();
        _twoViewsDispatching = false;
        _twoViewsDispatchSession = null;
        _houseTargets.Clear();
        _shutterInteractionTarget = null;
        _shutterPivot = null;
        _shutterTargetAnchor = null;
        _shutterGlass = null;
        _shutterBounce = null;
        _cameraShadowWitness = null;
        _houseExitAnchor = null;
    }

    private bool BeginHouseShutterAction()
    {
        if (_shutterInteractionTarget is not { } target
            || _housePhysicalPhase != HousePhysicalPhase.Idle
            || !CanBeginHouseAction(ShutterInteractionId, out var bridge, out var session)
            || bridge.PhotoWorldFactObserved(ShutterFactId)
            || !GodotObject.IsInstanceValid(target))
            return false;

        if (_shutterPivot is not { } shutter || !GodotObject.IsInstanceValid(shutter)) return false;

        _housePhysicalActionGeneration++;
        _housePhysicalPhase = HousePhysicalPhase.Moving;
        _housePhysicalActionTarget = target;
        _housePhysicalActionSession = session;
        _housePhysicalActionSceneId = HouseSceneId;
        _housePhysicalActionStart = shutter.GlobalTransform;
        _housePhysicalActionEnd = _shutterOpenTransform;
        _housePhysicalActionElapsed = 0;
        _housePhysicalActionDuration = 0.72;
        target.SetPresentationEnabled(false);

        if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController { ReducedMotion: true })
        {
            ApplyHousePhysicalActionPose(1f);
            CompleteHousePhysicalAction(bridge, session, _housePhysicalActionGeneration, ShutterInteractionId, ShutterFactId);
        }

        // This press starts the physical action; its authored fact is committed only
        // after the shutter reaches its open pose.
        return false;
    }

    private bool CanBeginHouseAction(string interactionId, out RuntimeBridge bridge, out object session)
    {
        bridge = null!;
        session = null!;
        if (_bridge is not { } currentBridge || !GodotObject.IsInstanceValid(currentBridge)
            || currentBridge.SessionIdentity is not { } currentSession
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("runtime_bridge"), currentBridge)
            || currentBridge.CurrentFullGamePhotoWorldRouteProjection() is not { ActiveSceneId: HouseSceneId } projection
            || !ReferenceEquals(projection.SessionIdentity, currentSession)
            || !currentBridge.IsInteractionAvailable(interactionId)
            || HouseActionModalOpen())
            return false;

        bridge = currentBridge;
        session = currentSession;
        return true;
    }

    private void ProcessHousePhysicalAction(double delta)
    {
        if (_housePhysicalPhase == HousePhysicalPhase.Idle) return;
        var bridge = _bridge;
        if (!IsHousePhysicalActionCurrent(bridge, _housePhysicalActionSession,
                allowModal: _housePhysicalPhase == HousePhysicalPhase.Committing))
        {
            CancelHousePhysicalAction(restoreCommittedPose: true);
            return;
        }

        if (_housePhysicalPhase != HousePhysicalPhase.Moving) return;
        _housePhysicalActionElapsed = Math.Min(_housePhysicalActionDuration,
            _housePhysicalActionElapsed + Math.Max(0, delta));
        var progress = _housePhysicalActionDuration <= 0
            ? 1f
            : (float)(_housePhysicalActionElapsed / _housePhysicalActionDuration);
        var shutterBefore = _shutterPivot?.GlobalTransform;
        ApplyHousePhysicalActionPose(progress);
        if (shutterBefore is { } before && _shutterPivot is { } shutter
            && before != shutter.GlobalTransform)
            StartHouseShutterAudio();
        if (progress < 1f) return;

        CompleteHousePhysicalAction(bridge!, _housePhysicalActionSession!, _housePhysicalActionGeneration,
            ShutterInteractionId, ShutterFactId);
    }

    private void ApplyHousePhysicalActionPose(float progress)
    {
        if (_shutterPivot is not { } node || !GodotObject.IsInstanceValid(node)) return;
        var eased = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(progress, 0f, 1f));
        SetShutterPose(node, _housePhysicalActionStart.InterpolateWith(_housePhysicalActionEnd, eased));
    }

    private void CompleteHousePhysicalAction(
        RuntimeBridge bridge, object session, int generation, string interactionId, string factId)
    {
        if (!IsHousePhysicalActionCurrent(bridge, session, allowModal: false)
            || generation != _housePhysicalActionGeneration
            || !bridge.IsInteractionAvailable(interactionId))
        {
            CancelHousePhysicalAction(restoreCommittedPose: true);
            return;
        }

        _housePhysicalPhase = HousePhysicalPhase.Committing;
        CommitHousePhysicalActionAsync(bridge, session, generation, interactionId, factId);
    }

    private async void CommitHousePhysicalActionAsync(
        RuntimeBridge bridge, object session, int generation, string interactionId, string factId)
    {
        var committed = false;
        try
        {
            committed = await bridge.DispatchInteractionAsync(interactionId);
        }
        catch (Exception error)
        {
            GD.PushWarning($"W03 physical action {interactionId} failed: {error.Message}");
        }

        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()
            || generation != _housePhysicalActionGeneration)
            return;

        var currentBridge = _bridge;
        var route = GodotObject.IsInstanceValid(bridge) ? bridge.CurrentFullGamePhotoWorldRouteProjection() : null;
        var stillOwned = GodotObject.IsInstanceValid(bridge)
            && ReferenceEquals(bridge.SessionIdentity, session)
            && ReferenceEquals(currentBridge, bridge)
            && route is { ActiveSceneId: HouseSceneId }
            && ReferenceEquals(route.SessionIdentity, session);
        if (!committed || !stillOwned || !bridge.PhotoWorldFactObserved(factId))
        {
            CancelHousePhysicalAction(restoreCommittedPose: true);
            ApplyHouseGameplayProjection(route, route is { ActiveSceneId: HouseSceneId });
            return;
        }

        ApplyCommittedHousePose();
        _housePhysicalPhase = HousePhysicalPhase.Idle;
        _housePhysicalActionTarget?.SetPresentationEnabled(false);
        _housePhysicalActionTarget = null;
        _housePhysicalActionSession = null;
        _housePhysicalActionSceneId = null;
        _housePhysicalActionElapsed = 0;
        _housePhysicalActionDuration = 0;
    }

    private bool IsHousePhysicalActionCurrent(RuntimeBridge? bridge, object? session, bool allowModal)
    {
        if (bridge is null || !GodotObject.IsInstanceValid(bridge) || session is null
            || !ReferenceEquals(bridge.SessionIdentity, session)
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("runtime_bridge"), bridge)
            || bridge.CurrentFullGamePhotoWorldRouteProjection() is not { ActiveSceneId: HouseSceneId } route
            || !ReferenceEquals(route.SessionIdentity, session))
            return false;
        if (allowModal) return true;
        if (HouseActionModalOpen()) return false;
        return GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player
            && !player.VehicleControlled && !player.IsClimbingLadder && player.IsOnFloor();
    }

    private bool HouseActionModalOpen() =>
        MainMenuUi.AnyUndismissed(GetTree())
        || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("dialogue_ui") is DialogueUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController { ModalOpen: true };

    private void CancelHousePhysicalAction(bool restoreCommittedPose)
    {
        CancelHouseShutterAudio();
        _housePhysicalActionGeneration++;
        if (restoreCommittedPose) ApplyCommittedHousePose();
        else if (_housePhysicalPhase != HousePhysicalPhase.Idle && _shutterPivot is { } shutter && GodotObject.IsInstanceValid(shutter))
            SetShutterPose(shutter, _housePhysicalActionStart);
        if (_housePhysicalActionTarget is { } target && GodotObject.IsInstanceValid(target))
        {
            var alreadyCommitted = _bridge is { } bridge && GodotObject.IsInstanceValid(bridge)
                && bridge.PhotoWorldFactObserved(ShutterFactId);
            target.SetPresentationEnabled(!alreadyCommitted);
        }
        _housePhysicalPhase = HousePhysicalPhase.Idle;
        _housePhysicalActionTarget = null;
        _housePhysicalActionSession = null;
        _housePhysicalActionSceneId = null;
        _housePhysicalActionElapsed = 0;
        _housePhysicalActionDuration = 0;
    }

    private void SetShutterPose(Node3D shutter, Transform3D pose)
    {
        shutter.GlobalTransform = pose;
        // The width still covered by the leaf is proportional to cos(angle).
        // Drive the reflection from that same pose on load, rollback and skip.
        var exposed = Mathf.Clamp(1f - _shutterClosedTransform.Basis.X.Dot(pose.Basis.X), 0f, 1f);
        if (_shutterGlass is { } glass && GodotObject.IsInstanceValid(glass))
            glass.SetShaderParameter("lamp_energy", .31f * exposed);
        if (_shutterBounce is { } sun && GodotObject.IsInstanceValid(sun))
        {
            sun.LightEnergy = 3.8f * exposed;
            sun.Visible = exposed > .001f;
        }
    }

    private void ApplyCommittedHousePose()
    {
        if (_shutterPivot is { } shutter && GodotObject.IsInstanceValid(shutter))
            SetShutterPose(shutter, _bridge?.PhotoWorldFactObserved(ShutterFactId) == true
                ? _shutterOpenTransform : _shutterClosedTransform);
    }

    private void ResetHousePhotographerObservationSession(object? session)
    {
        if (ReferenceEquals(_housePhotographerObservationSession, session)) return;
        CloseGardenFinder();
        _housePhotographerGeneration++;
        _housePhotographerDispatching = false;
        _housePhotographerObservationSession = session;
    }

    private async void DispatchHousePhotographerObservationAsync(
        RuntimeBridge bridge, object session, int generation)
    {
        var committed = false;
        try
        {
            committed = await bridge.DispatchInteractionAsync(CameraPositionInteractionId);
        }
        catch (Exception error)
        {
            GD.PushWarning($"W03 photographer-position observation failed: {error.Message}");
        }

        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()
            || generation != _housePhotographerGeneration)
            return;

        _housePhotographerDispatching = false;
        if (!GodotObject.IsInstanceValid(bridge)
            || !ReferenceEquals(_bridge, bridge)
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("runtime_bridge"), bridge)
            || !ReferenceEquals(bridge.SessionIdentity, session))
        {
            ResetHousePhotographerObservationSession(null);
            return;
        }

        var route = bridge.CurrentFullGamePhotoWorldRouteProjection();
        if (committed && route is { ActiveSceneId: HouseSceneId }
            && ReferenceEquals(route.SessionIdentity, session)
            && bridge.PhotoWorldFactObserved(CameraPositionFactId))
        {
            if (!HouseActionModalOpen() && !bridge.IsPhotoWorldPresentationDeferred
                && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
                player.ShowRemark("Айдар", "А если снимал тот, кого хотели посадить на стул?");
        }
    }

    private void TryDispatchHouseTwoViews()
    {
        if (_twoViewsDispatching || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.SessionIdentity is not { } session
            || bridge.CurrentFullGamePhotoWorldRouteProjection() is not { ActiveSceneId: HouseSceneId } route
            || !ReferenceEquals(route.SessionIdentity, session)
            || !bridge.PhotoWorldFactObserved(DoorLeftFactId)
            || !bridge.PhotoWorldFactObserved(DoorRightFactId)
            || bridge.PhotoWorldFactObserved(TwoViewsFactId)
            || !bridge.IsInteractionAvailable(TwoViewsInteractionId))
            return;

        _twoViewsDispatching = true;
        _twoViewsDispatchSession = session;
        DispatchHouseTwoViewsAsync(bridge, session);
    }

    private async void DispatchHouseTwoViewsAsync(RuntimeBridge bridge, object session)
    {
        var committed = false;
        try
        {
            committed = await bridge.DispatchInteractionAsync(TwoViewsInteractionId);
        }
        catch (Exception error)
        {
            GD.PushWarning($"W03 paired doorway observation aggregation failed: {error.Message}");
        }

        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return;
        if (ReferenceEquals(_twoViewsDispatchSession, session))
        {
            _twoViewsDispatchSession = null;
            _twoViewsDispatching = false;
        }
        var earnedLive = ReferenceEquals(_twoViewsRemarkSession, session);
        if (earnedLive) _twoViewsRemarkSession = null;
        if (committed && earnedLive && GodotObject.IsInstanceValid(bridge)
            && ReferenceEquals(bridge.SessionIdentity, session)
            && bridge.CurrentFullGamePhotoWorldRouteProjection() is { ActiveSceneId: HouseSceneId } route
            && ReferenceEquals(route.SessionIdentity, session)
            && !bridge.IsPhotoWorldPresentationDeferred && !HouseActionModalOpen()
            && bridge.PhotoWorldFactObserved(TwoViewsFactId)
            && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
        {
            PlayGardenView(secondView: true);
            player.ShowRemark("Айдар", "А для кого они вынесли сюда один стул?");
        }
    }
}
