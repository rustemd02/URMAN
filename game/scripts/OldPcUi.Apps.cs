using Godot;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Urman.Core.Capabilities.OldPc;

namespace Urman.Godot;

public partial class OldPcUi
{
    // Route slugs and local markdown links are built on every page render; the
    // patterns are parsed and compiled once instead of through the static Regex
    // cache and its lock per call. Same patterns, same options (none).
    private static readonly Regex SlugUnsafe = new(@"[^\p{L}\p{N}]+", RegexOptions.Compiled);
    private static readonly Regex LocalLink = new(@"\[([^\]]+)\]\((doc:[^\s)]+|home|tatwiki|yalkyn|village|mail)\)", RegexOptions.Compiled);

    private ItemList _fileList = null!;
    private ItemList _trashList = null!;
    private Label _folderLabel = null!;
    private Label _fileStatus = null!;
    private HBoxContainer _familySearchRow = null!;
    private LineEdit _familySearch = null!;
    private RichTextLabel _familyReader = null!;
    private TextureRect _familyPreview = null!;
    private Button _familyCopyButton = null!;
    private Button _familyEditCaption = null!;
    private string? _familyShownFile;
    private long _familyReaderVersion;
    private bool _familyReaderBusy;
    private bool _openFrameFromSheet;
    private readonly Dictionary<string, TextEdit> _editors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LineEdit> _editorNames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Label> _editorStatuses = new(StringComparer.Ordinal);
    private Button? _photoCaptionButton;
    private Label? _photoCaptionHint;
    private Button? _photoPrintButton;
    private OldPcNoteSnapshot? _notepadNote;
    private bool _captionOnly;
    private bool _newCaptionSource;
    private string? _captionDraft;
    private bool _photoCaptionPending;
    private long _photoCaptionRequestVersion;
    private object? _photoCaptionRequestSession;
    private RichTextLabel _writerPreview = null!;
    private LineEdit _browserAddress = null!;
    private RichTextLabel _browserReader = null!;
    private Label _browserTitle = null!;
    private Label _browserStatus = null!;
    private Button _browserSave = null!;
    private Button _browserBack = null!;
    private Button _browserForward = null!;
    private DocumentImageReader _browserImages = null!;
    private SourceExcerptSelection _browserExcerpts = null!;
    private string? _browserHistoryAddress;
    private string? _browserDocumentId;
    private long _browserVersion;
    private ItemList _pictureList = null!;
    private RichTextLabel _pictureText = null!;
    private DocumentImageReader _pictureReader = null!;
    private long _pictureVersion;
    private bool _settingEditor;
    private ItemList _dictionaryList = null!;
    private object? _vocabularySession;
    // The desktop restores focus here after Alt+Tab or a minimize.
    private Control _vocabularyList => _pairRound is null ? _dictionaryList : PairFocus;
    private RichTextLabel _vocabularyReader = null!;
    private Label _vocabularyStatus = null!;
    private Button _vocabularySearch = null!;
    private IReadOnlyList<ResolvedVocabularyEntry> _vocabularyEntries = [];
    private string? _activeVocabularyId;

    public string? BrowserDocumentId => _browserDocumentId;
    public string BrowserAddress => _browserAddress?.Text ?? string.Empty;
    public IReadOnlyList<OldPcNoteSnapshot> PersonalFiles => _desktop.Files;
    public string? ActiveVocabularyId => _activeVocabularyId;
    public string VocabularyReaderText => _vocabularyReader?.GetParsedText() ?? string.Empty;

    private void BuildDesktopApplications()
    {
        BuildFiles();
        BuildEditor(false);
        BuildEditor(true);
        BuildBrowser();
        BuildPictures();
        BuildChat();
        BuildGlobalSearch();
        BuildVocabulary();
        BuildTetris();
    }

    private void BuildVocabulary()
    {
        var body = CreateDesktopWindow("vocabulary", "Татарский словарь", out _);
        var split = new HSplitContainer { Name = "Layout", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddChild(split);
        _dictionaryList = new ItemList { Name = "Entries", SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(220, 0), FocusMode = Control.FocusModeEnum.All };
        split.AddChild(_dictionaryList);
        var reader = new VBoxContainer { Name = "Reader", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        split.AddChild(reader);
        _vocabularyReader = new RichTextLabel { Name = "Text", BbcodeEnabled = false,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, ScrollActive = true,
            SelectionEnabled = true, FocusMode = Control.FocusModeEnum.All,
            Text = "Прочитанные и услышанные татарские слова появятся здесь." };
        reader.AddChild(_vocabularyReader);
        _vocabularyStatus = new Label { Name = "Status", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        reader.AddChild(_vocabularyStatus);
        _vocabularySearch = DesktopButton(reader, "SearchWord", "Искать везде", () =>
        {
            if (_bridge is not { SessionIdentity: not null } bridge || _activeVocabularyId is not { } wordId) return;
            var word = bridge.LearnedVocabulary().FirstOrDefault(item => item.Id == wordId);
            if (word is not null) SearchForTerm(word.Term);
        });
        _dictionaryList.ItemSelected += SelectVocabulary;
        BuildWordPairs(body, split, reader);
        RefreshVocabulary();
    }

    private void RefreshVocabulary()
    {
        if (_dictionaryList is null) return;
        var session = _bridge?.SessionIdentity;
        IReadOnlyList<ResolvedVocabularyEntry> entries = session is null ? [] : _bridge!.LearnedVocabulary();
        var changedSession = !ReferenceEquals(_vocabularySession, session);
        // Desktop checkpoints also notify the UI. Do not reset the reading
        // position or the board unless the vocabulary projection changed.
        if (!changedSession && session is not null && entries.Count == _vocabularyEntries.Count
            && entries.Zip(_vocabularyEntries).All(pair => pair.First.Id == pair.Second.Id
                && pair.First.Term == pair.Second.Term && pair.First.Language == pair.Second.Language
                && pair.First.Meaning == pair.Second.Meaning && pair.First.Status == pair.Second.Status
                && pair.First.SourceTitle == pair.Second.SourceTitle && pair.First.SourceId == pair.Second.SourceId
                && pair.First.Examples.SequenceEqual(pair.Second.Examples))) return;

        _vocabularySession = session;
        var previous = changedSession ? null : _activeVocabularyId;
        _vocabularyEntries = entries;
        RefreshWordPairs(changedSession);
        _dictionaryList.Clear();
        foreach (var entry in _vocabularyEntries)
        {
            var status = entry.Status == "confirmed" ? "✓" : "?";
            var row = _dictionaryList.AddItem($"{status} {entry.Term}");
            _dictionaryList.SetItemMetadata(row, entry.Id);
            _dictionaryList.SetItemTooltip(row,
                entry.Status == "confirmed" ? "Значение подтверждено" : "Пока только гипотеза");
        }

        _vocabularySearch.Visible = _vocabularyEntries.Count > 0;
        _vocabularyStatus.Text = _pairStart.Disabled
            ? "Чтобы собрать пары, нужны два слова с подтверждённым значением."
            : $"Слов в словаре — {_vocabularyEntries.Count}. В игре участвуют только слова с галочкой.";
        if (_vocabularyEntries.Count == 0)
        {
            _activeVocabularyId = null;
            _vocabularyReader.Text = "Прочитанные и услышанные татарские слова появятся здесь.";
            return;
        }

        var index = 0;
        if (previous is not null)
        {
            for (var candidate = 0; candidate < _vocabularyEntries.Count; candidate++)
            {
                if (_vocabularyEntries[candidate].Id != previous) continue;
                index = candidate;
                break;
            }
        }
        index = Math.Clamp(index, 0, _vocabularyEntries.Count - 1);
        _dictionaryList.Select(index);
        RenderVocabulary(_vocabularyEntries[index]);
        _dictionaryList.EnsureCurrentIsVisible();
    }

    private void SelectVocabulary(long index)
    {
        if (index < 0 || index >= _vocabularyEntries.Count) return;
        RenderVocabulary(_vocabularyEntries[(int)index]);
    }

    private void RenderVocabulary(ResolvedVocabularyEntry entry)
    {
        _activeVocabularyId = entry.Id;
        _vocabularySearch.Text = $"Искать «{entry.Term}» везде";
        var status = entry.Status == "confirmed" ? "Подтверждено" : "Гипотеза";
        var lines = new List<string>
        {
            entry.Term,
            $"Статус: {status}",
            $"Значение: {entry.Meaning}",
            $"Первый источник: {entry.SourceTitle}"
        };
        if (entry.Examples.Count > 0)
        {
            lines.Add("Примеры из первого источника:");
            lines.AddRange(entry.Examples.Select(example => "• " + example));
        }
        else
        {
            lines.Add("Примеры: пока нет доступного прочитанного или услышанного контекста.");
        }
        _vocabularyReader.Text = string.Join("\n", lines);
    }

    private void BuildFiles()
    {
        var body = CreateDesktopWindow("files", "Мой компьютер", out _);
        var tools = new HBoxContainer { Name = "Tools" };
        body.AddChild(tools);
        DesktopButton(tools, "Up", "↑", () =>
        {
            if (_desktop.Folder == "family") ClearFamilyReader();
            _desktop.Folder = "computer";
            RefreshFileList(false);
            MarkDesktopChanged();
        });
        DesktopButton(tools, "NewText", "Создать заметку", () => NewPersonalFile(false));
        DesktopButton(tools, "Open", "Открыть", () => OpenFileSelection(false));
        DesktopButton(tools, "Delete", "В корзину", DeleteSelectedNote);
        _folderLabel = new Label { Name = "Folder", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        body.AddChild(_folderLabel);
        _familySearchRow = new HBoxContainer { Name = "FamilySearch", Visible = false };
        body.AddChild(_familySearchRow);
        _familySearch = new LineEdit { Name = "Query", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            PlaceholderText = "Имя файла с контактного листа", MaxLength = 96 };
        _familySearchRow.AddChild(_familySearch);
        _familySearch.TextSubmitted += _ => RunFamilySearch();
        DesktopButton(_familySearchRow, "Find", "Найти", RunFamilySearch)
            .TooltipText = "Поиск по семейной папке";
        _fileList = new ItemList { Name = "Files", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddChild(_fileList);
        _fileList.ItemActivated += _ => OpenFileSelection(false);
        _familyReader = new RichTextLabel { Name = "FamilyReader", BbcodeEnabled = false, Visible = false,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, ScrollActive = true,
            SelectionEnabled = true, FocusMode = Control.FocusModeEnum.All };
        body.AddChild(_familyReader);
        // Fit the whole photograph even when the file window isn't maximized.
        _familyPreview = new TextureRect { Name = "FamilyPhoto", MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
        _familyReader.AddChild(_familyPreview);
        _familyPreview.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _familyCopyButton = DesktopButton(body, "FamilyCopy",
            "Сохранить лист в альбом", UseFamilyFile);
        _familyCopyButton.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _familyCopyButton.Visible = false;
        _familyEditCaption = DesktopButton(body, "EditFrameCaption", "Добавить пометку…", EditFrameCaption);
        _familyEditCaption.Flat = true;
        _familyEditCaption.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _familyEditCaption.Hide();
        _fileStatus = new Label { Name = "Status", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        body.AddChild(_fileStatus);
        var trash = CreateDesktopWindow("trash", "Корзина · Чүплек", out _);
        trash.AddChild(new Label { Text = "Удалённые личные заметки. Их можно восстановить." });
        _trashList = new ItemList { Name = "Files", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        trash.AddChild(_trashList);
        DesktopButton(trash, "Restore", "Восстановить выбранное", RestoreSelectedNote);
    }

    private void RefreshFileList(bool trash)
    {
        if (_bridge is null) return;
        var list = trash ? _trashList : _fileList;
        if (list is null) return;
        list.Clear();
        if (trash)
        {
            foreach (var note in _desktop.Files.Where(note => note.Deleted))
                AddFileRow(list, note.Title, "note:" + note.Id);
            return;
        }
        var folder = _desktop.Folder;
        _folderLabel.Text = folder switch
        {
            "computer" => "C:\\Мои документы",
            "family" => "C:\\Мои документы\\Семейные снимки",
            _ => "C:\\Мои документы\\" + SectionLabel(folder)
        };
        if (folder == "computer")
        {
            AddFileRow(list, "▸ Заметки Айдара", "folder:notes");
            AddFileRow(list, "▸ Фотографии", "folder:pictures");
            if (_bridge.IsPhotoWorldsCampaign)
                AddFileRow(list, "▸ Семейные снимки", "folder:family");
            foreach (var section in _bridge.OldPcDocuments.Where(document => _bridge.IsOldPcDocumentAccessible(document.Id))
                         .Select(document => document.Section).Distinct().OrderBy(SectionLabel, StringComparer.CurrentCulture))
                AddFileRow(list, "▸ " + SectionLabel(section), "folder:" + section);
            _fileStatus.Text = "Дважды нажмите папку или выделите её и выберите «Открыть».";
        }
        else if (folder == "family")
        {
            RefreshFamilyFolder(list);
        }
        else if (folder == "notes")
        {
            foreach (var note in _desktop.Files.Where(note => !note.Deleted))
                AddFileRow(list, note.Title, "note:" + note.Id);
            _fileStatus.Text = list.ItemCount == 0 ? "Здесь будут личные заметки Айдара." : "Личные файлы можно редактировать или восстановить из корзины.";
        }
        else
        {
            foreach (var document in _bridge.OldPcDocuments.Where(document =>
                         _bridge.IsOldPcDocumentAccessible(document.Id)
                         && (folder == "pictures" ? document.Images is { Count: > 0 } : document.Section == folder)))
                AddFileRow(list, document.Title, "doc:" + document.Id);
            _fileStatus.Text = "Архивные источники открываются для чтения; выписки сохраняются в книжку.";
        }

        _familySearchRow.Visible = folder == "family";
        if (_familyShownFile is not null && !HasFamilyFile(_bridge, _familyShownFile)) ClearFamilyReader();
        _familyReader.Visible = folder == "family" && _familyShownFile is not null;
        RefreshFamilyCopyAction();
    }

    // The family folder is the PhotoWorlds side of «Мой компьютер»: the saved
    // contact sheet and the file it names. Both open through their authored
    // interactions, so no fact, photo or permission is granted by the shell.
    private const string FamilyMaratFileName = "общий_кадр.jpg";
    private const string FamilySheetCopyId = "urman.fullgame:interaction/pw-contact-sheet-permission";
    private const string FamilyFrameSourceId = "urman.fullgame:interaction/pw-common-file-source";
    private const string FamilyPrintPermissionId = "urman.fullgame:interaction/pw-common-file-permission";
    private const string FamilyPrintId = "urman.fullgame:interaction/pw-print-common-photo";
    private const string SuggestedCaption = RuntimeBridge.CommonFrameCredit;

    private static bool HasFamilyFile(RuntimeBridge bridge, string file) => file switch
    {
        "contact-sheet" => bridge.PhotoWorldFactObserved("contact_sheet_found"),
        "marat-file" => bridge.PhotoWorldFactObserved("common_marat_file_found"),
        _ => false
    };

    private void ClearFamilyReader()
    {
        _familyReaderVersion++;
        _familyReaderBusy = false;
        _familyCopyButton.Hide();
        _familyEditCaption.Hide();
        _familyShownFile = null;
        _familyPreview.Texture = null;
        _familyReader.Clear();
        _familyReader.Hide();
    }

    private bool IsCurrentFamilyFolder(RuntimeBridge bridge, object session, bool visible = true) =>
        IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion() && IsInstanceValid(bridge)
        && _screen.Visible == visible && _bridge == bridge && _desktop.Folder == "family"
        && _windows["files"].Open && !bridge.IsPhotoBookProjectionDeferred
        && ReferenceEquals(session, _desktopSession) && ReferenceEquals(session, bridge.SessionIdentity);

    private void RefreshFamilyFolder(ItemList list)
    {
        if (_bridge is not { } bridge) return;
        if (bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-contact-sheet-source"))
            AddFileRow(list, "Контактный лист · плёнка «Лето»", "family:contact-sheet");
        var found = HasFamilyFile(bridge, "marat-file");
        var listed = found || bridge.IsInteractionAvailable(FamilyFrameSourceId);
        if (listed) AddFileRow(list, FamilyMaratFileName, "family:marat-file");
        var photos = bridge.PhotoBookPhotos();
        var common = photos.FirstOrDefault(photo => photo.PhotoId == "P-COMMON");
        _fileStatus.Text = common switch
        {
            { Mounted: true } => "Снимок в альбоме.",
            not null when bridge.HasPrintedCommonPhoto => "Снимок в лотке принтера.",
            not null => "Откройте кадр 12 для печати.",
            _ when found => "Спросите у әби, можно ли взять копию.",
            _ when photos.Any(photo => photo.PhotoId == "S-PRINT") => "Контактный лист в альбоме.",
            _ => string.Empty
        };
    }

    private void RefreshFamilyCopyAction()
    {
        if (_familyCopyButton is null || _bridge is not { } bridge) return;
        var canSign = _desktop.Folder == "family" && _familyShownFile == "marat-file"
            && !_familyReaderBusy && CanSignFrame(bridge);
        _familyEditCaption.Visible = canSign;
        if (_desktop.Folder != "family" || _familyShownFile is null)
        {
            _familyCopyButton.Hide();
            return;
        }
        if (_familyReaderBusy) { _familyCopyButton.Disabled = true; return; }
        if (_familyShownFile == "marat-file")
        {
            if (canSign)
            {
                var caption = bridge.PreparedCommonCaptionText();
                var unfinished = HasUnfinishedCaption(caption);
                _familyCopyButton.Text = unfinished ? "Напечатать снимок"
                    : caption.Length == 0 || caption == SuggestedCaption
                        ? $"Напечатать с подписью «{SuggestedCaption}»" : "Напечатать с моей пометкой";
                _familyCopyButton.Disabled = _photoCaptionPending || unfinished
                    || (caption.Length > 0 && !bridge.IsInteractionAvailable(FamilyPrintId));
                _familyCopyButton.Show();
                _familyEditCaption.Disabled = _photoCaptionPending;
                _fileStatus.Text = unfinished ? "Перед печатью сохраните пометку." : string.Empty;
                return;
            }
            _familyCopyButton.Text = "Әби, и тут Марата нет. Дом за речкой печатать?";
            _familyCopyButton.Visible = CanAskForFamilyPrint(bridge);
            if (_familyCopyButton.Visible) _fileStatus.Text = "«Черновик. Подпись не закончена»";
            _familyCopyButton.Disabled = !_familyCopyButton.Visible;
            return;
        }
        _fileStatus.Text = $"Кадр 12 · {FamilyMaratFileName}";
        var copied = bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "S-PRINT");
        var canSave = !copied && bridge.IsInteractionAvailable(FamilySheetCopyId);
        // The sheet can be collected early. Only offer the combined action
        // on the main route, and check the actual file gate again after saving.
        _openFrameFromSheet = copied
            ? HasFamilyFile(bridge, "marat-file") || bridge.IsInteractionAvailable(FamilyFrameSourceId)
            : canSave && JournalUi.CurrentPlayerMission(bridge)?.Id == "common-contact-copy";
        _familyCopyButton.Text = copied ? "Открыть кадр 12"
            : _openFrameFromSheet ? "Сохранить лист и открыть кадр 12" : "Сохранить лист в альбом";
        _familyCopyButton.Visible = canSave || _openFrameFromSheet;
        _familyCopyButton.Disabled = !_familyCopyButton.Visible;
    }

    // The name comes from the contact sheet. It stays Russian until the Tatar
    // line passes the language review (PW-080); a reviewed alias can be added
    // to the match below without touching the folder or its rows.
    private async void RunFamilySearch()
    {
        if (_bridge is not { } bridge || _familySearch is null || _familyReaderBusy) return;
        var query = _familySearch.Text.Trim();
        if (query.Length == 0)
        {
            _fileStatus.Text = "Введите имя файла — оно записано на контактном листе.";
            return;
        }
        static string Normalize(string text) => FoldSearchText(text).Replace('_', ' ');
        var folded = Normalize(query);
        var matches = folded.Length >= 3
            && Normalize(FamilyMaratFileName).Contains(folded, StringComparison.Ordinal);
        if (!matches)
        {
            _fileStatus.Text = $"По запросу «{query}» в семейной папке ничего не найдено. Сверьтесь с именем на контактном листе.";
            return;
        }
        if (!HasFamilyFile(bridge, "marat-file")
            && !bridge.IsInteractionAvailable(FamilyFrameSourceId))
        {
            _fileStatus.Text = "Этого файла пока нет в папке.";
            return;
        }
        await ReadFamilyFileAsync(bridge, "marat-file");
    }

    private async void OpenFamilyFile(string target)
    {
        if (_bridge is { } bridge && target is ("family:contact-sheet" or "family:marat-file"))
            await ReadFamilyFileAsync(bridge, target[7..]);
    }

    private async Task ReadFamilyFileAsync(RuntimeBridge bridge, string file)
    {
        if (_familyReaderBusy || bridge.SessionIdentity is not { } session || !IsCurrentFamilyFolder(bridge, session)) return;
        var version = ++_familyReaderVersion;
        var contactSheet = file == "contact-sheet";
        if (!HasFamilyFile(bridge, file))
        {
            _familyReaderBusy = true;
            _familyCopyButton.Disabled = true;
            await DispatchFamilyStepAsync(bridge, contactSheet
                ? "urman.fullgame:interaction/pw-contact-sheet-source"
                : FamilyFrameSourceId);
            if (_familyReaderVersion != version) return;
            _familyReaderBusy = false;
        }
        if (!IsCurrentFamilyFolder(bridge, session) || _familyReaderVersion != version) return;
        if (!HasFamilyFile(bridge, file))
        {
            RefreshFamilyCopyAction();
            _fileStatus.Text = "Файл не открылся — попробуйте ещё раз.";
            return;
        }
        if (contactSheet) ShowFamilyContactSheet();
        else ShowFamilyMaratFile();
        RefreshFileList(false);
    }

    private void ShowFamilyContactSheet()
    {
        _familyShownFile = "contact-sheet";
        const string description = "Контактный лист плёнки «Лето». Кадры 1–3 — двор со ставней. "
            + "4–6 — дети у мостков. 7–9 — соседский сад. 10–11 — трое у заснеженного леса.";
        _familyReader.AccessibilityName = $"{description} Кадр 12 сохранён отдельно в файле {FamilyMaratFileName}.";
        _familyReader.SizeFlagsStretchRatio = 3f;
        _familyPreview.Texture = JournalUi.PhotoBookFrontTexture("S-PRINT");
        _familyReader.Text = _familyPreview.Texture is null ? description : string.Empty;
    }

    private void ShowFamilyMaratFile()
    {
        _familyShownFile = "marat-file";
        const string description = "Берёзы у воды. На другом берегу, у края леса, виден дом.";
        _familyReader.Text = string.Empty;
        _familyReader.AccessibilityName = FamilyMaratFileName + ". " + description;
        _familyReader.SizeFlagsStretchRatio = 3f;
        _familyPreview.Texture = JournalUi.PhotoBookFrontTexture("P-COMMON");
        if (_familyPreview.Texture is null) _familyReader.Text = description;
    }

    private static bool CanAskForFamilyPrint(RuntimeBridge bridge) =>
        bridge.CurrentZoneId == "house_old_pc" && HasFamilyFile(bridge, "marat-file")
        && !bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "P-COMMON")
        && bridge.IsInteractionAvailable(FamilyPrintPermissionId)
        && bridge.CanPhysicallyUseInteraction(FamilyPrintPermissionId);

    private static bool CanSignFrame(RuntimeBridge bridge) =>
        bridge.CurrentZoneId == "house_old_pc" && HasFamilyFile(bridge, "marat-file")
        && bridge.CanPreparePhotoWorldCaption("P-COMMON");

    private bool AtFamilyFrame(RuntimeBridge bridge, object session) =>
        IsCurrentFamilyFolder(bridge, session) && _focusedWindow == "files" && _familyReader.IsVisibleInTree()
        && _familyShownFile == "marat-file" && !_familyReaderBusy
        && bridge.CapturePlayTimeBlocks() == RuntimeBridge.PlayTimeBlock.None;

    private async Task AskForFamilyPrintAsync(RuntimeBridge bridge, object session)
    {
        bool AtFrame() => AtFamilyFrame(bridge, session) && CanAskForFamilyPrint(bridge);
        if (!AtFrame() || GetTree().GetFirstNodeInGroup("dialogue_ui") is not DialogueUi dialogue) return;
        var version = ++_familyReaderVersion;
        _familyReaderBusy = true;
        _familyCopyButton.Disabled = true;
        if (_desktopDirty) PersistDesktop();
        var requested = await DispatchFamilyStepAsync(bridge, FamilyPrintPermissionId);
        if (version != _familyReaderVersion || !IsCurrentFamilyFolder(bridge, session)) return;
        _familyReaderBusy = false;
        RefreshFamilyCopyAction();
        if (!requested || !AtFrame() || !IsInstanceValid(dialogue) || !dialogue.IsInsideTree()
            || dialogue.IsQueuedForDeletion()) return;

        // Keep the desktop intact while the conversation owns input. Only
        // the actual reply can grant the common print, not asking or Esc.
        _screen.Hide();
        dialogue.OpenPrintPermission(bridge, () =>
        {
            if (version != _familyReaderVersion || !IsCurrentFamilyFolder(bridge, session, visible: false)
                || bridge.CurrentZoneId != "house_old_pc") return;
            _screen.Show();
            SetPlayerModal(true);
            RefreshFileList(false);
            _familyReader.GrabFocus();
        });
    }

    private void EditFrameCaption()
    {
        if (_bridge is not { } bridge || bridge.SessionIdentity is not { } session || _photoCaptionPending
            || !AtFamilyFrame(bridge, session) || !CanSignFrame(bridge)) return;
        RestoreEditor(false, openCaption: true);
        LaunchApplication("notepad");
        if (_captionOnly) _editors["notepad"].GrabFocus();
    }

    private async void UseFamilyFile()
    {
        if (_bridge is not { } bridge || bridge.SessionIdentity is not { } session
            || _familyReaderBusy || _familyCopyButton.Disabled || !_familyCopyButton.IsVisibleInTree()
            || !IsCurrentFamilyFolder(bridge, session)) return;
        if (_familyShownFile == "marat-file")
        {
            if (_familyEditCaption.Visible) await PrintCommonPhotoAsync(bridge, fromFrame: true);
            else await AskForFamilyPrintAsync(bridge, session);
            return;
        }
        if (_familyShownFile != "contact-sheet" || !HasFamilyFile(bridge, "contact-sheet")) return;
        var openFrame = _openFrameFromSheet;
        if (!bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "S-PRINT"))
        {
            if (!bridge.IsInteractionAvailable(FamilySheetCopyId)) return;
            var version = ++_familyReaderVersion;
            _familyReaderBusy = true;
            _familyCopyButton.Disabled = true;
            var saved = await DispatchFamilyStepAsync(bridge, FamilySheetCopyId);
            if (_familyReaderVersion != version) return;
            _familyReaderBusy = false;
            if (!IsCurrentFamilyFolder(bridge, session)) return;
            RefreshFileList(false);
            if (!saved || !bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "S-PRINT"))
            {
                _fileStatus.Text = "Копию сохранить не удалось — попробуйте ещё раз.";
                return;
            }
        }
        if (openFrame && _familyReader.IsVisibleInTree() && _focusedWindow == "files"
            && (HasFamilyFile(bridge, "marat-file") || bridge.IsInteractionAvailable(FamilyFrameSourceId)))
            await ReadFamilyFileAsync(bridge, "marat-file");
    }

    private static async Task<bool> DispatchFamilyStepAsync(RuntimeBridge bridge, string interactionId)
    {
        try
        {
            return await bridge.DispatchInteractionAsync(interactionId);
        }
        catch (Exception error)
        {
            GD.PushWarning("Family folder action failed: " + error.Message);
            return false;
        }
    }

    private static void AddFileRow(ItemList list, string title, string value)
    {
        var row = list.AddItem(title);
        list.SetItemMetadata(row, value);
    }

    private static string? SelectedFile(ItemList list)
    {
        var selected = list.GetSelectedItems();
        return selected.Length == 0 ? null : list.GetItemMetadata(selected[0]).AsString();
    }

    private void OpenFileSelection(bool trash)
    {
        var selected = SelectedFile(trash ? _trashList : _fileList);
        if (selected is null) return;
        if (selected.StartsWith("folder:", StringComparison.Ordinal))
        {
            _desktop.Folder = selected[7..];
            RefreshFileList(false);
            MarkDesktopChanged();
        }
        else if (selected.StartsWith("note:", StringComparison.Ordinal))
        {
            var note = _desktop.Files.FirstOrDefault(item => item.Id == selected[5..] && !item.Deleted);
            if (note is null) return;
            if (note.RichText) _desktop.WriterId = note.Id; else _desktop.NoteId = note.Id;
            LaunchApplication(note.RichText ? "writer" : "notepad");
            if (!note.RichText) RestoreEditor(false);
        }
        else if (selected.StartsWith("family:", StringComparison.Ordinal))
        {
            OpenFamilyFile(selected);
        }
        else if (selected.StartsWith("doc:", StringComparison.Ordinal)) OpenArchiveSource(selected[4..]);
    }

    public void OpenArchiveSource(string documentId)
    {
        if (_bridge is null || !_bridge.IsOldPcDocumentAccessible(documentId)) return;
        LaunchApplication("archive");
        _query.Text = string.Empty;
        RefreshResults();
        var index = Enumerable.Range(0, _results.ItemCount)
            .FirstOrDefault(index => _results.GetItemMetadata(index).AsString() == documentId, -1);
        if (index >= 0) OpenDocument(index);
    }

    private void DeleteSelectedNote()
    {
        var selected = SelectedFile(_fileList);
        if (selected is null || !selected.StartsWith("note:", StringComparison.Ordinal))
        {
            _fileStatus.Text = "В корзину можно отправить собственную заметку из папки «Заметки Айдара».";
            return;
        }
        var note = _desktop.Files.FirstOrDefault(item => item.Id == selected[5..]);
        if (note is null) return;
        note.Deleted = true;
        if (_desktop.NoteId == note.Id) _desktop.NoteId = null;
        if (_desktop.WriterId == note.Id) _desktop.WriterId = null;
        RestoreEditor(false, openCaption: _captionOnly);
        RestoreEditor(true);
        RefreshFileList(false);
        RefreshFileList(true);
        MarkDesktopChanged();
    }

    private void RestoreSelectedNote()
    {
        var selected = SelectedFile(_trashList);
        if (selected is null) return;
        var note = _desktop.Files.FirstOrDefault(item => "note:" + item.Id == selected);
        if (note is null) return;
        note.Deleted = false;
        RefreshFileList(false);
        RefreshFileList(true);
        MarkDesktopChanged();
    }

    private void BuildEditor(bool rich)
    {
        var app = rich ? "writer" : "notepad";
        var body = CreateDesktopWindow(app, rich ? "Текстовый редактор" : "Блокнот", out _);
        var row = new HBoxContainer { Name = "Tools" };
        body.AddChild(row);
        DesktopButton(row, "New", "Новый", () => NewPersonalFile(rich));
        void Save()
        {
            if (!rich && _captionOnly && _photoCaptionButton?.Visible == true)
                PreparePhotoCaptionFromNote();
            else { UpdatePersonalFile(rich); PersistDesktop(); }
        }
        DesktopButton(row, "Save", "Сохранить", Save);
        _editorNames[app] = new LineEdit { Name = "Filename", PlaceholderText = "Имя файла",
            MaxLength = 96, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.AddChild(_editorNames[app]);
        if (rich)
        {
            var format = new HBoxContainer { Name = "Format" };
            body.AddChild(format);
            DesktopButton(format, "Bold", "Ж", () => FormatSelection("b"));
            DesktopButton(format, "Italic", "К", () => FormatSelection("i"));
            DesktopButton(format, "Heading", "Заголовок", () => FormatSelection("font_size=26", "font_size"));
            DesktopButton(format, "Preview", "Лист / редактор", () =>
            {
                _writerPreview.Visible = !_writerPreview.Visible;
                _editors["writer"].Visible = !_writerPreview.Visible;
                _writerPreview.Text = _editors["writer"].Text;
            });
        }
        var edit = new TextEdit { Name = "Text", SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            WrapMode = TextEdit.LineWrappingMode.Boundary, SelectingEnabled = true,
            ContextMenuEnabled = true, ScrollFitContentWidth = false };
        _editors[app] = edit;
        body.AddChild(edit);
        if (!rich)
        {
            _photoCaptionHint = new Label
            {
                Name = "PhotoCaptionHint",
                Visible = false,
                MaxLinesVisible = 2,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            body.AddChild(_photoCaptionHint);
            _photoCaptionButton = DesktopButton(body, "PreparePhotoCaption", "Сохранить пометку",
                () => PreparePhotoCaptionFromNote(suggest: true));
            _photoCaptionButton.Visible = false;
            _photoPrintButton = DesktopButton(body, "PrintPhotoCommon",
                "Напечатать снимок", PrintCommonPhotoFromNote);
            _photoPrintButton.Visible = false;
        }
        if (rich)
        {
            _writerPreview = new RichTextLabel { Name = "Page", BbcodeEnabled = true, Visible = false,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill, ScrollActive = true,
                FocusMode = Control.FocusModeEnum.All };
            body.AddChild(_writerPreview);
        }
        _editorStatuses[app] = new Label { Name = "Status", Text = "Личная заметка Айдара; архивные источники остаются отдельными.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart };
        body.AddChild(_editorStatuses[app]);
        RefreshPhotoCaptionAction();
        edit.TextChanged += () =>
        {
            UpdatePersonalFile(rich);
            if (!rich && !_settingEditor) RefreshCaptionDraft();
        };
        if (!rich) edit.TextSet += () => { if (!_settingEditor) RefreshCaptionDraft(); };
        _editorNames[app].TextChanged += _ => UpdatePersonalFile(rich);
        edit.GuiInput += input =>
        {
            if (input is InputEventKey { Pressed: true, Echo: false, Keycode: Key.S } key
                && (key.CtrlPressed || key.MetaPressed))
            {
                Save();
                edit.AcceptEvent();
            }
        };
    }

    public void NewPersonalFile(bool rich)
    {
        if (_desktop.Files.Count >= 32)
        {
            _editorStatuses[rich ? "writer" : "notepad"].Text = "В папке уже 32 заметки. Можно продолжить существующую.";
            return;
        }
        var note = new OldPcNoteSnapshot { Id = "note-" + Guid.NewGuid().ToString("N"),
            Title = "Заметка " + (_desktop.Files.Count + 1) + (rich ? ".rtf" : ".txt"), RichText = rich };
        _desktop.Files.Add(note);
        if (rich) _desktop.WriterId = note.Id; else _desktop.NoteId = note.Id;
        LaunchApplication(rich ? "writer" : "notepad");
        RestoreEditor(rich);
        if (!rich) _newCaptionSource = _photoCaptionButton?.Visible == true;
        RefreshFileList(false);
        MarkDesktopChanged();
        _editors[rich ? "writer" : "notepad"].GrabFocus();
    }

    private void RestoreEditor(bool rich, bool openCaption = false)
    {
        var app = rich ? "writer" : "notepad";
        if (!_editors.TryGetValue(app, out var edit)) return;
        var id = rich ? _desktop.WriterId : _desktop.NoteId;
        var note = _desktop.Files.FirstOrDefault(item => item.Id == id && !item.Deleted);
        // LaunchApplication can restore this same editor again when changing the caption.
        // Until the note fits, its only complete copy is still in the TextEdit.
        if (!rich && !_restoringDesktop && note is not null && ReferenceEquals(note, _notepadNote)
            && NoteOverLimit(app, edit.Text)) return;
        // The caption isn't a personal file. Keep NoteId intact even with all
        // 32 slots full, and never carry a draft over to a restored session.
        var captionOnly = !rich && (openCaption || note is null)
            && _bridge?.CanPreparePhotoWorldCaption("P-COMMON") == true;
        if (captionOnly && _captionOnly && !_restoringDesktop) return;
        var resetHistory = !rich && (_captionOnly != captionOnly || _restoringDesktop);
        if (!rich)
        {
            if (_restoringDesktop) _captionDraft = null;
            else if (_captionOnly) _captionDraft = edit.Text;
            _notepadNote = captionOnly ? null : note;
            _captionOnly = captionOnly;
            _newCaptionSource = false;
        }
        _settingEditor = true;
        edit.Text = captionOnly ? _captionDraft ?? _bridge!.PreparedCommonCaptionText() : note?.Text ?? string.Empty;
        if (resetHistory) edit.ClearUndoHistory();
        edit.Editable = note is not null || captionOnly;
        if (!rich) edit.PlaceholderText = captionOnly ? "Добавить пометку к снимку" : string.Empty;
        _editorNames[app].Text = captionOnly ? "Пометка к кадру 12" : note?.Title ?? string.Empty;
        _editorNames[app].Editable = !captionOnly && note is not null;
        _editorStatuses[app].Text = captionOnly ? string.Empty
            : note is null ? "Нажмите «Новый», чтобы начать свою заметку." : "Заметка хранится на компьютере.";
        if (rich) _writerPreview.Text = edit.Text;
        _settingEditor = false;
        if (!rich) RefreshCaptionDraft();
    }

    private bool NoteOverLimit(string app, string text)
    {
        const int limit = 32_768;
        if (text.Length <= limit) return false;
        _editorStatuses[app].Text = $"Заметка не сохранена. Лимит — 32 768 знаков, лишних — {text.Length - limit}.";
        return true;
    }

    private void UpdatePersonalFile(bool rich)
    {
        if (_settingEditor || (!rich && _captionOnly)) return;
        var app = rich ? "writer" : "notepad";
        var id = rich ? _desktop.WriterId : _desktop.NoteId;
        var note = _desktop.Files.FirstOrDefault(item => item.Id == id && !item.Deleted);
        if (note is null) return;
        var text = _editors[app].Text;
        if (NoteOverLimit(app, text)) return;
        note.Text = text;
        var name = _editorNames[app].Text.Trim();
        if (name.Length > 0) note.Title = name;
        _editorStatuses[app].Text = "Изменения записаны на компьютере.";
        if (rich) _writerPreview.Text = text;
        MarkDesktopChanged();
    }

    private void RefreshPhotoCaptionAction()
    {
        if (_photoCaptionButton is null || _photoCaptionHint is null) return;
        if (_photoCaptionPending && !ReferenceEquals(_photoCaptionRequestSession, _bridge?.SessionIdentity))
        {
            _photoCaptionPending = false;
            _photoCaptionRequestSession = null;
            _photoCaptionRequestVersion++;
        }
        RefreshPhotoPrintAction();
        var ready = _bridge?.CanPreparePhotoWorldCaption("P-COMMON") == true;
        _photoCaptionButton.Visible = _photoCaptionHint.Visible = ready;
        _photoCaptionButton.Disabled = _photoCaptionPending || !ready || !_editors["notepad"].Editable;
        if (!ready) return;
        var caption = _bridge!.PreparedCommonCaptionText();
        _photoCaptionHint.TooltipText = RuntimeBridge.CommonPrintLabel(caption);
        _photoCaptionHint.Text = caption.Length == 0 ? $"{SuggestedCaption} · пометка до 280 знаков"
            : _photoCaptionHint.TooltipText;
        RefreshCaptionDraft();
    }

    // Only a newly created note can supply its text directly. Reopening an
    // existing note always offers the separate draft, never its private text.
    private bool CanUseNewNoteAsCaption => _newCaptionSource && _editors["notepad"].Text.Length is > 0 and <= 280;

    private bool HasUnfinishedCaption(string saved) =>
        (_captionOnly ? _editors["notepad"].Text : _captionDraft) is { } draft && draft != saved;

    private void RefreshCaptionDraft()
    {
        if (_familyShownFile == "marat-file") RefreshFamilyCopyAction();
        if (_photoCaptionButton is not { Visible: true } button) return;
        var editor = _editors["notepad"];
        button.Text = (_captionOnly && editor.Text.Length > 0) || CanUseNewNoteAsCaption
            ? "Сохранить пометку" : "Добавить пометку";
        // A personal note may be unrelated to the saved caption. Only the
        // dedicated caption draft has to match the paper before printing.
        if (_photoPrintButton is { Visible: true } print)
        {
            var changed = _bridge is { } bridge && HasUnfinishedCaption(bridge.PreparedCommonCaptionText());
            print.Disabled = _photoCaptionPending || changed;
            if (_captionOnly && !_photoCaptionPending)
                _editorStatuses["notepad"].Text = changed ? "Перед печатью сохраните пометку." : string.Empty;
        }
    }

    private async void PreparePhotoCaptionFromNote(bool suggest = false)
    {
        if (_bridge is not { } bridge || _photoCaptionButton is not { Disabled: false }
            || _photoCaptionPending || !bridge.CanPreparePhotoWorldCaption("P-COMMON")) return;
        var editor = _editors["notepad"];
        var openDraft = !_captionOnly && !CanUseNewNoteAsCaption;
        if (openDraft)
        {
            if (!suggest) return;
            RestoreEditor(false, openCaption: true);
            if (!_captionOnly) return;
        }
        if (suggest && _captionOnly && (openDraft || editor.Text.Length == 0))
        {
            editor.GrabFocus();
            return;
        }
        var caption = editor.Text;
        if (string.IsNullOrWhiteSpace(caption) || caption.Length > 280)
        {
            _editorStatuses["notepad"].Text = "В пометке должно быть от 1 до 280 знаков.";
            return;
        }

        UpdatePersonalFile(rich: false);
        PersistDesktop();
        var session = bridge.SessionIdentity;
        var version = ++_photoCaptionRequestVersion;
        _photoCaptionRequestSession = session;
        _photoCaptionPending = true;
        _photoCaptionButton.Disabled = true;
        RefreshPhotoCaptionAction();
        var prepared = await SaveCommonCaptionAsync(bridge, caption);
        if (!IsCurrentPhotoCaptionRequest(bridge, session, version)) return;
        _photoCaptionPending = false;
        _photoCaptionRequestSession = null;
        if (!prepared)
        {
            RefreshPhotoCaptionAction();
            _editorStatuses["notepad"].Text = "Не удалось сохранить пометку. Попробуйте ещё раз.";
            return;
        }

        _captionDraft = caption;
        _editorStatuses["notepad"].Text = "Пометка сохранена.";
        RefreshPhotoCaptionAction();
    }

    private static async Task<bool> SaveCommonCaptionAsync(RuntimeBridge bridge, string caption)
    {
        try { return await bridge.PreparePhotoWorldCaptionAsync("P-COMMON", caption); }
        catch (Exception error)
        {
            GD.PushWarning("PhotoWorlds caption submission failed: " + error.Message);
            return false;
        }
    }

    private bool IsCurrentPhotoCaptionRequest(RuntimeBridge bridge, object? session, long version) =>
        IsInsideTree() && _screen.Visible && _bridge == bridge && _photoCaptionRequestVersion == version
        && _windows.TryGetValue("notepad", out var window) && window.Open
        && ReferenceEquals(session, bridge.SessionIdentity);

    // Printing produces the paper for the existing PhotoId. Its placement in
    // the book remains a separate authored action owned by the book controls.
    private void RefreshPhotoPrintAction()
    {
        if (_photoPrintButton is null) return;
        var bridge = _bridge;
        if (bridge is null || !bridge.IsPhotoWorldsCampaign)
        {
            _photoPrintButton.Visible = false;
            return;
        }
        var printed = bridge.HasPrintedCommonPhoto;
        var available = bridge.IsInteractionAvailable(FamilyPrintId);
        _photoPrintButton.Visible = available && !printed;
        _photoPrintButton.Disabled = _photoCaptionPending || printed || !available;
    }

    private async void PrintCommonPhotoFromNote()
    {
        if (_bridge is not { } bridge || _photoPrintButton is not { Disabled: false } || _photoCaptionPending) return;
        if (bridge.HasPrintedCommonPhoto)
        {
            RefreshPhotoPrintAction();
            _editorStatuses["notepad"].Text = bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "P-COMMON" && photo.Mounted)
                ? "Снимок уже вклеен в семейную книгу."
                : "Лист уже лежит в лотке принтера. Вклейте снимок в семейную книгу.";
            return;
        }
        await PrintCommonPhotoAsync(bridge, fromFrame: false);
    }

    private async Task PrintCommonPhotoAsync(RuntimeBridge bridge, bool fromFrame)
    {
        if (_photoCaptionPending || bridge.SessionIdentity is not { } session || bridge.HasPrintedCommonPhoto) return;
        if (fromFrame && (!AtFamilyFrame(bridge, session) || !CanSignFrame(bridge))) return;
        var caption = bridge.PreparedCommonCaptionText();
        if (HasUnfinishedCaption(caption)) return;
        if (_desktopDirty) PersistDesktop();
        var reader = _familyReaderVersion;
        var version = ++_photoCaptionRequestVersion;
        _photoCaptionRequestSession = session;
        _photoCaptionPending = true;
        RefreshPhotoCaptionAction();
        bool Current() => version == _photoCaptionRequestVersion && (fromFrame
            ? reader == _familyReaderVersion && AtFamilyFrame(bridge, session)
            : IsCurrentPhotoCaptionRequest(bridge, session, version));
        var message = "Сначала сохраните пометку.";
        try
        {
            // Only the explicit print button under the photo offers the default.
            // Never copy text from the personal note that might be open behind it.
            if (fromFrame && caption.Length == 0)
            {
                var saved = await SaveCommonCaptionAsync(bridge, SuggestedCaption);
                message = "Не удалось сохранить подпись. Попробуйте ещё раз.";
                if (!saved || version != _photoCaptionRequestVersion || _bridge != bridge
                    || !ReferenceEquals(session, bridge.SessionIdentity)
                    || bridge.PreparedCommonCaptionText() != SuggestedCaption || HasUnfinishedCaption(string.Empty)) return;
                _captionDraft = caption = SuggestedCaption;
                if (_captionOnly) _editors["notepad"].Text = caption;
            }
            if (!Current() || string.IsNullOrWhiteSpace(caption) || caption.Length > 280) return;
            message = "Напечатать не удалось — попробуйте ещё раз.";
            if (!bridge.IsInteractionAvailable(FamilyPrintId)) return;
            var printed = await DispatchFamilyStepAsync(bridge, FamilyPrintId);
            if (printed && Current() && bridge.HasPrintedCommonPhoto) message = "Снимок в лотке принтера.";
        }
        finally
        {
            if (version == _photoCaptionRequestVersion && IsInsideTree() && _screen.Visible && _bridge == bridge)
            {
                _photoCaptionPending = false;
                _photoCaptionRequestSession = null;
                RefreshPhotoCaptionAction();
                if (Current()) (fromFrame ? _fileStatus : _editorStatuses["notepad"]).Text = message;
            }
        }
    }

    private void FormatSelection(string open, string? close = null)
    {
        var editor = _editors["writer"];
        if (!editor.Editable) return;
        var selected = editor.GetSelectedText();
        editor.InsertTextAtCaret("[" + open + "]" + selected + "[/" + (close ?? open) + "]");
        editor.GrabFocus();
    }

    private void BuildBrowser()
    {
        var body = CreateDesktopWindow("browser", "Интернет", out _);
        _windows["browser"].Title.ClipText = true;
        var navigation = new HBoxContainer { Name = "Navigation" };
        body.AddChild(navigation);
        _browserBack = DesktopButton(navigation, "Back", "←", () => BrowseHistory(-1));
        _browserForward = DesktopButton(navigation, "Forward", "→", () => BrowseHistory(1));
        DesktopButton(navigation, "Home", "Домой", () => ShowBrowserAddress("home"));
        navigation.AddChild(new Label { Text = "Адрес" });
        _browserAddress = new LineEdit { Name = "Address", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            PlaceholderText = "Введите адрес сайта", SelectAllOnFocus = true, MaxLength = 192 };
        navigation.AddChild(_browserAddress);
        DesktopButton(navigation, "Go", "Перейти", () => ShowBrowserAddress(_browserAddress.Text));
        _browserAddress.TextSubmitted += text => ShowBrowserAddress(text);
        _favorites = new HFlowContainer { Name = "Favorites" };
        body.AddChild(_favorites);
        _favorites.AddChild(new Label { Text = "★  Избранное", VerticalAlignment = VerticalAlignment.Center,
            CustomMinimumSize = new(0, 34) });
        foreach (var site in SavedSites)
        {
            var button = DesktopButton(_favorites, "Site_" + site.Address.Split('.')[0], site.Name, () => ShowBrowserAddress(site.Address));
            button.TooltipText = DisplayBrowserAddress(site.Address);
            button.SetMeta("site", site.Address);
            var icon = new OldPcDesktopIcon { Kind = site.Icon };
            button.AddChild(icon);
            icon.AnchorTop = icon.AnchorBottom = .5f;
            icon.OffsetTop = -11; icon.OffsetBottom = 11;
            icon.OffsetLeft = 5; icon.OffsetRight = 27;
        }
        DesktopButton(_favorites, "History", "Журнал", () => ShowBrowserAddress("about:history"));
        BuildPortal(body);
        BuildNeighbors(body);
        _homeScroll = new ScrollContainer { Name = "StartPage", Visible = false,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddChild(_homeScroll);
        BuildVillageWeb(body);
        _browserTitle = new Label { Name = "PageTitle", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _browserTitle.AddThemeFontSizeOverride("font_size", 22);
        body.AddChild(_browserTitle);
        _browserReader = new RichTextLabel { Name = "Page", BbcodeEnabled = true,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, ScrollActive = true,
            SelectionEnabled = true, FocusMode = Control.FocusModeEnum.All };
        body.AddChild(_browserReader);
        _browserReader.MetaClicked += meta => WebLink(meta.AsString());
        _browserImages = DocumentImageReader.Attach(_browserReader);
        BuildSocialBrowser(body);
        var footer = new HBoxContainer { Name = "Footer" };
        body.AddChild(footer);
        _browserStatus = new Label { Name = "Status", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart };
        footer.AddChild(_browserStatus);
        _browserSave = DesktopButton(footer, "Save", "В книжку", SaveBrowserDocument);
        _browserExcerpts = SourceExcerptSelection.Attach(_browserReader, _browserSave);
    }

    public void NavigateBrowser(string address)
    {
        LaunchApplication("browser");
        ShowBrowserAddress(address);
    }

    private string CurrentBrowserAddress() => _desktop.BrowserIndex >= 0
        && _desktop.BrowserIndex < _desktop.BrowserHistory.Count
        ? _desktop.BrowserHistory[_desktop.BrowserIndex] : "home";

    private string NormalizeBrowserAddress(string address)
    {
        var route = address.Trim();
        if (route.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) route = route[7..];
        else if (route.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) route = route[8..];
        if (route.StartsWith("vakyt.local/search?q=", StringComparison.Ordinal)) return route;
        route = route.TrimEnd('/');
        // URLs are a readable projection. History, documents and gates retain
        // their stable content IDs, including when a street/title is renamed.
        if (_bridge is not null)
        {
            var source = _bridge.OldPcDocuments.FirstOrDefault(document =>
                string.Equals(DocumentBrowserAddress(document), route, StringComparison.OrdinalIgnoreCase));
            if (source is not null) return "doc:" + source.Id;
        }
        return route.ToLowerInvariant() switch
        {
            "" or "home" or "about:home" => "home",
            "tatwiki" or "tatwiki.local" or "portal" or "тат.вики" => "tatwiki",
            "news" or "vakyt" or "вакыт" or "vakyt.local" => "vakyt.local",
            "neighbors" => "yalkyn.local/wall",
            "exchange" => "kara-urman.local/exchange",
            "inbox" => "mail",
            "yalkyn" or "yalkyn.local" => "yalkyn",
            "village" or "kara-urman.local" => "village",
            "mail" or "mail.local" => "mail",
            _ => route.Contains(".local/", StringComparison.OrdinalIgnoreCase) ? route.ToLowerInvariant() : route
        };
    }

    private string DisplayBrowserAddress(string address)
    {
        if (address.StartsWith("doc:", StringComparison.Ordinal))
        {
            var document = _bridge?.OldPcDocuments.FirstOrDefault(item => item.Id == address[4..]);
            return document is not null && _bridge!.IsOldPcDocumentAccessible(document.Id)
                ? DocumentBrowserAddress(document) : "about:blank";
        }
        return address switch
        {
            "home" => "about:home", "tatwiki" => "tatwiki.local",
            "yalkyn" => "yalkyn.local", "village" => "kara-urman.local", "mail" => "mail.local", _ => address
        };
    }

    private static string DocumentBrowserAddress(OldPcDocumentContent document)
    {
        var host = document.SearchTerms.Contains("site:mail") ? "mail.local"
            : document.SearchTerms.Contains("site:village") ? "kara-urman.local"
            : document.Section == "tatarwiki" ? "tatwiki.local"
            : document.Section == "saved_messages" ? "yalkyn.local" : "archive.local";
        var title = document.Title;
        var separator = title.IndexOf(':');
        if (separator >= 0) title = title[(separator + 1)..];
        var page = SlugUnsafe.Replace(title.Trim().ToLowerInvariant(), "-").Trim('-');
        return host + "/" + page;
    }

    private async void ShowBrowserAddress(string address, bool addHistory = true, bool restoreOnly = false)
    {
        if (_bridge is not { } bridge) return;
        var session = bridge.SessionIdentity;
        var version = ++_browserVersion;
        address = NormalizeBrowserAddress(address);
        if (_browserHistoryAddress is { } previous)
        {
            if (_webPositions.Count >= 64 && !_webPositions.ContainsKey(previous)) _webPositions.Remove(_webPositions.Keys.First());
            _webPositions[previous] = (BrowserScroll(), _neighborPage.Visible ? _neighborQuery : "");
        }
        var (offset, query) = !addHistory && _webPositions.TryGetValue(address, out var saved) ? saved : (0, "");
        _browserHistoryAddress = null;
        _portalSite.Hide();
        _neighborPage.Hide();
        _homeScroll.Hide();
        _browserTitle.Show();
        _browserSave.Hide();
        _browserReader.Text = "";
        _browserStatus.Text = "Открываю страницу…";
        _browserExcerpts.Clear();
        _browserImages.SetImages(null);
        ResetSocialPage();
        _browserDocumentId = null;
        _browserSave.Disabled = true;
        _browserAddress.Text = DisplayBrowserAddress(address);
        var document = address.StartsWith("doc:", StringComparison.Ordinal)
            ? bridge.OldPcDocuments.FirstOrDefault(document => document.Id == address[4..]) : null;
        if (document is not null)
        {
            if (!bridge.IsOldPcDocumentAccessible(document.Id))
            {
                BrowserUnavailable("Эта страница пока недоступна. Можно вернуться назад или открыть другую закладку.");
                return;
            }
            if (restoreOnly)
            {
                // Restoring a desktop is not a reading action. Only a previously
                // opened source may be projected; no openEffects are replayed.
                var opened = bridge.SelectRuntimeState().GetProperty("presentation").GetProperty("openedDocumentIds")
                    .EnumerateArray().Any(id => id.GetString() == document.Id);
                if (!opened) { ShowBrowserAddress("home"); return; }
            }
            else
            {
                try
                {
                    await bridge.HandleOldPcInputAsync(JsonSerializer.SerializeToElement(new { type = "open", documentId = document.Id }));
                }
                catch (Exception error)
                {
                    if (BrowserRequestCurrent(bridge, session, version)) BrowserUnavailable(error.Message);
                    return;
                }
                if (!BrowserRequestCurrent(bridge, session, version)) return;
            }
            // Resolve after the source's effects, using the shared content and
            // address projection rather than a copied source body.
            document = bridge.OldPcDocuments.Single(item => item.Id == document.Id);
            _browserDocumentId = document.Id;
            _browserTitle.Text = document.Title;
            _browserReader.Text = RenderLinkedSource(document.BodyMarkdown);
            var social = RenderSocialDocument(document);
            _browserImages.SetImages(social ? null : document.Images);
            _browserReader.Visible = !social;
            _browserExcerpts.Bind(bridge, document.Id);
            _browserSave.Show();
            _browserSave.Disabled = false;
            _browserStatus.Text = "Страница открыта. Ссылки ведут к связанным материалам.";
            if (!restoreOnly && !_desktop.VisitedDocumentIds.Contains(document.Id))
                _desktop.VisitedDocumentIds.Add(document.Id);
            RefreshResults();
        }
        else if (address is "home" or "village" or "yalkyn" or "kara-urman.local/exchange" or "about:history")
            RenderBrowserIndex(address);
        else if (TryShowPortal(address, offset) || TryShowNeighbors(address, offset, query))
        {
            _browserReader.Hide();
            _browserTitle.Hide();
            _browserStatus.Text = "Готово";
        }
        else
        {
            BrowserUnavailable("Адрес не найден. Проверьте написание или выберите сохранённый сайт.");
            return;
        }
        _browserHistoryAddress = address;
        if (addHistory) RememberAddress(address);
        ApplyBrowserStyle();
        if (offset > 0 && !_portalSite.Visible && !_neighborPage.Visible)
            Callable.From(() =>
            {
                if (_browserVersion != version) return;
                if (_socialScroll.Visible) _socialScroll.ScrollVertical = offset;
                else if (_homeScroll.Visible) _homeScroll.ScrollVertical = offset;
                else _browserReader.GetVScrollBar().Value = offset;
            }).CallDeferred();
        else _browserReader.ScrollToLine(0);
        MarkDesktopChanged();
    }

    private void RememberAddress(string address)
    {
        if (_desktop.BrowserIndex >= 0 && CurrentBrowserAddress() == address) return;
        var history = _desktop.BrowserHistory;
        int next = _desktop.BrowserIndex + 1;
        if (next < history.Count) history.RemoveRange(next, history.Count - next);
        history.Add(address);
        if (history.Count > 64) history.RemoveAt(0);
        _desktop.BrowserIndex = history.Count - 1;
    }

    private bool BrowserRequestCurrent(RuntimeBridge bridge, object? session, long version) =>
        IsInsideTree() && _screen.Visible && _bridge == bridge && _browserVersion == version
        && ReferenceEquals(session, bridge.SessionIdentity);

    private void BrowserUnavailable(string message)
    {
        ResetSocialPage();
        _browserHistoryAddress = null;
        _browserTitle.Text = "Страница недоступна";
        _browserReader.Text = EscapeBbCode(message) + "\n\n[url=home][u]Домашняя страница[/u][/url]";
        _browserStatus.Text = "Проверьте адрес или откройте сайт из избранного.";
        ApplyBrowserStyle();
    }

    private void RenderBrowserIndex(string address)
    {
        _browserTitle.Hide();
        _browserStatus.Text = "Готово";
        switch (address)
        {
            case "home":
                _browserReader.Hide();
                _homeScroll.Show();
                RenderHome();
                break;
            case "yalkyn":
                RenderSocialIndex();
                break;
            case "about:history":
                _browserTitle.Show();
                _browserTitle.Text = "Журнал посещений";
                _journalLinks.Clear();
                var history = new StringBuilder();
                foreach (var route in _desktop.BrowserHistory.AsEnumerable().Reverse().Distinct())
                {
                    if (route == address) continue;
                    var display = DisplayBrowserAddress(route);
                    if (display == "about:blank") continue;
                    // History text can include a typed search. Never put it in a BBCode tag.
                    int slot = _journalLinks.Count;
                    _journalLinks.Add(route);
                    history.AppendLine($"[url=visit:{slot}][u]{EscapeBbCode(display)}[/u][/url]").AppendLine();
                }
                _browserReader.Text = history.Length == 0 ? "Журнал пока пуст." : history.ToString();
                break;
            default:
                ShowVillageBanner();
                if (address == "kara-urman.local/exchange")
                {
                    _exchange.Show();
                    _connectedLine = Enumerable.Range(0, 8).LastOrDefault(i => HasMark("call." + i));
                    ShowLineBook();
                    _number.GrabFocus();
                    break;
                }
                var builder = new StringBuilder("[b]Исәнмесез![/b]    [url=exchange][u]Книга телефонистки[/u][/url]    •    [url=neighbors][u]Стена авыла[/u][/url]\n\n");
                builder.AppendLine("[b]Дела в деревне[/b]").AppendLine();
                foreach (var item in PortalArchive.Where(x => x.Section == LocalDesk).Take(3))
                    builder.AppendLine($"[url={PortalAddress(item.Id)}][u]{item.Title}[/u][/url]").AppendLine();
                builder.AppendLine("[b]Деревенский архив[/b]").AppendLine();
                if (_bridge is { } bridge)
                    foreach (var doc in bridge.OldPcDocuments.Where(x => x.SearchTerms.Contains("site:village")
                                 && bridge.IsOldPcDocumentAccessible(x.Id)))
                        builder.AppendLine($"[url=doc:{doc.Id}][u]{EscapeBbCode(doc.Title)}[/u][/url]").AppendLine();
                var tint = _accessibility.HighContrast ? "99dfff" : "0755a1";
                _browserReader.Text = builder.ToString().Replace("[u]", $"[color=#{tint}][u]")
                    .Replace("[/u]", "[/u][/color]");
                break;
        }
    }

    private void BrowseHistory(int direction)
    {
        var index = _desktop.BrowserIndex + (_browserHistoryAddress == null && direction < 0 ? 0 : direction);
        if (index < 0 || index >= _desktop.BrowserHistory.Count) return;
        _desktop.BrowserIndex = index;
        ShowBrowserAddress(_desktop.BrowserHistory[index], false);
    }

    private async void SaveBrowserDocument()
    {
        if (_bridge is not { } bridge || _browserDocumentId is not { } documentId) return;
        var version = _browserVersion;
        var session = bridge.SessionIdentity;
        _browserSave.Disabled = true;
        try
        {
            await bridge.HandleOldPcInputAsync(JsonSerializer.SerializeToElement(new { type = "save", documentId }));
            if (BrowserRequestCurrent(bridge, session, version))
                _browserStatus.Text = $"Документ добавлен в книжку · Выйдите из ПК, затем {JournalShortcutLabel()}";
        }
        catch (Exception error)
        {
            if (!BrowserRequestCurrent(bridge, session, version)) return;
            _browserStatus.Text = error.Message;
            _browserSave.Show();
            _browserSave.Disabled = false;
        }
    }

    private string RenderLinkedSource(string markdown)
    {
        var plain = SourceExcerptSelection.FormatSourceText(markdown);
        var output = new StringBuilder();
        var offset = 0;
        foreach (Match match in LocalLink.Matches(plain))
        {
            output.Append(EscapeBbCode(plain[offset..match.Index]));
            var route = match.Groups[2].Value;
            var allowed = !route.StartsWith("doc:", StringComparison.Ordinal)
                || _bridge is not null && _bridge.OldPcDocuments.Any(document => document.Id == route[4..]
                    && _bridge.IsOldPcDocumentAccessible(document.Id));
            if (allowed)
                output.Append("[url=").Append(route).Append("][u]").Append(EscapeBbCode(match.Groups[1].Value)).Append("[/u][/url]");
            else output.Append("Раздел пока недоступен");
            offset = match.Index + match.Length;
        }
        output.Append(EscapeBbCode(plain[offset..]));
        return output.ToString();
    }

    private static string EscapeBbCode(string text) => text.Replace("[", "[lb]", StringComparison.Ordinal);

    private void BuildPictures()
    {
        var body = CreateDesktopWindow("pictures", "Просмотр изображений", out _);
        var layout = new HSplitContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddChild(layout);
        _pictureList = new ItemList { Name = "Pictures", CustomMinimumSize = new Vector2(200, 0) };
        layout.AddChild(_pictureList);
        var right = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        layout.AddChild(right);
        _pictureText = new RichTextLabel { Name = "Source", SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            BbcodeEnabled = true, SelectionEnabled = true,
            Text = "Выберите фотографию. Можно приблизить изображение и прочитать подпись." };
        right.AddChild(_pictureText);
        _pictureText.MetaClicked += meta => NavigateBrowser(meta.AsString());
        _pictureReader = DocumentImageReader.Attach(_pictureText);
        _pictureList.ItemSelected += SelectPicture;
    }

    private void RefreshPictures()
    {
        if (_bridge is null || _pictureList is null) return;
        _pictureList.Clear();
        _pictureReader.SetImages(null);
        _pictureText.Text = "Выберите фотографию. Можно приблизить изображение и прочитать подпись.";
        foreach (var document in _bridge.OldPcDocuments.Where(document => document.Images is { Count: > 0 }
            && _bridge.IsOldPcDocumentAccessible(document.Id)))
            AddFileRow(_pictureList, document.Title, document.Id);
    }

    private async void SelectPicture(long index)
    {
        if (_bridge is not { } bridge || index < 0 || index >= _pictureList.ItemCount) return;
        var id = _pictureList.GetItemMetadata((int)index).AsString();
        var version = ++_pictureVersion;
        var session = bridge.SessionIdentity;
        try
        {
            await bridge.HandleOldPcInputAsync(JsonSerializer.SerializeToElement(new { type = "open", documentId = id }));
            if (_bridge != bridge || !_screen.Visible || version != _pictureVersion
                || !ReferenceEquals(session, bridge.SessionIdentity)) return;
            var document = bridge.OldPcDocuments.Single(document => document.Id == id);
            _pictureText.Text = RenderLinkedSource(document.BodyMarkdown);
            _pictureReader.SetImages(document.Images);
            _pictureReader.ShowPicture(true);
            RefreshResults();
        }
        catch (Exception error) { if (version == _pictureVersion) _pictureText.Text = error.Message; }
    }

    private static string SectionLabel(string section) => section switch
    {
        "archive_search" => "Архивный поиск", "documents_marat" => "Документы Марата",
        "tatarwiki" => "Татарвики", "saved_messages" => "Сообщения и письма",
        "internal_accounting" => "Внутренний учёт", "household_registry" => "Дома и семьи",
        "violations_compensation" => "Нарушения и компенсации", "kara_urman" => "Лес",
        "damaged_hidden" => "Повреждённые файлы", "household_misc" => "Хозяйство и фотографии",
        "notes" => "Заметки Айдара", "pictures" => "Фотографии", "trash" => "Корзина",
        _ => section
    };
}
