using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W05Controller
{
    internal const string OrderInteractionId = "urman.fullgame:interaction/pw-cellar-order";
    internal const string BoxInteractionId = "urman.fullgame:interaction/pw-cellar-object";
    internal const string ResponseInteractionId = "urman.fullgame:interaction/pw-cellar-response";
    private const string NicheInteractionId = "urman.fullgame:interaction/pw-cellar-niche";
    private const string ReturnInteractionId = "urman.fullgame:interaction/pw-cellar-return";
    private const string OrderFactId = "cellar_household_pattern_seen";
    private const string BoxFactId = "cellar_box_returned";
    private const string ResponseFactId = "cellar_response_seen";
    private const string NicheFactId = "cellar_niche_seen";
    private readonly List<InteractionTarget> _cellarTargets = [];
    private InteractionTarget _responseTarget = null!;
    private InteractionTarget _nicheTarget = null!;
    private InteractionTarget _returnTarget = null!;
    private object? _actionSession;
    private int _actionGeneration;
    private bool _committing;

    internal bool TryGetCellarObjectiveTarget(object? identity, string interactionId, FirstPersonController player,
        out Vector3 point, out string label, out bool inspectionPoint)
    {
        point = default;
        label = string.Empty;
        inspectionPoint = false;
        if (!_active || identity is null || !ReferenceEquals(identity, _session)) return false;

        if (interactionId == ResponseInteractionId)
        {
            if (!_responseTarget.PresentationEnabled || !_responseTarget.IsVisibleInTree()) return false;
            point = _responseTarget.GlobalPosition;
            label = _responsePhase == CellarResponsePhase.Ready ? "Чашка на табурете" : "Звон посуды";
        }
        else if (interactionId is OrderInteractionId or BoxInteractionId)
        {
            if (!_carryAttached || !_familyBox.IsVisibleInTree()) return false;
            var holding = ReferenceEquals(_carryCoordinator.HeldItem, _familyBox);
            point = holding ? _boxRest.GlobalPosition : _familyBox.GlobalPosition + Vector3.Up * (_familyBox.Size.Y * .5f);
            label = holding ? "Полка" : "Шкатулка";
        }
        else return false;

        inspectionPoint = player.GlobalPosition.DistanceSquaredTo(point) <= 3f * 3f;
        return true;
    }

    private void BuildCellarGameplay()
    {
        _responseTarget = CellarTarget("InspectBichuraResponse", ResponseInteractionId,
            "Осмотреть чашку", _responseRest, new SphereShape3D { Radius = .19f }, Vector3.Up * .10f);
        _responseTarget.PresentationBeforeDispatch = InspectCellarResponse;
        _nicheTarget = CellarTarget("InspectActualNiche", NicheInteractionId,
            "Заглянуть в нишу", _niche, new SphereShape3D { Radius = .26f }, Vector3.Zero);
        _nicheTarget.PresentationBeforeDispatch = () => CanUseCellarAction(NicheInteractionId, out _, out _);
        var returnWitness = _world.GetNode<Node3D>("B07HomeThreshold/ReturnWitness");
        _returnTarget = CellarTarget("CellarHomeReturn", ReturnInteractionId,
            "Вернуться к семье", returnWitness, new SphereShape3D { Radius = .4f }, Vector3.Zero);
        _returnTarget.PresentationBeforeDispatch = () => CanUseCellarAction(ReturnInteractionId, out _, out _);
    }

    private InteractionTarget CellarTarget(string name, string interactionId, string prompt,
        Node3D anchor, Shape3D shape, Vector3 offset)
    {
        var target = new InteractionTarget { Name = name, InteractionId = interactionId, Prompt = prompt,
            CollisionLayer = 4u, CollisionMask = 0u };
        target.ConfigureRayOnly();
        target.AddChild(new CollisionShape3D { Name = name + "Ray", Shape = shape });
        anchor.AddChild(target);
        target.Position = offset;
        target.SetPresentationEnabled(false);
        _cellarTargets.Add(target);
        return target;
    }

    private bool CanUseCellarAction(string interactionId, out RuntimeBridge bridge, out object session)
    {
        if (!TryCurrentCellar(out bridge, out session) || !_active
            || bridge.IsPhotoWorldPresentationDeferred
            || bridge.SessionIdentity is not { } activeSession
            || !ReferenceEquals(activeSession, session)
            || CellarModalOpen()
            || !bridge.IsInteractionAvailable(interactionId)
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || !GodotObject.IsInstanceValid(player) || player.VehicleControlled || player.IsClimbingLadder
            || !player.IsOnFloor()) return false;
        return true;
    }

    private bool CellarModalOpen() => MainMenuUi.AnyUndismissed(GetTree())
        || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("dialogue_ui") is DialogueUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController { ModalOpen: true };

    private void ApplyCellarGameplayProjection(bool active, RuntimeBridge? bridge)
    {
        foreach (var target in _cellarTargets) target.SetPresentationEnabled(active);
        if (!active || bridge is null)
        {
            ProjectCellarCarry(false, bridge);
            return;
        }
        ProjectCellarCarry(active, bridge);
        ProjectCellarResponseTarget(bridge);
        _nicheTarget.SetPresentationEnabled(bridge.PhotoWorldFactObserved(ResponseFactId)
            && !bridge.PhotoWorldFactObserved(NicheFactId));
        ApplyCommittedCellarPoses(bridge);
    }

    private void ProcessCellarGameplay(double delta)
    {
        if (!TryCurrentCellar(out var bridge, out var session) || bridge.IsPhotoWorldPresentationDeferred
            || !ReferenceEquals(_session, session))
        {
            if (_actionSession is not null || _responseSession is not null) CancelCellarActions();
            _cupLookTime = 0;
            CancelCellarAudio();
            return;
        }
        if (_actionSession is not null && !ReferenceEquals(_actionSession, session)) CancelCellarActions();
        ProcessCellarAudio(delta, bridge, session);
        ProcessCellarBox(bridge, session);
        ProcessCellarResponse(delta, bridge, session);
    }

    // Both physical actions use the authored dispatch and its checkpoint. The
    // box transform still belongs to the carry snapshot, never to a story flag.
    private async void CommitCellarActionAsync(RuntimeBridge bridge, object session, string interactionId)
    {
        if (_committing) return;
        var generation = ++_actionGeneration;
        _actionSession = session;
        _committing = true;
        try
        {
            await bridge.DispatchInteractionAsync(interactionId);
        }
        catch (Exception error)
        {
            GD.PushWarning($"W05 {interactionId} commit failed: {error.Message}");
        }
        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()
            || generation != _actionGeneration || !TryCurrentCellar(out var current, out var identity)
            || !ReferenceEquals(current, bridge) || !ReferenceEquals(identity, session)) return;
        _committing = false;
        _actionSession = null;
        ApplyProjection();
    }

    private void CancelCellarActions()
    {
        CancelCellarAudio();
        _actionGeneration++;
        _actionSession = null;
        _committing = false;
        _boxPlacementWasEligible = false;
        _boxHeldThisVisit = false;
        CancelCellarResponse();
        if (_responseObject is { } cup && GodotObject.IsInstanceValid(cup) && cup.IsInsideTree())
            ApplyCommittedCellarPoses(_bridge);
    }
}
