using System;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    // Last metres of the Kazan service. The window looks out on the actual
    // turnout and porch light. No second forest and no movement of Aidar's body.
    private Node3D? _coach, _departingCoach;
    private VehicleMechanicalAudio? _departingMotor;

    private static void PlaceCoach(Node3D body, float v)
    {
        static Vector3 Road(float distance) => StopPoint(4.15f + PrologueRoadBend(distance), distance, .73f);
        body.Position = Road(v);
        body.Basis = Basis.LookingAt(Road(v + 2) - Road(v - 2), Vector3.Up);
    }

    private void LeaveCoach()
    {
        if (_coach is { } bus) PlaceCoach(bus, -3.5f);
        _departingCoach = _coach;
        _departingMotor = _coachMotor;
        _coach = null;
        ClearCoach();
    }

    private void RemoveDepartingCoach()
    {
        if (GodotObject.IsInstanceValid(_departingCoach)) _departingCoach!.QueueFree();
        _departingCoach = null;
        _departingMotor = null;
    }

    private Camera3D? _coachView, _coachReturn;
    private FirstPersonController? _coachRider;
    private ProcessModeEnum _coachPreviousMode;
    private bool _coachBodyWasVisible, _coachSkipWasVisible;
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
        var body = _coach = new Node3D { Name = "KazanLastService" };
        PlaceCoach(body, -52);
        AddChild(body);
        try
        {
            BuildCoachCabin(body);
            BuildKazan();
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
            CoachLabel($"{skip}   Пропустить поездку", .055f, 20);
            _coachLine = CoachLabel("К А З А Н Ь    —    К А Р А   У Р М А Н", .83f, 31);
            _coachRider = player;
            _coachPreviousMode = player.ProcessMode;
            // Keep pause available: this isn't a session/load transition.
            _coachBodyWasVisible = player.GetNodeOrNull<Node3D>("AidarLowerBody")?.Visible == true;
            if (_coachBodyWasVisible) player.SetCaptureBodyHidden(true);
            _coachSkipWasVisible = _prologueSkipButton?.Visible == true;
            _prologueSkipButton?.Hide();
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
        // Keep the same lit interior visible from the stop after the doors shut.
        var enamel = PainterlyMaterialLibrary.ForColor("c9c4a4", "metal");
        var skirt = PainterlyMaterialLibrary.ForColor("315654", "metal");
        var tail = new StandardMaterial3D { AlbedoColor = new("841915"), EmissionEnabled = true,
            Emission = new("ff2916"), EmissionEnergyMultiplier = 4 };
        Part("RearApron", new(0,.15f,2.77f), new(2.53f,1.29f,.08f), enamel);
        Part("RearWindow", new(0,1.33f,2.75f), new(2.52f,1.09f,.055f), rim);
        Part("RearHeader", new(0,2.04f,2.77f), new(2.54f,.43f,.08f), enamel);
        Part("RearBumper", new(0,-.28f,2.85f), new(2.61f,.16f,.19f), rim);
        Part("VentPanel", new(0,.22f,2.83f), new(1.38f,.46f,.04f), skirt);
        for (int i=0; i<7; i++)
            Part("Vent", new(0,.04f+i*.055f,2.86f), new(1.31f,.023f,.026f), rim);
        foreach (var side in new[] {-1f, 1f})
        {
            Part("SidePanel", new(side*1.275f,.28f,-.5f), new(.055f,.95f,6.6f), enamel);
            Part("Belt", new(side*1.31f,.61f,-.5f), new(.022f,.14f,6.6f), skirt);
            Part("Corner", new(side*1.22f,1.3f,2.62f), new(.15f,1.14f,.34f), enamel);
            Part("TailHousing", new(side*1.03f,.14f,2.846f), new(.28f,.47f,.09f), rim);
            Part("StopLamp", new(side*1.03f,.17f,2.9f), new(.21f,.19f,.04f), tail);
            Part("MarkerLamp", new(side*1.06f,2.08f,2.83f), new(.16f,.065f,.04f), tail);
            foreach (var z in new[] {-2.48f,1.59f})
            {
                foreach (var hub in new[] {false,true})
                {
                    float radius = hub ? .224f : .45f;
                    body.AddChild(new MeshInstance3D { Name = hub ? "SteelHub" : "Tyre",
                        Position = new(side*(hub ? 1.322f : 1.18f),-.225f,z),
                        Rotation = new(0,0,Mathf.Pi/2), MaterialOverride = hub ? skirt : rim,
                        Mesh = new CylinderMesh { TopRadius=radius, BottomRadius=radius,
                            Height=hub ? .048f : .28f, RadialSegments=24 } });
                }
            }
        }
        var glass = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never;
            float grit(vec2 p) {
                vec3 r = fract(vec3(p.xyx)*vec3(.1031,.103,.0973));
                r += dot(r,r.yzx+33.33);
                return fract((r.x+r.y)*r.z);
            }
            void fragment(){
                vec2 uv=UV;
                float n=grit(floor(uv*vec2(720.,390.)));
                float drip=grit(floor(uv*vec2(230.,4.)));
                float edge=pow(abs(uv.y*2.-1.),3.)+pow(abs(uv.x*2.-1.),5.);
                float mist=clamp(.045+edge*(.19+.23*n)+.045*drip,.0,.60);
                ALBEDO=mix(vec3(.045,.072,.10),vec3(.32,.44,.55),edge*.6+n*.16);
                ALPHA=mist;
            }
            """ } };
        foreach (var side in new[] {-1f, 1f})
        for (int pane=0; pane<3; pane++)
            body.AddChild(new MeshInstance3D { Name="ColdGlass", Mesh=new QuadMesh { Size=new(1.76f,1.04f) },
                Position=new(side*1.215f,1.29f,1.39f-pane*1.78f), RotationDegrees=new(0,90,0),
                MaterialOverride=glass, CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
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
        if (_coach == null) return HandlePhoneInput(e);
        if (e is InputEventKey { Echo: true } || e.IsActionPressed("pause")
            || !e.IsActionPressed(PrologueSkipAction) || ProloguePresentationPaused()) return false;
        GetViewport().SetInputAsHandled();
        LeaveCoach();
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
        if (paused) HideProloguePhone();
        if (_prologueSkipButton is { Visible: true } button) button.Hide();
        var before = _coachTime - CitySeconds;
        if (!paused) _coachTime += (float)delta;
        float t = _coachTime - CitySeconds;
        if (t < 0 && _kazan is { } city)
        {
            _coachMotor!.SetState(VehicleKind.Niva, true, 6f, .22f, paused, 1470);
            if (paused) return true;
            float seconds = _coachTime;
            CoachPhone(seconds, before+CitySeconds);
            var lookingDown=Mathf.SmoothStep(4.05f,5.15f,seconds)-Mathf.SmoothStep(21.3f,22.72f,seconds);
            var cityYaw=Mathf.Lerp(-59,-92,Mathf.Clamp(seconds/12f,0,1));
            body.Transform = new Transform3D(Basis.Identity, city.Position + new Vector3(0,.73f,38-5.8f*seconds));
            _coachView!.RotationDegrees = _accessibility.ReducedMotion ? new(0,-68,0)
                : new(-17*lookingDown, Mathf.Lerp(cityYaw,-67,lookingDown), -1.6f*lookingDown);
            _coachLine!.Text = seconds < 3.9f ? "К А З А Н Ь    /    К А З А Н" : "";
            _coachFade!.Color = new Color(0,0,0,1-Mathf.SmoothStep(0,.55f,seconds)+Mathf.SmoothStep(-.72f,0,t));
            return true;
        }
        if (_kazan != null) { HideProloguePhone(); DropKazan(); }
        // A single decelerating approach; the stop lantern sweeps the seats.
        float brake = Mathf.Clamp(1f-t/16.5f,0,1);
        _coachMotor!.SetState(VehicleKind.Niva, true, brake*10.4f, .08f, paused, 740+brake*1050);
        if (paused) return true;
        if (t >= 19.5f)
        {
            LeaveCoach();
            return false;
        }
        PlaceCoach(body, -3.5f-86f*brake*brake);
        var calm = _accessibility.ReducedMotion;
        var glance = Mathf.SmoothStep(1.38f,2.77f,t)-Mathf.SmoothStep(7.5f,9f,t)
            +Mathf.SmoothStep(10.62f,11.67f,t)-Mathf.SmoothStep(13.45f,15.55f,t);
        var settle = Mathf.Sin(Mathf.Clamp((t-15f)*1.6f,0,Mathf.Pi));
        _coachView!.RotationDegrees = new(-5f-(calm?0:4*settle),calm?-9:Mathf.Lerp(-58,51,glance),0);
        _coachView.Position = new(.08f,1.24f+(calm?0:.007f*brake*Mathf.Sin(21*t)),.12f-(calm?0:settle*.068f));
        // A word of recognition first. The knocks interrupt an ordinary conversation.
        if (before<1.6f && t>=1.6f) UiFoley.PlayWorld(body, _coachView.GlobalPosition, "metal_rattle", -13f, 4, 2);
        if ((before < 8.86f && t >= 8.86f) || (before < 9.14f && t >= 9.14f) || (before < 9.68f && t >= 9.68f))
            UiFoley.PlayWorld(body, body.ToGlobal(new Vector3(1.23f,1.2f,0)), "wood_tap", -6, 8, 2);
        if (before<16.61f && t>=16.61f) UiFoley.PlayWorld(body, _coachView.GlobalPosition, "door_creak", -11f, 4, 2);
        _coachLine!.Text = t switch
        {
            <1.7f => "К А Р А   У Р М А Н",
            <4.8f => "Син Мансур оныгымы әллә?\nТы, случаем, не внук Мансура?",
            <6.6f => "Әйе. Таныдыгызмы?\nДа. Узнали?",
            <8.78f => "Күзләрең нәкъ аныкы.\nГлаза один в один его.",
            <10.46f => _accessibility.Subtitles ? "[Три удара в стекло]" : "",
            <12.9f => "Син дә ишеттеңме?\nТы тоже слышал?",
            <16.66f => "Кара Урманда төнлә куркыныч, улым. Машинаны көт.\nВ Кара-Урмане ночью опасно, сынок. Дождись машины.",
            _ => "Кара Урман! Кем төшә?\nКара-Урман! Кто выходит?"
        };
        _coachFade!.Color = new Color(0,0,0,1-Mathf.SmoothStep(0,.52f,t)+Mathf.SmoothStep(18.86f,19.47f,t));
        return true;
    }

    private void ClearCoach()
    {
        HideProloguePhone();
        DropKazan();
        if (_coachRider is { } rider && GodotObject.IsInstanceValid(rider))
        {
            rider.ProcessMode=_coachPreviousMode;
            if (_coachBodyWasVisible) rider.SetCaptureBodyHidden(false);
            if (_coachSkipWasVisible && _bridge?.ActiveSceneId == PrologueSceneId
                && GodotObject.IsInstanceValid(_prologueSkipButton)) _prologueSkipButton!.Show();
        }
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
