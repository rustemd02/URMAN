using Godot;
using Urman.Core.Narrative;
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
    private Label? _continueKey;
    private TextureRect? _familyEvidence;
    private Tween? _printHandoff;
    private Vector2? _receivedPrintOffset;
    private Camera3D? _familyView;
    private FirstPersonController? _familyViewer;
    private const string AlsuPrint = PhotoBankApproachPresence.AlsuBeforeW04DialogueId;
    private const string AlsuReturn = PhotoBankApproachPresence.AlsuLeafDialogueId;
    private const string ArrivalTea = "urman.fullgame:dialogue/pw-arrival-tea";
    private const string MansurFilm = "urman.fullgame:dialogue/pw-mansur-film";
    private const string PhotographerAuthor = "urman.fullgame:dialogue/pw-gulsina-author";
    private const string WindowMark = "urman.fullgame:dialogue/pw-house-note-comparison";
    private const string FamilyEpilogue = "urman.fullgame:dialogue/pw-home-epilogue";
    private const string HomeForestPrintDialogue = "urman.fullgame:dialogue/pw-home-forest-print";
    private const string WaterPermissionDialogue = "urman.fullgame:dialogue/pw-water-photo-permission";
    private const string YardPermissionDialogue = "urman.fullgame:dialogue/pw-house-photo-permission";
    private const string PrintPermissionDialogue = "urman.fullgame:dialogue/pw-common-file-permission";
    private const string ShuraleInstructions = "urman.fullgame:dialogue/pw-forest-shurale-d06";
    private const string ShuraleAnswer = RuntimeBridge.ShuraleAnswerDialogue;
    private Panel? _waterPaper;
    private AtlasTexture? _waterDetail;
    private Tween? _waterFocus;
    private string _continueLabel = string.Empty;
    private RuntimeBridge? _bridge;
    private CompiledDialogueContent? _dialogue;
    private CompiledDialogueNodeContent? _node;
    private object? _dialogueSessionIdentity;
    private WeakReference<object>? _heardAuthorHearth;
    private long _openingRevision;
    private bool _choicePending;
    private bool _offerForestAlbum;
    private Action? _returnToDesk;
    private bool _continueAsReply;
    private StringName _continueThemeType = null!;
    private HorizontalAlignment _continueAlignment;
    private Control.SizeFlags _continueHorizontalFlags;
    private ulong _replyShownFrame;
    private ulong _acceptReplyAt;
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
    internal string? SpokenLine { get; private set; }

    private VillageExpression? _speakingFace;
    private void EndLine()
    {
        SpokenLine = null;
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
        _returnToDesk = null;
        EndFamilyView();
        EndLine();
        ClearFamilyEvidence();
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
        _continueThemeType = _continue.ThemeTypeVariation;
        _continueAlignment = _continue.Alignment;
        _continueHorizontalFlags = _continue.SizeFlagsHorizontal;
        _line.AddThemeFontSizeOverride("normal_font_size", 26);
        _continue.AddThemeFontSizeOverride("font_size", UrmanUiTheme.Size.WorldPrompt);
        _continueLabel = _continue.Text;
        _continueKey = new Label
        {
            Name = "Key", MouseFilter = Control.MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            AnchorTop = .5f, AnchorBottom = .5f, Visible = false
        };
        _continueKey.AddThemeFontOverride("font", UrmanUiTheme.BodyBoldFont);
        _continueKey.AddThemeFontSizeOverride("font_size", UrmanUiTheme.Size.Button);
        _continueKey.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        _continue.AddChild(_continueKey);
        _words = new VocabularyMargin(_line, paper: false);
        // «Проявка»: the speaker's name is a strip of paper stuck on a little crooked.
        _speaker.RotationDegrees = -1.6f;
        _continue.Pressed += ContinueDialogue;
        _continue.FocusEntered += () =>
        {
            if (_continueAsReply && _continueKey is { } key)
                RefreshReplyFocus(_continue, key, singleAnswer: true);
        };
        _continue.FocusExited += () =>
        {
            if (!_continueAsReply || _continueKey is not { } key) return;
            _continue.AddThemeStyleboxOverride("normal", ReplyBox("normal", key.OffsetRight + UrmanUiTheme.Space.M));
            RefreshReplyFocus(_continue, key, singleAnswer: true);
        };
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
        foreach (var reply in _choices.GetChildren().OfType<Button>())
            if (reply.GetNodeOrNull<Label>("Key") is { } key) FitReply(reply, key);
        if (_continueAsReply && _continueKey is { } continueKey)
            FitReply(_continue, continueKey, singleAnswer: true);
        RefitToViewport();
    }

    private string ReplyBinding()
    {
        var gamepad = (GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)?.CurrentInputDevice == "gamepad";
        // Navigation belongs to Godot first, and a stick axis cannot answer.
        // Offer the native accept button when the world binding cannot be used.
        var input = InputMap.ActionGetEvents("interact").FirstOrDefault(e =>
            gamepad ? e is InputEventJoypadButton : e is InputEventKey);
        // A saved physical keyboard binding may have no logical Keycode,
        // whereas Godot's built-in UI directions use logical keys.
        var navigationKey = input is InputEventKey key
            && (key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode)
                is Key.Left or Key.Right or Key.Up or Key.Down or Key.Tab or Key.Escape;
        var fallback = input is null || navigationKey || input.IsAction("ui_cancel") || input.IsAction("ui_focus_next")
            || input.IsAction("ui_focus_prev") || input.IsAction("ui_left") || input.IsAction("ui_right")
            || input.IsAction("ui_up") || input.IsAction("ui_down");
        var hint = InputBindingService.ActionHint(fallback ? "ui_accept" : "interact", gamepad);
        return hint == "[Space]" ? "Пробел" : hint.Trim('[', ']');
    }

    private StyleBox ReplyBox(string state, float inset)
    {
        // High contrast keeps the native plate and focus outline. Otherwise
        // mark the selected shortcut instead of underlining the full row.
        var source = UrmanUiTheme.For(_accessibility).GetStylebox(state, UrmanUiTheme.ChoiceButton);
        StyleBox box = _accessibility.HighContrast ? (StyleBox)source.Duplicate() : new StyleBoxEmpty
        {
            ContentMarginRight = source.ContentMarginRight, ContentMarginTop = source.ContentMarginTop,
            ContentMarginBottom = source.ContentMarginBottom
        };
        box.ContentMarginLeft = inset;
        return box;
    }

    private void FitReply(Button reply, Label key, bool singleAnswer = false)
    {
        var scale = Mathf.Clamp((float)_accessibility.TextScale, .8f, 1.6f);
        var number = reply.GetIndex() + 1;
        var choiceCount = singleAnswer ? 1 : _choices.GetChildCount();
        key.Text = choiceCount == 1 ? ReplyBinding() : number <= 9 ? number.ToString() : "›";
        var height = Mathf.Ceil(32 * scale);
        var width = UrmanUiTheme.BodyBoldFont.GetStringSize(key.Text, fontSize: key.GetThemeFontSize("font_size")).X;
        key.OffsetTop = -height * .5f;
        key.OffsetBottom = height * .5f;
        key.OffsetLeft = UrmanUiTheme.Space.S;
        key.OffsetRight = key.OffsetLeft + Mathf.Max(height, Mathf.Ceil(width + 12 * scale));
        var inset = key.OffsetRight + UrmanUiTheme.Space.M;
        foreach (var state in new[] { "normal", "hover", "focus", "pressed", "hover_pressed", "disabled" })
            reply.AddThemeStyleboxOverride(state, ReplyBox(state, inset));
        RefreshReplyFocus(reply, key, singleAnswer);
    }

    private void RefreshReplyFocus(Button reply, Label key, bool singleAnswer = false)
    {
        var active = reply.HasFocus() && !reply.Disabled;
        var palette = UrmanUiTheme.Colours(_accessibility);
        key.Visible = active || (!singleAnswer && _choices.GetChildCount() > 1 && reply.GetIndex() < 9);
        key.AddThemeColorOverride("font_color", active ? palette.InkRaised : palette.Text);
        var plate = UrmanUiTheme.PlateBox(active ? palette.Focus : Colors.Transparent, marginX: 0, marginY: 0);
        plate.SetCornerRadiusAll(UrmanUiTheme.Space.Xs);
        key.AddThemeStyleboxOverride("normal", plate);
    }

    private void SetContinueReplyStyle(bool enabled)
    {
        if (_continueKey is not { } key) return;
        _continueAsReply = enabled;
        if (enabled)
        {
            _continue.ThemeTypeVariation = UrmanUiTheme.ChoiceButton;
            _continue.Alignment = HorizontalAlignment.Left;
            _continue.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            FitReply(_continue, key, singleAnswer: true);
            return;
        }

        key.Visible = false;
        _continue.ThemeTypeVariation = _continueThemeType;
        _continue.Alignment = _continueAlignment;
        _continue.SizeFlagsHorizontal = _continueHorizontalFlags;
        foreach (var state in new[] { "normal", "hover", "focus", "pressed", "hover_pressed", "disabled" })
            _continue.RemoveThemeStyleboxOverride(state);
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
        var fixedHeight = _panel.GetCombinedMinimumSize().Y;
        var budget = Mathf.Max(400f + 160f * (scale - 1f) + extraChoicesHeight, fixedHeight + 68f * scale);
        var maximumHeight = Mathf.Max(1f, Mathf.Min(viewport.Y - 96f, budget));
        var height = Mathf.Min(maximumHeight, fixedHeight + _line.GetContentHeight());
        _panel.AnchorLeft = _panel.AnchorRight = .5f;
        _panel.AnchorTop = _panel.AnchorBottom = 1f;
        _panel.OffsetLeft = -width * .5f;
        _panel.OffsetRight = width * .5f;
        _panel.OffsetTop = -height - 48f;
        _panel.OffsetBottom = -48f;
        if (_familyEvidence is { Texture: not null } print)
        {
            if (_receivedPrintOffset is { } held)
            {
                print.Position = Vector2.Down * viewport.Y + held;
                return;
            }
            var usable = Mathf.Max(0f, viewport.Y - height - 144f);
            var familyReveal = (_dialogue?.Id is ArrivalTea or HomeForestPrintDialogue or PhotographerAuthor or FamilyEpilogue or AlsuPrint or AlsuReturn
                || (_dialogue?.Id == RuntimeBridge.FamilyReturnDialogue
                    && _node?.Id is ("forest-return-resolved" or "forest-return-school-copy" or "forest-return-caption")))
                && usable * print.Texture.GetSize().Aspect() >= 220f;
            if (_waterDetail is not null || familyReveal)
            {
                // Leave the middle of the view to Gulsina. Fit the entire
                // print above the actual reply panel, including wrapped answers.
                var paperAspect = (_waterDetail?.Atlas ?? print.Texture).GetSize().Aspect();
                var span = familyReveal && _familyView is null ? .29f : .35f;
                var widthOnScreen = Mathf.Min(Mathf.Min(viewport.X * span, 690f), usable * paperAspect);
                print.Visible = widthOnScreen >= 112f;
                print.Size = new(widthOnScreen, widthOnScreen / paperAspect);
                print.PivotOffset = print.Size * .5f;
                var lowestTop = viewport.Y - height - 98f - print.Size.Y;
                print.Position = new(viewport.X * .047f, Mathf.Min(viewport.Y * .205f, lowestTop));
                return;
            }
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

    // A quick double tap spans many frames on a fast machine. Ignore the
    // second press during the handoff, even if the answer already has focus.
    private bool ReplyAppearing => Time.GetTicksMsec() < _acceptReplyAt
        || Engine.GetProcessFrames() <= _replyShownFrame + (_choices.Visible && !_continue.Visible ? 1UL : 0UL);

    private void MarkReplyShown()
    {
        _replyShownFrame = Engine.GetProcessFrames();
        _acceptReplyAt = Time.GetTicksMsec() + 260;
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (_screen.Visible && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
        {
            // A focused GUI control may consume this before the player sees it.
            var previous = player.CurrentInputDevice;
            player.ObserveInputDevice(inputEvent);
            if (previous != player.CurrentInputDevice && _choices.GetChildCount() == 1
                && _choices.GetChild(0) is Button reply && reply.GetNodeOrNull<Label>("Key") is { } key)
                FitReply(reply, key);
            else if (previous != player.CurrentInputDevice && _continueAsReply && _continueKey is { } continueKey)
                FitReply(_continue, continueKey, singleAnswer: true);
        }
        // A/Enter/Space normally go straight to the focused Godot button,
        // before _UnhandledInput runs. Block only a press during the handoff.
        if (_screen.Visible && inputEvent.IsActionPressed("ui_accept", allowEcho: true)
            && (_choicePending || ReplyAppearing || inputEvent is InputEventKey { Echo: true }))
            GetViewport().SetInputAsHandled();
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (!_screen.Visible)
        {
            return;
        }

        if (inputEvent.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            if (_choicePending && _dialogue?.Id == ShuraleAnswer) return;
            if (!_words.Collapse()) Close();
            return;
        }

        if (_choices.Visible && !_continue.Visible
            && inputEvent is InputEventKey { Pressed: true, Echo: false, CtrlPressed: false,
                AltPressed: false, MetaPressed: false, ShiftPressed: false } key)
        {
            var index = (int)key.Keycode - (int)Key.Key1;
            if (index >= 0 && index < 9 && index < _choices.GetChildCount())
            {
                GetViewport().SetInputAsHandled();
                if (!_choicePending && !ReplyAppearing
                    && _choices.GetChild(index) is Button { Disabled: false } reply && reply.IsVisibleInTree())
                    reply.EmitSignal(Button.SignalName.Pressed);
                return;
            }
        }

        if (!inputEvent.IsActionPressed("interact")) return;
        // Consume before dispatch: the callback may synchronously close the
        // conversation or put a new answer under the same key. Clicks belong
        // to the button under the pointer, never to the last focused reply.
        GetViewport().SetInputAsHandled();
        if (_choicePending || ReplyAppearing
            || inputEvent is not (InputEventKey { Pressed: true, Echo: false } or InputEventJoypadButton { Pressed: true }))
            return;

        var focus = GetViewport().GuiGetFocusOwner();
        if (focus is null && _choices.Visible && !_continue.Visible && _choices.GetChildCount() == 1
            && _choices.GetChild(0) is Button { Disabled: false } only && only.IsVisibleInTree())
        {
            only.GrabFocus();
            return;
        }
        if (_words.ActivateFocused()) return;
        // ui_accept already has a native path to a focused reply. Keep the
        // existing unhandled Continue fallback for closing and save recovery.
        if (!_continue.Visible && inputEvent.IsActionPressed("ui_accept")) return;
        if (focus is Button { Disabled: false } focused && focused.IsVisibleInTree()
            && (focused.GetParent() == _choices || focused == _continue))
            focused.EmitSignal(Button.SignalName.Pressed);
        else if (focus is null && _continue.Visible && !_continue.Disabled && !_choices.Visible)
            _continue.EmitSignal(Button.SignalName.Pressed);
    }

    public void Open(RuntimeBridge bridge, string dialogueId) => OpenConversation(bridge, dialogueId, null);

    internal void OpenPrintPermission(RuntimeBridge bridge, Action returnToDesk) =>
        OpenConversation(bridge, PrintPermissionDialogue, returnToDesk);

    internal void AskShuraleAboutPrint(RuntimeBridge bridge) =>
        OpenConversation(bridge, ShuraleAnswer, null, returningToShurale: true);

    private async void OpenConversation(RuntimeBridge bridge, string dialogueId, Action? returnToDesk,
        bool returningToShurale = false)
    {
        if (bridge.SessionIdentity is not { } session) return;
        if (dialogueId == "urman.chapter1:dialogue/mansur_pc_request" && bridge.IsPhotoWorldsCampaign
            && JournalUi.CurrentPlayerMission(bridge)?.Id == "common-pc-access")
            dialogueId = MansurFilm;
        var dialogue = bridge.RequireDialogue(dialogueId);
        EndFamilyView();
        EndLine();
        var revision = ++_openingRevision;
        ClearFamilyEvidence();
        _words.Clear();
        _choicePending = false;
        _bridge = bridge;
        _dialogueSessionIdentity = session;
        _dialogue = dialogue;
        _returnToDesk = returnToDesk;
        _node = null;
        ClearChoices();
        _speaker.Text = string.Empty;
        _line.Text = "…";
        _continue.Visible = false;
        _continue.Disabled = false;
        if (dialogueId is not (AlsuPrint or AlsuReturn or ShuraleInstructions or ShuraleAnswer or ArrivalTea or HomeForestPrintDialogue or PhotographerAuthor or WindowMark or FamilyEpilogue)
            && !(dialogueId == RuntimeBridge.FamilyReturnDialogue && JournalUi.ForestHomeResultPending(bridge)))
            UiFoley.Play(_foley, dialogueId is WaterPermissionDialogue or YardPermissionDialogue ? "prints" : "ui_click");
        if (dialogueId is (WaterPermissionDialogue or YardPermissionDialogue) && _foley is not null) _foley.VolumeDb = -20f;
        _screen.Visible = true;
        UrmanUiTheme.PlayOpen(_panel, _accessibility.ReducedMotion);
        SetPlayerModal(true);
        try
        {
            var replay = returningToShurale && bridge.AskedShuraleAboutPhotographer;
            var start = replay ? "d07-03" : bridge.ResolveDialogueStartNodeId(dialogue);
            if (await ShowNodeAsync(start, applyEffects: !replay, revision, returningToShurale)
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

    private void ShowUnavailableLine(string text) => ShowClosingLine(text, null);

    private void ShowClosingLine(string text, string? speakerRole)
    {
        _words.Clear();
        EndLine();
        ClearFamilyEvidence();
        _speaker.Text = speakerRole is null ? "…" : SpeakerName(speakerRole);
        _line.Text = text;
        if (speakerRole is not null) SpokenLine = text;
        ClearChoices();
        MarkReplyShown();
        _continue.Visible = true;
        RefitToViewport();
        _continue.GrabFocus();
    }

    private async Task<bool> ShowNodeAsync(string nodeId, bool applyEffects, long revision, bool returningToShurale = false)
    {
        if (_bridge is not { } bridge || _dialogue is not { } dialogue
            || _dialogueSessionIdentity is not { } session || !OwnsOpening(revision, bridge, session)
            || !dialogue.Nodes.TryGetValue(nodeId, out var node)) return false;

        if (!bridge.EvaluateConditions(node.Conditions)
            || applyEffects && !await bridge.EnterDialogueNodeAsync(dialogue.Id, node.Id)
            || !OwnsOpening(revision, bridge, session)) return false;

        _node = node;
        EndLine();
        if (dialogue.Id == ArrivalTea && node.Id == "home-book-request") FrameFamilyReply(welcome: true);
        if (dialogue.Id is AlsuPrint or AlsuReturn) FrameAlsuReply();
        var hillPrint = dialogue.Id == AlsuReturn && node.Id == "witnessed" ? bridge.DevelopCommonHillPrint() : null;
        var schoolAfterForest = dialogue.Id == "urman.fullgame:dialogue/pw-school-copy"
            && bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "P-FOREST" && photo.WorldCompleted);
        var forestReturn = dialogue.Id == RuntimeBridge.FamilyReturnDialogue
            && node.Id.StartsWith("forest-return", StringComparison.Ordinal);
        if (forestReturn && node.Id == "forest-return-caption") FrameFamilyReply();
        var showForestPrint = forestReturn && bridge.HasForestFieldPrint;
        // A field photograph is optional. When Gulsina recognises the root,
        // both sides of the conversation need a print they can point to.
        var familyPhotoId = dialogue.Id switch
        {
            AlsuPrint when node.Id is "d17_02" or "d17_03" => "P-COMMON",
            PhotographerAuthor => "P-HOUSE",
            FamilyEpilogue => "S-NOW",
            HomeForestPrintDialogue => "P-FOREST",
            ShuraleAnswer when node.Id == "d07-03" => "P-FOREST",
            _ when forestReturn && !showForestPrint => "P-FOREST",
            _ => null
        };
        var familyPrint = familyPhotoId is null ? null
            : bridge.PhotoBookPhotos().FirstOrDefault(photo => photo.PhotoId == familyPhotoId);
        var waterReturn = dialogue.Id == RuntimeBridge.FamilyReturnDialogue
            && node.Id is "water-return" or "water-return-account";
        var worried = waterReturn && node.Id == "water-return-account" && bridge.MentionedRiverWoman;
        var noticedTideMark = waterReturn && bridge.PhotoWorldFactObserved("water_damp_print");
        var permission = dialogue.Id == WaterPermissionDialogue && bridge.PhotoWorldFactObserved("water_photo_found");
        var yardPrint = dialogue.Id == YardPermissionDialogue && bridge.PhotoWorldFactObserved("house_print_found")
            ? JournalUi.PhotoBookFrontTexture("P-HOUSE") : null;
        if (permission || yardPrint is not null || waterReturn) FrameFamilyReply();
        var alreadySeen = dialogue.Id == "urman.fullgame:dialogue/pw-water-place"
            && bridge.PhotoWorldFactObserved("water_photo_found");
        var showWaterPrint = waterReturn || permission || alreadySeen;
        var childhood = dialogue.Id == ArrivalTea && node.Id == "home-book-request";
        // Stay at the door with Gulsina. The print in her reply is the one
        // Aidar will open in the album, even before the handoff is saved.
        var firstForestPrint = dialogue.Id == ArrivalTea && node.Id is "home-book-turn" or "home-about-marat"
            ? JournalUi.PhotoBookFrontTexture("P-FOREST") : null;
        if (childhood || firstForestPrint is not null || familyPrint is not null || showForestPrint || showWaterPrint || hillPrint is not null || yardPrint is not null)
        {
            if (_familyEvidence is null)
            {
                _familyEvidence = new TextureRect { Name = "FamilyPrint", MouseFilter = Control.MouseFilterEnum.Ignore,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
                _screen.AddChild(_familyEvidence);
            }
            if (childhood)
                _familyEvidence.Texture = new AtlasTexture
                {
                    Atlas = ResourceLoader.Load<Texture2D>(ArrivalPersonalProps.ChildhoodPhotoPath),
                    Region = ArrivalPersonalProps.ChildhoodPrint, FilterClip = true
                };
            else if (firstForestPrint is not null) _familyEvidence.Texture = firstForestPrint;
            else if (hillPrint is not null) _familyEvidence.Texture = hillPrint;
            else if (yardPrint is not null)
                ShowPrintDetail(_familyEvidence, yardPrint, node.Id == "offer" ? "apple-tree" : node.Id);
            else if (showWaterPrint && JournalUi.PhotoBookFrontTexture("P-WATER") is { } original)
                ShowPrintDetail(_familyEvidence, original, worried ? "water-return" : node.Id, noticedTideMark);
            else if (dialogue.Id == ShuraleAnswer && familyPrint is not null
                && JournalUi.PhotoBookFrontTexture(bridge, familyPrint.PhotoId) is { } group)
            {
                ShowPrintDetail(_familyEvidence, group, node.Id);
                UiFoley.Play(_foley, "prints");
            }
            else if (familyPrint is not null)
                _familyEvidence.Texture = node.Id == "d01-03"
                    ? JournalUi.PhotoBookBackTexture(familyPrint) : JournalUi.PhotoBookFrontTexture(bridge, familyPrint.PhotoId);
            else
                _familyEvidence.Texture ??= showWaterPrint
                    ? JournalUi.PhotoBookFrontTexture("P-WATER") : bridge.DevelopForestFieldPrint();
            _familyEvidence.Material ??= WaterPrint.HeldPrint(waterReturn
                && bridge.PhotoBookPhotos().Any(p => p.PhotoId == "P-WATER" && p.HasTideMark));
            _familyEvidence.Visible = _familyEvidence.Texture is not null;
            if ((childhood || firstForestPrint is not null || forestReturn || dialogue.Id is HomeForestPrintDialogue or PhotographerAuthor or FamilyEpilogue or AlsuPrint or AlsuReturn) && _familyEvidence.Visible)
            {
                // Hold the same shot as Gulsina turns the inscription back to the forest.
                if (dialogue.Id is PhotographerAuthor or FamilyEpilogue || dialogue.Id == HomeForestPrintDialogue && node.Id is ("d01-03" or "d01-05"))
                    FrameFamilyReply();
                ShowPrintPaper(_familyEvidence);
                _familyEvidence.RotationDegrees = _accessibility.ReducedMotion ? 0f : -2f;
                if (firstForestPrint is not null) UiFoley.Play(_foley, "forest_turn");
                else if (childhood || forestReturn && _familyView is null || hillPrint is not null || dialogue.Id == AlsuPrint && node.Id == "d17_02")
                    UiFoley.Play(_foley, "prints");
                else if (node.Id == "d01-05") UiFoley.Play(_foley, "forest_turn");
            }
        }
        else ClearFamilyEvidence();
        _speaker.Text = dialogue.Id == ShuraleInstructions && node.Id == "d06-01" ? "Незнакомец"
            : _returnToDesk is null ? SpeakerName(node.SpeakerRole) : "Гөлсинә · снизу";
        _line.Text = node.Id switch
        {
            "d07-01" when returningToShurale => "Покажи-ка. Что там у тебя?",
            "d07-03" when returningToShurale => "За спиной у фотографа я стоял.",
            "d07-01" when dialogue.Id == ShuraleAnswer && bridge.OfferedToTakeStrap =>
                "Ловко ты. Даже шов цел.",
            "forest-return-caption" when showForestPrint =>
                "Вижу, улым. Ох, и правда он… А корень-то я знаю! Марат из леса снимал. Чуть не подписали «с дороги».",
            "witnessed" when hillPrint is not null =>
                "Ваш, конечно. Я крыльцо узнала. А листок видел? Я и снять не успела.",
            "permission" when _returnToDesk is not null =>
                "Он за фотоаппаратом, улым. Печатай. Только подпиши, что Марат снимал.",
            "d04-03" when schoolAfterForest =>
                "Похоже, на опушке за кладбищем. Видишь жердь у берёзы?",
            "d04-05" when schoolAfterForest =>
                "Держи. А наш пусть тут останется, в альбоме.",
            "home-book-turn" when dialogue.Id == ArrivalTea
                && YardMechanism.Flag(bridge.SelectWorldProps(), Act1DemoRoot.MansurForestClue, "heard") =>
                "Марат. Я уж хотела написать «с дороги», да засомневалась. Ты как думаешь, где он стоял?",
            "place" when alreadySeen =>
                "Нашёл снимок? Дай погляжу… Мы ведь с другой стороны к мосткам спускались. Видно там нашу тропку?",
            "d01-03" when familyPrint is { BackRead: true } =>
                "Маратов почерк. «У леса». Я всё думала, он потом допишет, где именно.",
            "forest-return-school-copy" when showForestPrint =>
                "Гляди, на школьном тот же корень. Ой, а это у тебя кто?",
            "forest-return-school-copy" when familyPrint is not null =>
                "На школьном и жердь видна. А на нашем что ты разглядел?",
            "forest-return" when dialogue.Id == RuntimeBridge.FamilyReturnDialogue
                && !bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "S-SCHOOL") =>
                "Дай-ка сюда, к свету. Как ты узнал это место?",
            "water-return-account" when worried =>
                "Женщину?.. Айдар, глянь на меня. Ты ведь за ней в воду не полез?",
            "water-return-account" when noticedTideMark =>
                "Дай-ка… И правда мокрый. Положи сюда, к печке. Ты, улым, на эти доски больше не ходи.",
            _ => bridge.ResolveText(node.TextId)
        };
        SpokenLine = _line.Text;
        var language = bridge.TatarLanguageLevel;
        var duration = PrologueVoice.PlayText(this, node.TextId, language);
        _speakingFace = VillageExpression.BeginLine(GetTree(), node.SpeakerRole, node.TextId, _line.Text, duration);
        _ = _words.BindAsync(bridge, _line.Text, node.TextId, duration > 0 ? () =>
        {
            if (!_choicePending && OwnsOpening(revision, bridge, session) && ReferenceEquals(node, _node))
                PrologueVoice.PlayText(this, node.TextId, language);
        } : null);
        ClearChoices();
        var replies = node.Choices.Where(choice => bridge.EvaluateConditions(choice.Conditions)).ToArray();
        var goUpstairs = dialogue.Id == MansurFilm && node.Id != "film";
        foreach (var choice in replies)
        {
            var button = new Button
            {
                Text = ChoiceText(bridge, choice.TextId, showForestPrint, schoolAfterForest),
                ThemeTypeVariation = UrmanUiTheme.ChoiceButton,
                Alignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(0, 44),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            button.AddThemeFontSizeOverride("font_size", UrmanUiTheme.Size.WorldPrompt);
            button.Pressed += () => Choose(choice);
            // A keyboard-focused answer and a mouse-hovered answer must never
            // read as two active choices: the shared theme draws focus as the
            // hover plate, so hover has to claim the single focus slot.
            button.MouseEntered += () =>
            {
                if (_screen.Visible && button.IsVisibleInTree() && !button.HasFocus()) button.GrabFocus();
            };
            _choices.AddChild(button);
            // Keep the entire row clickable, including the shortcut. Its
            // width is reserved separately from the authored, wrapping text.
            var key = new Label
            {
                Name = "Key", MouseFilter = Control.MouseFilterEnum.Ignore,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                AnchorTop = .5f, AnchorBottom = .5f
            };
            key.AddThemeFontOverride("font", UrmanUiTheme.BodyBoldFont);
            key.AddThemeFontSizeOverride("font_size", UrmanUiTheme.Size.Button);
            key.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
            button.AddChild(key);
            UrmanUiTheme.BindFocusAsHover(button);
            button.FocusEntered += () => RefreshReplyFocus(button, key);
            button.FocusExited += () =>
            {
                // BindFocusAsHover removes its temporary normal style here.
                button.AddThemeStyleboxOverride("normal", ReplyBox("normal", key.OffsetRight + UrmanUiTheme.Space.M));
                RefreshReplyFocus(button, key);
            };
        }
        _choices.Visible = _choices.GetChildCount() > 0;
        MarkReplyShown();
        var continueAsReply = goUpstairs || permission;
        _continue.Text = goUpstairs ? "Спасибо, бабай. Я наверх."
            : continueAsReply ? "Схожу, әби. Вернусь и расскажу." : _continueLabel;
        SetContinueReplyStyle(continueAsReply);
        _continue.Visible = !_choices.Visible;
        ApplyAccessibilitySettings(_accessibility);
        if ((worried || dialogue.Id == HomeForestPrintDialogue && node.Id == "d01-07")
            && _familyEvidence is { Visible: true } heldPrint)
            LowerFamilyPrint(heldPrint);

        (_choices.GetChildCount() > 0 ? (Control)_choices.GetChild(0) : _continue).GrabFocus();
        if (dialogue.Id == PhotographerAuthor && node.Id == "author" && OwnsOpening(revision, bridge, session)
            && !bridge.PhotoWorldFactObserved("golsina_author_conversation"))
            PlayAuthorHearth(session);
        return true;
    }

    private void PlayAuthorHearth(object session)
    {
        if (DisplayServer.GetName() == "headless"
            || (_heardAuthorHearth is { } previous && previous.TryGetTarget(out var heard) && ReferenceEquals(heard, session))
            || GetTree().GetFirstNodeInGroup("act1_connected_world") is not Act1ConnectedWorld world
            || world.GetZoneInstance("house_old_pc") is not { } room
            || room.GetNodeOrNull<Node3D>("Act1NpcPresentation/Npc_gulsina") is not { } actor
            || !actor.IsVisibleInTree()
            || AudioSettingsService.LoadSound("res://assets/audio/act1/sound_mood/stove.wav") is not { } stove) return;

        // Skip the loud first snap. The smaller embers settle beside Gulsina
        // while the player reads her answer, even if they dismiss it quickly.
        var fire = new WorldFoleyPlayer
        {
            Name = "AuthorHearth", Stream = stove, Bus = AudioSettingsService.AmbienceBus,
            Position = StyleBenchmarkInteriorFactory.StoveAnchor + Vector3.Up * .55f,
            StartOffsetSeconds = .7f, VolumeDb = -5f, MaxDb = -5f, UnitSize = 2.5f, MaxDistance = 9f
        };
        room.AddChild(fire);
        UiFoley.StartWorldPlayer(fire);
        UiFoley.PlayTitlePhrase(room, "PhotographerSignature", 11.82f, -18f);
        _heardAuthorHearth = new(session);
    }

    private static string ChoiceText(RuntimeBridge bridge, string textId, bool showForestPrint, bool schoolAfterForest)
    {
        // The ride and the last question in the forest are optional. The
        // released strap alone says nothing about where Shurale was standing.
        bool HeardMansur() => YardMechanism.Flag(bridge.SelectWorldProps(), Act1DemoRoot.MansurForestClue, "heard");
        return textId switch
        {
            "urman.fullgame:text/pw-choice-school-copy-d04-02" when schoolAfterForest =>
                "У әби те же трое. Я берёзу узнал. А вы помните, где их снимали?",
            "urman.fullgame:text/pw-choice-school-copy-d04-04" when schoolAfterForest =>
                JournalUi.ForestHomeResultPending(bridge)
                    ? "Можно копию? Покажу әби оба снимка."
                    : "Можно копию? Хочу сравнить с нашей.",
            "urman.chapter1:text/choice-mansur-offer-help" when bridge.IsPhotoWorldsCampaign =>
                "Давай помогу, бабай. Что искать?",
            "urman.chapter1:text/choice-mansur-why" when bridge.IsPhotoWorldsCampaign =>
                "Я поищу. Тебе с экрана тяжело читать?",
            "urman.fullgame:text/pw-choice-water-place-ask-name" =>
                "Сейчас посмотрю, әби.",
            "urman.fullgame:text/pw-choice-arrival-book-request" when HeardMansur() =>
                "«Казанский, не отставай!» Әби, а троих у берёзы Марат снимал?",
            "urman.fullgame:text/pw-choice-home-forest-print-memory" when HeardMansur() =>
                "Бабай сказал, с дороги только конец жерди видно. А тут, гляди, әби…",
            "urman.fullgame:text/pw-choice-home-forest-print-memory" =>
                "Әби, а с дороги жердь у берёзы видно?",
            "urman.fullgame:text/pw-choice-home-forest-print-compare"
                when !bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "S-SCHOOL") =>
                "Можно я наш возьму? Поищу, откуда он снимал.",
            "urman.fullgame:text/pw-choice-water-return-discovery" when bridge.PhotoWorldFactObserved("water_damp_print") =>
                "За камышом, әби. Смотри, уголок мокрый. А страница под ним сухая.",
            "urman.fullgame:text/pw-choice-water-return-record" when bridge.MentionedRiverWoman =>
                "Нет, әби. Я на мостках остался.",
            "urman.fullgame:text/pw-choice-first-world-home-forest-discovery" =>
                (showForestPrint
                    ? "Әби, ты тоже его видишь? Это же Шурале!"
                    : "Видишь справа корень дугой? Я там с Шурале разговаривал.")
                + (bridge.AskedShuraleAboutPhotographer ? " Говорит, у фотографа за спиной стоял." : ""),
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
            var handOverAlbum = dialogue.Id == HomeForestPrintDialogue && choice.Id == "d01-06"
                && choice.NextNodeId == "d01-07" && JournalUi.InitialHomePhotoTaskPending(bridge)
                && bridge.PhotoBookPhotos().Any(photo => photo is { PhotoId: "P-FOREST", Mounted: true,
                    BackRead: true, HasResumePoint: false, WorldCompleted: false });
            var firstForestAnswer = bridge.IsFirstShuraleAnswer(dialogue.Id, choice.Id);
            var firstHomeAnswer = dialogue.Id == RuntimeBridge.FamilyReturnDialogue
                && choice.NextNodeId == "forest-return-caption" && !bridge.ToldFamilyAboutForest;
            var outcome = await bridge.ChooseDialogueWithCheckpointAsync(dialogue.Id, sourceNode.Id, choice.Id);
            if (outcome == RuntimeBridge.DialogueChoiceOutcome.Rejected) return;
            // The answer can commit after Esc; its event belongs to that runtime session.
            if (!IsCurrentSession(bridge, session)) return;
            ChoiceAccepted?.Invoke(dialogue.Id, choice.Id);
            if (!OwnsOpening(revision, bridge, session)) return;
            if (choice.NextNodeId is { } nextNode)
            {
                async Task ShowAnswerAsync()
                {
                    if (!await ShowNodeAsync(nextNode, applyEffects: false, revision)
                        || !OwnsOpening(revision, bridge, session)) return;
                    if (handOverAlbum && _continue.Visible)
                    {
                        _offerForestAlbum = true;
                        _continue.Text = "Вернуться к снимку";
                        SetContinueReplyStyle(true);
                    }
                    if (!(firstForestAnswer || firstHomeAnswer)
                        || GetTree().GetFirstNodeInGroup("zone_manager") is not Main main) return;
                    if (firstForestAnswer)
                        UiFoley.PlayTitlePhrase(main.GetNodeOrNull<W01Controller>("ZoneHost/W01"),
                            "ForestAnswer", 8.73f, -17f, end: 11.73);
                    else
                        UiFoley.PlayTitlePhrase(main.ConnectedWorld?.GetZoneInstance("house_old_pc"),
                            "FamilyRecognition", 5.34f, -20f, end: 8.60, fadeOut: .55);
                }

                if ((firstForestAnswer || dialogue.Id == MansurFilm) && outcome == RuntimeBridge.DialogueChoiceOutcome.CheckpointFailed)
                {
                    // The answer is committed even if the checkpoint could not be written.
                    await ShowAnswerAsync();
                    if (OwnsOpening(revision, bridge, session)) ShowCheckpointRetry(bridge, session, revision);
                }
                else if (outcome == RuntimeBridge.DialogueChoiceOutcome.CheckpointFailed
                    && (handOverAlbum || dialogue.Id == ArrivalTea && nextNode is ("home-book-turn" or "home-about-marat")
                        || dialogue.Id == RuntimeBridge.FamilyReturnDialogue
                        && nextNode is "forest-return-caption" or "water-return-account"))
                    ShowCheckpointRetry(bridge, session, revision, ShowAnswerAsync);
                else await ShowAnswerAsync();
            }
            else if (outcome == RuntimeBridge.DialogueChoiceOutcome.CheckpointFailed)
                ShowCheckpointRetry(bridge, session, revision);
            else if (dialogue.Id == ShuraleInstructions && choice.Id == "take-strap")
            {
                Close();
                if (GetTree().GetFirstNodeInGroup("zone_manager") is Main main)
                    main.GetNodeOrNull<W01Controller>("ZoneHost/W01")?.TakeStrapFromReply();
            }
            else if (dialogue.Id == PhotoBankApproachPresence.AlsuLeafDialogueId && choice.Id == "return-together"
                && GetTree().GetFirstNodeInGroup("act1_connected_world") is Act1ConnectedWorld village)
            {
                Close();
                village.GetNodeOrNull<PhotoBankApproachPresence>(
                    "Act1CoreWorldGreybox/PhotoBankApproach/PhotoBankApproachPresence")?.LeaveAfterAlsuTalk(bridge);
            }
            else if (dialogue.Id == PhotographerAuthor && choice.Id == "record-authorship"
                && GetTree().GetFirstNodeInGroup("act1_connected_world") is Act1ConnectedWorld world
                && world.GetZoneInstance("house_old_pc")?.GetNodeOrNull<InteractionTarget>("GulsinaNpc")
                    is { InteractionId: WaterChainHomePresence.PhotographerVerifyId, IsLiveAvailable: true } table)
            {
                // Aidar explicitly asks to lay the prints side by side. A cancelled
                // conversation or interrupted checkpoint leaves the table usable.
                Close();
                table.Interact();
            }
            else if (dialogue.Id == RuntimeBridge.FamilyReturnDialogue && choice.Id == "record-water-account"
                && JournalUi.CurrentPlayerMission(bridge)?.Id is { } next
                && next is "house-source" or "house-permission" or "house-mount" or "house-back" or "house-enter")
            {
                // The player may already have taken both prints at the table.
                var fetch = next == "house-source";
                var relief = bridge.MentionedRiverWoman ? "Ох, напугал ты меня… " : "";
                ShowClosingLine(relief + (fetch
                    ? "Достань-ка из голубого конверта наш двор. Там под яблоней стул стоит."
                    : "Покажи-ка лучше двор… Ой, герань-то на окне ещё совсем маленькая."), sourceNode.SpeakerRole);
                if (!fetch && _familyEvidence is { } print && JournalUi.PhotoBookFrontTexture("P-HOUSE") is { } yard)
                {
                    ShowPrintDetail(print, yard, "geranium");
                    print.Material = WaterPrint.HeldPrint(false);
                    print.Visible = true;
                }
                _continue.Text = fetch ? "Сейчас, достану." : "Она ведь и сейчас там цветёт.";
                SetContinueReplyStyle(true);
                UiFoley.Play(_foley, fetch ? "pencil" : "prints");
                if (_foley is not null) _foley.VolumeDb = -20f;
                RefitToViewport();
            }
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

    private void ShowCheckpointRetry(RuntimeBridge bridge, object session, long revision, Func<Task>? resume = null)
    {
        var keepAnswer = _dialogue?.Id == ShuraleAnswer && _node?.Id == "d07-03"
            || _dialogue?.Id == MansurFilm && _node?.Id is "marat" or "river";
        if (!keepAnswer)
            ShowUnavailableLine(resume is null
                ? "Разговор завершён, но автосохранение не удалось. Повторите сохранение или продолжите игру."
                : "Не удалось сохранить ответ. Повторите сохранение или вернитесь к разговору позже.");
        var retry = new Button
        {
            Text = keepAnswer ? "Не удалось сохранить. Повторить?" : "Повторить сохранение",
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
                if (!await bridge.SaveCheckpointAsync(force: true) || !OwnsOpening(revision, bridge, session)) return;
                if (resume is null) Close();
                else await resume();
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
                    if (_choices.GetChildCount() > 0) ((Control)_choices.GetChild(0)).GrabFocus();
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
        if (_continueAsReply && _continueKey is { } key)
            RefreshReplyFocus(_continue, key, singleAnswer: true);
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

    private async void ContinueDialogue()
    {
        if (!_offerForestAlbum || _bridge is not { } bridge || _dialogueSessionIdentity is not { } session)
        {
            Close();
            return;
        }
        if (_choicePending) return;
        _choicePending = true;
        var revision = _openingRevision;
        // Don't let the key that accepted Gulsina's print also enter the forest.
        do
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!OwnsOpening(revision, bridge, session)) return;
        } while (Input.IsActionPressed("ui_accept") || Input.IsActionPressed("interact"));
        Close();
        if (IsCurrentSession(bridge, session) && bridge.CurrentZoneId == "house_old_pc"
            && bridge.CanInspectReceivedPhotoBook
            && GetTree().GetFirstNodeInGroup("journal_ui") is JournalUi journal)
            journal.OpenPhotoBook(bridge, "P-FOREST", focusEntry: true);
    }

    private void Close()
    {
        var resume = _bridge is { } bridge && _dialogueSessionIdentity is { } session
            && IsCurrentSession(bridge, session) ? _returnToDesk : null;
        _returnToDesk = null;
        EndFamilyView();
        EndLine();
        _openingRevision++;
        _choicePending = false;
        _words.Clear();
        PrologueVoice.Stop();
        if (_dialogue?.Id is not (AlsuPrint or AlsuReturn or ShuraleInstructions or ShuraleAnswer or ArrivalTea or HomeForestPrintDialogue or PhotographerAuthor or WindowMark or FamilyEpilogue)
            && !(_dialogue?.Id == RuntimeBridge.FamilyReturnDialogue
                && _node?.Id.StartsWith("forest-return", StringComparison.Ordinal) == true))
            UiFoley.Play(_foley, "ui_click");
        _screen.Visible = false;
        ClearFamilyEvidence();
        _bridge = null;
        _dialogue = null;
        _node = null;
        _dialogueSessionIdentity = null;
        SetPlayerModal(false);
        resume?.Invoke();
    }

    private void ClearFamilyEvidence()
    {
        _offerForestAlbum = false;
        if (IsInstanceValid(_continue))
        {
            _continue.Text = _continueLabel;
            SetContinueReplyStyle(false);
        }
        if (_familyEvidence is not { } print) return;
        if (_receivedPrintOffset.HasValue)
        {
            _printHandoff?.Kill();
            _printHandoff = null;
            _receivedPrintOffset = null;
            _panel.ZIndex--;
            print.Scale = Vector2.One;
        }
        _waterFocus?.Kill();
        _waterFocus = null;
        if (_waterPaper is not null) _waterPaper.Visible = false;
        print.Rotation = 0f;
        print.PivotOffset = Vector2.Zero;
        print.Visible = false;
        print.Texture = null;
        print.Material = null;
        _waterDetail?.Dispose();
        _waterDetail = null;
    }

    private void FrameAlsuReply()
    {
        if (_familyView is not null || AlsuStreetWalkPresentation.Current(GetTree()) is not { PhysicalAccessReady: true } walk
            || walk.Actor.GetParent() is not Node3D street
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true } eyes) return;
        var nearSide = (eyes.GlobalPosition - walk.Actor.GlobalPosition) with { Y = 0 };
        if (nearSide.LengthSquared() < .01f || player.OpenReplyView(street, 1.5f) is not { } view) return;
        _familyViewer = player;
        _familyView = view;
        var forward = nearSide.Normalized().Rotated(Vector3.Up, Mathf.DegToRad(11f));
        var face = walk.Actor.GlobalPosition + Vector3.Up * 1.49f;
        view.GlobalPosition = face + forward * 1.33f + Vector3.Up * .07f;
        view.Fov = 43f;
        view.LookAt(face - Vector3.Up * .14f - Vector3.Up.Cross(forward) * .23f);
    }

    private void FrameFamilyReply(bool welcome = false)
    {
        if (_familyView is not null
            || GetTree().GetFirstNodeInGroup("act1_connected_world") is not Act1ConnectedWorld world
            || world.GetZoneInstance("house_old_pc") is not { } room
            || room.GetNodeOrNull<Node3D>("Act1NpcPresentation/Npc_gulsina") is not { } actor
            || !actor.IsVisibleInTree()
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true } eyes) return;

        // Meet Aidar's eyes at the door. Later shots leave space for the print.
        var offset = (eyes.GlobalPosition - actor.GlobalPosition) with { Y = 0 };
        if (offset.LengthSquared() < .01f || player.OpenReplyView(room, 1.25f) is not { } view) return;
        _familyViewer = player;
        _familyView = view;
        var seated = _dialogue?.Id == FamilyEpilogue;
        var forward = seated ? actor.GlobalBasis.Z.Rotated(Vector3.Up, Mathf.DegToRad(-33f)).Normalized()
            : welcome ? offset.Normalized() : offset.Normalized().Rotated(Vector3.Up, Mathf.DegToRad(18f));
        var side = Vector3.Up.Cross(forward);
        var subject = actor.GlobalPosition + Vector3.Up * (seated ? 1.28f : 1.465f);
        view.GlobalPosition = subject + forward + Vector3.Up * .15f;
        view.Fov = 43;
        view.LookAt(subject - side * .17f - (welcome ? Vector3.Up * .04f : Vector3.Zero));
        if (seated) GeneratedCharacterKitDressing.LookAtFamilyPrint(actor, view, _accessibility.ReducedMotion);
        var light = new OmniLight3D
        {
            Name = "LampBounce", LightColor = new("ffdfb6"), LightEnergy = .74f,
            LightSpecular = .14f, OmniRange = 2.15f
        };
        view.AddChild(light);
        light.GlobalPosition = subject + forward * .9f - side * .64f + Vector3.Up * .69f;
    }

    private void LowerFamilyPrint(TextureRect print)
    {
        if (_familyView is not { } view || !IsInstanceValid(view) || !view.Current
            || view.GetParent()?.GetNodeOrNull<Node3D>("Act1NpcPresentation/Npc_gulsina") is not { } actor
            || print.Size.X < 112f || _receivedPrintOffset.HasValue) return;

        // Take the print by its edge. Keep a corner in Aidar's foreground as
        // the same camera meets Gulsina's gaze, without moving the player.
        var face = actor.GlobalPosition + Vector3.Up * 1.465f;
        var start = view.GlobalTransform;
        var radial = (start.Origin - face).Slide(Vector3.Up).Normalized();
        var gaze = actor.GlobalBasis.Z.Slide(Vector3.Up).Normalized();
        var turn = Mathf.Clamp(radial.SignedAngleTo(gaze, Vector3.Up), -.55f, .55f);
        var eye = face + radial.Rotated(Vector3.Up, turn) + Vector3.Up * .15f;
        var end = new Transform3D(Basis.Identity, eye).LookingAt(face - Vector3.Up * .04f, Vector3.Up);
        var from = print.Position - Vector2.Down * _screen.Size.Y;
        var to = new Vector2(-print.Size.X * .46f, -print.Size.Y * .38f);
        _panel.ZIndex++;
        void Pass(float t)
        {
            var take = Mathf.SmoothStep(0f, .83f, t);
            var offset = from.Lerp(to, take);
            _receivedPrintOffset = offset;
            print.Position = Vector2.Down * _screen.Size.Y + offset;
            print.Scale = Vector2.One * (1f + .14f * take);
            print.RotationDegrees = _accessibility.ReducedMotion ? 0f : -2f - 6f * take;
            if (IsInstanceValid(view))
                view.GlobalTransform = start.InterpolateWith(end, Mathf.SmoothStep(.15f, 1f, t));
        }
        Pass(_accessibility.ReducedMotion ? 1f : 0f);
        if (_accessibility.ReducedMotion) return;
        _printHandoff = CreateTween();
        _printHandoff.TweenMethod(Callable.From<float>(Pass), 0f, 1f, .84);
    }


    private void EndFamilyView()
    {
        if (_familyViewer is { } player && IsInstanceValid(player)) player.CloseReplyView(_familyView);
        else if (IsInstanceValid(_familyView)) _familyView!.QueueFree();
        _familyViewer = null;
        _familyView = null;
    }

    private void ShowPrintPaper(TextureRect print)
    {
        if (_waterPaper is null)
        {
            _waterPaper = new Panel { Name = "PrintBorder", ShowBehindParent = true, MouseFilter = Control.MouseFilterEnum.Ignore };
            _waterPaper.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color("efe8da"), ShadowColor = new Color(0, 0, 0, .52f),
                ShadowSize = 18, ShadowOffset = new Vector2(0, 10)
            });
            print.AddChild(_waterPaper);
            _waterPaper.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _waterPaper.OffsetLeft = _waterPaper.OffsetTop = -13f;
            _waterPaper.OffsetRight = 13f;
            _waterPaper.OffsetBottom = 19f;
        }
        _waterPaper.Visible = true;
    }

    private void ShowPrintDetail(TextureRect print, Texture2D original, string node, bool noticedTideMark = false)
    {
        // Only this conversation owns the crop. The source in the envelope,
        // book and summer scene always renders the complete photograph.
        ShowPrintPaper(print);
        var size = original.GetSize();
        var full = new Rect2(Vector2.Zero, size);
        _waterDetail ??= new AtlasTexture { Atlas = original, Region = full, FilterClip = true };
        print.Texture = _waterDetail;
        // Keep the full print in the book. Only zoom into details that came up in the conversation.
        var view = node switch
        {
            "d07-03" => new Rect2(size * new Vector2(.282f, .39f), size * .465f),
            "apple-tree" => new Rect2(0, 0, size.X * .68f, size.Y * .68f),
            "geranium" => new Rect2(size * new Vector2(.61f, .22f), size * .39f),
            "offer" => new Rect2(size * new Vector2(.295f, .29f), size * .42f),
            "water-return-account" when noticedTideMark => new Rect2(size * .49f, size * .51f),
            "water-return-account" => new Rect2(size * new Vector2(0f, .18f), size * .69f),
            _ => full
        };
        _waterFocus?.Kill();
        _waterFocus = null;
        if (_accessibility.ReducedMotion || _waterDetail.Region == view)
        {
            _waterDetail.Region = view;
            print.RotationDegrees = _accessibility.ReducedMotion ? 0f : -2.5f;
        }
        else
        {
            _waterFocus = CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            _waterFocus.TweenProperty(_waterDetail, "region", view, .48);
            _waterFocus.Parallel().TweenProperty(print, "rotation_degrees", view != full ? -.6f : -2.5f, .48);
        }
        if (node == "offer")
        {
            UiFoley.Play(_foley, "ripple");
            if (_foley is not null)
            {
                _foley.VolumeDb = -23f;
                _foley.PitchScale = .87f;
            }
        }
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
