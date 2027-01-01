using Godot;
using System.Threading.Tasks;
using Urman.Core.Persistence;

namespace Urman.Godot;

public partial class JournalUi : CanvasLayer, IAccessibilitySettingsTarget
{
    private const string AlsuAccountId = "urman.chapter1:knowledge/clue_alsu_heard_versions";
    private const string MaratNoticeId = "urman.oldpc:document/doc_marat_official_death_notice";
    private const string FirstConclusionId = "urman.chapter1:knowledge/clue_marat_versions_conflict";
    private Control _screen = null!;
    private Control _book = null!;
    private ItemList _entries = null!;
    private Label _title = null!;
    private RichTextLabel _body = null!;
    private DocumentImageReader _images = null!;
    private Label _source = null!;
    private VBoxContainer _tasks = null!;
    private Button _photoWorldHintButton = null!;
    private Label _photoWorldHintText = null!;
    private Button _close = null!;
    private SourceExcerptSelection _excerpts = null!;
    private TabBar _tabs = null!;
    private Control _readerArea = null!;
    private ScrollContainer _overview = null!;
    private ScrollContainer _comparison = null!;
    private readonly OptionButton[] _sourcePickers = new OptionButton[2];
    private readonly Button[] _sourceReadButtons = new Button[2];
    private readonly PanelContainer[] _recordCards = new PanelContainer[2];
    private readonly Label[] _recordCardTitles = new Label[2];
    private readonly Label[] _recordCardQuotes = new Label[2];
    private VBoxContainer _hypotheses = null!;
    private Label _comparisonFeedback = null!;
    private bool _comparing;
    private RuntimeBridge? _bridge;
    private object? _photoWorldHintSession;
    private string? _photoWorldHintKey;
    private string? _photoWorldHintContextKey;
    private int _photoWorldHintLevel;
    private IReadOnlyList<ResolvedJournalEntry> _projection = [];
    private Viewport? _refitViewport;
    private AccessibilitySettingsSnapshot _accessibility = AccessibilitySettingsSnapshot.Default;

    public int RenderedEntryCount => _projection.Count;

    public string? ActiveEntryId { get; private set; }

    /// <summary>The work list as plain text. The overview page draws rows now,
    /// so the projection joins them for callers that only read text.</summary>
    public string CurrentObjectiveText => _taskRows.Count == 0
        ? string.Empty
        : string.Join("\n", _taskRows.Select(RowText));

    private static string RowText(Control row) => row is HBoxContainer box
        ? string.Join(" ", box.GetChildren().OfType<Label>().Select(label => label.Text))
        : string.Empty;

    public string LearnedVocabularyText => BuildWordSummary();

    private AudioStreamPlayer? _foley;

    public override void _EnterTree() => BindRefitSignal();

    public override void _Ready()
    {
        SetProcessInput(false);
        AddToGroup("journal_ui");
        _foley = UiFoley.Attach(this);
        AddToGroup(AccessibilityPresentation.TargetGroup);
        _screen = GetNode<Control>("Screen");
        _book = GetNode<Control>("Screen/Book");
        _entries = GetNode<ItemList>("Screen/Book/Layout/WorkArea/Entries");
        _entries.AddThemeFontSizeOverride("font_size", 22);
        _title = GetNode<Label>("Screen/Book/Layout/WorkArea/Reader/Title");
        _body = GetNode<RichTextLabel>("Screen/Book/Layout/WorkArea/Reader/Body");
        _body.AddThemeFontSizeOverride("normal_font_size", UrmanUiTheme.Size.WorldPrompt);
        _images = DocumentImageReader.Attach(_body);
        _source = GetNode<Label>("Screen/Book/Layout/WorkArea/Reader/Source");
        _source.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _source.GetParent().MoveChild(_source, _title.GetIndex() + 1);
        // The tab names the page. Learned words have their own searchable tab.
        GetNode<Label>("Screen/Book/Layout/Overview/Contents/Objective").Hide();
        GetNode<Label>("Screen/Book/Layout/Overview/Contents/Vocabulary").Hide();
        _tasks = GetNode<VBoxContainer>("Screen/Book/Layout/Overview/Contents/TaskList");
        _close = GetNode<Button>("Screen/Book/Layout/Header/Close");
        _close.AddThemeFontSizeOverride("font_size", UrmanUiTheme.Size.Button);
        _excerpts = SourceExcerptSelection.Attach(_body, _close);
        _excerpts.SelectionModeChanged += _ => RefreshCloseHint();
        RefreshCloseHint();
        BuildComparisonUi();
        BuildNotebookUi();
        BuildVocabularyUi();
        BuildInventoryUi();
        BuildPhotoBookUi();
        BuildTaskSpread();
        BuildPhotoWorldHintUi();
        BuildJournalNavigation();
        _close.Pressed += Close;
        _entries.ItemSelected += SelectEntry;
        BindRefitSignal();
        ApplyAccessibilitySettings(FindPlayer()?.Accessibility ?? AccessibilitySettingsSnapshot.Default);
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        _accessibility = settings;
        RefitToViewport();
        AccessibilityPresentation.ApplyToControl(_book, settings);
        ApplyNotebookPresentation();
        ApplyVocabularyPresentation();
        ApplyPhotoBookPresentation(settings);
        ApplyJournalNavigation();
        FitTaskSpread();
        _excerpts?.ApplyPresentation();
        _map?.ApplyAccessibilitySettings(settings);
    }

    internal static bool JournalOpensBook(RuntimeBridge bridge, PlayerMission? mission, out string? photoId)
    {
        photoId = bridge.CurrentPhotoBookVisitPhotoId
            ?? (mission is { BookAction: not PlayerBookAction.None } ? mission.BookPhotoId : null);
        if (!bridge.CanInspectReceivedPhotoBook) return false;
        // The porch is also the ordinary front door. Keep E for the house.
        if (photoId is null && bridge.CurrentZoneId == MissionStreetZone
            && bridge.ActiveSceneId == "urman.fullgame:scene/pw-home"
            && bridge.AtUnfinishedCellarEntry())
            photoId = "P-CELLAR";
        return photoId is not null || mission is { InteractionId: null, AnchorPath: null };
    }

    public override void _Input(InputEvent inputEvent)
    {
        // A focused control can consume the event before the player sees it.
        // Observe the device without taking the event away from that control.
        if (!_screen.Visible || FindPlayer() is not { } player) return;
        var previous = player.CurrentInputDevice;
        player.ObserveInputDevice(inputEvent);
        if (previous == player.CurrentInputDevice) return;
        RefreshCloseHint();
        RefreshQuickAccessLabels();
        RefreshJournalNavigation();
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (inputEvent.IsActionPressed("inventory"))
        {
            FindPlayer()?.ObserveInputDevice(inputEvent);
            ToggleQuickAccessPage(6);
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed("map"))
        {
            FindPlayer()?.ObserveInputDevice(inputEvent);
            ToggleQuickAccessPage(3);
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed("journal"))
        {
            FindPlayer()?.ObserveInputDevice(inputEvent);
            if (_screen.Visible)
            {
                Close();
            }
            else if (FindPlayer() is not { ModalOpen: true }
                     && GetTree().GetFirstNodeInGroup("runtime_bridge") is RuntimeBridge bridge)
            {
                var mission = CurrentPlayerMission(bridge);
                if (JournalOpensBook(bridge, mission, out var photoId))
                    OpenPhotoBook(bridge, photoId, focusEntry: photoId == "P-CELLAR"
                        && mission?.BookPhotoId != photoId);
                else
                {
                    if (mission is not null) _tabs.CurrentTab = 2;
                    Open(bridge);
                }
            }

            GetViewport().SetInputAsHandled();
        }
        else if (_screen.Visible && inputEvent.IsActionPressed("ui_cancel"))
        {
            if (_bookInspectionView is not null) ReturnFromBookInspection();
            else if (IsReadingAlbumImage) ClosePhotoBookImageReader(returnFocus: true);
            else if (IsPhotoBookReturnConfirmationCurrent()) CancelPhotoBookReturn();
            else Close();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        if (!_screen.Visible) _map.TrackExploration();
        if (_bookInspectionView is not null) RefreshBookInspection();
    }

    public void Open(RuntimeBridge bridge, string? selectedEntryId = null, string? selectedPhotoId = null)
    {
        ClosePhotoBookImageReader();
        RefreshCloseHint();
        RefreshQuickAccessLabels();
        if (_bridge is not null) _bridge.RuntimeStateChanged -= OnRuntimeStateChanged;
        _bridge = bridge;
        _bridge.RuntimeStateChanged += OnRuntimeStateChanged;
        PrepareJournalSections();
        ResetPhotoWorldHintDisclosure();
        if (selectedEntryId is not null)
        {
            _notebookSection.Select(0);
            ActiveEntryId = selectedEntryId;
            _tabs.CurrentTab = 0;
        }
        Refresh();
        if (selectedPhotoId is null && selectedEntryId is null && _taskPhotoId == "S-NOW")
            selectedPhotoId = _taskPhotoId;
        if (selectedPhotoId is { } requestedPhotoId
            && !_notesLoadInProgress
            && !bridge.IsPhotoBookProjectionDeferred
            && bridge.SessionIdentity is { } session
            && ReferenceEquals(_photoBookSession, session))
        {
            var matchingPhotoIndex = -1;
            for (var index = 0; index < _photoBookProjection.Count; index++)
            {
                if (_photoBookProjection[index].PhotoId != requestedPhotoId) continue;
                matchingPhotoIndex = index;
                break;
            }
            if (matchingPhotoIndex >= 0)
            {
                if (_photoBookSelectedId != requestedPhotoId)
                {
                    _photoBookRefreshing = true;
                    _photoBookList.Select(matchingPhotoIndex);
                    _photoBookRefreshing = false;
                    SelectPhotoBookPhoto(matchingPhotoIndex);
                }
                _photoBookList.EnsureCurrentIsVisible();
            }
        }
        if (_projection.Count == 0 && _tabs.CurrentTab == 0) _tabs.CurrentTab = 2;
        UiFoley.Play(_foley, selectedPhotoId is null ? "paper_open" : "album_open");
        _screen.Visible = true;
        UrmanUiTheme.PlayOpen(_book, _accessibility.ReducedMotion);
        SetPlayerModal(true);
        FocusCurrentPage();
    }

    // The full-size field comparison belongs to the album. Unlike holding a
    // single print at the table, Cancel returns to the selected album page.
    private bool IsReadingAlbumImage => (!_focusedPhotoInspection || HoldingFieldPrint)
        && _photoBookImageReaderHeader?.IsVisibleInTree() == true;

    private void RefreshCloseHint()
    {
        var gamepad = FindPlayer()?.CurrentInputDevice == "gamepad";
        var cancel = MainMenuUi.CancelHint(gamepad);
        var journal = InputBindingService.ActionHint("journal", gamepad);
        var back = _excerpts.Selecting || _bookInspectionView is not null || IsReadingAlbumImage || IsPhotoBookReturnConfirmationCurrent();
        _close.Text = $"Закрыть   {(back ? journal : cancel).Trim('[', ']')}";
        _close.TooltipText = back ? $"Назад {cancel}" : $"Закрыть {journal}";
    }

    public override void _ExitTree()
    {
        UnbindRefitSignal();
        CloseBookInspection();
        if (_bridge is not null) _bridge.RuntimeStateChanged -= OnRuntimeStateChanged;
        _bridge = null;
    }

    private void OnRuntimeStateChanged()
    {
        if (_bridge?.SessionIdentity is null)
        {
            ResetPhotoWorldHintDisclosure();
        }
        if (IsInsideTree() && _screen.Visible && !_comparing) Refresh();
    }

    public void Refresh()
    {
        // A candidate kernel is provisional until physical load validation has
        // succeeded. Tab changes and state callbacks share this same boundary.
        if (_notesLoadInProgress || _bridge?.SessionIdentity is null) return;
        var sources = _bridge.JournalEntries();
        // Keep both discoveries in the save. Once the detail is known it replaces the question here.
        _sourceProjection = _bridge.IsPhotoWorldsCampaign ? sources.Where(entry => entry.EntryId switch
        {
            "urman.chapter1:knowledge/observation-bench-plank" => !sources.Any(e => e.EntryId == "urman.chapter1:knowledge/discovery-zirat-outer-rest-bench"),
            "urman.chapter1:knowledge/observation-well-tie" => !sources.Any(e => e.EntryId == "urman.chapter1:knowledge/discovery-arrival-insulated-well"),
            "urman.chapter1:knowledge/observation-branch-overlap" => !sources.Any(e => e.EntryId == "urman.chapter1:knowledge/discovery-kara-branch-profile"),
            _ => true
        }).ToArray() : sources;
        _projection = NotebookProjection();
        RefreshNotebookPages();
        RefreshPhotoBookPage();
        var objectives = _bridge?.ActiveObjectives() ?? [];
        var photoWorldQuestId = PhotoWorldHintQuestId(_bridge?.ActiveSceneId);
        var photoWorldObjective = photoWorldQuestId is null
            ? null
            : objectives.FirstOrDefault(objective => objective.QuestId == photoWorldQuestId);
        var photoWorldHint = _bridge?.CurrentPhotoWorldHint();
        var photoWorldHintContextKey = PhotoWorldHintContextKey(
            _bridge, photoWorldObjective, photoWorldHint?.Key);
        var mission = _bridge is { } missionBridge ? CurrentPlayerMission(missionBridge) : null;
        // An active investigation is not yet an actionable source comparison.
        // Use the same readiness gate as the comparison tab, including both sources.
        var canCompareRecords = (_bridge?.JournalActions([AlsuAccountId, MaratNoticeId]).Count ?? 0) > 0;
        var objectiveTitles = objectives
            .Where(objective => mission is null || objective.QuestId != photoWorldQuestId)
            .Where(objective => mission?.Id != "campaign-finished" || objective.QuestId != "urman.fullgame:quest/pw-w05")
            .Select(objective =>
            objective.QuestId == "urman.chapter1:quest/quest_marat_first_contradiction"
                && objective.ObjectiveId == "find-contradiction" && !canCompareRecords
                ? "Выяснить, что случилось с Маратом."
                : objective.Title).ToList();
        if (mission?.Id == "campaign-finished" && _bridge is { } home
            && home.PhotoWorldFactObserved("family_box_opened") && PhotoBookCellarMission(home) is { } extra)
            objectiveTitles.Add(extra.Action);
        // The task row below already shows the delivered count.
        var fence = _bridge?.TamaraFenceSnapshotNow();
        if (fence is { Crashed: true, Repaired: false } && _bridge is { } fenceBridge)
        {
            var genericTitle = fenceBridge.ResolveText("urman.chapter1:text/objective-tamara-fence-boards");
            objectiveTitles.RemoveAll(title => title == genericTitle);
        }
        // The arrival is still a personal scene. Present its authored next action
        // before the investigation objective, without creating another quest state.
        if (mission is not null)
        {
            if (_bridge?.CanInspectReceivedPhotoBook != true)
                objectiveTitles = [mission.Action];
            else
                objectiveTitles.Insert(0, mission.Action);
        }
        else if (FamilyHomeObjectiveText() is { } familyObjective)
            objectiveTitles.Insert(0, familyObjective);
        RefreshTaskList(
            objectiveTitles.Distinct(StringComparer.Ordinal).ToList(),
            fence,
            photoWorldHint,
            photoWorldHintContextKey,
            mission);
        RefreshVocabularyPage();
        var indexHadFocus = _entries.HasFocus();
        _entries.Clear();
        for (var index = 0; index < _projection.Count; index++)
        {
            _entries.AddItem(EntryListTitle(_projection[index]));
        }
        // A single entry already has its title in the reader. Keep the model
        // populated for direct selection and comparison, without a second copy.
        _entries.Visible = _projection.Count > 1;
        if (indexHadFocus && !_entries.Visible && _tabs.CurrentTab == 0) FocusJournalNavigation();
        if (_notebookSection.Selected == 0)
            _notebookSection.Text = _sourceProjection.Count <= 1 ? "Разделы" : _notebookSection.GetItemText(0);

        RefreshComparisonSources();

        if (_projection.Count == 0)
        {
            ActiveEntryId = null;
            _excerpts.Clear();
            _images.SetImages(null);
            SetNotebookPaper(null);
            _title.Text = _notebookSection.GetItemText(_notebookSection.Selected);
            _body.Text = _notebookSection.Selected switch
            {
                1 => "Пока нет записей о людях. Разговоры постепенно заполнят эту страницу.",
                2 => "Пока нет адресов. Их можно узнать в разговоре или прочитать на табличке.",
                3 => "Пока нет источников. Прочитанные документы появятся здесь.",
                4 => "Пока нет заметок о местах. Осмотренные и записанные находки появятся здесь.",
                5 => "Пока нет наблюдений. Осматривайте предметы и проверяйте услышанное.",
                _ => "Пока нет записей. Разговоры, документы и находки постепенно заполнят книжку."
            };
            _source.Text = string.Empty;
            _source.Visible = false;
            return;
        }

        var selected = _projection.ToList().FindIndex(entry => entry.EntryId == ActiveEntryId);
        if (selected < 0) selected = _projection.Count - 1;
        _entries.Select(selected);
        if (_entries.Visible) _entries.EnsureCurrentIsVisible();
        SelectEntry(selected);
    }

    public void RefreshProjection() => Refresh();

    /// <summary>
    /// The notebook's work list: one line per live objective, the first one
    /// marked as the thing Aidar is doing right now, plus the fence quest's own
    /// counter and a struck-through line once it is done. Rows are Labels, so
    /// the long ones wrap like every other page of the book.
    /// </summary>
    private void RefreshTaskList(
        IReadOnlyList<string> titles,
        RuntimeBridge.TamaraFenceSnapshot? fence,
        RuntimeBridge.PhotoWorldHintProjection? photoWorldHint,
        string? photoWorldHintContextKey,
        PlayerMission? mission)
    {
        var gamepad = GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player
            && player.CurrentInputDevice == "gamepad";
        var journalHint = InputBindingService.ActionHint("journal", gamepad);
        foreach (var row in _taskRows)
        {
            if (GodotObject.IsInstanceValid(row)) row.QueueFree();
        }
        _taskRows.Clear();
        PrepareTaskSpread(mission);
        if (titles.Count == 0 && fence is not { Crashed: true }
            && !(photoWorldHint is { } prologueHint && prologueHint.Key.StartsWith("prologue-", StringComparison.Ordinal)
                && _bridge?.SessionIdentity is not null
                && photoWorldHintContextKey is not null
                && photoWorldHintContextKey == PhotoWorldHintContextKey(_bridge, null, prologueHint.Key)))
        {
            AddTaskRow("—", "Пока никаких дел.", new Color(.62f, .58f, .48f), 18);
        }

        var colours = UrmanUiTheme.Colours(_accessibility);
        if (mission is not null)
            AddTaskRow("", mission.Id == "campaign-finished" ? $"АКТ I ЗАВЕРШЁН · {mission.Title}" : mission.Title,
                colours.Text, _photoTaskPage ? 52 : 22, heading: _photoTaskPage);
        for (var index = 0; index < titles.Count; index++)
        {
            if (index == 1 && mission is not null)
                AddTaskRow("", "ДРУГИЕ ДЕЛА", colours.TextMuted, 16);
            var current = index == 0;
            var text = titles[index].Replace("[J]", journalHint, StringComparison.Ordinal);
            if (current && _photoTaskPage)
                AddTaskRow("", text, colours.Text, 30);
            else
                AddTaskRow(current ? "●" : "•", text,
                    current ? new Color(.95f, .83f, .56f) : new Color(.86f, .82f, .72f),
                    current ? 20 : 18, indent: current ? 0 : 12);
        }

        RefreshSchoolCopyTracking(mission is not null && titles.Count > 0 ? 2 : 1, mission);
        if (fence is { Repaired: true })
        {
            AddTaskRow("✓", "Доски для забора переданы Тамаре Геннадьевне.",
                new Color(.62f, .72f, .62f), 17, indent: 12);
        }
        else if (fence is { Crashed: true })
        {
            AddTaskRow("•", $"Забор Тамары Геннадьевны · Передано {fence.Delivered} из 6 · С собой {fence.Carried}",
                new Color(.86f, .82f, .72f), 18, indent: 12);
            AddTaskRow("·", fence.Carried + fence.Delivered >= 6
                    ? "Отнесите доски Тамаре Геннадьевне."
                    : "Поищите целые доски у сараев и поленницы по дороге к дому бабая.",
                new Color(.66f, .62f, .52f), 16, indent: 26);
        }

        SyncPhotoWorldHint(photoWorldHint, photoWorldHintContextKey);
        // Append after the task rows. In the completed W01 exit context there
        // is no active W01 row, so this must not look like another quest's cue.
        if (IsInstanceValid(_photoWorldHintButton) && IsInstanceValid(_photoWorldHintText))
        {
            _tasks.MoveChild(_photoWorldHintButton, _tasks.GetChildCount() - 1);
            _tasks.MoveChild(_photoWorldHintText, _tasks.GetChildCount() - 1);
        }
    }

    private readonly List<Control> _taskRows = [];

    private void AddTaskRow(string marker, string text, Color colour, int fontSize, int indent = 0,
        bool heading = false)
    {
        var row = new HBoxContainer { Name = "TaskRow" };
        _tasks.AddChild(row);
        row.AddThemeConstantOverride("separation", 10);
        if (indent > 0)
        {
            var spacer = new Control { CustomMinimumSize = new Vector2(indent, 0) };
            row.AddChild(spacer);
        }

        if (marker.Length > 0 || !_photoTaskPage)
        {
            var markerLabel = new Label
            {
                Text = marker,
                CustomMinimumSize = new Vector2(16, 0),
                VerticalAlignment = VerticalAlignment.Top,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            markerLabel.AddThemeFontSizeOverride("font_size", fontSize);
            markerLabel.AddThemeColorOverride("font_color", colour);
            row.AddChild(markerLabel);
        }
        var textLabel = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        textLabel.AddThemeFontSizeOverride("font_size", fontSize);
        textLabel.AddThemeColorOverride("font_color", colour);
        if (heading)
        {
            textLabel.AddThemeFontOverride("font",
                _accessibility.HighContrast ? UrmanUiTheme.BodyBoldFont : UrmanUiTheme.TitleFont);
            textLabel.AddThemeStyleboxOverride("normal", new StyleBoxEmpty { ContentMarginBottom = 24 });
            row.Draw += () =>
            {
                var y = row.Size.Y - 3;
                row.DrawLine(new Vector2(0, y), new Vector2(88, y),
                    _accessibility.HighContrast ? UrmanUiTheme.HighContrast.Focus : JournalGold, 3);
            };
        }
        else if (_photoTaskPage) textLabel.AddThemeConstantOverride("line_spacing", 4);
        row.AddChild(textLabel);
        // Rows are rebuilt after the journal's initial accessibility pass.
        AccessibilityPresentation.ApplyToControl(row, _accessibility);
        _taskRows.Add(row);
    }

    private void BuildPhotoWorldHintUi()
    {
        _photoWorldHintButton = new Button
        {
            Name = "PhotoWorldHintRequest",
            FocusMode = Control.FocusModeEnum.All,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Visible = false
        };
        _photoWorldHintButton.Pressed += OnPhotoWorldHintPressed;
        _tasks.AddChild(_photoWorldHintButton);

        _photoWorldHintText = new Label
        {
            Name = "PhotoWorldHintText",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        _photoWorldHintText.AddThemeFontSizeOverride("font_size", 17);
        _tasks.AddChild(_photoWorldHintText);
    }

    private void OnPhotoWorldHintPressed()
    {
        var bridge = _bridge;
        if (bridge is null || bridge.SessionIdentity is null) return;
        var hint = bridge.CurrentPhotoWorldHint();
        var photoWorldQuestId = PhotoWorldHintQuestId(bridge.ActiveSceneId);
        var activeObjective = photoWorldQuestId is null
            ? null
            : bridge.ActiveObjectives().FirstOrDefault(entry => entry.QuestId == photoWorldQuestId);
        var contextKey = PhotoWorldHintContextKey(bridge, activeObjective, hint?.Key);
        SyncPhotoWorldHint(hint, contextKey);
        if (hint is null || string.IsNullOrWhiteSpace(hint.Question)
            || string.IsNullOrWhiteSpace(hint.Area) || string.IsNullOrWhiteSpace(hint.Action))
        {
            return;
        }

        _photoWorldHintLevel = _photoWorldHintLevel >= 3 ? 0 : _photoWorldHintLevel + 1;
        PresentPhotoWorldHint(hint);
        _photoWorldHintButton.GrabFocus();
    }

    private void SyncPhotoWorldHint(RuntimeBridge.PhotoWorldHintProjection? hint, string? contextKey)
    {
        var session = _bridge?.SessionIdentity;
        if (hint is null || session is null || contextKey is null)
        {
            ResetPhotoWorldHintDisclosure();
            return;
        }

        if (!ReferenceEquals(session, _photoWorldHintSession)
            || !string.Equals(hint.Key, _photoWorldHintKey, StringComparison.Ordinal)
            || !string.Equals(contextKey, _photoWorldHintContextKey, StringComparison.Ordinal))
        {
            _photoWorldHintSession = session;
            _photoWorldHintKey = hint.Key;
            _photoWorldHintContextKey = contextKey;
            _photoWorldHintLevel = 0;
        }

        _photoWorldHintButton.Visible = true;
        PresentPhotoWorldHint(hint);
    }

    private void PresentPhotoWorldHint(RuntimeBridge.PhotoWorldHintProjection hint)
    {
        var bridge = _bridge;
        if (bridge is null || !IsInstanceValid(_photoWorldHintButton)
            || !IsInstanceValid(_photoWorldHintText)) return;

        _photoWorldHintButton.Text = bridge.ResolveText(_photoWorldHintLevel switch
        {
            0 => "urman.fullgame:text/pw-hint-show",
            3 => "urman.fullgame:text/pw-hint-hide",
            _ => "urman.fullgame:text/pw-hint-more"
        });
        _photoWorldHintText.Text = _photoWorldHintLevel switch
        {
            1 => hint.Question,
            2 => hint.Area,
            3 => hint.Action,
            _ => string.Empty
        };
        _photoWorldHintText.Visible = _photoWorldHintLevel > 0;
    }

    private void ResetPhotoWorldHintDisclosure()
    {
        _photoWorldHintSession = null;
        _photoWorldHintKey = null;
        _photoWorldHintContextKey = null;
        _photoWorldHintLevel = 0;
        if (IsInstanceValid(_photoWorldHintButton))
        {
            _photoWorldHintButton.Visible = false;
            _photoWorldHintButton.Text = _bridge?.ResolveText("urman.fullgame:text/pw-hint-show") ?? string.Empty;
        }
        if (IsInstanceValid(_photoWorldHintText))
        {
            _photoWorldHintText.Text = string.Empty;
            _photoWorldHintText.Visible = false;
        }
    }

    private static string? PhotoWorldHintContextKey(
        RuntimeBridge? bridge,
        ResolvedObjectiveEntry? activeObjective,
        string? hintKey)
    {
        if (bridge is null || hintKey is null) return null;
        if (hintKey.StartsWith("prologue-", StringComparison.Ordinal))
            return bridge.ActiveSceneId == "urman.fullgame:scene/pw-prologue"
                ? $"{bridge.ActiveSceneId}\u001f{hintKey}"
                : null;
        if (hintKey == "exit")
        {
            if (bridge.ActiveSceneId != "urman.fullgame:scene/pw-forest") return null;
            var state = bridge.SelectRuntimeState();
            if (state.TryGetProperty("quests", out var quests)
                && quests.ValueKind == System.Text.Json.JsonValueKind.Object
                && quests.TryGetProperty("urman.fullgame:quest/pw-w01", out var quest)
                && quest.ValueKind == System.Text.Json.JsonValueKind.Object
                && quest.TryGetProperty("status", out var status)
                && status.GetString() == "completed")
            {
                return $"{bridge.ActiveSceneId}\u001furman.fullgame:quest/pw-w01\u001fcompleted-context";
            }
            return null;
        }

        return activeObjective is null
            ? null
            : $"{bridge.ActiveSceneId}\u001f{activeObjective.QuestId}\u001factive\u001f{activeObjective.ObjectiveId}";
    }

    private static string? PhotoWorldHintQuestId(string? activeSceneId) => activeSceneId switch
    {
        "urman.fullgame:scene/pw-forest" => "urman.fullgame:quest/pw-w01",
        "urman.fullgame:scene/pw-river" => "urman.fullgame:quest/pw-w02",
        "urman.fullgame:scene/pw-house" => "urman.fullgame:quest/pw-w03",
        "urman.fullgame:scene/pw-common" => "urman.fullgame:quest/pw-w04",
        "urman.fullgame:scene/pw-cellar" => "urman.fullgame:quest/pw-w05",
        _ => null
    };

    private string? FamilyHomeObjectiveText()
    {
        if (_bridge is not { } bridge) return null;
        var state = bridge.SelectRuntimeState();
        if (state.TryGetProperty("beats", out var beats)
            && beats.TryGetProperty("urman.chapter1:beat/house-warmth-and-pause", out var beat)
            && (beat.ValueKind == System.Text.Json.JsonValueKind.String ? beat.GetString() == "completed"
                : beat.TryGetProperty("state", out var value) && value.GetString() == "completed")) return null;
        var invitationRead = state.TryGetProperty("knowledge", out var knowledge)
            && knowledge.TryGetProperty("urman.chapter1:knowledge/family_home_invitation", out var invitation)
            && invitation.TryGetProperty("status", out var status) && status.GetString() == "confirmed";
        // Earlier saves recorded this same spoken invitation as warning_heard.
        // Reading that earned state preserves the reminder without creating progress.
        var earlierInvitation = state.TryGetProperty("npc", out var people)
            && people.TryGetProperty("urman.chapter1:character/gulsina", out var gulsina)
            && gulsina.TryGetProperty("warning_heard", out var heard)
            && heard.ValueKind == System.Text.Json.JsonValueKind.True;
        if (!invitationRead && !earlierInvitation) return null;
        return bridge.ResolveText("urman.chapter1:text/objective-family-home-"
            + (bridge.CurrentZoneId == "house_old_pc" ? "inside" : "outside"));
    }

    private void SelectEntry(long index)
    {
        if (index < 0 || index >= _projection.Count)
        {
            return;
        }

        var entry = _projection[(int)index];
        var displayedBody = DisplayJournalText(SourceExcerptSelection.FormatPlainSourceText(entry.Body));
        var sameSourceBody = _screen.Visible && ActiveEntryId == entry.EntryId && _body.Text == displayedBody;
        ActiveEntryId = entry.EntryId;
        _title.Text = entry.Title;
        SetNotebookPaper(entry);
        if (!sameSourceBody)
        {
            _body.Text = displayedBody;
            _images.SetImages(entry.Images);
        }
        // Only a displayed original document may produce an excerpt. A clue's
        // summary is a different entry, even when it names the same source.
        _excerpts.Bind(_bridge, entry.EntryId == entry.SourceId
            && entry.EntryId.Contains(":document/", StringComparison.Ordinal) ? entry.EntryId : null);
        var sameSource = entry.EntryId == entry.SourceId && entry.Title == entry.SourceTitle;
        var status = entry.Status switch
        {
            "hypothesis" => "Версия",
            "confirmed" when !sameSource => "Подтверждено",
            "contradicted" => "Пересмотрено",
            _ => null
        };
        var sourceText = sameSource
            ? status ?? (entry.EntryId.Contains(":document/", StringComparison.Ordinal) ? "Документ" : string.Empty)
            : (status is null ? string.Empty : status + " · ") + entry.SourceTitle;
        if ((entry.SourceId == AlsuAccountId || entry.SourceId == MaratNoticeId)
            && _sourceProjection.Any(source => source.SourceId == AlsuAccountId)
            && _sourceProjection.Any(source => source.SourceId == MaratNoticeId)
            && !_sourceProjection.Any(source => source.EntryId == FirstConclusionId))
            sourceText += (sourceText.Length == 0 ? "" : "\n") + "Теперь обе записи у меня. Открою «Сопоставить» и проверю, что справка не объясняет.";
        _source.Text = sourceText;
        _source.Visible = sourceText.Length > 0;
    }

    private static string EntryListTitle(ResolvedJournalEntry entry) => entry.Status switch
    {
        "hypothesis" => "Версия: " + entry.Title,
        "contradicted" => "Пересмотрено: " + entry.Title,
        _ => entry.Title
    };

    private string DisplayJournalText(string text) => text.Replace("[J]",
        InputBindingService.ActionHint("journal", FindPlayer()?.CurrentInputDevice == "gamepad"),
        StringComparison.Ordinal);

    private void BuildComparisonUi()
    {
        var layout = GetNode<VBoxContainer>("Screen/Book/Layout");
        _readerArea = GetNode<Control>("Screen/Book/Layout/WorkArea");
        _overview = GetNode<ScrollContainer>("Screen/Book/Layout/Overview");
        _overview.GetVScrollBar().FocusMode = Control.FocusModeEnum.All;
        // Keep the existing page indices and TabChanged contracts. The
        // visible navigation lives in the original journal header.
        _tabs = new TabBar { Name = "Tabs", Visible = false, FocusMode = Control.FocusModeEnum.None };
        _tabs.AddTab("Записи");
        _tabs.AddTab("Сопоставить");
        _tabs.AddTab("Дела");
        layout.AddChild(_tabs);
        layout.MoveChild(_tabs, _readerArea.GetIndex());
        _comparison = new ScrollContainer { Name = "Comparisons", Visible = false,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        layout.AddChild(_comparison);
        var contents = new VBoxContainer { Name = "Layout", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        contents.AddThemeConstantOverride("separation", 14);
        _comparison.AddChild(contents);
        // ACT1-UI.4/J2: the spread reads as Aidar's own page, not a candidate
        // picker: a spoken account and a read document are both records here.
        contents.AddChild(new Label { Text = "Кладу рядом две записи — из разговора или с бумаги — и смотрю, что из них следует.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart });
        for (var i = 0; i < 2; i++)
        {
            var slot = i;
            var row = new HBoxContainer { Name = $"Source{i + 1}" };
            contents.AddChild(row);
            var picker = new OptionButton { Name = "Source", FitToLongestItem = false,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true };
            _sourcePickers[i] = picker;
            row.AddChild(picker);
            picker.ItemSelected += _ => RefreshHypotheses();
            var read = new Button { Text = "Перечитать", Visible = false };
            _sourceReadButtons[i] = read;
            row.AddChild(read);
            read.Pressed += () =>
            {
                if (SelectedSource(slot) is not { } id) return;
                _notebookSection.Select(0);
                _projection = _sourceProjection;
                Refresh();
                var index = _projection.ToList().FindIndex(entry => entry.SourceId == id);
                if (index < 0) return;
                _entries.Select(index);
                SelectEntry(index);
                _tabs.CurrentTab = 0;
            };
            var card = new PanelContainer { Name = $"RecordCard{i + 1}", Visible = false };
            card.AddThemeStyleboxOverride("panel", UrmanUiTheme.PlateBox(
                new Color(1f, 1f, 1f, .05f), new Color(1f, 1f, 1f, .16f), 1,
                marginX: UrmanUiTheme.Space.M, marginY: UrmanUiTheme.Space.S));
            contents.AddChild(card);
            var cardText = new VBoxContainer { Name = "Text" };
            cardText.AddThemeConstantOverride("separation", 4);
            card.AddChild(cardText);
            _recordCards[i] = card;
            _recordCardTitles[i] = new Label { Name = "Title", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            _recordCardTitles[i].AddThemeFontSizeOverride("font_size", 18);
            cardText.AddChild(_recordCardTitles[i]);
            _recordCardQuotes[i] = new Label { Name = "Quote", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            _recordCardQuotes[i].AddThemeFontSizeOverride("font_size", 15);
            _recordCardQuotes[i].AddThemeColorOverride("font_color", new Color(.82f, .78f, .68f));
            cardText.AddChild(_recordCardQuotes[i]);
        }
        _hypotheses = new VBoxContainer { Name = "Hypotheses" };
        _hypotheses.AddThemeConstantOverride("separation", 10);
        contents.AddChild(_hypotheses);
        _comparisonFeedback = new Label { Name = "Feedback", FocusMode = Control.FocusModeEnum.All, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        contents.AddChild(_comparisonFeedback);
        _tabs.TabChanged += index =>
        {
            _readerArea.Visible = index == 0;
            _comparison.Visible = index == 1;
            _overview.Visible = index == 2;
        };
    }

    private void FocusCurrentPage()
    {
        if (_tabs.CurrentTab == PhotoBookTabIndex) FocusPhotoBookPage();
        else if (_tabs.CurrentTab == 6) FocusInventoryPage();
        else if (_tabs.CurrentTab == 5) _wordSearch.GrabFocus();
        else if (_tabs.CurrentTab == 4) _notesText.GrabFocus();
        else if (_tabs.CurrentTab == 3) _map.FocusSketch();
        else if (_tabs.CurrentTab == 1) _sourcePickers[0].GrabFocus();
        else if (_tabs.CurrentTab == 2)
        {
            if (FocusSchoolCopyTracking()) return;
            var scrollBar = _overview.GetVScrollBar();
            if (IsInstanceValid(_photoWorldHintButton) && _photoWorldHintButton.Visible)
                _photoWorldHintButton.GrabFocus();
            else if (scrollBar.IsVisibleInTree()) scrollBar.GrabFocus();
            else FocusJournalNavigation();
        }
        else if (_entries.Visible) _entries.GrabFocus();
        else if (_body.IsVisibleInTree() && _body.GetVScrollBar().IsVisibleInTree()) _body.GrabFocus();
        else FocusJournalNavigation();
    }

    private string? SelectedSource(int slot)
    {
        var picker = _sourcePickers[slot];
        return picker.Selected > 0 ? picker.GetItemMetadata(picker.Selected).AsString() : null;
    }

    private void RefreshComparisonSources()
    {
        for (var i = 0; i < 2; i++)
        {
            var selected = SelectedSource(i);
            var picker = _sourcePickers[i];
            picker.Clear();
            picker.AddItem(i == 0 ? "Первая запись…" : "Вторая запись…");
            foreach (var entry in _sourceProjection.DistinctBy(entry => entry.SourceId))
            {
                picker.AddItem(EntryListTitle(entry));
                var index = picker.ItemCount - 1;
                picker.SetItemMetadata(index, entry.SourceId);
                picker.SetItemTooltip(index, EntryListTitle(entry));
                if (entry.SourceId == selected) picker.Select(index);
            }
        }
        // On the first case, place the two earned records on the page once.
        // The player's later choices remain untouched.
        if (SelectedSource(0) is null && SelectedSource(1) is null)
        {
            var firstPair = new[] { AlsuAccountId, MaratNoticeId };
            if (firstPair.All(id => _sourceProjection.Any(entry => entry.SourceId == id)))
            {
                for (var slot = 0; slot < firstPair.Length; slot++)
                {
                    var picker = _sourcePickers[slot];
                    for (var index = 1; index < picker.ItemCount; index++)
                        if (picker.GetItemMetadata(index).AsString() == firstPair[slot])
                        {
                            picker.Select(index);
                            break;
                        }
                }
            }
        }
        RefreshHypotheses();
    }

    private void RefreshHypotheses()
    {
        foreach (var child in _hypotheses.GetChildren()) { _hypotheses.RemoveChild(child); child.QueueFree(); }
        RefreshRecordCards();
        var first = SelectedSource(0);
        var second = SelectedSource(1);
        if (first is null || second is null || first == second)
        {
            var heard = _sourceProjection.Any(entry => entry.SourceId == AlsuAccountId);
            var read = _sourceProjection.Any(entry => entry.SourceId == MaratNoticeId);
            _comparisonFeedback.Text = heard && !read
                ? "Слова Алсу записаны. Найду и прочитаю официальную справку о Марате, затем положу записи рядом."
                : read && !heard
                    ? "Справка записана. Поговорю с Алсу о том, что она слышала, затем сравню её слова с документом."
                    : "Для сравнения нужны две разные записи — например, услышанная и прочитанная.";
            return;
        }
        var actions = _bridge?.JournalActions(new[] { first, second }) ?? [];
        _comparisonFeedback.Text = actions.Count == 0
            ? ((first == AlsuAccountId && second == MaratNoticeId || first == MaratNoticeId && second == AlsuAccountId)
                && _sourceProjection.Any(entry => entry.EntryId == FirstConclusionId)
                ? "Вывод о справке уже записан в «Записях». С ним можно задать Наиле конкретный вопрос."
                : "Эти две записи я уже сверил, или они пока ни к чему не ведут. Перечитаю их, когда появится новый вопрос.")
            : "Что из этих двух записей следует вместе? Если версия не выдержит сверки, выберу другую.";
        foreach (var action in actions)
        {
            var button = new Button { Text = _bridge!.ResolveText(action.LabelTextId),
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Disabled = _comparing };
            button.Pressed += () => Compare(action, first, second);
            _hypotheses.AddChild(button);
        }
        AccessibilityPresentation.ApplyToControl(_comparison, _accessibility);
    }

    /// <summary>The chosen record as a short handwritten card: the saved title
    /// plus one trimmed line of the source itself, with its kind named.</summary>
    private void RefreshRecordCards()
    {
        for (var i = 0; i < 2; i++)
        {
            var id = SelectedSource(i);
            var entry = id is null
                ? null
                : _sourceProjection.FirstOrDefault(source => source.SourceId == id);
            _sourceReadButtons[i].Visible = _recordCards[i].Visible = entry is not null;
            if (entry is null) continue;
            _recordCardTitles[i].Text = entry.Title;
            _recordCardQuotes[i].Text =
                (entry.SourceId.Contains(":document/", StringComparison.Ordinal)
                    ? "Прочитанный документ" : "Моя запись")
                + ". «" + RecordExcerpt(entry) + "»";
        }
    }

    private string RecordExcerpt(ResolvedJournalEntry entry)
    {
        var plain = DisplayJournalText(SourceExcerptSelection.FormatPlainSourceText(entry.Body)).Replace("\r", string.Empty);
        var text = string.Join(" ", plain.Split('\n', StringSplitOptions.RemoveEmptyEntries)).Trim();
        const int limit = 150;
        if (text.Length <= limit) return text;
        var cut = text[..limit];
        var space = cut.LastIndexOf(' ');
        return (space > limit / 2 ? cut[..space] : cut).TrimEnd() + "…";
    }

    private async void Compare(CompiledInteractionContent action, string first, string second)
    {
        if (_comparing || _bridge is not { } bridge) return;
        _comparing = true;
        foreach (var picker in _sourcePickers) picker.Disabled = true;
        RefreshHypotheses();
        try
        {
            var committed = await bridge.CompareJournalSourcesAsync(action.Id, new[] { first, second });
            if (!IsInsideTree() || !IsInstanceValid(_screen) || _bridge != bridge || !_screen.Visible) return;
            Refresh();
            _comparisonFeedback.Text = committed
                ? bridge.ResolveText(action.JournalAction!.ResultTextId)
                : "Пока я выбирал, записи изменились. Выберу две записи заново.";
            _comparisonFeedback.GrabFocus();
        }
        finally
        {
            _comparing = false;
            foreach (var picker in _sourcePickers) if (IsInstanceValid(picker)) picker.Disabled = false;
            if (IsInstanceValid(_hypotheses))
                foreach (var child in _hypotheses.GetChildren().OfType<Button>()) child.Disabled = false;
        }
    }

    private async void Close() => await CloseAsync();

    private async Task<bool> CloseAsync(object? expectedSession = null, long? expectedPhotoBookGeneration = null)
    {
        bool SessionStillMatches() => (!expectedPhotoBookGeneration.HasValue
                || expectedPhotoBookGeneration.Value == _photoBookVisibilityGeneration)
            && (expectedSession is null || (_bridge is { IsPhotoBookProjectionDeferred: false } bridge
                && ReferenceEquals(bridge.SessionIdentity, expectedSession)));
        if (!SessionStillMatches()) return false;
        var draftSession = _notesSession;
        bool DraftSaved(bool saved)
        {
            if (!IsInsideTree() || !_screen.Visible || !SessionStillMatches()) return false;
            // The error and editable draft live on the notes page, even if the
            // player tried to close from the album while a write was pending.
            if (!saved && _notesDirty && !_notesLoadInProgress && draftSession is not null
                && ReferenceEquals(draftSession, _notesSession) && ReferenceEquals(draftSession, _bridge?.SessionIdentity))
            {
                _tabs.CurrentTab = 4;
                _notesText.GrabFocus();
            }
            return saved;
        }
        if (_notesSaving && !DraftSaved(await _notesSaveCompletion!.Task)) return false;
        if (!DraftSaved(await SaveNotebookDraftAsync())) return false;
        ClosePhotoBookImageReader();
        _screen.Visible = false;
        _excerpts.Clear();
        _images.SetImages(null);
        if (_bridge is not null) _bridge.RuntimeStateChanged -= OnRuntimeStateChanged;
        _bridge = null;
        SetPlayerModal(false);
        return true;
    }

    private FirstPersonController? FindPlayer() =>
        GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;

    private void SetPlayerModal(bool open)
    {
        SetProcessInput(open);
        FindPlayer()?.SetModalOpen(open);
    }

    private void ToggleQuickAccessPage(int tab)
    {
        if (_screen.Visible)
        {
            if (_tabs.CurrentTab == tab) Close();
            else { _tabs.CurrentTab = tab; FocusCurrentPage(); }
            return;
        }
        if (FindPlayer() is not { ModalOpen: false }
            || GetTree().GetFirstNodeInGroup("runtime_bridge") is not RuntimeBridge bridge) return;
        _tabs.CurrentTab = tab;
        Open(bridge);
    }

    private void RefitToViewport()
    {
        // The image reader closes as its screen exits, after the book has left the tree.
        if (!IsInsideTree() || _book is null || !_book.IsInsideTree())
        {
            return;
        }

        var viewport = _book.GetViewportRect().Size;
        if (viewport.X < 1 || viewport.Y < 1)
        {
            return;
        }
        if (RefitFocusedPhotoInspection(viewport)) return;

        var size = new Vector2(
            Mathf.Max(1f, Mathf.Min(viewport.X * .92f, 1776f * Mathf.Clamp((float)_accessibility.TextScale, 1f, 1.6f))),
            Mathf.Max(1f, Mathf.Min(viewport.Y * .92f, viewport.Y - 24f)));
        _book.AnchorLeft = 0.5f;
        _book.AnchorTop = 0.5f;
        _book.AnchorRight = 0.5f;
        _book.AnchorBottom = 0.5f;
        _book.OffsetLeft = -size.X / 2f;
        _book.OffsetTop = -size.Y / 2f;
        _book.OffsetRight = size.X / 2f;
        _book.OffsetBottom = size.Y / 2f;
        _book.PivotOffset = size / 2f;
    }

    private void BindRefitSignal()
    {
        if (!IsInsideTree() || _book is null || _refitViewport is not null)
        {
            return;
        }

        _refitViewport = GetViewport();
        _refitViewport.SizeChanged += RefitToViewport;
    }

    private void UnbindRefitSignal()
    {
        if (_refitViewport is null)
        {
            return;
        }

        _refitViewport.SizeChanged -= RefitToViewport;
        _refitViewport = null;
    }
}
