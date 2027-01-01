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
    private ShaderMaterial? _prologueHutGlass;
    private MultiMeshInstance3D? _flueSmoke;
    private bool _prologueHutExtinguished;
    private int _hutReplyBeat;
    private double _hutKnockTime;
    private bool _hutArrivalPending;
    private SpotLight3D? _radioGlow;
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
        using var cylinder=round.GetMeshArrays();
        var logPoints=cylinder[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var logNormals=cylinder[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var logUv=cylinder[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var logIndices=cylinder[(int)Mesh.ArrayType.Index].AsInt32Array();
        var logIndex=0;
        void Log(Vector3 a,Vector3 b)
        {
            var index=logIndex++;
            var delta=(index&2)==0?b-a:a-b;
            var roll=new Basis(Vector3.Up,((index*7+index/5)%10)*Mathf.Tau/10f);
            var rotation=new Basis(new Quaternion(Vector3.Up,delta.Normalized()))*roll;
            var length=delta.Length();
            var basis=rotation*Basis.FromScale(new Vector3(1,length,1));
            // Run the grain along the whole log without crossing the atlas seam.
            // The two end-grain islands keep the cylinder's original UVs.
            var strip=.115f+.27f*(index*7%13)/12f;
            var span=length*.225f;
            var startU=.01f+(.98f-span)*(index*5%17)/16f;
            for(int i=0;i<logPoints.Length;i++)
            {
                var p=basis*logPoints[i];
                logs.SetNormal(rotation*logNormals[i]);
                logs.SetUV(Mathf.Abs(logNormals[i].Y)>.5f ? logUv[i]
                    : new Vector2((logPoints[i].Y+.5f)*span+startU,strip-p.Y*.94f));
                logs.AddVertex((a+b)*.5f+p);
            }
            foreach(var i in logIndices) logs.AddIndex(index*logPoints.Length+i);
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
        logs.GenerateTangents();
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
        }
        BuildHutSnow(_hutRoof);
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
        var vapour = new StandardMaterial3D
        {
            AlbedoTexture = SoftDot(), AlbedoColor = new(.54f, .64f, .76f, .17f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled, BillboardKeepScale = true
        };
        _flueSmoke = new MultiMeshInstance3D
        {
            Name = "StoveSmoke", Position = new(1.07f, 4.21f, -.5f), Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Multimesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true,
                Mesh = new QuadMesh { Size = Vector2.One, Material = vapour }, InstanceCount = 18
            }
        };
        _hutRoof.AddChild(_flueSmoke);
        foreach (var side in new[]{-1f,1f})
        {
            Box("Fascia",new(4.53f,.13f,.073f),new(0,2.31f,side*1.89f),"68523c","wood_facade",parent:_hutRoof);
            Box("RoofEdge",new(.105f,.125f,2.25f),new(2.23f,2.878f,side*.94f),"8d765b","wood_facade",
                new(side*Mathf.DegToRad(31f),0,0),_hutRoof);
            Box("RoofEdge",new(.105f,.125f,2.25f),new(-2.23f,2.878f,side*.94f),"8d765b","wood_facade",
                new(side*Mathf.DegToRad(31f),0,0),_hutRoof);
        }
        // The story lamp must never dim another house sharing the village material.
        var glass = _prologueHutGlass = (ShaderMaterial)VillageWindowMaterials.For("ForestersWinterHut").Duplicate();
        var pane = new MeshInstance3D { Name="WarmWindow",Position=new(.7f,1.47f,1.737f),
            Mesh=new QuadMesh { Size=new(.88f,.84f) },MaterialOverride=glass };
        _hutRoof.AddChild(pane);
        // Centre the lamp behind the curtains instead of picking an unlit village room.
        var origin = pane.GlobalPosition;
        glass.SetShaderParameter("curtain_phase", 2f + Mathf.PosMod(.55f - origin.X*.327f - origin.Z*.583f, 1f));
        glass.SetShaderParameter("room_color", new Color("ffad5b"));
        glass.SetShaderParameter("frost_strength", .79f);
        glass.SetShaderParameter("day_gain", 1f);
        glass.SetShaderParameter("television", 0f);
        glass.SetShaderParameter("lamp_energy", 0f);
        BuildPaneShadow(_hutRoof);
        _prologueHutLamp=new OmniLight3D { Name="WindowLight",Position=new(.7f,1.50f,2.38f),
            LightColor=new Color("ffc884"),LightEnergy=1.05f,LightSpecular=.03f,OmniRange=9f,ShadowEnabled=GraphicsQuality.Preset=="high",LightSize=.22f,
            DistanceFadeEnabled=true,DistanceFadeBegin=52f,DistanceFadeShadow=16f,DistanceFadeLength=10f };
        _prologueHutLamp.AddToGroup(GraphicsQuality.SoftShadowLampGroup);
        hut.AddChild(_prologueHutLamp);
        var pathAt = new Vector3(.7f, 1.5f, 2.22f);
        var pathTarget = WindowPathAim;
        _prologueHutPathLight = new SpotLight3D
        {
            Name = "WarmWindowLightOnSnow", Position = pathAt,
            LightColor = new Color("ffbd7d"), LightEnergy = 2.3f, SpotRange = 10.5f,
            SpotAngle = 27f, SpotAttenuation = .86f, ShadowEnabled = GraphicsQuality.Preset == "high",
            LightSpecular = .04f, DistanceFadeEnabled = true, DistanceFadeBegin = 48f,
            DistanceFadeLength = 12f
        };
        if (_prologueHutPathLight.ShadowEnabled)
            _prologueHutPathLight.LightProjector = WindowSilhouettes.MakeCurtainProjection();
        _prologueHutPathLight.AddToGroup(GraphicsQuality.SoftShadowLampGroup);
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
            Prompt = "Дёрнуть ручку", ShowPromptInPrologue = true,
            CollisionLayer = 4, CollisionMask = 0, Position = new(-.95f, 1.02f, 2.46f),
            PresentationRepeatAvailable = () => true,
            PresentationGate = () => hut.IsVisibleInTree() && _nightmareMoodApplied && !_nightmareClimax
                && _loop is Loop.Door or Loop.Crossing && !PhoneVisible
                && GetViewport().GetCamera3D() is { } view && hut.ToLocal(view.GlobalPosition).Z > 1.8f,
            PresentationRepeat = TryHutDoor
        };
        hut.AddChild(_tryHutDoor);
        _tryHutDoor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(.96f, 1.92f, .04f) } });
        // Tuck the wood store behind the left jamb. The other corner belongs to the escape trail.
        var foot=hut.Transform * new Vector3(-2.74f,0,1.18f);
        var stack=new Node3D { Name="CoveredFirewood",
            Position=new(-2.74f,ForestGroundHeight(foot.X,foot.Z)-hut.Position.Y,1.18f) };
        hut.AddChild(stack);
        foreach (var z in new[]{-.21f,.21f})
        {
            Box("Sleeper",new(1.36f,.20f,.12f),new(0,.04f,z),"504338","wood_facade",parent:stack);
            foreach (var x in new[]{-.64f,.64f})
            {
                var height=1.34f+x*.25f-.14f;
                Box("Upright",new(.09f,height,.09f),new(x,.14f+height*.5f,z),"735e47","wood_facade",parent:stack);
            }
        }
        Box("LeanTo",new(1.57f,.064f,.88f),new(0,1.37f,0),"565954","roof_metal",
            new(0,0,Mathf.Atan(.25f)),stack);
        RuralPropGeometry.AttachMemberContacts(stack,contact);

        // Flat octagonal faces rest on the sleepers. Keep the uneven cuts and the bark in two draws.
        using var bark=new SurfaceTool(); bark.Begin(Mesh.PrimitiveType.Triangles);
        using var cuts=new SurfaceTool(); cuts.Begin(Mesh.PrimitiveType.Triangles);
        using var billet=new CylinderMesh { TopRadius=.08f,BottomRadius=.08f,Height=1f,RadialSegments=8,Rings=0 };
        var across=new Basis(Vector3.Right,Mathf.Pi/2)*new Basis(Vector3.Up,Mathf.Pi/8);
        int[] courses={6,6,5,7,6,7,7,8};
        for (var col=0;col<courses.Length;col++)
        for (var row=0;row<courses[col];row++)
        {
            float length=.59f+.051f*Mathf.Sin(13.7f*col+4.1f*row);
            var centre=new Vector3((col-3.5f)*.148f,.214f+row*.148f,length*.5f-.29f);
            bark.AppendFrom(billet,0,new Transform3D(across.ScaledLocal(new(1,length,1)),centre));
            for (int face=-1;face<=1;face+=2)
            {
                var end=centre+Vector3.Back*(face*(length*.5f+.001f));
                cuts.SetNormal(Vector3.Back*face);
                void Cut(Vector2 p)
                {
                    cuts.SetUV(Vector2.One*.5f+p*.5f);
                    cuts.AddVertex(end+new Vector3(p.X,p.Y,0)*.069f);
                }
                for (int i=0;i<8;i++)
                {
                    Cut(Vector2.Zero);
                    Cut(Vector2.FromAngle((i+.5f)*Mathf.Pi/4));
                    Cut(Vector2.FromAngle((i+.5f-face)*Mathf.Pi/4));
                }
            }
        }
        RuralPropGeometry.Part(stack,"SplitLogs",bark.Commit(),Vector3.Zero,PainterlyMaterialLibrary.ForColor("694c35","wood_split_uv"));
        RuralPropGeometry.Part(stack,"SawnEnds",cuts.Commit(),Vector3.Zero,PainterlyMaterialLibrary.ForColor("bc905d","wood_cut"));
        // Keep contact inside the shortest course, clear of the front overhang.
        Solid(stack.Position+new Vector3(0,.51f,-.02f),new(1.18f,.74f,.53f));
    }

    private static void BuildHutSnow(Node3D roof)
    {
        const int across = 40, along = 32;
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        float slope = Mathf.Tan(Mathf.DegToRad(31f));
        for (int i = 0; i <= across; i++)
        for (int j = 0; j <= along; j++)
        {
            float u = -Mathf.Cos(Mathf.Pi * i / across);
            float v = -Mathf.Cos(Mathf.Pi * j / along);
            float x = 2.315f * u;
            float z = v * (2.01f + .023f * Mathf.Sin(5.4f*x) + .012f * Mathf.Sin(13f*x));
            // Follow both boards across the ridge, then curl the wind-packed lip over the fascia.
            float deck = 2.89f + (.94f - Mathf.Sqrt(z*z + .014f)) * slope;
            float rim = Mathf.SmoothStep(.94f, 1f, Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)));
            float drift = .224f + .047f*Mathf.Sin(3.2f*x + z) + .023f*Mathf.Sin(7.7f*x - 3.6f*z)
                + .014f*Mathf.Cos(13.8f*x + 7f*z);
            surface.SetUV(new(x, z));
            surface.AddVertex(new(x - .084f*u*rim, deck + Mathf.Lerp(drift, .043f, rim), z - .136f*v*rim));
            if (i == 0 || j == 0) continue;
            int d = i * (along + 1) + j, b = d - along - 1;
            surface.AddIndex(b-1); surface.AddIndex(d-1); surface.AddIndex(d);
            surface.AddIndex(b-1); surface.AddIndex(d); surface.AddIndex(b);
        }
        surface.GenerateNormals();
        roof.AddChild(new MeshInstance3D { Name = "SettledRoofSnow", Mesh = surface.Commit(),
            MaterialOverride = PainterlyMaterialLibrary.ForColor("d2deea", "snow_roof") });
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
            glass.SetShaderParameter("lamp_energy", 0f);
            glass.SetShaderParameter("occupancy", 0f);
        }
    }

    // The prologue clock freezes under the journal. Only smoke already above the flue survives the knock.
    private void TickStoveSmoke()
    {
        if (_flueSmoke is not { } smoke) return;
        const float life = 5.2f;
        float elapsed = (float)_nightmareElapsed - 4.8f;
        float sinceKnock = _prologueHutExtinguished ? (float)(_nightmareElapsed - _hutKnockTime) : 0f;
        smoke.Visible = elapsed > 0 && !_accessibility.ReducedMotion && !GraphicsQuality.Low
            && (!_prologueHutExtinguished || (_hutArrivalPending && sinceKnock < life));
        if (!smoke.Visible) return;
        var wind = smoke.GlobalBasis.Inverse() * new Vector3(-.25f, 0, .09f);
        var plume = smoke.Multimesh;
        int count = plume.InstanceCount;
        for (int i = 0; i < count; i++)
        {
            float age = Mathf.PosMod(elapsed - i*life/count, life);
            float density = age > elapsed || age < sinceKnock ? 0f
                : Mathf.SmoothStep(0f, .28f, age) * (1f - Mathf.SmoothStep(.9f, life, age));
            float drift = age * (.36f + .42f*age + .16f*Mathf.Sin(3.1f*age - elapsed*1.6f));
            var centre = Vector3.Up * (.62f * age) + wind * drift;
            plume.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * (.34f + .35f*age)), centre));
            plume.SetInstanceColor(i, new Color(1f, 1f, 1f, density));
        }
    }

    // No timer runs under the journal or during scene changes: the reply
    // advances on the same playable clock as the rest of the walk.
    private void ProcessPrologueHut()
    {
        if (_foresterHut is not { } hut) return;
        TickStoveSmoke();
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
                var time = (float)_nightmareElapsed;
                var shimmer = _accessibility.ReducedMotion ? 1f
                    : 1f + .043f * Mathf.Sin(time*2.4f) + .021f * Mathf.Sin(time*6.7f);
                if (_paneShadow is { Visible:true } && _paneRiseAt >= 0)
                    shimmer *= 1f - .29f * Mathf.SmoothStep(0f, .8f, (float)(_nightmareElapsed - _paneRiseAt))
                        * (1f - Mathf.SmoothStep(2.28f, 2.85f, (float)(_nightmareElapsed - _paneRiseAt)));
                // A light goes on across the road when the failed call answers in the woods.
                float answer = Mathf.SmoothStep(4.8f,5.35f,(float)_nightmareElapsed);
                _prologueHutLamp.LightEnergy = Mathf.Lerp(.14f,.49f,answer) * shimmer;
                if (_prologueHutPathLight is { } path) path.LightEnergy = Mathf.Lerp(.1f,2.45f,answer) * shimmer;
                glass.SetShaderParameter("lamp_energy", Mathf.Lerp(.045f,1.32f,answer) * shimmer);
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
        // A step on the boards inside, then another outside on the way to the phone.
        if (_hutReplyBeat == 0 && _nightmareElapsed - _hutKnockTime >= .48)
        {
            _hutReplyBeat = 1;
            var boards = hut.ToGlobal(new Vector3(-.95f, .18f, 1.26f));
            PlayNightmareSample("res://assets/audio/act1/footsteps/step_interior_floor_02.wav", boards, -5, 12, 2);
            UiFoley.PlayWorld(this, boards, "through_door", -15, 12, 2);
        }
        else if (_hutReplyBeat == 1 && _nightmareElapsed - _hutKnockTime >= 1.55)
        {
            _hutReplyBeat = 2;
            var step = HandsetTrailPoint(2.4f);
            PlayNightmareSample("res://assets/audio/act1/footsteps/step_snow_packed_00.wav", ToGlobal(step), -4, 17, 3);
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
            SaveLoop(_loop == Loop.Echo ? Loop.Receiver : _loop);
        }
    }

    private void RevealHutRuin(bool keepRoof, bool restoring = false)
    {
        if (_foresterHut is not { } hut || _hutRoof is not { } roof) return;
        RestoreHutKnock();
        _tryHutDoor?.SetPresentationEnabled(false);
        // Continue can restore a still-watched roof without replaying the opening.
        roof.Visible = keepRoof;
        _doorOpenedAt = keepRoof && !restoring ? _nightmareElapsed : -1;
        if (_doorOpenedAt >= 0)
            UiFoley.PlayWorld(this, hut.ToGlobal(new(-1.39f,1f,1.72f)), "door_creak", -6, 30, 9);
        else
        {
            if (_hutHinge is { } hinge) hinge.Rotation = HutDoorOpen;
            _hutClosedContact?.SetDeferred(CollisionShape3D.PropertyName.Disabled,true);
        }
        if (_hutRuin is { } existing)
        {
            existing.Show();
            if (_brokenRoof is { } broken) broken.Visible = !keepRoof;
            return;
        }

        // The logs, gables, stepped sill and door all stay exactly where they were.
        var ruin = new Node3D { Name = "WeatheredInterior" };
        hut.AddChild(ruin);
        _hutRuin = ruin;
        var outside = _brokenRoof = new Node3D { Name="ExposedRafters", Visible=!keepRoof };
        ruin.AddChild(outside);
        var timber = PainterlyMaterialLibrary.ForColor("655042","wood_facade");
        var boards = PainterlyMaterialLibrary.ForColor("867159","wood_furniture");
        var snow = PainterlyMaterialLibrary.ForColor("d8e2eb","snow_roof");
        var rust = PainterlyMaterialLibrary.ForColor("6b4d38","metal");
        var shadow = PainterlyMaterialLibrary.ForColor("211d1a","metal");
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
        var cabinet = new MeshInstance3D { Name = "OldRadio", Position = r };
        ruin.AddChild(cabinet);
        var grille = new MeshInstance3D { Name = "RadioGrille", Position = Act1ConnectedWorld.RadioGrilleOffset };
        cabinet.AddChild(grille);
        var receiver = Act1ConnectedWorld.DressBabaiRadio(cabinet, cabinet, grille);
        _radioDialGlow = receiver.Lamp;
        _radioDialGlow.Emission = new Color("ed9b42");
        Superorganism.Note(ruin, r + new Vector3(-.16f, .183f, .03f), new(-90, -7, 0), .395f,
            "Вынул батарейки.\nСуперорганизм\nсказал спасибо.");
        // A broad bounce from the left edge of the bench grazes the dial,
        // print and threshold. The woodpile stays behind the cone.
        _radioGlow = new SpotLight3D
        {
            Name = "RadioDialAmberGlow", Position = r + new Vector3(-.59f,.04f,.54f),
            Basis = Basis.LookingAt(new Vector3(1, -.12f, -.04f).Normalized(), Vector3.Up),
            LightColor = new Color("ffbf76"), LightEnergy = .82f,
            SpotRange = 3.25f, SpotAngle = 84f, SpotAngleAttenuation = 4f,
            ShadowEnabled = false, LightSpecular = 0f
        };
        ruin.AddChild(_radioGlow);
        RuralPropGeometry.Tube(ruin,"BentAerial",r+new Vector3(-.24f,.178f,-.107f),r+new Vector3(-.45f,.443f,-.07f),.008f,rust,8);

        // The print glimpsed on the coach catches the light through the doorway.
        // Pin the top margin to the rear log at y=1.69, leaving the bottom slightly loose.
        var print = RuralPropGeometry.Part(ruin, "ForestPrintPaper", RuralPropGeometry.Box(new(.38f, .264f, .0014f)),
            new(r.X + .225f, 1.565f, -1.589f), PainterlyMaterialLibrary.ForColor("e5dac0", "paper", sheltered: true),
            new(-1.5f, 0, -2.4f));
        print.AddChild(new MeshInstance3D
        {
            Name = "ForestPrint", Position = new(0, 0, .0014f),
            Mesh = new QuadMesh { Size = new(.36f, .24f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = LoadTexture(ProloguePhotoTexturePath), AlbedoColor = new("fff5df"),
                Roughness = .91f, MetallicSpecular = .11f
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        RuralPropGeometry.Tube(print, "PrintTack", new(0, .125f, -.024f), new(0, .125f, .004f), .005f, rust, 10);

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

    private void BeginPrologueWaking(bool resumingPursuit)
    {
        ReleasePrologueWaking();
        ResetHutDoor();
        if (_walkedOffCoach || resumingPursuit) return;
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

    private static readonly Vector3 WindowPathAim = new(-.46f, .08f, 6.6f);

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
        if (_prologueHutPathLight is { } pathLight)
        {
            pathLight.Basis = Basis.LookingAt(WindowPathAim - pathLight.Position, Vector3.Up);
            pathLight.LightEnergy = 2.3f;
        }
        _prologueHutGlass?.SetShaderParameter("occupancy", 1f);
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
