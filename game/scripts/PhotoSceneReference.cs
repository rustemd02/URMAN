using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

// A temporary front-only reference beside the live view; observation and the
// physical book retain their own owners. It never records a match or a finding.
public partial class PhotoSceneReference : CanvasLayer
{
    private const string ForestSceneId = "urman.fullgame:scene/pw-forest";
    private const string RiverSceneId = "urman.fullgame:scene/pw-river";
    private const string HouseSceneId = "urman.fullgame:scene/pw-house";
    private FirstPersonController _player = null!;
    private RuntimeBridge _bridge = null!;
    private object _session = null!;
    private string _photoId = string.Empty;
    private Texture2D _front = null!;
    private PanelContainer _panel = null!;
    private Label _caption = null!;
    private Label _hint = null!;
    private AccessibilitySettingsSnapshot? _presentation;
    private bool _dismissed;
    private bool _loosePrint;
    private string? _closeBinding;

    internal bool IsRaisedFor(FirstPersonController player, RuntimeBridge bridge, object session, string photoId) =>
        !_dismissed && Visible && ReferenceEquals(_player, player) && ReferenceEquals(_bridge, bridge)
        && ReferenceEquals(_session, session) && _photoId == photoId;

    internal bool CoversWorldPoint(Camera3D camera, Vector3 point) =>
        Visible && _panel.IsVisibleInTree() && !camera.IsPositionBehind(point)
        && _panel.GetGlobalRect().HasPoint(camera.UnprojectPosition(point));

    internal static bool CanShow(FirstPersonController player, RuntimeBridge bridge, string photoId, bool allowJournalModal) =>
        GodotObject.IsInstanceValid(player) && player.IsInsideTree() && !player.IsQueuedForDeletion()
        && !player.SessionTransitionActive && !player.InIntro
        && (allowJournalModal || !player.ModalOpen) && !player.VehicleControlled && !player.IsClimbingLadder
        && GodotObject.IsInstanceValid(bridge) && bridge.IsInsideTree() && !bridge.IsQueuedForDeletion()
        && bridge.CanInspectReceivedPhotoBook && MatchesMountedScene(player, bridge, photoId)
        && bridge.SessionIdentity is { } session
        && ReferenceEquals(session, bridge.PhotoWorldPresentationIdentity)
        && ReferenceEquals(player.GetTree().GetFirstNodeInGroup("player_controller"), player)
        && ReferenceEquals(player.GetTree().GetFirstNodeInGroup("runtime_bridge"), bridge)
        && player.GetTree().GetFirstNodeInGroup("carry_coordinator") is not CarryCoordinator { HeldItem: not null }
        && player.GetTree().GetFirstNodeInGroup("carry_coordinator") is not CarryCoordinator { ActionInProgress: true }
        && bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == photoId);

    private static bool MatchesMountedScene(FirstPersonController player, RuntimeBridge bridge, string photoId) =>
        player.GetTree().GetFirstNodeInGroup("zone_manager") is Main main && (photoId switch
        {
            "P-FOREST" or "S-SCHOOL" => bridge.ActiveSceneId == ForestSceneId
                && main.ActiveZoneScenePath == "res://scenes/photoworlds/W01/W01.tscn",
            "P-WATER" => bridge.ActiveSceneId == RiverSceneId
                && main.ActiveZoneScenePath == "res://scenes/photoworlds/W02/W02.tscn",
            "P-HOUSE" => bridge.ActiveSceneId == HouseSceneId && main.IsMountedW03()
                && main.ActiveZoneScenePath == "res://scenes/photoworlds/W03/W03.tscn",
            _ => false
        });

    internal void Prepare(FirstPersonController player, RuntimeBridge bridge, object session, string photoId, Texture2D front,
        bool loosePrint = false)
    {
        _player = player;
        _bridge = bridge;
        _session = session;
        _photoId = photoId;
        _front = front;
        _loosePrint = photoId == "P-WATER" && loosePrint;
    }

    public override void _Ready()
    {
        Name = "PhotoSceneReference";
        Layer = 5;
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(root);
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        // The only trace of the old landing runs left from the three posts.
        // The print must leave that side of the water visible for comparison.
        var compareWater = _photoId == "P-WATER" && !_loosePrint;
        // Keep the fork on the left of the clearing visible above the paper.
        var forest = _photoId == "P-FOREST";
        _panel = new PanelContainer
        {
            Name = "AcquiredPhotoFront", MouseFilter = Control.MouseFilterEnum.Ignore,
            ThemeTypeVariation = UrmanUiTheme.Sheet,
            AnchorLeft = compareWater ? .62f : .02f, AnchorTop = forest ? .605f : .46f,
            AnchorRight = compareWater ? .98f : forest ? .325f : .38f, AnchorBottom = .96f
        };
        root.AddChild(_panel);
        var contents = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        contents.AddThemeConstantOverride("separation", UrmanUiTheme.Space.S);
        _panel.AddChild(contents);
        var photo = _bridge.PhotoBookPhotos().First(item => item.PhotoId == _photoId);
        contents.AddChild(new TextureRect
        {
            Texture = _front, AccessibilityName = photo.Title, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Material = _loosePrint ? WaterPrint.CloseUpMaterial()
                : WaterPrint.HeldPrint(photo.HasTideMark),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore
        });
        var footer = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        footer.AddThemeConstantOverride("separation", UrmanUiTheme.Space.M);
        contents.AddChild(footer);
        _caption = new Label
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 2.4f,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _caption.AddThemeFontSizeOverride("font_size", 28);
        _caption.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        footer.AddChild(_caption);
        _hint = new Label
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, HorizontalAlignment = HorizontalAlignment.Right,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _hint.AddThemeFontOverride("font", UrmanUiTheme.BodyBoldFont);
        _hint.AddThemeFontSizeOverride("font_size", UrmanUiTheme.Size.Subtitle);
        _hint.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        footer.AddChild(_hint);
        _bridge.RuntimeStateChanged += RefreshAcquiredPhoto;
        RefreshAcquiredPhoto();
        RefreshPresentation();
    }

    public override void _Process(double delta)
    {
        if (_dismissed) return;
        if (!GodotObject.IsInstanceValid(_bridge) || !GodotObject.IsInstanceValid(_player)
            || _player.SessionTransitionActive || !ReferenceEquals(_session, _bridge.SessionIdentity)
            || !_bridge.CanInspectReceivedPhotoBook || !MatchesMountedScene(_player, _bridge, _photoId)
            || !ReferenceEquals(_session, _bridge.PhotoWorldPresentationIdentity)
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("player_controller"), _player)
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("runtime_bridge"), _bridge))
        {
            Dismiss();
            return;
        }
        var carry = GetTree().GetFirstNodeInGroup("carry_coordinator") as CarryCoordinator;
        if ((_photoId is "P-WATER" or "P-HOUSE") && (_player.ModalOpen || _player.VehicleControlled || _player.IsClimbingLadder
            || carry is { HeldItem: not null } or { ActionInProgress: true }
            || MainMenuUi.AnyUndismissed(GetTree())
            || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
            || GetTree().GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true }))
        {
            Dismiss();
            return;
        }
        Visible = !_player.ModalOpen && !_player.VehicleControlled && !_player.IsClimbingLadder
            && carry is not { HeldItem: not null } and not { ActionInProgress: true };
        RefreshPresentation();
    }

    public override void _Input(InputEvent inputEvent)
    {
        // Polled gameplay actions ignore SetInputAsHandled: a remapped B must
        // not dismiss the photo and also interact or jump in the same frame.
        if (_dismissed || !Visible || !_player.IsInsideTree() || _player.ModalOpen
            || !ReferenceEquals(_session, _bridge.SessionIdentity)
            || !(inputEvent.IsActionPressed("pause") || inputEvent.IsActionPressed("ui_cancel"))
            || InputBindingService.RemappableActions.Any(action => action != "pause"
                && inputEvent.IsActionPressed(action))
            || !CanShow(_player, _bridge, _photoId, allowJournalModal: false)) return;
        Dismiss();
        GetViewport().SetInputAsHandled();
    }

    private void RefreshAcquiredPhoto()
    {
        if (!_bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == _photoId)) Dismiss();
        _caption.Text = _photoId switch
        {
            "P-FOREST" when _bridge.PhotoWorldFactObserved("forest_camera_back_seen") => W01Controller.ForestCameraObservation,
            "P-FOREST" => "Где стоял Марат?",
            "P-WATER" when _loosePrint => "Уголок мокрый. А ящик под ним сухой…",
            "P-WATER" => "Вода слева от трёх столбов.",
            "P-HOUSE" => "Под яблоней стоит пустой стул.",
            _ => string.Empty
        };
        _caption.Visible = _caption.Text.Length > 0;
    }

    private void RefreshPresentation()
    {
        if (_presentation != _player.Accessibility)
        {
            _presentation = _player.Accessibility;
            AccessibilityPresentation.ApplyToControl(_panel, _presentation);
            var contrast = _presentation.HighContrast;
            if (contrast) _panel.RemoveThemeStyleboxOverride("panel");
            else _panel.AddThemeStyleboxOverride("panel", UrmanUiTheme.PaperBox(UrmanUiTheme.Space.Xl, UrmanUiTheme.Space.L));
            _caption.AddThemeFontOverride("font", contrast ? UrmanUiTheme.BodyBoldFont : UrmanUiTheme.HandBoldFont);
            var ink = contrast ? UrmanUiTheme.HighContrast.Text : UrmanUiTheme.PaperInk;
            _caption.AddThemeColorOverride("font_color", ink);
            _hint.AddThemeColorOverride("font_color", ink);
        }
        var close = InputBindingService.ActionHint("pause", _player.CurrentInputDevice == "gamepad");
        if (_closeBinding == close) return;
        _closeBinding = close;
        _hint.Text = (close == "[Escape]" ? "Esc" : close.Trim('[', ']')) + "  Опустить";
    }

    internal void Dismiss()
    {
        if (_dismissed) return;
        _dismissed = true;
        Visible = false;
        // W01 looks up the replacement by name before QueueFree runs at frame end.
        Name = "DismissedPhotoSceneReference";
        QueueFree();
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(_bridge)) _bridge.RuntimeStateChanged -= RefreshAcquiredPhoto;
    }
}
