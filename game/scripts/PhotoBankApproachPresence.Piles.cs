using System;
using System.Linq;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class PhotoBankApproachPresence
{
    private object? _pilesObservationSession;
    private int _pilesObservationGeneration;
    private int _pilesSeen;
    private double _lookSeconds;
    private bool _pilesHadPlan;
    private bool _pilesCommitting;
    private MeshInstance3D? _brokenDeck;
    private MeshInstance3D? _nearPile;
    private CollisionObject3D? _nearPileBody;
    private readonly MeshInstance3D?[] _deckVisuals = new MeshInstance3D?[4];
    private readonly CollisionObject3D?[] _deckBodies = new CollisionObject3D?[4];
    private readonly global::Godot.Collections.Array<Rid> _pilesRayExclusions = new();

    internal Vector3 PilesLookout(Node3D stance) =>
        stance.GlobalPosition + _bankApproach!.GlobalBasis.X * 1.6f;

    internal bool TryGetPilesObservationObjective(object? identity, FirstPersonController player, string interactionId,
        out Vector3 point, out string label, out bool inspectionTarget)
    {
        point = default;
        label = string.Empty;
        inspectionTarget = false;
        if (_bridge is not { } bridge || identity is null || !ReferenceEquals(identity, bridge.SessionIdentity)
            || _bankEntryWitness is not { } stance || _oldPilesWitness is null)
            return false;
        if (interactionId == EnterBankInteractionId)
        {
            if (_enterBankTarget is not { PresentationEnabled: true, PresentationGate: not null }
                || !AtPilesStance(player)) return false;
        }
        else if (!PilesContextCurrent()) return false;
        if (!AtPilesStance(player))
        {
            point = stance.GlobalPosition;
            label = "Старые мостки";
            return true;
        }
        inspectionTarget = true;
        if (player.HasPhotoBookGrip)
        {
            point = _oldPilesWitness.GlobalPosition;
            label = "Уберите книгу";
            return true;
        }
        if (interactionId == VerifyBankInteractionId)
        {
            var target = _verifyBankTarget;
            if (target is null) return false;
            if (player.GetNodeOrNull<Camera3D>("Head/Camera3D") is { } camera
                && player.GetNodeOrNull<RayCast3D>("Head/Camera3D/InteractionRay") is { } ray
                && camera.GlobalPosition.DistanceTo(target.GlobalPosition) > ray.TargetPosition.Length() + .45f)
            {
                // One metre toward the pile still leaves the entire capsule on this bank.
                point = stance.GlobalPosition + _bankApproach!.GlobalBasis.X;
                label = "Берег перед сваями";
                inspectionTarget = false;
                return true;
            }
            point = target.GlobalPosition;
            label = "Сверьте сваи со схемой "
                + InputBindingService.ActionHint("interact", player.CurrentInputDevice == "gamepad");
            return true;
        }
        // From the entry the timber is visible between the rails, but the
        // sightline still crosses their guard. At the rail it clears the top.
        var lookout = PilesLookout(stance);
        if (new Vector2(player.GlobalPosition.X - lookout.X, player.GlobalPosition.Z - lookout.Z).LengthSquared() > .52f * .52f)
        {
            point = lookout;
            label = "К перилам";
            inspectionTarget = false;
            return true;
        }
        return TryCurrentPilesWitness(out point, out label);
    }

    private bool PilesContextCurrent()
    {
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || !bridge.IsPhotoWorldsCampaign || bridge.CurrentZoneId != "village_day"
            || bridge.SessionIdentity is not { } session) return false;
        var route = bridge.CurrentFullGamePhotoWorldRouteProjection();
        return route is { ActiveSceneId: BankSceneId } && ReferenceEquals(route.SessionIdentity, session)
            && bridge.ActiveSceneId == BankSceneId;
    }

    internal bool AtPilesStance(FirstPersonController player)
    {
        if (_bankApproach is not { } bank || _bankEntryWitness is not { } stance) return false;
        var at = bank.ToLocal(player.GlobalPosition);
        var entry = bank.ToLocal(stance.GlobalPosition);
        var fromChannel = AgentBAct1HeightField.RavineCentre(at.Z) - at.X;
        var entryFromChannel = AgentBAct1HeightField.RavineCentre(entry.Z) - entry.X;
        return Mathf.Abs(at.Z - entry.Z) <= 2.5f
            && fromChannel >= AgentBAct1HeightField.RavineHalfWidth + player.BodyRadius + .45f
            && fromChannel <= entryFromChannel + 2f;
    }

    private void ProjectPilesEntry(InteractionTarget enter, FirstPersonController player, bool inspectTimber)
    {
        var stance = _bankEntryWitness!;
        var shape = enter.GetChild<CollisionShape3D>(0);
        if (!inspectTimber)
        {
            if (enter.PresentationGate is null) return;
            enter.PresentationGate = null;
            enter.GlobalPosition = stance.GlobalPosition + Vector3.Up * .82f;
            shape.Position = Vector3.Zero;
            shape.Disabled = false;
            return;
        }

        // Keep navigation on dry ground. Only the ray contact follows the
        // visible wood, which can be well beyond the player's 2.7 m reach.
        if (enter.PresentationGate is null)
        {
            enter.GlobalPosition = PilesLookout(stance);
            enter.PresentationGate = () => GetTree().GetFirstNodeInGroup("player_controller")
                is FirstPersonController current && PilesEntrySight(current) is not null;
        }
        var contact = PilesEntrySight(player);
        if (contact is { } point) shape.GlobalPosition = point;
        if (shape.Disabled != !contact.HasValue) shape.Disabled = !contact.HasValue;
    }

    private Vector3? PilesEntrySight(FirstPersonController player)
    {
        if (player.ModalOpen || player.VehicleControlled || player.IsClimbingLadder || player.HasPhotoBookGrip
            || !player.IsOnFloor() || !AtPilesStance(player) || GetTree().Paused || LeafModalOpen()
            || _bridge is not { ActiveSceneId: HomeSceneId, IsPhotoWorldPresentationDeferred: false }
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true } camera
            || camera.GetViewport().GetCamera3D() != camera || !TryCurrentPilesWitness(out _, out _)) return null;
        ExcludePilesViewer(player);
        var subject = VisibleTimber(camera, pile: true, 11f) ?? VisibleTimber(camera, pile: false, 11f);
        return subject is { } point
            ? camera.GlobalPosition + (point - camera.GlobalPosition).LimitLength(1.6f)
            : null;
    }

    private void BeginPilesObservation()
    {
        if (_pilesCommitting || _pilesObservationSession is not null || _bridge is not { } bridge
            || !PilesContextCurrent() || LeafModalOpen() || bridge.IsPhotoWorldPresentationDeferred
            || !IsInteractionReady(bridge, WinterPilesInteractionId)
            || bridge.PhotoWorldFactObserved(WinterPilesFactId)
            || bridge.SessionIdentity is not { } session
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.ModalOpen || player.VehicleControlled || player.HasPhotoBookGrip
            || !player.IsOnFloor() || player.IsClimbingLadder || !AtPilesStance(player)
            || !TryCurrentPilesWitness(out _, out _)) return;
        _pilesObservationSession = session;
        _pilesSeen = 0;
        _pilesHadPlan = bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "S-BANK");
        _pilesObservationGeneration++;
    }

    private bool TryCurrentPilesWitness(out Vector3 point, out string label)
    {
        point = default;
        label = string.Empty;
        if (_bankApproach is not { } bank || _oldPilesWitness is null) return false;
        _nearPile ??= bank.GetNodeOrNull<MeshInstance3D>("OldApproachPile1");
        _nearPileBody ??= bank.GetNodeOrNull<CollisionObject3D>("OldApproachPile1Body");
        for (var index = 0; index < _deckVisuals.Length; index++)
        {
            _deckVisuals[index] ??= bank.GetNodeOrNull<MeshInstance3D>("OldApproachBrokenBoard" + (index + 1));
            _deckBodies[index] ??= bank.GetNodeOrNull<CollisionObject3D>("OldApproachBrokenBoard" + (index + 1) + "Body");
        }
        _brokenDeck = _deckVisuals[3];
        if (_nearPile?.Mesh is null || _nearPileBody is null || _brokenDeck?.Mesh is not { } mesh || _deckBodies[3] is null) return false;
        if ((_pilesSeen & 1) == 0)
        {
            point = _oldPilesWitness.GlobalPosition;
            label = "Ближняя свая";
            return true;
        }
        var bounds = mesh.GetAabb();
        var center = bounds.GetCenter();
        // Use the upper end of the actual tilted board, above the ice, not a floating hint.
        var a = _brokenDeck.ToGlobal(new Vector3(center.X, bounds.End.Y, bounds.Position.Z + bounds.Size.Z * .1f));
        var b = _brokenDeck.ToGlobal(new Vector3(center.X, bounds.End.Y, bounds.End.Z - bounds.Size.Z * .1f));
        point = a.Y > b.Y ? a : b;
        label = "Обломки настила";
        return true;
    }

    private void ProcessPilesObservation(double delta)
    {
        if (_pilesObservationSession is null && _winterPilesTarget is { PresentationEnabled: true })
            BeginPilesObservation();
        if (_pilesObservationSession is null) return;
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || !ReferenceEquals(_pilesObservationSession, bridge.SessionIdentity)
            || !PilesContextCurrent() || bridge.IsPhotoWorldPresentationDeferred)
        { ResetPilesObservation(); return; }
        if (LeafModalOpen()
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.ModalOpen || player.VehicleControlled || player.IsClimbingLadder || player.HasPhotoBookGrip)
        { ResetPilesObservation(); return; }
        if (_pilesCommitting) return;
        if (bridge.PhotoWorldFactObserved(WinterPilesFactId)) { ResetPilesObservation(); return; }
        if (!player.IsOnFloor() || !AtPilesStance(player)
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true } camera
            || camera.GetViewport().GetCamera3D() != camera)
        { ResetPilesObservation(); return; }
        ExcludePilesViewer(player);
        if (VisibleTimber(camera, _pilesSeen == 0, 18f) is null) { _lookSeconds = 0; return; }
        // A sweep past the river is not a look at the pile and broken boards.
        _lookSeconds += Math.Min(delta, .075);
        if (_lookSeconds < .25) return;
        _lookSeconds = 0;
        if (_pilesSeen == 0) { _pilesSeen = 1; return; }
        _pilesSeen = 3;
        _pilesCommitting = true;
        CommitPilesObservationAsync(bridge, _pilesObservationSession, _pilesObservationGeneration);
    }

    private void ExcludePilesViewer(FirstPersonController player)
    {
        if (_pilesRayExclusions.Contains(player.GetRid())) return;
        _pilesRayExclusions.Clear();
        _pilesRayExclusions.Add(player.GetRid());
    }

    private Vector3? VisibleTimber(Camera3D camera, bool pile, float halfAngle)
    {
        var minDot = Mathf.Cos(Mathf.DegToRad(halfAngle));
        Vector3? VisiblePoint(Vector3 point)
        {
            var direction = point - camera.GlobalPosition;
            // A broad viewing area, not a reticle lock on one thin board's centre.
            if (!camera.IsPositionInFrustum(point) || direction.LengthSquared() > 12f * 12f
                || direction.Normalized().Dot(-camera.GlobalBasis.Z) < minDot) return null;
            using var ray = PhysicsRayQueryParameters3D.Create(camera.GlobalPosition, point, 3u, _pilesRayExclusions);
            using var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
            if (hit.Count == 0) return point;
            var body = hit["collider"].AsGodotObject();
            if (pile) return ReferenceEquals(body, _nearPileBody) ? point : null;
            // A nearer broken board is the same visible subject, not an obstruction.
            foreach (var deckBody in _deckBodies)
                if (ReferenceEquals(body, deckBody)) return point;
            return null;
        }
        if (pile)
        {
            if (_nearPile is null || !_nearPile.IsVisibleInTree()) return null;
            var bounds = _nearPile.Mesh!.GetAabb();
            var center = bounds.GetCenter();
            return VisiblePoint(_oldPilesWitness!.GlobalPosition)
                ?? VisiblePoint(_nearPile.ToGlobal(center + new Vector3(bounds.Size.X * .2f, bounds.Size.Y * .25f, 0)))
                ?? VisiblePoint(_nearPile.ToGlobal(center + new Vector3(-bounds.Size.X * .2f, bounds.Size.Y * .25f, 0)));
        }
        foreach (var visual in _deckVisuals)
        {
            if (visual?.Mesh is not { } mesh || !visual.IsVisibleInTree()) continue;
            var bounds = mesh.GetAabb();
            for (var sample = 0; sample < 3; sample++)
                if (VisiblePoint(visual.ToGlobal(new Vector3(bounds.GetCenter().X, bounds.End.Y,
                    bounds.Position.Z + bounds.Size.Z * (.1f + .4f * sample)))) is { } point) return point;
        }
        return null;
    }

    private async void CommitPilesObservationAsync(RuntimeBridge bridge, object session, int generation)
    {
        bool Current() => GodotObject.IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion()
            && generation == _pilesObservationGeneration && _pilesSeen == 3
            && GodotObject.IsInstanceValid(bridge) && ReferenceEquals(session, bridge.SessionIdentity)
            && PilesContextCurrent() && !LeafModalOpen() && !bridge.IsPhotoWorldPresentationDeferred;
        try
        {
            if (!await bridge.DispatchInteractionAsync(WinterPilesInteractionId) || !Current()
                || !bridge.PhotoWorldFactObserved(WinterPilesFactId)
                || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
                || player.ModalOpen || player.VehicleControlled || player.IsClimbingLadder
                || !player.IsOnFloor() || !AtPilesStance(player)) return;
            if (_brokenDeck is { } deck && IsInstanceValid(deck) && deck.IsInsideTree())
                UiFoley.PlayWorld(this, deck.GlobalPosition, "winter_piles", -6f, 10f, 4f);
            if (!_pilesHadPlan)
            {
                player.ShowRemark("Айдар", bridge.PhotoWorldFactObserved("bank_copy_found")
                    ? "Четыре доски у первой сваи. Надо было взять ту схему со стола."
                    : "А вот и настил. Может, в сельсовете осталась старая схема?");
                return;
            }

            // Only this uninterrupted look can continue into comparison. A restored
            // observation or a plan collected later still uses the manual pile target.
            if (JournalUi.HasConfirmedBankEvidence(bridge) || !IsInteractionReady(bridge, VerifyBankInteractionId)
                || !bridge.CanInspectReceivedPhotoBook || GetTree().GetFirstNodeInGroup("journal_ui") is not JournalUi
                || JournalUi.PhotoBookFrontTexture("S-BANK") is null) return;
            if (await bridge.DispatchInteractionAsync(VerifyBankInteractionId) && Current())
                OpenBankEvidenceResult();
        }
        catch (Exception error) { GD.PushWarning("Winter bank observation failed: " + error.Message); }
        finally
        {
            if (generation == _pilesObservationGeneration) ResetPilesObservation();
        }
    }

    private void ResetPilesObservation()
    {
        if (_pilesObservationSession is null && !_pilesCommitting) return;
        _pilesObservationGeneration++;
        _pilesObservationSession = null;
        _lookSeconds = 0;
        _pilesSeen = 0;
        _pilesHadPlan = false;
        _pilesCommitting = false;
        _pilesRayExclusions.Clear();
    }

    private void OnPilesPlayTimeBoundary(string boundary)
    {
        if (boundary != "load-start") return;
        CloseLeafReply();
        ResetPilesObservation();
    }
}
