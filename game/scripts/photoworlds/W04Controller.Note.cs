using System;
using Godot;
using Urman.Core.Persistence;
using Urman.Core.Runtime;

namespace Urman.Godot;

public partial class W04Controller : IAccessibilitySettingsTarget
{
    internal const string DefaultCommonNote = "С холма у реки. Отсюда виден наш дом.";
    private Label3D? _commonNoteInk;
    private AudioStreamPlayer? _pencil;
    private CanvasLayer? _commonNoteLayer;
    private ColorRect _commonNoteScreen = null!;
    private PanelContainer _commonNotePanel = null!;
    private Label _commonNotePriorCaption = null!;
    private Label _commonNoteStatus = null!;
    private LineEdit _commonNoteText = null!;
    private Button _commonNoteConfirm = null!;
    private Button _commonNoteClose = null!;
    private FirstPersonController? _commonNotePlayer;
    private RuntimeBridge? _commonNoteBridge;
    private RuntimeKernel? _commonNoteSession;
    private string? _commonNoteVisit;
    private bool _commonNoteSaving;
    private bool _commonNoteReadOnly;
    private bool _commonNoteRetrySave;
    private object? _commonNoteRequest;
    private Viewport? _commonNoteViewport;
    private AccessibilitySettingsSnapshot _commonNoteAccessibility = AccessibilitySettingsSnapshot.Default;

    private bool CommonNoteOpen => _commonNoteLayer is { } layer && GodotObject.IsInstanceValid(layer) && layer.Visible;

    private bool BeginCommonNote()
    {
        if (CommonNoteOpen || !CanBeginCommonAction(NoteInteractionId, out var bridge, out _)
            || !bridge.TryGetCommonNoteVisit(out var session, out var visit)
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player)
            return false;
        BuildCommonNoteEditor();
        _commonNoteBridge = bridge;
        _commonNoteSession = session;
        _commonNoteVisit = visit;
        _commonNoteRequest = new object();
        _commonNotePlayer = player;
        _commonNoteReadOnly = bridge.PhotoWorldFactObserved(NoteFactId);
        var prior = bridge.PreparedCommonCaptionText();
        _commonNotePriorCaption.Visible = !string.IsNullOrWhiteSpace(prior);
        _commonNotePriorCaption.Text = RuntimeBridge.CommonPrintLabel(prior);
        RefreshCommonCaptionSources(bridge);
        // Keep the printed credit and the place on separate lines. The draft
        // is never written to the album until the player accepts or edits it.
        _commonNoteText.Text = _commonNoteReadOnly ? bridge.CommonFrameNoteText() : DefaultCommonNote;
        _commonNoteRetrySave = _commonNoteReadOnly && !string.IsNullOrEmpty(_commonNoteText.Text);
        _commonNoteStatus.Text = _commonNoteReadOnly && _commonNoteText.Text.Length == 0
            ? "В старом сохранении нет текста пометы." : string.Empty;
        _commonNoteConfirm.Visible = !_commonNoteReadOnly || _commonNoteRetrySave;
        _commonNoteConfirm.Text = _commonNoteRetrySave ? "Сохранить игру" : "Записать в альбом";
        _commonNoteClose.Text = _commonNoteReadOnly ? "Закрыть" : "Отмена";
        _commonNoteSaving = false;
        RefreshCommonNoteControls();
        ApplyAccessibilitySettings(player.Accessibility);
        bridge.PlayTimeBoundary += OnCommonNoteBoundary;
        _commonNoteLayer!.Visible = true;
        player.SetModalOpen(true);
        if (_commonNoteReadOnly) _commonNoteClose.GrabFocus();
        else
        {
            _commonNoteText.GrabFocus();
            _commonNoteText.SelectAll();
        }
        return false;
    }

    private void BuildCommonNoteEditor()
    {
        if (_commonNoteLayer is not null) return;
        AddToGroup(AccessibilityPresentation.TargetGroup);
        _commonNoteLayer = new CanvasLayer { Name = "CommonFrameNote", Layer = 80, Visible = false };
        AddChild(_commonNoteLayer);
        _commonNoteScreen = new ColorRect { MouseFilter = Control.MouseFilterEnum.Stop };
        _commonNoteLayer.AddChild(_commonNoteScreen);
        _commonNoteScreen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _commonNotePanel = new PanelContainer { ThemeTypeVariation = UrmanUiTheme.Plate };
        _commonNoteScreen.AddChild(_commonNotePanel);
        var margin = new MarginContainer();
        foreach (var side in new[] { "left", "right", "top", "bottom" })
            margin.AddThemeConstantOverride("margin_" + side, 20);
        _commonNotePanel.AddChild(margin);
        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 12);
        margin.AddChild(layout);
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true
        };
        layout.AddChild(scroll);
        var content = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        content.AddThemeConstantOverride("separation", 12);
        scroll.AddChild(content);
        content.AddChild(new Label { Text = "Общий кадр", ThemeTypeVariation = UrmanUiTheme.Heading,
            AutowrapMode = TextServer.AutowrapMode.WordSmart });
        _commonNotePriorCaption = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart,
            FocusMode = Control.FocusModeEnum.All };
        content.AddChild(_commonNotePriorCaption);
        _commonNoteSources = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _commonNoteSources.AddThemeConstantOverride("separation", 8);
        content.AddChild(_commonNoteSources);
        content.AddChild(new Label { Text = "Что видно с холма?", AutowrapMode = TextServer.AutowrapMode.WordSmart });
        _commonNoteText = new LineEdit { Name = "FinalNote", MaxLength = 120,
            PlaceholderText = "Место съёмки", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        content.AddChild(_commonNoteText);
        _commonNoteStatus = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart,
            FocusMode = Control.FocusModeEnum.All };
        content.AddChild(_commonNoteStatus);
        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 12);
        layout.AddChild(actions);
        _commonNoteConfirm = new Button { Text = "Записать в альбом", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _commonNoteClose = new Button { Text = "Отмена", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        actions.AddChild(_commonNoteConfirm);
        actions.AddChild(_commonNoteClose);
        _commonNoteText.TextChanged += _ => RefreshCommonNoteControls();
        _commonNoteText.TextSubmitted += _ => ConfirmCommonNote();
        _commonNoteConfirm.Pressed += ConfirmCommonNote;
        _commonNoteClose.Pressed += () => CloseCommonNote();
        _commonNoteViewport = GetViewport();
        _commonNoteViewport.SizeChanged += RefitCommonNote;
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        _commonNoteAccessibility = settings;
        if (_commonNoteLayer is null) return;
        _commonNoteScreen.Color = (settings.HighContrast ? UrmanUiTheme.HighContrast : UrmanUiTheme.Normal).Shade;
        _commonNotePanel.Theme = UrmanUiTheme.For(settings);
        AccessibilityPresentation.ApplyToControl(_commonNotePanel, settings);
        RefitCommonNote();
    }

    private void RefitCommonNote()
    {
        if (_commonNoteLayer is null || !IsInsideTree()) return;
        var viewport = GetViewport().GetVisibleRect().Size;
        var scale = (float)_commonNoteAccessibility.TextScale;
        var size = new Vector2(Math.Max(1, Math.Min(viewport.X - 32, 740 * scale)),
            Math.Max(1, Math.Min(viewport.Y - 32, (_commonNoteSources.Visible ? 414 : 300) * scale)));
        _commonNotePanel.SetAnchorsPreset(Control.LayoutPreset.Center);
        _commonNotePanel.OffsetLeft = -size.X / 2;
        _commonNotePanel.OffsetRight = size.X / 2;
        _commonNotePanel.OffsetTop = -size.Y / 2;
        _commonNotePanel.OffsetBottom = size.Y / 2;
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (!inputEvent.IsActionPressed("ui_cancel")) return;
        // Esc is also Pause. Consume a real cancel before PauseMenuUi's
        // _UnhandledInput, leaving dedicated Pause bindings and the next Esc free.
        if (!CommonNoteOpen) return;
        if (!_commonNoteSaving) CloseCommonNote();
        GetViewport().SetInputAsHandled();
    }

    private bool OtherCommonNoteModalOpen() => MainMenuUi.AnyUndismissed(GetTree())
        || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("dialogue_ui") is DialogueUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("document_ui") is DocumentUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("journal_ui")?.GetNodeOrNull<Control>("Screen") is { Visible: true }
        || GetTree().GetFirstNodeInGroup("old_pc_ui")?.GetNodeOrNull<Control>("Screen") is { Visible: true };

    private bool CommonNoteContextCurrent() => IsInsideTree() && !IsQueuedForDeletion()
        && _commonNoteBridge is { } bridge && GodotObject.IsInstanceValid(bridge)
        && ReferenceEquals(_bridge, bridge) && ReferenceEquals(GetTree().GetFirstNodeInGroup("runtime_bridge"), bridge)
        && _commonNoteSession is { } session && bridge.IsCommonNoteVisitCurrent(session, _commonNoteVisit)
        && _commonNotePlayer is { } player && GodotObject.IsInstanceValid(player)
        && ReferenceEquals(GetTree().GetFirstNodeInGroup("player_controller"), player)
        && player.ModalOpen && !player.VehicleControlled && !player.IsClimbingLadder
        && !OtherCommonNoteModalOpen();

    private void ProcessCommonNote()
    {
        if (CommonNoteOpen && !CommonNoteContextCurrent()) CloseCommonNote();
    }

    private void ProjectCommonNote(bool visible)
    {
        if (CommonNoteOpen && (!visible || !CommonNoteContextCurrent())) CloseCommonNote();
    }

    private void OnCommonNoteBoundary(string boundary)
    {
        if (boundary == "load-start") CloseCommonNote();
    }

    private void RefreshCommonNoteControls()
    {
        if (_commonNoteLayer is null) return;
        _commonNoteText.Editable = !_commonNoteSaving && !_commonNoteReadOnly;
        _commonNoteClose.Disabled = _commonNoteSaving;
        _commonNoteConfirm.Disabled = _commonNoteSaving
            || !RuntimeBridge.TryNormalizeCommonNote(_commonNoteText.Text, out _);
    }

    private async void ConfirmCommonNote()
    {
        if (!CommonNoteOpen || _commonNoteSaving || (_commonNoteReadOnly && !_commonNoteRetrySave)) return;
        if (!CommonNoteContextCurrent()) { CloseCommonNote(); return; }
        if (!RuntimeBridge.TryNormalizeCommonNote(_commonNoteText.Text, out var text))
        {
            _commonNoteStatus.Text = "Нужна одна строка длиной от 1 до 120 знаков.";
            return;
        }
        var bridge = _commonNoteBridge!;
        var session = _commonNoteSession!;
        var visit = _commonNoteVisit;
        var request = _commonNoteRequest;
        _commonNoteSaving = true;
        RefreshCommonNoteControls();
        _commonNoteStatus.Text = "Сохраняю…";
        RuntimeBridge.CommonNoteSaveResult result;
        try
        {
            result = await bridge.ConfirmCommonFrameNoteAsync(session, visit, text);
        }
        catch (Exception error)
        {
            if (!GodotObject.IsInstanceValid(this) || !CommonNoteOpen || !CommonNoteContextCurrent()
                || !ReferenceEquals(request, _commonNoteRequest)) return;
            GD.PushWarning($"W04 note could not be saved: {error.Message}");
            result = bridge.PhotoWorldFactObserved(NoteFactId) && bridge.CommonFrameNoteText() == text
                ? RuntimeBridge.CommonNoteSaveResult.CommittedNotSaved : RuntimeBridge.CommonNoteSaveResult.Rejected;
        }
        if (!GodotObject.IsInstanceValid(this) || !CommonNoteOpen || !CommonNoteContextCurrent()
            || !ReferenceEquals(request, _commonNoteRequest)
            || !ReferenceEquals(session, _commonNoteSession) || visit != _commonNoteVisit) return;
        _commonNoteSaving = false;
        if (result == RuntimeBridge.CommonNoteSaveResult.Stale) { CloseCommonNote(); return; }
        var committed = result is RuntimeBridge.CommonNoteSaveResult.Saved or RuntimeBridge.CommonNoteSaveResult.CommittedNotSaved;
        if (committed && !_commonNoteRetrySave)
            UiFoley.Play(_pencil ??= UiFoley.Attach(this), "pencil");
        _commonNoteReadOnly = committed;
        _commonNoteText.Text = committed ? text : _commonNoteText.Text;
        _commonNoteClose.Text = committed ? "Закрыть" : "Отмена";
        _commonNoteStatus.Text = result switch
        {
            RuntimeBridge.CommonNoteSaveResult.Saved => string.Empty,
            RuntimeBridge.CommonNoteSaveResult.CommittedNotSaved => "Помета появилась в книге, но сохранить игру не удалось. Повторите сохранение.",
            _ => "Не удалось записать. Попробуйте ещё раз."
        };
        // A failed checkpoint retries the same confirmed text, without another authored action.
        _commonNoteRetrySave = result == RuntimeBridge.CommonNoteSaveResult.CommittedNotSaved;
        _commonNoteConfirm.Visible = result != RuntimeBridge.CommonNoteSaveResult.Saved;
        _commonNoteConfirm.Text = committed ? "Повторить сохранение" : "Записать в альбом";
        RefreshCommonNoteControls();
        _commonNoteClose.GrabFocus();
        ProjectCommonWrittenNote();
        if (result == RuntimeBridge.CommonNoteSaveResult.Saved)
            CloseCommonNote();
    }

    private void ProjectCommonWrittenNote()
    {
        if (_commonNoteInk is not { } ink || !GodotObject.IsInstanceValid(ink)) return;
        // The paper projects the same confirmed string as the book, including on Continue.
        // Never fill an old save's missing text with the suggested answer.
        var text = _bridge is { } bridge && GodotObject.IsInstanceValid(bridge)
            ? bridge.CommonFrameNoteText() : string.Empty;
        ink.Text = text;
        ink.Visible = !string.IsNullOrEmpty(text);
    }

    private void CloseCommonNote()
    {
        if (!CommonNoteOpen) return;
        var bridge = _commonNoteBridge;
        var player = _commonNotePlayer;
        var releaseModal = IsInsideTree() && bridge is not null && GodotObject.IsInstanceValid(bridge)
            && ReferenceEquals(_commonNoteSession, bridge.ProjectionSessionIdentity)
            && player is not null && GodotObject.IsInstanceValid(player)
            && ReferenceEquals(GetTree().GetFirstNodeInGroup("player_controller"), player)
            && !OtherCommonNoteModalOpen();
        if (bridge is not null && GodotObject.IsInstanceValid(bridge)) bridge.PlayTimeBoundary -= OnCommonNoteBoundary;
        _commonNoteLayer!.Visible = false;
        _commonNoteBridge = null;
        _commonNoteSession = null;
        _commonNoteVisit = null;
        _commonNoteRequest = null;
        _commonNotePlayer = null;
        _commonNoteSaving = false;
        _commonNoteRetrySave = false;
        if (releaseModal) player!.SetModalOpen(false);
    }

    private void ExitCommonNote()
    {
        CloseCommonNote();
        if (_commonNoteViewport is { } viewport && GodotObject.IsInstanceValid(viewport))
            viewport.SizeChanged -= RefitCommonNote;
        _commonNoteViewport = null;
    }
}
