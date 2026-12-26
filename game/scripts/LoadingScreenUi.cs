using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

public partial class LoadingScreenUi : CanvasLayer, IAccessibilitySettingsTarget
{
    private Control _screen = null!;
    private PanelContainer _panel = null!;
    private Label _title = null!;
    private Label _detail = null!;
    private Control _progress = null!;
    private Button? _cancelButton;
    private Action? _cancel;
    private float? _resourceFraction;
    private const int StageCount = (int)Act1ConnectedWorld.VillageStage.Season + 1;
    private int _stage;
    private bool _hidden;
    private bool _cancelPointerPressed;
    private AccessibilitySettingsSnapshot _accessibility = AccessibilitySettingsSnapshot.Default;

    public static LoadingScreenUi Show(Node owner, string title, string detail = "", Action? cancel = null, bool showPhotos = true)
    {
        var loading = new LoadingScreenUi
        {
            Name = "LoadingScreenUi",
            Layer = 130,
            ProcessMode = ProcessModeEnum.Always
        };
        loading._showPhotos = showPhotos;
        loading._titleText = title;
        loading._detailText = detail;
        loading._cancel = cancel;
        owner.AddChild(loading);
        return loading;
    }

    private string _titleText = "Подождите";
    private string _detailText = "";
    private bool _showPhotos = true;

    public override void _Ready()
    {
        AddToGroup(AccessibilityPresentation.TargetGroup);
        BuildScreen();
        if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
            ApplyAccessibilitySettings(player.Accessibility);
        if (_cancelButton is not null) Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (_hidden || _screen is not { Visible: true }) return;
        if (_cancel is not null && _cancelButton is { Disabled: false } button)
        {
            // A repeated Enter/A from opening the photograph must not cancel it.
            // Escape/B works immediately, Accept only after navigating to Cancel.
            if (inputEvent.IsActionPressed("ui_cancel")
                || (button.HasFocus() && inputEvent.IsActionPressed("ui_accept")))
            {
                // Handle these before GUI dispatch so the same key cannot also
                // trigger the journal, pause menu or an underlying game action.
                if (!inputEvent.IsEcho()) CancelOnce();
            }
            else if (inputEvent.IsActionPressed("ui_focus_next") || inputEvent.IsActionPressed("ui_focus_prev")
                || inputEvent.IsActionPressed("ui_up") || inputEvent.IsActionPressed("ui_down")
                || inputEvent.IsActionPressed("ui_left") || inputEvent.IsActionPressed("ui_right"))
            {
                button.GrabFocus();
            }
            else if (inputEvent is InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse)
            {
                var onButton = button.GetGlobalRect().HasPoint(mouse.Position);
                var ownsRelease = !mouse.Pressed && _cancelPointerPressed;
                _cancelPointerPressed = mouse.Pressed && onButton;
                if (onButton || ownsRelease) return; // Only this control may receive a GUI click.
            }
            else if (inputEvent is InputEventMouseMotion motion && button.GetGlobalRect().HasPoint(motion.Position))
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (!_hidden && _screen is { Visible: true }) GetViewport().SetInputAsHandled();
    }

    internal void ShowVillageStage(Act1ConnectedWorld.VillageStage stage)
    {
        if (_hidden || IsQueuedForDeletion() || !IsInstanceValid(_detail)) return;
        // These are construction passes, not the player's destination.
        _stage = (int)stage + 1;
        _resourceFraction = null;
        _detail.Text = $"Подготовка деревни · этап {_stage} из {StageCount}";
        _detail.Show();
        _progress.QueueRedraw();
    }

    public void SetResourceProgress(float fraction)
    {
        if (_hidden || IsQueuedForDeletion() || _cancelButton is { Disabled: true } || !float.IsFinite(fraction)) return;
        _stage = 0;
        _resourceFraction = Mathf.Clamp(fraction, 0f, 1f);
        RefreshResourceProgress();
    }

    private void RefreshResourceProgress()
    {
        if (!IsInstanceValid(_detail) || _resourceFraction is not { } fraction) return;
        var prefix = string.IsNullOrWhiteSpace(_detailText) ? "" : _detailText + " · ";
        _detail.Text = $"{prefix}{Mathf.FloorToInt(fraction * 100f)} %";
        _detail.Show();
        _progress.QueueRedraw();
    }

    private void CancelOnce()
    {
        if (_hidden || IsQueuedForDeletion() || _cancel is not { } cancel) return;
        _cancel = null;
        _cancelPointerPressed = false;
        if (_cancelButton is { } button) button.Disabled = true;
        _stage = 0;
        _resourceFraction = null;
        _detail.Text = "Отменяем переход…";
        _detail.Show();
        _progress.QueueRedraw();
        cancel();
    }

    public override void _ExitTree()
    {
        _hidden = true;
        _cancel = null;
        _cancelPointerPressed = false;
    }

    public new void Hide()
    {
        if (_hidden) return;
        _hidden = true;
        _cancel = null;
        _cancelPointerPressed = false;
        SetProcessInput(false);
        SetProcessUnhandledInput(false);
        if (GodotObject.IsInstanceValid(_screen)) _screen.Hide();
        QueueFree();
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        _accessibility = settings;
        if (_panel is null) return;

        AccessibilityPresentation.ApplyToControl(_panel, settings);
        var palette = UrmanUiTheme.Colours(settings);
        // «Проявка»: no card. High contrast keeps a solid reading plate.
        _panel.AddThemeStyleboxOverride("panel", settings.HighContrast
            ? UrmanUiTheme.For(true).GetStylebox("panel", "PanelContainer")
            : new StyleBoxEmpty());
        _title.ThemeTypeVariation = UrmanUiTheme.Heading;
        _title.AddThemeColorOverride("font_color", palette.Text);
        _detail.AddThemeColorOverride("font_color", palette.Text);
        _progress.QueueRedraw();
    }

    private double _elapsed;
    private float _pulse;

    public override void _Process(double delta)
    {
        if (_hidden || _accessibility.ReducedMotion || !IsInstanceValid(_progress)) return;
        _elapsed += delta;
        if (_elapsed < .08) return;
        _pulse = (_pulse + (float)_elapsed * 2.6f) % Mathf.Tau;
        _elapsed = 0;
        _progress.QueueRedraw();
    }

    private void DrawProgress()
    {
        var c = UrmanUiTheme.Colours(_accessibility);
        var centre = _progress.Size * .5f;
        var width = Mathf.Min(420f, _progress.Size.X);
        var left = centre.X - width * .5f;
        var track = c.Text with { A = _accessibility.HighContrast ? .46f : .23f };
        Color Active(float phase) => c.Focus with
        {
            A = _accessibility.ReducedMotion ? 1f : .8f + .2f * Mathf.Cos(_pulse - phase)
        };
        // Only a loader-reported fraction fills a continuous bar. Village
        // stages have unequal costs and report their start, not completion.
        if (_stage > 0)
        {
            var gap = Mathf.Min(8f, width / (2 * StageCount));
            var span = (width + gap) / StageCount;
            for (var i = 1; i <= StageCount; i++)
            {
                var height = i == _stage ? 8f : 4f;
                var colour = i == _stage ? Active(0) : i < _stage ? c.Text : track;
                _progress.DrawRect(new Rect2(left + (i - 1) * span, centre.Y - height * .5f, span - gap, height), colour);
            }
        }
        else if (_resourceFraction is { } fraction)
        {
            _progress.DrawRect(new Rect2(left, centre.Y - 2, width, 4), track);
            _progress.DrawRect(new Rect2(left, centre.Y - 2, width * fraction, 4), c.Text);
            _progress.DrawCircle(new Vector2(left + width * fraction, centre.Y), 5, Active(0), true, -1, true);
        }
        else
        {
            for (var i = -1; i <= 1; i++)
                _progress.DrawCircle(centre + Vector2.Right * (i * 18), 4, Active(i * 2f), true, -1, true);
        }
    }

    private void BuildScreen()
    {
        _screen = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
        _screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_screen);

        var shade = new ColorRect { Color = new Color(.024f, .025f, .03f), MouseFilter = Control.MouseFilterEnum.Ignore };
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _screen.AddChild(shade);

        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 48);
        margin.AddThemeConstantOverride("margin_right", 48);
        margin.AddThemeConstantOverride("margin_top", 32);
        margin.AddThemeConstantOverride("margin_bottom", 72);
        _screen.AddChild(margin);
        var stack = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.End, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        stack.AddThemeConstantOverride("separation", UrmanUiTheme.Space.M);
        margin.AddChild(stack);

        if (_showPhotos)
        {
            // Hold one fully developed print for this transition. The wall
            // chooses afresh on the next visit. Text always has its own space.
            stack.AddChild(new PolaroidWall
            {
                Name = "LoadingPolaroids",
                Slots = new[] { new Vector3(.5f, .5f, -1f) },
                PrintWidth = 720f,
                ResponsiveLayout = true,
                MaxVisible = 1,
                Interval = double.PositiveInfinity,
                ReducedMotion = true,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore
            });
        }

        _panel = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkEnd,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        stack.AddChild(_panel);
        var content = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        content.AddThemeConstantOverride("separation", UrmanUiTheme.Space.S);
        _panel.AddChild(content);

        _title = new Label
        {
            Text = string.IsNullOrWhiteSpace(_titleText) ? "Загрузка" : _titleText,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ThemeTypeVariation = UrmanUiTheme.Heading
        };
        _title.AddThemeFontSizeOverride("font_size", 36);
        content.AddChild(_title);

        _detail = new Label
        {
            Name = "ResourceProgress",
            Text = _detailText,
            Visible = !string.IsNullOrWhiteSpace(_detailText),
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _detail.AddThemeFontSizeOverride("font_size", UrmanUiTheme.Size.WorldPrompt);
        content.AddChild(_detail);
        _progress = new Control
        {
            Name = "ProgressTrack", MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(0, 24)
        };
        _progress.Draw += DrawProgress;
        content.AddChild(_progress);
        RefreshResourceProgress();
        if (_cancel is not null)
        {
            var gamepad = (GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)?.CurrentInputDevice == "gamepad";
            var cancel = MainMenuUi.CancelHint(gamepad);
            _cancelButton = new Button
            {
                Name = "CancelTransition",
                Text = $"Отменить переход  {cancel}",
                FocusMode = Control.FocusModeEnum.All,
                MouseFilter = Control.MouseFilterEnum.Stop,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter
            };
            _cancelButton.Pressed += CancelOnce;
            content.AddChild(_cancelButton);
        }
        ApplyAccessibilitySettings(_accessibility);
    }

}
