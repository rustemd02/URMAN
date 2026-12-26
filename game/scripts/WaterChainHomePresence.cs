using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using Urman.Core.Narrative;

namespace Urman.Godot;

/// <summary>
/// The home side of the water print chain. Exactly one affordance stays live
/// at the family table and one at әби, so the envelope, the place name, the
/// permission, the mounted page and the open print never shadow each other on
/// the interaction ray. Facts, photo state and scene routing remain authored;
/// this owner only projects them onto the physical props.
/// </summary>
internal partial class WaterChainHomePresence : Node3D
{
    internal InteractionTarget SourceTarget = null!;
    internal InteractionTarget RiverEntryTarget = null!;
    internal InteractionTarget TalkTarget = null!;
    internal InteractionTarget PermissionTarget = null!;
    internal InteractionTarget CommonFilePermissionTarget = null!;
    internal InteractionTarget HomeReturnTarget = null!;
    internal InteractionTarget HousePhotoSourceTarget = null!;
    internal InteractionTarget HousePhotoPermissionTarget = null!;
    internal InteractionTarget? TeaTarget;
    internal Node3D? Print;
    internal Node3D? HousePhotoEnvelope;
    internal Node3D? HousePhotoPrint;
    internal InteractionTarget? FamilyBoxSourceTarget;
    internal InteractionTarget? FamilyBoxPermissionTarget;
    internal InteractionTarget? CellarPhotoSourceTarget;
    internal InteractionTarget? CellarPhotoPermissionTarget;
    internal Node3D? FamilyBoxLid;
    internal Node3D? HandPhotoCard;
    internal Node3D? CellarPhotoCard;
    internal Node3D? PhotographerPhotoCard;
    internal float PrintInLocalZ = .024f;
    internal float PrintOutLocalZ = .085f;
    internal float CellarPhotoInLocalZ = .055f;
    internal float CellarPhotoOutLocalZ = .17f;

    private RuntimeBridge? _bridge;
    private object? _projectedSession;
    private Func<bool>? _originalInspection;
    private (float Goal, Tween? Tween)? _waterPrintMotion;
    private (float Goal, Tween? Tween)? _housePrintMotion;
    private (float Goal, Tween? Tween)? _familyLidMotion;
    private (float Goal, Tween? Tween)? _cellarCardMotion;
    private InteractionTarget? _housePhotoEntryTarget;
    private InteractionTarget? _forestPhotoEntryTarget;
    private bool _canReopenForestPrint;

    public override void _Ready() => SetProcess(true);

    public override void _Process(double delta)
    {
        if (_bridge is null && !TryBindBridge())
            return;
        // The zone's own targets capture their ray layer in _Ready; the first
        // presentation pass waits for that so no window is written too early.
        if (!IsReady(SourceTarget) || !IsReady(RiverEntryTarget) || !IsReady(TalkTarget)
            || !IsReady(PermissionTarget) || !IsReady(CommonFilePermissionTarget)
            || !IsReady(HomeReturnTarget) || !IsReady(HousePhotoSourceTarget)
            || !IsReady(HousePhotoPermissionTarget)
            || (FamilyBoxSourceTarget is { } familyBoxSource && !IsReady(familyBoxSource))
            || (FamilyBoxPermissionTarget is { } familyBoxPermission && !IsReady(familyBoxPermission))
            || (CellarPhotoSourceTarget is { } cellarPhotoSource && !IsReady(cellarPhotoSource))
            || (CellarPhotoPermissionTarget is { } cellarPhotoPermission && !IsReady(cellarPhotoPermission))
            || (TeaTarget is { } tea && !IsReady(tea)))
            return;

        // Only a committed search opens the original. Projecting the same
        // saved facts on Continue restores the table without opening a reader.
        SourceTarget.AfterDispatch = () => Task.FromResult(InspectOriginal(
            SourceTarget, "P-WATER", "water_photo_found", "Снимок у мостков"));
        HousePhotoSourceTarget.AfterDispatch = () => Task.FromResult(InspectOriginal(
            HousePhotoSourceTarget, "P-HOUSE", "house_print_found", "Снимок семейного двора"));
        Apply();
        SetProcess(false);
    }

    private bool InspectOriginal(InteractionTarget source, string photoId, string fact, string title)
    {
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.SessionIdentity is not { } session || !IsInsideTree()
            || GetTree().GetFirstNodeInGroup("document_ui") is not DocumentUi reader
            || JournalUi.PhotoBookFrontTexture(photoId) is not { } front) return false;

        // The successful search just retired its ray. Permission to take
        // a copy is a separate conversation, with no action in this reader.
        Func<bool> current = () => source.IsPresentationCurrent(bridge, session)
            && bridge.ActiveSceneId == "urman.fullgame:scene/pw-home"
            && bridge.CurrentZoneId == "house_old_pc" && bridge.PhotoWorldFactObserved(fact);
        void AfterYardPrint()
        {
            if (!current() || JournalUi.CurrentPlayerMission(bridge)?.Id != "house-permission"
                || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player) return;
            // Like a greeting, this thought ends as soon as the conversation starts.
            player.ShowRemark("Айдар", "Крыльцо узнаю. А откуда снимали? Попрошу у әби копию.", greeting: true);
        }
        var description = photoId == "P-WATER"
            ? "Двое детей сидят на краю мостков. Дальше, среди камышей, на трёх сваях осталась одна доска."
            : "Под деревом стоит стул. За ним крыльцо и открытая дверь. Справа от двери — окно с голубыми ставнями.";
        if (!reader.OpenSourcePhotoInspection(bridge, photoId, front.ResourcePath,
                title, description, current,
                onDismissed: source == HousePhotoSourceTarget ? AfterYardPrint : null)) return false;
        _originalInspection = current;
        return true;
    }

    private static bool IsReady(InteractionTarget target) =>
        GodotObject.IsInstanceValid(target) && target.IsNodeReady();

    private bool TryBindBridge()
    {
        if (!IsInsideTree()
            || GetTree().GetFirstNodeInGroup("runtime_bridge") is not RuntimeBridge bridge)
            return false;

        _bridge = bridge;
        bridge.RuntimeStateChanged += Apply;
        return true;
    }

    private void Apply()
    {
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || !IsInsideTree() || !GodotObject.IsInstanceValid(this))
            return;

        var bookReceived = bridge.CanInspectReceivedPhotoBook;
        var told = bridge.PhotoWorldFactObserved("home_water_place_told");
        var found = bridge.PhotoWorldFactObserved("water_photo_found");
        var photos = bridge.PhotoBookPhotos();
        var water = photos.FirstOrDefault(photo => photo.PhotoId == "P-WATER");
        var acquired = water is not null;
        var mountedAndRead = water is { Mounted: true, BackRead: true };
        var fileFound = bridge.PhotoWorldFactObserved("common_marat_file_found");
        var commonAcquired = photos.Any(photo => photo.PhotoId == "P-COMMON");
        var firstHomeTalk = bridge.PhotoWorldFactObserved("first_world_home_talk");
        var housePrintFound = bridge.PhotoWorldFactObserved("house_print_found");
        var housePhoto = photos.FirstOrDefault(photo => photo.PhotoId == "P-HOUSE");
        var houseAcquired = housePhoto is not null;
        var handAcquired = photos.Any(photo => photo.PhotoId == "S-HAND");
        var cellarFound = bridge.PhotoWorldFactObserved("cellar_photo_found");
        var cellarAcquired = photos.Any(photo => photo.PhotoId == "P-CELLAR");
        var familyBoxOpened = bridge.PhotoWorldFactObserved("family_box_opened");
        const string photographerSourceId = "urman.fullgame:interaction/pw-photographer-photo-source";
        const string photographerPermissionId = "urman.fullgame:interaction/pw-photographer-photo-permission";
        const string photographerVerifyId = "urman.fullgame:interaction/pw-verify-photographer-evidence";
        var homeActive = bridge.ActiveSceneId == "urman.fullgame:scene/pw-home";
        var initialPhotoPending = JournalUi.InitialHomePhotoTaskPending(bridge);
        var initialPhotoTalkLive = homeActive && initialPhotoPending
            && bridge.IsInteractionAvailable(JournalUi.InitialPhotoTalkId);
        var photographerFound = bridge.PhotoWorldFactObserved("photographer_copy_found");
        var photographerPhoto = photos.FirstOrDefault(photo => photo.PhotoId == "S-PHOTOGRAPHER");
        var photographerAcquired = photographerPhoto is not null;
        var photographerCaptionRead = photographerPhoto is { BackRead: true };
        var photographerAuthorConversation = bridge.PhotoWorldFactObserved("golsina_author_conversation");
        var photographerVerified = bridge.SessionIdentity is { } photographerSession
            && PhotoWorldState.EvaluateCondition(JsonSerializer.SerializeToElement(new
            {
                op = "photoworlds.evidence.confirmed", evidenceId = "E-PHOTOGRAPHER-OUTSIDE"
            }), photographerSession.SelectState());
        var photographerSourceLive = homeActive && !photographerFound
            && bridge.IsInteractionAvailable(photographerSourceId);
        var photographerVerifyLive = homeActive && !photographerVerified
            && bridge.IsInteractionAvailable(photographerVerifyId);
        const string photographerAuthorInteractionId = "urman.fullgame:interaction/pw-gulsina-author-talk";
        var photographerAuthorAvailable = !photographerAuthorConversation
            && bridge.IsInteractionAvailable(photographerAuthorInteractionId);
        const string houseNoteComparisonInteractionId = "urman.fullgame:interaction/pw-house-note-comparison";
        var houseNoteComparisonAvailable = homeActive
            && !bridge.PhotoWorldFactObserved("house_note_comparison_recorded")
            && bridge.IsInteractionAvailable(houseNoteComparisonInteractionId);

        // Both completed first-world results reuse the first return's authored
        // talk target; JournalUi owns the shared saved-state predicates.
        var forestHomeResultLive = homeActive && JournalUi.ForestHomeResultPending(bridge);
        var waterHomeResultLive = homeActive && JournalUi.WaterHomeResultPending(bridge);
        var homeReturnLive = homeActive && bookReceived
            && (!firstHomeTalk || forestHomeResultLive || waterHomeResultLive)
            && bridge.IsInteractionAvailable(HomeReturnTarget.InteractionId);
        var housePermissionLive = bookReceived && firstHomeTalk && !homeReturnLive && housePrintFound && !houseAcquired
            && bridge.IsInteractionAvailable(HousePhotoPermissionTarget.InteractionId);
        var filePermissionLive = fileFound && !commonAcquired && !homeReturnLive && !housePermissionLive;
        var permissionLive = bookReceived && told && found && !acquired && !homeReturnLive && !housePermissionLive;
        var photographerWorldComplete = bridge.SessionIdentity is { } photographerWorldSession
            && PhotoWorldState.IsWorldCompleted(photographerWorldSession.SelectState(), "W03");
        var photographerPermissionAvailable = photographerFound && !photographerAcquired
            && bridge.IsInteractionAvailable(photographerPermissionId);
        var photographerCanTakeHomeTalk = homeActive && photographerWorldComplete && !photographerVerified
            && !told && !found && water is null
            && !homeReturnLive && !housePermissionLive && !permissionLive && !filePermissionLive
            && (photographerPermissionAvailable || photographerAuthorAvailable);
        var canAskAboutWater = bridge.IsInteractionAvailable(TalkTarget.InteractionId);
        var talkLive = bookReceived && !told && canAskAboutWater && !homeReturnLive && !housePermissionLive
            && !photographerCanTakeHomeTalk && !initialPhotoPending;
        // Keep water-first saves playable. The earned place name or the live
        // conversation opens the envelope, independently of W01 completion.
        var sourceLive = bookReceived && !found && (told || canAskAboutWater);
        // Unfinished visits begin at the real bank. Only the completed world
        // keeps its home convenience; acquisition and permission stay here.
        var waterCompleted = bridge.SessionIdentity is { } session
            && PhotoWorldState.IsWorldCompleted(session.SelectState(), "W02");
        var riverLive = told && mountedAndRead && waterCompleted;
        // The family file question only exists once the file was found on the
        // PC and the family copy is not saved yet.
        var houseSourceLive = bookReceived && firstHomeTalk && !housePrintFound
            && bridge.IsInteractionAvailable(HousePhotoSourceTarget.InteractionId);

        var otherHomeWindowLive = homeReturnLive || housePermissionLive || talkLive
            || permissionLive || filePermissionLive;
        var houseNoteComparisonLive = houseNoteComparisonAvailable && !otherHomeWindowLive;
        // W03 may precede W02. Its album questions must not hide an unfinished
        // main-route conversation at the same NPC anchor.
        var photographerPermissionLive = homeActive && !otherHomeWindowLive
            && photographerFound && !photographerAcquired
            && bridge.IsInteractionAvailable(photographerPermissionId);
        var photographerAuthorLive = homeActive && !otherHomeWindowLive
            && !houseNoteComparisonLive && photographerAuthorAvailable;
        var photographerWindowLive = photographerSourceLive || photographerPermissionLive
            || houseNoteComparisonLive || photographerAuthorLive || photographerVerifyLive;
        var cellarHomeActive = homeActive && !photographerWindowLive;
        var familyBoxSourceLive = cellarHomeActive && bookReceived && !familyBoxOpened
            && FamilyBoxSourceTarget is not null
            && bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-family-box-source");
        var familyBoxPermissionLive = cellarHomeActive && bookReceived && familyBoxOpened
            && !handAcquired && !otherHomeWindowLive
            && FamilyBoxPermissionTarget is not null
            && bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-family-box-permission");
        var cellarPhotoSourceLive = cellarHomeActive && bookReceived && handAcquired && !cellarFound
            && CellarPhotoSourceTarget is { } cellarSource
            && bridge.IsInteractionAvailable(cellarSource.InteractionId);
        var cellarPhotoPermissionLive = cellarHomeActive && bookReceived && cellarFound && !cellarAcquired
            && !otherHomeWindowLive
            && CellarPhotoPermissionTarget is { } cellarPermission
            && bridge.IsInteractionAvailable(cellarPermission.InteractionId);

        HomeReturnTarget.Prompt = forestHomeResultLive
            ? bridge.ToldFamilyAboutForest ? "Дослушать әби"
                : bridge.HasForestFieldPrint ? "Показать снимок Шурале" : "Рассказать әби о Шурале"
            : waterHomeResultLive && bridge.ToldFamilyAboutWater
                ? "Дослушать әби"
                : bridge.ResolveText("urman.fullgame:text/pw-label-first-world-home-talk");
        HousePhotoSourceTarget.Prompt = bridge.ResolveText("urman.fullgame:text/pw-label-house-photo-source");
        HousePhotoPermissionTarget.Prompt = bridge.ResolveText("urman.fullgame:text/pw-label-house-photo-permission");
        if (FamilyBoxSourceTarget is { } familySourceTarget)
        {
            var interactionId = photographerSourceLive ? photographerSourceId
                : photographerVerifyLive ? photographerVerifyId
                : "urman.fullgame:interaction/pw-family-box-source";
            var labelId = photographerSourceLive ? "pw-label-photographer-photo-source"
                : photographerVerifyLive ? "pw-label-verify-photographer-evidence"
                : "pw-label-family-box-source";
            familySourceTarget.SetAuthoredBinding(interactionId,
                bridge.ResolveText("urman.fullgame:text/" + labelId), string.Empty);
            familySourceTarget.SetPresentationEnabled(familyBoxSourceLive || photographerSourceLive || photographerVerifyLive);
        }
        if (FamilyBoxPermissionTarget is { } familyPermissionTarget)
        {
            familyPermissionTarget.SetAuthoredBinding(photographerPermissionLive ? photographerPermissionId
                    : "urman.fullgame:interaction/pw-family-box-permission",
                bridge.ResolveText(photographerPermissionLive ? "urman.fullgame:text/pw-label-photographer-photo-permission"
                    : "urman.fullgame:text/pw-label-family-box-permission"), string.Empty);
            familyPermissionTarget.SetPresentationEnabled(familyBoxPermissionLive || photographerPermissionLive);
        }
        if (CellarPhotoSourceTarget is { } cellarSourceTarget)
        {
            cellarSourceTarget.Prompt = bridge.ResolveText("urman.fullgame:text/pw-label-cellar-photo-source");
            cellarSourceTarget.SetPresentationEnabled(cellarPhotoSourceLive);
        }
        if (CellarPhotoPermissionTarget is { } cellarPermissionTarget)
        {
            cellarPermissionTarget.Prompt = bridge.ResolveText("urman.fullgame:text/pw-label-cellar-photo-permission");
            cellarPermissionTarget.SetPresentationEnabled(cellarPhotoPermissionLive);
        }
        HomeReturnTarget.SetPresentationEnabled(homeReturnLive);
        TalkTarget.SetPresentationEnabled(talkLive);
        PermissionTarget.SetPresentationEnabled(permissionLive);
        CommonFilePermissionTarget.SetPresentationEnabled(filePermissionLive);
        SourceTarget.SetPresentationEnabled(sourceLive);
        RiverEntryTarget.SetPresentationEnabled(riverLive);
        if (_forestPhotoEntryTarget is null || !GodotObject.IsInstanceValid(_forestPhotoEntryTarget))
        {
            _forestPhotoEntryTarget = SourceTarget.GetParent()?.GetNodeOrNull<InteractionTarget>("PhotoWorldForestEntryTarget");
            if (_forestPhotoEntryTarget is { } forestEntry)
            {
                // Reread the actual print after closing the handoff reader.
                // Only the book's entry button can start a visit.
                forestEntry.PresentationRepeatAvailable = () => _canReopenForestPrint;
                forestEntry.PresentationRepeat = () => _bridge?.TryOpenPhotoBookAtEntry(forestEntry.InteractionId);
            }
        }
        _canReopenForestPrint = homeActive && bridge.CurrentZoneId == "house_old_pc" && bookReceived
            && photos.Any(photo => photo.PhotoId == "P-FOREST" && (!photo.BackRead || !photo.Mounted));
        _forestPhotoEntryTarget?.SetPresentationEnabled(_canReopenForestPrint
            || bridge.IsInteractionAvailable(RuntimeBridge.PhotoBookForestEntryInteractionId));
        if (_housePhotoEntryTarget is null || !GodotObject.IsInstanceValid(_housePhotoEntryTarget))
            _housePhotoEntryTarget = SourceTarget.GetParent()?.GetNodeOrNull<InteractionTarget>("HousePhotoEntryTarget");
        _housePhotoEntryTarget?.SetPresentationEnabled(housePhoto is { Mounted: true, WorldCompleted: true });
        HousePhotoSourceTarget.SetPresentationEnabled(houseSourceLive);
        HousePhotoPermissionTarget.SetPresentationEnabled(housePermissionLive);
        // әби keeps her greeting whenever the chain is not asking a question.
        var teaLive = !bookReceived || (!homeReturnLive && !talkLive
            && !permissionLive && !filePermissionLive && !housePermissionLive
            && !familyBoxPermissionLive && !cellarPhotoPermissionLive);
        if (TeaTarget is { } teaTarget)
        {
            // The same physical NPC owns the tea greeting and earned photo conversations.
            teaTarget.SetAuthoredBinding(
                initialPhotoTalkLive ? JournalUi.InitialPhotoTalkId
                    : houseNoteComparisonLive ? houseNoteComparisonInteractionId
                    : photographerAuthorLive ? photographerAuthorInteractionId : "urman.fullgame:interaction/pw-arrival-tea-talk",
                initialPhotoTalkLive ? "Показать надпись"
                    : houseNoteComparisonLive ? bridge.ResolveText("urman.fullgame:text/pw-label-house-note-comparison")
                    : photographerAuthorLive ? bridge.ResolveText("urman.fullgame:text/pw-label-gulsina-author-talk")
                    : "Поздороваться с әби",
                initialPhotoTalkLive ? "urman.fullgame:dialogue/pw-home-forest-print"
                    : houseNoteComparisonLive ? "urman.fullgame:dialogue/pw-house-note-comparison"
                    : photographerAuthorLive ? "urman.fullgame:dialogue/pw-gulsina-author"
                    : "urman.fullgame:dialogue/pw-arrival-tea");
            teaTarget.SetPresentationEnabled(initialPhotoTalkLive || houseNoteComparisonLive
                || photographerAuthorLive || (!photographerWindowLive && teaLive));
        }

        if (HousePhotoEnvelope is { } houseEnvelope)
            houseEnvelope.Visible = bridge.ActiveSceneId == "urman.fullgame:scene/pw-home"
                && bookReceived && firstHomeTalk;

        var projectionSession = bridge.SessionIdentity;
        var animate = homeActive && bridge.CurrentZoneId == "house_old_pc"
            && !bridge.IsPhotoBookProjectionDeferred && projectionSession is not null
            && ReferenceEquals(projectionSession, _projectedSession);
        if (!ReferenceEquals(projectionSession, _projectedSession)) _originalInspection = null;
        _projectedSession = projectionSession;

        if (Print is { } print)
            ProjectOriginal(print, found || acquired, water is { BackRead: true }, animate, ref _waterPrintMotion);

        if (HousePhotoPrint is { } housePrint)
            ProjectOriginal(housePrint, housePrintFound || houseAcquired, housePhoto is { BackRead: true },
                animate, ref _housePrintMotion);

        if (FamilyBoxLid is { } familyLid)
            ProjectMotion(familyLid, "rotation_degrees:x", familyLid.RotationDegrees.X,
                familyBoxOpened || photographerFound ? -105f : 0f, .7, animate, ref _familyLidMotion);

        if (HandPhotoCard is { } handCard)
            handCard.Visible = cellarHomeActive && handAcquired;

        if (CellarPhotoCard is { } cellarCard)
        {
            cellarCard.Visible = cellarHomeActive && handAcquired;
            ProjectMotion(cellarCard, "position:z", cellarCard.Position.Z,
                cellarFound || cellarAcquired ? CellarPhotoOutLocalZ : CellarPhotoInLocalZ, .9, animate, ref _cellarCardMotion);
        }

        if (PhotographerPhotoCard is { } photographerCard)
        {
            photographerCard.Visible = homeActive && photographerFound;
            if (photographerCard.GetNodeOrNull<MeshInstance3D>("PhotoBack") is { } photographerBack)
                photographerBack.Visible = photographerCaptionRead;
        }
    }

    private void ProjectOriginal(Node3D print, bool found, bool backRead, bool animate,
        ref (float Goal, Tween? Tween)? motion)
    {
        if (print.GetNodeOrNull<MeshInstance3D>("PrintFront") is { } front) front.Visible = found;
        if (print.GetNodeOrNull<MeshInstance3D>("PrintBack") is { } back) back.Visible = backRead;
        ProjectMotion(print, "position:z", print.Position.Z, found ? PrintOutLocalZ : PrintInLocalZ,
            .9, animate, ref motion);
    }

    private void ProjectMotion(Node3D prop, string property, float current, float goal, double seconds,
        bool animate, ref (float Goal, Tween? Tween)? motion)
    {
        var atGoal = Mathf.IsEqualApprox(current, goal);
        if (motion is { } previous && previous.Goal == goal && (animate || atGoal)) return;
        motion?.Tween?.Kill();
        if (!animate || atGoal)
        {
            prop.SetIndexed(property, goal);
            motion = (goal, null);
            return;
        }

        var tween = CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tween.TweenProperty(prop, property, goal, seconds);
        motion = (goal, tween);
    }

    public override void _ExitTree()
    {
        if (_originalInspection is { } current)
            (GetTree().GetFirstNodeInGroup("document_ui") as DocumentUi)?.CloseSourcePhotoInspection(current);
        _originalInspection = null;
        if (GodotObject.IsInstanceValid(SourceTarget)) SourceTarget.AfterDispatch = null;
        if (GodotObject.IsInstanceValid(HousePhotoSourceTarget)) HousePhotoSourceTarget.AfterDispatch = null;
        if (_bridge is { } bridge && GodotObject.IsInstanceValid(bridge))
            bridge.RuntimeStateChanged -= Apply;
        _bridge = null;
    }
}
