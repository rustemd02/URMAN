using Godot;

namespace Urman.Godot;

public partial class W04Controller
{
    private bool _hillPhotoNeedsRelease = true;

    public override void _Notification(int what)
    {
        // A paused tree stops _Process before it can clear a partial look.
        if (what == NotificationPaused)
        {
            _horizonViewElapsed = 0;
            _hillPhotoNeedsRelease = true;
        }
    }

    private bool TryGetCommonObservationInput(out string interactionId, out FirstPersonController player)
    {
        interactionId = string.Empty;
        player = null!;
        if (!HasCurrentCommonRoute() || _bridge is not { } bridge || bridge.IsPhotoBookProjectionDeferred
            || GetTree().Paused || CommonActionModalOpen()
            || _approachDispatching || _relationsDispatching || _horizonDispatching
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController current
            || current.SessionTransitionActive || current.InIntro || current.VehicleControlled
            || current.IsClimbingLadder || !current.IsOnFloor()
            || GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator
                { HeldItem: not null } or CarryCoordinator { ActionInProgress: true })
            return false;

        if (bridge.PhotoWorldFactObserved(HorizonFactId)
            || _horizonAnchor is not { } horizon || !GodotObject.IsInstanceValid(horizon)
            || current.GlobalPosition.DistanceSquaredTo(horizon.GlobalPosition)
                > ObservationStanceRadius * ObservationStanceRadius
            || !bridge.IsInteractionAvailable(HorizonInteractionId)) return false;
        interactionId = HorizonInteractionId;
        player = current;
        return true;
    }

    private void ProcessCommonObservationInput()
    {
        if (!Input.IsActionPressed("interact") && !Input.IsActionJustPressed("interact"))
            _hillPhotoNeedsRelease = false;
        var available = TryGetCommonObservationInput(out var interactionId, out _);
        // On the hill it is turning back towards the village that reveals
        // the composition. Apply the same input gates before counting any time.
        if (available && interactionId == HorizonInteractionId)
            ProcessCommonHorizonObservation(GetProcessDeltaTime());
        else _horizonViewElapsed = 0;
        ProcessHillShutter();
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (inputEvent is InputEventKey { Echo: true } || GetTree().Paused
            || CommonNoteOpen || inputEvent.IsActionPressed("pause")) return;
        if (!inputEvent.IsActionPressed("interact"))
        {
            if (!Input.IsActionPressed("interact")) _hillPhotoNeedsRelease = false;
            return;
        }
        if (_hillPhotoNeedsRelease) return;
        _hillPhotoNeedsRelease = true;
        if (inputEvent.IsActionPressed("interact") && TryTakeHillPhoto())
            GetViewport().SetInputAsHandled();
    }
}
