using Godot;

namespace Urman.Godot;

public partial class W04Controller
{
    private bool _takingHillPhoto;
    private bool _hillFramed;

    internal bool TryGetHillPhotoTarget(FirstPersonController player, out Vector3 point, out string label,
        out bool inspection, out bool showKey)
    {
        point = default;
        label = "Вершина холма";
        inspection = showKey = false;
        if (_horizonAnchor is not { } stance || _relationsHouseWitness is not { } house
            || !HasCurrentCommonRoute()) return false;
        point = stance.GlobalPosition;
        if (player.GlobalPosition.DistanceSquaredTo(point) > ObservationStanceRadius * ObservationStanceRadius)
            return true;
        point = house.GlobalPosition + Vector3.Up * 2.5f;
        inspection = true;
        showKey = _hillFramed && !_takingHillPhoto;
        label = showKey ? $"{InputBindingService.ActionHint("interact", player.CurrentInputDevice == "gamepad")} Снять дом для Алсу"
            : "Дом за рекой";
        return true;
    }

    private bool HillInView(FirstPersonController player, Camera3D camera)
    {
        if (!IsInsideTree() || IsQueuedForDeletion() || GetTree().Paused || !HasCurrentCommonRoute()
            || _horizonAnchor is not { } stance || _relationsHouseWitness is not { } house
            || !IsInstanceValid(player) || !IsInstanceValid(camera) || !camera.Current || player.ModalOpen
            || player.InIntro || player.HasPhotoBookGrip || player.VehicleControlled || player.IsClimbingLadder
            || !player.IsOnFloor() || player.ShowingInteractionPrompt(player.FocusedInteractionId)
            || player.GlobalPosition.DistanceSquaredTo(stance.GlobalPosition) > ObservationStanceRadius * ObservationStanceRadius
            || _bridge is not { IsPhotoBookProjectionDeferred: false } bridge || CommonActionModalOpen()
            || !bridge.PhotoWorldFactObserved(HorizonFactId) || bridge.PhotoWorldFactObserved(NoteFactId)
            || GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator
                { HeldItem: not null } or CarryCoordinator { ActionInProgress: true }) return false;

        var roof = house.GlobalPosition + Vector3.Up * 2.5f;
        // Stay inside the tightened lens before starting the zoom, including on narrow screens.
        var aim = camera.ToLocal(roof);
        if (aim.Z >= 0f || Mathf.Abs(aim.Y) > -aim.Z * .13f
            || Mathf.Abs(aim.X) > -aim.Z * .13f * camera.GetViewport().GetVisibleRect().Size.Aspect()) return false;
        EnsureCommonViewRayExclusion(player);
        return CommonWitnessFramedAndVisible(camera, roof, _relationsHouseCollider, GetWorld3D().DirectSpaceState);
    }

    private void ProcessHillShutter()
    {
        _hillFramed = false;
        if (_horizonDispatching || _horizonAnchor is not { } stance || !stance.IsVisibleInTree()
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.GlobalPosition.DistanceSquaredTo(stance.GlobalPosition) > ObservationStanceRadius * ObservationStanceRadius
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { } camera
            || !HillInView(player, camera)) return;
        _hillFramed = true;
        player.FrameHillPrint(GetProcessDeltaTime());
    }

    private bool TryTakeHillPhoto()
    {
        if (!_hillFramed || _takingHillPhoto || !CanBeginCommonAction(NoteInteractionId, out var bridge, out var session)
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { } camera
            || !HillInView(player, camera)) return false;
        _takingHillPhoto = true;
        UiFoley.PlayWorld(this, camera.GlobalPosition - camera.GlobalBasis.Z * .2f, "camera_curtain", -13f, 6f, 2f);
        CaptureHillPrint(bridge, session, player, camera);
        return true;
    }

    private async void CaptureHillPrint(RuntimeBridge bridge, object session, FirstPersonController player, Camera3D camera)
    {
        RuntimeBridge.CommonNoteSaveResult result;
        try
        {
            result = await bridge.TakeCommonHillPhotoAsync(camera, () => IsInstanceValid(this) && HillInView(player, camera));
        }
        finally { _takingHillPhoto = false; }
        if (!IsInstanceValid(this) || !IsInsideTree() || !IsInstanceValid(player) || !IsInstanceValid(bridge)
            || !ReferenceEquals(session, bridge.SessionIdentity) || !HasCurrentCommonRoute()) return;
        if (result == RuntimeBridge.CommonNoteSaveResult.Saved)
            UiFoley.PlayTitlePhrase(this, "HillPrint", 11.55f, -21f, end: 15.8, fadeOut: .7);
        else if (result == RuntimeBridge.CommonNoteSaveResult.CommittedNotSaved)
            player.NotifyTraversal("Снимок в альбоме. Автосохранение не удалось.");
        else if (result == RuntimeBridge.CommonNoteSaveResult.Rejected)
            player.NotifyTraversal("Снимок не получился. Попробуйте ещё раз.");
    }
}
