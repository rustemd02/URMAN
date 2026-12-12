using System;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    // Last metres of the Kazan service. The window looks out on the actual
    // turnout and porch light. No second forest and no movement of Aidar's body.
    private Node3D? _coach;
    private Camera3D? _coachView, _coachReturn;
    private FirstPersonController? _coachRider;
    private ProcessModeEnum _coachPreviousMode;
    private VehicleMechanicalAudio? _coachMotor;
    private ColorRect? _coachFade;
    private Label? _coachLine;
    private CanvasLayer? _coachOverlay;
    private float _coachTime;
    private object? _coachSession;

    private void StartCoach(FirstPersonController player)
    {
        if (_coach != null || DevForestCaptureActive || DisplayServer.GetName() == "headless"
            || _bridge?.SessionIdentity is not { } session || ReferenceEquals(session, _coachSession)
            || GetViewport().GetCamera3D() is not { } previous) return;
        _coachSession = session;
        _coachReturn = previous;
        _coachTime = 0;
        var (_, across) = PrologueStopAxes();
        var body = _coach = new Node3D
        {
            Name = "KazanLastService",
            Position = StopPoint(4.15f, -52f, .73f),
            Basis = Basis.LookingAt(new Vector3(across.X, 0, across.Y), Vector3.Up)
        };
        AddChild(body);
        try
        {
            BuildCoachCabin(body);
            _coachView = new Camera3D { Name = "PassengerWindow", Fov = 66, Near = .035f,
                Position = new(.08f, 1.24f, .12f), RotationDegrees = new(-6, -58, 0) };
            body.AddChild(_coachView);
            _coachView.MakeCurrent();
            _coachMotor = new VehicleMechanicalAudio { Name = "RearDiesel", Position = new(0, -.2f, 1.8f) };
            body.AddChild(_coachMotor);
            _coachOverlay = new CanvasLayer { Name = "LastServiceTitles", Layer = 36 };
            AddChild(_coachOverlay);
            _coachFade = new ColorRect { Color = Colors.Black, AnchorRight = 1, AnchorBottom = 1,
                MouseFilter = Control.MouseFilterEnum.Ignore };
            _coachOverlay.AddChild(_coachFade);
            var skip = InputBindingService.ActionHint(PrologueSkipAction, player.CurrentInputDevice == "gamepad");
            CoachLabel($"{skip}   Пропустить поездку", .05f, 18);
            _coachLine = CoachLabel("К А З А Н Ь    —    К А Р А   У Р М А Н", .78f, 26);
            _coachRider = player;
            _coachPreviousMode = player.ProcessMode;
            // Keep pause available: this isn't a session/load transition.
            player.ProcessMode = ProcessModeEnum.Disabled;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Opening coach unavailable, continuing at the stop: {ex.Message}");
            ClearCoach();
        }
    }

    private Label CoachLabel(string text, float top, int size)
    {
        var label = new Label
        {
            Text = text, AnchorTop = top, AnchorBottom = top, AnchorLeft = .035f, AnchorRight = .965f,
            HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = Control.MouseFilterEnum.Ignore, Theme = UrmanUiTheme.For(_accessibility)
        };
        label.AddThemeFontSizeOverride("font_size", (int)(size * _accessibility.TextScale));
        label.AddThemeColorOverride("font_outline_color", new Color(.015f, .02f, .03f, .92f));
        label.AddThemeConstantOverride("outline_size", 6);
        _coachOverlay!.AddChild(label);
        return label;
    }

    private void BuildCoachCabin(Node3D body)
    {
        var rim = PainterlyMaterialLibrary.ForColor("212729", "metal", sheltered:true);
        var fabric = PainterlyMaterialLibrary.ForColor("36535b", "cloth", sheltered:true);
        var vinyl = PainterlyMaterialLibrary.ForColor("554f48", "plaster", sheltered:true);
        var amber = PainterlyMaterialLibrary.ForColor("d4a348", "metal", sheltered:true);
        var light = new StandardMaterial3D { AlbedoColor = new("fde7bc"), EmissionEnabled = true, Emission = new("ffcd84") };
        void Part(string name, Vector3 at, Vector3 size, Material material, float lean = 0)
        {
            body.AddChild(new MeshInstance3D { Name = name, Position = at, Mesh = new BoxMesh { Size = size },
                MaterialOverride = material, Rotation = new(lean, 0, 0),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        Part("Runner", new(0,-.04f,-.5f), new(2.54f,.08f,6.6f), rim);
        Part("Headliner", new(0,2.25f,-.5f), new(2.54f,.08f,6.6f), vinyl);
        Part("FrontBulkhead", new(0,.41f,-3.76f), new(2.54f,.82f,.12f), rim);
        Part("ParcelRack", new(.99f,1.94f,-.5f), new(.54f,.062f,6.5f), vinyl);
        Part("BraidedEdge", new(.72f,1.98f,-.5f), new(.03f,.084f,6.5f), rim);
        Part("Handrail", new(.67f,1.85f,-.5f), new(.035f,.035f,6.45f), amber);
        foreach (var side in new[] { -1f, 1f })
        {
            Part("Skirt", new(1.235f*side,.38f,-.5f), new(.09f,.76f,6.6f), vinyl);
            Part("WindowSeal", new(1.18f*side,.774f,-.5f), new(.145f,.04f,6.6f), rim);
            Part("Cantrail", new(1.235f*side,2.03f,-.5f), new(.12f,.42f,6.6f), rim);
            Part("WindowSlide", new(1.225f*side,1.64f,-.5f), new(.04f,.035f,6.6f), rim);
            for (var i=0; i<5; i++)
            {
                float z = .5f-i*.89f;
                if (i%2==0)
                {
                    Part("WindowPost", new(1.225f*side,1.3f,z), new(.12f,1.19f,.094f), rim);
                    Part("RackBracket", new(.83f*side,2.05f,z),new(.038f,.37f,.07f), rim);
                    Part("ReadingLamp", new(.51f*side,2.19f,z),new(.105f,.034f,.63f), light);
                }
                if (side > 0 && i < 2) continue;
                float x=.83f*side;
                bool facingUs = side<0 && i==1;
                float back=z+(facingUs?-.21f:.21f);
                Part("Seat", new(x,.425f,z),new(.60f,.10f,.5f), fabric);
                Part("SeatLeg", new(x,.186f,z),new(.086f,.37f,.19f), rim);
                Part("Upholstery",new(x,.795f,back),new(.60f,.75f,.11f), fabric, facingUs?-.07f:.07f);
                Part("Piping",new(x,.934f,back+.063f),new(.59f,.018f,.018f), vinyl);
                Part("Grab",new(x,1.175f,back),new(.35f,.042f,.047f), rim);
            }
        }
        // Reuse the dressed, seated village cast. This is a fellow passenger,
        // never a registered villager, quest giver or persistent scene actor.
        var seat = new Node3D { Name = "Passenger", Position = new(-.83f,0,-.39f), RotationDegrees = new(0,38,0) };
        body.AddChild(seat);
        // This kit preset selects the seated clip and disables standing sole IK.
        GeneratedCharacterKitDressing.Attach(seat, "resident-sq1-sitter", "Gulsina", Vector3.Zero, sheltered:true);
        body.AddChild(new OmniLight3D { Name="Overhead", Position=new(.03f,1.86f,-.26f),
            LightColor=new("ffd69a"), LightEnergy=.84f, OmniRange=2.65f, ShadowEnabled=false });
        body.AddChild(new SpotLight3D { Name="DippedBeam", Position=new(0,.20f,-3.86f),
            RotationDegrees=new(-9,0,0), SpotRange=22, SpotAngle=34, LightColor=new("ffd5a1"),
            LightEnergy=3.1f, ShadowEnabled=false });
    }

    private bool HandleCoachInput(InputEvent e)
    {
        if (_coach == null || e is InputEventKey { Echo: true } || e.IsActionPressed("pause")
            || !e.IsActionPressed(PrologueSkipAction) || ProloguePresentationPaused()) return false;
        GetViewport().SetInputAsHandled();
        ClearCoach();
        return true;
    }

    private bool TickCoach(double delta)
    {
        if (_coach is not { } body) return false;
        if (!GodotObject.IsInstanceValid(body) || _bridge is not { } bridge
            || !ReferenceEquals(bridge.SessionIdentity, _coachSession) || bridge.ActiveSceneId != PrologueSceneId)
        {
            ClearCoach();
            return false;
        }
        bool paused = ProloguePresentationPaused() || _coachRider?.UiModalOpen == true;
        _coachOverlay!.Visible = !paused;
        var before = _coachTime;
        if (!paused) _coachTime += (float)delta;
        float t = _coachTime;
        // A single decelerating approach; the stop lantern sweeps the seats.
        float brake = Mathf.Clamp(1f-t/8.5f,0,1);
        _coachMotor!.SetState(VehicleKind.Niva, true, brake*11.4f, .08f, paused, 740+brake*1050);
        if (paused) return true;
        if (t >= 10.9f)
        {
            ClearCoach();
            return false;
        }
        body.Position=StopPoint(4.15f,-3.5f-48.5f*brake*brake,.73f);
        var calm = _accessibility.ReducedMotion;
        var glance = Mathf.SmoothStep(1.24f,2.55f,t)-Mathf.SmoothStep(5.1f,7.44f,t);
        var settle = Mathf.Sin(Mathf.Clamp((t-7f)*1.6f,0,Mathf.Pi));
        _coachView!.RotationDegrees = new(-5f-(calm?0:4*settle),calm?-9:Mathf.Lerp(-58,51,glance),0);
        _coachView.Position = new(.08f,1.24f+(calm?0:.007f*brake*Mathf.Sin(21*t)),.12f-(calm?0:settle*.068f));
        if (before<1.6f && t>=1.6f) UiFoley.PlayWorld(body, _coachView.GlobalPosition, "metal_rattle", -13f, 4, 2);
        if (before<8.18f && t>=8.18f) UiFoley.PlayWorld(body, _coachView.GlobalPosition, "door_creak", -11f, 4, 2);
        _coachLine!.Text = t switch
        {
            <1.7f => "К А З А Н Ь    —    К А Р А   У Р М А Н",
            <5.1f => "Кара Урманда караңгыда йөрү куркыныч, улым.\nВ Кара-Урмане в темноте опасно, сынок.",
            <8.48f => "Сукмактан барма. Машинаны көт.\nНе ходи по тропе. Дождись машины.",
            _ => "Кара Урман! Кем төшә?\nКара-Урман! Кто выходит?"
        };
        _coachFade!.Color = new Color(0,0,0,1-Mathf.SmoothStep(0,.52f,t)+Mathf.SmoothStep(10.3f,10.87f,t));
        return true;
    }

    private void ClearCoach()
    {
        if (_coachRider is { } rider && GodotObject.IsInstanceValid(rider)) rider.ProcessMode=_coachPreviousMode;
        if (_coachView is { } camera && GodotObject.IsInstanceValid(camera) && camera.IsInsideTree() && camera.Current
            && _coachReturn is { } previous && GodotObject.IsInstanceValid(previous) && previous.IsInsideTree())
            previous.MakeCurrent();
        if (GodotObject.IsInstanceValid(_coach)) _coach!.QueueFree();
        if (GodotObject.IsInstanceValid(_coachOverlay)) _coachOverlay!.QueueFree();
        _coach = null;
        _coachRider = null;
        _coachReturn = _coachView = null;
        _coachMotor = null;
        _coachOverlay = null;
        _coachFade = null;
        _coachLine = null;
    }
}
