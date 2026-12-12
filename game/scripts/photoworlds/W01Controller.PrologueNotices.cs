using System;
using System.Text.Json.Nodes;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private const string NoticesKey = "prologue/stop-notices";
    private const string NoticesTexturePath = "res://assets/textures/prologue/stop_notices_v2.png";
    private InteractionTarget? _noticesTarget;
    private CanvasLayer? _noticesReader;
    private TextureRect? _noticesImage;
    private Button? _noticesClose;
    private Label? _noticesControls;
    private FirstPersonController? _noticesPlayer;
    private bool _noticesSaving;
    private bool _noticesRead;
    private bool _noticesOpen;

    // Shared with the torn-paper clue in the forester's hut.
    private Texture2D? _noticeArt;

    // Aim at the paper itself. The player can stand on either side of the bench.
    private Vector3 NoticePoint => _noticesTarget is { } board && GodotObject.IsInstanceValid(board)
        ? ToLocal(board.GlobalPosition) : StopPoint(-2.1f, -3.5f, 1.6f);

    private void BuildPrologueNotices()
    {
        if (_stop?.GetNodeOrNull<Node3D>("Shelter") is not { } shelter) return;
        if (shelter.GetNodeOrNull<Node3D>("LayeredNotices") is not null) return;

        var board = new Node3D { Name = "LayeredNotices" };
        shelter.AddChild(board);

        var frame = new StandardMaterial3D
        {
            AlbedoColor = new Color("594a39"), Roughness = .96f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        void Rail(string name, Vector3 size, Vector3 at)
        {
            board.AddChild(new MeshInstance3D
            {
                Name = name, Mesh = new BoxMesh { Size = size }, Position = at,
                MaterialOverride = frame, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        Rail("NoticeboardBacking", new Vector3(2.48f, 1.38f, .075f), new Vector3(0f, 1.61f, -.402f));
        Rail("NoticeboardTopRail", new Vector3(2.55f, .075f, .09f), new Vector3(0f, 2.29f, -.385f));
        Rail("NoticeboardBottomRail", new Vector3(2.55f, .07f, .09f), new Vector3(0f, .93f, -.385f));
        Rail("NoticeboardLeftRail", new Vector3(.075f, 1.4f, .09f), new Vector3(-1.24f, 1.61f, -.385f));
        Rail("NoticeboardRightRail", new Vector3(.075f, 1.4f, .09f), new Vector3(1.24f, 1.61f, -.385f));

        _noticeArt = LoadNoticeArt();
        if (_noticeArt is { } art)
        {
            var imageMaterial = new StandardMaterial3D
            {
                AlbedoTexture = art, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
            };
            board.AddChild(new MeshInstance3D
            {
                Name = "PrintedNoticeSheet", Mesh = new QuadMesh { Size = new Vector2(2.39f, 1.32f) },
                Position = new Vector3(0f, 1.61f, -.348f), MaterialOverride = imageMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        else GD.PushWarning($"Could not load prologue notice art: {NoticesTexturePath}");

        _noticesTarget = new InteractionTarget
        {
            Name = "PrologueStopNotices", Position = new Vector3(0f, 1.61f, -.19f),
            CollisionLayer = 4, CollisionMask = 0,
            InteractionId = "urman.fullgame:local/prologue/stop-notices",
            Prompt = "Проверить листок с синей варежкой",
            PresentationRepeatAvailable = () => _phoneArrived && !_stopLeft && !_nightmareClimax
                && _bridge?.ActiveSceneId == PrologueSceneId && !PhoneVisible,
            PresentationRepeat = BeginNoticesReading
        };
        _noticesTarget.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(2.4f, 1.33f, .22f) }
        });
        shelter.AddChild(_noticesTarget);
        BuildNoticesReader();
    }

    private static Texture2D? LoadNoticeArt()
    {
        if (ResourceLoader.Exists(NoticesTexturePath)
            && ResourceLoader.Load<Texture2D>(NoticesTexturePath) is { } imported)
            return imported;

        // The game can launch before Godot has generated the .import sidecar.
        var sourcePath = ProjectSettings.GlobalizePath(NoticesTexturePath);
        var image = Image.LoadFromFile(sourcePath);
        if (image.IsEmpty()) return null;
        return ImageTexture.CreateFromImage(image);
    }

    private void BuildNoticesReader()
    {
        if (_noticesReader is not null) return;
        _noticesReader = new CanvasLayer { Name = "PrologueNoticeReader", Layer = 91, Visible = false };
        AddChild(_noticesReader);
        var shade = new ColorRect
        {
            Color = new Color(0.025f, 0.035f, 0.04f, .92f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _noticesReader.AddChild(shade);
        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "right", "top", "bottom" })
            margin.AddThemeConstantOverride("margin_" + side, 28);
        shade.AddChild(margin);
        var panel = new PanelContainer { ThemeTypeVariation = UrmanUiTheme.Plate };
        margin.AddChild(panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 12);
        panel.AddChild(column);
        var title = new Label
        {
            Text = "Листок с синей варежкой", HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        title.AddThemeFontOverride("font", UrmanUiTheme.DisplayFont);
        title.AddThemeFontSizeOverride("font_size", 30);
        column.AddChild(title);
        _noticesImage = new TextureRect
        {
            Texture = _noticeArt, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(480f, 300f), MouseFilter = Control.MouseFilterEnum.Ignore
        };
        column.AddChild(_noticesImage);
        var hint = new Label
        {
            Text = "На трёх листках один и тот же парень. Почему бабай спросил именно про варежку?",
            HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        hint.AddThemeFontOverride("font", UrmanUiTheme.BodyFont);
        column.AddChild(hint);
        var controls = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        column.AddChild(controls);
        _noticesControls = new Label
        {
            VerticalAlignment = VerticalAlignment.Center
        };
        _noticesControls.AddThemeFontOverride("font", UrmanUiTheme.BodyFont);
        controls.AddChild(_noticesControls);
        _noticesClose = new Button { Text = "Закрыть", FocusMode = Control.FocusModeEnum.All };
        _noticesClose.Pressed += CloseNoticesReader;
        controls.AddChild(_noticesClose);
    }

    private void BeginNoticesReading()
    {
        if (_noticesOpen || _noticesReader is null || _bridge is not { } bridge
            || bridge.SessionIdentity is not { } session || bridge.ActiveSceneId != PrologueSceneId
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.ModalOpen || PhoneVisible) return;

        _noticesPlayer = player;
        _noticesOpen = true;
        _noticesReader.Visible = true;
        player.SetModalOpen(true);
        _noticesClose?.GrabFocus();
        if (_noticesImage is not null) _noticesImage.Texture = _noticeArt;
        if (_noticesControls is not null)
        {
            var gamepad = player.CurrentInputDevice == "gamepad";
            _noticesControls.Text = $"{InputBindingService.ActionHint("interact", gamepad)} / "
                + $"{InputBindingService.ActionHint("ui_cancel", gamepad)} / "
                + $"{InputBindingService.ActionHint("pause", gamepad)} — закрыть";
        }
        ApplyAccessibilitySettings(player.Accessibility);
        _ = SaveNoticesReadAsync(bridge, session);
    }

    private async System.Threading.Tasks.Task SaveNoticesReadAsync(RuntimeBridge bridge,
        Urman.Core.Runtime.RuntimeKernel session)
    {
        if (_noticesRead || _noticesSaving) return;
        _noticesSaving = true;
        try
        {
            if (await bridge.DispatchWorldPropsAsync(new JsonArray(new JsonObject
                { ["propId"] = NoticesKey, ["read"] = true }))
                && GodotObject.IsInstanceValid(this) && IsInsideTree()
                && GodotObject.IsInstanceValid(bridge) && ReferenceEquals(session, bridge.SessionIdentity)
                && bridge.ActiveSceneId == PrologueSceneId)
                _noticesRead = true;
        }
        catch (Exception error) { GD.PushWarning($"Could not save prologue notice read: {error.Message}"); }
        finally { _noticesSaving = false; }
    }

    private bool HandleNoticesInput(InputEvent e)
    {
        if (!_noticesOpen) return false;
        if (e is InputEventKey { Echo: true }) return true;
        if (e.IsActionPressed("interact") || e.IsActionPressed("ui_cancel") || e.IsActionPressed("pause"))
        {
            CloseNoticesReader();
            GetViewport().SetInputAsHandled();
            return true;
        }
        return false;
    }

    private void CloseNoticesReader()
    {
        if (!_noticesOpen) return;
        _noticesOpen = false;
        if (GodotObject.IsInstanceValid(_noticesReader)) _noticesReader!.Hide();
        if (_noticesPlayer is { } player && GodotObject.IsInstanceValid(player))
            player.SetModalOpen(false);
        _noticesPlayer = null;
    }

    private void TickNotices(FirstPersonController player)
    {
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)) return;
        var active = bridge.ActiveSceneId == PrologueSceneId;
        if (active) _noticesRead = YardMechanism.Flag(bridge.SelectWorldProps(), NoticesKey, "read");
        if (_noticesTarget is { } target && GodotObject.IsInstanceValid(target))
            target.SetPresentationEnabled(active && _phoneArrived && !_stopLeft && !_nightmareClimax
                && !PhoneVisible && !_noticesOpen);
        if (_noticesOpen && (!active || PhoneVisible || player.SessionTransitionActive)) CloseNoticesReader();
    }

    private void ResetNotices()
    {
        CloseNoticesReader();
        _noticesRead = _bridge is { } bridge && bridge.ActiveSceneId == PrologueSceneId
            && YardMechanism.Flag(bridge.SelectWorldProps(), NoticesKey, "read");
        if (GodotObject.IsInstanceValid(_noticesReader)) _noticesReader!.Hide();
    }
}
