using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

/// <summary>
/// UIUX-001 public main menu overlay. Pure presentation: it owns no runtime,
/// session or save state — choices are reported as events and the campaign root
/// executes them through RuntimeBridge lifecycle APIs. Gameplay input stays
/// gated (player modal) until a choice starts the session.
/// </summary>
public partial class MainMenuUi : CanvasLayer, IAccessibilitySettingsTarget
{
    private HFlowContainer? _seasonChoices;
    private OptionButton? _season;
    private OptionButton? _lighting;
    public const string ContinueSlot = "quick";

    /// <summary>SAVE-004: the runtime also maintains a rolling checkpoint
    /// slot; Continue selects the newest valid quick/checkpoint payload.</summary>
    public const string CheckpointSlot = "checkpoint";

    private Label? _title;
    private Label? _subtitle;
    private Label? _continueHint;
    private ColorRect? _screen;
    private PolaroidWall? _polaroids;
    private MarginContainer? _column;
    private PanelContainer? _panel;
    private Button? _newGameButton;
    private Button? _resumeButton;
    private Button? _continueButton;
    private Button? _settingsButton;
    private Button? _quitButton;
    private Button? _aboutButton;
    private Button? _debugButton;
    private VBoxContainer? _layout;
    private VBoxContainer? _about;
    private VBoxContainer? _debugZones;
    private ScrollContainer? _scroll;
    private AccessibilitySettingsSnapshot _accessibility = AccessibilitySettingsSnapshot.Default;
    private bool _continueAvailable;
    private bool _resumeAvailable;
    private bool _saveLookupPending;
    private bool _saveLookupCompleted;
    private bool _userInteractedWhileSaveLookupPending;
    private bool _sessionBusy;
    private bool _existingSavePresent;
    private bool _incompatiblePhotoWorldSavePresent;
    private bool _newGameArmed;
    private string? _continueDescription;
    private string? _activeBusyStatus;

    // Development aid, not part of the game: jumping straight into an authored
    // zone so the author can look at a place without walking the route. The entry
    // appears only when user://debug-zones.enabled exists, so a build without that
    // file shows the ordinary menu and the check is testable.
    private static readonly (string ZoneId, string SpawnPointId, string Label)[] DebugZones =
    [
        ("village_day", "arrival", "Кара-Урман · остановка"),
        ("village_day", "from_house", "Кара-Урман · от дома"),
        ("house_old_pc", "entry", "Дом Мансура и Гөлсинә"),
        ("village_day", "shop", "Миләш · магазин"),
        ("village_day", "school", "Школа"),
        ("village_day", "council", "Сельсовет / ДК"),
        ("village_day", "mosque", "Мечеть"),
        ("village_day", "police", "Участковый · Заречье"),
        ("village_day", "bathhouse", "Баня бабая"),
        ("fap_clinic", "waiting_room", "ФАП"),
        ("zirat_road", "village_side", "Зиратская дорога"),
        ("kara_urman_night", "village_path", "Кромка Кара-Урмана · ночь"),
        ("kara_urman_night", "forest-approach", "Кара-Урман · подход к лесу")
    ];

    public static bool DebugZonesEnabled =>
        global::Godot.FileAccess.FileExists("user://debug-zones.enabled");

    public event Action? NewGameRequested;
    public event Action? ContinueRequested;
    public event Action? ResumeRequested;
    public event Action? SettingsRequested;
    public event Action? QuitRequested;
    public event Action<string, string>? DebugZoneRequested;

    public Button? NewGameButton => _newGameButton;
    public Button? ContinueButton => _continueButton;
    public Button? ResumeButton => _resumeButton;
    public Button? SettingsButton => _settingsButton;
    public Button? AboutButton => _aboutButton;
    public bool IsDismissed { get; private set; }
    public bool IsSaveLookupPending => _saveLookupPending;

    /// <summary>Selects the current campaign's subtitle and replay wording.</summary>
    public bool IsPhotoWorldsCampaign { get; set; }

    internal const string Group = "main_menu";

    /// <summary>At least one live, undismissed main menu exists. Interaction and
    /// modal predicates poll this every frame, so the common answers are decided by
    /// the first node - which allocates nothing - and only the fallback enumerates
    /// the group, with the native Array it allocates disposed. A freed or
    /// queue-freed node is skipped; the callers that previously omitted those
    /// guards only differed for an already-freed menu, where reading its state
    /// would have thrown.</summary>
    // The fast path avoids allocating the group array in the steady state (no menu,
    // or one live undismissed menu); the fallback allocates and disposes it. Both
    // branches must keep the same three conditions - valid instance, not queued for
    // deletion, not dismissed - because callers use this as a per-frame predicate.
    internal static bool AnyUndismissed(SceneTree tree)
    {
        var first = tree.GetFirstNodeInGroup(Group);
        if (first is null) return false;
        if (first is MainMenuUi head && GodotObject.IsInstanceValid(head) && !head.IsQueuedForDeletion() && !head.IsDismissed)
            return true;
        var nodes = tree.GetNodesInGroup(Group);
        // Array<T> is not IDisposable in GodotSharp 4.7; the owned untyped wrapper is.
        using var owned = (global::Godot.Collections.Array)nodes;
        foreach (var node in nodes)
            if (node is MainMenuUi item && GodotObject.IsInstanceValid(item) && !item.IsQueuedForDeletion() && !item.IsDismissed)
                return true;
        return false;
    }

    public override void _Ready()
    {
        AddToGroup(Group);
        AddToGroup(AccessibilityPresentation.TargetGroup);
        Layer = 100;
        Name = "Act1MainMenu";
        if (DisplayServer.GetName() != "headless"
            && AudioSettingsService.LoadSound("res://assets/audio/act1/foley/title.wav") is { } theme)
        {
            AudioSettingsService.EnsureBuses();
            _titleMusic = new AudioStreamPlayer
            {
                Name = "TitlePhrase", Bus = AudioSettingsService.TitleBus, VolumeDb = -11f,
                Stream = theme
            };
            AddChild(_titleMusic);
            _titleMusic.Play();
        }
        BuildLayout();
        GetViewport().SizeChanged += FitToViewport;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        ApplyAccessibilitySettings(
            (GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)?.Accessibility
            ?? AccessibilitySettingsSnapshot.Default);
    }

    public override void _ExitTree() => GetViewport().SizeChanged -= FitToViewport;

    public override void _Input(InputEvent inputEvent)
    {
        if (_saveLookupPending && IsUserInteractionInput(inputEvent))
            _userInteractedWhileSaveLookupPending = true;
    }

    private static bool IsUserInteractionInput(InputEvent inputEvent) => inputEvent switch
    {
        InputEventKey { Pressed: true, Echo: false } => true,
        InputEventMouseButton { Pressed: true } => true,
        InputEventJoypadButton { Pressed: true } => true,
        InputEventJoypadMotion motion => Math.Abs(motion.AxisValue) > .25f,
        InputEventScreenTouch { Pressed: true } => true,
        InputEventScreenDrag => true,
        _ => false
    };

    private void FitToViewport()
    {
        var size = GetViewport().GetVisibleRect().Size;
        if (_scroll is not null) _scroll.CustomMinimumSize = new Vector2(0, Math.Max(200, Math.Min(660, size.Y - 116)));
        if (_panel is not null) _panel.CustomMinimumSize = new Vector2(Math.Min(560, size.X - 32), 0);
        // Persona-like composition: the menu column stands left of centre and
        // leaves the illustration open; a narrow window falls back to a gutter.
        if (_column is not null && _panel is not null)
            _column.AddThemeConstantOverride("margin_left",
                Mathf.RoundToInt(Math.Clamp(size.X * .07f, 16f, Math.Max(16f, size.X - _panel.CustomMinimumSize.X - 16f))));
        Callable.From(LayoutMenuPhotos).CallDeferred();
    }

    private void LayoutMenuPhotos()
    {
        if (_polaroids is null || _panel is null || !IsInsideTree()) return;
        var available = _polaroids.GetParent<Control>().Size;
        var left = _panel.GetGlobalRect().End.X - _polaroids.GetParent<Control>().GlobalPosition.X + 24f;
        var width = Mathf.Max(0, available.X - left - 16f);
        // On a phone-width window the controls own the space. Do not squeeze
        // photographs across the buttons or distort them to fit a narrow strip.
        _polaroids.Visible = width >= 140f && available.Y >= 200f;
        _polaroids.Position = new(left, 16f);
        _polaroids.Size = new(width, Mathf.Max(0, available.Y - 32f));
    }

    public void SetResumeAvailable(bool available)
    {
        if (_resumeAvailable == available) return;
        _resumeAvailable = available;
        RefreshInteractionState(refreshContinueHint: false);
    }

    public void SetContinueAvailable(
        bool available,
        string? description = null,
        bool existingSavePresent = false,
        bool incompatiblePhotoWorldSavePresent = false)
    {
        _continueAvailable = available;
        _existingSavePresent = existingSavePresent || available;
        _incompatiblePhotoWorldSavePresent = incompatiblePhotoWorldSavePresent;
        _continueDescription = description;
        RefreshInteractionState();
    }

    public void SetSaveLookupPending(bool pending)
    {
        var lookupStarted = pending && !_saveLookupPending;
        var lookupFinished = !pending && _saveLookupPending;
        if (lookupStarted) _userInteractedWhileSaveLookupPending = false;
        _saveLookupPending = pending;
        if (lookupFinished) _saveLookupCompleted = true;
        SetContinueAvailable(_continueAvailable, _continueDescription, _existingSavePresent, _incompatiblePhotoWorldSavePresent);
    }

    internal void FocusDefaultActionAfterSaveLookup()
    {
        if (!_saveLookupCompleted) return;
        _saveLookupCompleted = false;
        if (_userInteractedWhileSaveLookupPending) return;

        if (_resumeAvailable) _resumeButton?.GrabFocus();
        else if (_continueAvailable) _continueButton?.GrabFocus();
        else _newGameButton?.GrabFocus();
    }

    public void SetSessionBusy(bool busy, string? status = null)
    {
        var wasBusy = _sessionBusy;
        if (busy && !wasBusy)
        {
            DisarmNewGame();
            if (_about is not null) CloseAbout();
            if (_debugZones is not null) CloseDebugZones();
        }

        _sessionBusy = busy;
        _activeBusyStatus = busy
            ? (string.IsNullOrWhiteSpace(status) ? "Подождите…" : status)
            : null;
        SetContinueAvailable(_continueAvailable, _continueDescription, _existingSavePresent, _incompatiblePhotoWorldSavePresent);
        if (wasBusy && !busy)
        {
            if (_saveLookupPending) _settingsButton?.GrabFocus();
            else if (_resumeAvailable) _resumeButton?.GrabFocus();
            else if (_continueAvailable) _continueButton?.GrabFocus();
            else _newGameButton?.GrabFocus();
        }
    }

    private void RefreshInteractionState(bool refreshContinueHint = true)
    {
        var saveActionsAvailable = !_sessionBusy && !_saveLookupPending;
        SetButtonAvailable(_newGameButton, saveActionsAvailable);
        if (_seasonChoices != null) _seasonChoices.Visible = !_resumeAvailable;
        if (_season != null) _season.Disabled = _sessionBusy || _resumeAvailable;
        if (_lighting != null) _lighting.Disabled = _sessionBusy || _resumeAvailable;

        if (_continueButton is not null)
        {
            _continueButton.Visible = _continueAvailable;
            SetButtonAvailable(_continueButton, _continueAvailable && saveActionsAvailable);
        }

        if (_resumeButton is not null)
        {
            _resumeButton.Visible = _resumeAvailable;
            SetButtonAvailable(_resumeButton, _resumeAvailable && !_sessionBusy);
        }

        SetButtonAvailable(_settingsButton, !_sessionBusy);
        SetButtonAvailable(_aboutButton, !_sessionBusy);
        SetButtonAvailable(_debugButton, !_sessionBusy);
        SetButtonAvailable(_quitButton, !_sessionBusy);

        if (!refreshContinueHint || _continueHint is null) return;
        _continueHint.Visible = true;
        if (_sessionBusy)
        {
            _continueHint.Text = _activeBusyStatus ?? "Подождите…";
            return;
        }

        if (_saveLookupPending)
        {
            _continueHint.Text = "Проверяем сохранения…";
            return;
        }

        var hint = _continueAvailable
            ? _continueDescription ?? "Последнее сохранение"
            : _existingSavePresent
                ? "Не удалось загрузить найденное сохранение.\nВозможно, оно от другой версии игры или повреждено.\nФайлы сохранений не изменены."
                : string.Empty;
        if (_incompatiblePhotoWorldSavePresent)
            hint += "\nСохранения прежней кампании сохранены отдельно и несовместимы с этой историей.";
        _continueHint.Text = hint;
        _continueHint.Visible = hint.Length > 0;
    }

    private static void SetButtonAvailable(Button? button, bool available)
    {
        if (button is null) return;
        button.Disabled = !available;
        button.FocusMode = available ? Control.FocusModeEnum.All : Control.FocusModeEnum.None;
    }

    public void ShowStatus(string text)
    {
        if (_continueHint is not null) { _continueHint.Text = text; _continueHint.Visible = true; }
    }

    private AudioStreamPlayer? _titleMusic;

    public void Dismiss()
    {
        if (IsDismissed)
        {
            return;
        }

        IsDismissed = true;
        // The menu is removed immediately. Leave only the last resonance
        // with its parent and let it die away before the opening dialogue.
        if (_titleMusic is { Playing: true } && GetParent() is { } host)
        {
            var tail = _titleMusic;
            var position = tail.GetPlaybackPosition();
            tail.Reparent(host);
            if (!tail.Playing) tail.Play(position);
            var fade = tail.CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
            fade.TweenProperty(tail, "volume_db", -65f, .34);
            fade.TweenCallback(Callable.From(tail.QueueFree));
        }
        QueueFree();
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        _accessibility = settings;
        // ACT1-UI.2: colour, type and plates come from the shared theme; the
        // accessibility pass swaps it for high contrast and scales the text.
        if (_screen is not null) AccessibilityPresentation.ApplyToControl(_screen, settings);
        if (_screen is not null) _screen.Color = UrmanUiTheme.Colours(settings).Shade with { A = settings.HighContrast ? .72f : .12f };
        if (_polaroids is not null) _polaroids.ReducedMotion = settings.ReducedMotion;
        // The menu is words over the art; high contrast keeps its reading plate.
        _panel?.AddThemeStyleboxOverride("panel", settings.HighContrast
            ? UrmanUiTheme.For(true).GetStylebox("panel", UrmanUiTheme.Plate)
            : new StyleBoxEmpty { ContentMarginLeft = 72, ContentMarginTop = 24, ContentMarginBottom = 24 });
        if (_panel is not null)
        {
            _panel.SetMeta("accessibilityTextScale", settings.TextScale);
            _panel.SetMeta("accessibilityHighContrast", settings.HighContrast);
            _panel.SetMeta("accessibilityReducedMotion", settings.ReducedMotion);
            // ACT1-UI.2: per-widget colour and type overrides are gone; the
            // shared theme (and the high-contrast swap) carries them.
        }
        FitToViewport();
    }

    internal static string CancelHint(bool gamepad) => InputBindingService.ActionHint("ui_cancel", gamepad) switch
    {
        "[Escape]" => "[Esc]", "[Space]" => "[Пробел]",
        "[Left]" => "[←]", "[Right]" => "[→]", "[Up]" => "[↑]", "[Down]" => "[↓]",
        var hint => hint
    };

    private void BuildLayout()
    {
        AddChild(new TextureRect
        {
            Name = "MenuArt",
            Texture = ResourceLoader.Load<Texture2D>("res://assets/textures/ui/act1_menu_winter_v1.png")
                ?? throw new InvalidOperationException("Act I menu illustration is missing."),
            AnchorRight = 1f,
            AnchorBottom = 1f,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear
        });
        var screen = new ColorRect
        {
            Name = "MenuScreen",
            Color = new Color(0.008f, 0.012f, 0.011f, 0.30f),
            AnchorRight = 1f,
            AnchorBottom = 1f
        };
        AddChild(screen);
        _screen = screen;

        // «Проявка»: the menu reads off a soft darkness on the left instead of a
        // plate; polaroids from the photo book develop over the art on the right.
        var leftShade = new Gradient();
        leftShade.SetColor(0, new Color(.024f, .027f, .035f, .93f));
        leftShade.SetColor(1, new Color(.024f, .027f, .035f, 0f));
        leftShade.SetOffset(0, .22f);
        leftShade.SetOffset(1, .6f);
        screen.AddChild(new TextureRect
        {
            Name = "MenuShade",
            Texture = new GradientTexture2D { Gradient = leftShade, Width = 512, Height = 4, FillTo = new Vector2(1, 0) },
            AnchorRight = 1f,
            AnchorBottom = 1f,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
        _polaroids = new PolaroidWall
        {
            Name = "MenuPolaroids",
            ResponsiveLayout = true,
            ClipContents = true,
            Slots = new[] { new Vector3(.28f, .18f, -7f), new Vector3(.72f, .42f, 5f), new Vector3(.40f, .78f, -2f) },
            ReducedMotion = _accessibility.ReducedMotion,
            PrintWidth = 396f
        };
        screen.AddChild(_polaroids);

        _column = new MarginContainer
        {
            Name = "Center",
            AnchorRight = 1f,
            AnchorBottom = 1f,
            GrowHorizontal = Control.GrowDirection.Both,
            GrowVertical = Control.GrowDirection.Both
        };
        screen.AddChild(_column);
        var column = new VBoxContainer { Name = "Column", Alignment = BoxContainer.AlignmentMode.Center };
        _column.AddChild(column);

        _panel = new PanelContainer
        {
            Name = "MenuPanel",
            ThemeTypeVariation = UrmanUiTheme.Plate,
            CustomMinimumSize = new Vector2(560, 0),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
        };
        column.AddChild(_panel);
        _panel.Resized += LayoutMenuPhotos;

        var margin = new MarginContainer { Name = "Margin" };
        _panel.AddChild(margin);

        _scroll = new ScrollContainer { Name = "MenuScroll", FollowFocus = true,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, Math.Min(660, GetViewport().GetVisibleRect().Size.Y - 116)) };
        margin.AddChild(_scroll);
        var layout = new VBoxContainer
        {
            Name = "Layout",
            Alignment = BoxContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        layout.AddThemeConstantOverride("separation", UrmanUiTheme.Space.S + UrmanUiTheme.Space.Xs);
        var contents = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _scroll.AddChild(contents);
        contents.AddChild(layout);
        _layout = layout;

        _title = new Label
        {
            Name = "Title",
            Text = "УРМАН",
            ThemeTypeVariation = UrmanUiTheme.Title,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        layout.AddChild(_title);

        _subtitle = new Label
        {
            Name = "Subtitle",
            Text = IsPhotoWorldsCampaign ? "за краем снимка" : "акт I · возвращение в Кара-Урман",
            ThemeTypeVariation = UrmanUiTheme.Tag,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
        };
        layout.AddChild(_subtitle);

        _seasonChoices = new HFlowContainer { Name = "VillageLook" };
        _seasonChoices.AddThemeConstantOverride("h_separation", 10);
        _seasonChoices.AddThemeConstantOverride("v_separation", 6);
        layout.AddChild(_seasonChoices);
        OptionButton Choice(string title, int selected, float stretch, params string[] labels)
        {
            var choice = new OptionButton
            {
                TooltipText = title, FitToLongestItem = true, ClipText = false,
                CustomMinimumSize = new Vector2(0, 46), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsStretchRatio = stretch
            };
            choice.AddThemeFontSizeOverride("font_size", 21);
            foreach (var label in labels) choice.AddItem(label);
            choice.Selected = selected;
            _seasonChoices.AddChild(choice);
            return choice;
        }
        _season = Choice("Время года и настроение", (int)VillageSeason.Scene, 1.8f,
            "Зима", "Лето · Тишина", "Лето · Чаепитие", "Осенняя ярмарка");
        _lighting = Choice("Освещение мира", (int)VillageSeason.Light, 1f, "По сюжету", "День", "Ночь");
        _season.ItemSelected += index => VillageSeason.Scene = (VillageSeason.Setting)index;
        _lighting.ItemSelected += index => VillageSeason.Light = (VillageSeason.Lighting)index;

        _resumeButton = MenuButton("ResumeButton", "Вернуться в игру");
        _resumeButton.Pressed += () => { DisarmNewGame(); ResumeRequested?.Invoke(); };
        _resumeButton.Visible = false;
        layout.AddChild(_resumeButton);

        _newGameButton = MenuButton("NewGameButton", "Новая игра");
        _newGameButton.FocusExited += () => { if (_newGameArmed) DisarmNewGame(); };
        _newGameButton.Pressed += () =>
        {
            if (_existingSavePresent && !_newGameArmed)
            {
                _newGameArmed = true;
                _newGameButton.Text = "Начать новую игру";
                var gamepad = (GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)?.CurrentInputDevice == "gamepad";
                ShowStatus($"Новая игра заменит только автосохранение. {CancelHint(gamepad)} — отмена.");
                return;
            }
            DisarmNewGame();
            NewGameRequested?.Invoke();
        };
        layout.AddChild(_newGameButton);

        _continueButton = MenuButton("ContinueButton", "Продолжить");
        _continueButton.Pressed += () => { DisarmNewGame(); ContinueRequested?.Invoke(); };
        _continueButton.Visible = false;
        layout.AddChild(_continueButton);

        _continueHint = new Label
        {
            Name = "ContinueUnavailable",
            Text = "Продолжить  ·  сохранение не найдено",
            ThemeTypeVariation = UrmanUiTheme.Hint,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(360, 48),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        layout.AddChild(_continueHint);

        _settingsButton = MenuButton("SettingsButton", "Настройки");
        _settingsButton.Pressed += () => { DisarmNewGame(); SettingsRequested?.Invoke(); };
        layout.AddChild(_settingsButton);

        _aboutButton = MenuButton("AboutButton", "Об игре и титры");
        _aboutButton.Pressed += OpenAbout;
        layout.AddChild(_aboutButton);

        if (DebugZonesEnabled && !IsPhotoWorldsCampaign)
        {
            _debugButton = MenuButton("DebugZonesButton", "Отладка: локации");
            _debugButton.Pressed += OpenDebugZones;
            layout.AddChild(_debugButton);
        }

        _quitButton = MenuButton("QuitButton", "Выход");
        _quitButton.Pressed += () => QuitRequested?.Invoke();
        layout.AddChild(_quitButton);

        _newGameButton.GrabFocus();
        SetContinueAvailable(_continueAvailable, _continueDescription, _existingSavePresent, _incompatiblePhotoWorldSavePresent);
        UrmanUiTheme.PlayOpen(_panel, _accessibility.ReducedMotion);
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (_about is not null && inputEvent.IsActionPressed("ui_cancel"))
        { CloseAbout(); GetViewport().SetInputAsHandled(); }
        else if (_debugZones is not null && inputEvent.IsActionPressed("ui_cancel"))
        { CloseDebugZones(); GetViewport().SetInputAsHandled(); }
        else if (_newGameArmed && inputEvent.IsActionPressed("ui_cancel"))
        { DisarmNewGame(); GetViewport().SetInputAsHandled(); }
    }

    private void DisarmNewGame()
    {
        _newGameArmed = false;
        if (_newGameButton is not null) _newGameButton.Text = "Новая игра";
        SetContinueAvailable(_continueAvailable, _continueDescription, _existingSavePresent, _incompatiblePhotoWorldSavePresent);
    }

    private void OpenAbout()
    {
        if (_sessionBusy || _about is not null || _scroll is null || _layout is null) return;
        DisarmNewGame();
        _layout.Hide();        _about = new VBoxContainer { Name = "About", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _layout.GetParent().AddChild(_about);
        var back = MenuButton("Back", "Назад");
        back.Pressed += CloseAbout;
        _about.AddChild(back);
        var text = new RichTextLabel { Name = "Credits", FitContent = true, ScrollActive = false,
            SelectionEnabled = true, CustomMinimumSize = new Vector2(360, 0),
            Text = global::Godot.FileAccess.GetFileAsString("res://content/credits.ru.txt") };
        _about.AddChild(text);
        var licenses = MenuButton("Licenses", "Лицензии Godot");
        _about.AddChild(licenses);
        licenses.Pressed += () =>
        {
            text.Text = Engine.GetLicenseText() + "\n\n" + global::Godot.Json.Stringify(Engine.GetCopyrightInfo(), "  ")
                + "\n\n" + string.Join("\n\n", Engine.GetLicenseInfo().Select(entry => $"{entry.Key}\n{entry.Value}"));
            licenses.Disabled = true;
            _scroll.ScrollVertical = 0;
            back.GrabFocus();
        };
        AccessibilityPresentation.ApplyToControl(_about, _accessibility);
        _scroll.ScrollVertical = 0;
        back.GrabFocus();
    }

    private void CloseAbout()
    {
        _about?.QueueFree();
        _about = null;
        _layout?.Show();
        _aboutButton?.GrabFocus();
    }

    /// <summary>
    /// Development aid: pick an authored zone and drop straight into it instead of
    /// walking the route. Reachable only while user://debug-zones.enabled exists,
    /// so it never appears in a build that ships without that file.
    /// </summary>
    private void OpenDebugZones()
    {
        if (_sessionBusy || IsPhotoWorldsCampaign || _debugZones is not null || _scroll is null || _layout is null) return;
        DisarmNewGame();
        _layout.Hide();
        _debugZones = new VBoxContainer { Name = "DebugZones", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _layout.GetParent().AddChild(_debugZones);
        var back = MenuButton("Back", "Назад");
        back.Pressed += CloseDebugZones;
        _debugZones.AddChild(back);
        _debugZones.AddChild(new Label
        {
            Name = "DebugZonesNote",
            ThemeTypeVariation = UrmanUiTheme.Hint,
            Text = "Отладка: переход в локацию начинает новый сеанс. "
                + "Меню появляется только при наличии файла debug-zones.enabled рядом с сохранениями и в игру для игроков не входит.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(360, 48),
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
        foreach (var (zoneId, spawnPointId, label) in DebugZones)
        {
            var zone = zoneId;
            var spawn = spawnPointId;
            var button = MenuButton($"DebugZone_{zone}_{spawn}", label);
            button.Pressed += () =>
            {
                if (_sessionBusy) return;
                CloseDebugZones();
                DebugZoneRequested?.Invoke(zone, spawn);
            };
            _debugZones.AddChild(button);
        }

        AccessibilityPresentation.ApplyToControl(_debugZones, _accessibility);
        _scroll.ScrollVertical = 0;
        back.GrabFocus();
    }

    private void CloseDebugZones()
    {
        _debugZones?.QueueFree();
        _debugZones = null;
        _layout?.Show();
        _debugButton?.GrabFocus();
    }

    private AudioStreamPlayer? _menuFoley;

    private Button MenuButton(string name, string text)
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
        return button;
    }
}
