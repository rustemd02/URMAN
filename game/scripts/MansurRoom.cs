using Godot;
using System.Text.Json;

namespace Urman.Godot;

// Standalone entry point. The launcher supplies its own protected profile.
// Only the desktop projection is transferred between visits, never quest data.
public partial class MansurRoom : Node
{
    private readonly RuntimeBridge _bridge = new();
    private OldPcUi _ui = null!;
    private Control _screen = null!;
    private Button? _seat;
    private Camera3D _camera = null!;
    private string _last = "";
    private bool _canSave;
    private static string DesktopPath => ProjectSettings.GlobalizePath("user://mansur-desktop.json");

    public override async void _Ready()
    {
        GetWindow().Title = "Кара-Урман   •   Компьютер Мансура";
        AddChild(_bridge);
        var args = OS.GetCmdlineUserArgs();
        bool internet = args.FirstOrDefault() == "--internet";
        if (!internet) BuildRoom();
        var layer = new CanvasLayer { Layer = -1 };
        AddChild(layer);
        var button = _seat = new Button { Text = "  Сесть за компьютер   [Enter]     •     Осмотреть   [←  →]     •     Весь стол   [↑]  " };
        button.AddThemeFontSizeOverride("font_size",25);
        button.CustomMinimumSize = new(0,55);
        layer.AddChild(button);
        button.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        button.Position -= new Vector2(0,75);
        button.Pressed += Enter;
        button.Visible = !internet;
        _ui = GD.Load<PackedScene>("res://scenes/ui/old_pc_ui.tscn").Instantiate<OldPcUi>();
        AddChild(_ui);
        _screen = _ui.GetNode<Control>("Screen");
        _screen.VisibilityChanged += () =>
        {
            if (internet && !_screen.Visible)
            {
                Store();
                GetTree().Quit();
                return;
            }
            button.Visible = !_screen.Visible;
            GetViewport().Disable3D = _screen.Visible;
        };
        if (File.Exists(DesktopPath))
        {
            try
            {
                _last = File.ReadAllText(DesktopPath);
                using var doc = JsonDocument.Parse(_last);
                await _bridge.HandleOldPcInputAsync(JsonSerializer.SerializeToElement(new { type = "desktop", desktop = doc.RootElement }));
            }
            catch (Exception ex)
            {
                GD.PrintErr("Профиль компьютера оставлен без изменений: "+ex.Message);
                if (internet) { Enter(); _ui.NavigateBrowser("home"); }
                else button.Text = "Открыть без сохранения [Enter]";
                return;
            }
        }
        _canSave = true;
        var timer = new global::Godot.Timer { WaitTime = 2, Autostart = true };
        timer.Timeout += Store;
        AddChild(timer);
        if (internet)
        {
            Enter();
            _ui.NavigateBrowser(args.ElementAtOrDefault(1) ?? "home");
        }
    }

    private void BuildRoom()
    {
        AddChild(new StyleBenchmarkZone { ZoneKind = StyleBenchmarkZone.BenchmarkKind.HouseOldPc });
        _camera = new Camera3D { Current = true, Attributes = new CameraAttributesPractical { ExposureMultiplier = .78f }, Fov = 52, Near = .035f };
        AddChild(_camera);
        SetView(0);
        AddChild(new OmniLight3D { Position = new(-.46f,1.93f,-1.84f), LightColor = new("ffebce"),
            LightEnergy = .12f, OmniRange = 2.4f, ShadowEnabled = true });
    }

    private void Enter()
    {
        _ui.Open(_bridge);
        if (_bridge.OldPcState().GetProperty("desktop").GetProperty("windows").GetArrayLength() == 0) _ui.CloseApplication("archive");
    }

    private void Store()
    {
        if (!_canSave) return;
        var json = _bridge.OldPcState().GetProperty("desktop").GetRawText();
        if (json == _last) return;
        File.WriteAllText(DesktopPath+".tmp",json);
        File.Move(DesktopPath+".tmp",DesktopPath,true);
        _last = json;
    }
    public override void _Notification(int what)
    {
        if (what != NotificationWMCloseRequest || !_canSave) return;
        _ui.FlushRoom();
        Store();
    }
    private int _angle;
    private void SetView(int angle)
    {
        _angle = Math.Clamp(angle,-2,3);
        if (_seat != null)
        {
            _seat.SetAnchorsAndOffsetsPreset(_angle==2 ? Control.LayoutPreset.BottomLeft : Control.LayoutPreset.CenterBottom);
            _seat.Position+=new Vector2(_angle==2 ? 28 : 0,-51);
        }
        if (_angle == 3)
        {
            _camera.Position = new(.04f,1.65f,-.13f);
            _camera.LookAt(new(0,1.055f,-2.53f));
            return;
        }
        if (Math.Abs(_angle)==2)
        {
            int side = Math.Sign(_angle);
            _camera.Position = new(side*2.15f,1.44f,-1.26f);
            _camera.LookAt(new(side*1.19f,side>0 ? .858f : .98f,-2.45f));
            return;
        }
        _camera.Position = new(-.03f+_angle*.58f,1.46f,-1.44f);
        _camera.LookAt(new(-.03f,1.145f,-2.49f));
    }
    public override void _UnhandledInput(InputEvent e)
    {
        if (_camera == null || _screen.Visible || e is not InputEventKey { Pressed:true, Echo:false } key) return;
        switch(key.Keycode)
        {
            case Key.Enter: Enter(); break;
            case Key.Up: SetView(3); break;
            case Key.Down: SetView(0); break;
            case Key.Left: SetView(_angle==3 ? -2 : _angle-1); break;
            case Key.Right: SetView(_angle==3 ? 2 : _angle+1); break;
            case Key.Escape: Store(); GetTree().Quit(); break;
        }
    }
}
