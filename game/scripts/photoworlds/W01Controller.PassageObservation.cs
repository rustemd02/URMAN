using System;
using System.Threading.Tasks;
using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

public partial class W01Controller
{
    private const string ForestBeyondFrameInteractionId = "urman.fullgame:interaction/pw-forest-photographer";
    private const string ForestBeyondFrameFactId = "forest_beyond_frame_seen";
    private const float RootPassageCueLookAhead = 1.5f;
    private Vector3 _rootPassageWalkEntry;
    private Vector3 _rootPassageWalkExit;

    private bool _rootPassageObservationDispatching;
    private long _rootPassageObservationGeneration;
    private float _rootPassageObservedExitSide;
    private (Vector3 Point, CollisionShape3D Contact)[] _rootPassageObservationSubjects = [];
    private int _rootPassageSeenSubjects;
    private PlayerTransform? _rootPassageRestoredPose;
    private bool _rootPassageObservationFailed;
    private Vector3 _rootPassageObservationFailedPosition;
    private Vector3 _rootPassageObservationFailedForward;
    private InteractionTarget? _forestPhotoComparisonTarget;
    private object? _forestComparisonCueSession;
    private int _forestComparisonMissingLandmarkIndex = -1;
    private bool _forestComparisonCueValid;
    private InteractionTarget? _forestFieldPrintTarget;
    private bool _forestFieldPrintDispatching;
    private bool _shuraleQuestionPending;
    internal const string ForestFieldPrintPrompt = "Сфотографировать Шурале";
    private const string ForestFramingHint = "Отойдите на шаг, чтобы Шурале попал в кадр";

    private void BuildForestFieldPrintTarget()
    {
        if (_forestFieldPrintTarget is { } existing && GodotObject.IsInstanceValid(existing)) return;
        if (_bagSnagContact is not { } snag || !GodotObject.IsInstanceValid(snag)) return;

        var target = new InteractionTarget
        {
            Name = "ForestFieldPrintTarget",
            InteractionId = BagInteractionId,
            Prompt = ForestFieldPrintPrompt,
            CollisionLayer = 4u,
            CollisionMask = 0u
        };
        target.ConfigureRayOnly();
        target.PresentationRepeatAvailable = IsForestFieldPrintActionPending;
        target.PresentationRepeat = () => BeginForestFieldPrintCapture(target);
        target.PresentationBeforeDispatch = () => BeginForestFieldPrintCapture(target);
        target.PresentationGate = () => CanCaptureForestFieldPrint(target);
        target.SetMeta("observationBlockedHint", ForestFramingHint);
        target.AddChild(new CollisionShape3D
        {
            Name = "ForestFieldPrintRayShape",
            Shape = new SphereShape3D { Radius = 0.32f }
        });
        AddChild(target);
        target.GlobalPosition = snag.GlobalPosition;
        target.SetPresentationEnabled(false);
        _forestFieldPrintTarget = target;
    }

    private void RefreshForestFieldPrintTarget()
    {
        if (_forestFieldPrintTarget is not { } target || !GodotObject.IsInstanceValid(target)) return;
        var enabled = IsForestFieldPrintActionPending();
        if (_shuraleTarget is { } subject && GodotObject.IsInstanceValid(subject)
            && _bridge is { } bridge && GodotObject.IsInstanceValid(bridge))
        {
            // Esc or Continue can land between unhooking the strap and D07.
            // Keep the question on his face and the optional shot at the root.
            _shuraleQuestionPending = bridge.PhotoWorldFactObserved(BagEncounterFactId)
                && !bridge.AskedShuraleAboutPhotographer;
            subject.Prompt = _shuraleQuestionPending ? "Спросить о снимке"
                : enabled ? ForestFieldPrintPrompt
                : bridge.AskedShuraleAboutPhotographer ? "Спросить ещё раз" : ShuralePrompt;
            if (enabled && !_shuraleQuestionPending) subject.SetMeta("observationBlockedHint", ForestFramingHint);
            else if (subject.HasMeta("observationBlockedHint")) subject.RemoveMeta("observationBlockedHint");
        }
        if (target.PresentationEnabled != enabled) target.SetPresentationEnabled(enabled);
    }

    private bool IsForestFieldPrintActionPending()
    {
        var bridge = _bridge;
        return !_forestFieldPrintDispatching
            && bridge is { } current && IsValidCurrentBridge(current)
            && current.CurrentW01BranchProjection() is { ActiveSceneId: ForestSceneId } projection
            && ReferenceEquals(projection.SessionIdentity, current.SessionIdentity)
            && current.PhotoWorldFactObserved(BagEncounterFactId)
            && !current.HasForestFieldPrint;
    }

    private bool CanCaptureForestFieldPrint(InteractionTarget target)
    {
        // The actual ray hit owns reach. A player facing Shurale can step back
        // to frame him even when the old strap snag is farther away.
        if (!IsForestFieldPrintActionPending()
            || _bagActionPhase != BagActionPhase.Idle || _bagPendingDialogueSession is not null
            || GetShuraleDialogueUi() is { IsOpen: true }
            || _shuraleRoot is not { Visible: true } shurale || !GodotObject.IsInstanceValid(shurale)
            || !_shuraleEncounterResolved || !string.Equals(_shuraleCurrentAnimation, "work", StringComparison.Ordinal)
            || _shuraleContact is not { } shuraleContact || !GodotObject.IsInstanceValid(shuraleContact)
            || _bagRoot is not { Visible: true } bag || !GodotObject.IsInstanceValid(bag)
            || _f14OldRootSupportVisual is not { Visible: true } oldRoot || !oldRoot.IsVisibleInTree()
            || BagModalOpen()
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || !GodotObject.IsInstanceValid(player)
            || player.ModalOpen || player.SessionTransitionActive || player.VehicleControlled
            || player.IsClimbingLadder || !player.IsOnFloor()
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true } camera
            || !GodotObject.IsInstanceValid(camera) || camera != GetViewport().GetCamera3D()
            || player.GetNodeOrNull<RayCast3D>("Head/Camera3D/InteractionRay") is not { } interactionRay
            || !interactionRay.IsColliding() || !ReferenceEquals(interactionRay.GetCollider(), target))
            return false;

        // The only exposure in the album must contain more than a shoulder.
        if (!camera.IsPositionInFrustum(shurale.ToGlobal(new(0, 2.30f, 0)))
            || !camera.IsPositionInFrustum(shurale.ToGlobal(new(0, 1.33f, 0)))) return false;
        var shuraleShape = FirstCollisionShape(shuraleContact);
        if (shuraleShape is null || !GodotObject.IsInstanceValid(shuraleShape))
            return false;

        if (!_forestObservationRayExclusions.Contains(player.GetRid()))
        {
            _forestObservationRayExclusions.Clear();
            _forestObservationRayExclusions.Add(player.GetRid());
        }

        var eye = camera.GlobalPosition;
        var space = GetWorld3D().DirectSpaceState;
        var subject = ReferenceEquals(target, _shuraleTarget) ? target.GlobalPosition : shuraleContact.GlobalPosition;
        return ForestLandmarkFramedAndVisible(camera, eye, subject,
            shuraleShape, shuraleContact, space);
    }

    private static CollisionShape3D? FirstCollisionShape(StaticBody3D body)
    {
        for (var index = 0; index < body.GetChildCount(); index++)
            if (body.GetChild(index) is CollisionShape3D shape) return shape;
        return null;
    }

    private bool BeginForestFieldPrintCapture(InteractionTarget target)
    {
        if (_forestFieldPrintDispatching || !CanCaptureForestFieldPrint(target)
            || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.SessionIdentity is not { } session
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true } camera)
            return false;

        _forestFieldPrintDispatching = true;
        UiFoley.PlayWorld(this, camera.GlobalPosition - camera.GlobalBasis.Z * .2f, "camera_curtain", -13f, 6f, 2f);
        if (_forestFieldPrintTarget is { } snag && GodotObject.IsInstanceValid(snag))
            snag.SetPresentationEnabled(false);
        _ = CaptureForestFieldPrintAsync(bridge, session, player, camera);
        return false;
    }

    private async Task CaptureForestFieldPrintAsync(
        RuntimeBridge bridge, object session, FirstPersonController player, Camera3D camera)
    {
        var saved = false;
        try
        {
            saved = await bridge.KeepForestFieldPrintAsync(camera);
        }
        catch (Exception error)
        {
            GD.PushWarning($"Could not capture W01 reverse field print: {error.Message}");
        }
        finally
        {
            _forestFieldPrintDispatching = false;
            RefreshForestFieldPrintTarget();
        }

        if (!IsCurrentForestFieldPrintCapture(bridge, session, player)) return;
        if (bridge.HasForestFieldPrint)
        {
            var journal = InputBindingService.ActionHint("journal", player.CurrentInputDevice == "gamepad");
            player.NotifyTraversal(saved ? $"{journal} Сравнить с семейным снимком"
                : "Снимок в альбоме. Автосохранение не удалось.");
            ShowForestFieldPrint(bridge, session, player);
        }
        else
            player.NotifyTraversal("Снимок не сохранился. Попробуйте ещё раз.");
    }

    private void ShowForestFieldPrint(RuntimeBridge bridge, object session, FirstPersonController player)
    {
        bool InView() => IsCurrentForestFieldPrintCapture(bridge, session, player)
            && !player.ModalOpen && !GetTree().Paused && player.InteractionNoticeActive
            && bridge.CapturePlayTimeBlocks() == RuntimeBridge.PlayTimeBlock.None;
        if (!InView() || player.GetNodeOrNull<CanvasLayer>("Hud") is not { Visible: true } hud
            || bridge.ForestFieldPrintThumbnail() is not { } thumbnail) return;

        // The 1920-wide canvas scales the print to its native 160 × 90 at 720p.
        var paper = new ColorRect
        {
            Name = "ForestFieldPrint", Color = new Color("ecdfc3"),
            Modulate = _accessibility.ReducedMotion ? Colors.White : new Color(1f, 1f, 1f, 0f),
            AnchorLeft = 1f, AnchorRight = 1f, AnchorTop = .68f, AnchorBottom = .68f,
            OffsetLeft = -306, OffsetRight = -48, OffsetTop = -78, OffsetBottom = 87,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        hud.AddChild(paper);
        paper.AddChild(new TextureRect
        {
            Texture = thumbnail, Position = new Vector2(9, 9), Size = new Vector2(240, 135),
            MouseFilter = Control.MouseFilterEnum.Ignore
        });

        // Keep checking under pause so a dismissed print never returns over the book.
        var reveal = paper.CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
        reveal.TweenMethod(Callable.From<float>(t =>
        {
            if (t >= 1f || !InView()) { paper.QueueFree(); return; }
            if (!_accessibility.ReducedMotion)
                paper.Modulate = new Color(1f, 1f, 1f, Mathf.Min(1f, Mathf.Min(t * 15f, (1f - t) * 9f)));
        }), 0f, 1f, 1.8);
    }

    private bool IsCurrentForestFieldPrintCapture(RuntimeBridge bridge, object session,
        FirstPersonController player) =>
        GodotObject.IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion()
        && IsValidCurrentBridge(bridge) && ReferenceEquals(session, bridge.SessionIdentity)
        && bridge.ActiveSceneId == ForestSceneId
        && GodotObject.IsInstanceValid(player)
        && ReferenceEquals(GetTree().GetFirstNodeInGroup("player_controller"), player);

    private void ExitForestFieldPrintPresentation()
    {
        if (_forestFieldPrintTarget is { } target && GodotObject.IsInstanceValid(target))
        {
            target.PresentationRepeatAvailable = null;
            target.PresentationRepeat = null;
            target.PresentationGate = null;
            target.PresentationBeforeDispatch = null;
        }
        _forestFieldPrintTarget = null;
        _forestFieldPrintDispatching = false;
    }

    internal ForestPassageObservationSnapshot? CaptureForestPassageObservation(object session, string visitId)
    {
        if (!_rootPassageEnabled || _rootPassageObservedExitSide == 0f
            || !ReferenceEquals(_rootPassageSessionIdentity, session)
            || _bridge is not { } bridge || !IsValidCurrentBridge(bridge)
            || bridge.PhotoWorldFactObserved(ForestBeyondFrameFactId)) return null;

        var seen = _rootPassageSeenSubjects;
        // If all three views are in flight, require a fresh look at one
        // subject after Continue. Loading alone must never commit the fact.
        if (seen == 0b111) seen &= 0b011;
        return new ForestPassageObservationSnapshot(visitId, (int)_rootPassageObservedExitSide, seen);
    }

    internal void RestoreForestPassageObservation(object session, ForestPassageObservationSnapshot observation,
        FirstPersonController player)
    {
        if (!ForestEpisodeReady || _bridge is not { } bridge || !IsValidCurrentBridge(bridge)
            || bridge.CurrentW01BranchProjection() is not { ActiveSceneId: ForestSceneId } projection
            || !ReferenceEquals(projection.SessionIdentity, session)
            || !bridge.PhotoWorldFactObserved(ForestCameraBackFactId)
            || bridge.PhotoWorldFactObserved(ForestBeyondFrameFactId)) return;

        ApplyRootPassageProjection(projection);
        _rootPassageObservedExitSide = observation.ExitSide;
        _rootPassageSeenSubjects = observation.SeenSubjects;
        _rootPassageRestoredPose = player.CapturePortableTransform();
    }

    /// <summary>Projects the F11 observation route from the live W01 presentation without recording progress.</summary>
    internal bool TryGetForestCameraBackObjectiveTarget(
        object? identity,
        Vector3 playerPosition,
        out Vector3 point,
        out string label,
        out bool inspectionPoint)
    {
        point = default;
        label = string.Empty;
        inspectionPoint = false;
        if (identity is null
            || _bridge is not { } bridge || !IsValidCurrentBridge(bridge)
            || !ReferenceEquals(bridge.PhotoWorldPresentationIdentity, identity)
            || bridge.CurrentW01BranchProjection() is not { ActiveSceneId: ForestSceneId } projection
            || !ReferenceEquals(projection.SessionIdentity, identity)
            || !ReferenceEquals(bridge.SessionIdentity, identity)
            || GetNodeOrNull<Marker3D>("Anchors/F11") is not { } frame
            || !GodotObject.IsInstanceValid(frame))
            return false;

        // Save/Continue may clear traversal-side state; choose the nearer authored endpoint for this cue only.
        if (_rootLinkFrameF12 is { } entryFrame && GodotObject.IsInstanceValid(entryFrame)
            && _rootLinkFrameF13 is { } returnFrame && GodotObject.IsInstanceValid(returnFrame))
        {
            var position = new Vector2(playerPosition.X, playerPosition.Z);
            var entry = new Vector2(entryFrame.GlobalPosition.X, entryFrame.GlobalPosition.Z);
            var exit = new Vector2(returnFrame.GlobalPosition.X, returnFrame.GlobalPosition.Z);
            if (position.DistanceSquaredTo(exit) < position.DistanceSquaredTo(entry))
            {
                point = RootPassageApproachCue(returnFrame, 1, playerPosition, out label);
                return true;
            }
        }

        // Preserve the observation owner's existing ±1.5 m square around F11.
        // Outside it, keep the route cue at F11; inside it, point at a real
        // tableau landmark or the next unframed landmark while comparing.
        point = frame.GlobalPosition;
        label = "Поляна за берёзой";
        var offset = playerPosition - frame.GlobalPosition;
        if (Math.Abs(offset.X) > 1.5f || Math.Abs(offset.Z) > 1.5f)
            return true;

        if (_photoTableauVisual is not { Visible: true } tableau
            || !GodotObject.IsInstanceValid(tableau) || !tableau.IsVisibleInTree()
            || _forestSplitBirchContact is not { } splitBirch || !GodotObject.IsInstanceValid(splitBirch)
            || _forestCrossbarContact is not { } crossbar || !GodotObject.IsInstanceValid(crossbar)
            || _forestRootArchContact is not { } rootArch || !GodotObject.IsInstanceValid(rootArch))
            return true;

        var player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        if (player is not null
            && _bridge is { } currentBridge && currentBridge.SessionIdentity is { } session
            && ForestPhotoReferenceRaised(player, currentBridge, session)
            && player.GetNodeOrNull<Camera3D>("Head/Camera3D") is { } camera
            && GodotObject.IsInstanceValid(camera) && camera.Current)
        {
            if (!_forestComparisonCueValid || !ReferenceEquals(_forestComparisonCueSession, session))
            {
                point = _forestCrossbarObservationPoint;
                label = "Сверьте три ориентира вместе";
                inspectionPoint = true;
                return true;
            }

            switch (_forestComparisonMissingLandmarkIndex)
            {
                case 1:
                    point = _forestSplitBirchObservationPoint;
                    label = ForestLandmarkCue(camera, point, "Берёза");
                    break;
                case 2:
                    point = _forestCrossbarObservationPoint;
                    label = ForestLandmarkCue(camera, point, "Перекладина");
                    break;
                case 3:
                    point = _forestRootArchObservationPoint;
                    label = ForestLandmarkCue(camera, point, "Дуга корня");
                    break;
                case 4:
                    point = _forestCrossbarObservationPoint;
                    label = "Сместитесь и повторите сравнение";
                    break;
                default:
                    point = _forestCrossbarObservationPoint;
                    label = "Сверьте три ориентира вместе";
                    break;
            }
            inspectionPoint = true;
            return true;
        }

        point = _forestCrossbarObservationPoint;
        label = player?.FocusedInteractionId == ForestCameraBackInteractionId
            ? "Сверьте лес со снимком" : "Повернитесь к берёзе";
        inspectionPoint = true;
        return true;
    }

    private string ForestLandmarkCue(Camera3D camera, Vector3 point, string landmark)
    {
        var local = camera.ToLocal(point);
        if (local.Z >= -0.05f) return $"{landmark} позади";
        var viewport = camera.GetViewport().GetVisibleRect().Size;
        var aspect = viewport.X / Math.Max(viewport.Y, 1f);
        var tangent = Mathf.Tan(Mathf.DegToRad(camera.Fov) * 0.5f);
        var halfWidth = camera.KeepAspect == Camera3D.KeepAspectEnum.Width ? tangent : tangent * aspect;
        var halfHeight = camera.KeepAspect == Camera3D.KeepAspectEnum.Width ? tangent / aspect : tangent;
        if (Math.Abs(local.Y / -local.Z) > halfHeight)
            return local.Y > 0f ? $"{landmark} выше" : $"{landmark} ниже";
        if (Math.Abs(local.X / -local.Z) > halfWidth)
            return local.X > 0f ? $"{landmark} справа" : $"{landmark} слева";
        if (GetTree().GetFirstNodeInGroup("player_controller")?.GetNodeOrNull<PhotoSceneReference>("PhotoSceneReference")
                is { } photo && photo.CoversWorldPoint(camera, point))
            return "Повернитесь чуть левее";
        return $"{landmark} · шаг в сторону";
    }

    private bool ForestPhotoReferenceRaised(FirstPersonController player, RuntimeBridge bridge, object session) =>
        player.GetNodeOrNull<PhotoSceneReference>("PhotoSceneReference") is { } reference
        && reference.IsRaisedFor(player, bridge, session, "P-FOREST");

    private void SetForestComparisonCue(object session, int missingLandmarkIndex)
    {
        _forestComparisonCueSession = session;
        _forestComparisonMissingLandmarkIndex = missingLandmarkIndex;
        _forestComparisonCueValid = true;
    }

    private void ClearForestComparisonCue()
    {
        _forestComparisonCueSession = null;
        _forestComparisonMissingLandmarkIndex = -1;
        _forestComparisonCueValid = false;
    }

    private void RefreshForestPhotoComparisonTarget()
    {
        if (_forestPhotoComparisonTarget is null || !GodotObject.IsInstanceValid(_forestPhotoComparisonTarget)) return;

        var frame = GetNodeOrNull<Marker3D>("Anchors/F11");
        var player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        var shouldPresent = false;
        if (_bridge is { } bridge && GodotObject.IsInstanceValid(bridge)
            && bridge.SessionIdentity is { } session
            && bridge.ActiveSceneId == ForestSceneId
            && !bridge.PhotoWorldFactObserved(ForestCameraBackFactId)
            && bridge.CanInspectReceivedPhotoBook
            && !GetTree().Paused && !MainMenuUi.AnyUndismissed(GetTree())
            && frame is not null && GodotObject.IsInstanceValid(frame)
            && player is not null && GodotObject.IsInstanceValid(player)
            && !player.ModalOpen && !player.VehicleControlled && !player.IsClimbingLadder
            && player.GetNodeOrNull<Camera3D>("Head/Camera3D") is { Current: true } eye
            && !ForestPhotoReferenceRaised(player, bridge, session))
        {
            shouldPresent = Math.Abs(player.GlobalPosition.X - frame.GlobalPosition.X) <= 1.5f
                && Math.Abs(player.GlobalPosition.Z - frame.GlobalPosition.Z) <= 1.5f;
            if (shouldPresent)
            {
                // Raising a print happens at arm's reach. A fixed plane ahead of
                // F11 could be behind the player at the near corners of the stance.
                // Face the landmark, never the player's changing look direction.
                var towardPhoto = (_forestCrossbarObservationPoint - eye.GlobalPosition).Normalized();
                _forestPhotoComparisonTarget.LookAtFromPosition(
                    eye.GlobalPosition + towardPhoto * 1.6f, _forestCrossbarObservationPoint, Vector3.Up);
            }
        }
        if (_forestPhotoComparisonTarget.PresentationEnabled != shouldPresent)
            _forestPhotoComparisonTarget.SetPresentationEnabled(shouldPresent);
    }

    internal void BuildForestPhotoComparisonTarget()
    {
        if (_forestPhotoComparisonTarget is { } current && GodotObject.IsInstanceValid(current)) return;
        if (GetNodeOrNull<Marker3D>("Anchors/F11") is not { } frame
            || !GodotObject.IsInstanceValid(frame)) return;

        var target = new InteractionTarget
        {
            Name = "ForestPhotoComparisonTarget",
            InteractionId = ForestCameraBackInteractionId,
            Prompt = "Поднять снимок",
            CollisionLayer = 4u,
            CollisionMask = 0u
        };
        target.ConfigureRayOnly();
        target.AddChild(new CollisionShape3D
        {
            Name = "ForestPhotoComparisonRayShape",
            Shape = new BoxShape3D { Size = new Vector3(2.8f, 1.6f, .08f) }
        });
        AddChild(target);
        target.PresentationBeforeDispatch = OpenForestPhotoReferenceLocally;
        target.SetPresentationEnabled(false);
        _forestPhotoComparisonTarget = target;
    }

    private bool OpenForestPhotoReferenceLocally()
    {
        var bridge = _bridge;
        var player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        if (bridge is null || !GodotObject.IsInstanceValid(bridge)
            || bridge.SessionIdentity is not { } session
            || player is null || !GodotObject.IsInstanceValid(player)
            || !player.CanShowPhotoSceneReference(bridge, "P-FOREST", allowJournalModal: false)
            || JournalUi.PhotoBookFrontTexture("P-FOREST") is not { } front)
            return false;

        if (player.TryShowPhotoSceneReference(bridge, session, "P-FOREST", front)
            && _forestPhotoComparisonTarget is { } target && GodotObject.IsInstanceValid(target))
            target.SetPresentationEnabled(false);
        return false;
    }

    /// <summary>Guides the player along the actual root ribbon and then to the next observation subject.</summary>
    internal bool TryGetRootPassageObjectiveTarget(object? identity, Vector3 playerPosition,
        out Vector3 point, out string label, out bool inspectionPoint)
    {
        point = default;
        label = string.Empty;
        inspectionPoint = false;
        if (identity is null || !_rootPassageEnabled
            || !ReferenceEquals(_rootPassageSessionIdentity, identity)
            || _bridge is not { } bridge || !IsValidCurrentBridge(bridge)
            || bridge.ActiveSceneId != ForestSceneId
            || !ReferenceEquals(bridge.PhotoWorldPresentationIdentity, identity)
            || _rootLinkFrameF12 is not { } entry || !GodotObject.IsInstanceValid(entry)
            || _rootLinkFrameF13 is not { } exit || !GodotObject.IsInstanceValid(exit)
            || _rootPassageObservationSubjects.Length != 3)
            return false;

        var exitDistance = exit.ToLocal(playerPosition).Z * _rootPassageObservedExitSide;
        if (_rootPassageObservedExitSide == 0f || exitDistance < -RootPassagePlaneHalfDepth)
        {
            // A save may preserve feet on the far side without the live crossing proof.
            var returning = playerPosition.DistanceSquaredTo(exit.GlobalPosition)
                < playerPosition.DistanceSquaredTo(entry.GlobalPosition);
            var frame = returning ? exit : entry;
            point = RootPassageApproachCue(frame, returning ? 1 : 0, playerPosition, out label);
            // Inside the bend the cue steers a few steps ahead of the boots.
            // It is not a destination with a distance counter.
            inspectionPoint = Mathf.Abs(frame.ToLocal(playerPosition).Z) <= Mathf.Abs(_rootPassageWalkEntry.Z) + .5f;
            return true;
        }

        if (exitDistance <= RootPassagePlaneHalfDepth)
        {
            var mouth = _rootPassageObservedExitSide > 0f ? _rootPassageWalkExit : _rootPassageWalkEntry;
            point = exit.ToGlobal(RootPassageRibbonPoint(mouth, Mathf.Max(exitDistance, 0f) + RootPassageCueLookAhead));
            label = "Ещё два шага по тропе";
            inspectionPoint = true;
            return true;
        }

        // The first side established the individual landmarks. Here the discovery
        // is seeing the shape of the same group from behind, not counting them again.
        point = Vector3.Zero;
        foreach (var subject in _rootPassageObservationSubjects) point += subject.Point;
        point /= _rootPassageObservationSubjects.Length;
        label = "Оглянитесь на три ствола";
        inspectionPoint = true;
        return true;
    }

    private Vector3 RootPassageApproachCue(Marker3D frame, int portal, Vector3 playerPosition, out string label)
    {
        var position = frame.ToLocal(playerPosition);
        // A pause or a restore right on the seam can leave the tracker without
        // a side. Only guide across once the player has established one.
        if (_rootLinkTrackedPortal == portal && _rootLinkPreviousPlaneSide != 0
            && IsInsideCrossingVolume(position))
        {
            label = "За поворот тропы";
            return frame.ToGlobal(new Vector3(0, 0, -_rootLinkPreviousPlaneSide * RootPassageCueLookAhead));
        }
        label = portal == 1 ? "Вернитесь по тропе" : "Поваленная сосна";
        // A sideways step over the plane outside the lane is not a crossing.
        // Keep the rejoin point on the same set of prints as the player drifts
        // either side of the centre or comes back from a save on the plane.
        var side = position.Z > .40f ? 1 : -1;
        var mouth = side > 0 ? _rootPassageWalkExit : _rootPassageWalkEntry;
        var length = Mathf.Abs(mouth.Z);
        if (position.Z * side >= length + .5f) return frame.ToGlobal(mouth);
        label = VillageSeason.Winter ? "По следам за поворот" : "За поворот тропы";

        // A step off the outside of the bend must not send the player all the
        // way back to WalkEntry. Project onto this side of the curved trail.
        var feet = new Vector2(position.X, position.Z);
        var nearest = float.PositiveInfinity;
        var distance = 0f;
        var previous = Vector2.Zero;
        const int segments = 16;
        for (var i = 1; i <= segments; i++)
        {
            var sample = RootPassageRibbonPoint(mouth, length * i / segments);
            var end = new Vector2(sample.X, sample.Z);
            var closest = Geometry2D.GetClosestPointToSegment(feet, previous, end);
            var squared = closest.DistanceSquaredTo(feet);
            if (squared < nearest)
            {
                nearest = squared;
                distance = Mathf.Abs(closest.Y);
            }
            previous = end;
        }

        // Rejoin before crossing. The physical portal still requires a genuine
        // change of side inside the original walkable volume, in either direction.
        // On the inside of the bend, a sidestep past the cut end used to
        // switch the target between the two mouths sixteen metres apart.
        // Only the far side of the trunk requires going around to the mouth.
        if (nearest > 2.5f * 2.5f && position.X >= mouth.X) return frame.ToGlobal(mouth);
        if (Mathf.Abs(position.Z) <= RootPassagePlaneHalfDepth)
            label = VillageSeason.Winter ? "Встаньте на следы" : "Вернитесь на тропу";
        return frame.ToGlobal(RootPassageRibbonPoint(mouth, Mathf.Max(.85f, distance - RootPassageCueLookAhead)));
    }

    private static Vector3 RootPassageRibbonPoint(Vector3 mouth, float distance)
    {
        // Same centreline as the shipped HeroRoot_WalkRibbon, expressed from
        // SpatialLinkFrame to the GLB's WalkEntry or WalkExit.
        var progress = Mathf.Clamp(distance / Mathf.Abs(mouth.Z), 0f, 1f);
        var bow = Mathf.Sin(progress * Mathf.Pi * .5f);
        return new Vector3(mouth.X * bow * bow, mouth.Y * Mathf.SmoothStep(0f, 1f, progress), mouth.Z * progress);
    }

    private void BuildRootPassageObservationSubjects()
    {
        if (_heroRootAtF13 is not { } visual || _heroRootContactAtF13 is not { } contact)
            return;

        var names = new[] { "HeroRoot_Trunk_Center_LOD0", "HeroRoot_Trunk_Left_LOD0", "HeroRoot_Trunk_Right_LOD0" };
        _rootPassageObservationSubjects = new (Vector3, CollisionShape3D)[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            var mesh = RequireDescendant<MeshInstance3D>(visual, names[index]);
            var bounds = mesh.GetAabb();
            // These are solid trunks, not an arch: a point inside each lower
            // bole lets the ray prove that its actual visible surface is clear.
            var point = bounds.Position + bounds.Size * new Vector3(0.5f, 0.35f, 0.5f);
            _rootPassageObservationSubjects[index] = (mesh.ToGlobal(point),
                RequireDescendant<CollisionShape3D>(contact, $"{names[index]}_Contact"));
        }
    }

    /// <summary>Crossing arms inspection; it does not itself award the finding.</summary>
    private void ArmRootPassageObservation(float exitSide)
    {
        // The live marker switches from walking to looking back as soon as the
        // player clears the seam. A timed walking prompt would outlive that step.
        _rootPassageObservedExitSide = exitSide;
        _rootPassageSeenSubjects = 0;
        _rootPassageRestoredPose = null;
        _rootPassageObservationFailed = false;
    }

    private void TryObserveRootPassageBack()
    {
        if (_rootPassageObservedExitSide == 0f || _rootPassageObservationDispatching
            || !IsInsideTree() || IsQueuedForDeletion()
            || _bridge is not { } bridge || !IsValidCurrentBridge(bridge)
            || bridge.SessionIdentity is not { } session
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || !GodotObject.IsInstanceValid(player)
            || player.ModalOpen || player.SessionTransitionActive || player.VehicleControlled
            || player.IsClimbingLadder || !player.IsOnFloor()
            || MainMenuUi.AnyUndismissed(GetTree())
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true } camera
            || _rootLinkFrameF13 is not { } exitFrame
            || _heroRootContactAtF13 is not { } contact
            || _heroRootAtF13 is not { } visual || !visual.IsVisibleInTree()
            || _rootPassageObservationSubjects.Length != 3)
        {
            return;
        }

        var projection = bridge.CurrentW01BranchProjection();
        if (projection is not { ActiveSceneId: ForestSceneId }
            || !ReferenceEquals(projection.SessionIdentity, session)
            || !ReferenceEquals(session, bridge.SessionIdentity)
            || !bridge.PhotoWorldFactObserved(ForestCameraBackFactId)
            || bridge.PhotoWorldFactObserved(ForestBeyondFrameFactId)
            || !bridge.IsInteractionAvailable(ForestBeyondFrameInteractionId))
        {
            return;
        }

        var position = player.GlobalPosition;
        var exitLocal = exitFrame.ToLocal(position);
        // Walk out of the bend on the crossed side, then inspect freely from
        // its surroundings; there is no hidden E target or exact stand point.
        if (exitLocal.Z * _rootPassageObservedExitSide <= RootPassagePlaneHalfDepth
            || new Vector2(exitLocal.X, exitLocal.Z).LengthSquared() > 24f * 24f)
            return;

        // A restored aim can already frame the missing trunk. Wait for a new look or step;
        // settling on the floor and camera motion effects do not count as input.
        if (_rootPassageRestoredPose is { } restored)
        {
            var current = player.CapturePortableTransform();
            var displacement = new Vector2((float)(current.Position.X - restored.Position.X),
                (float)(current.Position.Z - restored.Position.Z));
            var yawChange = Math.IEEERemainder(current.RotationDegrees.Y - restored.RotationDegrees.Y, 360d);
            var pitchChange = current.RotationDegrees.X - restored.RotationDegrees.X;
            if (displacement.LengthSquared() < .2f * .2f && Math.Abs(yawChange) < 1d && Math.Abs(pitchChange) < 1d)
                return;
            _rootPassageRestoredPose = null;
        }

        var forward = (-camera.GlobalBasis.Z).Normalized();
        if (_rootPassageObservationFailed
            && position.DistanceSquaredTo(_rootPassageObservationFailedPosition) < 0.2f * 0.2f
            && forward.Dot(_rootPassageObservationFailedForward) > 0.99f)
            return;

        if (!_forestObservationRayExclusions.Contains(player.GetRid()))
        {
            _forestObservationRayExclusions.Clear();
            _forestObservationRayExclusions.Add(player.GetRid());
        }
        var space = GetWorld3D().DirectSpaceState;
        // Two distinct, genuinely visible trunks establish the reverse view even when a root hides the third.
        for (var index = 0; index < _rootPassageObservationSubjects.Length; index++)
        {
            var bit = 1 << index;
            if ((_rootPassageSeenSubjects & bit) != 0) continue;
            var subject = _rootPassageObservationSubjects[index];
            if (ForestLandmarkFramedAndVisible(camera, camera.GlobalPosition, subject.Point,
                    subject.Contact, contact, space))
                _rootPassageSeenSubjects |= bit;
        }
        if ((_rootPassageSeenSubjects & (_rootPassageSeenSubjects - 1)) == 0) return;

        var generation = _rootPassageObservationGeneration;
        _rootPassageObservationDispatching = true;
        _ = DispatchRootPassageObservationAsync(bridge, session, player, position, forward, generation);
    }

    /// <summary>Invalidates pending passage feedback when its W01 presentation/session is reset or exits.</summary>
    private void ResetRootPassageObservation()
    {
        unchecked
        {
            _rootPassageObservationGeneration++;
        }

        _rootPassageObservationDispatching = false;
        _rootPassageObservedExitSide = 0f;
        _rootPassageSeenSubjects = 0;
        _rootPassageRestoredPose = null;
        _rootPassageObservationFailed = false;
    }

    private async Task DispatchRootPassageObservationAsync(
        RuntimeBridge bridge,
        object session,
        FirstPersonController player,
        Vector3 position,
        Vector3 forward,
        long generation)
    {
        var committed = false;
        try
        {
            committed = await bridge.DispatchInteractionAsync(ForestBeyondFrameInteractionId);
        }
        catch (Exception error)
        {
            GD.PushWarning($"W01 root-passage observation failed before commit: {error.Message}");
        }
        finally
        {
            if (generation == _rootPassageObservationGeneration)
                _rootPassageObservationDispatching = false;
        }

        if (!IsCurrentRootPassageObservation(bridge, session, generation)) return;
        if (!committed)
        {
            _rootPassageSeenSubjects = 0;
            _rootPassageObservationFailed = true;
            _rootPassageObservationFailedPosition = position;
            _rootPassageObservationFailedForward = forward;
            return;
        }

        if (!bridge.PhotoWorldFactObserved(ForestBeyondFrameFactId)
            || !GodotObject.IsInstanceValid(player)
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("player_controller"), player)
            || player.ModalOpen || MainMenuUi.AnyUndismissed(GetTree()))
        {
            return;
        }

        player.NotifyTraversal("Те же три ствола… Как я с этой стороны оказался?");
    }

    private bool IsCurrentRootPassageObservation(RuntimeBridge bridge, object session, long generation)
    {
        if (generation != _rootPassageObservationGeneration
            || !GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()
            || !GodotObject.IsInstanceValid(bridge) || bridge.IsQueuedForDeletion() || !bridge.IsInsideTree()
            || !IsValidCurrentBridge(bridge)
            || !ReferenceEquals(bridge.SessionIdentity, session))
        {
            return false;
        }

        var projection = bridge.CurrentW01BranchProjection();
        return projection is { ActiveSceneId: ForestSceneId }
            && ReferenceEquals(projection.SessionIdentity, session)
            && ReferenceEquals(session, bridge.SessionIdentity);
    }
}
