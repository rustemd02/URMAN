using System;
using System.Linq;
using System.Text.Json;
using Godot;
using Urman.Core.Narrative;

namespace Urman.Godot;

public partial class JournalUi
{
    private const string MissionHomeZone = "house_old_pc";
    private const string MissionStreetZone = "village_day";
    private const string InitialPhotoTalkSlug = "pw-home-forest-print";
    internal const string InitialPhotoTalkId = "urman.fullgame:interaction/" + InitialPhotoTalkSlug;
    private const string MissionPcAnchor = "ZoneHost/Act1ConnectedWorld/babay-abi-house/OldPc";
    private const string MissionBookAnchor = "ZoneHost/Act1ConnectedWorld/babay-abi-house/PhotoWorldForestEntryTarget";
    private static readonly JsonElement FamilyBookBeatCompleted = JsonSerializer.SerializeToElement(new
        { op = "beat.state", beatId = "urman.fullgame:beat/pw-b02-family-book", state = "completed" });

    private bool CanTrackSchoolCopy() => !_notesLoadInProgress && _bridge is { } bridge
        && SchoolCopyMission(bridge) is not null;

    private VBoxContainer? _schoolRouteRow;
    private Button _schoolRouteButton = null!;
    private Label _schoolRouteError = null!;
    private bool _schoolRouteCurrent;

    private void RefreshSchoolCopyTracking(int afterRows, PlayerMission? mission)
    {
        _schoolRouteCurrent = false;
        if (_bridge is not { IsPhotoBookProjectionDeferred: false, SessionIdentity: { } session } bridge
            || !IsCurrentPhotoBookOperation(bridge, session) || !CanTrackSchoolCopy())
        {
            if (_schoolRouteRow is not null) _schoolRouteRow.Visible = false;
            return;
        }

        if (_schoolRouteRow is null)
        {
            _schoolRouteRow = new VBoxContainer { Name = "SchoolCopyRoute" };
            var inset = new MarginContainer();
            inset.AddThemeConstantOverride("margin_top", 32);
            _schoolRouteRow.AddChild(inset);
            var line = new VBoxContainer();
            line.AddThemeConstantOverride("separation", UrmanUiTheme.Space.Xs);
            inset.AddChild(line);
            var title = new Label
            {
                Text = "Лесной снимок в школьном альбоме", ThemeTypeVariation = UrmanUiTheme.Hint,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(280, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            title.AddThemeFontSizeOverride("font_size", 22);
            line.AddChild(title);
            _schoolRouteButton = new Button
            {
                Name = "TrackSchoolPrint", ThemeTypeVariation = UrmanUiTheme.ChoiceButton,
                FocusMode = Control.FocusModeEnum.All, Alignment = HorizontalAlignment.Left,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand, CustomMinimumSize = new Vector2(0, 44)
            };
            _schoolRouteButton.AddThemeFontSizeOverride("font_size", 22);
            _schoolRouteButton.SetMeta("urmanFocusBound", true);
            line.AddChild(_schoolRouteButton);
            _schoolRouteError = new Label
            {
                Text = "Не удалось сохранить выбор маршрута.", Visible = false,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            _schoolRouteError.AddThemeFontSizeOverride("font_size", 22);
            _schoolRouteRow.AddChild(_schoolRouteError);
            _tasks.AddChild(_schoolRouteRow);
            _schoolRouteButton.Pressed += ToggleSchoolCopyTracking;
            _schoolRouteButton.FocusNeighborTop = _schoolRouteButton.GetPathTo(_journalTasksButton);
            _schoolRouteButton.VisibilityChanged += UpdateSchoolRouteNavigation;
            AccessibilityPresentation.ApplyToControl(_schoolRouteRow, _accessibility);
        }

        // Old objective rows are queued for deletion. Anchor to the live row
        // itself, not to an absolute child index that includes those old rows.
        if (_taskRows.Count > 0)
        {
            var goal = _taskRows[Math.Min(afterRows, _taskRows.Count) - 1].GetIndex();
            _tasks.MoveChild(_schoolRouteRow, _schoolRouteRow.GetIndex() < goal ? goal : goal + 1);
        }
        var tracked = bridge.SchoolCopyRouteTracked;
        _schoolRouteCurrent = tracked && mission?.Id is ("school-source" or "school-permission");
        _schoolRouteButton.Text = tracked ? "К основной цели" : "Выбрать целью";
        _schoolRouteButton.AccessibilityName = $"Лесной снимок в школьном альбоме. {_schoolRouteButton.Text}";
        foreach (var state in new[] { "normal", "hover", "focus", "pressed", "hover_pressed" })
            _schoolRouteButton.AddThemeStyleboxOverride(state, _journalTasksButton.GetThemeStylebox(state));
        _schoolRouteButton.AddThemeColorOverride("font_color", UrmanUiTheme.Colours(_accessibility).Text);
        var accent = _accessibility.HighContrast ? new Color("ffdc94") : JournalGold;
        foreach (var state in new[] { "font_focus_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" })
            _schoolRouteButton.AddThemeColorOverride(state, accent);
        _schoolRouteError.Visible = false;
        _schoolRouteRow.Visible = true;
        UpdateSchoolRouteNavigation();
    }

    private void UpdateSchoolRouteNavigation()
    {
        if (!IsInstanceValid(_journalTasksButton) || !_journalTasksButton.IsInsideTree()) return;
        _journalTasksButton.FocusNeighborBottom = _schoolRouteButton.IsVisibleInTree()
            ? _journalTasksButton.GetPathTo(_schoolRouteButton) : new NodePath("");
    }

    private bool FocusSchoolCopyTracking()
    {
        if (!_schoolRouteCurrent || !_schoolRouteButton.IsVisibleInTree() || _schoolRouteButton.Disabled) return false;
        _schoolRouteButton.GrabFocus();
        return true;
    }

    private async void ToggleSchoolCopyTracking()
    {
        if (_photoBookActionBusy || _bridge is not { } bridge || bridge.SessionIdentity is not { } session
            || !IsCurrentPhotoBookOperation(bridge, session) || !_schoolRouteButton.IsVisibleInTree()
            || _tabs.CurrentTab != 2 || !CanTrackSchoolCopy()) return;

        var generation = _photoBookVisibilityGeneration;
        var saved = false;
        _photoBookActionBusy = true;
        _schoolRouteButton.Disabled = true;
        _schoolRouteError.Visible = false;
        RefreshPhotoBookActionButtons();
        try
        {
            saved = await bridge.SetSchoolCopyRouteAsync(!bridge.SchoolCopyRouteTracked);
        }
        catch (Exception exception)
        {
            GD.PushWarning($"School route save failed: {exception.GetType().Name}");
        }
        finally
        {
            _photoBookActionBusy = false;
            if (GodotObject.IsInstanceValid(this) && IsInsideTree())
            {
                _schoolRouteButton.Disabled = false;
                RefreshPhotoBookActionButtons();
            }
        }
        if (!IsCurrentPhotoBookOperation(bridge, session)) return;
        if (GetTree().GetFirstNodeInGroup("act1_demo_root") is Act1DemoRoot campaign)
            campaign.RefreshTrackedMission();
        if (generation != _photoBookVisibilityGeneration || !_screen.Visible || _tabs.CurrentTab != 2) return;
        Refresh();
        _schoolRouteError.Visible = !saved;
        if (_schoolRouteButton.IsVisibleInTree()) _schoolRouteButton.GrabFocus();
    }

    private static PlayerMission? TrackedSchoolCopyMission(RuntimeBridge bridge) =>
        bridge.ActiveSceneId == "urman.fullgame:scene/pw-home" && bridge.SchoolCopyRouteTracked
            ? SchoolCopyMission(bridge) : null;

    private static PlayerMission? SchoolCopyMission(RuntimeBridge bridge)
    {
        if (!bridge.IsPhotoWorldsCampaign || bridge.IsPhotoWorldPresentationDeferred
            || !bridge.CanInspectReceivedPhotoBook || bridge.ActiveSceneId != "urman.fullgame:scene/pw-home"
            || bridge.CurrentZoneId is not (MissionHomeZone or MissionStreetZone)) return null;
        var state = bridge.SelectRuntimeState();
        if (!ContentRuleEngine.Evaluate(FamilyBookBeatCompleted, state)
            || PhotoWorldQuestStatus(state, "urman.fullgame:quest/pw-w04") == "completed") return null;
        var photos = bridge.PhotoBookPhotos();
        if (photos.Any(photo => photo.PhotoId == "S-SCHOOL")) return null;
        // Older handoffs could finish B02 before the caption was read.
        if (!photos.Any(photo => photo.PhotoId == "P-FOREST" && photo.BackRead)
            || ForestHomeResultPending(bridge) || WaterHomeResultPending(bridge)) return null;
        return bridge.PhotoWorldFactObserved("school_copy_identified")
            ? StreetMission(bridge, "school-permission", "Копия школьного снимка",
                "Попросите копию снимка у сотрудницы в учительской.",
                "pw-school-copy-permission", "Сотрудница школы")
            : StreetMission(bridge, "school-source", "Школьный альбом",
                "В школе зайдите в учительскую. Откройте альбом на столе и сравните снимки.",
                "pw-school-copy-source", "Школьный альбом");
    }

    internal static PlayerMission? CurrentPlayerMission(RuntimeBridge bridge)
    {
        if (bridge.SessionIdentity is null || bridge.IsPhotoBookProjectionDeferred) return null;
        var mainMission = ArrivalMission(bridge) ?? PhotoWorldMission(bridge) ?? PhotoWorldAftermathMission(bridge)
            ?? TrackedSchoolCopyMission(bridge) ?? PhotoBookPreparationMission(bridge);
        if (mainMission is not null) return mainMission;
        return bridge.IsPhotoWorldsCampaign && bridge.CanInspectReceivedPhotoBook
            && bridge.ActiveSceneId == "urman.fullgame:scene/pw-home"
            && (bridge.PhotoWorldFactObserved("family_box_opened") || bridge.PhotoWorldFactObserved("cellar_photo_found"))
                ? PhotoBookCellarMission(bridge) : null;
    }

    // The selected page may explain an unfinished forest visit while the default
    // campaign route offers the river. Both views use the same authored gates.
    internal static string? PhotoBookPreparationObjectiveText(RuntimeBridge? bridge, string? selectedPhotoId = null) =>
        bridge is null ? null : PhotoBookPreparationMission(bridge, selectedPhotoId)?.Action;

    private static string? ForestEpisodeSummary(RuntimeBridge bridge, PlayerMission? mission)
    {
        if (!bridge.IsPhotoWorldsCampaign || !bridge.CanInspectReceivedPhotoBook
            || bridge.IsPhotoBookProjectionDeferred || bridge.SessionIdentity is not { } session)
            return null;

        var state = session.SelectState();
        var recorded = MissionKnowledgeConfirmed(state, "urman.fullgame:knowledge/pw-forest-inside");
        var forestContext = bridge.ActiveSceneId == "urman.fullgame:scene/pw-forest"
            || mission?.Id.StartsWith("forest-", StringComparison.Ordinal) == true
            || ForestHomeResultPending(bridge);
        if (!forestContext && !(recorded && bridge.ActiveSceneId == "urman.fullgame:scene/pw-home"))
            return null;

        string summary;
        if (recorded)
            summary = "ЛЕСНОЙ СНИМОК · «Со стороны леса». Әби узнала корень и вспомнила, где стоял Марат.";
        else if (bridge.AskedShuraleAboutPhotographer)
            summary = "ЛЕСНОЙ СНИМОК · Шурале говорит, что стоял за спиной у фотографа. Так вот на кого они смотрели.";
        else if (bridge.PhotoWorldFactObserved("forest_encounter_resolved"))
            summary = "ЛЕСНОЙ СНИМОК · За поворотом я помог Шурале снять с корня сумку. Интересно, он помнит Марата?";
        else if (bridge.PhotoWorldFactObserved("forest_camera_back_seen"))
            summary = "ЛЕСНОЙ СНИМОК · Похоже, Марат снимал из леса. Все трое смотрят мимо него.";
        else
            summary = "ЛЕСНОЙ СНИМОК · Где стоял Марат, когда снимал троих у берёзы?";

        return ReferenceEquals(session, bridge.SessionIdentity) && !bridge.IsPhotoBookProjectionDeferred
            ? summary : null;
    }

    internal static bool WaterHomeResultPending(RuntimeBridge bridge)
        => HomeWorldResultPending(bridge, "urman.fullgame:quest/pw-w02",
            "urman.fullgame:knowledge/pw-water-home-account");

    internal static bool ForestHomeResultPending(RuntimeBridge bridge)
        => HomeWorldResultPending(bridge, "urman.fullgame:quest/pw-w01",
            "urman.fullgame:knowledge/pw-forest-inside");

    internal static bool InitialHomePhotoTaskPending(RuntimeBridge bridge)
    {
        if (!bridge.IsPhotoWorldsCampaign || !bridge.CanInspectReceivedPhotoBook
            || bridge.SessionIdentity is not { } session) return false;
        var state = session.SelectState();
        // Entering at F10 only records a return point. Keep the question for
        // Gulsina until the player actually matches the trees in the picture.
        // Shipped saves could already have completed this beat at handoff.
        // Older saves could have opened the envelope before anyone could name
        // the place. That observation alone does not unlock the river route.
        return !ContentRuleEngine.Evaluate(FamilyBookBeatCompleted, state)
            && !bridge.PhotoWorldFactObserved("forest_camera_back_seen")
            && PhotoWorldQuestStatus(state, "urman.fullgame:quest/pw-w01") != "completed"
            && !bridge.PhotoWorldFactObserved("school_copy_identified")
            && !bridge.PhotoWorldFactObserved("home_water_place_told")
            && !bridge.PhotoWorldFactObserved("first_world_home_talk")
            && !bridge.PhotoWorldFactObserved("family_box_opened")
            && !bridge.PhotoBookPhotos().Any(photo => photo.PhotoId != "P-FOREST");
    }

    private static bool HomeWorldResultPending(RuntimeBridge bridge, string questId, string knowledgeId)
    {
        if (!bridge.IsPhotoWorldsCampaign || !bridge.CanInspectReceivedPhotoBook
            || bridge.SessionIdentity is not { } session)
            return false;

        var state = session.SelectState();
        var pending = PhotoWorldQuestStatus(state, questId) == "completed"
            && PhotoWorldQuestStatus(state, "urman.fullgame:quest/pw-w04") != "completed"
            && !MissionKnowledgeConfirmed(state, knowledgeId);
        return pending && ReferenceEquals(session, bridge.SessionIdentity);
    }

    private static PlayerMission? ArrivalMission(RuntimeBridge bridge)
    {
        if (bridge.ActiveSceneId == "urman.chapter1:scene/arrival_vehicle_dusk")
            return new("arrival-home", "Домой к семье", "Зайдите к бабаю и әби: они ждут к чаю.",
                "urman.chapter1:interaction/arrival-enter-house", TargetZoneId: bridge.CurrentZoneId, TargetLabel: "Дом бабая и әби");
        if (!bridge.IsPhotoWorldsCampaign || !bridge.CanShowFamilyBookOnTable) return null;
        if (bridge.ActiveSceneId == "urman.fullgame:scene/pw-niva-arrival")
        {
            const string stop = "urman.fullgame:interaction/pw-niva-stop";
            if (!bridge.IsInteractionAvailable(stop)) return null;
            var root = bridge.GetTree().GetFirstNodeInGroup("act1_demo_root") as Act1DemoRoot;
            if (root is { PhotoNivaRideInMotion: true })
                return new("arrival-ride", "Дорога домой", "Пока бабай за рулём, можно рассмотреть снимок в книге.");
            return root is { PhotoNivaArrivalActive: true }
                ? new("arrival-niva", "Домой с дороги", "Выйдите из Нивы и зайдите в дом.", stop)
                : new("arrival-niva", "Остановка у дома", "Подойдите к Ниве, чтобы продолжить.", stop, TargetLabel: "Нива");
        }
        if (bridge.ActiveSceneId != "urman.fullgame:scene/pw-home") return null;
        if (bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-book-handoff"))
            return HomeMission(bridge, "arrival-book", "Снимок у леса", "Откройте альбом на столе.", "pw-book-handoff", "Место для альбома");
        if (bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-arrival-tea-talk"))
            return HomeMission(bridge, "arrival-tea", "Дом после дороги", "Поздоровайтесь с әби.", "pw-arrival-tea-talk", "Гөлсинә");
        return null;
    }

    private static PlayerMission? PhotoBookPreparationMission(RuntimeBridge bridge, string? selectedPhotoId = null)
    {
        if (!bridge.IsPhotoWorldsCampaign || !bridge.CanInspectReceivedPhotoBook
            || bridge.ActiveSceneId is not { } activeSceneId
            || (activeSceneId.StartsWith("urman.fullgame:scene/pw-", StringComparison.Ordinal)
                && activeSceneId is not ("urman.fullgame:scene/pw-home" or "urman.fullgame:scene/pw-niva-arrival")))
            return null;

        if (InitialHomePhotoTaskPending(bridge))
        {
            // The caption unlocks a real conversation. Keep the album actions
            // available independently, including direct entry on existing saves.
            if (activeSceneId == "urman.fullgame:scene/pw-home" && bridge.IsInteractionAvailable(InitialPhotoTalkId))
                return HomeMission(bridge, "forest-family-caption", "Чей почерк?",
                    "Покажите әби надпись на обороте.", InitialPhotoTalkSlug, "Гөлсинә");
            return PhotoBookForestMission(bridge);
        }

        if (ForestHomeResultPending(bridge))
        {
            if (bridge.ToldFamilyAboutForest)
                return HomeMission(bridge, "first-return-talk", "Подпись к лесному снимку",
                    "Спросите у әби, узнала ли она место.", "pw-first-world-home-talk", "Гөлсинә");
            return HomeMission(bridge, "first-return-talk", "Рассказать о лесном снимке",
                bridge.HasForestFieldPrint ? "Покажите Гөлсинә снимок Шурале."
                    : "Расскажите Гөлсинә, кого встретили в лесу.",
                "pw-first-world-home-talk", "Гөлсинә");
        }

        if (WaterHomeResultPending(bridge))
        {
            if (bridge.ToldFamilyAboutWater)
                return HomeMission(bridge, "water-return-talk", "Спуск за камышом",
                    "Дослушайте Гөлсинә.", "pw-first-world-home-talk", "Гөлсинә");
            return HomeMission(bridge, "water-return-talk", "Рассказать о старом спуске",
                "Расскажите Гөлсинә, где нашли старый спуск к мосткам.",
                "pw-first-world-home-talk", "Гөлсинә");
        }

        var state = bridge.SelectRuntimeState();
        var forestQuestStatus = PhotoWorldQuestStatus(state, "urman.fullgame:quest/pw-w01");
        var waterQuestStatus = PhotoWorldQuestStatus(state, "urman.fullgame:quest/pw-w02");
        var houseQuestStatus = PhotoWorldQuestStatus(state, "urman.fullgame:quest/pw-w03");
        var activeObjectives = bridge.ActiveObjectives();
        var forestObjectiveIsActive = activeObjectives.Any(objective => objective.QuestId == "urman.fullgame:quest/pw-w01");
        var waterObjectiveIsActive = activeObjectives.Any(objective => objective.QuestId == "urman.fullgame:quest/pw-w02");
        var houseObjectiveIsActive = activeObjectives.Any(objective => objective.QuestId == "urman.fullgame:quest/pw-w03");
        var photos = bridge.PhotoBookPhotos();
        var forestPhoto = photos.FirstOrDefault(photo => photo.PhotoId == "P-FOREST");
        var waterPhoto = photos.FirstOrDefault(photo => photo.PhotoId == "P-WATER");
        var waterRouteHasProgress = waterPhoto is not null
            || bridge.PhotoWorldFactObserved("home_water_place_told")
            || (bridge.PhotoWorldFactObserved("water_photo_found")
                && bridge.PhotoWorldFactObserved("first_world_home_talk"));
        var selectedForestPhotoIsIncomplete = selectedPhotoId == "P-FOREST"
            && forestPhoto is { WorldCompleted: false };
        var selectedForestPhotoCanResume = selectedForestPhotoIsIncomplete
            && forestPhoto is { Mounted: true, BackRead: true, HasResumePoint: true };
        if (selectedPhotoId == "P-CELLAR") return PhotoBookCellarMission(bridge);
        if (!selectedForestPhotoIsIncomplete && waterQuestStatus != "completed"
            && (waterObjectiveIsActive || waterRouteHasProgress))
            return PhotoBookWaterMission(bridge, requireFirstWorldHomeTalk: forestQuestStatus == "completed");
        if (selectedForestPhotoCanResume || (!selectedForestPhotoIsIncomplete && forestObjectiveIsActive))
            return PhotoBookForestMission(bridge);
        // Reading/mounting the family print starts this route. A school copy is
        // an independent discovery, never a prerequisite for the main visit.
        var forestStarted = forestQuestStatus == "completed" || forestObjectiveIsActive
            || forestPhoto is { Mounted: true, BackRead: true }
            || MissionWorldVisited(state, "W01");
        var houseStarted = houseQuestStatus == "completed" || houseObjectiveIsActive
            || bridge.PhotoWorldFactObserved("house_print_found")
            || photos.Any(photo => photo.PhotoId == "P-HOUSE") || MissionWorldVisited(state, "W03");
        if (!selectedForestPhotoIsIncomplete && waterQuestStatus == "completed" && !houseStarted
            && forestQuestStatus != "completed" && forestStarted)
            return PhotoBookForestMission(bridge);
        // The courtyard visit ends with a question about its photographer.
        // Complete that question while it is fresh, unless the player has
        // already begun checking the river or its outside evidence.
        var bankEvidenceStarted = bridge.PhotoWorldFactObserved("winter_piles_inspected");
        if (!selectedForestPhotoIsIncomplete && houseQuestStatus == "completed"
            && !MissionEvidenceConfirmed(state, "E-PHOTOGRAPHER-OUTSIDE")
            && (waterQuestStatus == "completed" || (!waterObjectiveIsActive && !waterRouteHasProgress))
            && (!bankEvidenceStarted || MissionEvidenceConfirmed(state, "E-BANK-OUTSIDE")))
            return PhotographerEvidenceMission(bridge);
        // After the water-first home account, verify the old bank in today's
        // village before suggesting a new photograph. Other started routes keep priority.
        if (!selectedForestPhotoIsIncomplete && waterQuestStatus == "completed"
            && MissionKnowledgeConfirmed(state, "urman.fullgame:knowledge/pw-water-home-account")
            && !forestStarted && !houseStarted && !MissionEvidenceConfirmed(state, "E-BANK-OUTSIDE"))
            return BankEvidenceMission(bridge);
        if (!selectedForestPhotoIsIncomplete && houseQuestStatus == "completed"
            && forestQuestStatus == "completed" && waterQuestStatus == "completed")
            return LaterCampaignMission(bridge);
        if (!selectedForestPhotoIsIncomplete && houseQuestStatus == "completed" && forestQuestStatus == "completed")
            return PhotoBookWaterMission(bridge);
        if (!selectedForestPhotoIsIncomplete && houseQuestStatus != "completed" && houseStarted)
            return PhotoBookHouseMission(bridge);
        if (!selectedForestPhotoIsIncomplete && houseQuestStatus != "completed" && waterQuestStatus == "completed")
            return PhotoBookHouseMission(bridge);
        // After the forest debrief, the main route continues with the river.
        // W03 remains available through its authored entry or an already-started visit.
        if (!selectedForestPhotoIsIncomplete && houseQuestStatus != "completed"
            && forestQuestStatus == "completed" && bridge.PhotoWorldFactObserved("first_world_home_talk"))
            return PhotoBookWaterMission(bridge);
        if (!selectedForestPhotoIsIncomplete && forestQuestStatus == "completed")
            return PhotoBookWaterMission(bridge);
        return PhotoBookForestMission(bridge);
    }

    private static PlayerMission? PhotoBookForestMission(RuntimeBridge bridge)
    {
        var photos = bridge.PhotoBookPhotos();
        var forestPhoto = photos.FirstOrDefault(photo => photo.PhotoId == "P-FOREST");
        if (forestPhoto is null) return null;
        if (!forestPhoto.BackRead)
            return ForestBookMission(bridge, "forest-back", "Что на обороте снимка",
                "Прочитайте, что написано на обороте снимка.", PlayerBookAction.ReadBack);
        if (!forestPhoto.Mounted)
            return forestPhoto.CanMount ? ForestBookMission(bridge, "forest-mount", "Лесной снимок",
                "Вклейте прочитанный снимок в семейный альбом.", PlayerBookAction.Mount) : null;
        if (CanNavigateToForestEdge(bridge, photos))
        {
            var action = forestPhoto.HasResumePoint ? "Продолжить снимок" : "Войти в снимок";
            return StreetMission(bridge, "forest-enter", "Три ствола на опушке",
                $"Идите по Тукая мимо кладбища. У трёх стволов откройте «Люди у леса» и выберите «{action}».",
                "pw-enter-forest", "Три ствола на опушке", bookPhotoId: "P-FOREST");
        }
        return ForestEntryMission(bridge, forestPhoto.HasResumePoint);
    }

    private static bool CanNavigateToForestEdge(RuntimeBridge bridge,
        IReadOnlyList<RuntimeBridge.PhotoBookPhoto> photos) =>
        bridge.CurrentZoneId == MissionStreetZone
        && photos.Any(photo => photo.PhotoId == "S-SCHOOL")
        && photos.Any(photo => photo.PhotoId == "P-FOREST" && photo.Mounted && !photo.WorldCompleted)
        && bridge.TryGetPhotoVisitEntryOrigin("W01", out var forestZone, out var forestOrigin, out _)
        && forestZone == MissionStreetZone && forestOrigin == "PW_FOREST_ENTRY"
        && bridge.IsInteractionAvailable(RuntimeBridge.PhotoBookForestEntryInteractionId);

    private static PlayerMission ForestBookMission(RuntimeBridge bridge, string id, string title,
        string action, PlayerBookAction bookAction)
    {
        if (bridge.CurrentZoneId != MissionHomeZone)
            return HomeMission(bridge, id, title, action);
        return new(id, title, action, AnchorPath: MissionBookAnchor, TargetZoneId: MissionHomeZone,
            TargetLabel: "Семейный альбом", BookPhotoId: "P-FOREST", BookAction: bookAction);
    }

    private static PlayerMission ForestEntryMission(RuntimeBridge bridge, bool resume)
    {
        var action = resume
            ? "Вернитесь в снимок «Люди у леса»."
            : "Откройте в альбоме «Люди у леса».";
        if (bridge.CurrentZoneId != MissionHomeZone)
            return HomeMission(bridge, "forest-enter", "Лесной снимок", action);
        return new("forest-enter", "Лесной снимок", action, RuntimeBridge.PhotoBookForestEntryInteractionId,
            MissionBookAnchor, MissionHomeZone, "Семейный альбом", "P-FOREST", PlayerBookAction.Enter);
    }

    private static PlayerMission EntryMission(RuntimeBridge bridge, string id, string title,
        RuntimeBridge.PhotoBookPhoto photo, string interaction, string destination)
    {
        var approach = interaction switch
        {
            "pw-enter-house" => "Найдите окно с геранью у крыльца.",
            "pw-enter-cellar" => "Подойдите к двери сеней со двора.",
            _ => $"Подойдите к {destination}."
        };
        return StreetMission(bridge, id, title, approach,
            interaction, title, interaction switch
            {
                "pw-enter-river" => "ZoneHost/Act1ConnectedWorld/Act1CoreWorldGreybox/PhotoBankApproach/BankEntry",
                "pw-enter-common" => "ZoneHost/Act1ConnectedWorld/Act1CoreWorldGreybox/PhotoBankApproach/BankReturnWitness",
                _ => null
            }, bookPhotoId: photo.PhotoId);
    }

    private static PlayerMission? PhotoBookWaterMission(RuntimeBridge bridge, bool requireFirstWorldHomeTalk = true)
    {
        var atHome = bridge.ActiveSceneId == "urman.fullgame:scene/pw-home" && bridge.CurrentZoneId == MissionHomeZone;
        if (requireFirstWorldHomeTalk && !bridge.PhotoWorldFactObserved("first_world_home_talk"))
            return !atHome || bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-first-world-home-talk")
                ? HomeMission(bridge, "first-return-talk", "Рассказать о лесном снимке", "Дома поговорите с Гөлсинә о том, что удалось увидеть в лесном снимке.", "pw-first-world-home-talk", "Гөлсинә") : null;
        var photos = bridge.PhotoBookPhotos();
        var waterPhoto = photos.FirstOrDefault(photo => photo.PhotoId == "P-WATER");
        var housePhoto = photos.FirstOrDefault(photo => photo.PhotoId == "P-HOUSE");
        var waterFound = bridge.PhotoWorldFactObserved("water_photo_found");
        var placeTold = bridge.PhotoWorldFactObserved("home_water_place_told");
        // Match the conversation available at the table, including on the way home.
        var housePhotoPending = bridge.PhotoWorldFactObserved("house_print_found") && housePhoto is null
            && (!waterFound || waterPhoto is not null);
        var housePermissionPending = atHome && housePhotoPending
            && bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-house-photo-permission");
        PlayerMission HousePermission() => HomeMission(bridge, "house-permission", "Под яблоней", "Покажите снимок Гөлсинә.", "pw-house-photo-permission", "Гөлсинә");
        PlayerMission WaterSource() => HomeMission(bridge, "water-source", "Снимок у мостков", "Откройте бежевый конверт на столе.", "pw-water-photo-source", "Бежевый конверт");
        PlayerMission PlaceTalk() => HomeMission(bridge, "water-place", "Старые мостки", "Спросите Гөлсинә, как спускались к мосткам.", "pw-water-place-talk", "Гөлсинә");
        PlayerMission WaterPermission() => HomeMission(bridge, "water-permission", "Копия снимка у мостков", "Попросите у Гөлсинә копию снимка мостков.", "pw-water-photo-permission", "Гөлсинә");
        PlayerMission Mount() => new("water-mount", "Снимок у мостков", "Вклейте в альбом снимок с тремя сваями.", BookPhotoId: waterPhoto!.PhotoId, BookAction: PlayerBookAction.Mount);
        PlayerMission Back() => new("water-back", "Оборот снимка у мостков", "Переверните снимок.", BookPhotoId: waterPhoto!.PhotoId, BookAction: PlayerBookAction.ReadBack);
        if (placeTold && waterPhoto is { Mounted: true, BackRead: true })
            return EntryMission(bridge, "water-enter", "Старые мостки", waterPhoto, "pw-enter-river", "трём сваям на берегу");
        if (!atHome)
        {
            if (housePhotoPending && !waterFound) return WaterSource();
            if (!placeTold) return housePhotoPending ? HousePermission() : PlaceTalk();
            if (!waterFound) return WaterSource();
            if (waterPhoto is null) return WaterPermission();
            if (!waterPhoto.Mounted) return Mount();
            return !waterPhoto.BackRead ? Back() : null;
        }
        if (!placeTold && !housePermissionPending && bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-water-place-talk")) return PlaceTalk();
        if (!waterFound && bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-water-photo-source")) return WaterSource();
        if (!placeTold) return housePermissionPending ? HousePermission() : null;
        if (waterPhoto is null)
            return housePermissionPending ? HousePermission()
                : bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-water-photo-permission") ? WaterPermission() : null;
        if (!waterPhoto.Mounted) return waterPhoto.CanMount ? Mount() : null;
        return !waterPhoto.BackRead && waterPhoto.CanReadBack ? Back() : null;
    }

    private static PlayerMission? PhotoBookHouseMission(RuntimeBridge bridge)
    {
        var atHome = bridge.ActiveSceneId == "urman.fullgame:scene/pw-home" && bridge.CurrentZoneId == MissionHomeZone;
        if (!bridge.PhotoWorldFactObserved("first_world_home_talk"))
        {
            var state = bridge.SelectRuntimeState();
            var waterOnlyCompleted = PhotoWorldQuestStatus(state, "urman.fullgame:quest/pw-w02") == "completed"
                && PhotoWorldQuestStatus(state, "urman.fullgame:quest/pw-w01") != "completed";
            return !atHome || bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-first-world-home-talk")
                ? HomeMission(bridge, "first-return-talk", waterOnlyCompleted ? "Старый спуск найден" : "Рассказать о лесном снимке",
                    waterOnlyCompleted ? "Найден старый спуск за мостками. Расскажите Гөлсинә, что удалось увидеть."
                        : "Дома поговорите с Гөлсинә о том, что удалось увидеть в лесном снимке.", "pw-first-world-home-talk", "Гөлсинә") : null;
        }
        var photo = bridge.PhotoBookPhotos().FirstOrDefault(photo => photo.PhotoId == "P-HOUSE");
        if (!bridge.PhotoWorldFactObserved("house_print_found"))
            return !atHome || bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-house-photo-source")
                ? HomeMission(bridge, "house-source", "Снимок семейного двора", "Достаньте снимок двора из голубого конверта на столе.", "pw-house-photo-source", "Голубой конверт") : null;
        if (photo is null)
            return !atHome || bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-house-photo-permission")
                ? HomeMission(bridge, "house-permission", "Под яблоней", "Покажите снимок Гөлсинә.", "pw-house-photo-permission", "Гөлсинә") : null;
        if (!photo.Mounted)
            return !atHome || photo.CanMount
                ? new("house-mount", "Снимок двора", "Вклейте снимок в книгу.", BookPhotoId: photo.PhotoId, BookAction: PlayerBookAction.Mount) : null;
        if (!photo.BackRead)
            return photo.CanReadBack ? new("house-back", "Оборот снимка двора", "Переверните снимок двора.", BookPhotoId: photo.PhotoId, BookAction: PlayerBookAction.ReadBack) : null;
        return bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-enter-house")
            ? EntryMission(bridge, "house-enter", "Окно с геранью", photo, "pw-enter-house", "окну с геранью") : null;
    }

    private static PlayerMission? LaterCampaignMission(RuntimeBridge bridge)
    {
        var state = bridge.SelectRuntimeState();
        if (PhotoWorldQuestStatus(state, "urman.fullgame:quest/pw-w04") == "completed")
            return FinaleMission(bridge);
        var photos = bridge.PhotoBookPhotos();
        var common = photos.FirstOrDefault(photo => photo.PhotoId == "P-COMMON");
        // The two outside confirmations are compulsory inputs to the common file.
        // Evaluate their authored condition, rather than inferring from a visit.
        if (!MissionEvidenceConfirmed(state, "E-BANK-OUTSIDE"))
            return BankEvidenceMission(bridge);
        if (!MissionEvidenceConfirmed(state, "E-PHOTOGRAPHER-OUTSIDE"))
            return PhotographerEvidenceMission(bridge);

        PlayerMission? PcMission(string id, string title, string action, string? interaction = null)
        {
            // Both the switch and Mansur belong to the house. Outside, keep
            // the usual route to the door until their availability is known.
            if (bridge.CurrentZoneId != MissionHomeZone
                || bridge.IsInteractionAvailable("urman.chapter1:interaction/oldpc-power"))
                return HomeMission(bridge, id, title, action, interaction, "ПК в спальне на втором этаже", MissionPcAnchor);

            const string talk = "urman.chapter1:interaction/talk-mansur";
            return bridge.IsInteractionAvailable(talk)
                ? new("common-pc-access", "Снимки Марата", "Спросите бабая, есть ли у него снимок с самим Маратом.",
                    talk, TargetZoneId: MissionHomeZone, TargetLabel: "Мансур")
                : null;
        }

        if (!photos.Any(photo => photo.PhotoId == "S-PRINT"))
        {
            if (!bridge.PhotoWorldFactObserved("contact_sheet_found"))
                return PcMission("common-contact-sheet", "Снимки Марата", "В спальне наверху откройте на компьютере папку «Семейные снимки».", "pw-contact-sheet-source");
            return PcMission("common-contact-copy", "Плёнка Марата", "Откройте кадр 12 с контактного листа.", "pw-contact-sheet-permission");
        }
        if (!bridge.PhotoWorldFactObserved("common_marat_file_found"))
            return PcMission("common-file", "Общий кадр Марата", "Откройте «общий_кадр.jpg» в папке «Семейные снимки».", "pw-common-file-source");
        if (common is null)
            return HomeMission(bridge, "common-permission", "Кадр 12", "Спросите у Гөлсинә, можно ли распечатать этот кадр.", "pw-common-file-permission", "Гөлсинә");
        if (!common.Mounted)
        {
            if (!MissionCommonCaptionPrepared(state))
                return bridge.CanPreparePhotoWorldCaption("P-COMMON")
                    ? PcMission("common-caption", "Кадр 12", $"Напечатайте снимок с подписью «{RuntimeBridge.CommonFrameCredit}».") : null;
            if (!bridge.HasPrintedCommonPhoto)
                return PcMission("common-print", "Бумажный снимок", "Распечатайте кадр 12 с подписью.", "pw-print-common-photo");
            if (bridge.CurrentZoneId != MissionHomeZone || common.CanMount)
                return new("common-mount", "Дом за рекой", "Вклейте снимок в книгу.", BookPhotoId: common.PhotoId, BookAction: PlayerBookAction.Mount);
            return null;
        }
        if (!bridge.PhotoWorldFactObserved("alsu_bank_meeting_planned")
            && bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-alsu-before-w04-talk"))
            return StreetMission(bridge, "common-alsu", "Встреча с Алсу", "Покажите Алсу дом на снимке Марата.", "pw-alsu-before-w04-talk", "Алсу");
        return bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-enter-common")
            ? EntryMission(bridge, "common-enter", "Дом за рекой", common, "pw-enter-common", "старым мосткам") : null;
    }

    private static PlayerMission? PhotographerEvidenceMission(RuntimeBridge bridge)
    {
        var photographer = bridge.PhotoBookPhotos().FirstOrDefault(photo => photo.PhotoId == "S-PHOTOGRAPHER");
        if (!bridge.PhotoWorldFactObserved("photographer_copy_found"))
            return HomeMission(bridge, "photographer-source", "Кто снимал двор?", "Поищите другие снимки в шкатулке у телевизора.", "pw-photographer-photo-source", "Шкатулка");
        if (photographer is null)
            return HomeMission(bridge, "photographer-permission", "То же окно", "Покажите находку Гөлсинә.", "pw-photographer-photo-permission", "Гөлсинә");
        if (!photographer.BackRead)
            return photographer.CanReadBack
                ? new("photographer-back", "Снимок из шкатулки", "Прочитайте надпись на обороте.", BookPhotoId: photographer.PhotoId, BookAction: PlayerBookAction.ReadBack) : null;
        if (!bridge.PhotoWorldFactObserved("golsina_author_conversation"))
            return HomeMission(bridge, "photographer-talk", "За камерой", "Спросите Гөлсинә про пустой стул.", "pw-gulsina-author-talk", "Гөлсинә");
        return HomeMission(bridge, "photographer-verify", "Под яблоней", "Положите оба снимка рядом с Гөлсинә.", "pw-verify-photographer-evidence", "Гөлсинә");
    }

    private static PlayerMission? BankEvidenceMission(RuntimeBridge bridge)
    {
        var atBank = bridge.ActiveSceneId == "urman.fullgame:scene/pw-bank-approach";
        var havePlan = bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "S-BANK");
        if (!havePlan && bridge.PhotoWorldFactObserved("bank_copy_found"))
            return StreetMission(bridge, "bank-copy", "Схема мостков", "Возьмите копию схемы со стола в сельсовете.", "pw-bank-copy-permission", "Схема в сельсовете");
        var inspected = bridge.PhotoWorldFactObserved("winter_piles_inspected");
        if (!havePlan && (!atBank || inspected))
            return StreetMission(bridge, "bank-source", "Тропинка әби", "Поищите в сельсовете схему старых мостков.", "pw-bank-copy-source", "Схема в сельсовете");
        // A save can fall between taking the copy and matching it to the piles.
        if (inspected && havePlan && CanCompareBankPlan(bridge))
            return new("bank-verify", "Старый спуск", "Сверьте схему с тем, что видели на берегу.",
                BookPhotoId: "S-BANK", BookAction: PlayerBookAction.Compare);
        if (!atBank)
            return StreetMission(bridge, "bank-visit", "Старый спуск", "Найдите сваи со схемы на берегу.", "pw-enter-bank-approach", "Подход к мосткам");
        if (!inspected)
            return StreetMission(bridge, "bank-piles", "Старый спуск",
                havePlan ? "Сверьте настил у первой сваи со схемой." : "Осмотрите настил у первой сваи.",
                "pw-winter-piles-inspected", "Старые сваи");
        return StreetMission(bridge, "bank-verify", "Мостки на схеме и на берегу", "Сверьте старые сваи со схемой мостков.", "pw-verify-bank-evidence", "Старые сваи");
    }

    private static PlayerMission? PhotoWorldAftermathMission(RuntimeBridge bridge)
    {
        if (!bridge.IsPhotoWorldsCampaign || !bridge.CanInspectReceivedPhotoBook) return null;
        if (bridge.ActiveSceneId == PhotoWorldEpiloguePresence.EpilogueSceneId)
            return FinaleMission(bridge);
        if (bridge.ActiveSceneId != "urman.fullgame:scene/pw-bank-approach") return null;
        if (PhotoWorldQuestStatus(bridge.SelectRuntimeState(), "urman.fullgame:quest/pw-w04") == "completed")
            return FinaleMission(bridge);
        if (!MissionEvidenceConfirmed(bridge.SelectRuntimeState(), "E-BANK-OUTSIDE"))
            return BankEvidenceMission(bridge);
        return null;
    }

    private static PlayerMission? FinaleMission(RuntimeBridge bridge)
    {
        if (bridge.ActiveSceneId == PhotoWorldEpiloguePresence.EpilogueSceneId)
        {
            if (!bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "S-NOW"))
                return HomeMission(bridge, "epilogue-photo", "Новый семейный снимок", "Снимите бабая с әби за чаем.", "pw-take-now-photo", "К столу",
                    "ZoneHost/Act1ConnectedWorld/babay-abi-house/PhotoWorldEpiloguePresence/SNowCameraStance");
            if (!MissionKnowledgeConfirmed(bridge.SelectRuntimeState(), "urman.fullgame:knowledge/pw-marat-death-question-remains-open"))
                return HomeMission(bridge, "epilogue-talk", "Разговор дома", "Покажите Гөлсинә новый снимок.", "pw-home-epilogue-talk", "Гөлсинә");
            return HomeMission(bridge, "epilogue-exit", "Бабай и әби за чаем",
                "Выйдите во двор.",
                "pw-epilogue-return-home", "Выход во двор");
        }
        if (bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "S-NOW")
            && MissionKnowledgeConfirmed(bridge.SelectRuntimeState(), "urman.fullgame:knowledge/pw-marat-death-question-remains-open"))
            return new("campaign-finished", "Бабай и әби за чаем", "Фотографировал Айдар.");
        if (bridge.ActiveSceneId != "urman.fullgame:scene/pw-bank-approach")
            return StreetMission(bridge, "finale-bank", "Встреча у берега", "Встретьтесь с Алсу у старых мостков.", "pw-enter-bank-approach", "Берег у мостков");
        if (!bridge.PhotoWorldFactObserved("alsu_meeting_agreed"))
        {
            var sawLeaf = bridge.PhotoWorldFactObserved("outside_leaf_witnessed");
            return StreetMission(bridge, "finale-alsu", "Встреча у реки", "Поговорите с Алсу.",
                sawLeaf ? "pw-alsu-leaf-talk" : "pw-witness-summer-leaf", "Алсу");
        }
        return StreetMission(bridge, "finale-home", "За чаем", "Попрощайтесь с Алсу.", "pw-bank-to-epilogue", "Алсу");
    }

    private static PlayerMission? PhotoBookCellarMission(RuntimeBridge bridge)
    {
        var photos = bridge.PhotoBookPhotos();
        var photo = photos.FirstOrDefault(photo => photo.PhotoId == "P-CELLAR");
        if (photo?.WorldCompleted == true) return null;
        if (!bridge.PhotoWorldFactObserved("family_box_opened"))
            return HomeMission(bridge, "cellar-family-box", "Семейный ящик", "Откройте семейный ящик со снимками на полке.", "pw-family-box-source", "Семейный ящик");
        if (!bridge.PhotoWorldFactObserved("cellar_photo_found"))
            return HomeMission(bridge, "cellar-source", "Перед уборкой", "Посмотрите второй снимок в ящике.", "pw-cellar-photo-source", "Семейный ящик");
        if (!photos.Any(photo => photo.PhotoId == "S-HAND"))
            return HomeMission(bridge, "cellar-family-permission", "Два снимка", "Покажите оба снимка Гөлсинә.", "pw-family-box-permission", "Гөлсинә");
        if (photo is null)
            return HomeMission(bridge, "cellar-permission", "Перед уборкой", "Покажите әби второй снимок.", "pw-cellar-photo-permission", "Гөлсинә");
        if (!photo.Mounted)
            return bridge.CurrentZoneId != MissionHomeZone || photo.CanMount ? new("cellar-mount", "Снимок сеней", "Вклейте снимок в книгу.", BookPhotoId: photo.PhotoId, BookAction: PlayerBookAction.Mount) : null;
        return bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-enter-cellar")
            ? EntryMission(bridge, "cellar-enter", "Перед уборкой", photo, "pw-enter-cellar", "крыльцу дома") : null;
    }

    private static bool MissionEvidenceConfirmed(JsonElement state, string evidenceId) =>
        PhotoWorldState.EvaluateCondition(JsonSerializer.SerializeToElement(new { op = "photoworlds.evidence.confirmed", evidenceId }), state);

    private static bool MissionWorldVisited(JsonElement state, string worldId) =>
        PhotoWorldState.EvaluateCondition(JsonSerializer.SerializeToElement(new { op = "photoworlds.world.visited", worldId }), state);

    private static bool MissionCommonCaptionPrepared(JsonElement state) => PhotoWorldState.EvaluateCondition(
        JsonSerializer.SerializeToElement(new { op = "photoworlds.caption.prepared", photoId = "P-COMMON", sourceAuthorId = "urman.chapter1:character/marat" }), state);

    private static bool MissionKnowledgeConfirmed(JsonElement state, string knowledgeId) =>
        state.TryGetProperty("knowledge", out var knowledge) && knowledge.ValueKind == JsonValueKind.Object
        && knowledge.TryGetProperty(knowledgeId, out var item) && item.ValueKind == JsonValueKind.Object
        && item.TryGetProperty("status", out var status) && status.GetString() == "confirmed";

    private static PlayerMission HomeMission(RuntimeBridge bridge, string id, string title, string action,
        string? interaction = null, string? label = null, string? anchor = null) =>
        MissionInZone(bridge, id, title, action, MissionHomeZone, interaction, label, anchor);

    private static PlayerMission StreetMission(RuntimeBridge bridge, string id, string title, string action,
        string interaction, string label, string? anchor = null, string? bookPhotoId = null) =>
        MissionInZone(bridge, id, title, action, MissionStreetZone, interaction, label, anchor, bookPhotoId);

    private static PlayerMission MissionInZone(RuntimeBridge bridge, string id, string title, string action,
        string zone, string? interaction, string? label, string? anchor = null, string? bookPhotoId = null)
    {
        if (bridge.CurrentZoneId == MissionHomeZone && zone == MissionStreetZone)
            return new(id, title, id switch
                {
                    "school-source" or "school-permission" => "Выйдите из дома и идите в школу на площади.",
                    "water-enter" => "Выйдите из дома к воде. У трёх свай откройте альбом.",
                    "bank-visit" => "Спуститесь к берегу и найдите старые сваи.",
                    "bank-source" or "bank-copy" => "Поищите в сельсовете схему старых мостков.",
                    "house-enter" => "Выйдите во двор. У крыльца на окне стоит герань.",
                    "common-alsu" => "Покажите снимок Алсу. Она на той стороне улицы.",
                    "common-enter" or "finale-bank" => "Вернитесь к старым мосткам.",
                    "cellar-enter" => "Выйдите во двор и повернитесь к крыльцу.",
                    _ => "Выйдите во двор через входную дверь."
                },
                "urman.fullgame:interaction/pw-home-exit-house",
                TargetZoneId: bridge.CurrentZoneId, TargetLabel: "Выход во двор", BookPhotoId: bookPhotoId);
        if (bridge.CurrentZoneId != MissionHomeZone && zone == MissionHomeZone)
            return new(id, title, id switch
                {
                    "arrival-tea" => "Гөлсинә ждёт к чаю. Дом бабая — Тукая, 17.",
                    "common-contact-sheet" => "А самого Марата кто-нибудь снимал? Надо дома поискать.",
                    _ => "Вернитесь в дом Гөлсинә и Мансура."
                },
                "urman.fullgame:interaction/pw-home-enter-house", TargetZoneId: bridge.CurrentZoneId, TargetLabel: "Дом Гөлсинә и Мансура");
        return new(id, title, action, interaction is null ? null : "urman.fullgame:interaction/" + interaction,
            anchor, zone, label ?? title, bookPhotoId,
            bookPhotoId is null ? PlayerBookAction.None : PlayerBookAction.Enter);
    }

    private static PlayerMission? PhotoWorldMission(RuntimeBridge bridge)
    {
        if (bridge.CurrentPhotoWorldHint() is not { } hint) return null;
        if (bridge.ActiveSceneId == "urman.fullgame:scene/pw-forest" && hint.Key == "camera")
            return new("world-camera", "Где стоял Марат?", "Сравните опушку со снимком Марата.",
                "urman.fullgame:interaction/pw-forest-group", "ZoneHost/W01/Anchors/F10",
                TargetLabel: "Опушка напротив берёзы", BookPhotoId: "P-FOREST", BookAction: PlayerBookAction.Compare);
        if (bridge.ActiveSceneId == "urman.fullgame:scene/pw-forest" && hint.Key == "exit")
        {
            var recorded = MissionKnowledgeConfirmed(bridge.SelectRuntimeState(), ForestDiscoveryKnowledgeId);
            return new("forest-take-result-home", recorded ? "Выход из леса" : "Рассказать Гөлсинә",
                !recorded && bridge.HasForestFieldPrint
                    ? "Пройдите через просвет и покажите Гөлсинә снимок."
                    : "Вернитесь через просвет между деревьями.",
                "urman.fullgame:interaction/pw-forest-return", "ZoneHost/W01/Anchors/F16",
                TargetLabel: "Просвет между деревьями", BookPhotoId: "P-FOREST", BookAction: PlayerBookAction.Return);
        }
        // Keys come from the bridge's current earned hint. This table contains
        // presentation and authored spatial references, never progress rules.
        (string Title, string Action, string? Interaction, string? Anchor, string Label)? target =
            (bridge.ActiveSceneId, hint.Key) switch
            {
                ("urman.fullgame:scene/pw-prologue", "prologue-coach") =>
                    ("Из Казани", "Дождитесь своей остановки.", null, null, "Остановка"),
                ("urman.fullgame:scene/pw-prologue", "prologue-hut") =>
                    ("Встреча с бабаем", "Идите по следам к сторожке за дорогой.", "pw-prologue-hut-door", "ZoneHost/W01/PrologueBearing", "Сторожка"),
                ("urman.fullgame:scene/pw-prologue", "prologue-phone") =>
                    ("Звонок в лесу", "Найдите звонящий телефон.", null, "ZoneHost/W01/PrologueBearing", "Телефон в снегу"),
                ("urman.fullgame:scene/pw-prologue", "prologue-call") =>
                    ("Нет сети", "Бабай звонит. Ответить или подождать?", null, null, "Звонок"),
                ("urman.fullgame:scene/pw-prologue", "prologue-radio") =>
                    ("Открытая дверь", "Вернитесь в сторожку к приёмнику.", null, "ZoneHost/W01/PrologueBearing", "Приёмник"),
                ("urman.fullgame:scene/pw-prologue", "prologue-echo") =>
                    ("Шорох за спиной", "Оглянитесь на дверь.", null, "ZoneHost/W01/PrologueBearing", "Порог"),
                ("urman.fullgame:scene/pw-prologue", "prologue-branch") =>
                    ("Свежие следы", "Идите по следам за сторожку.", null, "ZoneHost/W01/Anchors/F01", "Следы"),
                ("urman.fullgame:scene/pw-prologue", "prologue-exit") =>
                    ("За поворотом", "Идите по следам до поляны.", "pw-prologue-f03-end", "ZoneHost/W01/Anchors/F03", "Поляна"),
                ("urman.fullgame:scene/pw-forest", "path") =>
                    ("За краем снимка", "Идите по тропе за поваленную сосну.", "pw-forest-photographer", "ZoneHost/W01/Anchors/F13", "Поворот у сосны"),
                ("urman.fullgame:scene/pw-forest", "talk") =>
                    ("Незнакомец", "Окликните его у корня.", "pw-forest-shurale", "ZoneHost/W01/Anchors/F14/ShuraleRoot", "Незнакомец у корней"),
                ("urman.fullgame:scene/pw-forest", "bag") =>
                    ("Помочь Шурале", "Снимите петлю с корня, пока он держит ветку.", "pw-forest-bag-release", "ZoneHost/W01/Anchors/F14/BagSnagContact", "Застрявшая сумка"),
                ("urman.fullgame:scene/pw-river", "river-reflection") =>
                    ("Отражение мостков", "Посмотрите вниз на три столба. Что там под водой, слева от них?",
                        "pw-water-reflection", "ZoneHost/W02/W02World/ReflectionObservationStand", "Площадка у воды"),
                ("urman.fullgame:scene/pw-river", "river-reed") =>
                    ("Старый спуск", "Идите вдоль берега за камыши.", null, "ZoneHost/W02/Anchors/R04", "Тропа вдоль берега"),
                ("urman.fullgame:scene/pw-river", "river-approach") =>
                    ("Старый спуск", "За камышами найдите спуск к воде.", "pw-water-old-approach", null, "Сваи у берега"),
                ("urman.fullgame:scene/pw-river", "river-encounter") =>
                    ("Под настилом", RuntimeBridge.WaterEncounterActionCue, "pw-water-encounter", "ZoneHost/W02/W02World/FarPierLooseBoard", "Конец дальних мостков"),
                ("urman.fullgame:scene/pw-river", "river-exit") =>
                    ("Старый спуск", bridge.PhotoBookReturnDestination() is { } destination
                        ? $"Вернитесь {destination} через альбом."
                        : "Выйдите из снимка через альбом.", "pw-water-return", null, "Выход с берега"),
                ("urman.fullgame:scene/pw-house", "house-shutter") =>
                    ("Окно с геранью", "Загляните за синюю ставню.", "pw-house-shutter", null, "Синяя ставня"),
                ("urman.fullgame:scene/pw-house", "house-door-left") =>
                    ("Стул под яблоней", bridge.PhotoWorldFactObserved("house_door_right_seen")
                        ? "Посмотрите на стул от синей калитки."
                        : "Найдите в саду стул с фотографии.", "pw-house-door-left", "ZoneHost/W03/W03World/H02PassageFrame", "Синяя калитка"),
                ("urman.fullgame:scene/pw-house", "house-door-right") =>
                    ("Стул под яблоней", bridge.PhotoWorldFactObserved("house_door_left_seen")
                        ? "Посмотрите на стул от белой калитки."
                        : "Найдите в саду стул с фотографии.", "pw-house-door-right", "ZoneHost/W03/W03World/H03PassageFrame", "Белая калитка"),
                ("urman.fullgame:scene/pw-house", "house-camera") =>
                    ("Фотоаппарат у забора", RuntimeBridge.HouseCameraActionCue, "pw-house-camera-position", "ZoneHost/W03/W03World/GardenCamera", "Фотоаппарат"),
                ("urman.fullgame:scene/pw-house", "house-exit") =>
                    ("Кто снимал двор?", "Спросите у әби, для кого вынесли стул.", "pw-house-return", null, "Фотография в раме"),
                ("urman.fullgame:scene/pw-common", "common-places") =>
                    ("Дом за рекой", "Поднимитесь на холм и оглянитесь на реку.", "pw-common-three-places", "ZoneHost/W04/Anchors/C05", "Вершина холма"),
                ("urman.fullgame:scene/pw-common", "common-horizon") =>
                    ("Дом за рекой", "Посмотрите на дом за рекой.", "pw-common-horizon", "ZoneHost/W04/Anchors/C05", "Вершина холма"),
                ("urman.fullgame:scene/pw-common", "common-note") =>
                    ("Дом за рекой", "Снимите дом для Алсу.", "pw-common-note", "ZoneHost/W04/Anchors/C05", "Вершина холма"),
                ("urman.fullgame:scene/pw-common", "common-exit") =>
                    ("Дом за рекой", $"Вернитесь {bridge.PhotoBookReturnDestination() ?? "из снимка"}.", "pw-common-return", null, "Выход из снимка"),
                ("urman.fullgame:scene/pw-cellar", "cellar-order") =>
                    ("Домашние полки", "Возьмите со стола шкатулку әби.", "pw-cellar-order", "ZoneHost/W05/W05World/FamilyBoxStartPose", "Шкатулка"),
                ("urman.fullgame:scene/pw-cellar", "cellar-object") =>
                    ("Шкатулка со сколом", "Верните шкатулку на полку.", "pw-cellar-object", "ZoneHost/W05/W05World/FamilyBoxReturnedPose", "Подставка"),
                ("urman.fullgame:scene/pw-cellar", "cellar-response") =>
                    ("Чашка әби", "Присмотритесь к низкому столику.", "pw-cellar-response", null, "Чашка"),
                ("urman.fullgame:scene/pw-cellar", "cellar-exit") =>
                    ("Домой", "Вернитесь к крыльцу.", "pw-cellar-return", null, "Дверь в конце сеней"),
                _ => null
            };
        var returnPhoto = hint.Key is "river-exit" or "house-exit" or "common-exit" or "cellar-exit"
            ? bridge.CurrentPhotoBookVisitPhotoId : null;
        return target is { } step
            ? new("world-" + hint.Key, step.Title, step.Action, step.Interaction is null ? null : "urman.fullgame:interaction/" + step.Interaction,
                step.Anchor, TargetLabel: step.Label, BookPhotoId: returnPhoto,
                BookAction: returnPhoto is null ? PlayerBookAction.None : PlayerBookAction.Return)
            : null;
    }

    private static string? PhotoWorldQuestStatus(JsonElement state, string questId)
    {
        if (!state.TryGetProperty("quests", out var quests) || quests.ValueKind != JsonValueKind.Object
            || !quests.TryGetProperty(questId, out var quest) || quest.ValueKind != JsonValueKind.Object
            || !quest.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String) return null;
        return status.GetString();
    }
}
