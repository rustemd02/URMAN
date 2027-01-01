using System;
using System.Linq;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private const string BagScenePath = "res://assets/photoworlds/bag/bag-v1.glb";
    private const string BagInteractionId = "urman.fullgame:interaction/pw-forest-bag-release";
    private const string BagDialogueId = RuntimeBridge.ShuraleAnswerDialogue;
    private const string BagPrompt = "Снять петлю с корня";
    private const string BagEncounterFactId = "forest_encounter_resolved";
    private const string BagSnagMarkerPath = "Anchors/F14/BagSnagContact";
    private const string BagPlacementMarkerPath = "Anchors/F14/BagPlacementGround";
    private const string BagSnaggedAnimation = "strap_snagged_rest";
    private const string BagReleaseAnimation = "strap_release";
    private const string BagPlacedAnimation = "strap_placed_rest";
    private const float BagActionReach = 3.4f;
    private const float BagTouchdown = .90f;
    private static readonly Basis BagFacing = new(Vector3.Up, Mathf.DegToRad(156f));

    private enum BagActionPhase { Idle, Releasing, MovingToBoardwalk, Committing }

    private Node3D? _bagRoot;
    private Node3D? _bagSnagContact;
    private Node3D? _bagPlacementGround;
    private MeshInstance3D? _bagContactShade;
    private Node3D? _bagAssetSnagContact;
    private MeshInstance3D? _bagStrap;
    private int _bagReleasedShape;
    private int _bagPlacedShape;
    private AnimationPlayer? _bagAnimation;
    private InteractionTarget? _bagTarget;
    private object? _bagActionSession;
    private string? _bagActionSceneId;
    private object? _bagPendingDialogueSession;
    private string? _bagPendingDialogueSceneId;
    private BagActionPhase _bagActionPhase;
    internal bool PhotoBookReturnActionInProgress => _bagActionPhase != BagActionPhase.Idle
        || _bagPendingDialogueSession is not null;
    private Transform3D _bagPlacementStart;
    private Transform3D _bagPlacementEnd;
    private double _bagPlacementElapsed;
    private double _bagPlacementDuration;
    private bool _bagMissingMarkerWarningSent;

    private void BuildBagPresentation() => EnsureBagPresentation();

    private void ProcessBagPresentation(double delta)
    {
        if (!EnsureBagPresentation()) return;
        if (TryOpenPendingBagDialogue()) return;
        if (_bagActionPhase == BagActionPhase.Idle) return;

        var bridge = _bridge;
        var resolvedDuringCommit = _bagActionPhase == BagActionPhase.Committing
            && bridge is { } currentBridge && GodotObject.IsInstanceValid(currentBridge)
            && currentBridge.PhotoWorldFactObserved(BagEncounterFactId);
        if (!IsBagActionCurrent(bridge, _bagActionSession, _bagActionSceneId,
                allowResolved: resolvedDuringCommit, allowModal: resolvedDuringCommit))
        {
            CancelBagAction();
            ApplyBagProjection();
            return;
        }

        if (_bagActionPhase == BagActionPhase.Releasing && _bagRoot is { } bag
            && _bagAnimation is { CurrentAnimationLength: > 0 } release)
            PoseBagInTransit(bag, (float)(release.CurrentAnimationPosition / release.CurrentAnimationLength) - 1f);
        else if (_bagActionPhase == BagActionPhase.MovingToBoardwalk)
            AdvanceBagPlacement(delta);
    }

    private void ApplyBagProjection()
    {
        if (!EnsureBagPresentation() || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge))
            return;

        var projection = bridge.CurrentW01BranchProjection();
        var inForest = projection is { ActiveSceneId: ForestSceneId };
        var resolved = inForest && bridge.PhotoWorldFactObserved(BagEncounterFactId);

        if (_bagActionPhase == BagActionPhase.Committing
            && IsBagActionCurrent(bridge, _bagActionSession, _bagActionSceneId,
                allowResolved: resolved, allowModal: resolved))
        {
            _bagRoot!.Visible = true;
            _bagTarget!.SetPresentationEnabled(false);
            if (resolved) SetBagRestPose(placed: true);
            return;
        }

        if (_bagActionPhase != BagActionPhase.Idle
            && !resolved
            && IsBagActionCurrent(bridge, _bagActionSession, _bagActionSceneId))
        {
            _bagRoot!.Visible = true;
            _bagTarget!.SetPresentationEnabled(false);
            return;
        }

        CancelBagAction();
        _bagRoot!.Visible = inForest;
        _bagTarget!.SetPresentationEnabled(inForest && !resolved);
        if (inForest) SetBagRestPose(resolved);
    }

    private void ExitBagPresentation()
    {
        if (_bagAnimation is { } animation && GodotObject.IsInstanceValid(animation))
        {
            animation.AnimationFinished -= OnBagAnimationFinished;
            animation.Stop();
        }

        _bagActionSession = null;
        _bagActionSceneId = null;
        ClearPendingBagDialogue();
        _bagActionPhase = BagActionPhase.Idle;
        _bagPlacementElapsed = 0;
        _bagPlacementDuration = 0;
        _bagTarget = null;
        _bagAnimation = null;
        _bagAssetSnagContact = null;
        _bagStrap = null;
        _bagSnagContact = null;
        UpdateBagContactShade(0f);
        _bagContactShade = null;
        _bagPlacementGround = null;
        _bagRoot = null;
    }

    private bool EnsureBagPresentation()
    {
        if (_bagRoot is { } current && GodotObject.IsInstanceValid(current)) return true;

        var snagContact = GetNodeOrNull<Node3D>(BagSnagMarkerPath);
        var placementGround = GetNodeOrNull<Node3D>(BagPlacementMarkerPath);
        if (snagContact is null || placementGround is null)
        {
            if (!_bagMissingMarkerWarningSent)
            {
                GD.PushWarning($"W01 bag presentation requires scene-authored markers: {BagSnagMarkerPath} and {BagPlacementMarkerPath}.");
                _bagMissingMarkerWarningSent = true;
            }
            return false;
        }

        var root = LoadScene(BagScenePath).Instantiate<Node3D>();
        root.Name = "W01Bag_PhysicalInstance";
        root.Visible = false;
        AddChild(root);

        var assetSnagContact = RequireDescendant<Node3D>(root, "Strap_SnagContact");
        var animation = Descendants<AnimationPlayer>(root).FirstOrDefault()
            ?? throw new InvalidOperationException("W01 bag asset is missing its authored AnimationPlayer.");
        if (!animation.HasAnimation(BagSnaggedAnimation)
            || !animation.HasAnimation(BagReleaseAnimation)
            || !animation.HasAnimation(BagPlacedAnimation))
            throw new InvalidOperationException("W01 bag asset is missing a required strap animation.");

        _bagRoot = root;
        _bagSnagContact = snagContact;
        _bagPlacementGround = placementGround;
        _bagContactShade = new MeshInstance3D
        {
            Name = "BagContactShade", Visible = false,
            // SoftDot fades to zero at the rim. Keep its penumbra visible
            // beyond the 30 x 20 cm back of the bag.
            Mesh = new PlaneMesh { Size = new Vector2(.60f, .44f) },
            MaterialOverride = F14ContactMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(_bagContactShade);
        _bagAssetSnagContact = assetSnagContact;
        _bagStrap = RequireDescendant<MeshInstance3D>(root, "BagStrap");
        // Only the webbing shares the dark body canvas. Keep the second
        // surface's flax stitches and both authored morphs on the same mesh.
        var tab = Descendants<MeshInstance3D>(root).FirstOrDefault(part => part.Name == "Bag_ClosureTab_Left");
        if (_bagStrap.Mesh is { } strapMesh && strapMesh.GetSurfaceCount() > 1
            && tab?.GetActiveMaterial(0)?.Duplicate() is StandardMaterial3D leather)
        {
            leather.AlbedoColor = leather.AlbedoColor.Lerp(new Color("e1b580"), .58f);
            leather.Roughness = .67f;
            _bagStrap.SetSurfaceOverrideMaterial(0, leather);
        }
        _bagReleasedShape = _bagStrap.FindBlendShapeByName("Released");
        _bagPlacedShape = _bagStrap.FindBlendShapeByName("Placed");
        _bagAnimation = animation;
        animation.AnimationFinished += OnBagAnimationFinished;
        SetBagRestPose(placed: false);

        var target = new InteractionTarget
        {
            Name = "W01BagRelease_InteractionTarget",
            InteractionId = BagInteractionId,
            Prompt = BagPrompt,
            CollisionLayer = 4u,
            CollisionMask = 0u
        };
        target.ConfigureRayOnly();
        target.PresentationGate = IsPlayerWithinBagReach;
        target.PresentationBeforeDispatch = BeginBagAction;
        target.AddChild(new CollisionShape3D
        {
            Name = "BagRelease_RayShape",
            Shape = new SphereShape3D { Radius = 0.30f }
        });
        // Follow the hanging pouch, with a little room around the flap and buckles.
        target.AddChild(new CollisionShape3D
        {
            Name = "BagBody_RayShape",
            Transform = new Transform3D(BagFacing, root.ToGlobal(Vector3.Up * .1f) - snagContact.GlobalPosition),
            Shape = new BoxShape3D { Size = new Vector3(.54f, .40f, .40f) }
        });
        // After the request Shurale holds the last frame of "gesture". These
        // hand centres are relative to the snag in F14, not to the turned bag.
        var hand = new SphereShape3D { Radius = .23f };
        target.AddChild(new CollisionShape3D
        {
            Name = "BagHoldingHand_RayShape",
            Position = snagContact.GlobalBasis * new Vector3(.053f, .463f, .039f),
            Shape = hand
        });
        target.AddChild(new CollisionShape3D
        {
            Name = "BagPointingHand_RayShape",
            Position = snagContact.GlobalBasis * new Vector3(.174f, .225f, -.724f),
            Shape = hand
        });
        AddChild(target);
        target.GlobalPosition = snagContact.GlobalPosition;
        target.SetPresentationEnabled(false);
        _bagTarget = target;
        return true;
    }

    // The reply is an explicit offer to take the strap. From the other side
    // of the trunk, leave the same action available once Aidar walks around.
    internal void TakeStrapFromReply()
    {
        EndShuraleView();
        if (_bagTarget is not { IsLiveAvailable: true } target
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || !player.WithinInteractionReach(target.GlobalPosition, .30f)
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true } eye
            || !eye.IsPositionInFrustum(target.GlobalPosition)) return;

        using var ray = PhysicsRayQueryParameters3D.Create(eye.GlobalPosition, target.GlobalPosition, 7u, [player.GetRid()]);
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
        if (hit.Count != 0 && ReferenceEquals(hit["collider"].AsGodotObject(), target)) target.Interact();
    }

    private bool BeginBagAction()
    {
        if (_bagActionPhase == BagActionPhase.Committing) return false;
        if (_bagActionPhase != BagActionPhase.Idle) return false;
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.CurrentW01BranchProjection() is not { ActiveSceneId: ForestSceneId } projection
            || bridge.PhotoWorldFactObserved(BagEncounterFactId)
            || BagModalOpen() || !IsPlayerWithinBagReach()
            || _bagRoot is not { } root || !GodotObject.IsInstanceValid(root)
            || _bagPlacementGround is not { } ground || !GodotObject.IsInstanceValid(ground)
            || _bagAnimation is not { } animation || !GodotObject.IsInstanceValid(animation))
            return false;

        _bagPlacementStart = root.GlobalTransform;
        _bagPlacementEnd = CreateBagPlacementTransform(ground);
        _bagActionSession = projection.SessionIdentity;
        _bagActionSceneId = projection.ActiveSceneId;
        _bagActionPhase = BagActionPhase.Releasing;
        _bagTarget?.SetPresentationEnabled(false);
        if (_accessibility.ReducedMotion)
        {
            animation.Play(BagReleaseAnimation, fromEnd: true);
            animation.Advance(0.0);
            if (_bagActionPhase == BagActionPhase.Releasing && !BeginBagPlacement())
            {
                CancelBagAction();
                ApplyBagProjection();
            }
        }
        else
        {
            UiFoley.PlayWorld(root, root.GlobalPosition, "strap", -12f, 7f, 2f);
            animation.Play(BagReleaseAnimation);
        }
        return false;
    }

    private void OnBagAnimationFinished(StringName animationName)
    {
        if (_bagActionPhase != BagActionPhase.Releasing) return;
        if (!IsBagActionCurrent(_bridge, _bagActionSession, _bagActionSceneId))
        {
            CancelBagAction();
            ApplyBagProjection();
            return;
        }

        if (_bagActionPhase == BagActionPhase.Releasing && animationName == BagReleaseAnimation)
        {
            if (!BeginBagPlacement())
            {
                CancelBagAction();
                ApplyBagProjection();
                return;
            }
        }
    }

    private bool BeginBagPlacement()
    {
        if (_bagRoot is not { } root || !GodotObject.IsInstanceValid(root)
            || _bagPlacementGround is not { } ground || !GodotObject.IsInstanceValid(ground)
            || _bagAnimation is not { } animation || !GodotObject.IsInstanceValid(animation)
            || !animation.HasAnimation(BagPlacedAnimation))
            return false;

        _bagPlacementElapsed = 0;
        _bagPlacementDuration = Math.Max(0.001, animation.GetAnimation(BagPlacedAnimation).Length);

        if (_accessibility.ReducedMotion)
        {
            root.GlobalTransform = _bagPlacementEnd;
            UpdateBagContactShade(1f);
            PlayBagLanding(root);
            animation.Play(BagPlacedAnimation, fromEnd: true);
            animation.Advance(0.0);
            BeginBagCommit();
            return true;
        }

        _bagActionPhase = BagActionPhase.MovingToBoardwalk;
        animation.Play(BagPlacedAnimation);
        // Sample the strap and the body on the same clock during placement.
        animation.Pause();
        return true;
    }

    // Both strap clips have the same duration. Lift the pouch while the loop
    // is still caught (-1..0), then lay it straight back on the snow (0..1).
    private void PoseBagInTransit(Node3D root, float phase)
    {
        var start = _bagPlacementStart.Origin;
        var end = _bagPlacementEnd.Origin;
        var position = start.Lerp(end, Mathf.SmoothStep(-.94f, -.01f, phase));
        var lift = .045f * Mathf.SmoothStep(-.98f, -.61f, phase);
        position.Y = Mathf.Lerp(start.Y + lift, end.Y, Mathf.SmoothStep(-.57f, BagTouchdown, phase));
        var pose = _bagPlacementStart.InterpolateWith(_bagPlacementEnd, Mathf.SmoothStep(-.06f, BagTouchdown, phase));
        pose.Origin = position;
        root.GlobalTransform = phase >= BagTouchdown ? _bagPlacementEnd : pose;
    }

    private void AdvanceBagPlacement(double delta)
    {
        if (_bagRoot is not { } root || !GodotObject.IsInstanceValid(root)
            || _bagAnimation is not { } animation || !GodotObject.IsInstanceValid(animation)
            || _bagPlacementDuration <= 0)
        {
            CancelBagAction();
            ApplyBagProjection();
            return;
        }

        var previous = (float)(_bagPlacementElapsed / _bagPlacementDuration);
        _bagPlacementElapsed = Math.Min(_bagPlacementDuration,
            _bagPlacementElapsed + Math.Max(0, delta));
        var progress = (float)(_bagPlacementElapsed / _bagPlacementDuration);
        PoseBagInTransit(root, progress);
        UpdateBagContactShade(1f - Mathf.SmoothStep(0f, .46f, root.GlobalPosition.Y - _bagPlacementEnd.Origin.Y));
        if (previous < BagTouchdown && progress >= BagTouchdown) PlayBagLanding(root);

        // The placed clip starts at the snagged shape. Keep the released
        // crown off the fork as the authored Placed curve folds it down.
        animation.Seek(_bagPlacementElapsed, update: true);
        if (_bagStrap is { } strap && _bagReleasedShape >= 0 && _bagPlacedShape >= 0)
            strap.SetBlendShapeValue(_bagReleasedShape, 1f - strap.GetBlendShapeValue(_bagPlacedShape));
        if (progress < 1f) return;

        BeginBagCommit();
    }

    private void BeginBagCommit()
    {
        if (_bridge is { } bridge && GodotObject.IsInstanceValid(bridge)
            && _bagActionSession is { } session && _bagActionSceneId is { } sceneId)
        {
            _bagActionPhase = BagActionPhase.Committing;
            CommitBagActionAsync(bridge, session, sceneId);
            return;
        }

        CancelBagAction();
        ApplyBagProjection();
    }

    private async void CommitBagActionAsync(RuntimeBridge bridge, object session, string sceneId)
    {
        if (!IsBagActionCurrent(bridge, session, sceneId))
        {
            ReconcileBagCommitIfOwned(session, sceneId);
            return;
        }

        bool committed;
        try
        {
            committed = await bridge.DispatchInteractionAsync(BagInteractionId);
        }
        catch (System.Exception exception)
        {
            GD.PushError($"W01 bag interaction failed before commit: {exception.Message}");
            if (GodotObject.IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion())
                ReconcileBagCommitIfOwned(session, sceneId);
            return;
        }

        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return;
        // DispatchInteractionAsync already waits for the forced checkpoint of this photo action.
        if (!committed || !OwnsBagCommit(session, sceneId)
            || !IsBagActionCurrent(bridge, session, sceneId, allowResolved: true, allowModal: true)
            || !bridge.PhotoWorldFactObserved(BagEncounterFactId))
        {
            ReconcileBagCommitIfOwned(session, sceneId);
            return;
        }

        CancelBagAction();
        SetBagRestPose(placed: true);
        _bagRoot!.Visible = true;
        _bagTarget?.SetPresentationEnabled(false);
        if (BagModalOpen())
        {
            _bagPendingDialogueSession = session;
            _bagPendingDialogueSceneId = sceneId;
            return;
        }

        OpenPlacedBagDialogue(bridge);
    }

    private bool TryOpenPendingBagDialogue()
    {
        if (_bagPendingDialogueSession is not { } session || _bagPendingDialogueSceneId is not { } sceneId)
            return false;

        var bridge = _bridge;
        if (bridge is null || !GodotObject.IsInstanceValid(bridge))
        {
            ClearPendingBagDialogue();
            return false;
        }

        if (!ReferenceEquals(session, bridge.SessionIdentity))
        {
            ClearPendingBagDialogue();
            return false;
        }

        // During the pre-projection part of a load, the old kernel still owns
        // this pending response. Keep it if that load fails and returns to the
        // same session; a later session identity change clears it above.
        if (bridge.IsW01PresentationDeferred) return false;

        var projection = bridge.CurrentW01BranchProjection();
        if (projection is null || !ReferenceEquals(projection.SessionIdentity, session)
            || projection.ActiveSceneId != sceneId
            || !bridge.PhotoWorldFactObserved(BagEncounterFactId))
        {
            ClearPendingBagDialogue();
            return false;
        }

        if (BagModalOpen()) return false;

        SetBagRestPose(placed: true);
        _bagRoot!.Visible = true;
        _bagTarget?.SetPresentationEnabled(false);
        OpenPlacedBagDialogue(bridge);
        return true;
    }

    // The bag rests on its back. Neither a deferred line nor restoring the
    // checkpoint should play another landing.
    private static void PlayBagLanding(Node3D bag) =>
        UiFoley.PlayWorld(bag, bag.ToGlobal(new Vector3(0, .10f, -.06f)), "bag_set", -14f, 7f, 2f);

    private void OpenPlacedBagDialogue(RuntimeBridge bridge)
    {
        ClearPendingBagDialogue();
        bridge.OpenDialogueUi(BagDialogueId);
    }

    private void ClearPendingBagDialogue()
    {
        _bagPendingDialogueSession = null;
        _bagPendingDialogueSceneId = null;
    }

    private bool BagModalOpen() =>
        MainMenuUi.AnyUndismissed(GetTree())
        || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController { ModalOpen: true };

    private bool IsPlayerWithinBagReach() =>
        _bagSnagContact is { } contact && GodotObject.IsInstanceValid(contact)
        && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController
            { SessionTransitionActive: false, VehicleControlled: false, IsClimbingLadder: false } player
        && player.GetNodeOrNull<Camera3D>("Head/Camera3D") is { Current: true } camera
        && camera.GlobalPosition.DistanceSquaredTo(contact.GlobalPosition) <= BagActionReach * BagActionReach;

    private void ReconcileBagCommitIfOwned(object session, string sceneId)
    {
        if (!OwnsBagCommit(session, sceneId)) return;

        CancelBagAction();
        ApplyBagProjection();
    }

    private bool OwnsBagCommit(object session, string sceneId) =>
        _bagActionPhase == BagActionPhase.Committing
        && ReferenceEquals(_bagActionSession, session)
        && _bagActionSceneId == sceneId;

    private bool IsBagActionCurrent(
        RuntimeBridge? bridge,
        object? session,
        string? sceneId,
        bool allowResolved = false,
        bool allowModal = false)
    {
        if (bridge is null || !GodotObject.IsInstanceValid(bridge)
            || session is null || sceneId != ForestSceneId
            || !ReferenceEquals(session, bridge.SessionIdentity)
            || (!allowModal && BagModalOpen()))
            return false;

        var projection = bridge.CurrentW01BranchProjection();
        return projection is not null
            && ReferenceEquals(projection.SessionIdentity, session)
            && projection.ActiveSceneId == sceneId
            && (allowResolved || (!bridge.PhotoWorldFactObserved(BagEncounterFactId) && IsPlayerWithinBagReach()));
    }

    private Transform3D CreateBagPlacementTransform(Node3D ground)
    {
        var basis = BagFacing * new Basis(Vector3.Right, -Mathf.Pi * .5f);
        return new Transform3D(basis, ground.GlobalPosition + Vector3.Up * 0.060f);
    }

    private void UpdateBagContactShade(float strength)
    {
        if (_bagContactShade is not { } shade || !GodotObject.IsInstanceValid(shade)) return;
        if (strength <= 0f || _bagPlacementGround is not { } ground || !GodotObject.IsInstanceValid(ground)
            || _bagRoot is not { } root || !GodotObject.IsInstanceValid(root))
        {
            shade.Hide();
            return;
        }

        // Project the centre of the moving body (its origin is the bottom seam).
        var centre = ground.ToLocal(root.ToGlobal(Vector3.Up * .10f));
        centre.Y = .004f;
        shade.GlobalTransform = new Transform3D(BagFacing, ground.ToGlobal(centre));
        if (shade.MaterialOverride is StandardMaterial3D material)
            material.AlbedoColor = F14ContactColor(strength);
        shade.Show();
    }

    private void SetBagRestPose(bool placed)
    {
        if (_bagRoot is not { } root || !GodotObject.IsInstanceValid(root)
            || _bagAssetSnagContact is not { } assetContact || !GodotObject.IsInstanceValid(assetContact)
            || _bagSnagContact is not { } snagContact || !GodotObject.IsInstanceValid(snagContact)
            || _bagAnimation is not { } animation || !GodotObject.IsInstanceValid(animation))
            return;

        animation.Stop();
        if (placed)
        {
            if (_bagPlacementGround is not { } placementGround || !GodotObject.IsInstanceValid(placementGround))
                return;
            root.GlobalTransform = CreateBagPlacementTransform(placementGround);
        }
        else
        {
            root.GlobalTransform = Transform3D.Identity;
            var localContact = root.ToLocal(assetContact.GlobalPosition);
            // Present the flap and buckles to the F13 approach. Pivot about
            // the actual loop, keeping the back of the bag clear of the fork.
            root.GlobalTransform = new Transform3D(BagFacing, snagContact.GlobalPosition - BagFacing * localContact);
        }

        UpdateBagContactShade(placed ? 1f : 0f);
        animation.Play(placed ? BagPlacedAnimation : BagSnaggedAnimation, fromEnd: true);
        animation.Advance(0.0);
    }

    private void CancelBagAction()
    {
        if (_bagAnimation is { } animation && GodotObject.IsInstanceValid(animation)) animation.Stop();
        if (_bagActionPhase != BagActionPhase.Idle) UpdateBagContactShade(0f);
        _bagActionPhase = BagActionPhase.Idle;
        _bagActionSession = null;
        _bagActionSceneId = null;
        _bagPlacementElapsed = 0;
        _bagPlacementDuration = 0;
    }
}
