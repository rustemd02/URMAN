using Godot;
using System.Linq;
using System.Threading.Tasks;
using Urman.Core.Narrative;

namespace Urman.Godot;

/// <summary>
/// Projects the committed bank-route interactions onto their real village
/// witnesses. Narrative facts and evidence remain owned by RuntimeBridge.
/// </summary>
public partial class PhotoBankApproachPresence : Node3D
{
    private const string HomeSceneId = "urman.fullgame:scene/pw-home";
    private const string BankSceneId = "urman.fullgame:scene/pw-bank-approach";
    internal const string RiverPhotoEntryInteractionId = "urman.fullgame:interaction/pw-enter-river";
    internal const string CommonPhotoEntryInteractionId = "urman.fullgame:interaction/pw-enter-common";
    internal const string EnterBankInteractionId = "urman.fullgame:interaction/pw-enter-bank-approach";
    internal const string WinterPilesInteractionId = "urman.fullgame:interaction/pw-winter-piles-inspected";
    internal const string VerifyBankInteractionId = "urman.fullgame:interaction/pw-verify-bank-evidence";
    private const string BankReturnInteractionId = "urman.fullgame:interaction/pw-bank-return";
    private const string BankToEpilogueInteractionId = "urman.fullgame:interaction/pw-bank-to-epilogue";
    internal const string LeafWitnessInteractionId = "urman.fullgame:interaction/pw-witness-summer-leaf";
    private const string AlsuLeafInteractionId = "urman.fullgame:interaction/pw-alsu-leaf-talk";
    private const string AlsuBeforeW04InteractionId = "urman.fullgame:interaction/pw-alsu-before-w04-talk";
    private const string WinterPilesFactId = "winter_piles_inspected";
    private const string LeafWitnessFactId = "outside_leaf_witnessed";
    internal const string AlsuLeafDialogueId = "urman.fullgame:dialogue/pw-alsu-leaf";
    internal const string AlsuBeforeW04DialogueId = "urman.fullgame:dialogue/pw-alsu-before-w04";

    private RuntimeBridge? _bridge;
    private object? _returnAttempt;
    private object? _bookResultSession;
    private bool _bookResultRecorded;
    private Node3D? _bankApproach;
    private Node3D? _bankEntryWitness;
    private Node3D? _oldPilesWitness;
    private Node3D? _bankReturnWitness;
    private Node3D? _leafWitness;
    private InteractionTarget? _winterPilesTarget;
    private InteractionTarget? _verifyBankTarget;
    private InteractionTarget? _bankReturnTarget;
    private InteractionTarget? _bankToEpilogueTarget;
    private InteractionTarget? _alsuLeafTarget;
    private InteractionTarget? _alsuBeforeW04Target;
    private InteractionTarget? _enterBankTarget;
    private InteractionTarget? _riverPhotoEntryTarget;
    private InteractionTarget? _commonPhotoEntryTarget;
    private AlsuStreetWalkPresentation? _alsuWalk;
    private bool _bankCollisionsEnabled;
    private bool _markersChecked;
    private bool _warnedMissingMarkers;

    public override void _Ready() => SetProcess(true);

    public override void _Process(double delta)
    {
        if (!TryBindBridge() || !EnsureBankTargets())
        {
            DeactivateBankPresentation();
            return;
        }
        ApplyProjection();
        ProcessLeafWitness(delta);
        UpdateLeafReply(delta);
        ProcessPilesObservation(delta);
    }

    private bool TryBindBridge()
    {
        if (_bridge is { } current && GodotObject.IsInstanceValid(current)) return true;
        _bridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
        if (_bridge is not null)
        {
            _bridge.PlayTimeBoundary += OnPilesPlayTimeBoundary;
            _bridge.RuntimeStateChanged += InvalidateBookResult;
        }
        return _bridge is not null;
    }

    private void InvalidateBookResult() => _bookResultSession = null;

    private bool EnsureBankTargets()
    {
        if (_bankApproach is null || !GodotObject.IsInstanceValid(_bankApproach))
            _bankApproach = GetParent() as Node3D;
        if (_bankApproach is null) return false;

        _oldPilesWitness ??= _bankApproach.GetNodeOrNull<Node3D>("OldPilesWitness");
        _bankReturnWitness ??= _bankApproach.GetNodeOrNull<Node3D>("BankReturnWitness");
        _leafWitness ??= _bankApproach.GetNodeOrNull<Node3D>("LeafWitness");
        var bankEntry = _bankApproach.GetNodeOrNull<Node3D>("BankEntry");
        _bankEntryWitness ??= bankEntry;
        if ((!_markersChecked && (_bankEntryWitness is null || _oldPilesWitness is null || _bankReturnWitness is null
                || _leafWitness is null || bankEntry is null)) && !_warnedMissingMarkers)
        {
            GD.PushWarning("PhotoBankApproachPresence is waiting for BankEntry, OldPilesWitness, BankReturnWitness, and LeafWitness markers.");
            _warnedMissingMarkers = true;
        }
        _markersChecked = _bankEntryWitness is not null && _oldPilesWitness is not null && _bankReturnWitness is not null
            && _leafWitness is not null && bankEntry is not null;

        if (_riverPhotoEntryTarget is null && _bankEntryWitness is { } riverEntry)
            _riverPhotoEntryTarget = CreateTarget("RiverPhotoEntryTarget", RiverPhotoEntryInteractionId,
                "urman.fullgame:text/pw-label-enter-river", riverEntry, .58f, .82f);
        if (_commonPhotoEntryTarget is null && _bankReturnWitness is { } commonEntry)
            _commonPhotoEntryTarget = CreateTarget("CommonPhotoEntryTarget", CommonPhotoEntryInteractionId,
                "urman.fullgame:text/pw-label-enter-common", commonEntry, .58f, .82f);
        if (_enterBankTarget is null && _bankEntryWitness is { } entry)
            _enterBankTarget = CreateTarget("EnterBankApproachTarget", EnterBankInteractionId,
                "urman.fullgame:text/pw-label-enter-bank-approach", entry, .58f, .82f);
        if (_winterPilesTarget is null && _oldPilesWitness is { } piles)
        {
            _winterPilesTarget = CreateTarget("WinterPilesTarget", WinterPilesInteractionId,
                "urman.fullgame:text/pw-label-winter-piles-inspected", piles, .52f, .30f);
            // A navigation anchor only. Looking at the wood supplies the observation.
            if (_winterPilesTarget is { } pilesTarget) pilesTarget.PresentationGate = static () => false;
        }
        if (_verifyBankTarget is null && _oldPilesWitness is { } verifyPiles)
        {
            _verifyBankTarget = CreateTarget("VerifyBankEvidenceTarget", VerifyBankInteractionId,
                "urman.fullgame:text/pw-label-verify-bank-evidence", verifyPiles, .52f, .30f);
            if (_verifyBankTarget is { } verifyTarget)
            {
                verifyTarget.PresentationBeforeDispatch = () =>
                {
                    if (_bridge is not { } bridge || !JournalUi.HasConfirmedBankEvidence(bridge)) return true;
                    OpenBankEvidenceResult();
                    return false;
                };
                verifyTarget.AfterDispatch = () =>
                {
                    OpenBankEvidenceResult();
                    return Task.FromResult(true);
                };
            }
        }
        if (_bankReturnTarget is null && _bankReturnWitness is { } bankReturn)
            _bankReturnTarget = CreateTarget("BankReturnTarget", BankReturnInteractionId,
                "urman.fullgame:text/pw-label-bank-return", bankReturn, .55f, .82f);

        EnsureAlsuTarget();
        EnsureLeafPresentationNodes();
        return _riverPhotoEntryTarget is not null && _commonPhotoEntryTarget is not null
            && _enterBankTarget is not null && _winterPilesTarget is not null && _verifyBankTarget is not null
            && _bankReturnTarget is not null;
    }

    // Both photographs face the water from different spots on the same path.
    internal bool TryGetBankPhotoEntryFrame(bool common, out Node3D stance, out Node3D witness)
    {
        stance = witness = null!;
        if (!IsInsideTree() || IsQueuedForDeletion()
            || (common ? _bankReturnWitness : _bankEntryWitness) is not { } entry || !GodotObject.IsInstanceValid(entry)
            || !entry.IsInsideTree() || entry.IsQueuedForDeletion() || !entry.IsVisibleInTree()
            || _oldPilesWitness is not { } piles || !GodotObject.IsInstanceValid(piles)
            || !piles.IsInsideTree() || piles.IsQueuedForDeletion() || !piles.IsVisibleInTree()
            || entry.GetParent() != _bankApproach || piles.GetParent() != _bankApproach)
            return false;
        stance = entry;
        witness = piles;
        return true;
    }

    private void EnsureAlsuTarget()
    {
        var walk = AlsuStreetWalkPresentation.SessionOwner(GetTree());
        if (!ReferenceEquals(walk, _alsuWalk))
        {
            UpdateAlsuTalkOverride(false);
            _alsuWalk = walk;
        }
        if (walk?.Actor is not { } actor) return;

        if (_alsuLeafTarget is null)
        {
            _alsuLeafTarget = CreateTarget("AlsuLeafTalkTarget", AlsuLeafInteractionId,
                "urman.fullgame:text/pw-label-alsu-leaf-talk", actor, .46f, 1.05f,
                AlsuLeafDialogueId);
            if (_alsuLeafTarget is { } talk) talk.PresentationBeforeDispatch = BeginLeafReply;
        }
        if (_bankToEpilogueTarget is null)
        {
            _bankToEpilogueTarget = CreateTarget("BankToEpilogueTarget", BankToEpilogueInteractionId,
                "urman.fullgame:text/pw-label-bank-to-epilogue", actor, .46f, 1.05f);
            if (_bankToEpilogueTarget is { } departure)
                departure.PresentationBeforeDispatch = () =>
                    AlsuStreetWalkPresentation.SessionOwner(GetTree()) is { PhysicalAccessReady: true } owner
                    && ReferenceEquals(owner, _alsuWalk) && owner.Actor.IsVisibleInTree();
        }
        if (_alsuBeforeW04Target is null)
            _alsuBeforeW04Target = CreateTarget("AlsuBeforeW04TalkTarget", AlsuBeforeW04InteractionId,
                "urman.fullgame:text/pw-label-alsu-before-w04-talk", actor, .46f, 1.05f,
                AlsuBeforeW04DialogueId);
    }

    private InteractionTarget? CreateTarget(
        string name,
        string interactionId,
        string labelTextId,
        Node3D? witness,
        float radius,
        float verticalOffset,
        string dialogueId = "")
    {
        if (witness is null || !GodotObject.IsInstanceValid(witness)) return null;
        var target = new InteractionTarget
        {
            Name = name,
            InteractionId = interactionId,
            Prompt = string.Empty,
            DialogueId = dialogueId,
            CollisionLayer = 4u,
            CollisionMask = 0u
        };
        target.ConfigureRayOnly();
        target.AddChild(new CollisionShape3D
        {
            Name = name + "Ray",
            Shape = witness == _alsuWalk?.Actor
                ? new CapsuleShape3D { Radius = radius, Height = 1.76f }
                : new SphereShape3D { Radius = radius }
        });
        AddChild(target);
        target.GlobalPosition = witness.GlobalPosition + Vector3.Up * verticalOffset;
        target.SetPresentationEnabled(false);
        return target;
    }

    private void OpenBankEvidenceResult()
    {
        if (!IsInsideTree() || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.ActiveSceneId is not (BankSceneId or HomeSceneId) || bridge.CurrentZoneId != "village_day"
            || !JournalUi.HasConfirmedBankEvidence(bridge) || MainMenuUi.AnyUndismissed(GetTree())
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController { ModalOpen: false, VehicleControlled: false })
            return;
        if (GetTree().GetFirstNodeInGroup("journal_ui") is JournalUi journal)
            journal.OpenBankEvidenceResult(bridge);
    }

    internal void LeaveAfterAlsuTalk(RuntimeBridge bridge)
    {
        // The conversation held the interaction layer closed until this reply.
        if (_bridge != bridge || !IsInsideTree() || IsQueuedForDeletion()) return;
        ApplyProjection();
        if (_bankToEpilogueTarget is { IsLiveAvailable: true } target) target.Interact();
    }

    private void ApplyProjection()
    {
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || !GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;

        var route = bridge.CurrentFullGamePhotoWorldRouteProjection();
        var session = bridge.SessionIdentity;
        var villagePhotoWorldRouteActive = bridge.IsPhotoWorldsCampaign
            && string.Equals(bridge.CurrentZoneId, "village_day", System.StringComparison.Ordinal)
            && route is not null && session is not null
            && ReferenceEquals(route.SessionIdentity, session)
            && string.Equals(bridge.ActiveSceneId, route.ActiveSceneId, System.StringComparison.Ordinal)
            && route.ActiveSceneId is HomeSceneId or BankSceneId;
        var homeRouteActive = villagePhotoWorldRouteActive
            && string.Equals(route!.ActiveSceneId, HomeSceneId, System.StringComparison.Ordinal);
        var bankRouteActive = villagePhotoWorldRouteActive
            && string.Equals(route!.ActiveSceneId, BankSceneId, System.StringComparison.Ordinal);
        var player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        var interactionWindowOpen = player is not null
            && !player.ModalOpen && !player.VehicleControlled
            && !MainMenuUi.AnyUndismissed(GetTree());

        if (_bankApproach is { } bankApproach && GodotObject.IsInstanceValid(bankApproach))
            bankApproach.Visible = villagePhotoWorldRouteActive;
        SetBankCollisionLayers(villagePhotoWorldRouteActive);

        var waterCompleted = session is not null && PhotoWorldState.IsWorldCompleted(session.SelectState(), "W02");
        SetTarget(_riverPhotoEntryTarget, bridge, "urman.fullgame:text/pw-label-enter-river",
            homeRouteActive && interactionWindowOpen && !waterCompleted
                && IsInteractionReady(bridge, RiverPhotoEntryInteractionId));
        var commonCompleted = session is not null && PhotoWorldState.IsWorldCompleted(session.SelectState(), "W04");
        if (villagePhotoWorldRouteActive && !bridge.IsPhotoBookProjectionDeferred && !ReferenceEquals(_bookResultSession, session))
        {
            _bookResultRecorded = commonCompleted && PhotoWorldEpiloguePresence.HasRecordedBookResult(bridge);
            _bookResultSession = session;
        }
        var afterEpilogue = commonCompleted && _bookResultRecorded;
        var matched = villagePhotoWorldRouteActive && JournalUi.HasConfirmedBankEvidence(bridge);
        var commonEntryReady = homeRouteActive && interactionWindowOpen && !commonCompleted
            && IsInteractionReady(bridge, CommonPhotoEntryInteractionId);
        SetTarget(_commonPhotoEntryTarget, bridge, "urman.fullgame:text/pw-label-enter-common", commonEntryReady);
        // The two bank witnesses are close enough that their ray spheres overlap.
        // Prefer the unfinished photo only while its real entry is available.
        var inspectPiles = !commonCompleted && !matched && !bridge.PhotoWorldFactObserved(WinterPilesFactId);
        SetTarget(_enterBankTarget, bridge, "urman.fullgame:text/pw-label-enter-bank-approach",
            homeRouteActive && interactionWindowOpen && !commonEntryReady && !afterEpilogue && (inspectPiles || commonCompleted)
                && IsInteractionReady(bridge, EnterBankInteractionId));
        if (_enterBankTarget is { PresentationEnabled: true } enter)
        {
            enter.Prompt = commonCompleted ? "Встретиться с Алсу" : "Рассмотреть старые мостки";
            ProjectPilesEntry(enter, player!, inspectPiles);
        }

        SetTarget(_winterPilesTarget, bridge, "urman.fullgame:text/pw-label-winter-piles-inspected",
            bankRouteActive && interactionWindowOpen && !bridge.PhotoWorldFactObserved(WinterPilesFactId)
                && IsInteractionReady(bridge, WinterPilesInteractionId));
        SetTarget(_verifyBankTarget, bridge, "urman.fullgame:text/pw-label-verify-bank-evidence",
            (bankRouteActive || homeRouteActive && matched && !commonEntryReady && (!commonCompleted || afterEpilogue))
                && interactionWindowOpen && _pilesObservationSession is null
                && IsInteractionReady(bridge, VerifyBankInteractionId));
        if (_verifyBankTarget is { } verifyTarget && matched)
            verifyTarget.Prompt = "Открыть схему мостков";
        // A save from an earlier build may already be back here after the family talk.
        // Keep the walk and the plan available, with the regular exit instead of another goodbye.
        var epilogueReady = bankRouteActive && interactionWindowOpen && !afterEpilogue
            && IsInteractionReady(bridge, BankToEpilogueInteractionId);
        if (!bankRouteActive) _returnAttempt = null;
        var canLeave = bankRouteActive && interactionWindowOpen && !epilogueReady
            && IsInteractionReady(bridge, BankReturnInteractionId);
        SetTarget(_bankReturnTarget, bridge, "urman.fullgame:text/pw-label-bank-return",
            canLeave && (commonCompleted || ReferenceEquals(_returnAttempt, session)));

        var actor = _alsuWalk?.Actor;
        var alsuReady = actor is not null && GodotObject.IsInstanceValid(actor)
            && actor.IsVisibleInTree()
            && _alsuWalk is { PhysicalAccessReady: true };
        var showLeaf = bankRouteActive && commonCompleted && !afterEpilogue
            && !bridge.PhotoWorldFactObserved(LeafWitnessFactId);
        var alsuTalkReady = bankRouteActive && interactionWindowOpen && alsuReady
            && IsInteractionReady(bridge, showLeaf ? LeafWitnessInteractionId : AlsuLeafInteractionId);
        var alsuBeforeW04Available = homeRouteActive && alsuReady
            && IsInteractionReady(bridge, AlsuBeforeW04InteractionId);
        var alsuBeforeW04Ready = alsuBeforeW04Available && interactionWindowOpen;
        if (actor is not null && GodotObject.IsInstanceValid(actor))
        {
            var talkPoint = actor.GlobalPosition + Vector3.Up * 1.05f;
            if (_alsuLeafTarget is { } leafTarget && GodotObject.IsInstanceValid(leafTarget))
                leafTarget.GlobalPosition = talkPoint;
            if (_bankToEpilogueTarget is { } departure && GodotObject.IsInstanceValid(departure))
                departure.GlobalPosition = talkPoint;
            if (_alsuBeforeW04Target is { } beforeTarget && GodotObject.IsInstanceValid(beforeTarget))
                beforeTarget.GlobalPosition = talkPoint;
        }
        if (_alsuLeafTarget is { } talk && IsInstanceValid(talk))
        {
            talk.SetAuthoredBinding(showLeaf ? LeafWitnessInteractionId : AlsuLeafInteractionId,
                bridge.ResolveText("urman.fullgame:text/pw-label-alsu-leaf-talk"), showLeaf ? "" : AlsuLeafDialogueId);
            talk.SetPresentationEnabled(alsuTalkReady);
        }
        SetTarget(_bankToEpilogueTarget, bridge, "urman.fullgame:text/pw-label-bank-to-epilogue",
            epilogueReady && alsuReady);
        SetTarget(_alsuBeforeW04Target, bridge, "urman.fullgame:text/pw-label-alsu-before-w04-talk", alsuBeforeW04Ready);
        UpdateAlsuTalkOverride(bankRouteActive || alsuBeforeW04Available);

        // The bank is part of the village. Release its story context after the
        // comparison or when the player walks away, without moving the player.
        if (canLeave && !commonCompleted && _returnAttempt is null && !_pilesCommitting
            && !bridge.IsPhotoWorldPresentationDeferred && !LeafModalOpen() && !GetTree().Paused
            && player is { IsClimbingLadder: false } && player.IsOnFloor()
            && (matched || (_bankEntryWitness is { } stance
                && player.GlobalPosition.DistanceSquaredTo(stance.GlobalPosition) > 7f * 7f)))
        {
            _returnAttempt = session;
            LeaveBankAsync(bridge);
        }
    }

    private async void LeaveBankAsync(RuntimeBridge bridge)
    {
        try { await bridge.DispatchInteractionAsync(BankReturnInteractionId); }
        catch (System.Exception error) { GD.PushWarning("Leaving the winter bank failed: " + error.Message); }
    }

    private static bool IsInteractionReady(RuntimeBridge bridge, string interactionId) =>
        bridge.IsInteractionAvailable(interactionId) && bridge.CanPhysicallyUseInteraction(interactionId);

    private void SetBankCollisionLayers(bool enabled)
    {
        if (!IsInsideTree() || _bankCollisionsEnabled == enabled) return;
        foreach (var node in GetTree().GetNodesInGroup("photo_bank_approach_collision"))
        {
            if (node is CollisionObject3D collision && GodotObject.IsInstanceValid(collision)
                && _bankApproach is { } owner && GodotObject.IsInstanceValid(owner)
                && owner.IsAncestorOf(collision))
                collision.CollisionLayer = enabled ? 1u : 0u;
        }

        _bankCollisionsEnabled = enabled;
    }

    private void DeactivateBankPresentation()
    {
        CloseLeafReply();
        ResetPilesObservation();
        if (_bankApproach is { } bankApproach && GodotObject.IsInstanceValid(bankApproach))
            bankApproach.Visible = false;
        SetBankCollisionLayers(false);
        foreach (var target in new[]
        {
            _riverPhotoEntryTarget, _commonPhotoEntryTarget, _enterBankTarget, _winterPilesTarget, _verifyBankTarget,
            _bankReturnTarget, _bankToEpilogueTarget, _alsuLeafTarget, _alsuBeforeW04Target
        })
        {
            if (target is { } current && GodotObject.IsInstanceValid(current) && !current.IsQueuedForDeletion())
                current.SetPresentationEnabled(false);
        }
        UpdateAlsuTalkOverride(false);
    }

    private static void SetTarget(InteractionTarget? target, RuntimeBridge bridge, string labelTextId, bool enabled)
    {
        if (target is null || !GodotObject.IsInstanceValid(target) || target.IsQueuedForDeletion()) return;
        target.Prompt = bridge.ResolveText(labelTextId);
        target.SetPresentationEnabled(enabled);
    }

    private void UpdateAlsuTalkOverride(bool active)
    {
        if (_alsuWalk is { } walk && GodotObject.IsInstanceValid(walk))
            walk.SetPhotoRouteTalkOverride(active);
    }

    public override void _ExitTree()
    {
        DeactivateBankPresentation();
        if (_bridge is { } bridge && GodotObject.IsInstanceValid(bridge))
        {
            bridge.PlayTimeBoundary -= OnPilesPlayTimeBoundary;
            bridge.RuntimeStateChanged -= InvalidateBookResult;
        }
        _bookResultSession = null;
        _bridge = null;
    }
}
