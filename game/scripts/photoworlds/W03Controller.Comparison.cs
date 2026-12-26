using Godot;

namespace Urman.Godot;

public partial class W03Controller
{
    private PhotoSceneReference? _housePhotoReference;
    private Texture2D? _houseComparisonFront;
    private object? _housePhotoComparisonSession;
    private Label3D? _houseComparisonGuide;
    private bool _houseComparisonNeedsRelease = true;
    private bool _houseComparisonFromAlbum;
    private bool _houseComparisonFinishedHere;

    private void BuildHousePhotographerComparison()
    {
        _houseComparisonFront = JournalUi.PhotoBookFrontTexture("P-HOUSE");
        _houseComparisonGuide = new Label3D
        {
            Name = "HousePhotoComparisonGuide", Font = ThemeDB.FallbackFont,
            FontSize = 38, PixelSize = .0018f, Width = 760,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Shaded = false,
            Modulate = new Color("f5efdd"), OutlineModulate = new Color("354037"),
            OutlineSize = 5, Visible = false
        };
        _world.AddChild(_houseComparisonGuide);
    }

    // The same generous H05 stance used by the original observation. Raising
    // the acquired print adds no foot-level ray target or new persistent flag.
    private bool TryGetHouseComparisonPlayer(out FirstPersonController player)
    {
        player = null!;
        if (_bridge is not { } bridge || !IsValidHouseWorldBridge(bridge)
            || bridge.SessionIdentity is not { } session
            || bridge.CurrentFullGamePhotoWorldRouteProjection() is not { ActiveSceneId: HouseSceneId } route
            || !ReferenceEquals(route.SessionIdentity, session)
            || !ReferenceEquals(session, bridge.PhotoWorldPresentationIdentity)
            || bridge.IsPhotoWorldPresentationDeferred || GetTree().Paused
            || _world is null || !_world.IsVisibleInTree() || HouseActionModalOpen()
            || _housePhysicalPhase != HousePhysicalPhase.Idle || HouseFrameReaderOpen
            || _cameraWitness is not { } stance || !GodotObject.IsInstanceValid(stance) || !stance.IsVisibleInTree()
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController current
            || current.SessionTransitionActive || current.InIntro || current.VehicleControlled
            || current.IsClimbingLadder || !current.IsOnFloor())
            return false;
        if (current.GlobalPosition.DistanceTo(stance.GlobalPosition) > HousePhotographerStanceRadius)
        {
            _houseComparisonFinishedHere = false;
            return false;
        }
        if (GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator
                { HeldItem: not null } or CarryCoordinator { ActionInProgress: true }
            || current.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true })
            return false;
        player = current;
        return true;
    }

    private static PhotoSceneReference? RaisedHousePhoto(FirstPersonController player)
    {
        var count = player.GetChildCount();
        for (var index = 0; index < count; index++)
            if (player.GetChild(index) is PhotoSceneReference { Visible: true } photo && !photo.IsQueuedForDeletion())
                return photo;
        return null;
    }

    private bool CanStartHousePhotographerComparison(out FirstPersonController player, out PhotoSceneReference? raised)
    {
        raised = null;
        if (!TryGetHouseComparisonPlayer(out player) || _housePhotoComparisonSession is not null
            || _housePhotographerDispatching || _twoViewsDispatching || _houseViewDispatching
            || _bridge is not { } bridge || bridge.SessionIdentity is not { } session)
            return false;

        var recorded = bridge.PhotoWorldFactObserved(CameraPositionFactId);
        if (recorded ? _houseComparisonFinishedHere || player.CurrentRemark.Length != 0
            : !bridge.PhotoWorldFactObserved(TwoViewsFactId) || !bridge.IsInteractionAvailable(CameraPositionInteractionId))
            return false;
        if (!player.CanShowPhotoSceneReference(bridge, "P-HOUSE", allowJournalModal: false)) return false;

        // A print held from the album needs no new press. Only a fresh E competes
        // with ordinary ray interactions, and it must never replace a raised print.
        raised = RaisedHousePhoto(player);
        if (raised is not null)
        {
            if (recorded || !raised.IsRaisedFor(player, bridge, session, "P-HOUSE")) return false;
        }
        else if (_houseComparisonNeedsRelease || _houseComparisonFront is null || player.PeekRayTarget() is not null)
            return false;

        var camera = player.GetNode<Camera3D>("Head/Camera3D");
        var space = GetWorld3D().DirectSpaceState;
        if (!_houseViewRayExclusions.Contains(player.GetRid()))
        {
            _houseViewRayExclusions.Clear();
            _houseViewRayExclusions.Add(player.GetRid());
        }
        return _cameraShadowWitness is { } shadow && GodotObject.IsInstanceValid(shadow)
                && HouseWitnessFramedAndVisible(camera, shadow.GlobalPosition, _cameraShadowCollider, space)
            || _cameraWindowWitness is { } window && GodotObject.IsInstanceValid(window)
                && HouseWitnessFramedAndVisible(camera, window.GlobalPosition, _cameraWindowCollider, space);
    }

    private void ProcessHousePhotographerComparison()
    {
        if (!Input.IsActionPressed("interact") && !Input.IsActionJustPressed("interact"))
            _houseComparisonNeedsRelease = false;
        if (_housePhotoComparisonSession is { } session)
        {
            if (!TryGetHouseComparisonPlayer(out var player) || _bridge is not { } bridge
                || !ReferenceEquals(session, bridge.SessionIdentity)
                || _housePhotoReference is not { } reference || !GodotObject.IsInstanceValid(reference)
                || !reference.IsRaisedFor(player, bridge, session, "P-HOUSE"))
                LowerHousePhotographerPhoto();
            _houseComparisonGuide!.Visible = false;
            return;
        }

        var offer = CanStartHousePhotographerComparison(out var observer, out var raised);
        if (offer && raised is not null && _bridge?.SessionIdentity is { } albumSession)
        {
            BeginHousePhotographerComparison(raised, albumSession, fromAlbum: true);
            return;
        }
        _houseComparisonGuide!.Visible = offer;
        if (!offer)
        {
            _houseComparisonNeedsRelease = true;
            return;
        }
        var key = InputBindingService.ActionHint("interact", observer.CurrentInputDevice == "gamepad");
        _houseComparisonGuide.Text = _bridge!.PhotoWorldFactObserved(CameraPositionFactId)
            ? $"{key} Сверить ещё раз" : $"{key} Поднять снимок";
        var toward = -observer.GlobalBasis.Z;
        _houseComparisonGuide.GlobalPosition = observer.GlobalPosition + toward * 1.1f + Vector3.Up * 1.15f;
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (inputEvent is InputEventKey { Echo: true } || !inputEvent.IsActionPressed("interact")
            || !CanStartHousePhotographerComparison(out var player, out var raised) || raised is not null
            || _bridge is not { } bridge || bridge.SessionIdentity is not { } session
            || !player.TryShowPhotoSceneReference(bridge, session, "P-HOUSE", _houseComparisonFront!)
            || RaisedHousePhoto(player) is not { } reference || !reference.IsRaisedFor(player, bridge, session, "P-HOUSE"))
            return;
        BeginHousePhotographerComparison(reference, session, fromAlbum: false);
        GetViewport().SetInputAsHandled();
    }

    private void BeginHousePhotographerComparison(PhotoSceneReference reference, object session, bool fromAlbum)
    {
        _housePhotoReference = reference;
        _houseComparisonFromAlbum = fromAlbum;
        _housePhotoComparisonSession = session;
        _houseComparisonNeedsRelease = true;
        ClearHousePhotographerSightings();
        _houseComparisonGuide!.Visible = false;
    }

    private void LowerHousePhotographerPhoto(bool completed = false)
    {
        // Stepping out of H05 cancels the observation, not the player's album view.
        if (completed) _houseComparisonFinishedHere = true;
        if ((!_houseComparisonFromAlbum || completed)
            && _housePhotoReference is { } reference && GodotObject.IsInstanceValid(reference))
            reference.Dismiss();
        _houseComparisonFromAlbum = false;
        _housePhotoReference = null;
        _housePhotoComparisonSession = null;
        _houseComparisonNeedsRelease = true;
        ClearHousePhotographerSightings();
        if (_houseComparisonGuide is { } guide && GodotObject.IsInstanceValid(guide)) guide.Visible = false;
    }
}
