using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Urman.Godot;

public partial class W02Controller
{
    private const double ReflectionObservationPollSeconds = 0.2;
    private const float ReflectionComparisonHoldSeconds = .9f;
    private const string ReflectionFactId = "water_reflection_relation_seen";
    private const string ReflectionSketchAssetId = "urman.fullgame:asset/w02-water-reflection-relation-sketch";
    private const string ReflectionLabelTextId = "urman.fullgame:text/pw-label-water-reflection";

    // Geometry is authored by W02Controller after the R03 outcrop is built.
    // These are the three reflected supports and the old approach edge below
    // the water; the same samples are used for the objective and comparison.
    private Vector3[] _reflectionObservationPoints = [];
    private Node3D? _reflectionObservationStand;
    private Vector2 _reflectionObservationStandHalfExtents;
    private readonly global::Godot.Collections.Array<Rid> _reflectionObservationRayExclusions = new();
    private readonly System.Collections.Generic.List<MeshInstance3D> _reflectionClueMeshes = [];
    private Material? _reflectionClueMaterial;
    private Material? _reflectionDiscoveredClueMaterial;
    private InteractionTarget? _reflectionTarget;
    private string? _reflectionComparisonCue;
    private object? _reflectionObservationSessionIdentity;
    private bool _reflectionComparisonActive;
    private bool _reflectionContextNeedsRelease = true;
    private bool _reflectionFrameReady;
    private double _reflectionComparisonElapsed;
    private object? _reflectionComparisonSession;
    private string? _reflectionComparisonSceneId;
    private object? _reflectionObservationDispatchSession;
    private bool _reflectionObservationDispatching;
    private int _reflectionObservationGeneration;
    private double _reflectionObservationPollElapsed;
    private object? _reflectionRemarkShownSession;
    private object? _reflectionRemarkPendingSession;
    private PhotoSceneReference? _reflectionPhotoReference;
    private bool _reflectionPhotoFromAlbum;

    internal bool TryRevealWaterPrint()
    {
        if (!IsInsideTree() || IsQueuedForDeletion() || DisplayServer.GetName() == "headless"
            || _bridge?.ActiveSceneId != RiverSceneId
            || GetNodeOrNull<Node3D>("Anchors/R00") is not { } entry
            || entry.GetNodeOrNull<Camera3D>("PWaterPhotoCamera") is not { } lens
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.GlobalPosition.DistanceSquaredTo(entry.GlobalPosition) > .25f) return false;
        UiFoley.PlayTitlePhrase(this, "RiverPrintTheme", 0f, -18f, sample: "river_memory");
        if (player.Accessibility.ReducedMotion) return false;
        // KeepAspectCovered crops the 3:2 print vertically on wide screens.
        // The player's eyes are also 29 cm above the still camera.
        const float printAspect = 3f / 2f;
        var crop = Mathf.Min(1f, printAspect / GetViewport().GetVisibleRect().Size.Aspect());
        var fov = 2f * Mathf.Atan(Mathf.Tan(Mathf.DegToRad(lens.Fov * .5f)) * crop);
        player.MatchPrintLens(Mathf.RadToDeg(fov), pitch: -28.9f);
        return true;
    }

    private void LowerReflectionPhoto(bool keepAlbumPhoto = false)
    {
        if ((!keepAlbumPhoto || !_reflectionPhotoFromAlbum)
            && _reflectionPhotoReference is { } reference && GodotObject.IsInstanceValid(reference))
            reference.Dismiss();
        _reflectionPhotoReference = null;
        _reflectionPhotoFromAlbum = false;
    }

    internal bool TryGetReflectionObjectiveTarget(object? identity, FirstPersonController player,
        out Vector3 point, out string label, out bool inspectionPoint)
    {
        point = default;
        label = string.Empty;
        inspectionPoint = false;
        if (!IsCurrentRiverObjective(identity)
            || _reflectionObservationStand is not { } stand || !GodotObject.IsInstanceValid(stand)
            || !stand.IsVisibleInTree() || _reflectionObservationPoints.Length != 4)
            return false;

        if (_reflectionComparisonActive)
        {
            if (!player.IsOnFloor() || !IsInsideReflectionStand(stand, player.GlobalPosition))
            {
                point = stand.GlobalPosition;
                label = "Вернитесь на сухую площадку";
                return true;
            }

            point = ReflectionComparisonCenter();
            label = _reflectionFrameReady ? "Удержите ракурс" : _reflectionComparisonCue ?? "Найдите отражения в воде";
            inspectionPoint = true;
            return true;
        }

        if (!player.IsOnFloor())
        {
            point = stand.GlobalPosition;
            label = "Площадка у воды";
            return true;
        }

        if (IsInsideReflectionStand(stand, player.GlobalPosition))
        {
            point = ReflectionComparisonCenter();
            label = _reflectionComparisonCue ?? "Повернитесь к трём опорам";
            inspectionPoint = true;
            return true;
        }

        point = stand.GlobalPosition;
        label = "Площадка у воды";
        return true;
    }

    private Vector3 ReflectionComparisonCenter()
    {
        var center = Vector3.Zero;
        foreach (var subject in _reflectionObservationPoints) center += subject;
        return _reflectionObservationPoints.Length == 0
            ? center
            : center / _reflectionObservationPoints.Length;
    }

    private bool IsInsideReflectionStand(Node3D stand, Vector3 position)
    {
        var local = stand.ToLocal(position);
        return Math.Abs(local.X) <= _reflectionObservationStandHalfExtents.X
            && Math.Abs(local.Z) <= _reflectionObservationStandHalfExtents.Y;
    }

    private void ApplyReflectionDiscoveryProjection(bool discovered)
    {
        if (discovered) _reflectionComparisonCue = null;
        var material = discovered ? _reflectionDiscoveredClueMaterial : _reflectionClueMaterial;
        if (material is null) return;
        foreach (var mesh in _reflectionClueMeshes)
        {
            if (GodotObject.IsInstanceValid(mesh))
                mesh.MaterialOverride = material;
        }

        if (discovered)
        {
            LowerReflectionPhoto();
            _reflectionComparisonActive = false;
            _reflectionFrameReady = false;
            _reflectionComparisonElapsed = 0;
            _reflectionComparisonSession = null;
            _reflectionComparisonSceneId = null;
            _reflectionTarget?.SetPresentationEnabled(false);
        }
    }

    private void ResetReflectionObservation(object? sessionIdentity)
    {
        LowerReflectionPhoto();
        _reflectionContextNeedsRelease = true;
        _reflectionObservationGeneration++;
        _reflectionObservationSessionIdentity = sessionIdentity;
        _reflectionComparisonActive = false;
        _reflectionFrameReady = false;
        _reflectionComparisonElapsed = 0;
        _reflectionComparisonSession = null;
        _reflectionComparisonSceneId = null;
        _reflectionObservationPollElapsed = 0;
        _reflectionObservationDispatchSession = null;
        _reflectionObservationDispatching = false;
        _reflectionRemarkShownSession = null;
        _reflectionRemarkPendingSession = null;
        _reflectionObservationRayExclusions.Clear();
        _reflectionComparisonCue = null;
    }

    private static PhotoSceneReference? RaisedReflectionPhoto(FirstPersonController player)
    {
        var count = player.GetChildCount();
        for (var index = 0; index < count; index++)
            if (player.GetChild(index) is PhotoSceneReference { Visible: true } photo && !photo.IsQueuedForDeletion())
                return photo;
        return null;
    }

    private bool CanOfferReflectionComparison(out FirstPersonController player, out PhotoSceneReference? raised)
    {
        player = null!;
        raised = null;
        if (_reflectionComparisonActive || _reflectionObservationDispatching
            || _world is not { } world || !GodotObject.IsInstanceValid(world) || !world.IsVisibleInTree()
            || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.SessionIdentity is not { } session
            || bridge.CurrentW02WaterProjection() is not { ActiveSceneId: RiverSceneId } projection
            || !ReferenceEquals(projection.SessionIdentity, session)
            || bridge.PhotoWorldFactObserved(ReflectionFactId)
            || !bridge.IsInteractionAvailable(ReflectionInteractionId)
            || MainMenuUi.AnyUndismissed(GetTree()) || GetTree().Paused
            || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
            || GetTree().GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true }
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController current
            || current.ModalOpen || current.SessionTransitionActive || current.InIntro
            || current.VehicleControlled || current.IsClimbingLadder || !current.IsOnFloor()
            || _reflectionObservationStand is not { } stand || !GodotObject.IsInstanceValid(stand)
            || !IsInsideReflectionStand(stand, current.GlobalPosition)
            || GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator
                { HeldItem: not null } or CarryCoordinator { ActionInProgress: true }
            || current.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true } camera
            || (-camera.GlobalBasis.Z).Y > .3f
            || !RuntimeBridge.IsFacingPhotoBookEntry(current, ReflectionComparisonCenter()))
            return false;
        player = current;
        raised = RaisedReflectionPhoto(current);
        // The loose print on the box shares the album photo ID.
        return raised is null ? !_reflectionContextNeedsRelease
            : !ReferenceEquals(raised, _raisedDampPrint)
                && raised.IsRaisedFor(current, bridge, session, "P-WATER")
                && current.CanShowPhotoSceneReference(bridge, "P-WATER", allowJournalModal: false);
    }

    private void ProcessReflectionContextCue()
    {
        // Like the player interaction owner, require a neutral edge after a
        // modal, cancelled comparison or zone handoff; held GUI accept cannot leak.
        if (!Input.IsActionPressed("interact") && !Input.IsActionJustPressed("interact"))
            _reflectionContextNeedsRelease = false;
        if (_reflectionComparisonActive) return;
        if (!CanOfferReflectionComparison(out var player, out var raised))
        {
            _reflectionContextNeedsRelease = true;
            _reflectionComparisonCue = null;
            return;
        }
        if (raised is not null && _bridge?.SessionIdentity is { } session)
        {
            StartReflectionComparison(raised, session, fromAlbum: true);
            return;
        }
        var hint = InputBindingService.ActionHint("interact", player.CurrentInputDevice == "gamepad");
        // A world-space label at the water's edge hid the four subjects
        // as soon as the player looked down. Use the existing objective strip.
        _reflectionComparisonCue = $"{hint} Сверить отражение со снимком";
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        // GUI gets first refusal. In particular, accepting/closing an album or
        // dialogue with the same binding cannot start a world comparison.
        if (inputEvent is InputEventKey { Echo: true } || !inputEvent.IsActionPressed("interact")
            || _reflectionComparisonActive) return;
        BeginReflectionComparison();
        if (_reflectionComparisonActive) GetViewport().SetInputAsHandled();
    }

    private bool BeginReflectionComparison()
    {
        if (!CanOfferReflectionComparison(out var player, out var raised) || raised is not null
            || _bridge is not { } bridge || bridge.SessionIdentity is not { } session)
            return false;

        // The acquired print is a local reference, never another observation
        // flag. A legacy recorded result needs no replay or new saved state.
        PhotoSceneReference? print = null;
        if (JournalUi.PhotoBookFrontTexture("P-WATER") is { } front
            && player.TryShowPhotoSceneReference(bridge, session, "P-WATER", front))
            print = RaisedReflectionPhoto(player);
        StartReflectionComparison(print, session, fromAlbum: false);
        return false;
    }

    private void StartReflectionComparison(PhotoSceneReference? print, object session, bool fromAlbum)
    {
        _reflectionPhotoReference = print;
        _reflectionPhotoFromAlbum = fromAlbum;
        _reflectionComparisonActive = true;
        _reflectionContextNeedsRelease = true;
        _reflectionFrameReady = false;
        _reflectionComparisonSession = session;
        _reflectionComparisonSceneId = RiverSceneId;
        _reflectionComparisonElapsed = 0;
        _reflectionObservationGeneration++;
        _reflectionComparisonCue = "Три отражения и край настила слева";
        _reflectionTarget?.SetPresentationEnabled(false);
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (!_reflectionComparisonActive || _reflectionObservationDispatching
            || inputEvent is InputEventKey { Echo: true }
            || !(inputEvent.IsActionPressed("ui_cancel") || inputEvent.IsActionPressed("pause")))
            return;

        // Let the displayed print consume its lower binding before the pause menu.
        // The next physics tick notices the dismissed reference and resets the hold.
        if (inputEvent.IsActionPressed("pause") && _reflectionPhotoReference is { } print
            && GodotObject.IsInstanceValid(print) && print.Visible) return;
        CancelReflectionComparison(restoreTarget: true);
    }

    private void CancelReflectionComparison(bool restoreTarget, bool keepAlbumPhoto = false)
    {
        _reflectionContextNeedsRelease = true;
        LowerReflectionPhoto(keepAlbumPhoto);
        if (!_reflectionComparisonActive) return;
        _reflectionObservationGeneration++;
        _reflectionComparisonActive = false;
        _reflectionFrameReady = false;
        _reflectionComparisonElapsed = 0;
        _reflectionComparisonSession = null;
        _reflectionComparisonSceneId = null;
        _reflectionComparisonCue = null;

        if (!restoreTarget
            || _reflectionTarget is not { } target || !GodotObject.IsInstanceValid(target)
            || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.CurrentW02WaterProjection() is not { ActiveSceneId: RiverSceneId } projection
            || !ReferenceEquals(projection.SessionIdentity, bridge.SessionIdentity)
            || bridge.PhotoWorldFactObserved(ReflectionFactId))
            return;

        target.SetPresentationEnabled(bridge.IsInteractionAvailable(ReflectionInteractionId));
    }

    private void ProcessReflectionObservation(double delta)
    {
        if (!IsInsideTree()
            || _bridge is not { } bridge
            || !GodotObject.IsInstanceValid(bridge)
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("runtime_bridge"), bridge)
            || bridge.SessionIdentity is not { } session)
        {
            if (_reflectionComparisonActive) CancelReflectionComparison(restoreTarget: false);
            _reflectionRemarkPendingSession = null;
            return;
        }

        if (!ReferenceEquals(_reflectionObservationSessionIdentity, session))
            ResetReflectionObservation(session);

        var projection = bridge.CurrentW02WaterProjection();
        if (projection is null || projection.ActiveSceneId != RiverSceneId
            || !ReferenceEquals(projection.SessionIdentity, session))
        {
            if (_reflectionComparisonActive) CancelReflectionComparison(restoreTarget: false);
            if (!bridge.IsW01PresentationDeferred)
                _reflectionRemarkPendingSession = null;
            _reflectionObservationPollElapsed = 0;
            return;
        }

        if (bridge.PhotoWorldFactObserved(ReflectionFactId))
        {
            if (_reflectionComparisonActive && !_reflectionObservationDispatching)
                CancelReflectionComparison(restoreTarget: false);
            if (!ReferenceEquals(_reflectionRemarkPendingSession, session))
            {
                _reflectionObservationPollElapsed = 0;
                return;
            }

            _reflectionObservationPollElapsed += Math.Max(0, delta);
            if (_reflectionObservationPollElapsed >= ReflectionObservationPollSeconds)
            {
                _reflectionObservationPollElapsed = 0;
                _ = ShowRecordedReflectionRemark(bridge, session);
            }
            return;
        }

        _reflectionRemarkPendingSession = null;
        if (!_reflectionComparisonActive || _reflectionObservationDispatching) return;

        if (!ReferenceEquals(_reflectionComparisonSession, session)
            || _reflectionComparisonSceneId != projection.ActiveSceneId
            || !bridge.IsInteractionAvailable(ReflectionInteractionId)
            || MainMenuUi.AnyUndismissed(GetTree())
            || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.ModalOpen || player.SessionTransitionActive || player.VehicleControlled
            || player.IsClimbingLadder || !player.IsOnFloor()
            || GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator
                { HeldItem: not null } or CarryCoordinator { ActionInProgress: true }
            || _reflectionPhotoReference is { } reference
                && (!GodotObject.IsInstanceValid(reference) || !reference.IsRaisedFor(player, bridge, session, "P-WATER"))
            || _reflectionObservationStand is not { } stand
            || !GodotObject.IsInstanceValid(stand)
            || !IsInsideReflectionStand(stand, player.GlobalPosition))
        {
            // Walking off the stand resets the hold, not the player's album view.
            CancelReflectionComparison(restoreTarget: true, keepAlbumPhoto: true);
            return;
        }

        var camera = player.GetNodeOrNull<Camera3D>("Head/Camera3D");
        if (camera is null || !GodotObject.IsInstanceValid(camera) || !camera.Current)
        {
            CancelReflectionComparison(restoreTarget: true, keepAlbumPhoto: true);
            return;
        }

        if (!_reflectionObservationRayExclusions.Contains(player.GetRid()))
        {
            _reflectionObservationRayExclusions.Clear();
            _reflectionObservationRayExclusions.Add(player.GetRid());
        }

        var eye = camera.GlobalPosition;
        var ready = ReflectionCompositionAligned(camera, eye, GetWorld3D().DirectSpaceState, out var feedback);
        _reflectionComparisonCue = feedback;
        if (!ready)
        {
            _reflectionFrameReady = false;
            _reflectionComparisonElapsed = 0;
            return;
        }

        _reflectionFrameReady = true;
        _reflectionComparisonElapsed += Math.Clamp(delta, 0d, 0.1d);
        if (_reflectionComparisonElapsed < ReflectionComparisonHoldSeconds) return;

        _reflectionComparisonElapsed = 0;
        _reflectionObservationDispatching = true;
        _reflectionObservationDispatchSession = session;
        _reflectionComparisonCue = "Под водой продолжается настил";
        DispatchReflectionObservationAsync(bridge, session, _reflectionObservationGeneration);
    }

    private bool ReflectionCompositionAligned(
        Camera3D camera,
        Vector3 eye,
        PhysicsDirectSpaceState3D space,
        out string feedback)
    {
        feedback = "Посмотрите вниз на воду";
        if (_reflectionObservationPoints.Length != 4) return false;

        var viewport = camera.GetViewport().GetVisibleRect().Size;
        var aspect = viewport.X / Math.Max(viewport.Y, 1f);
        var tangent = Mathf.Tan(Mathf.DegToRad(camera.Fov) * 0.5f);
        var halfWidth = camera.KeepAspect == Camera3D.KeepAspectEnum.Width ? tangent : tangent * aspect;
        var halfHeight = camera.KeepAspect == Camera3D.KeepAspectEnum.Width ? tangent / aspect : tangent;
        for (var index = 0; index < _reflectionObservationPoints.Length; index++)
        {
            var point = _reflectionObservationPoints[index];
            // The fourth sample is the submerged walkway, not the board across the posts.
            var missingEdge = index == 3;
            var local = camera.ToLocal(point);
            if (local.Z >= -0.05f)
            {
                feedback = missingEdge ? "Найдите край настила слева" : "Повернитесь к трём опорам";
                return false;
            }

            var normalizedX = local.X / -local.Z / Math.Max(halfWidth, 0.001f);
            var normalizedY = local.Y / -local.Z / Math.Max(halfHeight, 0.001f);
            if (Math.Abs(normalizedX) > 1f || Math.Abs(normalizedY) > 1f)
            {
                feedback = missingEdge
                    ? "Чуть левее, к краю настила"
                    : "Найдите все три отражения";
                return false;
            }

            if (_reflectionPhotoReference is { } print && print.CoversWorldPoint(camera, point))
            {
                feedback = "Чуть правее, чтобы снимок не закрывал отражения";
                return false;
            }

            using var ray = PhysicsRayQueryParameters3D.Create(eye, point, 3u, _reflectionObservationRayExclusions);
            using var hit = space.IntersectRay(ray);
            if (hit.Count != 0)
            {
                feedback = "Отойдите в сторону от камыша";
                return false;
            }

        }

        feedback = "Удержите ракурс";
        return true;
    }

    private async void DispatchReflectionObservationAsync(
        RuntimeBridge bridge,
        object session,
        int generation)
    {
        var committed = false;
        try
        {
            committed = await bridge.DispatchInteractionAsync(ReflectionInteractionId);
        }
        catch (Exception exception)
        {
            GD.PushError($"W02 water-reflection comparison failed before commit: {exception.Message}");
        }

        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()
            || generation != _reflectionObservationGeneration) return;
        LowerReflectionPhoto();
        if (ReferenceEquals(_reflectionObservationDispatchSession, session))
        {
            _reflectionObservationDispatchSession = null;
            _reflectionObservationDispatching = false;
        }

        if (!GodotObject.IsInstanceValid(bridge) || !ReferenceEquals(bridge.SessionIdentity, session)
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("runtime_bridge"), bridge))
        {
            ApplyProjection();
            return;
        }

        var projection = bridge.CurrentW02WaterProjection();
        if (committed && bridge.IsW01PresentationDeferred && bridge.ActiveSceneId == RiverSceneId)
        {
            // A failed pre-projection load can return to this same kernel.
            // Keep only this newly earned payoff; normal save restoration never seeds it.
            _reflectionRemarkPendingSession = session;
            _reflectionComparisonActive = false;
            _reflectionFrameReady = false;
            _reflectionComparisonSession = null;
            _reflectionComparisonSceneId = null;
            _reflectionComparisonCue = null;
            return;
        }
        if (committed && projection is { ActiveSceneId: RiverSceneId } current
            && ReferenceEquals(current.SessionIdentity, session)
            && bridge.PhotoWorldFactObserved(ReflectionFactId))
        {
            _reflectionComparisonActive = false;
            _reflectionFrameReady = false;
            _reflectionComparisonSession = null;
            _reflectionComparisonSceneId = null;
            _reflectionComparisonCue = null;
            ApplyReflectionDiscoveryProjection(discovered: true);
            _reflectionRemarkPendingSession = session;
            await ShowRecordedReflectionRemark(bridge, session, deferIfModal: true);
            return;
        }

        _reflectionComparisonActive = false;
        _reflectionFrameReady = false;
        _reflectionComparisonSession = null;
        _reflectionComparisonSceneId = null;
        _reflectionComparisonCue = null;
        if (projection is { ActiveSceneId: RiverSceneId } stillCurrent
            && ReferenceEquals(stillCurrent.SessionIdentity, session)
            && !bridge.PhotoWorldFactObserved(ReflectionFactId))
        {
            _reflectionTarget?.SetPresentationEnabled(bridge.IsInteractionAvailable(ReflectionInteractionId));
            if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player
                && !player.ModalOpen)
                player.ShowRemark("Айдар", "Отражения разошлись. Попробую снова с сухой площадки.");
            return;
        }

        ApplyProjection();
    }

    private Task<bool> ShowRecordedReflectionRemark(
        RuntimeBridge bridge,
        object? session,
        bool deferIfModal = false)
    {
        if (!IsInsideTree() || !GodotObject.IsInstanceValid(bridge)
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("runtime_bridge"), bridge)
            || session is null || !ReferenceEquals(session, bridge.SessionIdentity)
            || bridge.CurrentW02WaterProjection() is not { ActiveSceneId: RiverSceneId } projection
            || !ReferenceEquals(projection.SessionIdentity, session)
            || !bridge.PhotoWorldFactObserved(ReflectionFactId))
            return Task.FromResult(true);

        if (ReferenceEquals(_reflectionRemarkShownSession, session))
        {
            _reflectionRemarkPendingSession = null;
            return Task.FromResult(true);
        }

        var sketchRecorded = bridge.PhotoWorldKnowledgeEntries().Any(entry =>
            entry.SourceId == ReflectionInteractionId
            && entry.Images?.Any(image => image.AssetId == ReflectionSketchAssetId) == true);
        if (!sketchRecorded)
        {
            _reflectionRemarkPendingSession = null;
            return Task.FromResult(true);
        }

        var player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        var modalOpen = MainMenuUi.AnyUndismissed(GetTree())
            || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
            || player?.ModalOpen == true;
        if (player is null || !GodotObject.IsInstanceValid(player) || player.IsQueuedForDeletion() || modalOpen)
        {
            if (deferIfModal || ReferenceEquals(_reflectionRemarkPendingSession, session))
                _reflectionRemarkPendingSession = session;
            return Task.FromResult(true);
        }

        _reflectionRemarkPendingSession = null;
        _reflectionRemarkShownSession = session;
        player.ShowRemark("Айдар", "А под водой ещё доски… До самого камыша.");
        return Task.FromResult(true);
    }
}
