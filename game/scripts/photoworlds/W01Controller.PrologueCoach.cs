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
    private CanvasLayer? _coachOverlay;
    private ColorRect? _coachCut;
    private ShaderMaterial? _coachPane;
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
            // A quiet ride through winter glass. Phone messages carry the only story text.
            _coachOverlay = new CanvasLayer { Name = "BusWindowAndPhone", Layer = 36 };
            AddChild(_coachOverlay);
            _coachCut = new ColorRect { Color = Colors.Black, AnchorRight = 1, AnchorBottom = 1,
                MouseFilter = Control.MouseFilterEnum.Ignore };
            _coachOverlay.AddChild(_coachCut);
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
            render_mode unshaded, cull_disabled, depth_draw_never, fog_disabled;
            uniform sampler2D street : hint_screen_texture, filter_linear_mipmap, repeat_disable;
            uniform float print_strength = 0.;
            uniform float clearing = 0.;
            float finger(vec2 p, vec2 a, vec2 b, float radius) {
                vec2 d=b-a;
                return 1.-smoothstep(radius*.64,radius,length(p-a-d*clamp(dot(p-a,d)/dot(d,d),0.,1.)));
            }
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
                float streak=smoothstep(.83,.97,cos(uv.x*173.+sin(uv.x*37.)*.8))
                    *(1.-smoothstep(0.,.15,fract(uv.y*3.1+drip*.19)));
                vec2 p=(uv-vec2(.52,.54))*vec2(1.76,1.04);
                p.x += .12*p.y + .0018*(n-.5);
                float palm=1.-smoothstep(.030,.042,length(p*vec2(1.,.88)));
                palm=max(palm,finger(p,vec2(-.024,-.016),vec2(-.037,-.065),.009));
                palm=max(palm,finger(p,vec2(-.008,-.019),vec2(-.012,-.082),.010));
                palm=max(palm,finger(p,vec2(.008,-.018),vec2(.013,-.089),.010));
                palm=max(palm,finger(p,vec2(.023,-.016),vec2(.037,-.078),.010));
                palm=max(palm,finger(p,vec2(.020,.016),vec2(.062,-.023),.012));
                float mark=palm*print_strength;
                float mist=clamp(.65+edge*.20+streak*.09+n*.07-mark*.44-clearing*.53,.10,.96);
                vec2 refract_uv=SCREEN_UV+vec2(n-.5,drip-.5)*vec2(.001,.002)*mist;
                vec3 streetlight=textureLod(street,refract_uv,mist*5.2).rgb;
                vec3 frost=vec3(.18,.25,.31)*(.27+.6*dot(streetlight,vec3(.3,.55,.15)));
                ALBEDO=mix(streetlight,frost,mist*.45)+vec3(.035,.044,.055)*mark;
                ALPHA=.99;
            }
            """ } };
        _coachPane = (ShaderMaterial)glass.Duplicate();
        foreach (var side in new[] {-1f, 1f})
        for (int pane=0; pane<3; pane++)
            body.AddChild(new MeshInstance3D { Name="ColdGlass", Mesh=new QuadMesh { Size=new(1.76f,1.04f) },
                Position=new(side*1.215f,1.29f,1.39f-pane*1.78f), RotationDegrees=new(0,90,0),
                MaterialOverride=side>0 && pane==1 ? _coachPane : glass,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
        // Empty adjacent seat, folded scarf and bag make this a private late ride.
        var forgottenScarf = PainterlyMaterialLibrary.ForColor("72534b", "cloth", sheltered:true);
        Part("FoldedScarf", new(-.83f,.88f,-.27f), new(.48f,.05f,.24f), forgottenScarf, -.12f);
        Part("CanvasBag", new(-.83f,.64f,-.43f), new(.34f,.34f,.24f), fabric);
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
        // The last city light fades out. A different engine speed and the dark
        // road arrive before Aidar has opened his eyes again.
        float closed = Mathf.SmoothStep(-1.3f,-.2f,t)*(1-Mathf.SmoothStep(.65f,2.1f,t));
        _coachCut!.Color = new Color(0,0,0,Mathf.Max(closed,1-Mathf.SmoothStep(0,.65f,_coachTime)));
        if (t < 0 && _kazan is { } city)
        {
            _coachMotor!.SetState(VehicleKind.Niva, true, 6f, .22f*(1-closed), paused, 1470-540*closed);
            if (paused) return true;
            float seconds = _coachTime;
            CoachPhone(seconds, before+CitySeconds);
            var lookingDown=Mathf.SmoothStep(3.2f,4.6f,seconds)-Mathf.SmoothStep(20.3f,22.2f,seconds);
            var cityYaw=Mathf.Lerp(-68,-82,Mathf.Clamp(seconds/19f,0,1));
            body.Transform = new Transform3D(Basis.Identity, city.Position + new Vector3(0,.73f,38-5.8f*seconds));
            _coachView!.RotationDegrees = _accessibility.ReducedMotion ? new(0,-72,0)
                : new(-11*lookingDown, Mathf.Lerp(cityYaw,-72,lookingDown), -1.1f*lookingDown);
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
        var settle = Mathf.Sin(Mathf.Clamp((t-15f)*1.6f,0,Mathf.Pi));
        var approach = Mathf.SmoothStep(9.3f,16.3f,t);
        _coachView!.RotationDegrees = new(-5f-(calm?0:2.2f*settle),calm?-72:Mathf.Lerp(-67,-86,approach),0);
        _coachView.Position = new(.08f+(calm?0:.10f*approach),1.24f+(calm?0:.007f*brake*Mathf.Sin(21*t)),.12f-(calm?0:settle*.068f));
        _coachPane!.SetShaderParameter("print_strength",Mathf.SmoothStep(2.4f,5.6f,t)*(1-Mathf.SmoothStep(9.2f,12.5f,t)));
        _coachPane.SetShaderParameter("clearing",approach);
        if (before < 16.8f && t >= 16.8f) PlayCoachAirBrake(body);
        if (t>18.95f) _coachCut.Color = new Color(0,0,0,Mathf.SmoothStep(18.95f,19.5f,t));
        return true;
    }

    private static void PlayCoachAirBrake(Node3D body)
    {
        const int rate=22050;
        var samples=new byte[rate*2];
        var random=new RandomNumberGenerator { Seed=6432 };
        double low=0;
        for (int i=0; i<rate; i++)
        {
            double t=i/(double)rate;
            double noise=random.RandfRange(-1,1);
            low+=.35*(noise-low);
            var value=(short)(6200*(noise-low)*Math.Min(1,t*45)*Math.Exp(-4.4*t));
            samples[i*2]=(byte)value;
            samples[i*2+1]=(byte)(value>>8);
        }
        var valve=new AudioStreamPlayer3D { Position=new(1,.24f,-2.8f), Bus=AudioSettingsService.SfxBus,
            Stream=new AudioStreamWav { MixRate=rate, Format=AudioStreamWav.FormatEnum.Format16Bits, Data=samples },
            VolumeDb=-9, UnitSize=3, MaxDistance=11 };
        body.AddChild(valve);
        valve.Finished+=valve.QueueFree;
        valve.Play();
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
        _coachPane = null;
        _coachCut = null;
    }
}
