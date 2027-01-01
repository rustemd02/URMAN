using System;
using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

public partial class W03Controller : IAccessibilitySettingsTarget
{
    private const string HouseFrameInscription = "Рядом с зарубкой на раме вырезано «М.». На заборе за окном висит фотоаппарат.";
    private static readonly Vector3 HouseFrameMark = new(-.19f, 1.70f, .146f);
    private Marker3D? _houseFrameInk;
    private Camera3D? _houseFrameView;
    private CanvasLayer? _houseFrameReader;
    private ColorRect _houseFrameShade = null!;
    private PanelContainer _houseFramePanel = null!;
    private Label _houseFrameText = null!, _houseFrameStatus = null!;
    private Button _houseFrameClose = null!;
    private RuntimeBridge? _houseFrameBridge;
    private object? _houseFrameSession, _houseFrameRequest;
    private FirstPersonController? _houseFramePlayer;
    private Viewport? _houseFrameViewport;
    private bool _houseFrameSaving;
    private double _houseFrameLookSeconds;
    private ulong _houseFrameLastDrawn;
    private AccessibilitySettingsSnapshot _houseFrameAccessibility = AccessibilitySettingsSnapshot.Default;
    private bool HouseFrameReaderOpen => _houseFrameReader is { Visible: true };

    private void BuildHouseFrameInscription(Node3D window)
    {
        // The visible cut is part of the inner rail's wood material.
        _houseFrameInk = new Marker3D { Name = "InnerFramePencilNote", Position = HouseFrameMark };
        window.AddChild(_houseFrameInk);
    }

    private void ProjectHouseFrameInscription(bool visible)
    {
        if (HouseFrameReaderOpen && (!visible || !HouseFrameReaderCurrent())) CloseHouseFrameReader();
    }

    private static string HouseWindowInteraction(RuntimeBridge bridge) =>
        bridge.PhotoWorldFactObserved(ClothFactId) ? FrameInteractionId : ClothInteractionId;

    private bool BeginHouseFrameReading()
    {
        if (HouseFrameReaderOpen || _bridge is not { } current || !IsInstanceValid(current)
            || !CanBeginHouseAction(HouseWindowInteraction(current), out var bridge, out var session)
            || !bridge.PhotoWorldFactObserved(CameraPositionFactId)
            || _houseFrameInk is not { } ink || !ink.IsVisibleInTree()
            || _cameraShadowWitness is not { } strap || !strap.IsVisibleInTree()
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || !player.IsOnFloor() || player.SessionTransitionActive || player.VehicleControlled || player.IsClimbingLadder) return false;
        BuildHouseFrameReader();
        _houseFrameBridge = bridge;
        _houseFrameSession = session;
        _houseFramePlayer = player;
        _houseFrameRequest = new object();
        _houseFrameSaving = false;
        _houseFrameLookSeconds = bridge.PhotoWorldFactObserved(FrameFactId) ? -1 : 0;
        _houseFrameLastDrawn = (ulong)Engine.GetFramesDrawn();
        _houseFrameClose.Disabled = false;
        _houseFrameStatus.Visible = false;
        // Look back at the real H05 camera through the left pane. The rear
        // boarding starts at z=.82. Keep both depths in focus for comparison.
        if (ink.GetParent() is Node3D window && player.OpenReplyView(window, 16f) is { } view)
        {
            _houseFrameView = view;
            view.KeepAspect = Camera3D.KeepAspectEnum.Height;
            view.Fov = 34f;
            view.Position = new(HouseFrameMark.X, 1.876f, .75f);
            var toMark = (ink.GlobalPosition - view.GlobalPosition).Normalized();
            var toStrap = (strap.GlobalPosition - view.GlobalPosition).Normalized();
            view.LookAt(view.GlobalPosition + toMark.Lerp(toStrap, .43f));
            view.ResetPhysicsInterpolation();
        }
        ApplyAccessibilitySettings(player.Accessibility);
        bridge.PlayTimeBoundary += OnHouseFrameBoundary;
        _houseFrameReader!.Visible = true;
        player.SetModalOpen(true);
        _houseFrameClose.GrabFocus();
        return false;
    }

    private void BuildHouseFrameReader()
    {
        if (_houseFrameReader is not null) return;
        AddToGroup(AccessibilityPresentation.TargetGroup);
        _houseFrameReader = new CanvasLayer { Name = "HouseFrameReading", Layer = 80, Visible = false };
        AddChild(_houseFrameReader);
        _houseFrameShade = new ColorRect { MouseFilter = Control.MouseFilterEnum.Stop };
        _houseFrameReader.AddChild(_houseFrameShade);
        _houseFrameShade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _houseFramePanel = new PanelContainer { ThemeTypeVariation = UrmanUiTheme.Plate };
        _houseFrameShade.AddChild(_houseFramePanel);
        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 18);
        _houseFramePanel.AddChild(layout);
        _houseFrameText = new Label
        {
            Text = HouseFrameInscription, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _houseFrameText.AddThemeFontOverride("font", UrmanUiTheme.BodyFont);
        layout.AddChild(_houseFrameText);
        _houseFrameStatus = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        layout.AddChild(_houseFrameStatus);
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 14);
        layout.AddChild(buttons);
        _houseFrameClose = new Button { Text = "Назад", ThemeTypeVariation = UrmanUiTheme.ChoiceButton };
        buttons.AddChild(_houseFrameClose);
        _houseFrameClose.Pressed += LeaveHouseFrameReading;
        _houseFrameViewport = GetViewport();
        _houseFrameViewport.SizeChanged += RefitHouseFrameReader;
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        _houseFrameAccessibility = settings;
        if (_houseFrameReader is null) return;
        var transcript = settings.HighContrast || settings.TextScale > 1 || !IsInstanceValid(_houseFrameView);
        _houseFrameText.Visible = transcript;
        _houseFrameShade.Color = transcript ? (settings.HighContrast ? UrmanUiTheme.HighContrast : UrmanUiTheme.Normal).Shade : Colors.Transparent;
        _houseFramePanel.Theme = UrmanUiTheme.For(settings);
        AccessibilityPresentation.ApplyToControl(_houseFramePanel, settings);
        _houseFrameText.AddThemeFontSizeOverride("font_size", (int)(42 * settings.TextScale));
        _houseFrameClose.AddThemeFontSizeOverride("font_size", (int)(26 * settings.TextScale));
        RefitHouseFrameReader();
    }

    private void RefitHouseFrameReader()
    {
        if (_houseFrameReader is null || !IsInsideTree()) return;
        var viewport = GetViewport().GetVisibleRect().Size;
        var scale = (float)_houseFrameAccessibility.TextScale;
        var transcript = _houseFrameText.Visible;
        var size = new Vector2(Math.Max(1, Math.Min(viewport.X - 32, (transcript ? 900 : _houseFrameStatus.Visible ? 460 : 180) * scale)),
            Math.Max(1, Math.Min(viewport.Y - 32, (transcript ? 320 : _houseFrameStatus.Visible ? 180 : 104) * scale)));
        _houseFramePanel.SetAnchorsPreset(transcript ? Control.LayoutPreset.Center : Control.LayoutPreset.CenterBottom);
        _houseFramePanel.OffsetLeft = -size.X / 2; _houseFramePanel.OffsetRight = size.X / 2;
        _houseFramePanel.OffsetTop = transcript ? -size.Y / 2 : -size.Y - 48;
        _houseFramePanel.OffsetBottom = transcript ? size.Y / 2 : -48;
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (!inputEvent.IsActionPressed("ui_cancel")) return;
        if (_finderView is not null) FinishGardenFinder();
        else if (HouseFrameReaderOpen) LeaveHouseFrameReading();
        else return;
        GetViewport().SetInputAsHandled();
    }

    private bool OtherHouseFrameModalOpen() => MainMenuUi.AnyUndismissed(GetTree())
        || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("dialogue_ui") is DialogueUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("document_ui") is DocumentUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("journal_ui")?.GetNodeOrNull<Control>("Screen") is { Visible: true };

    private bool HouseFrameReaderCurrent() => IsInsideTree() && !IsQueuedForDeletion()
        && _houseFrameBridge is { } bridge && GodotObject.IsInstanceValid(bridge)
        && ReferenceEquals(_bridge, bridge) && !bridge.IsPhotoWorldPresentationDeferred
        && IsHousePhysicalActionCurrent(bridge, _houseFrameSession, allowModal: true)
        && bridge.PhotoWorldFactObserved(CameraPositionFactId)
        && _houseFramePlayer is { } player && GodotObject.IsInstanceValid(player)
        && ReferenceEquals(GetTree().GetFirstNodeInGroup("player_controller"), player)
        && player.ModalOpen && !player.SessionTransitionActive && !player.VehicleControlled && !player.IsClimbingLadder
        && _world.IsVisibleInTree() && !GetTree().Paused
        && !OtherHouseFrameModalOpen();

    private bool HouseFrameShown() => DisplayServer.WindowIsFocused() &&
        (_houseFrameText.IsVisibleInTree()
         || _houseFrameView is { Current: true } view && GetViewport().GetCamera3D() == view
            && _houseFrameInk is { } mark && mark.IsVisibleInTree() && view.IsPositionInFrustum(mark.GlobalPosition));

    private void ProcessHouseFrameReader(double delta)
    {
        if (!HouseFrameReaderOpen) return;
        if (!HouseFrameReaderCurrent()) { CloseHouseFrameReader(); return; }
        if (_houseFrameSaving || _houseFrameLookSeconds < 0) return;
        var drawn = (ulong)Engine.GetFramesDrawn();
        if (drawn == _houseFrameLastDrawn) return;
        _houseFrameLastDrawn = drawn;
        if (!HouseFrameShown()) return;
        // A slow frame, a hidden view or a press immediately followed by
        // Back cannot stand in for actually seeing the mark.
        _houseFrameLookSeconds += Math.Clamp(delta, 0, .1);
        if (_houseFrameLookSeconds >= (_houseFrameText.Visible ? 5.0 : 1.8))
            ConfirmHouseFrameReading();
    }

    private void LeaveHouseFrameReading()
    {
        if (_houseFrameSaving || !HouseFrameReaderOpen) return;
        if (_houseFrameLookSeconds >= .55 && HouseFrameReaderCurrent() && HouseFrameShown())
            ConfirmHouseFrameReading();
        else CloseHouseFrameReader();
    }

    private void OnHouseFrameBoundary(string boundary)
    {
        if (boundary == "load-start") CloseHouseFrameReader();
    }

    private async void ConfirmHouseFrameReading()
    {
        if (_houseFrameSaving || !HouseFrameReaderCurrent() || _houseFrameBridge is not { } bridge
            || bridge.PhotoWorldFactObserved(FrameFactId)) return;
        var request = _houseFrameRequest;
        var session = _houseFrameSession;
        _houseFrameSaving = true;
        _houseFrameLookSeconds = -1;
        _houseFrameClose.Disabled = true;
        var committed = false;
        try
        {
            // The authored frame fact still requires the legacy clearance
            // fact. A save between commits resumes at the second step.
            if (!bridge.PhotoWorldFactObserved(ClothFactId))
                await bridge.DispatchInteractionAsync(ClothInteractionId);
            if (!IsInstanceValid(this) || !ReferenceEquals(request, _houseFrameRequest)) return;
            if (HouseFrameReaderCurrent() && HouseFrameShown() && bridge.PhotoWorldFactObserved(ClothFactId)
                && !bridge.PhotoWorldFactObserved(FrameFactId) && bridge.IsInteractionAvailable(FrameInteractionId))
                committed = await bridge.DispatchInteractionAsync(FrameInteractionId);
        }
        catch (Exception error) { GD.PushWarning($"W03 frame reading failed: {error.Message}"); }
        if (!GodotObject.IsInstanceValid(this) || !ReferenceEquals(request, _houseFrameRequest)) return;
        _houseFrameSaving = false;
        if (!HouseFrameReaderCurrent()) { CloseHouseFrameReader(); return; }
        if (!committed || !bridge.PhotoWorldFactObserved(FrameFactId))
        {
            _houseFrameStatus.Text = "Не удалось сохранить запись.";
            _houseFrameStatus.Visible = true;
            RefitHouseFrameReader();
            _houseFrameClose.Disabled = false;
            _houseFrameClose.GrabFocus();
            return;
        }
        var player = _houseFramePlayer;
        CloseHouseFrameReader();
        if (ReferenceEquals(session, bridge.SessionIdentity) && player is not null && GodotObject.IsInstanceValid(player))
        {
            UiFoley.PlayTitlePhrase(this, "FrameMemory", 8.73f, -18f, end: 11.73, fadeOut: .4);
            player.ShowRemark("Айдар", "«М»… Спрошу у әби.");
        }
    }

    private void CloseHouseFrameReader()
    {
        if (!HouseFrameReaderOpen) return;
        var bridge = _houseFrameBridge;
        var player = _houseFramePlayer;
        var releaseModal = IsInsideTree() && bridge is not null && GodotObject.IsInstanceValid(bridge)
            && ReferenceEquals(_houseFrameSession, bridge.ProjectionSessionIdentity)
            && player is not null && GodotObject.IsInstanceValid(player)
            && ReferenceEquals(GetTree().GetFirstNodeInGroup("player_controller"), player)
            && !OtherHouseFrameModalOpen();
        if (bridge is not null && GodotObject.IsInstanceValid(bridge)) bridge.PlayTimeBoundary -= OnHouseFrameBoundary;
        if (_houseFrameView is { } view && IsInstanceValid(player)) player!.CloseReplyView(view);
        else if (IsInstanceValid(_houseFrameView)) _houseFrameView!.QueueFree();
        _houseFrameView = null;
        _houseFrameReader!.Visible = false;
        _houseFrameBridge = null; _houseFrameSession = null; _houseFramePlayer = null;
        _houseFrameRequest = null; _houseFrameSaving = false;
        if (releaseModal) player!.SetModalOpen(false);
    }

    private void ExitHouseFrameReader()
    {
        CloseHouseFrameReader();
        if (_houseFrameViewport is { } viewport && GodotObject.IsInstanceValid(viewport))
            viewport.SizeChanged -= RefitHouseFrameReader;
        _houseFrameViewport = null;
    }
}
