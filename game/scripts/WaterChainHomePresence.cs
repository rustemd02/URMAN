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
    internal const string PhotographerAuthorId = "urman.fullgame:interaction/pw-gulsina-author-talk";
    internal const string PhotographerVerifyId = "urman.fullgame:interaction/pw-verify-photographer-evidence";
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

    private bool InspectOriginal(InteractionTarget source, string photoId, string fact, string title,
        bool compareCourtyard = false)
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
            if (!current() || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player) return;
            var next = JournalUi.CurrentPlayerMission(bridge)?.Id;
            if (compareCourtyard && next == "bank-source")
                player.ShowRemark("Айдар", "А как зимой узнать, те ли это сваи? Может, у бабая в сельсовете схема осталась?", greeting: true);
            else if (!compareCourtyard && next == "house-permission")
                player.ShowRemark("Айдар", "Зачем стул под яблоню вынесли?", greeting: true);
        }
        var description = photoId switch
        {
            "P-WATER" => "Двое детей сидят на краю мостков. Дальше, среди камышей, на трёх сваях осталась одна доска.",
            "S-PHOTOGRAPHER" => RuntimeBridge.PhotographerWindowDescription,
            "S-HAND" => "Чьи-то руки сдвигают коробку. На снимке сеней у крышки отбит тот же угол.",
            _ => "Под деревом стоит стул. За ним крыльцо и открытая дверь. Справа от двери — окно с голубыми ставнями."
        };
        DocumentImageContent? comparison = null;
        string? signature = null;
        if (compareCourtyard)
        {
            var print = bridge.PhotoBookPhotos().FirstOrDefault(photo => photo.PhotoId == photoId);
            if (print is not { BackRead: true } || JournalUi.PhotoBookBackTexture(print) is null
                || JournalUi.PhotoBookFrontTexture("P-HOUSE") is not { } yard) return false;
            comparison = new("P-HOUSE", yard.ResourcePath, "Семейный двор");
            signature = print.BackTextRu;
            description += " На обороте — «" + signature + "»";
        }
        else if (photoId == "S-HAND" && JournalUi.PhotoBookFrontTexture("P-CELLAR") is { } hall)
        {
            comparison = new("P-CELLAR", hall.ResourcePath, "Перед уборкой");
            signature = "Руки за столом";
        }
        if (!reader.OpenSourcePhotoInspection(bridge, photoId, front.ResourcePath,
                title, description, current, comparison: comparison, comparisonCaption: signature,
                onDismissed: compareCourtyard || source == HousePhotoSourceTarget ? AfterYardPrint : null)) return false;
        _originalInspection = current;
        return true;
    }

    // Both prints lie in the same box and both permissions belong to Gulsina.
    // Keep each authored action resumable if a checkpoint splits the pair.
    private async Task<bool> PresentFamilyPairAsync(InteractionTarget source, bool takeCopies)
    {
        var second = takeCopies ? CellarPhotoPermissionTarget : CellarPhotoSourceTarget;
        if (_bridge is not { CurrentZoneId: "house_old_pc" } bridge || bridge.SessionIdentity is not { } session
            || second is null || !source.IsPresentationCurrent(bridge, session)) return false;
        if (source != second)
        {
            // The state change can still be queued when a fast checkpoint finishes.
            if (!second.IsLiveAvailable) Apply();
            if (!second.PresentationEnabled || !bridge.IsInteractionAvailable(second.InteractionId)
                || !await bridge.DispatchInteractionAsync(second.InteractionId)
                || !source.IsPresentationCurrent(bridge, session) || bridge.CurrentZoneId != "house_old_pc") return false;
        }
        if (GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController { ModalOpen: false }
            || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }) return false;
        if (!takeCopies)
            return InspectOriginal(source, "S-HAND", "cellar_photo_found", "Снимки из ящика");
        if (!bridge.PhotoBookPhotos().Any(p => p.PhotoId == "P-CELLAR")) return false;
        (GetTree().GetFirstNodeInGroup("journal_ui") as JournalUi)?.OpenPhotoBook(bridge, "P-CELLAR");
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
            && bridge.IsInteractionAvailable(PhotographerVerifyId);
        var photographerAuthorAvailable = !photographerAuthorConversation
            && bridge.IsInteractionAvailable(PhotographerAuthorId);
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
        // Opening both envelopes must not make a courtyard copy a prerequisite for the river.
        var housePermissionLive = bookReceived && firstHomeTalk && !homeReturnLive && housePrintFound && !houseAcquired
            && (!found || acquired)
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
            && (photographerPermissionAvailable || photographerAuthorAvailable || photographerVerifyLive);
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
        // W03 may precede W02. Its album questions must not hide an unfinished
        // main-route conversation at the same NPC anchor.
        var photographerPermissionLive = homeActive && !otherHomeWindowLive && photographerPermissionAvailable;
        var photographerAuthorLive = homeActive && !otherHomeWindowLive
            && !photographerPermissionLive && photographerAuthorAvailable;
        // On Continue after her answer both prints are still with Gulsina.
        var compareAtTable = photographerVerifyLive && !otherHomeWindowLive && TeaTarget is not null;
        var photographerWindowLive = photographerSourceLive || photographerPermissionLive
            || photographerAuthorLive || photographerVerifyLive;
        var cellarHomeActive = homeActive && !photographerWindowLive;
        var familyBoxSourceLive = cellarHomeActive && bookReceived && !familyBoxOpened
            && FamilyBoxSourceTarget is not null
            && bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-family-box-source");
        var familyBoxPermissionLive = cellarHomeActive && bookReceived && familyBoxOpened && cellarFound
            && !handAcquired && !otherHomeWindowLive
            && FamilyBoxPermissionTarget is not null
            && bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-family-box-permission");
        var cellarPhotoSourceLive = cellarHomeActive && bookReceived && familyBoxOpened && !cellarFound
            && CellarPhotoSourceTarget is { } cellarSource
            && bridge.IsInteractionAvailable(cellarSource.InteractionId);
        var cellarPhotoPermissionLive = cellarHomeActive && bookReceived && handAcquired && cellarFound && !cellarAcquired
            && !otherHomeWindowLive
            && CellarPhotoPermissionTarget is { } cellarPermission
            && bridge.IsInteractionAvailable(cellarPermission.InteractionId);

        var houseNoteComparisonLive = photographerVerified && houseNoteComparisonAvailable
            && !otherHomeWindowLive && !familyBoxPermissionLive && !cellarPhotoPermissionLive;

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
            var compare = photographerVerifyLive && !compareAtTable;
            var interactionId = photographerSourceLive ? photographerSourceId
                : compare ? PhotographerVerifyId : "urman.fullgame:interaction/pw-family-box-source";
            var prompt = photographerSourceLive ? (familyBoxOpened ? "Посмотреть, что под снимками" : "Открыть шкатулку")
                : compare ? "Сравнить два снимка"
                : photographerFound ? "Рассмотреть остальные снимки"
                : bridge.ResolveText("urman.fullgame:text/pw-label-family-box-source");
            familySourceTarget.SetAuthoredBinding(interactionId, prompt, string.Empty);
            familySourceTarget.AfterDispatch = photographerSourceLive || compare
                ? () => Task.FromResult(InspectOriginal(familySourceTarget, "S-PHOTOGRAPHER", "photographer_copy_found",
                    compare ? "У того же окна" : "Снимок из шкатулки", compare))
                : () => PresentFamilyPairAsync(familySourceTarget, takeCopies: false);
            familySourceTarget.SetPresentationEnabled(familyBoxSourceLive || photographerSourceLive || compare);
        }
        if (FamilyBoxPermissionTarget is { } familyPermissionTarget)
        {
            familyPermissionTarget.SetAuthoredBinding(photographerPermissionLive ? photographerPermissionId
                    : "urman.fullgame:interaction/pw-family-box-permission",
                bridge.ResolveText(photographerPermissionLive ? "urman.fullgame:text/pw-label-photographer-photo-permission"
                    : "urman.fullgame:text/pw-label-family-box-permission"), string.Empty);
            familyPermissionTarget.AfterDispatch = photographerPermissionLive ? () =>
            {
                if (bridge.CurrentZoneId == "house_old_pc" && bridge.PhotoBookPhotos().Any(p => p.PhotoId == "S-PHOTOGRAPHER"))
                    (GetTree().GetFirstNodeInGroup("journal_ui") as JournalUi)?.OpenPhotoBook(bridge, "S-PHOTOGRAPHER", physicalOpen: true);
                return Task.FromResult(true);
            } : () => PresentFamilyPairAsync(familyPermissionTarget, takeCopies: true);
            familyPermissionTarget.SetPresentationEnabled(familyBoxPermissionLive || photographerPermissionLive);
        }
        if (CellarPhotoSourceTarget is { } cellarSourceTarget)
        {
            cellarSourceTarget.Prompt = bridge.ResolveText("urman.fullgame:text/pw-label-cellar-photo-source");
            cellarSourceTarget.AfterDispatch = () => PresentFamilyPairAsync(cellarSourceTarget, takeCopies: false);
            cellarSourceTarget.SetPresentationEnabled(cellarPhotoSourceLive);
        }
        if (CellarPhotoPermissionTarget is { } cellarPermissionTarget)
        {
            cellarPermissionTarget.Prompt = bridge.ResolveText("urman.fullgame:text/pw-label-cellar-photo-permission");
            cellarPermissionTarget.AfterDispatch = () => PresentFamilyPairAsync(cellarPermissionTarget, takeCopies: true);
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
                    : compareAtTable ? PhotographerVerifyId
                    : houseNoteComparisonLive ? houseNoteComparisonInteractionId
                    : photographerAuthorLive ? PhotographerAuthorId : "urman.fullgame:interaction/pw-arrival-tea-talk",
                initialPhotoTalkLive ? "Показать надпись"
                    : compareAtTable ? "Положить снимки рядом"
                    : houseNoteComparisonLive ? "Спросить про букву на раме"
                    : photographerAuthorLive ? "Для кого стоял стул?"
                    : "Поздороваться с әби",
                initialPhotoTalkLive ? "urman.fullgame:dialogue/pw-home-forest-print"
                    : compareAtTable ? string.Empty
                    : houseNoteComparisonLive ? "urman.fullgame:dialogue/pw-house-note-comparison"
                    : photographerAuthorLive ? "urman.fullgame:dialogue/pw-gulsina-author"
                    : "urman.fullgame:dialogue/pw-arrival-tea");
            teaTarget.AfterDispatch = compareAtTable
                ? () => Task.FromResult(InspectOriginal(teaTarget, "S-PHOTOGRAPHER", "photographer_copy_found",
                    "Под яблоней", compareCourtyard: true)) : null;
            teaTarget.SetPresentationEnabled(initialPhotoTalkLive || compareAtTable || houseNoteComparisonLive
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
            handCard.Visible = cellarHomeActive && familyBoxOpened;

        if (CellarPhotoCard is { } cellarCard)
        {
            cellarCard.Visible = cellarHomeActive && familyBoxOpened;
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
        if (FamilyBoxSourceTarget is { } box && GodotObject.IsInstanceValid(box)) box.AfterDispatch = null;
        if (FamilyBoxPermissionTarget is { } copy && GodotObject.IsInstanceValid(copy)) copy.AfterDispatch = null;
        if (CellarPhotoSourceTarget is { } hall && GodotObject.IsInstanceValid(hall)) hall.AfterDispatch = null;
        if (CellarPhotoPermissionTarget is { } print && GodotObject.IsInstanceValid(print)) print.AfterDispatch = null;
        if (TeaTarget is { } tea && GodotObject.IsInstanceValid(tea)) tea.AfterDispatch = null;
        if (_bridge is { } bridge && GodotObject.IsInstanceValid(bridge))
            bridge.RuntimeStateChanged -= Apply;
        _bridge = null;
    }
}
