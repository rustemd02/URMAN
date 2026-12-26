using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

/// <summary>
/// UIUX-005 pause shell. Owns the pause action routing (open/resume, settings
/// stacking, safe resume) and the in-pause save/load/restart/menu/quit
/// actions. Restart and quit require a two-step confirmation; the shell holds
/// no narrative state — everything runs through the RuntimeBridge lifecycle.
/// </summary>
public partial class PauseMenuUi : CanvasLayer, IAccessibilitySettingsTarget
{
    public const string ContinueSlot = MainMenuUi.ContinueSlot;

    private Label? _status;
    private Label? _title;
    private ColorRect? _screen;
    private PanelContainer? _panel;
    private Button? _resumeButton;
    private Button? _saveButton;
    private Button? _loadButton;
    private Button? _settingsButton;
    private Button? _restartButton;
    private Button? _mainMenuButton;
    private Button? _quitButton;
    private Button? _armedButton;
    private bool _open;
    private bool _backgroundInputReplay;
    private bool _reducedMotion;
    private bool _shutdownRequested;
    private long _opening;
    private TaskCompletionSource<bool>? _asyncActionsDrained;

    /// <summary>The demo root decides when the pause shell may open.</summary>
    public Func<bool>? CanOpenPause { get; set; }

    /// <summary>Raised when the player confirms returning to the main menu.</summary>
    public event Action? ShowMainMenuRequested;

    /// <summary>Raised after the player confirms the two-step quit action.</summary>
    public event Action? QuitRequested;

    /// <summary>Publishes this shell's actual pause state in the same call that changes it.</summary>
    public event Action<bool>? PauseChanged;

    public bool IsOpen => _open;
    internal string LastTransitionReason { get; private set; } = "none";
    internal ulong LastTransitionFrame { get; private set; }

    public Button? ResumeButton => _resumeButton;
    public Button? SaveButton => _saveButton;
    public Button? LoadButton => _loadButton;
    public Button? SettingsButton => _settingsButton;
    public Button? RestartButton => _restartButton;
    public Button? MainMenuButton => _mainMenuButton;

    internal void BeginShutdown() => _shutdownRequested = true;

    internal Task WaitForActiveActionsAsync() => _asyncActionsDrained?.Task ?? Task.CompletedTask;

    public override void _Ready()
    {
        AddToGroup("pause_menu");
        AddToGroup(AccessibilityPresentation.TargetGroup);
        Layer = 90;
        Name = "Act1PauseMenu";
        Visible = false;
        // Windowed input replay can lose desktop focus to the test host. This
        // opt-out requires both an explicit diagnostic argument and a test
        // scene; the normal game always retains automatic focus-loss pause.
        var arguments = OS.GetCmdlineArgs();
        _backgroundInputReplay = arguments.Contains("--urman-smoke-background-input", StringComparer.Ordinal)
            && arguments.Any(argument => argument.StartsWith("res://tests/", StringComparison.Ordinal)
                && argument.EndsWith(".tscn", StringComparison.Ordinal));
        if (_backgroundInputReplay) GD.Print("act1-smoke: background input replay; focus-loss pause isolated from this test scene");
        BuildLayout();
        ApplyAccessibilitySettings(
            (GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)?.Accessibility
            ?? AccessibilitySettingsSnapshot.Default);
    }

    public override void _Notification(int what)
    {
        if (!_shutdownRequested && what == NotificationWMWindowFocusOut
            && !W01Controller.PrologueCaptureUnattended // development capture runs unattended, in the background
            && !_backgroundInputReplay
            && !_open
            && CanOpenPause?.Invoke() == true
            && PlayerCanOpenPause())
        {
            OpenFrom("window-focus-out");
        }
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        // ACT1-UI.2: colour, type and plates come from the shared theme; the
        // accessibility pass swaps it for high contrast and scales the text.
        _reducedMotion = settings.ReducedMotion;
        if (_screen is not null)
        {
            AccessibilityPresentation.ApplyToControl(_screen, settings);
            _screen.Color = UrmanUiTheme.Colours(settings).Shade with { A = settings.HighContrast ? .92f : .78f };
        }

        if (_panel is not null)
        {
            _panel.SetMeta("accessibilityTextScale", settings.TextScale);
            _panel.SetMeta("accessibilityHighContrast", settings.HighContrast);
            _panel.SetMeta("accessibilityReducedMotion", settings.ReducedMotion);
            // «Проявка»: menu words over the dimmed world; high contrast keeps the plate.
            _panel.AddThemeStyleboxOverride("panel", settings.HighContrast
                ? UrmanUiTheme.For(true).GetStylebox("panel", UrmanUiTheme.Plate)
                : new StyleBoxEmpty { ContentMarginLeft = 96, ContentMarginTop = 24, ContentMarginBottom = 24 });
        }
        if (_page is not null) _page.Visible = !settings.HighContrast;
    }

    private PanelContainer? _page;
    private Label? _pageGoal;

    // A page from Aidar's notebook beside the menu: what he is doing now, in his hand.
    private void RefreshNotebookPage()
    {
        if (_pageGoal is null) return;
        // The journal rows are only refreshed when opened. A phone call or
        // a visit to the receiver can change the task while it is closed.
        if (GetTree().GetFirstNodeInGroup("runtime_bridge") is RuntimeBridge { IsPhotoWorldsCampaign: true } bridge
            && JournalUi.CurrentPlayerMission(bridge) is { } mission)
        {
            _pageGoal.Text = mission.Action;
            return;
        }
        var goal = (GetTree().GetFirstNodeInGroup("journal_ui") as JournalUi)?.CurrentObjectiveText;
        var first = string.IsNullOrWhiteSpace(goal) ? null : goal.Split('\n', StringSplitOptions.RemoveEmptyEntries)[0].Trim();
        _pageGoal.Text = first ?? "Пока ничего не записано.";
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (_shutdownRequested || !inputEvent.IsActionPressed("pause"))
        {
            return;
        }

        if (!_open && FindPlayer() is { ModalOpen: false, IsClimbingLadder: true } climbingPlayer)
        {
            climbingPlayer.RequestLadderReturn();
            GetViewport().SetInputAsHandled();
            return;
        }

        var settings = GetTree().GetFirstNodeInGroup("settings_ui") as SettingsUi;
        if (settings is { IsOpen: true })
        {
            // The settings panel is stacked on top of the pause shell: the
            // pause key closes the panel and returns to the shell. Close()
            // releases the player for gameplay, so the shell re-asserts the
            // modal gate while it stays open.
            settings.Close();
            FindPlayer()?.SetModalOpen(true);
            Input.MouseMode = Input.MouseModeEnum.Visible;
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_open)
        {
            Resume();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (CanOpenPause?.Invoke() == true
            && PlayerCanOpenPause())
        {
            OpenFrom("pause-action");
            GetViewport().SetInputAsHandled();
        }
    }

    public void Open()
        => OpenFrom("explicit-call");

    private bool PlayerCanOpenPause()
    {
        var player = FindPlayer();
        if (player is null || player.UiModalOpen) return false;
        if (!player.SessionTransitionActive) return true;
        // The live arrival deliberately holds body/world input while its
        // passenger camera is usable. Other transition owners keep their gate.
        return GetTree().GetFirstNodeInGroup("act1_demo_root") is Act1DemoRoot root
            && root.CanPauseStagedPhotoNivaArrival(player);
    }

    private void OpenFrom(string reason)
    {
        _opening++;
        _open = true;
        LastTransitionReason = reason;
        LastTransitionFrame = Engine.GetProcessFrames();
        Visible = true;
        DisarmAll();
        (GetTree().GetFirstNodeInGroup("audio_cue_ui") as AudioCueUi)?.SetPaused(true);
        UiFoley.SetWorldPaused(GetTree(), true);
        PauseChanged?.Invoke(true);
        FindPlayer()?.SetModalOpen(true);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        RefreshShortcutHints();
        if (_panel is not null) UrmanUiTheme.PlayOpen(_panel, _reducedMotion);
        RefreshNotebookPage();
        _resumeButton?.GrabFocus();
        GD.Print($"pause-menu: opened reason={reason} frame={LastTransitionFrame} focused={DisplayServer.WindowIsFocused()} mouseMode={Input.MouseMode}");
    }

    internal event Action<VillageSeason.Setting?>? VillageLookRequested;

    public void Resume()
    {
        if (_shutdownRequested) return;
        _open = false;
        LastTransitionReason = "resume";
        LastTransitionFrame = Engine.GetProcessFrames();
        Visible = false;
        DisarmAll();
        (GetTree().GetFirstNodeInGroup("audio_cue_ui") as AudioCueUi)?.SetPaused(false);
        UiFoley.SetWorldPaused(GetTree(), false);
        PauseChanged?.Invoke(false);
        FindPlayer()?.SetModalOpen(false);
        Input.MouseMode = Input.MouseModeEnum.Captured;
        GD.Print($"pause-menu: resumed frame={LastTransitionFrame} focused={DisplayServer.WindowIsFocused()} mouseMode={Input.MouseMode}");
    }

    private void BuildLayout()
    {
        var screen = new ColorRect
        {
            Name = "PauseScreen",
            Color = UrmanUiTheme.Normal.Shade with { A = .78f },
            AnchorRight = 1f,
            AnchorBottom = 1f
        };
        AddChild(screen);
        _screen = screen;

        var center = new HBoxContainer
        {
            Name = "Center",
            AnchorRight = 1f,
            AnchorBottom = 1f,
            GrowHorizontal = Control.GrowDirection.Both,
            GrowVertical = Control.GrowDirection.Both,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        center.AddThemeConstantOverride("separation", 64);
        screen.AddChild(center);

        _panel = new PanelContainer
        {
            Name = "PausePanel",
            ThemeTypeVariation = UrmanUiTheme.Plate,
            CustomMinimumSize = new Vector2(520, 0),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        center.AddChild(_panel);

        _page = new PanelContainer
        {
            Name = "NotebookPage",
            CustomMinimumSize = new Vector2(420, 380),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            RotationDegrees = 1.2f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var paper = UrmanUiTheme.PaperBox(44, 36);
        paper.ContentMarginLeft = 56;
        paper.ShadowSize = 26;
        paper.ShadowColor = new Color(0, 0, 0, .55f);
        _page.AddThemeStyleboxOverride("panel", paper);
        center.AddChild(_page);
        center.AddChild(new Control { CustomMinimumSize = new Vector2(48, 0) });
        var pageStack = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        pageStack.AddThemeConstantOverride("separation", 10);
        _page.AddChild(pageStack);
        var now = new Label { Text = "Сейчас", MouseFilter = Control.MouseFilterEnum.Ignore };
        now.AddThemeColorOverride("font_color", new Color("86786a"));
        now.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        pageStack.AddChild(now);
        _pageGoal = new Label
        {
            Name = "NotebookGoal",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(320, 0),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _pageGoal.AddThemeFontOverride("font", UrmanUiTheme.HandBoldFont);
        _pageGoal.AddThemeFontSizeOverride("font_size", 34);
        _pageGoal.AddThemeColorOverride("font_color", UrmanUiTheme.PaperInk);
        _pageGoal.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        pageStack.AddChild(_pageGoal);

        var margin = new MarginContainer { Name = "Margin" };
        _panel.AddChild(margin);

        var layout = new VBoxContainer
        {
            Name = "Layout",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        layout.AddThemeConstantOverride("separation", UrmanUiTheme.Space.S + UrmanUiTheme.Space.Xs);
        margin.AddChild(layout);

        _title = new Label
        {
            Name = "Title",
            Text = "Пауза",
            ThemeTypeVariation = UrmanUiTheme.Heading,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        layout.AddChild(_title);

        layout.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12) });

        _resumeButton = ShellButton("ResumeButton", "Продолжить");
        _resumeButton.Pressed += Resume;
        layout.AddChild(_resumeButton);

        var look = new HBoxContainer { Name = "VillageLook" };
        layout.AddChild(look);
        var light = ShellButton("ToggleDay", "F5 · День / ночь");
        light.CustomMinimumSize = new Vector2(0, 48);
        light.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        light.Pressed += () => SelectLook(null);
        look.AddChild(light);
        var season = new OptionButton { Name = "Season", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach (var label in new[] { "Зима", "Лето · Тишина", "Лето · Чаепитие", "Осенняя ярмарка" })
            season.AddItem(label);
        season.Selected = (int)VillageSeason.Scene;
        season.ItemSelected += index => SelectLook((VillageSeason.Setting)index);
        look.AddChild(season);
        PauseChanged += open =>
        {
            if (!open) return;
            // A photograph has its own season even when its logical zone is village_day.
            look.Visible = GetTree().GetFirstNodeInGroup("zone_manager") is Main { CanChangeVillageLook: true };
            if (look.Visible) season.Selected = (int)VillageSeason.Scene;
        };
        void SelectLook(VillageSeason.Setting? choice)
        {
            if (_shutdownRequested || !IsOpen || _asyncActionsDrained is not null) return;
            Resume();
            VillageLookRequested?.Invoke(choice);
        }

        _saveButton = ShellButton("SaveButton", "Сохранить");
        _saveButton.Pressed += () => _ = SaveAsync();
        layout.AddChild(_saveButton);

        _loadButton = ShellButton("LoadButton", "Загрузить последнее сохранение");
        _loadButton.Pressed += () => _ = LoadAsync();
        layout.AddChild(_loadButton);

        _settingsButton = ShellButton("SettingsButton", "Настройки");
        _settingsButton.Pressed += OpenSettings;
        layout.AddChild(_settingsButton);

        _restartButton = ShellButton("RestartButton", "Заново");
        _restartButton.Pressed += () => RunConfirmed(_restartButton, "Заново", () => _ = RestartAsync());
        layout.AddChild(_restartButton);

        _mainMenuButton = ShellButton("MainMenuButton", "В главное меню");
        _mainMenuButton.Pressed += () => RunConfirmed(_mainMenuButton, "В главное меню", ShowMainMenu);
        layout.AddChild(_mainMenuButton);

        _quitButton = ShellButton("QuitButton", "Выход");
        _quitButton.Pressed += () => RunConfirmed(_quitButton, "Выход", () => QuitRequested?.Invoke());
        layout.AddChild(_quitButton);

        _status = new Label
        {
            Name = "Status",
            ThemeTypeVariation = UrmanUiTheme.Hint,
            HorizontalAlignment = HorizontalAlignment.Left,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(360, 28),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _status.AddThemeFontSizeOverride("font_size", UrmanUiTheme.Size.WorldPrompt);
        layout.AddChild(_status);

        _resumeButton.GrabFocus();
    }

    private AudioStreamPlayer? _menuFoley;

    private Button ShellButton(string name, string text)
    {
        var button = new Button
        {
            Name = name,
            Text = text,
            ThemeTypeVariation = UrmanUiTheme.MenuButton,
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(360, 56),
            FocusMode = Control.FocusModeEnum.All,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        button.Pressed += () => UiFoley.Play(_menuFoley ??= UiFoley.Attach(this), "button");
        button.FocusExited += () =>
        {
            if (ReferenceEquals(_armedButton, button)) DisarmAll();
        };
        return button;
    }

    private async Task SaveAsync()
    {
        if (!TryBeginAsyncAction("Сохраняю игру…")) return;
        var opening = _opening;
        try
        {
            var bridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
            if (bridge is null)
            {
                SetStatus("Сохранение недоступно.");
                return;
            }

            var saved = await bridge.SaveSlotAsync(ContinueSlot);
            if (_open && _opening == opening && !_shutdownRequested)
                SetStatus(saved ? "Сохранено." : FindPlayer()?.SaveBlockReason ?? "Не удалось сохранить.");
        }
        finally
        {
            EndAsyncAction();
        }
    }

    private async Task LoadAsync()
    {
        if (!TryBeginAsyncAction("Ищу последнее сохранение…")) return;
        var opening = _opening;
        try
        {
            var bridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
            if (bridge is null)
            {
                SetStatus("Загрузка недоступна.");
                return;
            }

            var session = bridge.SessionIdentity;
            var candidate = await bridge.FindSessionContinueAsync();
            if (!_open || _opening != opening || _shutdownRequested || !ReferenceEquals(session, bridge.SessionIdentity)
                || GetTree().GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true })
                return;
            if (candidate is null)
            {
                SetStatus("Нет подходящего сохранения.");
                return;
            }

            SetStatus("Загружаю игру…");
            if (await bridge.LoadSlotAsync(candidate.Value.Slot))
            {
                Resume();
            }
            else
            {
                SetStatus("Не удалось загрузить.");
            }
        }
        finally
        {
            EndAsyncAction();
        }
    }

    private void OpenSettings()
    {
        if (_shutdownRequested || _asyncActionsDrained is not null) return;
        DisarmAll();
        if (GetTree().GetFirstNodeInGroup("settings_ui") as SettingsUi is { } settings
            && FindPlayer() is { } player)
        {
            settings.Open(player);
        }
    }

    private async Task RestartAsync()
    {
        if (!TryBeginAsyncAction("Начинаю заново…")) return;
        try
        {
            var bridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
            if (bridge is null)
            {
                SetStatus("Перезапуск недоступен.");
                return;
            }

            if (await bridge.StartNewGameAsync())
            {
                Resume();
            }
            else
            {
                SetStatus("Перезапуск недоступен.");
            }
        }
        finally
        {
            EndAsyncAction();
        }
    }

    private void ShowMainMenu()
    {
        if (_shutdownRequested) return;
        (GetTree().GetFirstNodeInGroup("audio_cue_ui") as AudioCueUi)?.ResetPresentation();
        UiFoley.StopWorld(GetTree());
        Resume();
        ShowMainMenuRequested?.Invoke();
    }

    private void RunConfirmed(Button button, string baseText, Action action)
    {
        if (_shutdownRequested) return;
        if (_asyncActionsDrained is not null && !ReferenceEquals(button, _quitButton)) return;
        if (ReferenceEquals(_armedButton, button))
        {
            DisarmAll();
            button.Text = baseText;
            action();
            return;
        }

        DisarmAll();
        _armedButton = button;
        button.Text = $"{baseText} — точно?";
    }

    private bool TryBeginAsyncAction(string status)
    {
        // Reserve before looking up the slot. Two accept events can otherwise
        // both finish the lookup and race to replace the same runtime.
        if (_shutdownRequested || !_open || _asyncActionsDrained is not null) return false;
        _asyncActionsDrained = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        DisarmAll();
        SetStatus(status);
        return true;
    }

    private void EndAsyncAction()
    {
        _asyncActionsDrained?.TrySetResult(true);
        _asyncActionsDrained = null;
    }

    private void DisarmAll()
    {
        _armedButton = null;
        if (_restartButton is not null)
        {
            _restartButton.Text = "Заново";
        }

        if (_mainMenuButton is not null)
        {
            _mainMenuButton.Text = "В главное меню";
        }

        if (_quitButton is not null)
        {
            _quitButton.Text = "Выход";
        }
    }

    internal void RefreshShortcutHints()
    {
        if (!_open) return;
        // The pause load button chooses the newest valid save. Quick load
        // always restores the manual slot, including an older one.
        var gamepad = FindPlayer()?.CurrentInputDevice == "gamepad";
        var save = InputBindingService.ActionHint("quick_save", gamepad);
        var load = InputBindingService.ActionHint("quick_load", gamepad);
        SetStatus(save is "[Gamepad]" or "[Key]" or "[—]" || load is "[Gamepad]" or "[Key]" or "[—]"
            || FindPlayer() is not { SessionTransitionActive: false, InIntro: false }
            ? string.Empty : $"Вне паузы    {save} быстро сохранить    {load} загрузить этот слот");
        if (_panel?.GetNodeOrNull<Button>("Margin/Layout/VillageLook/ToggleDay") is { } light)
            light.Text = !gamepad && InputBindingService.FindKeyboardConflicts(Key.F5, "").Count == 0
                ? "F5 · День / ночь" : "День / ночь";
        if (_panel?.GetNodeOrNull<OptionButton>("Margin/Layout/VillageLook/Season") is { } season)
            season.TooltipText = !gamepad && InputBindingService.FindKeyboardConflicts(Key.F6, "").Count == 0
                ? "F6 — следующий сезон" : string.Empty;
    }

    private void SetStatus(string text)
    {
        if (_status is not null)
        {
            _status.Text = text;
        }
    }

    private FirstPersonController? FindPlayer() =>
        GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
}
