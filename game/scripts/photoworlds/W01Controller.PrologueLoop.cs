using System;
using System.Text.Json.Nodes;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    // One physical clearing. Only change the roof when the whole hut is behind the viewer.
    private enum Loop { Door, Crossing, Window, Shoulder, Receiver, Echo, Escape }
    private Loop _loop;
    private bool _coachChecked;
    private double _loopSince;
    private int _echoBeat;
    private ProloguePresence? _doorShadow;
    private double _shadowSeenAt;
    private Node3D? _paneShadow;
    private int _paneTaps;

    // A silhouette on the lit face of the glass, behind the actual crossbars.
    // The wrist stays below the sill. One finger reaches the top pane by itself.
    private void BuildPaneShadow(Node3D roof)
    {
        var hand = _paneShadow = new Node3D { Name = "BehindTheGlass", Visible = false };
        roof.AddChild(hand);
        var dark = new StandardMaterial3D { AlbedoColor = new Color("261710"),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        var shape = new SphereMesh { Radius = .5f, Height = 1, RadialSegments = 12, Rings = 6 };
        void Part(float x, float y, float width, float length, float angle)
        {
            hand.AddChild(new MeshInstance3D { Mesh = shape, MaterialOverride = dark,
                Position = new(x,y,0), Scale = new(width,length,.009f),
                RotationDegrees = new(0,0,angle), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        Part(.025f,.055f,.104f,.26f,10);
        Part(0,.204f,.17f,.228f,-6);
        Part(-.089f,.218f,.047f,.144f,35);
        Part(-.048f,.387f,.038f,.241f,7);
        Part(-.064f,.557f,.032f,.151f,-3);
        Part(-.053f,.674f,.024f,.103f,-10);
        Part(.003f,.348f,.04f,.179f,-3);
        Part(.049f,.328f,.037f,.166f,-13);
        Part(.087f,.288f,.031f,.134f,-21);
    }

    private void TickPaneShadow(Camera3D camera, float gap)
    {
        if (_paneShadow is not { } hand || _foresterHut is not { } hut) return;
        var point = hut.ToGlobal(new Vector3(.91f,1.51f,1.75f));
        if (!_accessibility.ReducedMotion && gap is > 5 and < 14)
        {
            var rise = 1-Mathf.SmoothStep(8,14,gap);
            hand.Position = new(.92f,1.06f-.74f*(1-rise),1.747f);
            hand.Visible = true;
        }
        else hand.Visible = false;
        if (_paneTaps >= 3 || gap > 10 || (-camera.GlobalBasis.Z).Dot(camera.GlobalPosition.DirectionTo(point)) < .75f) return;
        if (_paneTaps == 0) _paneStart = _nightmareElapsed;
        if (_nightmareElapsed - _paneStart < (_paneTaps switch { 0 => 0, 1 => .28, _ => .82 })) return;
        UiFoley.PlayWorld(this, point, "wood_tap", -4, 18, 5);
        if (_paneTaps++ == 0 && _accessibility.Subtitles) ShowNightmareThought("[Стук по стеклу]", 1.25);
    }
    private double _paneStart;
    private Node3D? _bearing;
    private Label? _direction;
    private static Vector3 LoopCrossing => PrologueRoutePoint(27, 0, 1);
    private static Vector3 LoopShoulder => HutTrailPoint(.34f) + Vector3.Up;

    private bool SeekingNotice => !_noticesRead && !_stopLeft && _noticesTarget is not null && _loop == Loop.Door;

    private string LoopInstruction() => _loop switch
    {
        Loop.Crossing => "Идите к фонарю на тропе",
        Loop.Window => "Вернитесь к окну сторожки",
        Loop.Shoulder => "Идите на шаги к фонарю у дороги",
        Loop.Receiver => "Подойдите к приёмнику",
        Loop.Echo => "Прислушаться у двери",
        Loop.Escape => "Отведите ветку на тропе",
        _ when SeekingNotice => "К объявлениям под навесом",
        _ => "Постучите в дверь сторожки"
    };

    private void SetLoop(Loop phase, bool save = true)
    {
        if (_doorShadow is { } shadow && GodotObject.IsInstanceValid(shadow)) shadow.Hide();
        _paneShadow?.Hide();
        _paneTaps = 0;
        _loop = phase;
        _loopSince = _nightmareElapsed;
        _echoBeat = 0;
        _shadowSeenAt = -1;
        if (_bearing is null)
        {
            _bearing = new Marker3D { Name = "PrologueBearing" };
            AddChild(_bearing);
        }
        _bearing.Position = phase switch
        {
            Loop.Crossing => LoopCrossing,
            Loop.Shoulder => LoopShoulder,
            Loop.Receiver => HutRadioPoint,
            Loop.Escape => BranchF01,
            _ => HutTrailPoint(1f) + Vector3.Up
        };
        if (phase == Loop.Window)
        {
            if (_prologueHutLamp is { } lamp) lamp.LightEnergy = 1.65f;
            if (_prologueHutGlass is { } glass)
            {
                glass.EmissionEnabled = true;
                glass.AlbedoColor = new Color("a67742");
            }
        }
        if (save && phase != Loop.Echo) SaveLoop(phase);
    }

    private async void SaveLoop(Loop phase)
    {
        if (_bridge is not { ActiveSceneId: PrologueSceneId } bridge) return;
        try
        {
            if (!await bridge.DispatchWorldPropsAsync(new JsonArray(new JsonObject
                { ["propId"] = "prologue/coach", ["arrived"] = true, ["trail"] = (int)phase })))
                GD.PushWarning("Could not save prologue trail position.");
        }
        catch (Exception e) { GD.PushWarning($"Prologue trail: {e.Message}"); }
    }

    private void RestoreForestLoop(bool moved)
    {
        if (_bridge is not { } bridge) return;
        var props = bridge.SelectWorldProps();
        var arrived = YardMechanism.Flag(props, "prologue/coach", "arrived");
        var knocked = YardMechanism.Flag(props, PrologueHutKey, "knocked");
        var phase = moved ? Loop.Escape : knocked ? Loop.Crossing : Loop.Door;
        if (arrived && knocked && !moved && props.GetProperty("prologue/coach").TryGetProperty("trail", out var value)
            && value.TryGetInt32(out var step) && step >= (int)Loop.Crossing && step <= (int)Loop.Escape)
            phase = step == (int)Loop.Echo ? Loop.Receiver : (Loop)step;
        if (phase >= Loop.Receiver) RevealHutRuin();
        else if (phase != Loop.Door) RestoreHutKnock();
        if (knocked || moved)
        {
            _stopFired[1] = _stopFired[2] = true;
            _stopCardLabel?.Hide();
        }
        else _stopCardLabel?.Show();
        SetLoop(phase, !arrived && !DevForestCaptureActive);
    }

    private void BeginForestLoop()
    {
        SetLoop(Loop.Crossing);
        PlayNightmareSample("res://assets/audio/act1/sound_mood/laughter.wav", ToGlobal(LoopCrossing), -7, 36, 9);
        if (_accessibility.Subtitles) ShowNightmareThought("[Смех за спиной]", 2);
    }

    private void TickForestLoop(FirstPersonController player, Vector2 feet, bool moved)
    {
        if (_bearing is null || _stopCard is null || GetViewport().GetCamera3D() is not { } camera) return;
        if (_direction is null)
        {
            _direction = new Label { Name = "TrailDirection", AnchorLeft = .5f, AnchorRight = .5f,
                OffsetLeft = -380, OffsetRight = 380, OffsetTop = 42, OffsetBottom = 82,
                HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
            _direction.AddThemeFontSizeOverride("font_size", 23);
            _direction.AddThemeConstantOverride("outline_size", 5);
            _direction.AddThemeColorOverride("font_color", new Color("fff3db"));
            _direction.AddThemeStyleboxOverride("normal", new StyleBoxFlat {
                BgColor = new Color(.035f,.055f,.065f,.72f), CornerRadiusTopLeft = 7,
                CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7 });
            _direction.VerticalAlignment = VerticalAlignment.Center;
            AccessibilityPresentation.ApplyToControl(_direction, _accessibility);
            _stopCard.AddChild(_direction);
        }
        var age = _nightmareElapsed - _loopSince;
        var signal = _loop == Loop.Door && !_stopLeft && _stopSignalAt >= 0 && !_answeredSignal;
        var beat = (_nightmareElapsed - _stopSignalAt) % 7;
        var flash = signal && (_accessibility.ReducedMotion || beat is < .34 or >= .78 and < 1.15);
        TickBeacons(_loop == Loop.Crossing, flash || _loop == Loop.Shoulder,
            signal ? _nightmareElapsed - _stopSignalAt : age);
        if (moved)
        {
            var (progress, lateral) = PrologueRouteProgress(feet);
            var relative = camera.ToLocal(ToGlobal(PrologueRoutePoint(progress + 9, 0, 1)));
            var steer = relative.Z > 0 || Math.Abs(lateral) > 4;
            var instruction = PursuitInstruction(player);
            _direction.Visible = !_nightmareClimax && instruction.Length > 0;
            _direction.Text = (steer ? relative.X < 0 ? "←   " : "→   " : "") + instruction;
            return;
        }
        var goal = LoopInstruction();
        var porch = HutTrailPoint(1f) + Vector3.Up;
        var inside = _foresterHut is { } building && building.ToLocal(camera.GlobalPosition).Z < 2.2f;
        if (_loop == Loop.Door)
        {
            _bearing.Position = SeekingNotice ? NoticePoint : porch;
            if (!_stopLeft && !SeekingNotice) goal = "Перейдите дорогу к свету в окне";
        }
        if (_loop == Loop.Receiver)
        {
            var approach = !inside && feet.DistanceTo(new Vector2(porch.X,porch.Z)) > 1.5f;
            _bearing.Position = approach ? porch : HutRadioPoint;
            if (approach) goal = "Вернитесь к двери сторожки";
        }
        if (_loop == Loop.Escape)
        {
            _bearing.Position = inside ? porch : BranchF01;
            if (inside) goal = "Выйдите через дверь";
        }
        var at = _bearing.Position;
        var gap = feet.DistanceTo(new Vector2(at.X, at.Z));
        if (_loop == Loop.Window) TickPaneShadow(camera, gap);
        var local = camera.ToLocal(_bearing.GlobalPosition);
        var arrow = local.X < 0 ? "←" : "→";
        if (SeekingNotice && gap < 2.8f) goal = "Найдите листок с синей варежкой";
        if (local.Z > 0) goal = "Обернитесь  ·  " + goal;
        else if (Math.Abs(local.X) < -.25f*local.Z) arrow = "↑";
        _direction.Visible = !PhoneVisible && !_noticesOpen && _loop != Loop.Echo
            && (_loop != Loop.Door || (!_prologueHutExtinguished && _phoneArrived))
            && (_loop is Loop.Door or Loop.Escape || age > .85);
        if (_direction.Visible)
        {
            var distance = gap < 2 ? "" : $"   ·   {Mathf.CeilToInt(gap)} м";
            _direction.Text = $"{arrow}   {goal}{distance}";
        }
        switch (_loop)
        {
            case Loop.Crossing when gap < 4:
                SetLoop(Loop.Window);
                UiFoley.PlayWorld(this, ToGlobal(HutTrailPoint(1)), "door_creak", -4, 34, 9);
                ShowNightmareThought("Я же видел, как он погас.", 2);
                break;
            case Loop.Window when gap < 5:
                CutHutLight();
                SetLoop(Loop.Shoulder);
                PlayNightmareSample(NightmareStepsStream, ToGlobal(LoopShoulder), -3, 42, 12);
                if (_accessibility.Subtitles) ShowNightmareThought("[Быстрые шаги в сторону дороги]", 2.3);
                break;
            case Loop.Shoulder when gap < 5:
                if (camera.ToLocal(ToGlobal(PrologueHutPosition + Vector3.Up * 1.8f)).Z < 5)
                {
                    _direction.Visible = true;
                    _direction.Text = "Повернитесь к дороге";
                    break;
                }
                RevealHutRuin();
                SetLoop(Loop.Receiver);
                UiFoley.PlayWorld(this, ToGlobal(HutRadioPoint), "forest/radio_evp", -5, 40, 12);
                PlayPrologueForestVoice(new Vector2(HutRadioPoint.X, HutRadioPoint.Z), "forest-name-call", "«Айдар…»", -2, 45);
                break;
            case Loop.Receiver when gap < 2 && _foresterHut is { } hut && hut.ToLocal(camera.GlobalPosition).Z < 1.65f:
                SetLoop(Loop.Echo);
                _direction.Hide();
                UiFoley.PlayWorld(this, ToGlobal(HutRadioPoint), "forest/strange_clicks", -8, 8, 2);
                ShowNightmareThought("Он же не подключён…", 1.65);
                break;
            case Loop.Echo:
                if (_echoBeat < 3 && age >= (_echoBeat switch { 0 => 1.4, 1 => 1.68, _ => 2.22 }))
                {
                    UiFoley.PlayWorld(this, ToGlobal(HutTrailPoint(1)), "wood_tap", -2, 25, 4);
                    _echoBeat++;
                }
                if (age >= 2.7 && _echoBeat == 3)
                {
                    _echoBeat++;
                    if (_accessibility.Subtitles) ShowNightmareThought("[Тот же стук. Снаружи.]", 2);
                    if (!_accessibility.ReducedMotion && _foresterHut is { } shell)
                    {
                        if (_doorShadow is null)
                        {
                            _doorShadow = new ProloguePresence { Name = "OutsideTheThreshold" };
                            shell.AddChild(_doorShadow);
                        }
                        _doorShadow.Position = new(-.95f,0,3.55f);
                        _doorShadow.Scale = new(1.1f,1.35f,1);
                        _doorShadow.Show();
                    }
                }
                if (_doorShadow is { Visible: true } figure && _foresterHut is { } room)
                {
                    var eye = camera.GlobalPosition;
                    var shoulder = room.ToGlobal(new Vector3(-.95f,1.45f,3.55f));
                    if (_shadowSeenAt < 0 && ((-camera.GlobalBasis.Z).Dot(eye.DirectionTo(shoulder)) > .84f
                        || room.ToLocal(eye).Z > 1.4f || age > 4.7))
                        _shadowSeenAt = age;
                    var retreat = _shadowSeenAt < 0 ? 0f : Mathf.SmoothStep(.15f,.52f,(float)(age-_shadowSeenAt));
                    figure.Position = new(-.95f+retreat*3,0,3.55f+retreat);
                    figure.SetVeil(.98f*(1-retreat),(float)age);
                    if (retreat >= 1)
                    {
                        figure.Hide();
                        UiFoley.PlayWorld(this, shoulder, "forest/rush_close", -4, 18, 5);
                    }
                }
                if (age >= 5.4)
                {
                    SetLoop(Loop.Escape);
                    UiFoley.PlayWorld(this, ToGlobal(BranchF01), "forest/branch_crack", -3, 35, 7);
                    ShowNightmareThought("Следы за сторожкой. Должны выйти к дороге.", 2);
                }
                break;
        }
    }
}
