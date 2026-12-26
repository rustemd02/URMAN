using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

/// <summary>
/// A spoken remark subtitle above the interaction prompt: a passer-by's
/// greeting in Tatar with its Russian gloss. Presentation only; it never
/// opens a dialogue, changes knowledge or blocks input.
/// </summary>
public partial class FirstPersonController
{
    private const double RemarkSeconds = 5.2;
    private const double RemarkFadeInSeconds = .25;
    private const double RemarkFadeOutSeconds = .6;
    private Label? _remarkLabel;
    private Tween? _remarkTween;
    private int _pausedRemarkRevision;
    private bool _approachGreeting;

    /// <summary>The remark currently on screen, or empty.</summary>
    public string CurrentRemark => _remarkLabel is { Visible: true } label && label.Modulate.A > 0 ? label.Text : string.Empty;

    internal double RemarkDuration => RemarkSeconds + (_accessibility.ReducedMotion ? 0 : RemarkFadeInSeconds + RemarkFadeOutSeconds);

    public void ShowRemark(string speaker, string line, bool greeting = false)
    {
        if (ModalOpen || string.IsNullOrWhiteSpace(line)) return;
        _approachGreeting = greeting;
        var label = EnsureRemarkLabel();
        var text = string.IsNullOrEmpty(speaker) ? line : $"{speaker}: {line}";
        var continuing = label.Visible && label.Modulate.A > 0f && label.Text.Length > 0
            && (text == label.Text || text.StartsWith(label.Text + "\n", StringComparison.Ordinal));
        label.Text = text;
        label.Visible = true;
        _remarkTween?.Kill();
        if (_accessibility.ReducedMotion)
        {
            label.Modulate = Colors.White;
            _remarkTween = CreateTween();
            _remarkTween.TweenInterval(RemarkSeconds);
            _remarkTween.TweenCallback(Callable.From(() => label.Modulate = new Color(1, 1, 1, 0)));
            return;
        }
        if (!continuing) label.Modulate = new Color(1, 1, 1, 0);
        _remarkTween = CreateTween();
        _remarkTween.TweenProperty(label, "modulate:a", 1f, RemarkFadeInSeconds);
        _remarkTween.TweenInterval(RemarkSeconds);
        _remarkTween.TweenProperty(label, "modulate:a", 0f, RemarkFadeOutSeconds);
    }

    private void SetRemarkPaused(bool paused)
    {
        if (_remarkLabel is not { } label || !IsInstanceValid(label)
            || _remarkTween is not { } tween || !tween.IsValid()) return;
        if (paused)
        {
            // A conversation supersedes an ambient greeting. A book or a
            // pause menu should still give the player time to read the line.
            if (_approachGreeting && GetTree().GetFirstNodeInGroup("dialogue_ui") is DialogueUi { IsOpen: true })
            {
                tween.Kill();
                _remarkTween = null;
                label.Visible = false;
                return;
            }
            _pausedRemarkRevision = PresentationTransformRevision;
            tween.Pause();
            label.Visible = false;
        }
        else if (_pausedRemarkRevision == PresentationTransformRevision)
        {
            // Give the player the rest of the line after closing the book.
            label.Visible = true;
            tween.Play();
        }
        else
        {
            // A load or a move to a new scene left the speaker behind.
            tween.Kill();
            _remarkTween = null;
        }
    }

    private Label EnsureRemarkLabel()
    {
        if (_remarkLabel is not null && IsInstanceValid(_remarkLabel)) return _remarkLabel;
        _remarkLabel = new Label
        {
            Name = "Remark",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            AnchorLeft = .5f, AnchorRight = .5f, AnchorTop = 1f, AnchorBottom = 1f,
            OffsetLeft = -440, OffsetRight = 440, OffsetTop = -250, OffsetBottom = -140,
            GrowVertical = Control.GrowDirection.Begin,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Modulate = new Color(1, 1, 1, 0)
        };
        GetNode<CanvasLayer>("Hud").AddChild(_remarkLabel);
        ApplyRemarkAccessibility(_accessibility);
        return _remarkLabel;
    }

    private void ApplyRemarkAccessibility(AccessibilitySettingsSnapshot settings)
    {
        if (_remarkLabel is null || !IsInstanceValid(_remarkLabel)) return;
        UrmanUiTheme.ApplyWorldText(_remarkLabel, settings, UrmanUiTheme.Size.Subtitle);
        _remarkLabel.SetMeta("accessibilityTextScale", settings.TextScale);
    }
}
