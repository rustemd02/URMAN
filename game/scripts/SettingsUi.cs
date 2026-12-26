using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

public partial class SettingsUi : CanvasLayer, IAccessibilitySettingsTarget
{
    private Control _screen = null!;
    private Control _panel = null!;
    private HSlider _fov = null!;
    private Label _fovValue = null!;
    private HSlider _sensitivity = null!;
    private Label _sensitivityValue = null!;
    private CheckBox _headBob = null!;
    private CheckBox _reducedMotion = null!;
    private CheckBox _highContrast = null!;
    private CheckBox _subtitles = null!;
    private CheckBox _audioDescriptions = null!;
    private HSlider _textScale = null!;
    private Label _textScaleValue = null!;
    private OptionButton _graphics = null!;
    private OptionButton _tatarLanguageLevel = null!;
    private VBoxContainer _bindings = null!;
    private Label _status = null!;
    private Button _save = null!;
    private Button _load = null!;
    private Button _apply = null!;
    private FirstPersonController? _player;
    private readonly Dictionary<string, (Button Button, HBoxContainer Devices, Label Key, Label Pad)> _bindingButtons =
        new(StringComparer.Ordinal);
    private IReadOnlyList<InputBindingSnapshot>? _bindingsBeforeOpen;
    private string? _awaitingAction;
    private Key? _pendingConflictKey;
    private bool _saveLoadInProgress;
    private (int Size, bool Contrast) _checkStyle;

    internal static bool HasActionLabel(string action) => ActionLabels.ContainsKey(action);

    private static readonly IReadOnlyDictionary<string, string> ActionLabels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["move_forward"] = "Вперёд",
        ["move_backward"] = "Назад",
        ["move_left"] = "Влево",
        ["move_right"] = "Вправо",
        ["look_left"] = "Смотреть влево",
        ["look_right"] = "Смотреть вправо",
        ["look_up"] = "Смотреть вверх",
        ["look_down"] = "Смотреть вниз",
        ["interact"] = "Взаимодействие",
        ["crouch"] = "Пригнуться / ручник",
        ["jump"] = "Прыжок / тормоз",
        ["sprint"] = "Бежать / оглянуться в Ниве",
        ["journal"] = "Журнал",
        ["inventory"] = "Инвентарь",
        ["map"] = "Карта",
        ["pause"] = "Меню",
        ["skip_prologue"] = "Пропустить пролог",
        ["quick_save"] = "Быстрое сохранение",
        ["quick_load"] = "Быстрая загрузка",
        ["carry_rotate"] = "Повернуть предмет / фары",
        ["carry_place"] = "Поставить предмет / радио",
        ["carry_use"] = "Фонарь / двигатель",
        ["vehicle_high_beam"] = "Дальний свет",
        ["vehicle_wipers"] = "Дворники",
        ["radio_station"] = "Радио: следующий канал"
    };

    public bool IsOpen => _screen.Visible;

    /// <summary>UIUX-008: true while a rebind is awaiting a key/button/axis.</summary>
    public bool IsAwaitingRemap => _awaitingAction is not null;

    public override void _Ready()
    {
        AddToGroup("settings_ui");
        AddToGroup(AccessibilityPresentation.TargetGroup);
        _screen = GetNode<Control>("Screen");
        _panel = GetNode<Control>("Screen/Panel");
        var scroll = GetNode<ScrollContainer>("Screen/Panel/Layout/BodyScroll");
        _fov = GetNode<HSlider>("Screen/Panel/Layout/BodyScroll/Body/FovRow/Fov");
        // FollowFocus reveals only the slider. Keep the whole first row and
        // its focus mark in view when returning from the bottom of the list.
        _fov.FocusEntered += () => scroll.ScrollVertical = 0;
        _fovValue = GetNode<Label>("Screen/Panel/Layout/BodyScroll/Body/FovRow/Value");
        _sensitivity = GetNode<HSlider>("Screen/Panel/Layout/BodyScroll/Body/SensitivityRow/Sensitivity");
        _sensitivityValue = GetNode<Label>("Screen/Panel/Layout/BodyScroll/Body/SensitivityRow/Value");
        _headBob = GetNode<CheckBox>("Screen/Panel/Layout/BodyScroll/Body/HeadBob");
        _reducedMotion = GetNode<CheckBox>("Screen/Panel/Layout/BodyScroll/Body/ReducedMotion");
        _highContrast = GetNode<CheckBox>("Screen/Panel/Layout/BodyScroll/Body/HighContrast");
        _subtitles = GetNode<CheckBox>("Screen/Panel/Layout/BodyScroll/Body/Subtitles");
        _audioDescriptions = GetNode<CheckBox>("Screen/Panel/Layout/BodyScroll/Body/AudioDescriptions");
        _headBob.Text = "Покачивание камеры при ходьбе";
        _reducedMotion.Text = "Меньше движения и переходов";
        _highContrast.Text = "Высокий контраст";
        _subtitles.Text = "Субтитры";
        _audioDescriptions.Text = "Текст, если звук недоступен";
        _audioDescriptions.TooltipText = "Показывать описание, если звук не воспроизводится.";
        _textScale = GetNode<HSlider>("Screen/Panel/Layout/BodyScroll/Body/TextScaleRow/TextScale");
        _textScaleValue = GetNode<Label>("Screen/Panel/Layout/BodyScroll/Body/TextScaleRow/Value");
        foreach (var slider in new[] { _fov, _sensitivity, _textScale })
        {
            slider.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            slider.CustomMinimumSize = new Vector2(0, 32);
        }
        _graphics = GetNode<OptionButton>("Screen/Panel/Layout/BodyScroll/Body/GraphicsRow/Graphics");
        _bindings = GetNode<VBoxContainer>("Screen/Panel/Layout/BodyScroll/Body/BindingScroll/Bindings");
        _status = GetNode<Label>("Screen/Panel/Layout/Status");
        _graphics.AddItem("Низкое", 0);
        _graphics.AddItem("Среднее", 1);
        _graphics.AddItem("Высокое", 2);
        BuildTatarLanguageRow();
        _fov.ValueChanged += value => _fovValue.Text = $"{value:0}°";
        _sensitivity.ValueChanged += value => _sensitivityValue.Text = $"{value:0.00}";
        _textScaleValue.Text = $"{_textScale.Value * 100:0} %";
        _textScale.ValueChanged += value =>
        {
            _textScaleValue.Text = $"{value * 100:0} %";
            if (_screen.Visible && !IsAwaitingRemap)
                _status.Text = "Чтобы изменить размер текста, нажмите «Применить».";
        };
        BuildBindingRows();
        BuildVolumeRows();
        _save = GetNode<Button>("Screen/Panel/Layout/Buttons/Save");
        _load = GetNode<Button>("Screen/Panel/Layout/Buttons/Load");
        _save.Text = "Сохранить игру";
        _load.Text = "Загрузить игру";
        _save.TooltipText = "Обновить быстрое сохранение игры.";
        _load.TooltipText = "Загрузить быстрое сохранение игры.";
        _save.ThemeTypeVariation = _load.ThemeTypeVariation = UrmanUiTheme.ChoiceButton;
        _save.Pressed += SaveQuickSlot;
        _load.Pressed += LoadQuickSlot;
        _apply = GetNode<Button>("Screen/Panel/Layout/Buttons/Apply");
        _apply.AddThemeFontOverride("font", UrmanUiTheme.BodyBoldFont);
        _apply.TooltipText = "Применить настройки и сохранить их для следующего запуска.";
        // Keep the existing buttons, focus order and paths. Story saves sit
        // on the left, while Apply and Close stay together on the right.
        var buttons = _apply.GetParent<HBoxContainer>();
        var gap = new Control
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(UrmanUiTheme.Space.M, 0)
        };
        buttons.AddChild(gap);
        buttons.MoveChild(gap, _apply.GetIndex());
        _apply.Pressed += Apply;
        GetNode<Button>("Screen/Panel/Layout/Buttons/Close").Pressed += Close;
        ApplyAccessibilitySettings(
            (GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)?.Accessibility
            ?? AccessibilitySettingsSnapshot.Default);
    }

    /// <summary>
    /// UIUX-011: master/ambience/voice/SFX volume rows. Values apply live to
    /// the audio buses and persist through AudioSettingsService; muted voice
    /// keeps captions working because they are visual.
    /// </summary>
    private void BuildVolumeRows()
    {
        AudioSettingsService.EnsureBuses();
        var body = GetNode<VBoxContainer>("Screen/Panel/Layout/BodyScroll/Body");
        foreach (var (busName, label) in new[]
                 {
                     (AudioSettingsService.MasterBus, "Общая громкость"),
                     (AudioSettingsService.AmbienceBus, "Окружение"),
                     (AudioSettingsService.VoiceBus, "Голос"),
                     (AudioSettingsService.SfxBus, "Эффекты"),
                     (AudioSettingsService.LoudspeakerBus, "Громкоговорители"),
                     (AudioSettingsService.MarketBus, "Музыка магазина"),
                     (AudioSettingsService.TitleBus, "Музыка меню")
                 })
        {
            var row = new HBoxContainer { Name = $"{busName}VolumeRow" };
            row.CustomMinimumSize = new Vector2(0, 44);
            var name = new Label
            {
                Text = label,
                CustomMinimumSize = new Vector2(180, 0)
            };
            var slider = new HSlider
            {
                Name = $"{busName}Volume",
                MinValue = 0,
                MaxValue = 1,
                Step = 0.05,
                Value = AudioSettingsService.GetVolume(busName),
                CustomMinimumSize = new Vector2(180, 0)
            };
            var value = new Label { Name = "Value" };
            value.Text = $"{slider.Value:0.00}";
            slider.ValueChanged += sliderValue =>
            {
                value.Text = $"{sliderValue:0.00}";
                AudioSettingsService.SetVolume(busName, (float)sliderValue);
            };
            row.AddChild(name);
            row.AddChild(slider);
            row.AddChild(value);
            body.AddChild(row);
        }
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        AccessibilityPresentation.ApplyToControl(_panel, settings);
        // Keep native checkbox focus, activation and accessibility semantics.
        var colours = UrmanUiTheme.Colours(settings);
        _status.AddThemeColorOverride("font_color", colours.Text);
        _save.AddThemeColorOverride("font_color", colours.Text);
        _load.AddThemeColorOverride("font_color", colours.Text);
        var size = Mathf.RoundToInt(24 * Mathf.Clamp((float)settings.TextScale, .8f, 1.6f));
        var options = new[] { _headBob, _reducedMotion, _highContrast, _subtitles, _audioDescriptions };
        if (_checkStyle != (size, settings.HighContrast)
            && CheckIcon(size, colours.Text, colours.InkRaised, false) is { } empty
            && CheckIcon(size, colours.Text, colours.InkRaised, true) is { } tick)
        {
            foreach (var option in options)
            {
                option.AddThemeIconOverride("unchecked", empty);
                option.AddThemeIconOverride("checked", tick);
                option.AddThemeConstantOverride("h_separation", UrmanUiTheme.Space.S + UrmanUiTheme.Space.Xs);
            }
            _checkStyle = (size, settings.HighContrast);
        }
        var normal = UrmanUiTheme.For(settings).GetStylebox("normal", "CheckBox");
        var hover = UrmanUiTheme.PlateBox(colours.Text with { A = .09f },
            marginX: (int)normal.GetMargin(Side.Left), marginY: (int)normal.GetMargin(Side.Top));
        var focus = UrmanUiTheme.PlateBox(Colors.Transparent, colours.Focus, settings.HighContrast ? 3 : 2,
            marginX: 0, marginY: 0);
        focus.DrawCenter = false;
        foreach (var option in options)
        {
            option.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            option.AddThemeStyleboxOverride("pressed", normal);
            option.AddThemeStyleboxOverride("hover_pressed", hover);
            option.AddThemeStyleboxOverride("hover", hover);
            option.AddThemeStyleboxOverride("focus", focus);
            option.AddThemeColorOverride("font_color", colours.Text);
        }
    }

    // Both states share the same visible paper outline on the dark sheet.
    // Rasterise only when the user's scale or contrast changes.
    private static ImageTexture? CheckIcon(int size, Color paper, Color ink, bool selected)
    {
        var outline = "#" + paper.ToHtml(false);
        var fill = selected ? outline : "none";
        var mark = selected
            ? $"<path d='M6 12l4 4 8-9' fill='none' stroke='#{ink.ToHtml(false)}' stroke-width='3' stroke-linecap='round' stroke-linejoin='round'/>"
            : "";
        var svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='{size}' height='{size}' viewBox='0 0 24 24'>"
            + $"<rect x='2' y='2' width='20' height='20' rx='3' fill='{fill}' stroke='{outline}' stroke-width='2.4'/>{mark}</svg>";
        using var image = Image.CreateEmpty(1, 1, false, Image.Format.Rgba8);
        return image.LoadSvgFromString(svg) == Error.Ok ? ImageTexture.CreateFromImage(image) : null;
    }

    // Arrow keys and the D-pad normally go to the focused control first.
    // While listening for a binding they belong to the remap, including Esc.
    public override void _Input(InputEvent inputEvent)
    {
        if (_awaitingAction is not null) _UnhandledInput(inputEvent);
    }

    private static string? FixedNivaControl(Key key) => key switch
    {
        Key.Z => "Левый поворотник", Key.X => "Правый поворотник",
        Key.V => "Аварийка", Key.G => "Бардачок", Key.K => "Омыватель",
        Key.B => "Гудок", Key.F1 => "Управление Нивой", _ => null
    };

    private static bool IsVehicleSwitch(string action) => action is "vehicle_high_beam" or "vehicle_wipers";

    private bool RejectBlockingOverlap(IEnumerable<string> conflicts, Key key = Key.None)
    {
        if (_awaitingAction is not { } target || target == "skip_prologue") return false;
        // Opening the journal consumes the interaction before the player sees it.
        if ((target == "interact" && conflicts.Contains("journal"))
            || (target == "journal" && conflicts.Contains("interact")))
        {
            _pendingConflictKey = null;
            _status.Text = "Для журнала и взаимодействия нужны разные кнопки. Esc — отмена.";
            return true;
        }

        // Both switches are read in the same frame as the driving controls.
        // A successful exit consumes the frame, a refused exit toggles the switch.
        var collision = conflicts.FirstOrDefault(other => other != "skip_prologue"
            && (IsVehicleSwitch(target) || IsVehicleSwitch(other)));
        var label = collision is not null ? ActionLabels[collision] : IsVehicleSwitch(target) ? FixedNivaControl(key) : null;
        if (label is null) return false;
        _pendingConflictKey = null;
        _status.Text = $"В машине это уже «{label}». Выберите другую кнопку или нажмите Esc.";
        return true;
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (_awaitingAction is not null)
        {
            if (inputEvent is InputEventKey { Pressed: true } key)
            {
                if (key.Echo)
                {
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (key.PhysicalKeycode == Key.Escape)
                {
                    _pendingConflictKey = null;
                    FinishRemap("Переназначение отменено.");
                }
                else if (key.PhysicalKeycode != Key.None)
                {
                    var conflicts = InputBindingService.FindKeyboardConflicts(key.PhysicalKeycode, _awaitingAction);
                    if (RejectBlockingOverlap(conflicts, key.PhysicalKeycode))
                    {
                        GetViewport().SetInputAsHandled();
                        return;
                    }
                    var conflict = conflicts.Count > 0 ? ActionLabels[conflicts[0]] : FixedNivaControl(key.PhysicalKeycode);
                    if (conflict is not null && _pendingConflictKey != key.PhysicalKeycode)
                    {
                        _pendingConflictKey = key.PhysicalKeycode;
                        _status.Text = $"Уже назначено «{conflict}». Нажмите ещё раз, чтобы оставить оба действия.";
                    }
                    else
                    {
                        _pendingConflictKey = null;
                        InputBindingService.RebindKeyboard(_awaitingAction, key.PhysicalKeycode);
                        FinishRemap("Клавиша выбрана. Нажмите «Применить», чтобы сохранить.");
                    }
                }

                GetViewport().SetInputAsHandled();
                return;
            }

            if (inputEvent is InputEventJoypadButton { Pressed: true } button)
            {
                GetViewport().SetInputAsHandled();
                if (!TryGamepadRemap(button, out var status)) return;
                InputBindingService.RebindGamepad(_awaitingAction, button.ButtonIndex);
                FinishRemap(status);
                return;
            }

            if (inputEvent is InputEventJoypadMotion motion && Math.Abs(motion.AxisValue) >= 0.45f)
            {
                GetViewport().SetInputAsHandled();
                if (!TryGamepadRemap(motion, out var status)) return;
                InputBindingService.RebindGamepadAxis(_awaitingAction, (int)motion.Axis, Math.Sign(motion.AxisValue));
                FinishRemap(status);
                return;
            }
        }

        // UIUX-005: the pause action is owned by PauseMenuUi, which stacks
        // this settings panel on top of the pause shell and closes it again.
        if (_screen.Visible && inputEvent.IsActionPressed("ui_cancel"))
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private bool TryGamepadRemap(InputEvent input, out string status)
    {
        // A held axis sends repeated motion events. Keep one gesture and let
        // Apply confirm the overlap instead of mistaking drift for consent.
        var conflicts = InputBindingService.RemappableActions.Where(action =>
            action != _awaitingAction && input.IsAction(action, exactMatch: true)).ToArray();
        status = conflicts.Length == 0 ? "Нажмите «Применить», чтобы сохранить управление."
            : $"Совпадение с «{ActionLabels[conflicts[0]]}». «Применить» сохранит оба действия.";
        return !RejectBlockingOverlap(conflicts);
    }

    public void Open(FirstPersonController player)
    {
        _player = player;
        var settings = player.CaptureSettings();
        _bindingsBeforeOpen = settings.InputBindings.ToArray();
        _fov.Value = settings.FieldOfView;
        _sensitivity.Value = settings.MouseSensitivity;
        _headBob.ButtonPressed = settings.HeadBob;
        _reducedMotion.ButtonPressed = settings.Accessibility.ReducedMotion;
        _highContrast.ButtonPressed = settings.Accessibility.HighContrast;
        _textScale.Value = settings.Accessibility.TextScale;
        _subtitles.ButtonPressed = settings.Accessibility.Subtitles;
        _audioDescriptions.ButtonPressed = settings.Accessibility.AudioDescriptions;
        _graphics.Selected = settings.GraphicsPreset switch
        {
            "low" => 0,
            "high" => 2,
            _ => 1
        };
        _tatarLanguageLevel.Select(TatarLanguageSelection(settings.TatarLanguageLevel));
        _status.Text = "Громкость меняется сразу. «Применить» сохраняет остальные настройки.";
        RefreshBindingLabels();
        _screen.Visible = true;
        UrmanUiTheme.PlayOpen(_panel, settings.Accessibility.ReducedMotion);
        RefreshSaveLoadAvailability();
        // UIUX-006: keyboard/gamepad entry lands on the first control so the
        // whole panel is reachable without a mouse.
        _fov.GrabFocus();
        player.SetModalOpen(true);
    }

    private async void SaveQuickSlot()
    {
        if (_saveLoadInProgress)
        {
            return;
        }

        var bridge = FindRuntimeBridge();
        if (bridge is null)
        {
            _status.Text = "Не удалось сохранить игру.";
            RefreshSaveLoadAvailability();
            return;
        }

        SetSaveLoadBusy(true);
        try
        {
            _status.Text = await bridge.SaveSlotAsync("quick")
                ? "Игра сохранена."
                : "Не удалось сохранить игру.";
        }
        finally
        {
            SetSaveLoadBusy(false);
        }
    }

    private async void LoadQuickSlot()
    {
        if (_saveLoadInProgress)
        {
            return;
        }

        var bridge = FindRuntimeBridge();
        if (bridge is null)
        {
            _status.Text = "Не удалось загрузить игру.";
            RefreshSaveLoadAvailability();
            return;
        }

        SetSaveLoadBusy(true);
        try
        {
            if (await bridge.LoadSlotAsync("quick"))
            {
                _bindingsBeforeOpen = InputBindingService.Capture();
                Close();
            }
            else
            {
                _status.Text = "Не удалось загрузить игру.";
            }
        }
        finally
        {
            SetSaveLoadBusy(false);
        }
    }

    private void Apply()
    {
        if (_player is null || IsAwaitingRemap)
        {
            return;
        }

        var current = _player.CaptureSettings();
        var graphicsPreset = _graphics.Selected switch
        {
            0 => "low",
            2 => "high",
            _ => "medium"
        };
        _player.ApplySettings(new GameSettingsSnapshot(
            _fov.Value,
            _sensitivity.Value,
            current.MotionBlur,
            _headBob.ButtonPressed,
            graphicsPreset,
            current.InputDevice,
            InputBindingService.Capture())
        {
            Accessibility = new AccessibilitySettingsSnapshot(
                ReducedMotion: _reducedMotion.ButtonPressed,
                HighContrast: _highContrast.ButtonPressed,
                TextScale: _textScale.Value,
                Subtitles: _subtitles.ButtonPressed,
                AudioDescriptions: _audioDescriptions.ButtonPressed),
            TatarLanguageLevel = TatarLanguageLevelForSelection(_tatarLanguageLevel.Selected)
        });
        _bindingsBeforeOpen = InputBindingService.Capture();
        _status.Text = "Настройки применены.";
    }

    public void Close()
    {
        _awaitingAction = null;
        _pendingConflictKey = null;
        _screen.Visible = false;
        if (_bindingsBeforeOpen is not null)
        {
            InputBindingService.Apply(_bindingsBeforeOpen);
            _bindingsBeforeOpen = null;
        }
        var mainMenu = GetTree().GetFirstNodeInGroup("main_menu") as MainMenuUi;
        var pauseMenu = GetTree().GetFirstNodeInGroup("pause_menu") as PauseMenuUi;
        var keepModal = mainMenu is { IsDismissed: false } || pauseMenu is { IsOpen: true };
        _player?.SetModalOpen(keepModal);
        if (keepModal)
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
            if (pauseMenu is { IsOpen: true })
            {
                pauseMenu.RefreshShortcutHints();
                pauseMenu.SettingsButton?.GrabFocus();
            }
            else if (mainMenu is { IsDismissed: false }) mainMenu.SettingsButton?.GrabFocus();
        }
        _player = null;
    }

    private FirstPersonController? FindPlayer() =>
        GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;

    private RuntimeBridge? FindRuntimeBridge() =>
        GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;

    private void SetSaveLoadBusy(bool busy)
    {
        _saveLoadInProgress = busy;
        RefreshSaveLoadAvailability();
    }

    private void RefreshSaveLoadAvailability()
    {
        var inMainMenu = MainMenuUi.AnyUndismissed(GetTree());
        _save.Visible = _load.Visible = !inMainMenu;
        _apply.Disabled = IsAwaitingRemap;
        _save.Disabled = inMainMenu || _saveLoadInProgress || IsAwaitingRemap;
        _load.Disabled = _save.Disabled || FindRuntimeBridge()?.IsSlotAvailable("quick") != true;
    }

    private void BuildBindingRows()
    {
        static Label Cell(string text, bool action = false)
        {
            var label = new Label
            {
                Text = text,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                HorizontalAlignment = action ? HorizontalAlignment.Left : HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(action ? 245 : 0, 0),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            label.AddThemeFontSizeOverride("font_size", UrmanUiTheme.Size.Button);
            return label;
        }

        var header = new HBoxContainer { Name = "BindingHeader" };
        header.AddChild(Cell("Действие", action: true));
        var headings = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        headings.AddChild(Cell("Клавиатура"));
        headings.AddChild(Cell("Геймпад"));
        header.AddChild(headings);
        _bindings.AddChild(header);

        foreach (var action in InputBindingService.RemappableActions)
        {
            var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, 44) };
            row.AddChild(Cell(ActionLabels[action], action: true));
            // Both devices share one remap action and one focus stop. The
            // container lets wrapped key names grow the button at large scales.
            var target = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var button = new Button
            {
                CustomMinimumSize = new Vector2(210, 44),
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            button.Pressed += () => BeginRemap(action);
            target.AddChild(button);
            var devices = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            var key = Cell(string.Empty);
            var pad = Cell(string.Empty);
            devices.AddChild(key);
            devices.AddChild(pad);
            target.AddChild(devices);
            row.AddChild(target);
            _bindings.AddChild(row);
            _bindingButtons.Add(action, (button, devices, key, pad));
        }

        var restoreButton = new Button
        {
            Text = "Сбросить управление",
            CustomMinimumSize = new Vector2(210, 44)
        };
        restoreButton.Pressed += () =>
        {
            InputBindingService.RestoreDefaults();
            FinishRemap("Управление сброшено к значениям по умолчанию.");
        };
        _bindings.AddChild(restoreButton);

        RefreshBindingLabels();
    }

    private void BuildTatarLanguageRow()
    {
        var body = GetNode<VBoxContainer>("Screen/Panel/Layout/BodyScroll/Body");
        var row = new HBoxContainer
        {
            Name = "TatarLanguageLevelRow",
            CustomMinimumSize = new Vector2(0, 44)
        };
        row.AddChild(new Label
        {
            Name = "Label",
            Text = "Начальный татарский",
            CustomMinimumSize = new Vector2(220, 0)
        });
        _tatarLanguageLevel = new OptionButton
        {
            Name = "TatarLanguageLevel",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            FocusMode = Control.FocusModeEnum.All,
            TooltipText = "Уровень вступит в силу в новой игре."
        };
        _tatarLanguageLevel.AddItem("Не знаю", 0);
        _tatarLanguageLevel.AddItem("Немного знаю", 1);
        _tatarLanguageLevel.AddItem("Свободно", 2);
        row.AddChild(_tatarLanguageLevel);
        body.AddChild(row);
        body.MoveChild(row, body.GetNode<Label>("BindingsTitle").GetIndex());
    }

    private static int TatarLanguageSelection(string? level) => level?.Trim().ToLowerInvariant() switch
    {
        "some" => 1,
        "fluent" => 2,
        _ => 0
    };

    private static string TatarLanguageLevelForSelection(int selected) => selected switch
    {
        1 => "some",
        2 => "fluent",
        _ => "none"
    };

    /// <summary>UIUX-008: the binding button handler; public so tests and
    /// future UI hosts drive the same production remap entry.</summary>
    public void BeginRemap(string action)
    {
        if (IsAwaitingRemap) RefreshBindingLabels();
        _pendingConflictKey = null;
        _awaitingAction = action;
        RefreshSaveLoadAvailability();
        var row = _bindingButtons[action];
        row.Devices.Hide();
        row.Button.Text = "Жду ввода…";
        row.Button.AccessibilityName = $"{ActionLabels[action]}. Жду ввода.";
        _status.Text = "Выберите клавишу, кнопку или направление стика. Esc — отмена.";
    }

    private void FinishRemap(string status)
    {
        _awaitingAction = null;
        _pendingConflictKey = null;
        RefreshBindingLabels();
        RefreshSaveLoadAvailability();
        _status.Text = status;
    }

    private void RefreshBindingLabels()
    {
        foreach (var binding in InputBindingService.Capture())
        {
            var row = _bindingButtons[binding.Action];
            row.Button.Text = string.Empty;
            var physicalKey = (Key)binding.KeyboardPhysicalKeycode;
            row.Key.Text = physicalKey switch
            {
                Key.Left => "←", Key.Right => "→", Key.Up => "↑", Key.Down => "↓",
                Key.Space => "Пробел", Key.Escape => "Esc",
                _ => OS.GetKeycodeString(physicalKey)
            };
            row.Pad.Text = binding.GamepadButton is null && binding.GamepadAxis is null
                ? "—" : InputBindingService.ActionHint(binding.Action, true).Trim('[', ']');
            row.Button.AccessibilityName = $"{ActionLabels[binding.Action]}. Клавиатура {row.Key.Text}. Геймпад {row.Pad.Text}.";
            row.Devices.Show();
        }
    }
}
