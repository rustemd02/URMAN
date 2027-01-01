using System;
using Godot;

namespace Urman.Godot;

public partial class W03Controller
{
    private Camera3D? _finderView;
    private CanvasLayer? _finderGlass;
    private FirstPersonController? _finderPlayer;
    private int _finderLastDrawn;
    private double _finderSeconds;

    private void BuildHousePhotographerComparison(RuntimeBridge? bridge)
    {
        if (_cameraShadowWitness is not { } strap) return;
        // Aiming at the lens, body or either side of the loop should work.
        var target = EnsureHouseTarget("GardenCamera", CameraPositionInteractionId, strap, .3f, -.26f, bridge);
        if (target is null) return;
        target.GlobalPosition += Vector3.Left * .18f;
        target.GetChild<CollisionShape3D>(0).Shape = new BoxShape3D { Size = new(.53f, 1.53f, .56f) };
        target.PresentationBeforeDispatch = BeginGardenFinder;
    }

    private bool BeginGardenFinder()
    {
        if (_finderView is not null || PhotoBookReturnActionInProgress
            || !CanBeginHouseAction(CameraPositionInteractionId, out var bridge, out var session)
            || bridge.IsPhotoWorldPresentationDeferred || !ReferenceEquals(session, bridge.PhotoWorldPresentationIdentity)
            || _cameraShadowWitness is not { } strap || !strap.IsVisibleInTree()
            || _houseChairWitness is null || _houseAppleWitness is null
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || !player.IsOnFloor() || player.SessionTransitionActive || player.VehicleControlled || player.IsClimbingLadder
            || player.OpenReplyView(_world, 57.4f) is not { } view) return false;

        ResetHousePhotographerObservationSession(session);
        _finderView = view;
        _finderPlayer = player;
        _finderSeconds = 0;
        _finderLastDrawn = Engine.GetFramesDrawn();
        // Raise the camera off its peg. Frame the very same chair and apple
        // seen from the two gates, through the long lens on the camera body.
        view.GlobalPosition = strap.GlobalPosition + new Vector3(-.44f, .14f, .11f);
        view.KeepAspect = Camera3D.KeepAspectEnum.Height;
        var aspect = GetViewport().GetVisibleRect().Size.Aspect();
        view.Fov = 4.65f * Math.Max(1f, 1.5f / aspect);
        if (GetNodeOrNull<WorldEnvironment>("WorldEnvironment")?.Environment?.Duplicate() is global::Godot.Environment lens)
        {
            lens.FogDensity *= .22f;
            lens.FogHeightDensity *= .15f;
            lens.FogSunScatter *= .4f;
            view.Environment = lens;
        }
        view.Far = Math.Max(75f, view.Far);
        view.LookAt(_houseChairWitness.GlobalPosition.Lerp(_houseAppleWitness.GlobalPosition, .55f)
            + Vector3.Up * .055f);
        view.ResetPhysicsInterpolation();
        if (_finderGlass is null) AddChild(_finderGlass = BuildGardenFinder());
        _finderGlass.Visible = true;
        player.SetModalOpen(true);
        bridge.PlayTimeBoundary += OnFinderBoundary;
        UiFoley.PlayWorld(_world, strap.GlobalPosition, "strap", -15f, 6f, 1.8f);
        PlayCanopyCall(throughLens: true);
        return false;
    }

    private void ProcessGardenFinder(double delta)
    {
        if (_finderView is not { } view) return;
        if (_bridge is not { } bridge || !IsHousePhysicalActionCurrent(bridge, _housePhotographerObservationSession, allowModal: true)
            || bridge.IsPhotoWorldPresentationDeferred || !_world.IsVisibleInTree()
            || _finderPlayer is not { } player || !IsInstanceValid(player) || !player.ModalOpen || player.SessionTransitionActive
            || !IsInstanceValid(view) || !view.Current || OtherHouseFrameModalOpen())
        {
            CloseGardenFinder();
            return;
        }

        var drawn = Engine.GetFramesDrawn();
        if (drawn == _finderLastDrawn || !DisplayServer.WindowIsFocused() || GetTree().Paused) return;
        _finderLastDrawn = drawn;
        _finderSeconds += Math.Clamp(delta, 0, .1);
        if (_finderSeconds >= 3.6) FinishGardenFinder();
    }

    private void FinishGardenFinder()
    {
        if (_finderView is not { } view) return;
        var seen = _finderSeconds >= .55 && IsInstanceValid(view) && view.Current && DisplayServer.WindowIsFocused()
            && _houseChairWitness is { } chair && view.IsPositionInFrustum(chair.GlobalPosition)
            && _houseAppleWitness is { } apple && view.IsPositionInFrustum(apple.GlobalPosition);
        CloseGardenFinder();
        if (!seen || !CanBeginHouseAction(CameraPositionInteractionId, out var bridge, out var session)
            || !ReferenceEquals(_housePhotographerObservationSession, session) || bridge.IsPhotoWorldPresentationDeferred
            || bridge.PhotoWorldFactObserved(CameraPositionFactId)) return;
        _housePhotographerDispatching = true;
        DispatchHousePhotographerObservationAsync(bridge, session, ++_housePhotographerGeneration);
    }

    private void OnFinderBoundary(string boundary)
    {
        if (boundary == "load-start") CloseGardenFinder();
    }

    private void CloseGardenFinder()
    {
        if (_finderView is not { } view) return;
        _finderView = null;
        if (_bridge is { } bridge && IsInstanceValid(bridge)) bridge.PlayTimeBoundary -= OnFinderBoundary;
        if (IsInstanceValid(_finderGlass)) _finderGlass!.Visible = false;
        if (_finderPlayer is { } player && IsInstanceValid(player))
        {
            player.CloseReplyView(view);
            if (IsInsideTree() && !OtherHouseFrameModalOpen()
                && ReferenceEquals(GetTree().GetFirstNodeInGroup("player_controller"), player)
                && ReferenceEquals(_housePhotographerObservationSession, _bridge?.ProjectionSessionIdentity))
                player.SetModalOpen(false);
        }
        else if (IsInstanceValid(view)) view.QueueFree();
        _finderPlayer = null;
    }
}
