using Godot;

namespace Urman.Godot;

public partial class JournalUi
{
    private VBoxContainer _wordPage = null!;
    private HFlowContainer _wordSearchRow = null!;
    private LineEdit _wordSearch = null!;
    private OptionButton _wordStatus = null!;
    private Label _wordCount = null!;
    private SplitContainer _wordContent = null!;
    private ItemList _wordList = null!;
    private RichTextLabel _wordDetail = null!;
    private Button _wordPractice = null!, _wordListen = null!, _listenExercise = null!;
    private (string Source, string Spoken, string Translation)? _mansurLine;
    private int _listeningStep = -1;
    private HFlowContainer _wordActions = null!;
    private Button _wordReveal = null!, _wordHint = null!;
    private Button _wordRemembered = null!, _wordDifficult = null!, _wordReturn = null!;
    private IReadOnlyList<ResolvedVocabularyEntry> _wordEntries = [];
    private IReadOnlyList<ResolvedVocabularyEntry> _visibleWords = [];
    private string? _activeWordId;
    private object? _wordSession;
    private string? _wordAudioSource;

    // A round belongs only to the open page. Self-assessment never teaches
    // vocabulary, confirms a hypothesis, or touches narrative/save state.
    private sealed class WordRound(IReadOnlyList<ResolvedVocabularyEntry> cards, bool reverse)
    {
        public readonly IReadOnlyList<ResolvedVocabularyEntry> Cards = cards;
        public readonly List<ResolvedVocabularyEntry> Difficult = [];
        public readonly bool Reverse = reverse;
        public int Index;
        public bool Revealed;
        public bool Hint;
        public bool Complete => Index >= Cards.Count;
    }

    private WordRound? _wordRound;

    internal void OpenReadingBook()
    {
        if (_notesLoadInProgress || _screen.Visible) return;
        // A forgotten search in the journal should not leave a blank spread.
        _wordStatus.Select(0);
        _wordSearch.Text = string.Empty;
        ToggleQuickAccessPage(5);
        if (!_screen.Visible || _tabs.CurrentTab != 5) return;
        FilterVocabulary();
        if (_visibleWords.Count > 0) _wordList.GrabFocus();
        else if (_listenExercise.Visible) _listenExercise.GrabFocus();
    }

    private void BuildVocabularyUi()
    {
        _tabs.SetTabTitle(2, "Дела");
        _tabs.AddTab("Слова"); // Existing tab indices 0–4 remain stable.
        _wordPage = new VBoxContainer { Name = "Vocabulary", Visible = false,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _wordPage.AddThemeConstantOverride("separation", UrmanUiTheme.Space.S);
        GetNode<VBoxContainer>("Screen/Book/Layout").AddChild(_wordPage);

        _wordSearchRow = new HFlowContainer { Name = "SearchRow" };
        _wordPage.AddChild(_wordSearchRow);
        _wordSearch = new LineEdit { Name = "Search", PlaceholderText = "Слово, перевод или источник",
            ClearButtonEnabled = true, CustomMinimumSize = new Vector2(188, 0),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _wordSearchRow.AddChild(_wordSearch);
        _wordStatus = new OptionButton { Name = "Status" };
        foreach (var status in new[] { "Все слова", "Гипотезы", "Подтверждено" }) _wordStatus.AddItem(status);
        _wordStatus.Select(0);
        _wordSearchRow.AddChild(_wordStatus);
        _wordPractice = new Button { Name = "Practice", Text = "Повторить", Disabled = true,
            TooltipText = "Повторить слова из текущего списка по памяти" };
        _wordSearchRow.AddChild(_wordPractice);
        _listenExercise = new Button { Name = "Listening", Text = "На слух", Visible = false,
            TooltipText = "Послушать вопрос Мансура в дороге, затем открыть фразу и перевод" };
        _listenExercise.Pressed += () => ShowListeningStep(0);
        _wordSearchRow.AddChild(_listenExercise);
        _wordCount = new Label { Name = "Count", ThemeTypeVariation = UrmanUiTheme.Hint,
            AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _wordPage.AddChild(_wordCount);

        _wordContent = new SplitContainer { Name = "Content", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _wordPage.AddChild(_wordContent);
        _wordList = new ItemList { Name = "Entries", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1,
            FocusMode = Control.FocusModeEnum.All };
        _wordContent.AddChild(_wordList);
        _wordDetail = new RichTextLabel { Name = "Detail", BbcodeEnabled = true,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 2,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ScrollActive = true, SelectionEnabled = true, FocusMode = Control.FocusModeEnum.All };
        _wordDetail.AddThemeFontSizeOverride("bold_font_size", UrmanUiTheme.Size.Heading + 6);
        _wordContent.AddChild(_wordDetail);

        _wordActions = new HFlowContainer { Name = "PracticeActions", Visible = false };
        _wordPage.AddChild(_wordActions);
        _wordReveal = new Button { Name = "Reveal", Text = "Сверить" };
        _wordHint = new Button { Name = "Hint", Text = "Первая буква", ThemeTypeVariation = UrmanUiTheme.ChoiceButton };
        _wordRemembered = new Button { Name = "Remembered", Text = "Вспомнил" };
        _wordDifficult = new Button { Name = "Difficult", Text = "На повтор", TooltipText = "Отложить до следующего круга",
            ThemeTypeVariation = UrmanUiTheme.ChoiceButton };
        _wordReturn = new Button { Name = "Return", Text = "К словарю", ThemeTypeVariation = UrmanUiTheme.QuietButton };
        _wordActions.AddChild(_wordReveal);
        _wordActions.AddChild(_wordHint);
        _wordActions.AddChild(_wordRemembered);
        _wordActions.AddChild(_wordDifficult);
        _wordListen = new Button { Name = "Replay", Text = "Послушать фразу", ThemeTypeVariation = UrmanUiTheme.ChoiceButton };
        _wordActions.AddChild(_wordListen);
        _wordActions.AddChild(_wordReturn);

        _wordSearch.TextChanged += _ => FilterVocabulary();
        _wordSearch.TextSubmitted += _ => { if (_visibleWords.Count > 0) _wordList.GrabFocus(); };
        _wordStatus.ItemSelected += _ => FilterVocabulary();
        _wordList.ItemSelected += index =>
        {
            if (_wordRound is null && _listeningStep < 0 && index >= 0 && index < _visibleWords.Count) ShowWord(_visibleWords[(int)index]);
        };
        _wordList.ItemActivated += _ => _wordDetail.GrabFocus();
        _wordPractice.Pressed += BeginWordPractice;
        _wordListen.Pressed += () =>
        {
            if (_wordAudioSource is { } source && _wordPage.IsVisibleInTree()
                && ReferenceEquals(_wordSession, _bridge?.SessionIdentity))
                PrologueVoice.ReplaySource(_wordListen, source);
        };
        _wordHint.Pressed += () =>
        {
            if (_wordRound is not { Complete: false, Revealed: false } round) return;
            round.Hint = true;
            DrawWordRound(focus: true);
        };
        _wordReveal.Pressed += RevealOrRepeatWord;
        _wordRemembered.Pressed += () => RateWord(difficult: false);
        _wordDifficult.Pressed += () => RateWord(difficult: true);
        _wordReturn.Pressed += () => EndWordPractice(restoreFocus: true);
        _wordPage.Resized += FitVocabularyColumns;
        _wordPage.VisibilityChanged += () =>
        {
            if (!_wordPage.IsVisibleInTree()) EndWordPractice(restoreFocus: false);
        };
        _tabs.TabChanged += index =>
        {
            _wordPage.Visible = index == 5;
            if (_wordPage.Visible && _screen.Visible) _wordSearch.GrabFocus();
        };
        ApplyVocabularyPresentation();
    }

    private void FitVocabularyColumns()
    {
        // Preserve the reader and list paths as well as a manually dragged
        // split when resizing within the same orientation.
        var scale = Mathf.Clamp((float)_accessibility.TextScale, .8f, 1.6f);
        var stacked = _wordPage.Size.X < 600 * scale;
        if (_wordContent.Vertical == stacked) return;
        _wordContent.Vertical = stacked;
        if (_wordList.Visible) _wordContent.SplitOffsets = [0];
    }

    private void ApplyVocabularyPresentation()
    {
        if (_wordDetail is null) return;
        var colours = UrmanUiTheme.Colours(_accessibility);
        _wordDetail.AddThemeStyleboxOverride("normal",
            UrmanUiTheme.PlateBox(colours.InkRaised, colours.Line, 1, marginY: UrmanUiTheme.Space.M));
        _wordDetail.AddThemeFontOverride("bold_font",
            _accessibility.HighContrast ? UrmanUiTheme.DisplayFont : UrmanUiTheme.TitleFont);
        FitVocabularyColumns();
        if (_listeningStep >= 0) return;
        if (_wordRound is not null) DrawWordRound(focus: false);
        else if (_visibleWords.FirstOrDefault(entry => entry.Id == _activeWordId) is { } current) ShowWord(current);
    }

    private void ClearVocabularyPage()
    {
        _wordSession = null;
        _mansurLine = null;
        _listenExercise.Visible = false;
        _wordEntries = [];
        _activeWordId = null;
        _wordStatus.Select(0);
        _wordSearch.Text = string.Empty;
        FilterVocabulary();
        _vocabularySummary.Text = BuildWordSummary();
        _vocabularySummary.Visible = false;
    }

    private void RefreshVocabularyPage()
    {
        if (_notesLoadInProgress || _bridge?.SessionIdentity is not { } session) return;
        if (!ReferenceEquals(_wordSession, session))
        {
            ClearVocabularyPage();
            _wordSession = session;
        }
        // The opening question may contain no dictionary term. A saved
        // answer proves the player heard it even in a beginner's empty book.
        if (_mansurLine is null && _bridge.HasNivaLanguageResponse)
        {
            var talk = _bridge.RequireDialogue(RuntimeBridge.NivaLanguageDialogueId);
            var textId = talk.Nodes[talk.StartNodeId].TextId;
            var parts = _bridge.ResolveText(textId).Split("\n(", 2, StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && parts[1].EndsWith(')') && PrologueVoice.CanReplaySource(textId))
            {
                _mansurLine = (textId, parts[0], parts[1][..^1]);
                _listenExercise.Visible = true;
                if (_wordEntries.Count == 0) FilterVocabulary();
            }
        }
        var entries = _bridge.LearnedVocabulary();
        // Runtime notifications also come from unrelated actions. Retain the
        // question, scroll and selection unless the actual projection changed.
        if (entries.Count == _wordEntries.Count && entries.Zip(_wordEntries).All(pair =>
            pair.First.Id == pair.Second.Id && pair.First.Status == pair.Second.Status
            && pair.First.SourceTitle == pair.Second.SourceTitle && pair.First.SourceId == pair.Second.SourceId
            && pair.First.Term == pair.Second.Term && pair.First.Meaning == pair.Second.Meaning
            && pair.First.Examples.SequenceEqual(pair.Second.Examples))) return;
        _wordEntries = entries;
        FilterVocabulary();
        _vocabularySummary.Text = BuildWordSummary();
        _vocabularySummary.Visible = _wordEntries.Count != 0;
    }

    private void FilterVocabulary()
    {
        var wasPractising = _wordRound is not null || _listeningStep >= 0;
        _listeningStep = -1;
        _wordRound = null;
        _wordSearchRow.Visible = _wordList.Visible = true;
        _wordHint.Visible = _wordReveal.Visible = _wordReturn.Visible = false;
        _wordRemembered.Visible = _wordDifficult.Visible = false;
        SetWordAudio(null);
        _wordDetail.HorizontalAlignment = HorizontalAlignment.Left;
        _wordDetail.VerticalAlignment = VerticalAlignment.Top;
        var query = _wordSearch.Text.Trim();
        _visibleWords = _wordEntries.Where(entry =>
            (_wordStatus.Selected == 0 || (_wordStatus.Selected == 1
                ? entry.Status != "confirmed" : entry.Status == "confirmed"))
            && (query.Length == 0 || entry.Term.Contains(query, StringComparison.OrdinalIgnoreCase)
                || entry.Meaning.Contains(query, StringComparison.OrdinalIgnoreCase)
                || entry.SourceTitle.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
        _wordList.Clear();
        foreach (var entry in _visibleWords)
            _wordList.AddItem($"{(entry.Status == "confirmed" ? "✓" : "?")} {entry.Term}");
        var confirmed = _visibleWords.Count(entry => entry.Status == "confirmed");
        _wordPractice.Disabled = _visibleWords.Count == 0;
        _wordCount.Text = _wordEntries.Count == 0
            ? "Здесь появятся слова из разговоров и прочитанных документов."
            : _visibleWords.Count == 0
                ? "По запросу и фильтру слов не найдено."
                : $"Слова   {_visibleWords.Count} из {_wordEntries.Count}     ·     ✓ Подтверждено {confirmed}     ·     ? Гипотезы {_visibleWords.Count - confirmed}";
        if (wasPractising && _wordPage.IsVisibleInTree()) _wordSearch.GrabFocus();
        if (_visibleWords.Count == 0)
        {
            _activeWordId = null;
            _wordDetail.Text = _wordEntries.Count == 0 && _mansurLine is not null
                ? "[b]Помните, что спросил бабай?[/b]\n\nНажмите «На слух», чтобы ещё раз услышать его голос в дороге."
                : _wordEntries.Count == 0
                ? "[b]Первые слова[/b]\n\nПоговорите с жителями или откройте документ. Здесь останутся слова и фразы, которые встретил Айдар."
                : "[b]Нет совпадений[/b]\n\nИзмените запрос или выберите «Все слова».";
            return;
        }
        var index = _visibleWords.ToList().FindIndex(entry => entry.Id == _activeWordId);
        if (index < 0) index = 0;
        _wordList.Select(index);
        _wordList.EnsureCurrentIsVisible();
        ShowWord(_visibleWords[index]);
    }

    private static string WordText(string text) => text.Replace("[", "[lb]", StringComparison.Ordinal);

    private void ShowWord(ResolvedVocabularyEntry entry)
    {
        _activeWordId = entry.Id;
        _wordDetail.Text = WordCard(entry);
        _wordDetail.ScrollToLine(0);
        SetWordAudio(entry);
    }

    private string WordCard(ResolvedVocabularyEntry entry, string? heardForm = null)
    {
        var colours = UrmanUiTheme.Colours(_accessibility);
        var confirmed = entry.Status == "confirmed";
        var ink = confirmed ? colours.Confirmed : colours.Hypothesis;
        var status = confirmed ? "✓  Подтверждено" : "?  Гипотеза · Айдар пока не проверил значение";
        var size = Mathf.RoundToInt(_wordDetail.GetThemeFontSize("normal_font_size") * 1.28f);
        var lines = new List<string>
        {
            $"[color=#{ink.ToHtml(false)}]{status}[/color]",
            $"[b]{WordText(heardForm ?? entry.Term)}[/b]"
        };
        if (heardForm is not null && !string.Equals(heardForm, entry.Term, StringComparison.OrdinalIgnoreCase))
            lines.Add($"В словаре — {WordText(entry.Term)}");
        lines.Add($"[font_size={size}]{WordText(entry.Meaning)}[/font_size]");
        lines.Add($"\n[color=#{colours.TextMuted.ToHtml(false)}]Первый источник[/color]\n{WordText(entry.SourceTitle)}");
        foreach (var example in entry.Examples) lines.Add($"\n[i]{WordText(example)}[/i]");
        return string.Join("\n", lines);
    }

    private void SetWordAudio(ResolvedVocabularyEntry? entry)
    {
        _wordAudioSource = entry is { Examples.Count: > 0 } && PrologueVoice.CanReplaySource(entry.SourceId)
            ? entry.SourceId : null;
        _wordListen.Visible = _wordAudioSource is not null;
        _wordActions.Visible = _wordRound is not null || _wordListen.Visible;
    }

    private void ShowListeningStep(int step)
    {
        if (_mansurLine is not { } line || !_wordPage.IsVisibleInTree()
            || !ReferenceEquals(_wordSession, _bridge?.SessionIdentity)) return;
        _listeningStep = step;
        _wordSearchRow.Visible = _wordList.Visible = false;
        _wordActions.Visible = _wordListen.Visible = _wordReveal.Visible = _wordReturn.Visible = true;
        _wordAudioSource = line.Source;
        _wordCount.Text = "На слух    ·    Мансур бабай    ·    По дороге домой";
        _wordDetail.HorizontalAlignment = HorizontalAlignment.Center;
        _wordDetail.VerticalAlignment = VerticalAlignment.Center;
        _wordDetail.Text = step switch
        {
            0 => "[b]О чём спросил бабай?[/b]\n\nПослушайте и попробуйте повторить за ним.",
            1 => $"[b]{WordText(line.Spoken)}[/b]\n\nКак бы вы сказали это по-русски?",
            _ => $"[b]{WordText(line.Spoken)}[/b]\n\n{WordText(line.Translation)}"
        };
        _wordReveal.Text = step switch { 0 => "Показать фразу", 1 => "Показать перевод", _ => "Ещё раз на слух" };
        _wordDetail.ScrollToLine(0);
        _wordReveal.GrabFocus();
        if (step == 0) PrologueVoice.ReplaySource(_wordListen, line.Source);
    }

    private void BeginWordPractice()
    {
        if (_visibleWords.Count == 0) return;
        // Start after the visible answer without moving the dictionary cursor.
        var start = _visibleWords.TakeWhile(entry => entry.Id != _activeWordId).Count() + 1;
        _wordRound = new WordRound(_visibleWords.Skip(start).Concat(_visibleWords.Take(start)).ToArray(), false);
        _wordSearchRow.Visible = _wordList.Visible = false;
        _wordReturn.Visible = true;
        DrawWordRound(focus: true);
    }

    private void EndWordPractice(bool restoreFocus)
    {
        if (_wordRound is null && _listeningStep < 0) return;
        var back = _listeningStep >= 0 ? _listenExercise : _wordPractice;
        FilterVocabulary();
        if (restoreFocus && _wordPage.IsVisibleInTree()) back.GrabFocus();
    }

    private void RevealOrRepeatWord()
    {
        if (_listeningStep >= 0)
        {
            ShowListeningStep((_listeningStep + 1) % 3);
            return;
        }
        if (_wordRound is not { } round) return;
        if (round.Complete)
        {
            var next = round.Difficult.Count > 0 ? round.Difficult : round.Cards;
            _wordRound = new WordRound(next, !round.Reverse);
        }
        else round.Revealed = true;
        DrawWordRound(focus: true);
    }

    private void RateWord(bool difficult)
    {
        if (_wordRound is not { Complete: false, Revealed: true } round) return;
        if (difficult) round.Difficult.Add(round.Cards[round.Index]);
        round.Index++;
        round.Hint = round.Revealed = false;
        DrawWordRound(focus: true);
    }

    private void DrawWordRound(bool focus)
    {
        if (_wordRound is not { } round) return;
        _wordRemembered.Visible = _wordDifficult.Visible = round.Revealed;
        _wordReveal.Visible = !round.Revealed;
        _wordHint.Visible = false;
        _wordReveal.Text = !round.Complete ? "Сверить" : round.Difficult.Count > 0 ? "Только сложные" : "Ещё круг";
        _wordDetail.HorizontalAlignment = round.Revealed ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        _wordDetail.VerticalAlignment = round.Revealed ? VerticalAlignment.Top : VerticalAlignment.Center;
        if (round.Complete)
        {
            _wordCount.Text = $"Повторение    ·    {round.Cards.Count} из {round.Cards.Count}";
            var difficult = round.Difficult.Count;
            _wordDetail.Text = difficult == 0
                ? "[b]Всё вспомнилось[/b]\n\nЕщё один круг? Перевернём карточки."
                : $"[b]Круг завершён[/b]\n\nНа повторение отложено {difficult} из {round.Cards.Count}.\nПопробуем ещё раз с другим вопросом?";
            SetWordAudio(null);
        }
        else
        {
            var entry = round.Cards[round.Index];
            _wordCount.Text = $"Повторение    ·    {round.Index + 1} из {round.Cards.Count}    ·    "
                + (entry.Status == "confirmed" ? "✓ Подтверждено" : "? Гипотеза");
            if (round.Difficult.Count > 0) _wordCount.Text += $"    ·    На повтор {round.Difficult.Count}";
            var (question, form) = WordQuestion(entry, round.Reverse);
            var answer = form ?? (round.Reverse ? entry.Term : entry.Meaning);
            var first = answer.FirstOrDefault(char.IsLetter);
            _wordHint.Visible = !round.Revealed && !round.Hint && first != default && answer.Length > 1;
            if (round.Hint) question += $"\n\nПервая буква — {first}…";
            _wordDetail.Text = round.Revealed ? WordCard(entry, form) : question;
            SetWordAudio(round.Revealed ? entry : null);
        }
        _wordDetail.ScrollToLine(0);
        if (focus) (round.Revealed ? _wordRemembered : _wordReveal).GrabFocus();
    }

    private static (string Question, string? HeardForm) WordQuestion(ResolvedVocabularyEntry entry, bool reverse)
    {
        var confirmed = entry.Status == "confirmed";
        if (!reverse)
        {
            // Use one complete occurrence. In particular, never strip a suffix
            // from an inflected form or ask for a lemma that wasn't spoken.
            foreach (var line in entry.Examples)
            {
                if (line.Length > 220 || !VocabularyTerms.TryFind(line, entry.Term, out var offset, out var length)) continue;
                var rest = line[(offset + length)..];
                if (VocabularyTerms.TryFind(rest, entry.Term, out _, out _)) continue;
                var before = line[..offset];
                if (!before.Any(char.IsLetter) && !rest.Any(char.IsLetter)) continue;
                var cue = WordText(before) + "____" + WordText(rest);
                return ($"Какое слово было на месте пропуска?\n\n[i]{cue}[/i]", line.Substring(offset, length));
            }
            var question = confirmed ? "Что это значит по-русски?" : "Как Айдар понял это слово?";
            return ($"{question}\n\n[b]{WordText(entry.Term)}[/b]", null);
        }
        var prompt = confirmed ? "Как это будет по-татарски?" : "К какому слову относится догадка Айдара?";
        return ($"{prompt}\n\n[b]{WordText(entry.Meaning)}[/b]", null);
    }

    private string BuildWordSummary() => _wordEntries.Count == 0
        ? "ТАТАРСКИЕ СЛОВА\n—"
        : "ТАТАРСКИЕ СЛОВА\n" + string.Join(" · ", _wordEntries.Select(entry =>
            $"{entry.Term} — {entry.Meaning}" + (entry.Status == "confirmed" ? "" : " (услышано)")))
          + (_wordEntries.Any(entry => entry.Status != "confirmed")
              ? "\n«услышано» — Айдар слышал слово, но ещё не проверил его значение."
              : string.Empty);
}
