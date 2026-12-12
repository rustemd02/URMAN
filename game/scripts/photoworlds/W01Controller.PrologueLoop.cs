using System;
using System.Text.Json.Nodes;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    // One physical clearing. Only change the roof when the whole hut is behind the viewer.
    private enum Loop { Door = 0, Crossing = 1, Receiver = 4, Echo = 5, Escape = 6 }
    private Loop _loop;
    private bool _coachChecked;
    private double _loopSince;
    private int _echoBeat;
    private ProloguePresence? _doorShadow;
    private double _shadowSeenAt;
    private Node3D? _paneShadow;
    private double _nextForestCue;
    private double _nextBranchTry;
    private double _phoneReachedAt, _phoneSeenAt;
    private float _nearestCue;
    private AudioStreamPlayer3D? _passingFeet;
    private Vector3 _feetFrom, _feetTo;
    private double _feetSince;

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

    private void TickPaneShadow(float gap)
    {
        if (_paneShadow is not { } hand || _foresterHut is null) return;
        if (!_accessibility.ReducedMotion && gap is > 5 and < 14)
        {
            var rise = 1-Mathf.SmoothStep(8,14,gap);
            hand.Position = new(.92f,1.06f-.74f*(1-rise),1.747f);
            hand.Visible = true;
        }
        else hand.Visible = false;
    }
    private Node3D? _bearing;
    private static Vector3 LoopCrossing => PrologueRoutePoint(27, 2.1f, 1);

    private string LoopInstruction() => _loop switch
    {
        Loop.Crossing => "Телефон в снегу",
        Loop.Receiver => "Подойдите к приёмнику",
        Loop.Echo => "Прислушаться у двери",
        Loop.Escape => "По свежим следам за дом",
        _ => "Подойдите к окну сторожки"
    };

    private void SetLoop(Loop phase, bool save = true)
    {
        if (_doorShadow is { } shadow && GodotObject.IsInstanceValid(shadow)) shadow.Hide();
        _paneShadow?.Hide();
        _nextForestCue = phase == Loop.Door ? 7.6 : 6.5;
        _nearestCue = float.MaxValue;
        _nextBranchTry = 0;
        _phoneReachedAt = _phoneSeenAt = -1;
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
            Loop.Crossing => LostPhonePoint,
            Loop.Receiver => HutRadioPoint,
            Loop.Escape => BranchF01,
            _ => HutTrailPoint(1f) + Vector3.Up
        };
        if (phase == Loop.Crossing) RingInForest(LostPhonePoint);
        else StopForestRing();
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
            // The two extra walks to the window and shoulder used to occupy slots 2 and 3.
            phase = step switch { 2 or 3 => Loop.Crossing, (int)Loop.Echo => Loop.Receiver, _ => (Loop)step };
        if (phase >= Loop.Receiver) RevealHutRuin();
        else if (phase != Loop.Door) RestoreHutKnock();
        SetLoop(phase, !arrived && !DevForestCaptureActive);
    }

    private void BeginForestLoop()
    {
        SetLoop(Loop.Crossing);
        MovingFootsteps(HutTrailPoint(.97f) + Vector3.Up*.15f, LostPhonePoint);
    }

    private void MovingFootsteps(Vector3 start, Vector3 end)
    {
        if (GodotObject.IsInstanceValid(_passingFeet)) _passingFeet!.QueueFree();
        _feetSince = _nightmareElapsed;
        _feetFrom = start;
        _feetTo = end;
        _passingFeet = PlayNightmareSample(NightmareStepsStream, ToGlobal(start), -9, 45, 8);
        if (_passingFeet is { } steps) steps.MaxDb = -11f;
    }

    private void TickForestLoop(Vector2 feet, bool moved)
    {
        if (_bearing is null || GetViewport().GetCamera3D() is not { } camera) return;
        var age = _nightmareElapsed - _loopSince;
        TickBranchMist(moved,age);
        TickEscapeTracks(_loop == Loop.Escape || moved);
        TickBeacons(_loop == Loop.Crossing, age);
        if (_radioGlow is { } radio && GodotObject.IsInstanceValid(radio))
        {
            float pulse = _accessibility.ReducedMotion ? 0 : .095f*Mathf.Sin((float)age*7);
            radio.LightEnergy = _loop == Loop.Receiver ? .94f + pulse : .045f;
            if (_radioDialGlow is { } dial) dial.EmissionEnergyMultiplier = _loop == Loop.Receiver ? 1.32f + pulse : .06f;
        }
        if (GodotObject.IsInstanceValid(_passingFeet))
            _passingFeet!.GlobalPosition = ToGlobal(_feetFrom.Lerp(_feetTo, Mathf.SmoothStep(0,_loop == Loop.Crossing ? 3.45f : 2.4f,(float)(_nightmareElapsed-_feetSince))));
        if (moved) return;

        var target = _bearing.Position;
        var gap = feet.DistanceTo(new Vector2(target.X,target.Z));
        var inside = _foresterHut is { } house && house.ToLocal(camera.GlobalPosition)
            is { X: > -1.99f and < 1.99f, Z: > -1.72f and < 1.71f };
        // Reward movement with silence. Repeat only for a lost or stationary listener.
        if (gap < _nearestCue - 2f)
        {
            _nearestCue = gap;
            if (age > 1 && _loop != Loop.Door) _nextForestCue = Math.Max(_nextForestCue, age + 5.5);
        }
        if (age >= _nextForestCue && !PhoneVisible && _loop != Loop.Echo)
        {
            _nextForestCue = age + 11.5;
            if (_loop == Loop.Receiver)
                UiFoley.PlayWorld(this, ToGlobal(target), "forest/radio_evp", -5, 50, 16);
            else if (_loop == Loop.Escape)
                PlayNightmareSample(NightmareStepsStream, ToGlobal(target), -4, 55, 14);
        }
        if (_loop == Loop.Door && !_prologueHutExtinguished) TickPaneShadow(gap);
        switch (_loop)
        {
            case Loop.Crossing:
                var lamp = LoopCrossing;
                if (_phoneReachedAt < 0 && (gap < 2.65f || feet.DistanceTo(new(lamp.X,lamp.Z)) < 2.1f))
                    _phoneReachedAt = age;
                if (_phoneReachedAt < 0) break;
                var phoneRay = camera.GlobalPosition.DirectionTo(ToGlobal(LostPhonePoint));
                if (gap < 2.35f && (-camera.GlobalBasis.Z).Dot(phoneRay) > .88f && _phoneSeenAt < 0)
                    _phoneSeenAt = age;
                // Give the listener time to look down. A passing or low-vision
                // player still gets the answering voice without precise aiming.
                if ((_phoneSeenAt < 0 || age-_phoneSeenAt < 1.15) && age-_phoneReachedAt < 4.75) break;
                // Keep the phone audible if the player backed up while watching the house.
                var hutCenter = ToGlobal(PrologueHutPosition + Vector3.Up * 1.8f);
                // A steep look at the LCD can put the entire hut above the top
                // edge even though it is still near the camera's depth plane.
                bool outOfFrame = false;
                foreach (var plane in camera.GetFrustum())
                    if (plane.DistanceTo(hutCenter) > 3.65f) { outOfFrame = true; break; }
                if (!outOfFrame)
                {
                    if (Fire(5, true)) MovingFootsteps(LostPhonePoint,HutPathStart);
                    break;
                }
                RevealHutRuin();
                SetLoop(Loop.Receiver);
                UiFoley.PlayWorld(this, ToGlobal(HutRadioPoint), "forest/radio_evp", -10, 46, 15);
                PlayPrologueForestVoice(new Vector2(HutRadioPoint.X, HutRadioPoint.Z), "forest-name-call", -1, 45);
                break;
            case Loop.Receiver when gap < 2.05f && inside:
                SetLoop(Loop.Echo);
                UiFoley.PlayWorld(this, ToGlobal(HutRadioPoint), "forest/low_moan", -12, 8, 2);
                break;
            case Loop.Escape:
                var (progress,lateral) = PrologueRouteProgress(feet);
                if (!inside && !_branchMoveInProgress && !_branchCommitPending && age >= _nextBranchTry
                    && (gap < 3.2f || (progress >= PrologueTrailNodes[0].Slide(Vector3.Up).DistanceTo(BranchF01.Slide(Vector3.Up)) && Math.Abs(lateral) < 8)))
                {
                    _nextBranchTry = age + 1.5;
                    BeginBranchMove(PrologueBranchInteractionId);
                }
                break;
            case Loop.Echo:
                if (age >= 1.45 && _echoBeat == 0)
                {
                    _echoBeat++;
                    UiFoley.PlayWorld(this, ToGlobal(HutTrailPoint(1)), "forest/wind_gust", -4, 18, 5);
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
                        || room.ToLocal(eye).Z > 1.4f || age > 3.6))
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
                if (age >= 4.4)
                {
                    SetLoop(Loop.Escape);
                    UiFoley.PlayWorld(this, ToGlobal(BranchF01), "forest/branch_crack", -3, 35, 7);
                    MovingFootsteps(HutTrailPoint(1), BranchF01);
                }
                break;
        }
    }
}
