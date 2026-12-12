using Godot;

namespace Urman.Godot;

public partial class OldPcUi
{
    // This game reads the dictionary and keeps its score only in the open
    // session. The ordinary reader and its selection stay mounted underneath.
    private const int PairLimit = 4;
    private readonly record struct WordPair(string Id, string Word, string Meaning);

    private sealed class PairRound(WordPair[] cards, int[] choices)
    {
        public readonly WordPair[] Cards = cards;
        public readonly int[] Choices = choices;
        public readonly HashSet<int> Solved = [];
        public readonly HashSet<int> Missed = [];
        public int Current;
        public int Errors;
        public bool Complete => Solved.Count == Cards.Length;

        public void Advance(int direction)
        {
            if (Complete) return;
            do Current = (Current + Cards.Length + direction) % Cards.Length;
            while (Solved.Contains(Current));
        }
    }

    private Control _dictionaryView = null!;
    private Button _pairStart = null!;
    private VBoxContainer _pairPage = null!;
    private Label _pairScore = null!;
    private Label _pairFeedback = null!;
    private ScrollContainer _pairBoard = null!;
    private RichTextLabel _pairReview = null!;
    private Button _pairRepeat = null!;
    private readonly Button[] _pairWords = new Button[PairLimit];
    private readonly Button[] _pairMeanings = new Button[PairLimit];
    private WordPair[] _pairPool = [];
    private PairRound? _pairRound;
    private Control PairFocus => _pairRound is { Complete: false } round ? _pairWords[round.Current] : _pairRepeat;

    private void BuildWordPairs(VBoxContainer body, HSplitContainer dictionary, VBoxContainer reader)
    {
        _dictionaryView = dictionary;
        _pairStart = DesktopButton(reader, "WordPairs", "Собрать пары", StartWordPairs);
        _pairPage = new VBoxContainer { Name = "WordPairs", Visible = false,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddChild(_pairPage);
        var header = new HBoxContainer { Name = "Header" };
        _pairPage.AddChild(header);
        _pairScore = new Label { Name = "Score", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart };
        header.AddChild(_pairScore);
        _pairRepeat = DesktopButton(header, "Repeat", "Ещё раунд", StartWordPairs);
        var back = DesktopButton(header, "Back", "В словарь [Esc]", () => EndWordPairs(true));
        BindPairKeys(back);
        BindPairKeys(_pairRepeat);

        _pairFeedback = new Label { Name = "Feedback", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _pairPage.AddChild(_pairFeedback);
        _pairBoard = new ScrollContainer { Name = "Board", FollowFocus = true,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _pairPage.AddChild(_pairBoard);
        var rows = new VBoxContainer { Name = "Rows", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 8);
        _pairBoard.AddChild(rows);
        for (var i = 0; i < PairLimit; i++)
        {
            var index = i;
            var row = new HBoxContainer { Name = "Row" + index, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 12);
            rows.AddChild(row);
            var word = _pairWords[i] = DesktopButton(row, "Word", "", () => SelectPairWord(index));
            var meaning = _pairMeanings[i] = DesktopButton(row, "Meaning", "", () => AnswerPair(index));
            word.ToggleMode = true;
            meaning.Alignment = HorizontalAlignment.Left;
            meaning.SizeFlagsStretchRatio = 2;
            foreach (var button in new[] { word, meaning })
            {
                button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                button.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                BindPairKeys(button);
            }
        }
        _pairReview = new RichTextLabel { Name = "Review", BbcodeEnabled = false,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.All };
        _pairPage.AddChild(_pairReview);
        BindPairKeys(_pairReview);
    }

    private void RefreshWordPairs(bool changedSession)
    {
        _pairPool = _vocabularyEntries
            .Where(entry => entry.Language == "tt" && entry.Status == "confirmed"
                && !string.IsNullOrWhiteSpace(entry.Term) && !string.IsNullOrWhiteSpace(entry.Meaning))
            .Select(entry => new WordPair(entry.Id, entry.Term.Trim(), entry.Meaning.Trim()))
            .DistinctBy(pair => pair.Word, StringComparer.OrdinalIgnoreCase)
            .DistinctBy(pair => pair.Meaning, StringComparer.OrdinalIgnoreCase).ToArray();
        _pairStart.Disabled = _pairPool.Length < 2;
        if (_pairRound is { } round && (changedSession || !round.Cards.All(card => _pairPool.Contains(card))))
            EndWordPairs(_focusedWindow == "vocabulary" && _pairPage.IsVisibleInTree());
    }

    private bool PairSessionCurrent()
    {
        if (_vocabularySession is not null && ReferenceEquals(_bridge?.SessionIdentity, _vocabularySession)) return true;
        RefreshVocabulary();
        return false;
    }

    private void StartWordPairs()
    {
        if (!PairSessionCurrent() || _pairPool.Length < 2) return;
        var pool = _pairPool.ToArray();
        Random.Shared.Shuffle(pool);
        // Give missed pairs another turn, then fill the board with fresh words.
        if (_pairRound is { } last)
            pool = pool.OrderBy(pair => last.Missed.Any(i => last.Cards[i] == pair) ? 0
                : last.Cards.Contains(pair) ? 2 : 1).ToArray();
        var cards = pool.Take(PairLimit).ToArray();
        var choices = Enumerable.Range(0, cards.Length).ToArray();
        Random.Shared.Shuffle(choices);
        // Keep both permutations possible with two cards. On larger boards
        // avoid handing out an entire table of pre-aligned translations.
        if (cards.Length > 2 && choices.All(i => choices[i] == i))
            (choices[0], choices[^1]) = (choices[^1], choices[0]);
        _pairRound = new PairRound(cards, choices);
        _dictionaryView.Hide();
        _pairPage.Show();
        _pairBoard.Show();
        _pairReview.Hide();
        _pairRepeat.Hide();
        DrawWordPairs("Выберите слово слева и его значение справа.");
    }

    private void SelectPairWord(int index)
    {
        if (!PairSessionCurrent() || _pairRound is not { Complete: false } round
            || index >= round.Cards.Length || round.Solved.Contains(index)) return;
        round.Current = index;
        DrawWordPairs($"Что значит «{round.Cards[index].Word}»?");
    }

    private void AnswerPair(int choice)
    {
        if (!PairSessionCurrent() || _pairRound is not { Complete: false } round
            || choice >= round.Choices.Length || round.Solved.Contains(round.Choices[choice])) return;
        var word = round.Cards[round.Current];
        if (round.Choices[choice] != round.Current)
        {
            round.Missed.Add(round.Current);
            round.Errors++;
            DrawWordPairs($"У слова «{word.Word}» другое значение. Попробуйте ещё раз.");
            return;
        }

        round.Solved.Add(round.Current);
        if (!round.Complete)
        {
            round.Advance(1);
            DrawWordPairs($"Верно! {word.Word} — {word.Meaning}");
            return;
        }

        _pairBoard.Hide();
        _pairReview.Show();
        _pairRepeat.Show();
        _pairScore.Text = round.Errors == 0 ? "Все пары без ошибок!" : "Все пары собраны";
        _pairFeedback.Text = $"С первой попытки — {round.Cards.Length - round.Missed.Count} из {round.Cards.Length}. "
            + (round.Errors == 0 ? "Ещё один раунд?" : $"Ошибок — {round.Errors}. Повторим трудные слова?");
        _pairReview.Text = string.Join("\n\n", round.Cards.Select((pair, i) =>
            $"{pair.Word} — {pair.Meaning}" + (round.Missed.Contains(i) ? "   ·   на повтор" : "")));
        _pairReview.ScrollToLine(0);
        _pairRepeat.GrabFocus();
    }

    private void DrawWordPairs(string feedback)
    {
        if (_pairRound is not { } round) return;
        _pairScore.Text = $"Собрано пар — {round.Solved.Count} из {round.Cards.Length}     Ошибок — {round.Errors}";
        _pairFeedback.Text = feedback + $"\n↑ ↓ — выбрать слово      1–{round.Cards.Length} — ответить";
        for (var i = 0; i < PairLimit; i++)
        {
            var word = _pairWords[i];
            var meaning = _pairMeanings[i];
            word.GetParent<Control>().Visible = i < round.Cards.Length;
            if (i >= round.Cards.Length) continue;
            word.Disabled = round.Solved.Contains(i);
            word.ButtonPressed = i == round.Current;
            word.Text = (word.Disabled ? "✓  " : word.ButtonPressed ? "►  " : "") + round.Cards[i].Word;
            var answer = round.Choices[i];
            meaning.Disabled = round.Solved.Contains(answer);
            meaning.Text = (meaning.Disabled ? "✓" : (i + 1).ToString()) + "    " + round.Cards[answer].Meaning;
        }
        PairFocus.GrabFocus();
    }

    private void BindPairKeys(Control control)
    {
        control.GuiInput += input =>
        {
            if (_pairRound is not { } round || _focusedWindow != "vocabulary" || _startMenu.Visible
                || input is not InputEventKey { Pressed: true, Echo: false, CtrlPressed: false,
                    MetaPressed: false, AltPressed: false, ShiftPressed: false } key) return;
            var choice = (int)key.Keycode - (int)Key.Key1;
            if (key.Keycode == Key.Escape) EndWordPairs(true);
            else if (!round.Complete && key.Keycode is Key.Up or Key.Down)
            {
                round.Advance(key.Keycode == Key.Up ? -1 : 1);
                SelectPairWord(round.Current);
            }
            else if (!round.Complete && choice >= 0 && choice < round.Choices.Length) AnswerPair(choice);
            else return;
            control.AcceptEvent();
        };
    }

    private void EndWordPairs(bool focus)
    {
        _pairRound = null;
        _pairPage.Hide();
        _pairFeedback.Text = _pairReview.Text = "";
        foreach (var button in _pairWords.Concat(_pairMeanings)) button.Text = "";
        _dictionaryView.Show();
        if (focus) _dictionaryList.GrabFocus();
    }
}
