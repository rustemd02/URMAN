using System;
using System.Linq;
using Godot;

namespace Urman.Godot;

public partial class W05Controller
{
    private const string BichuraScenePath = "res://assets/photoworlds/W05/bichura-response-v1.glb";
    private static readonly Vector3 CupGripOffset = new(0f, .098f, 0f);
    private enum CellarResponsePhase { Idle, Entering, Taking, Carrying, Placing, Leaving, Ready }
    private CellarResponsePhase _responsePhase;
    private Node3D? _bichuraActor;
    private Node3D? _bichuraGrip;
    private AnimationPlayer? _bichuraAnimation;
    private string? _bichuraFinishedClip;
    private object? _responseSession;
    private Node3D? _responseCupParent;
    private Transform3D _responseInitialPose;
    private Transform3D _responsePlacedPose;
    private bool _responsePoseCaptured;
    private bool _missingBichuraReported;
    private uint _responseCupCollisionLayer;
    private readonly global::Godot.Collections.Array<Rid> _cupViewExclusions = new();
    private double _cupLookTime;
    private bool _cupNeedsManualRetry;

    internal bool CellarResponseInProgress => _responsePhase is not (CellarResponsePhase.Idle or CellarResponsePhase.Ready);
    private bool CellarResponseReady => _bichuraActor is { } actor
        && GodotObject.IsInstanceValid(actor) && _bichuraGrip is { } grip && GodotObject.IsInstanceValid(grip)
        && _bichuraAnimation is { } animation && GodotObject.IsInstanceValid(animation);

    private void BuildBichuraPresentation()
    {
        if (!ResourceLoader.Exists(BichuraScenePath)) return;
        var scene = ResourceLoader.Load<PackedScene>(BichuraScenePath);
        if (scene?.Instantiate() is not Node3D actor) return;
        actor.Name = "BichuraOriginalResponse";
        _bichuraMount.AddChild(actor);
        actor.Visible = false;
        var skeleton = actor.FindChildren("*", nameof(Skeleton3D), true, false).OfType<Skeleton3D>().FirstOrDefault();
        var animation = actor.FindChildren("*", nameof(AnimationPlayer), true, false).OfType<AnimationPlayer>().FirstOrDefault();
        var grip = actor.FindChild("BichuraGripSocket_R", true, false) as Node3D;
        var skinnedBody = actor.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>()
            .Any(mesh => mesh.Skin is not null && mesh.GetNodeOrNull<Skeleton3D>(mesh.Skeleton) == skeleton);
        var rightHandAttachment = grip?.GetParent();
        while (rightHandAttachment is not null && rightHandAttachment is not BoneAttachment3D)
            rightHandAttachment = rightHandAttachment.GetParent();
        if (skeleton is null || skeleton.FindBone("BichuraRoot") < 0 || skeleton.FindBone("BichuraHand_R") < 0
            || !skinnedBody || animation is null || grip is null
            || rightHandAttachment is not BoneAttachment3D handAttachment || handAttachment.BoneName != "BichuraHand_R")
        {
            GD.PushWarning("W05 A-BICHURA needs its original skinned body, BichuraRoot/BichuraHand_R and a real right-hand BichuraGripSocket_R attachment.");
            return;
        }
        foreach (var clip in new[] { "enter", "take", "carry", "place", "leave", "idle" })
        {
            if (!animation.HasAnimation(clip) || animation.GetAnimation(clip) is not { Length: > 0 } imported
                || imported.GetTrackCount() == 0)
            {
                GD.PushWarning($"W05 A-BICHURA is missing its real animation: {clip}.");
                return;
            }
            imported.LoopMode = clip == "idle" ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
        }
        _bichuraActor = actor;
        _bichuraGrip = grip;
        _bichuraAnimation = animation;
        animation.AnimationFinished += OnBichuraAnimationFinished;
    }

    private bool InspectCellarResponse()
    {
        if (!CellarResponseReady || !CanUseCellarAction(ResponseInteractionId, out var bridge, out var session)
            || !ReferenceEquals(_session, session) || bridge.PhotoWorldFactObserved(ResponseFactId)
            || !CanSeeCellarCup(bridge)) return false;
        _cupLookTime = 0;
        if (_responsePhase == CellarResponsePhase.Ready)
        {
            if (ReferenceEquals(_responseSession, session)
                && _responseObject.GlobalPosition.DistanceTo(_responseRest.GlobalPosition) <= .01f)
            {
                // A failed save/dispatch must not start a retry on each frame.
                _cupNeedsManualRetry = true;
                CommitCellarActionAsync(bridge, session, ResponseInteractionId);
            }
            return false;
        }
        if (_responsePhase != CellarResponsePhase.Idle || !_responsePoseCaptured) return false;
        _cupNeedsManualRetry = false;
        _responseSession = session;
        _bichuraActor!.Visible = true;
        PlayBichuraClip(CellarResponsePhase.Entering, "enter");
        ProjectCellarResponseTarget(bridge);
        return false;
    }

    private bool CanSeeCellarCup(RuntimeBridge bridge)
    {
        if (_committing || GetTree().Paused || !_responseObject.IsVisibleInTree()
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.ModalOpen || player.InIntro || player.HasPhotoBookGrip || player.VehicleControlled
            || player.IsClimbingLadder || !player.IsOnFloor() || IsCarryingFamilyBox
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true } camera
            || GetViewport().GetCamera3D() != camera) return false;

        var cup = _responseObject.GlobalTransform * CupGripOffset;
        var toCup = cup - camera.GlobalPosition;
        // The shelf lies another metre and a half across the table. Don't
        // require the player to chase the cup with the reticle after the move.
        var starting = _responsePhase == CellarResponsePhase.Idle;
        var reach = starting ? 3.5f : 5f;
        if (toCup.LengthSquared() > reach * reach || !camera.IsPositionInFrustum(cup)
            || (starting && (-camera.GlobalBasis.Z).Dot(toCup.Normalized()) < .95f)
            || bridge.IsPhotoWorldPresentationDeferred || CellarModalOpen()
            || bridge.GetNodeOrNull<LoadingScreenUi>("LoadingScreenUi") is not null) return false;

        if (_cupViewExclusions.Count == 0 || _cupViewExclusions[0] != player.GetRid())
        {
            _cupViewExclusions.Clear();
            _cupViewExclusions.Add(player.GetRid());
        }
        using var ray = PhysicsRayQueryParameters3D.Create(camera.GlobalPosition, cup, 3u, _cupViewExclusions);
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
        return hit.Count == 0 || ReferenceEquals(hit["collider"].AsGodotObject(), _responseObject);
    }

    private void ProcessCellarResponse(double delta, RuntimeBridge bridge, object session)
    {
        if (!CellarResponseReady)
        {
            if (!_missingBichuraReported && !bridge.PhotoWorldFactObserved(ResponseFactId))
            {
                _missingBichuraReported = true;
                GD.PushWarning("W05 response is unavailable until the original A-BICHURA resource, right-hand attachment and enter/take/carry/place/leave/idle clips pass the import contract.");
            }
            return;
        }
        if (_responseSession is not null && (!ReferenceEquals(_responseSession, session)
            || (CellarModalOpen() && CellarResponseInProgress) || bridge.IsPhotoWorldPresentationDeferred))
        {
            CancelCellarResponse();
            ApplyCommittedCellarPoses(bridge);
        }
        if (_bichuraFinishedClip is { } finished)
        {
            _bichuraFinishedClip = null;
            AdvanceBichuraResponse(finished);
        }
        ProjectCellarResponseTarget(bridge);
        // A brief, uninterrupted look and a deliberate E use the same gate.
        // Only a new look at the real cup after 'leave' can complete the beat.
        if (!_responseTarget.PresentationEnabled || _cupNeedsManualRetry || !CanSeeCellarCup(bridge))
        {
            _cupLookTime = 0;
            return;
        }
        _cupLookTime += Math.Clamp(delta, 0d, .1d);
        if (_cupLookTime < .24) return;
        _cupLookTime = 0;
        _responseTarget.Interact();
    }

    private void PlayBichuraClip(CellarResponsePhase phase, string clip)
    {
        _responsePhase = phase;
        _bichuraAnimation!.Play(clip, 0);
        _bichuraAnimation.Advance(0);
    }

    private void OnBichuraAnimationFinished(StringName clip) => _bichuraFinishedClip = clip.ToString();

    // BoneAttachment3D must receive the final skeleton pose before contact is checked.
    private void AdvanceBichuraResponse(string clip)
    {
        if (!TryCurrentCellar(out var bridge, out var session) || !_active
            || !ReferenceEquals(session, _responseSession) || CellarModalOpen()
            || bridge.IsPhotoWorldPresentationDeferred || !CellarResponseReady)
        {
            CancelCellarResponse();
            ApplyCommittedCellarPoses(_bridge);
            return;
        }
        switch (_responsePhase)
        {
            case CellarResponsePhase.Entering when clip == "enter":
                PlayBichuraClip(CellarResponsePhase.Taking, "take");
                break;
            case CellarResponsePhase.Taking when clip == "take":
                if (!BichuraGripAt(_responseObject.GlobalTransform)) { RejectBichuraContact("take"); return; }
                _responseObject.Reparent(_bichuraGrip!, true);
                ((StaticBody3D)_responseObject).CollisionLayer = 0u;
                PlayBichuraClip(CellarResponsePhase.Carrying, "carry");
                break;
            case CellarResponsePhase.Carrying when clip == "carry":
                PlayBichuraClip(CellarResponsePhase.Placing, "place");
                break;
            case CellarResponsePhase.Placing when clip == "place":
                if (!BichuraGripAt(_responseRest.GlobalTransform)
                    || _responseObject.GlobalPosition.DistanceTo(_responseRest.GlobalPosition) > .03f
                    || _responseObject.GlobalBasis.Y.Normalized().Dot(_responseRest.GlobalBasis.Y.Normalized())
                        < Mathf.Cos(Mathf.DegToRad(8f)))
                { RejectBichuraContact("place"); return; }
                var up = _responseRest.GlobalBasis.Y.Normalized();
                var forward = _responseObject.GlobalBasis.Z.Slide(up).Normalized();
                _responsePlacedPose = new Transform3D(new Basis(up.Cross(forward), up, forward), _responseRest.GlobalPosition);
                RestoreResponseCupParent();
                _responseObject.GlobalTransform = _responsePlacedPose;
                PlayCellarCupSet();
                PlayBichuraClip(CellarResponsePhase.Leaving, "leave");
                break;
            case CellarResponsePhase.Leaving when clip == "leave":
                _responsePhase = CellarResponsePhase.Ready;
                _bichuraAnimation!.Play("idle", 0);
                _bichuraAnimation.Advance(0);
                break;
        }
        ProjectCellarResponseTarget(bridge);
    }

    private bool BichuraGripAt(Transform3D cupPose) => _bichuraGrip is { } grip
        && grip.GlobalPosition.DistanceTo(cupPose * CupGripOffset) <= .03f;

    private void RejectBichuraContact(string clip)
    {
        GD.PushWarning($"W05 A-BICHURA {clip} did not reach the actual cup grip within 3 cm; response remains uncommitted.");
        CancelCellarResponse();
        _cupNeedsManualRetry = true;
        // A missed contact leaves the cup on the table. The next explicit
        // inspection can retry the full motion, never grant the result here.
        ApplyCommittedCellarPoses(_bridge);
    }

    private void ProjectCellarResponseTarget(RuntimeBridge bridge)
    {
        var ready = _responsePhase == CellarResponsePhase.Ready;
        _responseTarget.GlobalPosition = _responseObject.GlobalTransform * CupGripOffset;
        _responseTarget.Prompt = ready ? "Осмотреть чашку на табурете" : "Осмотреть чашку";
        _responseTarget.SetPresentationEnabled(_active && CellarResponseReady && !CellarResponseInProgress
            && !_committing && bridge.PhotoWorldFactObserved(BoxFactId) && !bridge.PhotoWorldFactObserved(ResponseFactId));
    }

    private void RestoreResponseCupParent()
    {
        if (_responseCupParent is not { } parent || !GodotObject.IsInstanceValid(parent)) return;
        if (_responseObject.GetParent() != parent) _responseObject.Reparent(parent, true);
        ((StaticBody3D)_responseObject).CollisionLayer = _active ? _responseCupCollisionLayer : 0u;
    }

    private void CancelCellarResponse()
    {
        _cupLookTime = 0;
        _cupNeedsManualRetry = false;
        _missingBichuraReported = false;
        _responseSession = null;
        _bichuraFinishedClip = null;
        _responsePhase = CellarResponsePhase.Idle;
        if (_bichuraAnimation is { } animation && GodotObject.IsInstanceValid(animation)) animation.Stop();
        if (_bichuraActor is { } actor && GodotObject.IsInstanceValid(actor)) actor.Visible = false;
        if (_responsePoseCaptured && GodotObject.IsInstanceValid(_responseObject) && _responseObject.IsInsideTree())
            RestoreResponseCupParent();
    }

    private void ApplyCommittedCellarPoses(RuntimeBridge? bridge)
    {
        if (!_responsePoseCaptured)
        {
            _responseInitialPose = _responseObject.GlobalTransform;
            _responseCupParent = _responseObject.GetParent<Node3D>();
            _responseCupCollisionLayer = ((StaticBody3D)_responseObject).CollisionLayer;
            _responsePoseCaptured = true;
        }
        if (_responseSession is not null && bridge?.PhotoWorldFactObserved(ResponseFactId) != true)
        {
            if (_responseObject.GetParent() == _bichuraGrip) ((StaticBody3D)_responseObject).CollisionLayer = 0u;
            return;
        }
        RestoreResponseCupParent();
        _responseObject.GlobalTransform = bridge?.PhotoWorldFactObserved(ResponseFactId) == true
            ? _responsePhase == CellarResponsePhase.Ready && ReferenceEquals(_responseSession, bridge.SessionIdentity)
                ? _responsePlacedPose : _responseRest.GlobalTransform
            : _responseInitialPose;
    }
}
