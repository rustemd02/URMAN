using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

public partial class DialogueUi : CanvasLayer, IAccessibilitySettingsTarget
{
    private Control _screen = null!;
    private Control _panel = null!;
    private Label _speaker = null!;
    private RichTextLabel _line = null!;
    private VocabularyMargin _words = null!;
    private VBoxContainer _choices = null!;
    private Button _continue = null!;
    private TextureRect? _familyEvidence;
    private RuntimeBridge? _bridge;
    private CompiledDialogueContent? _dialogue;
    private CompiledDialogueNodeContent? _node;
    private object? _dialogueSessionIdentity;
    private long _openingRevision;
    private bool _choicePending;
    private Viewport? _refitViewport;
    private AccessibilitySettingsSnapshot _accessibility = AccessibilitySettingsSnapshot.Default;

    public bool IsOpen => _screen.Visible;
    public string? CurrentDialogueId => IsOpen && _node is not null
        && _dialogueSessionIdentity is { } session
        && ReferenceEquals(session, _bridge?.SessionIdentity)
        ? _dialogue?.Id
        : null;
    public string? CurrentSpeakerRole => CurrentDialogueId is not null ? _node?.SpeakerRole : null;
    public string? CurrentNodeId => CurrentDialogueId is not null ? _node?.Id : null;

    private VillageExpression? _speakingFace;
    private void EndLine()
    {
        if (IsInstanceValid(_speakingFace)) _speakingFace!.EndLine();
        _speakingFace = null;
    }

    /// <summary>Raised after the runtime accepted a dialogue answer (dialogue id, choice id).</summary>
    internal static event Action<string, string>? ChoiceAccepted;

    internal void CloseIfDialogue(string id)
    {
        if (_dialogue?.Id == id) Close();
    }

    private AudioStreamPlayer? _foley;

    public override void _EnterTree() => BindRefitSignals();

    public override void _ExitTree()
    {
        EndLine();
        _openingRevision++;
        _choicePending = false;
        _words?.Clear();
        UnbindRefitSignals();
    }

    public override void _Ready()
    {
        AddToGroup("dialogue_ui");
        _foley = UiFoley.Attach(this);
        AddToGroup(AccessibilityPresentation.TargetGroup);
        _screen = GetNode<Control>("Screen");
        _panel = GetNode<Control>("Screen/Panel");
        _speaker = GetNode<Label>("Screen/Panel/Layout/Speaker");
        _line = GetNode<RichTextLabel>("Screen/Panel/Layout/Line");
        _choices = GetNode<VBoxContainer>("Screen/Panel/Layout/Choices");
        _continue = GetNode<Button>("Screen/Panel/Layout/Continue");
        _words = new VocabularyMargin(_line, paper: false);
        // «Проявка»: the speaker's name is a strip of paper stuck on a little crooked.
        _speaker.RotationDegrees = -1.6f;
        _continue.Pressed += Close;
        _continue.MouseEntered += () =>
        {
            if (_screen.Visible && _continue.IsVisibleInTree() && !_continue.HasFocus()) _continue.GrabFocus();
        };
        BindRefitSignals();
        if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
        {
            ApplyAccessibilitySettings(player.Accessibility);
        }
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        _accessibility = settings;
        AccessibilityPresentation.ApplyToControl(_panel, settings);
        RefitToViewport();
    }

    private void RefitToViewport()
    {
        if (!IsInsideTree() || _panel is null || _line is null || _choices is null)
        {
            return;
        }

        var viewport = _panel.GetViewportRect().Size;
        var scale = Mathf.Clamp((float)_accessibility.TextScale, 0.8f, 1.6f);
        var width = Mathf.Max(1f, Mathf.Min(viewport.X - 48f, 860f * scale));
        // Grow only as far as this line and its actions need. Long replies
        // retain the existing scrollable text area and bounded panel height.
        var extraChoicesHeight = Mathf.Max(0, _choices.GetChildCount() - 3) * (44f * scale + 8f);
        var maximumHeight = Mathf.Max(1f, Mathf.Min(viewport.Y - 96f, 400f + 160f * (scale - 1f) + extraChoicesHeight));
        var height = Mathf.Min(maximumHeight, _panel.GetCombinedMinimumSize().Y + _line.GetContentHeight());
        _panel.AnchorLeft = _panel.AnchorRight = .5f;
        _panel.AnchorTop = _panel.AnchorBottom = 1f;
        _panel.OffsetLeft = -width * .5f;
        _panel.OffsetRight = width * .5f;
        _panel.OffsetTop = -height - 48f;
        _panel.OffsetBottom = -48f;
        if (_familyEvidence is { Texture: not null } print)
        {
            // Leave the speaker's face clear, even when the choices wrap.
            var sideRoom = (viewport.X - width) * .5f - 48f;
            var beside = sideRoom >= 220f;
            var room = Mathf.Max(0f, viewport.Y - (beside ? 72f : height + 84f));
            var aspect = print.Texture.GetSize().Aspect();
            var w = Mathf.Min(Mathf.Min(beside ? sideRoom : viewport.X * .29f, 425f), room * aspect);
            print.Visible = w >= 112f;
            print.Size = new(w, w / aspect);
            print.Position = beside
                ? new((viewport.X - width) * .5f - w - 24f, viewport.Y - 48f - print.Size.Y)
                : new(24f, viewport.Y - height - 62f - print.Size.Y);
        }
    }

    private void BindRefitSignals()
    {
        if (!IsInsideTree() || _panel is null || _line is null || _refitViewport is not null)
        {
            return;
        }

        _refitViewport = GetViewport();
        _refitViewport.SizeChanged += RefitToViewport;
        _panel.MinimumSizeChanged += RefitToViewport;
        _line.Resized += RefitToViewport;
    }

    private void UnbindRefitSignals()
    {
        if (_refitViewport is null)
        {
            return;
        }

        _refitViewport.SizeChanged -= RefitToViewport;
        if (_panel is not null) _panel.MinimumSizeChanged -= RefitToViewport;
        if (_line is not null) _line.Resized -= RefitToViewport;
        _refitViewport = null;
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (!_screen.Visible)
        {
            return;
        }

        if (inputEvent.IsActionPressed("ui_cancel"))
        {
            if (!_words.Collapse()) Close();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (!_choicePending && _choices.Visible && !_continue.Visible
            && inputEvent is InputEventKey { Pressed: true, Echo: false, CtrlPressed: false,
                AltPressed: false, MetaPressed: false, ShiftPressed: false } key)
        {
            var index = (int)key.Keycode - (int)Key.Key1;
            if (index >= 0 && index < 9 && index < _choices.GetChildCount()
                && _choices.GetChild(index) is Button { Disabled: false } reply && reply.IsVisibleInTree())
            {
                GetViewport().SetInputAsHandled();
                reply.EmitSignal(Button.SignalName.Pressed);
                return;
            }
        }

        if (inputEvent.IsActionPressed("interact")
            && inputEvent is not InputEventKey { Echo: true })
        {
            if (!_choicePending && _words.ActivateFocused())
            {
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_continue.Visible && !_continue.Disabled)
            {
                // The save-retry screen offers both a choice and Continue.
                // Respect focus instead of closing it when Retry is selected.
                var action = GetViewport().GuiGetFocusOwner() is Button { Disabled: false } focused
                    && focused.GetParent() == _choices ? focused : _continue;
                action.EmitSignal(Button.SignalName.Pressed);
            }

            GetViewport().SetInputAsHandled();
        }
    }

    public async void Open(RuntimeBridge bridge, string dialogueId)
    {
        if (bridge.SessionIdentity is not { } session) return;
        var dialogue = bridge.RequireDialogue(dialogueId);
        EndLine();
        var revision = ++_openingRevision;
        ClearFamilyEvidence();
        _words.Clear();
        _choicePending = false;
        _bridge = bridge;
        _dialogueSessionIdentity = session;
        _dialogue = dialogue;
        _node = null;
        ClearChoices();
        _speaker.Text = string.Empty;
        _line.Text = "…";
        _continue.Visible = false;
        _continue.Disabled = false;
        UiFoley.Play(_foley, "ui_click");
        _screen.Visible = true;
        UrmanUiTheme.PlayOpen(_panel, _accessibility.ReducedMotion);
        SetPlayerModal(true);
        try
        {
            if (await ShowNodeAsync(bridge.ResolveDialogueStartNodeId(dialogue), applyEffects: true, revision)
                || !OwnsOpening(revision, bridge, session)) return;
            ShowUnavailableLine("Айдару пока нечем продолжить этот разговор.");
        }
        catch (Exception error)
        {
            GD.PushWarning($"Dialogue opening failed: {error.Message}");
            if (OwnsOpening(revision, bridge, session))
                ShowUnavailableLine("Не удалось открыть разговор. Закройте окно и попробуйте ещё раз.");
        }
    }

    private bool IsCurrentSession(RuntimeBridge bridge, object session) =>
        IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion()
        && IsInstanceValid(bridge) && bridge.IsInsideTree() && !bridge.IsQueuedForDeletion()
        && ReferenceEquals(session, bridge.SessionIdentity);

    private bool OwnsOpening(long revision, RuntimeBridge bridge, object session) =>
        IsCurrentSession(bridge, session) && revision == _openingRevision && _screen.Visible
        && ReferenceEquals(bridge, _bridge) && ReferenceEquals(session, _dialogueSessionIdentity);

    private void ShowUnavailableLine(string text)
    {
        _words.Clear();
        EndLine();
        _speaker.Text = "…";
        _line.Text = text;
        ClearChoices();
        _continue.Visible = true;
        RefitToViewport();
        _continue.GrabFocus();
    }

    private async Task<bool> ShowNodeAsync(string nodeId, bool applyEffects, long revision)
    {
        if (_bridge is not { } bridge || _dialogue is not { } dialogue
            || _dialogueSessionIdentity is not { } session || !OwnsOpening(revision, bridge, session)
            || !dialogue.Nodes.TryGetValue(nodeId, out var node)) return false;

        if (!bridge.EvaluateConditions(node.Conditions)
            || applyEffects && !await bridge.EnterDialogueNodeAsync(dialogue.Id, node.Id)
            || !OwnsOpening(revision, bridge, session)) return false;

        _node = node;
        EndLine();
        var showForestPrint = dialogue.Id == "urman.fullgame:dialogue/pw-first-world-home" &&
            node.Id.StartsWith("forest-return", StringComparison.Ordinal) && bridge.HasForestFieldPrint;
        var showWaterPrint = dialogue.Id == "urman.fullgame:dialogue/pw-water-photo-permission"
            && bridge.PhotoWorldFactObserved("water_photo_found");
        if (showForestPrint || showWaterPrint)
        {
            if (_familyEvidence is null)
            {
                _familyEvidence = new TextureRect { Name = "AidarsForestPrint", MouseFilter = Control.MouseFilterEnum.Ignore,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
                _screen.AddChild(_familyEvidence);
            }
            _familyEvidence.Texture ??= showWaterPrint
                ? JournalUi.PhotoBookFrontTexture("P-WATER") : bridge.DevelopForestFieldPrint();
            _familyEvidence.Visible = _familyEvidence.Texture is not null;
        }
        else ClearFamilyEvidence();
        _speaker.Text = SpeakerName(node.SpeakerRole);
        _line.Text = showForestPrint && node.Id == "forest-return-school-copy"
            ? "Ну как, школьный снимок помог? А это ты сам снял? Дай-ка сюда, к свету."
            : bridge.ResolveText(node.TextId);
        var language = bridge.TatarLanguageLevel;
        var duration = PrologueVoice.PlayText(this, node.TextId, language);
        _speakingFace = VillageExpression.BeginLine(GetTree(), node.SpeakerRole, node.TextId, _line.Text, duration);
        _ = _words.BindAsync(bridge, _line.Text, node.TextId, duration > 0 ? () =>
        {
            if (!_choicePending && OwnsOpening(revision, bridge, session) && ReferenceEquals(node, _node))
                PrologueVoice.PlayText(this, node.TextId, language);
        } : null);
        ClearChoices();
        foreach (var choice in node.Choices.Where(choice => bridge.EvaluateConditions(choice.Conditions)))
        {
            var button = new Button
            {
                Text = ChoiceText(bridge, choice.TextId),
                ThemeTypeVariation = UrmanUiTheme.ChoiceButton,
                Alignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            button.Pressed += () => Choose(choice);
            // A keyboard-focused answer and a mouse-hovered answer must never
            // read as two active choices: the shared theme draws focus as the
            // hover plate, so hover has to claim the single focus slot.
            button.MouseEntered += () =>
            {
                if (_screen.Visible && button.IsVisibleInTree() && !button.HasFocus()) button.GrabFocus();
            };
            _choices.AddChild(button);
            // Put the shortcut in the sheet's 40px margin. The authored answer
            // remains the button's entire text for wrapping and narration.
            var number = _choices.GetChildCount();
            if (number <= 9)
            {
                var key = new Label
                {
                    Name = "Key", Text = number.ToString(), ThemeTypeVariation = UrmanUiTheme.Hint,
                    MouseFilter = Control.MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center, AnchorBottom = 1, OffsetLeft = -30, OffsetRight = -2
                };
                button.AddChild(key);
            }
        }
        _choices.Visible = _choices.GetChildCount() > 0;
        _continue.Visible = !_choices.Visible;
        AccessibilityPresentation.ApplyToControl(_panel, _accessibility);
        RefitToViewport();

        (_choices.GetChildCount() > 0 ? (Control)_choices.GetChild(0) : _continue).GrabFocus();
        return true;
    }

    private static string ChoiceText(RuntimeBridge bridge, string textId)
    {
        // The ride and the last question in the forest are optional. The
        // released strap alone says nothing about where Shurale was standing.
        bool HeardMansur() => YardMechanism.Flag(bridge.SelectWorldProps(), Act1DemoRoot.MansurForestClue, "heard");
        return textId switch
        {
            "urman.fullgame:text/pw-choice-arrival-book-request" when HeardMansur() =>
                "Здравствуй, әби. Бабай опять со своим Суперорганизмом… Давай с той, где берёза?",
            "urman.fullgame:text/pw-choice-home-forest-print-memory" when HeardMansur() =>
                "Бабай сказал, с дороги только конец жерди видно. А тут, гляди, әби…",
            "urman.fullgame:text/pw-choice-first-world-home-forest-discovery" =>
                "У поворота ремень сумки зацепился за корень. Шурале приподнял ветку, а я снял ремень."
                + (bridge.AskedShuraleAboutPhotographer ? " Говорит, стоял за спиной у фотографа." : ""),
            _ => bridge.ResolveText(textId)
        };
    }

    private async void Choose(CompiledDialogueChoiceContent choice)
    {
        if (_choicePending || _bridge is not { } bridge || _dialogue is not { } dialogue
            || _node is not { } sourceNode || _dialogueSessionIdentity is not { } session) return;
        var revision = _openingRevision;
        if (!OwnsOpening(revision, bridge, session)) return;
        _choicePending = true;
        SetChoicesPending(true);
        try
        {
            var outcome = await bridge.ChooseDialogueWithCheckpointAsync(dialogue.Id, sourceNode.Id, choice.Id);
            if (outcome == RuntimeBridge.DialogueChoiceOutcome.Rejected) return;
            // The answer can commit after Esc; its event belongs to that runtime session.
            if (!IsCurrentSession(bridge, session)) return;
            ChoiceAccepted?.Invoke(dialogue.Id, choice.Id);
            if (!OwnsOpening(revision, bridge, session)) return;
            if (choice.NextNodeId is { } nextNode)
                await ShowNodeAsync(nextNode, applyEffects: false, revision);
            else if (outcome == RuntimeBridge.DialogueChoiceOutcome.CheckpointFailed)
                ShowCheckpointRetry(bridge, session, revision);
            else Close();
        }
        catch (Exception error)
        {
            GD.PushWarning($"Dialogue answer failed: {error.Message}");
            if (OwnsOpening(revision, bridge, session))
                ShowUnavailableLine("Не удалось продолжить разговор. Закройте окно и попробуйте ещё раз.");
        }
        finally
        {
            if (OwnsOpening(revision, bridge, session))
            {
                _choicePending = false;
                SetChoicesPending(false);
                if (_choices.Visible && _choices.GetChildCount() > 0)
                    ((Control)_choices.GetChild(0)).GrabFocus();
                else if (_continue.Visible) _continue.GrabFocus();
            }
        }
    }

    private void ShowCheckpointRetry(RuntimeBridge bridge, object session, long revision)
    {
        ShowUnavailableLine("Разговор завершён, но автосохранение не удалось. Повторите сохранение или продолжите игру.");
        var retry = new Button
        {
            Text = "Повторить сохранение",
            ThemeTypeVariation = UrmanUiTheme.ChoiceButton,
            Alignment = HorizontalAlignment.Left,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        retry.Pressed += async () =>
        {
            if (_choicePending || !OwnsOpening(revision, bridge, session)) return;
            _choicePending = true;
            SetChoicesPending(true);
            try
            {
                if (await bridge.SaveCheckpointAsync(force: true) && OwnsOpening(revision, bridge, session)) Close();
            }
            catch (Exception error)
            {
                GD.PushWarning($"Dialogue checkpoint retry failed: {error.Message}");
            }
            finally
            {
                if (OwnsOpening(revision, bridge, session))
                {
                    _choicePending = false;
                    SetChoicesPending(false);
                    retry.GrabFocus();
                }
            }
        };
        _choices.AddChild(retry);
        _choices.Visible = true;
        RefitToViewport();
    }

    private void SetChoicesPending(bool pending)
    {
        foreach (var child in _choices.GetChildren())
            if (child is Button button) button.Disabled = pending;
        _continue.Disabled = pending;
    }

    private void ClearChoices()
    {
        _choices.Visible = false;
        foreach (var child in _choices.GetChildren())
        {
            _choices.RemoveChild(child);
            child.QueueFree();
        }
    }

    private void Close()
    {
        EndLine();
        _openingRevision++;
        _choicePending = false;
        _words.Clear();
        PrologueVoice.Stop();
        UiFoley.Play(_foley, "ui_click");
        _screen.Visible = false;
        ClearFamilyEvidence();
        _bridge = null;
        _dialogue = null;
        _node = null;
        _dialogueSessionIdentity = null;
        SetPlayerModal(false);
    }

    private void ClearFamilyEvidence()
    {
        if (_familyEvidence is not { } print) return;
        print.Visible = false;
        print.Texture = null;
    }

    private void SetPlayerModal(bool open)
    {
        if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
        {
            player.SetModalOpen(open);
        }
    }

    internal static string SpeakerName(string role) => role switch
    {
        "aidar" => "АЙДАР",
        "gulsina" => "ӘБИ ГӨЛСИНӘ",
        "mansur" => "БАБАЙ МАНСУР",
        "alsu" => "АЛСУ",
        "naila" => "НАИЛЯ",
        "rinat" => "РИНАТ",
        "timur" or "timur-hazrat" => "ТИМУР ХӘЗРӘТ",
        "razilya" => "РАЗИЛЯ",
        "school_staff" => "СОТРУДНИЦА ШКОЛЫ",
        "shurale" => "Шурале",
        "tamara" => "ТАМАРА ГЕННАДЬЕВНА",
        _ => role.ToUpperInvariant()
    };
}
