using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

/// <summary>
/// Presentation-only toast for optional assignments: a short title, a goal and
/// a live counter. It never owns quest state; owners hand it resolved text.
/// </summary>
public partial class SideQuestBannerUi : CanvasLayer, IAccessibilitySettingsTarget
{
    private static SideQuestBannerUi? _activeInstance;
    private Control _screen = null!;
    private PanelContainer _panel = null!;
    private Label _kicker = null!;
    private Label _title = null!;
    private Label _goal = null!;
    private Label _counter = null!;
    private FirstPersonController? _player;
    private Tween? _tween;
    private AudioStreamPlayer? _foley;
    private double _playerLookupRemaining;
    private bool _reducedMotion, _modalPaused;

    public bool IsVisibleNow => _screen is { } screen && screen.Visible;
    internal static bool HasVisibleToast => _activeInstance is { } banner
        && GodotObject.IsInstanceValid(banner) && banner.IsInsideTree() && banner.IsVisibleNow;

    public override void _Process(double delta)
    {
        if (_tween is null || !_tween.IsValid()) return;
        // Read the conversation first; retain the whole toast for the return
        // to play instead of obscuring the speaker or expiring behind a modal.
        if (_player is null || !GodotObject.IsInstanceValid(_player) || !_player.IsInsideTree() || _player.IsQueuedForDeletion())
        {
            _playerLookupRemaining -= delta;
            if (_playerLookupRemaining <= 0)
            {
                _playerLookupRemaining = .5;
                _player = FindPlayer();
            }
        }
        var modal = _player is { } player && GodotObject.IsInstanceValid(player)
            && player.IsInsideTree() && !player.IsQueuedForDeletion() && player.ModalOpen;
        if (modal == _modalPaused) return;
        _modalPaused = modal;
        _screen.Visible = !modal;
        if (modal) _tween.Pause();
        else _tween.Play();
    }

    public override void _Ready()
    {
        _activeInstance = this;
        AddToGroup("side_quest_banner");
        Layer = 15;
        _foley = UiFoley.Attach(this);
        _player = FindPlayer();
        _screen = new Control
        {
            Name = "Screen",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        AddChild(_screen);
        // The panel below is anchored to the centre of its parent, so the
        // parent has to be the whole viewport — otherwise the toast is placed
        // against a zero-sized rect in the corner and half of it is cut off.
        _screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _screen.Theme = UrmanUiTheme.For(false);
        _panel = new PanelContainer
        {
            Name = "Panel",
            ThemeTypeVariation = UrmanUiTheme.SubtitlePanel
        };
        _screen.AddChild(_panel);
        // Give wrapped labels a real width before they calculate their minimum height.
        _panel.Size = new Vector2(520, 136);
        var layout = new VBoxContainer { Name = "Layout" };
        layout.AddThemeConstantOverride("separation", 4);
        _panel.AddChild(layout);
        _kicker = MakeLabel("ЗАОДНО", 15, UrmanUiTheme.Hint);
        _title = MakeLabel(string.Empty, 26, UrmanUiTheme.Heading);
        _goal = MakeLabel(string.Empty, 18, "Label");
        _counter = MakeLabel(string.Empty, 16, UrmanUiTheme.Tag);
        layout.AddChild(_kicker);
        layout.AddChild(_title);
        layout.AddChild(_goal);
        layout.AddChild(_counter);
        _panel.AnchorLeft = _panel.AnchorRight = .5f;
        _panel.AnchorTop = _panel.AnchorBottom = 0f;
        _panel.OffsetLeft = -260;
        _panel.OffsetRight = 260;
        _panel.OffsetTop = 54;
        _panel.OffsetBottom = 190;
        if (_player is { } player)
        {
            ApplyAccessibilitySettings(player.Accessibility);
        }
        AddToGroup(AccessibilityPresentation.TargetGroup);
        GetViewport().SizeChanged += FitPanel;
    }

    private static Label MakeLabel(string text, int fontSize, string variation)
    {
        var label = new Label
        {
            Text = text,
            ThemeTypeVariation = variation,
            HorizontalAlignment = HorizontalAlignment.Left,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        return label;
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        var scale = Mathf.Clamp((float)settings.TextScale, .8f, 1.6f);
        _reducedMotion = settings.ReducedMotion;
        _screen.Theme = UrmanUiTheme.For(settings);
        _kicker.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(15 * scale));
        _title.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(26 * scale));
        _goal.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(18 * scale));
        _counter.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(16 * scale));
        CallDeferred(nameof(FitPanel));
    }

    private void FitPanel()
    {
        var width = Mathf.Min(520, Mathf.Max(1, _screen.Size.X - 32));
        var textWidth = Mathf.Max(1, width - UrmanUiTheme.Space.L * 2);
        SetMaximumWidth(_kicker, textWidth);
        SetMaximumWidth(_title, textWidth);
        SetMaximumWidth(_goal, textWidth);
        SetMaximumWidth(_counter, textWidth);
        _panel.OffsetLeft = -width / 2;
        _panel.OffsetRight = width / 2;
        // Containers grow for wrapped text but do not shrink back by themselves.
        _panel.Size = new Vector2(width, 0);
    }

    private static void SetMaximumWidth(Control control, float width) =>
        control.CustomMaximumSize = new Vector2(width, -1);

    /// <summary>Shows the toast. Pure presentation; the owner already committed any state.</summary>
    public void Present(string title, string goal, string counter)
    {
        if (!IsInsideTree()) return;
        _title.Text = title;
        _goal.Text = goal;
        _counter.Text = counter;
        _tween?.Kill();
        if (_player is null || !GodotObject.IsInstanceValid(_player) || !_player.IsInsideTree() || _player.IsQueuedForDeletion())
            _player = FindPlayer();
        _modalPaused = _player is { } player && GodotObject.IsInstanceValid(player)
            && player.IsInsideTree() && !player.IsQueuedForDeletion() && player.ModalOpen;
        _screen.Visible = !_modalPaused;
        CallDeferred(nameof(FitPanel));
        _panel.Modulate = _reducedMotion ? Colors.White : new Color(1, 1, 1, 0);
        _panel.Position = new Vector2(_panel.Position.X, _reducedMotion ? 54 : 40);
        _tween = CreateTween();
        var currentTween = _tween;
        currentTween.Finished += () =>
        {
            if (_tween == currentTween) _tween = null;
        };
        if (!_reducedMotion)
        {
            _tween.SetTrans(Tween.TransitionType.Cubic);
            _tween.SetEase(Tween.EaseType.Out);
            _tween.TweenProperty(_panel, "modulate:a", 1f, .35f);
            _tween.Parallel().TweenProperty(_panel, "position:y", 54f, .35f);
        }
        _tween.TweenInterval(4.2f);
        if (!_reducedMotion) _tween.TweenProperty(_panel, "modulate:a", 0f, .6f);
        _tween.TweenCallback(Callable.From(() => _screen.Visible = false));
        if (_modalPaused) _tween.Pause();
        UiFoley.Play(_foley, "paper_open");
    }

    public override void _ExitTree()
    {
        if (ReferenceEquals(_activeInstance, this)) _activeInstance = null;
        GetViewport().SizeChanged -= FitPanel;
        _tween?.Kill();
        _tween = null;
    }

    public void Dismiss()
    {
        _tween?.Kill();
        _tween = null;
        _modalPaused = false;
        _screen.Hide();
    }

    private FirstPersonController? FindPlayer() =>
        GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
}
