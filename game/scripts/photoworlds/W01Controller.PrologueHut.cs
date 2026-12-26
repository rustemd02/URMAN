using System;
using System.Text.Json.Nodes;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    internal const string PrologueHutKey = "prologue/hut-door";
    internal const string PrologueHutInteractionId = "urman.fullgame:interaction/pw-prologue-hut-door";
    private const string PrologueHutLogMaterialPath = "res://assets/materials/act1/w01_winter_hut_log_pbr_v1/w01_winter_hut_log_pbr_v1.tres";
    private static Vector3 PrologueHutPosition => StopPoint(42f, -8.5f);
    private Node3D? _hutHinge;
    private Node3D? _foresterHut, _hutRoof, _hutRuin, _brokenRoof;
    private double _doorOpenedAt = -1;
    private static readonly Vector3 HutDoorOpen = new(-.06f, 1.61f, -.046f);
    private CollisionShape3D? _hutClosedContact;
    private static readonly Vector3 RadioCabinetPosition = new(-.93f, 1.06f, -.61f);
    private Vector3 HutRadioPoint => _foresterHut is { } hut
        ? hut.Transform * RadioCabinetPosition : PrologueHutPosition;
    private bool _writingKnock;
    private OmniLight3D? _prologueHutLamp;
    private SpotLight3D? _prologueHutPathLight;
    private StandardMaterial3D? _prologueHutGlass;
    private bool _prologueHutExtinguished;
    private int _hutReplyBeat;
    private double _hutKnockTime;
    private bool _hutArrivalPending;
    private OmniLight3D? _radioGlow;
    private StandardMaterial3D? _radioDialGlow;
    private Node3D? _hutDoorLatch;
    private InteractionTarget? _tryHutDoor;
    private double _latchPressedAt = -1;
    private CanvasLayer? _prologueOpeningEyes;

    private void BuildPrologueForestLandmarks(Node3D owner)
    {
        var hut=new Node3D { Name="ForestersWinterHut",Position=PrologueHutPosition };
        var towards=HutPathStart-hut.Position;
        towards.Y=0;
        hut.Basis=Basis.LookingAt(-towards.Normalized(),Vector3.Up);
        owner.AddChild(hut);
        _foresterHut = hut;
        _hutRuin = _brokenRoof = null;
        _hutRoof = new Node3D { Name = "IntactRoofAndGlazing" };
        hut.AddChild(_hutRoof);
        var wood=PainterlyMaterialLibrary.ForColor("655346","wood_facade");
        var generatedLogWood=ResourceLoader.Load<StandardMaterial3D>(PrologueHutLogMaterialPath);
        Material logWood=generatedLogWood??wood;
        if(generatedLogWood is null)GD.PushWarning("W01 hut log PBR material is missing; retaining its painterly fallback.");
        using var logs=new SurfaceTool(); logs.Begin(Mesh.PrimitiveType.Triangles);
        using var round=new CylinderMesh { TopRadius=.105f,BottomRadius=.105f,Height=1f,RadialSegments=10,Rings=1 };
        var logIndex=0;
        void Log(Vector3 a,Vector3 b)
        {
            // Roll by whole faces and alternate cut direction. The ten-sided
            // profile and atlas islands stay intact; knots no longer stack up at the door.
            var index=logIndex++;
            var delta=(index&2)==0?b-a:a-b;
            var roll=new Basis(Vector3.Up,((index*7+index/5)%10)*Mathf.Tau/10f);
            logs.AppendFrom(round,0,new Transform3D(new Basis(new Quaternion(Vector3.Up,delta.Normalized()))
                *roll*Basis.FromScale(new Vector3(1,delta.Length(),1)),(a+b)*.5f));
        }
        for(var row=0;row<12;row++)
        {
            var y=.13f+row*.195f;
            Log(new(-2.08f,y,-1.70f),new(2.08f,y,-1.70f));
            foreach(var x in new[]{-1.90f,1.90f})Log(new(x,y+.09f,-1.84f),new(x,y+.09f,1.84f));
            // The small closed hut has a real door and a window opening.
            var segments=y<1.90f ? new[]{(-2.08f,-1.40f),(-.50f,2.08f)} : new[]{(-2.08f,2.08f)};
            foreach(var (from,to) in segments)
            {
                if(y>1.05f&&y<1.91f&&to>.25f)
                { Log(new(from,y,1.70f),new(.25f,y,1.70f)); Log(new(1.15f,y,1.70f),new(to,y,1.70f)); }
                else Log(new(from,y,1.70f),new(to,y,1.70f));
            }
        }
        hut.AddChild(new MeshInstance3D { Name="JoinedLogWalls",Mesh=logs.Commit(),MaterialOverride=logWood });
        MeshInstance3D Box(string name,Vector3 size,Vector3 at,string color,string material,Vector3 rotation=default,Node3D? parent=null)
        {
            var part = new MeshInstance3D { Name=name,Position=at,Rotation=rotation,
                Mesh=RuralPropGeometry.BevelBox(size,.006f),MaterialOverride=PainterlyMaterialLibrary.ForColor(color,material) };
            (parent ?? hut).AddChild(part);
            return part;
        }
        Box("LowStoneFooting",new(4.03f,.36f,3.64f),new(0,-.08f,0),"77716a","stone");
        _hutHinge=new Node3D {Name="DoorHinge",Position=new(-1.39f,0,1.72f)};
        hut.AddChild(_hutHinge);
        void OnHinge(Node3D part) { var offset=part.Position-_hutHinge.Position; part.Reparent(_hutHinge,false); part.Position=offset; }
        Box("DoorThreshold",new(1.55f,.10f,.55f),new(-.95f,.02f,2.02f),"726454","wood_facade");
        OnHinge(Box("ClosedBoardDoor",new(.88f,1.86f,.065f),new(-.95f,.98f,1.72f),"514438","wood_furniture"));
        for(var i=0;i<5;i++)OnHinge(Box("DoorBoard"+i,new(.16f,1.82f,.025f),new(-1.29f+i*.17f,.98f,1.76f),"675543","wood_furniture"));
        _hutDoorLatch = Box("DoorLatch",new(.15f,.025f,.06f),new(-.66f,1.0f,1.80f),"6f716c","metal");
        OnHinge(_hutDoorLatch);
        // Deep jambs catch the grazing light. The iron straps turn with the
        // boards, leaving the pintles on the post when the door swings in.
        foreach (float x in new[] { -1.46f, -.445f })
            Box("DoorPost",new(.123f,1.98f,.16f),new(x,1.02f,1.79f),"82705a","wood_facade");
        Box("HeadCasing",new(1.27f,.156f,.176f),new(-.95f,2.02f,1.8f),"806b54","wood_facade");
        Box("LintelSnow",new(1.18f,.034f,.087f),new(-.98f,2.109f,1.83f),"bdc7d0","snow_roof");
        var hardware = PainterlyMaterialLibrary.ForColor("403932","metal");
        foreach (float y in new[] { .38f, 1.61f })
        {
            RuralPropGeometry.Tube(hut,"DoorPintle",new(-1.39f,y-.075f,1.814f),new(-1.39f,y+.075f,1.814f),.025f,hardware,8);
            OnHinge(Box("HingeStrap",new(.48f,.049f,.018f),new(-1.15f,y,1.789f),"403932","metal"));
            foreach(float x in new[]{-1.33f,-1.16f,-.95f})
                OnHinge(Box("HingeRivet",new(.021f,.021f,.012f),new(x,y,1.804f),"817764","metal"));
        }
        foreach(var side in new[]{-1f,1f})
        {
            var rotation=new Vector3(side*Mathf.DegToRad(31f),0,0);
            Box("RoofBoards"+side,new(4.50f,.10f,2.20f),new(0,2.89f,side*.94f),"625449","wood_facade",rotation,_hutRoof);
            Box("SettledRoofSnow"+side,new(4.55f,.075f,2.24f),new(0,2.98f,side*.94f),"bfcad5","snow_roof",rotation,_hutRoof);
        }
        using(var gables=new SurfaceTool())
        {
            gables.Begin(Mesh.PrimitiveType.Triangles);
            foreach(var side in new[]{-1f,1f})
            {
                var a=new Vector3(side*1.94f,2.38f,-1.72f);
                var b=new Vector3(side*1.94f,2.38f,1.72f);
                var c=new Vector3(side*1.94f,3.45f,0);
                var normal=Vector3.Right*side;
                foreach(var point in (b-a).Cross(c-a).Dot(normal)>0?new[]{a,c,b}:new[]{a,b,c})
                {gables.SetNormal(normal);gables.SetUV(new(point.Z,point.Y));gables.AddVertex(point);}
            }
            hut.AddChild(new MeshInstance3D {Name="BoardedGables",Mesh=gables.Commit(),MaterialOverride=wood});
        }
        foreach(var x in new[]{.21f,1.19f})Box("WindowJamb"+x,new(.10f,.98f,.13f),new(x,1.47f,1.76f),"8d8068","wood_furniture");
        foreach(var y in new[]{1.0f,1.94f})Box("WindowRail"+y,new(1.08f,.10f,.13f),new(.7f,y,1.76f),"8d8068","wood_furniture");
        Box("WindowMullion",new(.045f,.85f,.07f),new(.7f,1.47f,1.79f),"6d6252","wood_furniture",parent:_hutRoof);
        Box("WindowCrossbar",new(.94f,.042f,.08f),new(.7f,1.57f,1.79f),"604f3a","wood_furniture",parent:_hutRoof);
        Box("WindowSill",new(1.19f,.065f,.29f),new(.7f,.976f,1.84f),"716557","wood_facade");
        Box("SillSnow",new(1.205f,.038f,.145f),new(.7f,1.024f,1.901f),"ccd5dc","snow_roof");
        // The narrow stove pipe and the seams of the eaves go with the roof.
        var iron=PainterlyMaterialLibrary.ForColor("423f3d","metal");
        RuralPropGeometry.Tube(_hutRoof,"Flue",new(1.07f,2.98f,-.5f),new(1.07f,4.14f,-.5f),.103f,iron,14);
        RuralPropGeometry.Tube(_hutRoof,"FlueCap",new(1.07f,4.14f,-.5f),new(1.07f,4.21f,-.5f),.154f,iron,14);
        foreach (var side in new[]{-1f,1f})
        {
            Box("Fascia",new(4.53f,.13f,.073f),new(0,2.31f,side*1.89f),"68523c","wood_facade",parent:_hutRoof);
            Box("RoofEdge",new(.105f,.125f,2.25f),new(2.23f,2.878f,side*.94f),"8d765b","wood_facade",
                new(side*Mathf.DegToRad(31f),0,0),_hutRoof);
            Box("RoofEdge",new(.105f,.125f,2.25f),new(-2.23f,2.878f,side*.94f),"8d765b","wood_facade",
                new(side*Mathf.DegToRad(31f),0,0),_hutRoof);
        }
        var frost = ResourceLoader.Load<Texture2D>("res://assets/textures/painterly/frost_window_v1_albedo.png");
        _prologueHutGlass=new StandardMaterial3D { AlbedoColor=new Color("a67742"),Roughness=.56f,
            AlbedoTexture=frost, EmissionTexture=frost,
            EmissionEnabled=true,Emission=new Color("ffb15b"),EmissionEnergyMultiplier=1.75f };
        _hutRoof.AddChild(new MeshInstance3D { Name="WarmWindow",Position=new(.7f,1.47f,1.73f),
            Mesh=new BoxMesh { Size=new(.88f,.84f,.018f) },MaterialOverride=_prologueHutGlass });
        BuildPaneShadow(_hutRoof);
        _prologueHutLamp=new OmniLight3D { Name="WindowLight",Position=new(.7f,1.50f,2.38f),
            LightColor=new Color("ffc884"),LightEnergy=1.05f,LightSpecular=.03f,OmniRange=9f,ShadowEnabled=GraphicsQuality.Preset=="high",LightSize=.22f,
            DistanceFadeEnabled=true,DistanceFadeBegin=52f,DistanceFadeShadow=16f,DistanceFadeLength=10f };
        _prologueHutLamp.AddToGroup(GraphicsQuality.SoftShadowLampGroup);
        hut.AddChild(_prologueHutLamp);
        var pathAt = new Vector3(.7f, 1.5f, 2.22f);
        var pathTarget = new Vector3(-.72f, .08f, 8.3f);
        _prologueHutPathLight = new SpotLight3D
        {
            Name = "WarmWindowLightOnSnow", Position = pathAt,
            LightColor = new Color("ffd19a"), LightEnergy = 2.3f, SpotRange = 10.5f,
            SpotAngle = 43f, SpotAttenuation = .86f, ShadowEnabled = false,
            LightSpecular = .04f, DistanceFadeEnabled = true, DistanceFadeBegin = 48f,
            DistanceFadeLength = 12f
        };
        _prologueHutPathLight.Basis = Basis.LookingAt((pathTarget - pathAt).Normalized(), Vector3.Up);
        hut.AddChild(_prologueHutPathLight);
        var contact=new StaticBody3D { Name="ClosedHutContact",CollisionLayer=1,CollisionMask=0 };
        // Keep the doorway separate: the same physical shell can be entered later.
        // Shift the jamb contacts slightly into the wood to clear the player's capsule.
        void Solid(Vector3 at, Vector3 size) => contact.AddChild(new CollisionShape3D
            { Position = at, Shape = new BoxShape3D { Size = size } });
        foreach(var x in new[] { -1.90f, 1.90f }) Solid(new(x,1.2f,0),new(.2f,2.5f,3.6f));
        Solid(new(0,1.2f,-1.7f),new(3.9f,2.5f,.2f));
        Solid(new(-1.725f,1.2f,1.7f),new(.55f,2.5f,.2f));
        Solid(new(.775f,1.2f,1.7f),new(2.45f,2.5f,.2f));
        Solid(new(0,.01f,0),new(3.7f,.18f,3.52f));
        // Match the snow on the sill with a shallow walkable slope up to the footing.
        contact.AddChild(new CollisionShape3D { Position=new(-.95f,.003f,2.09f),
            Rotation=new(Mathf.DegToRad(9f),0,0),Shape=new BoxShape3D { Size=new(1.05f,.09f,.76f) } });
        BuildPorchSnow(hut);
        _hutClosedContact = new CollisionShape3D { Position=new(-.12f,1.18f,1.99f),
            Shape=new BoxShape3D { Size=new(3.43f,2.5f,.91f) } };
        contact.AddChild(_hutClosedContact);
        hut.AddChild(contact);
        // The snow contact protrudes in front of the door. The ray must meet
        // the handle's target just before the contact, without blocking feet.
        _tryHutDoor = new InteractionTarget
        {
            Name = "TryHutDoor", InteractionId = "urman.fullgame:local/try-hut-door",
            Prompt = "Открыть дверь", ShowPromptInPrologue = true,
            CollisionLayer = 4, CollisionMask = 0, Position = new(-.95f, 1.02f, 2.46f),
            PresentationRepeatAvailable = () => true,
            PresentationGate = () => hut.IsVisibleInTree() && _nightmareMoodApplied && !_nightmareClimax
                && _loop is Loop.Door or Loop.Crossing && !PhoneVisible
                && GetViewport().GetCamera3D() is { } view && hut.ToLocal(view.GlobalPosition).Z > 1.8f,
            PresentationRepeat = TryHutDoor
        };
        hut.AddChild(_tryHutDoor);
        _tryHutDoor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(.96f, 1.92f, .04f) } });
        // A few stacked firewood lengths are ordinary evidence of use.
        var stack=new Node3D { Name="CoveredFirewood",Position=new(2.3f,0,-.8f) };hut.AddChild(stack);
        for(var i=0;i<7;i++)RuralPropGeometry.Tube(stack,"SplitLog"+i,new(-.35f,.13f+i*.085f,-.32f),
            new(.35f,.13f+i*.085f,.32f),.075f,wood,8);
    }

    // Wind packs snow along the footing. Leave the walked-in slot by the
    // threshold at the elevation of the existing ramp, even after the reveal.
    private static void BuildPorchSnow(Node3D hut)
    {
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 Point(int i, int j)
        {
            float x = -2.55f + .1f*i, z = 1.66f + .1f*j;
            var basePoint = hut.Transform * new Vector3(x,0,z);
            var ground = ForestGroundHeight(basePoint.X,basePoint.Z) - hut.Position.Y;
            float cut = Mathf.SmoothStep(.41f,.83f,Mathf.Abs(x+.96f+.065f*Mathf.Sin(z*5f)));
            float edge = 1f-Mathf.SmoothStep(1.74f,2.51f,Mathf.Abs(x));
            float crest = .29f+.079f*Mathf.Sin(3.1f*x+.8f)+.023f*Mathf.Cos(8f*x-2f*z);
            float depth = 1f-Mathf.SmoothStep(1.79f,3.18f+.21f*Mathf.Sin(x*3.7f),z);
            return new(x,ground-.052f+cut*edge*depth*(crest+.08f),z);
        }
        void Vertex(Vector3 point)
        {
            surface.SetUV(new Vector2(point.X,point.Z)*.72f);
            surface.AddVertex(point);
        }
        for (int i=0; i<51; i++)
        for (int j=0; j<18; j++)
        {
            var a=Point(i,j); var b=Point(i+1,j); var c=Point(i+1,j+1); var d=Point(i,j+1);
            Vertex(a); Vertex(b); Vertex(c);
            Vertex(a); Vertex(c); Vertex(d);
        }
        surface.Index();
        surface.GenerateNormals();
        hut.AddChild(new MeshInstance3D { Name="PorchDrift", Mesh=surface.Commit(),
            MaterialOverride=PainterlyMaterialLibrary.ForColor("bfccd8","snow_ground") });
    }

    private void TryHutDoor()
    {
        if (_latchPressedAt >= 0 || _hutDoorLatch is not { } latch) return;
        _latchPressedAt = _nightmareElapsed;
        // The answer is final until the hut changes. Its approach trigger
        // remains independent of the handle, including on a failed save.
        _tryHutDoor?.SetPresentationEnabled(false);
        UiFoley.PlayWorld(this, latch.GlobalPosition, "metal_rattle", -9, 8, 1.5f);
        // The handle is within reach a step before the automatic doorstep trigger.
        if (_loop == Loop.Door) StartHutArrival();
        if (_prologueHudOwner is { } player && string.IsNullOrEmpty(player.CurrentRemark))
            player.ShowRemark("Айдар", _loop == Loop.Crossing && Fire(4, true)
                ? "Заперто. А звонок-то с тропы…" : "Заперто.");
    }

    private async void StartHutArrival()
    {
        if (_loop != Loop.Door || !_nightmareMoodApplied || _nightmareClimax || _prologueHutExtinguished
            || _writingKnock || _bridge is not { } bridge || !IsValidCurrentBridge(bridge)
            || bridge.SessionIdentity is not { } session || !ReferenceEquals(_nightmareSession, session)
            || bridge.ActiveSceneId != PrologueSceneId) return;
        _writingKnock = true;
        var saved = false;
        try
        {
            if (!await bridge.DispatchWorldPropsAsync(new JsonArray(new JsonObject { ["propId"] = PrologueHutKey, ["knocked"] = true }))
                || !IsValidCurrentBridge(bridge) || !ReferenceEquals(_nightmareSession, session)
                || !ReferenceEquals(bridge.SessionIdentity, session) || bridge.ActiveSceneId != PrologueSceneId) return;
            saved = true;
        }
        catch (Exception e) { GD.PushWarning($"Could not save hut arrival: {e.Message}"); return; }
        finally
        {
            _writingKnock = false;
            if (!saved && ReferenceEquals(_nightmareSession, session) && _loop == Loop.Door
                && _tryHutDoor is { } handle && IsInstanceValid(handle))
                handle.SetPresentationEnabled(true);
        }
        _prologueHutExtinguished = true;
        StopForestRing();
        _hutArrivalPending = true;
        CutHutLight();
        _hutReplyBeat = 0;
        _hutKnockTime = _nightmareElapsed;
    }

    private void CutHutLight()
    {
        _paneShadow?.Hide();
        if (_prologueHutLamp is { } lamp) lamp.LightEnergy = 0;
        if (_prologueHutPathLight is { } pathLight) pathLight.LightEnergy = 0;
        if (_prologueHutGlass is { } glass)
        {
            glass.EmissionEnabled = false;
            glass.AlbedoColor = new Color("161a1b");
        }
    }

    // No timer runs under the journal or during scene changes: the reply
    // advances on the same playable clock as the rest of the walk.
    private void ProcessPrologueHut()
    {
        if (_foresterHut is not { } hut) return;
        if (_latchPressedAt >= 0 && _hutDoorLatch is { } latch)
        {
            var elapsed = (float)(_nightmareElapsed - _latchPressedAt);
            var press = Mathf.SmoothStep(0, .13f, elapsed) - Mathf.SmoothStep(.22f, .4f, elapsed);
            latch.Rotation = new(0, 0, _accessibility.ReducedMotion ? 0 : .38f * press);
            if (elapsed >= .65f) _latchPressedAt = -1;
        }
        if (!_prologueHutExtinguished)
        {
            if (_prologueHutLamp is { LightEnergy: > 0 } && _prologueHutGlass is { } glass)
            {
                var shimmer = 1f + .035f * Mathf.Sin((float)_nightmareElapsed * 2.4f);
                // A light goes on across the road when the failed call answers in the woods.
                float answer = Mathf.SmoothStep(4.8f,5.35f,(float)_nightmareElapsed);
                _prologueHutLamp.LightEnergy = Mathf.Lerp(.14f,.49f,answer) * shimmer;
                if (_prologueHutPathLight is { } path) path.LightEnergy = Mathf.Lerp(.1f,2.45f,answer);
                glass.EmissionEnergyMultiplier = Mathf.Lerp(.12f,1.62f,answer) * shimmer;
            }
            if (!_hutArrivalPending && GetViewport().GetCamera3D() is { } camera)
            {
                var local = hut.ToLocal(camera.GlobalPosition);
                var atThreshold = local.Z is > 1.45f and < 4.5f && local.X is > -2.3f and < .45f;
                var besideWindow = local.Z is > 1.25f and < 4.2f && local.X is > .2f and < 1.65f;
                if (atThreshold || besideWindow) StartHutArrival();
            }
            return;
        }
        // The light dies first. A timber creak, then brush in the snow, then the path opens.
        if (_hutReplyBeat == 0 && _nightmareElapsed - _hutKnockTime >= .48)
        {
            _hutReplyBeat = 1;
            UiFoley.PlayWorld(this, hut.ToGlobal(new Vector3(.55f, 1.3f, 1.55f)), "door_creak", -12f, 12f, 2f);
        }
        else if (_hutReplyBeat == 1 && _nightmareElapsed - _hutKnockTime >= 1.55)
        {
            _hutReplyBeat = 2;
            UiFoley.PlayWorld(this, hut.ToGlobal(new Vector3(1.05f, .2f, -.7f)), "forest/brush_rustle", -10f, 14f, 2f);
        }
        else if (_hutReplyBeat == 2 && _nightmareElapsed - _hutKnockTime >= 2.65)
        {
            _hutReplyBeat = 3;
            BeginForestLoop();
        }
    }

    // A resumed arrival is already committed. Do not replay the door animation or
    // dispatch another interaction merely to reconstruct its presentation.
    private void RestoreHutKnock()
    {
        _prologueHutExtinguished = true;
        _hutArrivalPending = false;
        _hutReplyBeat = 7;
        CutHutLight();
        if (_hutHinge is { } hinge) hinge.Rotation = new(0,.11f,0);
    }

    private bool HutInView(Camera3D camera)
    {
        // The sphere includes the eaves, the log ends and the chimney cap.
        var centre = ToGlobal(PrologueHutPosition + Vector3.Up * 1.8f);
        foreach (var plane in camera.GetFrustum())
            if (plane.DistanceTo(centre) > 3.65f) return false;
        return true;
    }

    private void TickHutReveal(Camera3D camera)
    {
        if (_doorOpenedAt >= 0 && _hutHinge is { } door)
        {
            float elapsed = (float)(_nightmareElapsed - _doorOpenedAt);
            float turn = Mathf.SmoothStep(.08f,1.55f,elapsed);
            door.Rotation = new Vector3(0,.11f,0).Lerp(HutDoorOpen,turn);
            if (turn >= 1f)
            {
                _hutClosedContact?.SetDeferred(CollisionShape3D.PropertyName.Disabled,true);
                _doorOpenedAt = -1;
            }
        }
        if (_hutRuin is { Visible: true } && _hutRoof is { Visible: true } intact
            && _brokenRoof is { } broken && !HutInView(camera))
        {
            intact.Hide();
            broken.Show();
        }
    }

    private void RevealHutRuin(bool openInView = false)
    {
        if (_foresterHut is not { } hut || _hutRoof is not { } roof) return;
        RestoreHutKnock();
        _tryHutDoor?.SetPresentationEnabled(false);
        roof.Visible = openInView;
        _doorOpenedAt = openInView ? _nightmareElapsed : -1;
        if (openInView)
            UiFoley.PlayWorld(this, hut.ToGlobal(new(-1.39f,1f,1.72f)), "door_creak", -6, 30, 9);
        else
        {
            if (_hutHinge is { } hinge) hinge.Rotation = HutDoorOpen;
            _hutClosedContact?.SetDeferred(CollisionShape3D.PropertyName.Disabled,true);
        }
        if (_hutRuin is { } existing)
        {
            existing.Show();
            if (_brokenRoof is { } broken) broken.Visible = !openInView;
            return;
        }

        // The logs, gables, stepped sill and door all stay exactly where they were.
        var ruin = new Node3D { Name = "WeatheredInterior" };
        hut.AddChild(ruin);
        _hutRuin = ruin;
        var outside = _brokenRoof = new Node3D { Name="ExposedRafters", Visible=!openInView };
        ruin.AddChild(outside);
        var timber = PainterlyMaterialLibrary.ForColor("655042","wood_facade");
        var boards = PainterlyMaterialLibrary.ForColor("867159","wood_furniture");
        var snow = PainterlyMaterialLibrary.ForColor("d8e2eb","snow_roof");
        var rust = PainterlyMaterialLibrary.ForColor("6b4d38","metal");
        var shadow = PainterlyMaterialLibrary.ForColor("211d1a","metal");
        var ivory = PainterlyMaterialLibrary.ForColor("cdc1a1","metal");
        void RoofBlock(string name,Vector3 size,Vector3 at,Material material,Vector3 tilt=default)
            => RuralPropGeometry.Block(outside,name,size,at,material,.004f,tilt);
        void Block(string name,Vector3 size,Vector3 at,Material material,Vector3 tilt=default)
            => RuralPropGeometry.Block(ruin,name,size,at,material,.004f,tilt);
        var drift = new SphereMesh { Radius=.5f,Height=1,RadialSegments=12,Rings=6 };
        void Snow(string name,Vector3 at,Vector3 scale) =>
            ruin.AddChild(new MeshInstance3D { Name=name,Position=at,Scale=scale,Mesh=drift,MaterialOverride=snow });

        // Roof strips end on the remaining rafters. The gap faces the approach.
        RoofBlock("RidgeBeam",new(4.21f,.14f,.15f),new(0,3.38f,0),timber);
        foreach (var side in new[] { -1f, 1f })
        {
            var tilt=new Vector3(side*31,0,0);
            foreach (var x in new[]{-1.87f,-1.21f,1.03f,1.87f})
                RoofBlock("Rafter",new(.105f,.14f,2.18f),new(x,2.86f,side*.9f),timber,tilt);
            foreach (var (x,width) in new[]{(-1.63f,1.22f),(1.54f,1.35f)})
            {
                RoofBlock("RoofEnd",new(width,.09f,2.18f),new(x,2.96f,side*.93f),boards,tilt);
                RoofBlock("RoofDrift",new(width,.12f,2.19f),new(x,3.06f,side*.93f),snow,tilt);
            }
            for (var i=0;i<5;i++)
            {
                float length=.24f+((i*3+(side<0?2:0))%5)*.094f;
                var pos=new Vector3(-.84f+i*.375f,3.51f-length*.25f,side*length*.43f);
                RoofBlock("SplitPlank",new(.35f,.074f,length),pos,timber,tilt);
                RoofBlock("IcyEdge",new(.34f,.048f,length*.88f),pos+Vector3.Up*.061f,snow,tilt);
            }
        }
        RoofBlock("BrokenMullion",new(.047f,.43f,.064f),new(.6f,1.24f,1.78f),boards,new(0,0,21));
        outside.AddChild(new MeshInstance3D { Name="WindowDrift", Position=new(.73f,1.06f,1.73f),
            Scale=new(.83f,.15f,.29f), Mesh=drift, MaterialOverride=snow });
        Snow("BankUnderSkylight",new(.77f,.125f,.1f),new(2.12f,.64f,2.42f));
        Snow("BankAtRear",new(-.13f,.106f,-1.26f),new(2.7f,.46f,.68f));
        Snow("ThroughDoor",new(-1.415f,.089f,1.52f),new(.39f,.143f,1.46f));
        foreach (var i in new[]{0,1,2})
            Block("CollapsedRoofBoard",new(.18f,.077f,2.49f),new(1.15f+i*.2f,1.27f,.26f),timber,new(57+i*5,0,5*i));

        var desk = new Vector3(-.93f,.839f,-.61f);
        Block("Bench",new(1.23f,.08f,.65f),desk,boards);
        foreach(var x in new[]{-.51f,.51f})
            foreach(var z in new[]{-.25f,.25f})
                Block("BenchLeg",new(.072f,.72f,.074f),desk+new Vector3(x,-.38f,z),timber);
        var contact = hut.GetNode<StaticBody3D>("ClosedHutContact");
        // Inside the intact shell this contact is inaccessible, and can stay
        // enabled across scene visibility changes without affecting the approach.
        contact.AddChild(new CollisionShape3D { Position=new(-.93f,.46f,-.61f),
            Shape=new BoxShape3D { Size=new(1.22f,.84f,.64f) } });
        var r = RadioCabinetPosition;
        Block("OldRadio",new(.78f,.36f,.42f),r,timber);
        Superorganism.Note(ruin, r + new Vector3(-.16f, .183f, .03f), new(-90, -7, 0), .395f,
            "Вынул батарейки.\nСуперорганизм\nсказал спасибо.");
        Block("Cloth",new(.68f,.24f,.014f),r+new Vector3(0,.025f,.216f),shadow);
        for (var j=0;j<7;j++)
            Block("GrilleBar",new(.36f,.009f,.016f),r+new Vector3(-.136f,.12f-j*.029f,.23f),boards);
        Block("Dial",new(.223f,.073f,.018f),r+new Vector3(.186f,.076f,.229f),ivory);
        _radioDialGlow = new StandardMaterial3D
        {
            AlbedoColor = new Color("694b2d"), EmissionEnabled = true,
            Emission = new Color("e2a35a"), EmissionEnergyMultiplier = .28f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        Block("RadioDialGlass",new(.191f,.052f,.012f),r+new Vector3(.186f,.078f,.242f),_radioDialGlow);
        _radioGlow = new OmniLight3D
        {
            Name = "RadioDialAmberGlow", Position = r + new Vector3(.16f,.12f,.35f),
            LightColor = new Color("ffbf76"), LightEnergy = .9f, OmniRange = 4.2f,
            ShadowEnabled = false, LightSpecular = 0f
        };
        ruin.AddChild(_radioGlow);
        Block("Needle",new(.009f,.072f,.012f),r+new Vector3(.17f,.076f,.245f),rust);
        foreach(var x in new[]{.123f,.255f})
            RuralPropGeometry.Tube(ruin,"ReceiverKnob",r+new Vector3(x,-.045f,.219f),r+new Vector3(x,-.045f,.268f),.036f,rust,12);
        RuralPropGeometry.Tube(ruin,"BentAerial",r+new Vector3(-.24f,.178f,-.107f),r+new Vector3(-.45f,.443f,-.07f),.008f,rust,8);
        var cable = new Vector3(.35f,-.11f,0);
        foreach (var next in new[] { new Vector3(.47f,-.16f,.12f), new Vector3(.51f,-.16f,.36f),
            new Vector3(.51f,-.23f,.39f), new Vector3(.47f,-.44f,.42f) })
        {
            RuralPropGeometry.Tube(ruin,"BrokenCable",r+cable,r+next,.016f,shadow,7);
            cable=next;
        }
        foreach(var side in new[]{-1f,1f})
            RuralPropGeometry.Tube(ruin,"BareEnd",r+cable,r+cable+new Vector3(side*.03f,-.068f,.011f),.006f,rust,6);
        // Snow settles on the upper edge, not halfway up the grille.
    }

    private void BeginPrologueWaking()
    {
        ReleasePrologueWaking();
        ResetHutDoor();
        if (_walkedOffCoach) return;
        var layer=new CanvasLayer { Name="PrologueOpeningEyes",Layer=98 };AddChild(layer);
        _prologueOpeningEyes=layer;
        var dark=new ColorRect { Color=Colors.Black,AnchorRight=1,AnchorBottom=1,MouseFilter=Control.MouseFilterEnum.Ignore };
        layer.AddChild(dark);
        var open=layer.CreateTween();
        open.TweenInterval(.25);
        open.TweenProperty(dark,"color:a",0f,_accessibility.ReducedMotion?1.2:2.4).SetTrans(Tween.TransitionType.Sine);
        open.TweenCallback(Callable.From(layer.QueueFree));
        UiFoley.PlayWorld(this, GlobalPosition, "forest/wind_gust", -10f, 30f, 6f);
    }

    private void ResetHutDoor()
    {
        _doorOpenedAt=-1;
        _latchPressedAt=-1;
        _tryHutDoor?.SetPresentationEnabled(true);
        _prologueHutExtinguished=false;
        _hutArrivalPending=false;
        _hutReplyBeat=0;
        if (_hutRoof is { } roof) roof.Visible=true;
        if (_hutRuin is { } ruin) ruin.Visible=false;
        _hutClosedContact?.SetDeferred(CollisionShape3D.PropertyName.Disabled,false);
        if (_hutHinge is { } hinge) hinge.Rotation=Vector3.Zero;
        if (_hutDoorLatch is { } latch) latch.Rotation = Vector3.Zero;
        if(_prologueHutLamp is { } lamp)lamp.LightEnergy=1.05f;
        if(_prologueHutPathLight is { } pathLight)pathLight.LightEnergy=2.3f;
        if(_prologueHutGlass is { } glass){glass.EmissionEnabled=true;glass.AlbedoColor=new Color("a67742");}
    }

    private void ReleasePrologueWaking()
    {
        var layer=_prologueOpeningEyes;
        _prologueOpeningEyes=null;
        if(layer is not null && GodotObject.IsInstanceValid(layer))
        {
            layer.Hide();
            layer.QueueFree();
        }
    }

}
