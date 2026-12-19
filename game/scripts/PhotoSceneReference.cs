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
    private Label _hint = null!;
    private AccessibilitySettingsSnapshot? _presentation;
    private bool _dismissed;
    private string? _forestObservation;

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

    internal void Prepare(FirstPersonController player, RuntimeBridge bridge, object session, string photoId, Texture2D front)
    {
        _player = player;
        _bridge = bridge;
        _session = session;
        _photoId = photoId;
        _front = front;
    }

    public override void _Ready()
    {
        Name = "PhotoSceneReference";
        Layer = 5;
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(root);
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _panel = new PanelContainer
        {
            Name = "AcquiredPhotoFront", MouseFilter = Control.MouseFilterEnum.Ignore,
            ThemeTypeVariation = UrmanUiTheme.Sheet,
            AnchorLeft = .02f, AnchorTop = .46f, AnchorRight = .38f, AnchorBottom = .96f
        };
        root.AddChild(_panel);
        var contents = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _panel.AddChild(contents);
        contents.AddChild(new Label
        {
            Text = _bridge.PhotoBookPhotos().First(photo => photo.PhotoId == _photoId).Title,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore
        });
        contents.AddChild(new TextureRect
        {
            Texture = _front, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore
        });
        _hint = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        contents.AddChild(_hint);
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
        _forestObservation = _photoId == "P-FOREST" && _bridge.PhotoWorldFactObserved("forest_camera_back_seen")
            ? _bridge.ResolveText(W01Controller.ForestCameraBackTextId) : null;
    }

    private void RefreshPresentation()
    {
        if (_presentation != _player.Accessibility)
        {
            _presentation = _player.Accessibility;
            AccessibilityPresentation.ApplyToControl(_panel, _presentation);
        }
        var close = InputBindingService.ActionHint("pause", _player.CurrentInputDevice == "gamepad");
        _hint.Text = _photoId switch
        {
            "P-FOREST" when _forestObservation is not null => $"{_forestObservation} {close} — опустить снимок",
            "P-FOREST" => $"Найдите в лесу сразу три ориентира — раздвоенную берёзу, перекладину и дугу корня. {close} — опустить снимок",
            "P-WATER" => $"Сверьте три опоры и диагональный край настила на снимке с отражением. {close} — опустить снимок",
            "P-HOUSE" => $"Посмотрите на ремешок фотоаппарата, затем на окно дома. Что осталось за краем семейного снимка? {close} — опустить снимок",
            _ => $"Можно идти и осматриваться. {close} — убрать снимок"
        };
    }

    internal void Dismiss()
    {
        if (_dismissed) return;
        _dismissed = true;
        Visible = false;
        QueueFree();
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(_bridge)) _bridge.RuntimeStateChanged -= RefreshAcquiredPhoto;
    }
}
