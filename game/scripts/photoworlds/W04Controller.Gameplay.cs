using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W04Controller
{
    internal const string RelationsInteractionId = "urman.fullgame:interaction/pw-common-three-places";
    private const string ClothInteractionId = "urman.fullgame:interaction/pw-common-cloth";
    internal const string HorizonInteractionId = "urman.fullgame:interaction/pw-common-horizon";
    private const string NoteInteractionId = "urman.fullgame:interaction/pw-common-note";
    private const string ReturnInteractionId = "urman.fullgame:interaction/pw-common-return";

    private const string RelationsFactId = "common_three_relations_seen";
    private const string ClothFactId = "common_view_uncovered";
    private const string HorizonFactId = "common_horizon_seen";
    private const string NoteFactId = "common_note_finished";

    private const float ObservationStanceRadius = 5f;

    private readonly List<InteractionTarget> _commonTargets = [];
    private readonly global::Godot.Collections.Array<Rid> _commonViewRayExclusions = new();
    private Node3D? _relationsAnchor;
    private Node3D? _horizonAnchor;
    private Node3D? _riseAnchor;
    private Node3D? _relationsForestWitness;
    private Node3D? _relationsRiverWitness;
    private Node3D? _relationsHouseWitness;
    private Node3D? _commonHorizonWitness;
    private CollisionObject3D? _relationsForestCollider;
    private CollisionObject3D? _relationsRiverCollider;
    private CollisionObject3D? _relationsHouseCollider;
    private CollisionObject3D? _commonHorizonCollider;
    private InteractionTarget? _noteTarget;
    private InteractionTarget? _returnTarget;
    private bool _approachPending;
    private bool _approachDispatching;
    private double _approachRetry;
    private object? _relationsSession;
    private int _relationsSeenMask;
    private int _relationsGeneration;
    private bool _relationsDispatching;
    private object? _horizonSession;
    private int _horizonGeneration;
    private bool _horizonDispatching;
    private double _horizonViewElapsed;
    private const double CommonViewSettleTime = .4;
    private bool _commonMissingMarkerWarningSent;

    public bool PhotoBookReturnActionInProgress => _approachDispatching || _takingHillPhoto
        || _commonSpreadMoving
        || _relationsDispatching
        || _horizonDispatching
        || CommonNoteOpen;

    internal bool TryGetCommonObservationObjectiveTarget(object? identity, string interactionId,
        FirstPersonController player, out Vector3 point, out string label, out bool inspectionPoint)
    {
        point = default;
        label = string.Empty;
        inspectionPoint = false;
        var relations = interactionId == RelationsInteractionId;
        var stance = relations ? _relationsAnchor : _horizonAnchor;
        if (identity is null || !ReferenceEquals(identity, relations ? _relationsSession : _horizonSession)
            || stance is null || !GodotObject.IsInstanceValid(stance) || !stance.IsVisibleInTree())
            return false;

        var vista = _horizonAnchor is { } hill && GodotObject.IsInstanceValid(hill) && hill.IsVisibleInTree()
            ? hill : stance;
        var distance = player.GlobalPosition.DistanceTo(vista.GlobalPosition);
        if (distance > ObservationStanceRadius)
        {
            point = vista.GlobalPosition;
            label = "Вершина холма";
            return true;
        }

        point = _relationsHouseWitness is { } house && GodotObject.IsInstanceValid(house)
            ? house.GlobalPosition + Vector3.Up * 2.5f
            : _commonHorizonWitness?.GlobalPosition ?? stance.GlobalPosition;
        label = "Дом за рекой";
        inspectionPoint = _relationsHouseWitness is { } visibleHouse && GodotObject.IsInstanceValid(visibleHouse)
            && visibleHouse.IsVisibleInTree();
        if (!inspectionPoint && _commonHorizonWitness is { } horizon && GodotObject.IsInstanceValid(horizon)
            && horizon.IsVisibleInTree()) inspectionPoint = true;
        return true;
    }

    private void BuildCommonGameplay()
    {
        _relationsAnchor = RequireCommonMarker("Anchors/C03");
        _horizonAnchor = RequireCommonMarker("Anchors/C05");
        _riseAnchor = RequireCommonMarker("Anchors/C04");
        _relationsForestWitness = RequireCommonMarker("W04World/C01FrameWitness");
        _relationsRiverWitness = RequireCommonMarker("W04World/C02FrameWitness");
        _relationsHouseWitness = RequireCommonMarker("W04World/C03FrameWitness");
        _commonHorizonWitness = RequireCommonMarker("W04World/CommonHorizonWitness");

        _relationsForestCollider = _relationsForestWitness is null ? null : FindCommonCollisionAncestor(_relationsForestWitness);
        _relationsRiverCollider = _relationsRiverWitness is null ? null : FindCommonCollisionAncestor(_relationsRiverWitness);
        _relationsHouseCollider = _relationsHouseWitness is null ? null
            : FindCommonCollisionAncestor(_relationsHouseWitness)
                ?? _world.GetNodeOrNull<CollisionObject3D>("CommonHouseBody");
        _commonHorizonCollider = _commonHorizonWitness is null ? null : FindCommonCollisionAncestor(_commonHorizonWitness);

        var bridge = _bridge is { } current && GodotObject.IsInstanceValid(current) ? current : null;
        _noteTarget = EnsureCommonTarget("CommonNoteTarget", NoteInteractionId,
            "urman.fullgame:text/pw-label-common-note",
            "W04World/C07CaptionDesk/CaptionPaperInteractionWitness", 0.28f, 0.30f, bridge);
        if (_noteTarget is { } noteTarget) noteTarget.PresentationBeforeDispatch = BeginCommonNote;

        _returnTarget = EnsureCommonTarget("CommonReturnTarget", ReturnInteractionId,
            "urman.fullgame:text/pw-label-common-return", "Anchors/C08", 0.56f, 1.0f, bridge);
        if (_returnTarget is { } returnTarget) returnTarget.PresentationBeforeDispatch = CanUseCommonReturn;
    }

    private Node3D? RequireCommonMarker(string path)
    {
        var marker = GetNodeOrNull<Node3D>(path);
        if (marker is not null) return marker;
        if (!_commonMissingMarkerWarningSent)
        {
            GD.PushWarning($"W04 gameplay needs its authored geometry marker: {path}.");
            _commonMissingMarkerWarningSent = true;
        }
        return null;
    }

    private InteractionTarget? EnsureCommonTarget(
        string name, string interactionId, string labelTextId, string anchorPath,
        float radius, float verticalOffset, RuntimeBridge? bridge)
    {
        var anchor = GetNodeOrNull<Node3D>(anchorPath);
        if (anchor is null || !GodotObject.IsInstanceValid(anchor)) return null;
        var target = new InteractionTarget
        {
            Name = name,
            InteractionId = interactionId,
            Prompt = bridge?.ResolveText(labelTextId) ?? string.Empty,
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
        _commonTargets.Add(target);
        return target;
    }

    private void ProcessCommonGameplay(double delta)
    {
        ProcessCommonCaptionSpread(delta);
        ProcessCommonNote();
        ProcessCommonApproach(delta);
        ProcessCommonRelationsObservation();
    }

    private void ApplyCommonGameplayProjection(
        RuntimeBridge.FullGamePhotoWorldRouteProjection? route, bool visible)
    {
        ProjectCommonNote(visible);
        ProjectCommonWrittenNote();
        if (!visible || route is null || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge))
        {
            _approachPending = false;
            ResetRelationsObservation(null);
            ResetHorizonObservation(null);
            foreach (var target in _commonTargets)
                if (GodotObject.IsInstanceValid(target)) target.SetPresentationEnabled(false);
            return;
        }

        ResetRelationsObservation(route.SessionIdentity);
        ResetHorizonObservation(route.SessionIdentity);
        _approachPending = bridge.PhotoWorldFactObserved(RelationsFactId)
            && !bridge.PhotoWorldFactObserved(ClothFactId);

        foreach (var target in _commonTargets)
        {
            if (!GodotObject.IsInstanceValid(target)) continue;
            target.Prompt = target.InteractionId == NoteInteractionId && bridge.PhotoWorldFactObserved(NoteFactId)
                ? "Прочитать помету" : bridge.ResolveText(GetCommonLabelForInteraction(target.InteractionId));
            // C07 stays readable after its one authored confirmation.
            target.SetPresentationEnabled(true);
        }
    }

    private static string GetCommonLabelForInteraction(string interactionId) => interactionId switch
    {
        RelationsInteractionId => "urman.fullgame:text/pw-label-common-three-places",
        NoteInteractionId => "urman.fullgame:text/pw-label-common-note",
        ReturnInteractionId => "urman.fullgame:text/pw-label-common-return",
        _ => string.Empty
    };

    private void ExitCommonGameplay()
    {
        ClearCommonCaptionSpread();
        ExitCommonNote();
        _approachPending = false;
        ResetRelationsObservation(null);
        ResetHorizonObservation(null);
        _commonTargets.Clear();
        _noteTarget = null;
        _returnTarget = null;
        _relationsAnchor = null;
        _horizonAnchor = null;
        _riseAnchor = null;
        _relationsForestWitness = null;
        _relationsRiverWitness = null;
        _relationsHouseWitness = null;
        _commonHorizonWitness = null;
        _relationsForestCollider = null;
        _relationsRiverCollider = null;
        _relationsHouseCollider = null;
        _commonHorizonCollider = null;
        _commonViewRayExclusions.Clear();
    }

    // Keep the existing view-opening fact, but record it on the ordinary climb
    // or when the player reaches C05 after taking another route through the hill.
    private void ProcessCommonApproach(double delta)
    {
        if (!_approachPending || _approachDispatching || _relationsDispatching || GetTree().Paused
            || _riseAnchor is not { } rise || !GodotObject.IsInstanceValid(rise) || !rise.IsVisibleInTree())
            return;
        _approachRetry = Math.Max(0, _approachRetry - delta);
        if (_approachRetry > 0
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.SessionTransitionActive || player.InIntro
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true }) return;
        var offset = rise.ToLocal(player.GlobalPosition);
        var crossedRise = offset.Z >= 0f && Mathf.Abs(offset.X) <= 6f;
        var reachedVista = _horizonAnchor is { } vista && GodotObject.IsInstanceValid(vista)
            && player.GlobalPosition.DistanceSquaredTo(vista.GlobalPosition)
                <= ObservationStanceRadius * ObservationStanceRadius;
        if ((!crossedRise && !reachedVista)
            || GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator
                { HeldItem: not null } or CarryCoordinator { ActionInProgress: true }
            || !CanBeginCommonAction(ClothInteractionId, out var bridge, out var session)
            || !ReferenceEquals(session, _relationsSession) || bridge.IsPhotoBookProjectionDeferred
            || bridge.PhotoWorldFactObserved(ClothFactId)) return;
        _approachDispatching = true;
        CommitCommonApproachAsync(bridge, _relationsGeneration);
    }

    private async void CommitCommonApproachAsync(RuntimeBridge bridge, int generation)
    {
        try
        {
            await bridge.DispatchInteractionAsync(ClothInteractionId);
        }
        catch (Exception error)
        {
            GD.PushWarning($"W04 panorama approach failed: {error.Message}");
        }
        finally
        {
            if (generation == _relationsGeneration)
            {
                _approachDispatching = false;
                _approachRetry = .8;
            }
        }
    }

    private bool CanBeginCommonAction(string interactionId, out RuntimeBridge bridge, out object session)
    {
        bridge = null!;
        session = null!;
        if (_bridge is not { } currentBridge || !GodotObject.IsInstanceValid(currentBridge)
            || currentBridge.SessionIdentity is not { } currentSession
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("runtime_bridge"), currentBridge)
            || currentBridge.CurrentFullGamePhotoWorldRouteProjection() is not { ActiveSceneId: CommonSceneId } route
            || !ReferenceEquals(route.SessionIdentity, currentSession)
            || !currentBridge.IsInteractionAvailable(interactionId)
            || CommonActionModalOpen()
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.VehicleControlled || player.IsClimbingLadder || !player.IsOnFloor())
            return false;
        bridge = currentBridge;
        session = currentSession;
        return true;
    }

    private bool CanUseCommonReturn() => CanBeginCommonAction(ReturnInteractionId, out _, out _);

    private bool CommonActionModalOpen() =>
        MainMenuUi.AnyUndismissed(GetTree())
        || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("dialogue_ui") is DialogueUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController { ModalOpen: true };

    private void ProcessCommonRelationsObservation()
    {
        if (!TryGetCommonObservationContext(RelationsInteractionId, out var bridge, out var session,
                out var player, out var camera, out var stance, RelationsFactId))
        {
            if (!HasCurrentCommonRoute()) ResetRelationsObservation(null);
            return;
        }
        ResetRelationsObservation(session);
        if (bridge.PhotoWorldFactObserved(RelationsFactId))
        {
            _relationsSeenMask = 0;
            return;
        }
        if (_relationsDispatching) return;
        // Start gathering the real sight lines at C03, but keep gathering them
        // as the player walks the old trail up to C05. A later glance can finish
        // the composition without sending the player back to the lower stance.
        if (_riseAnchor is { } rise && GodotObject.IsInstanceValid(rise)
            && rise.ToLocal(player.GlobalPosition).Z < rise.ToLocal(stance.GlobalPosition).Z)
        {
            return;
        }

        EnsureCommonViewRayExclusion(player);
        var space = GetWorld3D().DirectSpaceState;
        MarkCommonWitness(camera, _relationsForestWitness, _relationsForestCollider, 1, space, ref _relationsSeenMask);
        MarkCommonWitness(camera, _relationsRiverWitness, _relationsRiverCollider, 2, space, ref _relationsSeenMask);
        MarkCommonWitness(camera, _relationsHouseWitness, _relationsHouseCollider, 4, space, ref _relationsSeenMask);
        if (_relationsSeenMask != 7) return;
        if (!bridge.IsInteractionAvailable(RelationsInteractionId))
        {
            _relationsSeenMask = 0;
            return;
        }
        _relationsDispatching = true;
        DispatchCommonRelationsAsync(bridge, session, ++_relationsGeneration);
    }

    private void MarkCommonWitness(
        Camera3D camera, Node3D? witness, CollisionObject3D? collider, int bit,
        PhysicsDirectSpaceState3D space, ref int seenMask)
    {
        if ((seenMask & bit) != 0 || witness is not { } point || !GodotObject.IsInstanceValid(point)
            || !point.IsVisibleInTree()) return;
        var direction = (point.GlobalPosition - camera.GlobalPosition).Normalized();
        if ((-camera.GlobalBasis.Z).Dot(direction) < .88f) return;
        if (CommonWitnessFramedAndVisible(camera, point.GlobalPosition, collider, space))
            seenMask |= bit;
    }

    private void ProcessCommonHorizonObservation(double delta)
    {
        if (!TryGetCommonObservationContext(HorizonInteractionId, out var bridge, out var session,
                out var player, out var camera, out var stance, HorizonFactId))
        {
            _horizonViewElapsed = 0;
            if (!HasCurrentCommonRoute()) ResetHorizonObservation(null);
            return;
        }
        ResetHorizonObservation(session);
        if (_horizonDispatching || bridge.PhotoWorldFactObserved(HorizonFactId)) return;
        if (player.GlobalPosition.DistanceTo(stance.GlobalPosition) > ObservationStanceRadius
            || player.HasPhotoBookGrip || player.ShowingInteractionPrompt(player.FocusedInteractionId)
            || Input.IsActionPressed("interact") || Input.IsActionJustPressed("interact")
            || _commonHorizonWitness is not { } witness
            || !GodotObject.IsInstanceValid(witness) || !witness.IsVisibleInTree()
            || !HasCommonHorizontalSector(camera, 35f))
        {
            _horizonViewElapsed = 0;
            return;
        }

        EnsureCommonViewRayExclusion(player);
        // A point at the edge of the frustum is not an observed common view.
        // Let the player compose it with their own camera; never turn or lock it for them.
        var direction = (witness.GlobalPosition - camera.GlobalPosition).Normalized();
        if ((-camera.GlobalBasis.Z).Dot(direction) < .97f
            || !CommonWitnessFramedAndVisible(camera, witness.GlobalPosition, _commonHorizonCollider,
                GetWorld3D().DirectSpaceState)
            || !bridge.IsInteractionAvailable(HorizonInteractionId))
        {
            _horizonViewElapsed = 0;
            return;
        }
        _horizonViewElapsed += Math.Max(0, Math.Min(delta, .1));
        if (_horizonViewElapsed < CommonViewSettleTime) return;

        _horizonViewElapsed = 0;
        _horizonDispatching = true;
        DispatchCommonHorizonAsync(bridge, session, ++_horizonGeneration);
    }

    private bool TryGetCommonObservationContext(
        string interactionId, out RuntimeBridge bridge, out object session,
        out FirstPersonController player, out Camera3D camera, out Node3D stance, string factId)
    {
        bridge = null!;
        session = null!;
        player = null!;
        camera = null!;
        stance = null!;
        if (_bridge is not { } currentBridge || !GodotObject.IsInstanceValid(currentBridge)
            || currentBridge.SessionIdentity is not { } currentSession
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("runtime_bridge"), currentBridge)
            || currentBridge.CurrentFullGamePhotoWorldRouteProjection() is not { ActiveSceneId: CommonSceneId } route
            || !ReferenceEquals(route.SessionIdentity, currentSession)
            || currentBridge.PhotoWorldFactObserved(factId)
            || !currentBridge.IsInteractionAvailable(interactionId)
            || CommonActionModalOpen()
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController currentPlayer
            || !GodotObject.IsInstanceValid(currentPlayer)
            || currentPlayer.VehicleControlled || currentPlayer.IsClimbingLadder || !currentPlayer.IsOnFloor()
            || currentPlayer.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true } currentCamera)
            return false;

        var requiredStance = interactionId == RelationsInteractionId ? _relationsAnchor : _horizonAnchor;
        if (requiredStance is not { } currentStance || !GodotObject.IsInstanceValid(currentStance)
            || !currentStance.IsVisibleInTree()) return false;
        bridge = currentBridge;
        session = currentSession;
        player = currentPlayer;
        camera = currentCamera;
        stance = currentStance;
        return true;
    }

    private bool HasCurrentCommonRoute() => _bridge is { } bridge
        && GodotObject.IsInstanceValid(bridge)
        && bridge.CurrentFullGamePhotoWorldRouteProjection() is { ActiveSceneId: CommonSceneId } route
        && ReferenceEquals(route.SessionIdentity, bridge.SessionIdentity);

    private void EnsureCommonViewRayExclusion(FirstPersonController player)
    {
        if (_commonViewRayExclusions.Count == 1 && _commonViewRayExclusions[0] == player.GetRid()) return;
        _commonViewRayExclusions.Clear();
        _commonViewRayExclusions.Add(player.GetRid());
    }

    private bool CommonWitnessFramedAndVisible(
        Camera3D camera, Vector3 point, CollisionObject3D? expectedCollider, PhysicsDirectSpaceState3D space)
    {
        if (!camera.IsPositionInFrustum(point)) return false;
        using var ray = PhysicsRayQueryParameters3D.Create(
            camera.GlobalPosition, point, 3u, _commonViewRayExclusions);
        using var hit = space.IntersectRay(ray);
        if (hit.Count == 0) return true;
        return expectedCollider is not null
            && hit["collider"].AsGodotObject() is CollisionObject3D actual
            && ReferenceEquals(actual, expectedCollider);
    }

    private static bool HasCommonHorizontalSector(Camera3D camera, float minimumDegrees)
    {
        var viewport = camera.GetViewport().GetVisibleRect().Size;
        var aspect = viewport.X / Math.Max(viewport.Y, 1f);
        var tangent = Mathf.Tan(Mathf.DegToRad(camera.Fov) * 0.5f);
        var horizontalHalfAngle = camera.KeepAspect == Camera3D.KeepAspectEnum.Width
            ? Mathf.Atan(tangent)
            : Mathf.Atan(tangent * aspect);
        return Mathf.RadToDeg(horizontalHalfAngle * 2f) >= minimumDegrees;
    }

    private static CollisionObject3D? FindCommonCollisionAncestor(Node node)
    {
        for (Node? current = node; current is not null; current = current.GetParent())
            if (current is CollisionObject3D collision) return collision;
        return null;
    }

    private void ResetRelationsObservation(object? session)
    {
        if (ReferenceEquals(_relationsSession, session)) return;
        _relationsGeneration++;
        _approachDispatching = false;
        _approachRetry = 0;
        _relationsSession = session;
        _relationsSeenMask = 0;
        _relationsDispatching = false;
    }

    private void ResetHorizonObservation(object? session)
    {
        if (ReferenceEquals(_horizonSession, session)) return;
        _horizonGeneration++;
        _horizonSession = session;
        _horizonDispatching = false;
        _horizonViewElapsed = 0;
    }

    private async void DispatchCommonRelationsAsync(RuntimeBridge bridge, object session, int generation)
    {
        await DispatchCommonObservationAsync(bridge, session, generation,
            RelationsInteractionId, RelationsFactId, isRelations: true);
    }

    private async void DispatchCommonHorizonAsync(RuntimeBridge bridge, object session, int generation)
    {
        await DispatchCommonObservationAsync(bridge, session, generation,
            HorizonInteractionId, HorizonFactId, isRelations: false);
    }

    private async System.Threading.Tasks.Task DispatchCommonObservationAsync(
        RuntimeBridge bridge, object session, int generation, string interactionId, string factId, bool isRelations)
    {
        var committed = false;
        try
        {
            committed = await bridge.DispatchInteractionAsync(interactionId);
        }
        catch (Exception error)
        {
            GD.PushWarning($"W04 observation {interactionId} failed: {error.Message}");
        }

        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return;
        var currentGeneration = isRelations ? _relationsGeneration : _horizonGeneration;
        if (generation != currentGeneration
            || !ReferenceEquals(session, isRelations ? _relationsSession : _horizonSession)) return;
        if (isRelations)
        {
            _relationsDispatching = false;
            _relationsSeenMask = 0;
        }
        else
        {
            _horizonDispatching = false;
            if (committed && ReferenceEquals(bridge.SessionIdentity, session) && HasCurrentCommonRoute()
                && bridge.PhotoWorldFactObserved(HorizonFactId) && !CommonActionModalOpen()
                && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
                player.ShowRemark("Айдар", "Наш. Вон и крыльцо…");
        }
    }
}
