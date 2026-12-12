using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

/// <summary>One fold-out line shared by the paper reader and conversations.
/// Reading a translation is optional and never commits a story choice.</summary>
internal sealed class VocabularyMargin
{
    private readonly HBoxContainer _row = new() { Name = "VocabularyMargin", Visible = false };
    private readonly Button _open = new() { Name = "Words", Alignment = HorizontalAlignment.Left,
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true };
    private readonly Button _listen = new() { Name = "Replay", Text = "Послушать ещё раз" };
    private readonly Label _definition = new() { Name = "Meaning", AutowrapMode = TextServer.AutowrapMode.WordSmart,
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _next = new() { Name = "Next" };
    private readonly Button _fold = new() { Name = "Fold", Text = "Свернуть" };
    private readonly bool _paper;
    private List<RuntimeBridge.ReadingWord> _words = [];
    private Action? _replay;
    private int _revision;
    private int _index = -1;
    private bool _selecting;

    internal VocabularyMargin(Control after, bool paper)
    {
        _paper = paper;
        var layout = after.GetParent();
        layout.AddChild(_row);
        layout.MoveChild(_row, after.GetIndex() + 1);
        _row.AddThemeConstantOverride("separation", UrmanUiTheme.Space.S);
        foreach (var child in new Control[] { _open, _listen, _definition, _next, _fold })
        {
            if (!paper && child is Button) child.ThemeTypeVariation = UrmanUiTheme.QuietButton;
            _row.AddChild(child);
        }
        _open.Pressed += () =>
        {
            if (_words.Count == 0) return;
            ShowWord(0);
            (_next.Visible ? _next : _fold).GrabFocus();
        };
        _listen.Pressed += () => _replay?.Invoke();
        _next.Pressed += () => ShowWord((_index + 1) % _words.Count);
        _fold.Pressed += () => Collapse();
    }

    internal void Apply(AccessibilitySettingsSnapshot settings)
    {
        if (!_paper) return;
        _definition.AddThemeColorOverride("font_color", settings.HighContrast ? Colors.Black : UrmanUiTheme.NotebookInk);
        _definition.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
    }

    internal void Clear()
    {
        _revision++;
        _words = [];
        _replay = null;
        _index = -1;
        _selecting = false;
        _row.Visible = false;
        _open.Text = _definition.Text = string.Empty;
    }

    internal void SelectingExcerpt(bool selecting)
    {
        _selecting = selecting;
        _row.Visible = !_selecting && (_words.Count > 0 || _replay is not null);
    }

    internal async Task BindAsync(RuntimeBridge bridge, string text, string sourceId, Action? replay = null)
    {
        Clear();
        if (bridge.SessionIdentity is not { } session) return;
        var revision = _revision;
        _replay = replay;
        ShowSummary();
        await bridge.ObserveVocabularyTextAsync(text, sourceId);
        if (revision != _revision || !GodotObject.IsInstanceValid(_row) || !_row.IsInsideTree()
            || !GodotObject.IsInstanceValid(bridge) || !ReferenceEquals(session, bridge.SessionIdentity)) return;
        _words = bridge.ReadingVocabulary(text);
        if (_words.Count == 0) return;
        var more = _words.Count > 2 ? $"  +{_words.Count - 2}" : string.Empty;
        _open.Text = "Разобрать · " + string.Join(", ", _words.Take(2).Select(word => word.Printed)) + more;
        ShowSummary();
    }

    private void ShowSummary()
    {
        _index = -1;
        _definition.Visible = _next.Visible = _fold.Visible = false;
        _listen.Visible = _replay is not null;
        _open.Visible = _words.Count > 0;
        _row.Visible = !_selecting && (_listen.Visible || _open.Visible);
    }

    private void ShowWord(int index)
    {
        _index = index;
        var word = _words[index];
        var headword = word.Printed.Equals(word.Term, StringComparison.OrdinalIgnoreCase)
            ? word.Printed : $"{word.Printed} → {word.Term}";
        var status = word.Confirmed ? "Подтверждено" : "Догадка";
        _definition.Text = $"{headword} — {word.Meaning}  ·  {status}";
        _definition.Visible = _fold.Visible = true;
        _open.Visible = _listen.Visible = false;
        _next.Visible = _words.Count > 1;
        _next.Text = $"{index + 1} / {_words.Count}  →";
        _next.TooltipText = "Следующее слово";
    }

    internal bool Collapse()
    {
        if (_index < 0 || !_row.IsVisibleInTree()) return false;
        ShowSummary();
        _open.GrabFocus();
        return true;
    }

    internal bool ActivateFocused()
    {
        if (!_row.IsVisibleInTree() || _row.GetViewport().GuiGetFocusOwner() is not Button { Disabled: false } button
            || button.GetParent() != _row || !button.IsVisibleInTree()) return false;
        button.EmitSignal(Button.SignalName.Pressed);
        return true;
    }
}
