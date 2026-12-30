using System;
using Godot;
using Environment = Godot.Environment;

namespace Urman.Godot;

public partial class W01Controller
{
    // The cabin moves independently of the player body.
    private Node3D? _coach, _departingCoach;
    private VehicleMechanicalAudio? _departingMotor;
    private Node3D[]? _coachWheels;
    private OmniLight3D? _brakeSpill;

    private static void PlaceCoach(Node3D body, float v)
    {
        static Vector3 Road(float distance) => StopPoint(4.15f + PrologueRoadBend(distance), distance, .73f);
        body.Position = Road(v);
        body.Basis = Basis.LookingAt(Road(v + 2) - Road(v - 2), Vector3.Up);
    }

    // The departure starts at zero wheel angle and rolls towards local -Z.
    private void RollCoachToStop(float remaining)
    {
        if (_coachWheels is not { } wheels) return;
        foreach (var wheel in wheels)
            wheel.Rotation = new(remaining / (float)wheel.GetMeta("roadTyreRadius"), 0, 0);
    }

    private bool _walkedOffCoach;

    private void LeaveCoach(bool onFoot = false)
    {
        if (_coach is { } bus) PlaceCoach(bus, -3.5f);
        _walkedOffCoach = onFoot;
        SetCoachDoor(0);
        _departingCoach = _coach;
        _departingMotor = _coachMotor;
        _coach = null;
        ClearCoach(keepTrail:onFoot);
    }

    private void RemoveDepartingCoach()
    {
        if (GodotObject.IsInstanceValid(_departingCoach)) _departingCoach!.QueueFree();
        _departingCoach = null;
        _departingMotor = null;
        _coachWheels = null;
        _brakeSpill = null;
        _walkedOffCoach = false;
    }

    private Camera3D? _coachView, _coachReturn;
    private FirstPersonController? _coachRider;
    private ProcessModeEnum _coachPreviousMode;
    private bool _coachBodyWasVisible, _coachSkipWasVisible;
    private VehicleMechanicalAudio? _coachMotor;
    private CanvasLayer? _coachOverlay;
    private ColorRect? _coachCut;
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
        _walkedOffCoach = false;
        _shelterSteps = 0;
        ShowArrivalSteps(0);
        var body = _coach = new Node3D { Name = "KazanLastService" };
        PlaceCoach(body, -52);
        AddChild(body);
        try
        {
            BuildCoachCabin(body);
            BuildKazan();
            ForestAir()?.SetForestHush(true);
            // The window is dark through the coach glazing, until the failed call.
            if (_prologueHutLamp is { } lamp) lamp.LightEnergy=.025f;
            _prologueHutGlass?.SetShaderParameter("lamp_energy", 0f);
            if (_prologueHutPathLight is { } path) path.LightEnergy=0;
            _coachView = new Camera3D { Name = "PassengerSeat", Fov = 60, Near = .035f,
                Position = new(.36f, 1.29f, .044f), RotationDegrees = new(0, -57, 0) };
            body.AddChild(_coachView);
            _coachView.MakeCurrent();
            _coachMotor = new VehicleMechanicalAudio { Name = "RearDiesel", Position = new(0, -.2f, 1.8f) };
            body.AddChild(_coachMotor);
            // Keep the time cut under the handset and above the 3D scene.
            _coachOverlay = new CanvasLayer { Name = "LastService", Layer = 36 };
            AddChild(_coachOverlay);
            _coachCut = new ColorRect { Color = Colors.Black, AnchorRight = 1, AnchorBottom = 1,
                MouseFilter = Control.MouseFilterEnum.Ignore };
            _coachOverlay.AddChild(_coachCut);
            BuildCoachExposure(_coachOverlay);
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
        // Split the right side at the rear stairwell. The same doorway is
        // seen from the aisle and from the roadside after alighting.
        void AtDoor(string name, Vector3 at, Vector3 size, Material material)
        {
            if (at.X < 0) { Part(name,at,size,material); return; }
            var start = at.Z - size.Z*.5f;
            var end = at.Z + size.Z*.5f;
            Part(name,new(at.X,at.Y,(start+DoorFront)*.5f),new(size.X,size.Y,DoorFront-start),material);
            Part(name,new(at.X,at.Y,(end+DoorBack)*.5f),new(size.X,size.Y,end-DoorBack),material);
        }
        Part("Runner",new(-.425f,-.04f,-.5f),new(1.69f,.08f,6.6f),rim);
        AtDoor("Floor",new(.845f,-.04f,-.5f),new(.85f,.08f,6.6f),rim);
        Part("Headliner", new(0,2.25f,-.5f), new(2.54f,.08f,6.6f), vinyl);
        Part("ParcelRack", new(.99f,1.94f,-.5f), new(.54f,.062f,6.5f), vinyl);
        Part("BraidedEdge", new(.72f,1.98f,-.5f), new(.03f,.084f,6.5f), rim);
        Part("Handrail", new(.67f,1.85f,-.5f), new(.035f,.035f,6.45f), amber);
        foreach (var side in new[] { -1f, 1f })
        {
            AtDoor("Skirt", new(1.235f*side,.38f,-.5f), new(.09f,.76f,6.6f), vinyl);
            AtDoor("WindowSeal", new(1.18f*side,.774f,-.5f), new(.145f,.04f,6.6f), rim);
            AtDoor("Cantrail", new(1.235f*side,2.03f,-.5f), new(.12f,.42f,6.6f), rim);
            AtDoor("WindowSlide", new(1.225f*side,1.64f,-.5f), new(.04f,.035f,6.6f), rim);
            for (var i=0; i<5; i++)
            {
                float z = .5f-i*.89f;
                if (i%2==0)
                {
                    Part("WindowPost", new(1.225f*side,1.3f,z), new(.12f,1.19f,.094f), rim);
                    Part("RackBracket", new(.83f*side,2.05f,z),new(.038f,.37f,.07f), rim);
                    Part("ReadingLamp", new(.51f*side,2.19f,z),new(.105f,.034f,.63f), light);
                }
                // Leave the cab and the driver's view of the kerb clear.
                if (i == 4 || (side > 0 && i != 2)) continue;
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
        _coachWheels=VehicleVisualFactory.BuildCoachExterior(body,DoorFront,DoorBack);
        _brakeSpill=new OmniLight3D { Name="TailLightOnSnow",Position=new(.67f,.01f,3.09f),
            LightColor=new("ff3920"),LightEnergy=.34f,OmniRange=2.27f,LightSpecular=.025f };
        body.AddChild(_brakeSpill);
        if (VillageSeason.Winter)
        {
            // Short-lived condensation trails the outlet in world space.
            body.AddChild(new CpuParticles3D {
                Name="ColdExhaust",Position=new(.71f,-.396f,2.94f),
                Emitting=true, LocalCoords=false, Amount=19, Lifetime=1.36f,
                Direction=Vector3.Back, Spread=21, Gravity=new(.17f,.57f,.09f),
                InitialVelocityMin=.56f,InitialVelocityMax=1.03f,ScaleAmountMin=.28f,ScaleAmountMax=.65f,
                ColorRamp=WinterParticleSurfaces.Fade(),CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
                Mesh=new QuadMesh { Size=Vector2.One,Material=new StandardMaterial3D {
                    AlbedoTexture=SoftDot(),AlbedoColor=new Color(.76f,.82f,.89f,.145f),
                    Transparency=BaseMaterial3D.TransparencyEnum.Alpha,VertexColorUseAsAlbedo=true,
                    BillboardMode=BaseMaterial3D.BillboardModeEnum.Particles, Roughness=1 } }
            });
        }
        var amberSide = new StandardMaterial3D { AlbedoColor=new("b45d17"),EmissionEnabled=true,
            Emission=new("ff971f"),EmissionEnergyMultiplier=.78f };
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
            Part("Corner", new(side*1.22f,1.3f,2.62f), new(.15f,1.14f,.34f), enamel);
            Part("TailHousing", new(side*1.03f,.14f,2.846f), new(.28f,.47f,.09f), rim);
            Part("StopLamp", new(side*1.03f,.17f,2.9f), new(.21f,.19f,.04f), tail);
            Part("MarkerLamp", new(side*1.06f,2.08f,2.83f), new(.16f,.065f,.04f), tail);
            foreach (float z in new[]{-3.47f,-1.65f,.28f,2.604f})
                Part("AmberMarker",new(1.328f*side,.534f,z),new(.032f,.038f,.132f),amberSide);
        }
        BuildPassengerRow(body);
        body.AddChild(new OmniLight3D { Name="Overhead", Position=new(.03f,1.86f,-.26f),
            LightColor=new("ffd69a"), LightEnergy=.21f, OmniRange=2.65f, ShadowEnabled=false });
        body.AddChild(new SpotLight3D { Name="DippedBeam", Position=new(0,.20f,-4f),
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
        var previousTime = _coachTime;
        var before = previousTime - CitySeconds;
        if (!paused) _coachTime += (float)delta;
        TickCoachScore(paused, previousTime);
        if (!paused) TickCoachExposure();
        float t = _coachTime - CitySeconds;
        // The last city light fades out. A different engine speed and the dark
        // road arrive before Aidar has opened his eyes again.
        float closed = Mathf.SmoothStep(-.68f,-.1f,t)*(1-Mathf.SmoothStep(.14f,.86f,t));
        _coachCut!.Color = new Color(0,0,0,Mathf.Max(closed,1-Mathf.SmoothStep(0,.65f,_coachTime)));
        if (t < 0 && _kazan is { } city)
        {
            float downshift = Mathf.SmoothStep(11.4f,12.2f,_coachTime);
            _coachMotor!.SetState(VehicleKind.Niva, true, BridgeSpeed, .22f*(1-closed), paused,
                1470+195*downshift-690*closed);
            if (_tyreSpray is { } wash)
            {
                wash.StreamPaused=paused;
                if (!paused && before+CitySeconds < .68f && _coachTime >= .68f) wash.Play();
            }
            if (paused) return true;
            float seconds = _coachTime;
            CoachPhone(seconds, before+CitySeconds);
            TickKazan(seconds);
            var view = Mathf.SmoothStep(0f,5.3f,seconds);
            var reading = Mathf.SmoothStep(4.7f,6.3f,seconds)*(1-Mathf.SmoothStep(12.93f,14.52f,seconds));
            body.Transform = new Transform3D(Basis.Identity, city.Position + new Vector3(0,.73f,38-BridgeSpeed*seconds));
            RollCoachToStop(42.64f + BridgeSpeed * (CitySeconds - seconds));
            var calmCity = _accessibility.ReducedMotion;
            _coachView!.Position = new(.36f,1.29f-.042f*reading,.044f);
            _coachView.RotationDegrees = calmCity ? new(0,-69,0) :
                new(1f-15*reading,Mathf.Lerp(-73,-71,view)+31*reading,.25f*Mathf.Sin(1.8f*seconds));
            _coachReadingLight!.LightEnergy = (.33f-.04f*reading)*(1-.77f*Mathf.SmoothStep(12.5f,14.9f,seconds));
            return true;
        }
        if (_kazan != null)
        {
            HideProloguePhone();
            DropKazan();
            // Share the world camera's shadow range during the entire approach.
            if (_coachReturn is { } outside) _coachView!.Far=outside.Far;
            // Separate the moving trunks from the far bank of trees, then
            // return to the exact playable lighting before the doors open.
            if (_nightmareEnvironment is { FogEnabled: true, FogMode: Environment.FogModeEnum.Depth } night)
                _coachView!.Environment = (Environment)night.Duplicate();
            if (_torch is { } torch) torch.LightEnergy=0;
        }
        EnforceNightmareLook();
        if (_nightmareEyeLight is { } sight && _coachRider is { } rider)
            sight.GlobalPosition=rider.GlobalPosition+Vector3.Up*1.9f-rider.GlobalBasis.Z*.6f;
        // The brake hiss precedes the movement out of the seat.
        float brake = Mathf.Clamp(1f-t/8.2f,0,1);
        _coachMotor!.SetState(VehicleKind.Niva, true, brake*10.4f, .08f, paused, 740+brake*1050);
        if (paused) return true;
        float remaining = 42.64f * brake * brake;
        PlaceCoach(body,-3.5f-remaining);
        if (VillageSeason.Winter && t < 5f)
            UpdateTrailSnow(body.ToGlobal(new(11,1.15f,-11f*brake)), roadside: true);
        else if (before < 5f) StopTrailSnow();
        if (before < 8.2f) RollCoachToStop(remaining);
        TickShelterSteps(t);
        TickWaitingShadow(body,t);
        if (before < 5.55f && t >= 5.55f)
        {
            var creak = PlayNightmareSample("res://assets/audio/act1/foley/parquet/creak_01.wav",
                ToGlobal(StopPoint(-1.9f,-3.98f,.49f)), -5, 15, 6);
            if (creak != null) creak.PitchScale=.81f;
        }
        var calm = _accessibility.ReducedMotion;
        var settle = Mathf.SmoothStep(4f,8.65f,t);
        if (before < 8.25f && t >= 8.25f) PlayCoachAirBrake(body);
        if (!calm && t >= 8.45f && _coachReturn is { } destination)
        {
            if (t >= WalkOffEnd)
            {
                LeaveCoach(onFoot:true);
                return false;
            }
            WalkOffCoach(body, destination, t, before);
            return true;
        }
        if (t >= 10.6f)
        {
            LeaveCoach();
            return false;
        }
        // Begin at the glass, in the trees from the print. The seat and
        // window frame come back into view as the bus draws up to the stop.
        float atGlass = calm ? 0 : 1 - Mathf.SmoothStep(2.7f,6.85f,t);
        if (_coachView!.Environment is { } mist && _nightmareEnvironment is { } woods)
        {
            float clear = Mathf.SmoothStep(2.4f,6.3f,t);
            mist.FogDepthEnd = Mathf.Lerp(27f,woods.FogDepthEnd,clear);
            mist.FogDepthCurve = Mathf.Lerp(.86f,woods.FogDepthCurve,clear);
            mist.FogLightColor = new Color("405975").Lerp(woods.FogLightColor,clear);
            if (clear >= 1) _coachView.Environment = null;
        }
        _coachView!.Position = new(.36f+.54f*atGlass,1.29f,.044f-.14f*atGlass);
        _coachView.RotationDegrees = calm ? new(-3,-74,0) :
            new(-3f-8f*settle+4f*atGlass,Mathf.Lerp(-76,-83,settle),0);
        _coachReadingLight!.LightEnergy = .055f;
        if (t>9.6f) _coachCut.Color = new Color(0,0,0,Mathf.SmoothStep(9.6f,10.6f,t));
        return true;
    }

    // The empty bench is in the coach's side light. The shadow stands up first.
    // Borrow the later forest rig only while the passenger camera owns the shot.
    private MeshInstance3D? _waitingSkin;
    private SpotLight3D? _waitingLight;

    private void TickWaitingShadow(Node3D body, float t)
    {
        if (t < 3.6f || _watchFigure is not { } actor) return;
        if (t >= 8.35f) { ClearWaitingShadow(); return; }
        if (_waitingSkin == null)
        {
            _waitingSkin = RequireDescendant<MeshInstance3D>(actor, "ShuraleBody_LOD1");
            _waitingSkin.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
            _waitingSkin.MaterialOverride = null;
            _footShade!.AlbedoColor = Colors.Transparent;
            _watchMotion?.Play("noticed");
            actor.Show();
            _waitingLight = new SpotLight3D
            {
                Name = "CoachSideSpill", Position = new(1.47f, .93f, .44f),
                LightColor = new("ffdfa8"), LightSpecular = 0, SpotRange = 8,
                SpotAngle = 32, SpotAngleAttenuation = .78f, SpotAttenuation = .68f,
                ShadowEnabled = true, ShadowBias = .035f, ShadowBlur = 1.15f
            };
            body.AddChild(_waitingLight);
        }
        var beam = _waitingLight!;
        beam.LookAt(ToGlobal(StopPoint(-2.39f,-3.64f,1.28f)),Vector3.Up);
        beam.LightEnergy = 4.1f * Mathf.SmoothStep(3.9f,5.3f,t) * (1 - Mathf.SmoothStep(7.68f,8.3f,t));
        float rise = Mathf.SmoothStep(5.28f,6.45f,t);
        float walk = Mathf.SmoothStep(6.27f,8.13f,t);
        var pos = InboundPrint(walk * .062f);
        actor.Position = pos - Vector3.Up * (.09f + .58f*(1-rise));
        actor.LookAt(new Vector3(beam.GlobalPosition.X,actor.GlobalPosition.Y,beam.GlobalPosition.Z),Vector3.Up);
        PoseWatchFigure(t-5.22f);
    }

    private void ClearWaitingShadow()
    {
        if (_waitingSkin == null) return;
        if (GodotObject.IsInstanceValid(_waitingSkin))
        {
            _watchFigure!.Hide();
            _waitingSkin.MaterialOverride = _watchShade;
            _waitingSkin.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
        }
        if (GodotObject.IsInstanceValid(_waitingLight)) _waitingLight!.QueueFree();
        _waitingSkin = null;
        _waitingLight = null;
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

    private void ClearCoach(bool keepTrail = false)
    {
        if (_coachView != null) StopTrailSnow();
        StopCoachScore();
        _coachExposure = null;
        _openingTitle = _kazanCaption = null;
        ClearWaitingShadow();
        if (!keepTrail) ShowArrivalSteps(-1);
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
        if (_departingCoach is null) { _coachWheels = null; _brakeSpill = null; }
        _coachRider = null;
        _coachReturn = _coachView = null;
        _coachMotor = null;
        _coachOverlay = null;
        _coachReadingLight = null;
        _coachDoorLight = null;
        _doorForward = _doorRear = null;
        _coachCut = null;
    }
}
