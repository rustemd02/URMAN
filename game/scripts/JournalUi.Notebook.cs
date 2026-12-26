using Godot;

namespace Urman.Godot;

public partial class JournalUi
{
    private IReadOnlyList<ResolvedJournalEntry> _sourceProjection = [];
    private OptionButton _notebookSection = null!;
    private bool _notebookPaper;
    private VBoxContainer _mapPage = null!;
    private SettlementMapControl _map = null!;
    private VBoxContainer _notesPage = null!;
    private TextEdit _notesText = null!;
    private Label _notesStatus = null!;
    private Button _notesSave = null!;
    private VBoxContainer _inventoryPage = null!, _inventoryItems = null!;
    private Label? _inventoryCarryHint;
    private object? _notesSession;
    private bool _notesDirty;
    private bool _notesLoading;
    private bool _notesSaving;
    private TaskCompletionSource<bool>? _notesSaveCompletion;
    private string _notesBaseline = string.Empty;
    private string _notesObservedText = string.Empty;
    private RuntimeBridge? _notesBoundaryBridge;
    private bool _notesLoadInProgress;
    private NotebookLoadDraft? _notesLoadDraft;
    private sealed record NotebookLoadDraft(string Text, string Baseline, string Status, bool Dirty);

    private void BuildNotebookUi()
    {
        TreeExiting += UnbindNotebookBoundary;
        var layout = GetNode<VBoxContainer>("Screen/Book/Layout");
        GetNode<Label>("Screen/Book/Layout/Header/Heading").Text = "ЗАПИСНАЯ КНИЖКА";
        // People, addresses and observations have projections of their own.
        // Even a single journal entry must leave the other sections reachable.
        _notebookSection = new OptionButton
        {
            Name = "NotebookSection", FitToLongestItem = true,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = "Разделы записной книжки"
        };
        _notebookSection.AddThemeFontSizeOverride("font_size", 22);
        foreach (var label in new[] { "Все записи", "Люди", "Адреса", "Источники", "Места", "Наблюдения" })
            _notebookSection.AddItem(label);
        layout.AddChild(_notebookSection);
        layout.MoveChild(_notebookSection, _readerArea.GetIndex());
        _notebookSection.ItemSelected += _ => { ActiveEntryId = null; Refresh(); };
        _tabs.AddTab("Карта");
        _tabs.AddTab("Заметки");
        _mapPage = new VBoxContainer { Name = "VillageMap", Visible = false,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        layout.AddChild(_mapPage);
        _map = new SettlementMapControl { Name = "Map", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _mapPage.AddChild(_map);
        _notesPage = new VBoxContainer { Name = "PersonalNotes", Visible = false,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        layout.AddChild(_notesPage);
        _notesPage.AddChild(new Label { Text = "Мои заметки", AutowrapMode = TextServer.AutowrapMode.WordSmart });
        _notesText = new TextEdit { Name = "Text", PlaceholderText = "Имена, вопросы, приметы по дороге…",
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, WrapMode = TextEdit.LineWrappingMode.Boundary };
        _notesPage.AddChild(_notesText);
        var footer = new HBoxContainer();
        _notesPage.AddChild(footer);
        _notesStatus = new Label { Name = "Status", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart };
        footer.AddChild(_notesStatus);
        _notesSave = new Button { Name = "Save", Text = "Записать" };
        footer.AddChild(_notesSave);
        _notesText.TextChanged += () =>
        {
            if (_notesLoading) return;
            // A Save in this same frame may already have observed this edit and
            // displayed its result. Its delayed signal must not erase that result.
            if (_notesObservedText == _notesText.Text) return;
            _notesObservedText = _notesText.Text;
            var wasDirty = _notesDirty;
            _notesDirty = HasNotebookDraftChanges();
            if (!_notesDirty)
            {
                if (wasDirty) _notesStatus.Text = string.Empty;
                return;
            }
            if (_notesText.Text.Length > 12000) _notesStatus.Text = "На странице помещается до 12000 знаков.";
            else if (_notesStatus.Text != "Есть новые незаписанные изменения")
                _notesStatus.Text = "Есть незаписанные изменения";
        };
        _notesSave.Pressed += async () => await SaveNotebookDraftAsync();
        _tabs.TabChanged += index =>
        {
            _notebookSection.Visible = index == 0;
            _mapPage.Visible = index == 3;
            _notesPage.Visible = index == 4;
            if (index != 0) _excerpts.Clear();
            if (_screen.Visible && index == 4) _notesText.GrabFocus();
        };
    }

    private void ApplyNotebookPresentation()
    {
        var colours = UrmanUiTheme.Colours(_accessibility);
        _close.AddThemeColorOverride("font_color", colours.Text);
        _tabs.AddThemeColorOverride("font_unselected_color",
            _accessibility.HighContrast ? colours.Text : colours.Text with { A = .85f });
        foreach (var state in new[] { "tab_selected", "tab_unselected", "tab_hovered" })
        {
            var tab = (StyleBox)UrmanUiTheme.For(_accessibility).GetStylebox(state, "TabBar").Duplicate();
            tab.ContentMarginLeft = tab.ContentMarginRight = UrmanUiTheme.Space.S + 2;
            _tabs.AddThemeStyleboxOverride(state, tab);
        }

        // The focused row carries the outline. A second full-height outline
        // around the whole column obscures which title was actually picked.
        _entries.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        var cursor = UrmanUiTheme.PlateBox(Colors.Transparent, colours.Focus,
            _accessibility.HighContrast ? 3 : 2, marginX: 0, marginY: 0);
        cursor.DrawCenter = false;
        _entries.AddThemeStyleboxOverride("cursor", cursor);
        _entries.AddThemeColorOverride("font_color", colours.Text);
        SetNotebookPaper(_projection.FirstOrDefault(item => item.EntryId == ActiveEntryId));
    }

    private void SetNotebookPaper(ResolvedJournalEntry? entry)
    {
        // The image reader and selectable source editor have their own ink
        // and focus styles. Only plain notes use the notebook's paper.
        var paper = !_accessibility.HighContrast && entry is not null
            && !IsArchiveDocument(entry) && entry.Images is not { Count: > 0 };
        if (_notebookPaper == paper) return;
        _notebookPaper = paper;
        if (paper)
        {
            _body.Theme = UrmanUiTheme.Notebook;
            _body.AddThemeStyleboxOverride("normal", UrmanUiTheme.PaperBox(28, 22));
            var focus = UrmanUiTheme.PlateBox(Colors.Transparent, UrmanUiTheme.NotebookInk, 2,
                marginX: 0, marginY: 0);
            focus.DrawCenter = false;
            _body.AddThemeStyleboxOverride("focus", focus);
        }
        else
        {
            _body.Theme = null;
            _body.RemoveThemeStyleboxOverride("normal");
            _body.RemoveThemeStyleboxOverride("focus");
            _excerpts.ApplyPresentation();
        }
    }

    private void BuildInventoryUi()
    {
        var layout = GetNode<VBoxContainer>("Screen/Book/Layout");
        _tabs.AddTab("Инвентарь");
        RefreshQuickAccessLabels();
        _inventoryPage = new VBoxContainer { Name = "Inventory", Visible = false,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        layout.AddChild(_inventoryPage);
        _inventoryPage.AddChild(new Label { Text = "При себе и в руках" });
        var scroll = new ScrollContainer { Name = "InventoryScroll", FollowFocus = true,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _inventoryPage.AddChild(scroll);
        scroll.GetVScrollBar().FocusMode = Control.FocusModeEnum.All;
        _inventoryItems = new VBoxContainer { Name = "Items", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        scroll.AddChild(_inventoryItems);
        _tabs.TabChanged += index =>
        {
            _inventoryPage.Visible = index == 6;
            if (_screen.Visible && index == 6)
            {
                RefreshInventoryPage();
                FocusInventoryPage();
            }
        };
    }

    private void FocusInventoryPage()
    {
        if (!_inventoryPage.IsVisibleInTree()) return;
        var copy = _inventoryItems.GetChildren().OfType<Button>().FirstOrDefault(item => !item.IsQueuedForDeletion() && !item.Disabled);
        var scrollBar = _inventoryItems.GetParent<ScrollContainer>().GetVScrollBar();
        if (copy is not null) copy.GrabFocus();
        else if (scrollBar.IsVisibleInTree()) scrollBar.GrabFocus();
        else FocusJournalNavigation();
    }

    private void RefreshQuickAccessLabels()
    {
        var gamepad = FindPlayer()?.CurrentInputDevice == "gamepad";
        void SetShortcut(int tab, string title, string action)
        {
            var key = InputBindingService.ActionHint(action, gamepad);
            _tabs.SetTabTitle(tab, key.Length <= 5 ? $"{title} {key}" : title);
            _tabs.SetTabTooltip(tab, $"{title} {key}");
        }
        SetShortcut(3, "Карта", "map");
        SetShortcut(6, "Инвентарь", "inventory");
        if (_inventoryCarryHint is { } hint
            && GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator { HeldItem: { } held })
            hint.Text = InventoryCarryHint(held.Kind, gamepad);
    }

    private static string InventoryCarryHint(CarryableProp.ItemKind kind, bool gamepad)
    {
        var actions = $"Поставить {InputBindingService.ActionHint("carry_place", gamepad)} · повернуть {InputBindingService.ActionHint("carry_rotate", gamepad)}";
        if (kind == CarryableProp.ItemKind.Lantern)
            actions += " · фонарь " + InputBindingService.ActionHint("carry_use", gamepad);
        return "После закрытия книжки · " + actions;
    }

    private void RefreshInventoryPage()
    {
        _inventoryCarryHint = null;
        foreach (var child in _inventoryItems.GetChildren()) child.QueueFree();
        if (_bridge is not { } bridge) return;
        var player = FindPlayer();
        var gamepad = player?.CurrentInputDevice == "gamepad";
        Label Row(string text)
        {
            var label = new Label
            {
                Text = text,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(0, 32)
            };
            _inventoryItems.AddChild(label);
            AccessibilityPresentation.ApplyToControl(label, _accessibility);
            return label;
        }

        if (GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator { HeldItem: { } held })
        {
            Row("В руках · " + held.PromptName);
            _inventoryCarryHint = Row(InventoryCarryHint(held.Kind, gamepad));
        }
        else if (player?.HasPhotoBookGrip == true || bridge is { CanShowFamilyBookOnTable: true,
                     ActiveSceneId: "urman.fullgame:scene/pw-home", CurrentZoneId: MissionHomeZone })
            Row("В руках · Семейная книга");
        else Row("Руки свободны");

        if (bridge.IsPhotoWorldsCampaign && bridge.CanInspectReceivedPhotoBook && bridge.SessionIdentity is { } session)
        {
            foreach (var photo in bridge.PhotoBookPhotos().Where(photo => !photo.Mounted && photo.CanMount))
            {
                var open = new Button
                {
                    Text = $"Открыть в фотоальбоме · {photo.Title}",
                    FocusMode = Control.FocusModeEnum.All,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    CustomMinimumSize = new Vector2(0, 44)
                };
                _inventoryItems.AddChild(open);
                AccessibilityPresentation.ApplyToControl(open, _accessibility);
                open.Pressed += () =>
                {
                    if (!IsCurrentPhotoBookOperation(bridge, session) || !_inventoryPage.IsVisibleInTree()
                        || _photoBookActionBusy || !bridge.PhotoBookPhotos().Any(item =>
                            item.PhotoId == photo.PhotoId && !item.Mounted && item.CanMount)) return;
                    OpenPhotoBook(bridge, photo.PhotoId);
                    if (_photoBookSelectedId == photo.PhotoId && _photoBookList.HasFocus()
                        && _photoBookMountButton.IsVisibleInTree() && !_photoBookMountButton.Disabled)
                        _photoBookMountButton.GrabFocus();
                };
            }
        }

        foreach (var item in bridge.ShopLedger())
        {
            var location = item.InPocket ? "В кармане"
                : item.ItemId.StartsWith("milash/", StringComparison.Ordinal) ? "В сумке" : "Использовано";
            Row($"{location} · {item.Title} — {item.Unit}");
        }
    }

    // Physical folders only revisit entries that this save already owns.
    // Early in the photo campaign the family volume may be the only source.
    internal void OpenFamilyArchive(RuntimeBridge bridge)
    {
        if (_notesLoadInProgress || _screen.Visible || bridge.SessionIdentity is null
            || bridge.IsPhotoBookProjectionDeferred) return;
        var entries = bridge.JournalEntries();
        if (entries.Any(IsArchiveDocument)) _notebookSection.Select(3);
        else if (entries.Count > 0) _notebookSection.Select(0);
        else if (bridge.PhotoWorldKnowledgeEntries().Count > 0) _notebookSection.Select(5);
        else if (bridge.CanInspectReceivedPhotoBook)
        {
            OpenPhotoBook(bridge);
            return;
        }
        else
        {
            (GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)
                ?.NotifyTraversal("Сюда можно будет вернуться за прочитанными документами.");
            return;
        }
        ActiveEntryId = null;
        _tabs.CurrentTab = 0;
        Open(bridge);
    }

    private static bool IsArchiveDocument(ResolvedJournalEntry entry) =>
        entry.EntryId.Contains(":document/", StringComparison.Ordinal);

    private IReadOnlyList<ResolvedJournalEntry> NotebookProjection()
    {
        return _notebookSection.Selected switch
        {
            // A photo observation may predate the first journal entry. Show it
            // on the empty default page without changing the player's filter.
            0 when _sourceProjection.Count == 0 && _bridge is { IsPhotoWorldsCampaign: true } campaign =>
                campaign.PhotoWorldKnowledgeEntries(),
            1 => _bridge?.NotebookPeople() ?? [],
            2 => _bridge?.NotebookAddresses() ?? [],
            3 => _sourceProjection.Where(IsArchiveDocument).ToArray(),
            4 => _bridge?.NotebookPlaces() ?? [],
            5 => _sourceProjection.Where(entry => !entry.EntryId.Contains(":document/", StringComparison.Ordinal)
                    && !entry.EntryId.Contains(":knowledge/address-", StringComparison.Ordinal))
                .Concat(_bridge?.PhotoWorldKnowledgeEntries() ?? [])
                .ToArray(),
            _ => _sourceProjection
        };
    }

    private void RefreshNotebookPages()
    {
        if (_bridge is not { } bridge) return;
        BindNotebookBoundary(bridge);
        // RestoreSession creates a temporary kernel during physical projection.
        // Neither it nor a failed projection owns the player's open draft.
        if (_notesLoadInProgress || bridge.SessionIdentity is null) return;
        if (bridge.NotebookSettlement is { } registry)
        {
            Vector2? forestEntryMapPosition = null;
            if (bridge.CanInspectReceivedPhotoBook
                && bridge.SessionIdentity is { } session
                && bridge.CurrentFullGamePhotoWorldRouteProjection() is
                    { ActiveSceneId: "urman.fullgame:scene/pw-home" } route
                && ReferenceEquals(route.SessionIdentity, session))
            {
                var photos = bridge.PhotoBookPhotos();
                if (CanNavigateToForestEdge(bridge, photos)
                    && GetTree().GetFirstNodeInGroup("act1_connected_world") is Act1ConnectedWorld world
                    && world.TryGetForestPhotoEntryAnchor(out var forestEntry))
                    forestEntryMapPosition = new Vector2(forestEntry.GlobalPosition.X, forestEntry.GlobalPosition.Z);
            }
            _map.Bind(registry, bridge.LocatedAddressIds(), bridge.ExploredMapCells(), bridge.SessionIdentity,
                forestEntryMapPosition);
            if (GetTree().GetFirstNodeInGroup("act1_demo_root") is Act1DemoRoot campaign
                && campaign.TryGetVillageMapNavigation(bridge, out var position, out var forward,
                    out var objective, out var label))
                _map.SetNavigation(position, forward, objective, label);
            else
                _map.SetNavigation(null, null, null, null);
        }
        else
            _map.SetNavigation(null, null, null, null);
        if (_tabs.CurrentTab == 6) RefreshInventoryPage();
        var sessionChanged = !ReferenceEquals(_notesSession, bridge.SessionIdentity);
        if (sessionChanged)
        {
            _notesLoadDraft = null;
            _notesSession = bridge.SessionIdentity;
            _notesDirty = false;
        }
        else
        {
            // TextEdit queues text_changed. A runtime projection in the same
            // frame must see the actual edit before that deferred signal runs.
            _notesDirty |= HasNotebookDraftChanges();
        }
        if (_notesDirty) return;
        _notesLoading = true;
        var restored = bridge.PersonalNotebookText();
        if (sessionChanged || restored != _notesBaseline) _notesStatus.Text = string.Empty;
        _notesBaseline = restored;
        _notesObservedText = restored;
        if (_notesText.Text != _notesBaseline) _notesText.Text = _notesBaseline;
        _notesLoading = false;
    }

    private async Task<bool> SaveNotebookDraftAsync()
    {
        if (_notesSaving) return false;
        // Also handles an edit followed immediately by Save/Close, before
        // text_changed is delivered; no UI event can silently lose that edit.
        _notesDirty |= HasNotebookDraftChanges();
        _notesObservedText = _notesText.Text;
        if (!_notesDirty) return true;
        if (_bridge is not { } bridge) return false;
        var session = bridge.SessionIdentity;
        var text = _notesText.Text;
        if (text.Length > 12000) { _notesStatus.Text = "На странице помещается до 12000 знаков."; return false; }
        _notesSaving = true;
        var completion = _notesSaveCompletion = new TaskCompletionSource<bool>();
        var completed = false;
        _notesSave.Disabled = true;
        try
        {
            var saved = await bridge.SavePersonalNotebookAsync(text);
            if (!IsInsideTree() || !ReferenceEquals(session, bridge.SessionIdentity)) return false;
            var currentSaved = saved && _notesText.Text == text;
            if (saved) _notesBaseline = text;
            _notesDirty = !saved || HasNotebookDraftChanges();
            _notesStatus.Text = currentSaved ? "Записано" : saved
                ? "Есть новые незаписанные изменения" : "Не удалось записать — текст остался на странице";
            completed = currentSaved;
            return currentSaved;
        }
        finally
        {
            _notesSaving = false;
            if (GodotObject.IsInstanceValid(_notesSave)) _notesSave.Disabled = false;
            _notesSaveCompletion = null;
            completion.SetResult(completed);
        }
    }

    private bool HasNotebookDraftChanges() => _notesText.Text != _notesBaseline
        // A failed disk write may already have committed another value to the
        // runtime. Returning to the old page must undo that value explicitly.
        || (_bridge is { } bridge && ReferenceEquals(_notesSession, bridge.SessionIdentity)
            && _notesText.Text != bridge.PersonalNotebookText());

    private void BindNotebookBoundary(RuntimeBridge bridge)
    {
        if (ReferenceEquals(_notesBoundaryBridge, bridge)) return;
        UnbindNotebookBoundary();
        _notesBoundaryBridge = bridge;
        bridge.PlayTimeBoundary += OnNotebookLoadBoundary;
    }

    private void UnbindNotebookBoundary()
    {
        if (_notesBoundaryBridge is { } bridge) bridge.PlayTimeBoundary -= OnNotebookLoadBoundary;
        _notesBoundaryBridge = null;
        _map?.SetNavigation(null, null, null, null);
        _notesLoadDraft = null;
        _notesLoadInProgress = false;
    }

    private void OnNotebookLoadBoundary(string boundary)
    {
        if (_notesBoundaryBridge is not { } bridge || !IsInsideTree()) return;
        if (boundary == "load-start")
        {
            _notesLoadInProgress = true;
            _map?.SetNavigation(null, null, null, null);
            ClearPhotoBookPage(resetSession: false);
            ClearVocabularyPage();
            // Keep the original copy across a double failure and later retry.
            // Recovery New Game will explicitly discard it at load-restored.
            if (bridge.NeedsPhysicalRecovery && _notesLoadDraft is not null) return;
            _notesLoadDraft = _screen.Visible && ReferenceEquals(_bridge, bridge)
                && _notesSession is not null && ReferenceEquals(_notesSession, bridge.SessionIdentity)
                ? new NotebookLoadDraft(_notesText.Text, _notesBaseline, _notesStatus.Text,
                    _notesDirty || HasNotebookDraftChanges()) : null;
            return;
        }
        if (boundary is not ("load-failed" or "load-restored")) return;
        _notesLoadInProgress = false;
        if (boundary == "load-restored")
        {
            _notesLoadDraft = null;
            _notesSession = null;
            if (ReferenceEquals(_bridge, bridge))
            {
                RefreshNotebookPages();
                RefreshPhotoBookPage();
                RefreshVocabularyPage();
            }
            return;
        }
        if (bridge.SessionIdentity is not { } session) return;
        var draft = _notesLoadDraft;
        _notesLoadDraft = null;
        if (ReferenceEquals(_bridge, bridge))
        {
            RefreshNotebookPages();
            RefreshPhotoBookPage();
            RefreshVocabularyPage();
        }
        if (draft is null || !ReferenceEquals(_bridge, bridge)) return;
        _notesSession = session;
        _notesBaseline = draft.Baseline;
        _notesObservedText = draft.Text;
        _notesLoading = true;
        try { _notesText.Text = draft.Text; }
        finally { _notesLoading = false; }
        _notesDirty = draft.Dirty;
        _notesStatus.Text = draft.Status;
    }
}
