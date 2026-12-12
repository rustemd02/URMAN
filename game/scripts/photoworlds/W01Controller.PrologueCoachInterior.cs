using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private OmniLight3D? _coachReadingLight;

    private void BuildPassengerRow(Node3D body)
    {
        var metal = PainterlyMaterialLibrary.ForColor("65584b", "metal", sheltered:true);
        var edge = PainterlyMaterialLibrary.ForColor("312920", "leather", sheltered:true);
        var thread = PainterlyMaterialLibrary.ForColor("b19a70", "cloth", sheltered:true);
        var cloth = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_disabled;
            void fragment(){
                float weave=.85+.09*sin(UV.x*1650.)+.06*sin(UV.y*1450.);
                float hem=1.-smoothstep(.005,.009,abs(UV.y-.959));
                float line=1.-smoothstep(.001,.003,abs(UV.y-.935));
                ALBEDO=mix(vec3(.112,.034,.024),vec3(.39,.21,.076),hem+line)*weave;
                ROUGHNESS=.96;
            }
            """ } };
        // Tie the curtains back against the posts, leaving the central glass clear.
        using var folds = new SurfaceTool();
        folds.Begin(Mesh.PrimitiveType.Triangles);
        const int strips=96;
        void V(int i, int bottom)
        {
            float u=(float)i/strips;
            float a=u*Mathf.Tau*7;
            folds.SetUV(new Vector2(u,bottom));
            folds.AddVertex(new Vector3(.028f*Mathf.Sin(a)+.006f*Mathf.Sin(2*a),
                1.825f-bottom*(1.042f+.011f*Mathf.Cos(a)),(u-.5f)*(.22f+.055f*bottom)));
        }
        for (var i=0;i<strips;i++)
        {
            V(i,0);V(i,1);V(i+1,0);V(i+1,0);V(i,1);V(i+1,1);
        }
        folds.GenerateNormals();
        var panel=folds.Commit();
        foreach(var side in new[]{-1f,1f})
        {
            RuralPropGeometry.Tube(body,"CurtainRail",new(side*1.12f,1.84f,-3.68f),new(side*1.12f,1.84f,2.7f),.014f,metal);
            for(int i=0;i<4;i++)
                body.AddChild(new MeshInstance3D { Name="GatheredDrape",Mesh=panel,MaterialOverride=cloth,
                    Position=new(side*1.136f,0,2.28f-i*1.78f),CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
        }
        // Thawing glass: a soft scattered reflection only near the cold rubber seals.
        var glass = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never, fog_disabled;
            float grain(vec2 p){return fract(sin(dot(p,vec2(13.71,49.8)))*43758.55);}
            void fragment(){
                vec2 uv=UV;
                float n=grain(floor(uv*vec2(910.,580.)));
                vec2 edge=abs(uv*2.-1.);
                float rim=smoothstep(.57,1.04,max(edge.x,edge.y)+.07*n);
                float runs=pow(max(0.,cos(uv.x*347.+sin(uv.y*8.)*.24)),15.);
                float band=1.-smoothstep(.0,.018,abs(uv.y-.18-.13*uv.x));
                ALBEDO=mix(vec3(.09,.145,.2),vec3(.41,.5,.56),n*.27+rim*.38)+band*vec3(.17,.12,.064);
                ALPHA=.023+rim*(.083+.089*n)+runs*.023+band*.045;
            }
            """ } };
        foreach(var side in new[]{-1f,1f})
        for(int i=0;i<3;i++)
        {
            if (side > 0 && i == 0) continue;
            body.AddChild(new MeshInstance3D { Name="SideGlass", Mesh=new QuadMesh { Size=new(1.775f,1.06f) },
                Position=new(side*1.205f,1.29f,1.39f-i*1.78f), RotationDegrees=new(0,90,0),
                MaterialOverride=glass, CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });

        }
        BuildCoachDoor(body,metal,glass);
        var row = new Node3D { Name="SeatAhead", Position=new(.718f,.97f,-.79f) };
        body.AddChild(row);
        var upholstery = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            varying vec3 p;
            void vertex(){p=VERTEX;}
            void fragment(){
                vec2 uv=p.xy;
                float cord=.5+.5*cos((uv.x+uv.y*.12)*1040.);
                float stripe=step(.87,fract(uv.x*16.+sin(uv.y*47.)*.115));
                float slash=smoothstep(.35,.47,abs(fract(uv.y*19.+uv.x*12.)-.5));
                float worn=.85+.08*sin(uv.y*99.)*sin(uv.x*117.)+.07*cord;
                ALBEDO=mix(vec3(.027,.073,.080),vec3(.18,.19,.133),stripe*slash)*worn;
                ROUGHNESS=.93;
            }
            """ } };
        RuralPropGeometry.Block(row,"SeatBack",new(.745f,.94f,.131f),new(0,0,0),upholstery,.061f);
        RuralPropGeometry.Block(row,"Headrest",new(.707f,.184f,.148f),new(0,.387f,-.003f),edge,.056f);
        RuralPropGeometry.Block(row,"Pocket",new(.597f,.297f,.039f),new(0,-.183f,.078f),edge,.014f);
        RuralPropGeometry.Block(row,"Binding",new(.61f,.018f,.045f),new(0,-.036f,.081f),metal,.006f);
        foreach(var side in new[]{-1,1})
        {
            RuralPropGeometry.Tube(row,"Piping",new(.306f*side,-.351f,.065f),new(.306f*side,.296f,.065f),.005f,edge);
            RuralPropGeometry.Tube(row,"GripPost",new(.137f*side,.46f,0),new(.137f*side,.52f,0),.014f,metal);
        }
        RuralPropGeometry.Tube(row,"Grip",new(-.138f,.52f,0),new(.138f,.52f,0),.017f,metal);
        for(int i=0;i<50;i++)
            RuralPropGeometry.Tube(row,"Lockstitch",new(-.29f+i*.0117f,-.059f,.098f),new(-.284f+i*.0117f,-.059f,.098f),.00065f,thread,5);
        _coachReadingLight=new OmniLight3D { Name="ReadingPool",Position=new(.55f,1.43f,.15f),
            LightColor=new("ffdfa9"),LightEnergy=.44f,OmniRange=1.36f,LightSpecular=.04f,ShadowEnabled=false };
        body.AddChild(_coachReadingLight);
        RuralPropGeometry.Block(body,"DriverPartition",new(2.48f,1.45f,.08f),new(0,1.5f,-3.71f),edge);
        if (ResourceLoader.Load<PackedScene>(BagScenePath) is { } bagScene)
        {
            var bag=bagScene.Instantiate<Node3D>();
            bag.Position=new(-.8f,.489f,-.32f);
            bag.RotationDegrees=new(0,35,0);
            body.AddChild(bag);
        }
    }

    private const float DoorFront=.57f, DoorBack=1.91f;
    private const float WalkOffEnd=15.4f;
    private Node3D? _doorForward, _doorRear;
    private OmniLight3D? _coachDoorLight;

    private void BuildCoachDoor(Node3D body, Material metal, Material glass)
    {
        var rubber = PainterlyMaterialLibrary.ForColor("21262a","metal",sheltered:true);
        var paint = PainterlyMaterialLibrary.ForColor("c9c4a4","metal");
        var edge = PainterlyMaterialLibrary.ForColor("d4a348","metal",sheltered:true);
        const float mid=(DoorFront+DoorBack)/2;
        const float half=(DoorBack-DoorFront)/2;
        for (int i=0;i<3;i++)
        {
            float x=.427f+i*.285f, y=-.186f*i;
            RuralPropGeometry.Block(body,"StepNose",new(.044f,.025f,1.28f),new(x,y,mid),edge);
            RuralPropGeometry.Block(body,"Riser",new(.032f,.18f,1.31f),new(x,y-.098f,mid),metal);
            if (i==0) continue;
            RuralPropGeometry.Block(body,"RubberTread",new(.28f,.035f,1.31f),new(x-.14f,y-.018f,mid),rubber);
            for (int n=1;n<6;n++)
                RuralPropGeometry.Block(body,"Groove",new(.013f,.008f,1.31f),new(x-n*.046f,y,mid),rubber,.003f);
        }
        RuralPropGeometry.Block(body,"BoardingStep",new(.31f,.065f,1.31f),new(1.145f,-.569f,mid),rubber);
        RuralPropGeometry.Block(body,"BoardingLip",new(.035f,.036f,1.31f),new(1.289f,-.54f,mid),edge);
        RuralPropGeometry.Block(body,"DoorDrive",new(.18f,.172f,1.47f),new(1.22f,2.096f,mid),rubber);
        foreach (int sign in new[]{-1,1})
        {
            float z=mid+sign*half;
            RuralPropGeometry.Block(body,"StepWall",new(.92f,.6f,.048f),new(.85f,-.29f,z),metal);
            RuralPropGeometry.Block(body,"Track",new(.133f,2.01f,.098f),new(1.231f,1.003f,z),rubber);
            RuralPropGeometry.Tube(body,"GrabRail",new(.94f,.12f,z),new(.94f,1.95f,z),.021f,edge,12);
            RuralPropGeometry.Tube(body,"RailReturn",new(.94f,1.95f,z),new(1.23f,1.95f,z),.021f,edge,12);
            var door = new Node3D { Name=sign<0 ? "ForwardLeaf" : "RearLeaf" };
            if(sign<0) _doorForward=door; else _doorRear=door;
            body.AddChild(door);
            RuralPropGeometry.Block(door,"Panel",new(.057f,1.13f,half-.01f),new(0,.02f,0),paint);
            RuralPropGeometry.Block(door,"Scuff",new(.06f,.29f,half-.01f),new(0,-.392f,0),rubber);
            RuralPropGeometry.Block(door,"Header",new(.05f,.14f,half),new(0,1.944f,0),paint);
            foreach(var side in new[]{-1,1})
                RuralPropGeometry.Block(door,"DoorGasket",new(.065f,1.35f,.058f),new(0,1.229f,side*(half-.058f)/2),rubber);
            door.AddChild(new MeshInstance3D { Name="DoorGlass",Mesh=new QuadMesh { Size=new(half-.09f,1.33f) },
                Position=new(0,1.228f,0),RotationDegrees=new(0,90,0),MaterialOverride=glass,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
        }
        RuralPropGeometry.Block(body,"TailPost",new(.125f,2.23f,.38f),new(1.23f,1.09f,2.11f),paint);
        _coachDoorLight=new OmniLight3D { Name="BoardingLight",Position=new(1.07f,1.64f,mid),
            LightColor=new("e2f2ff"), LightEnergy=0, OmniRange=2.9f, LightSpecular=.1f };
        body.AddChild(_coachDoorLight);
        SetCoachDoor(0);
    }

    private void SetCoachDoor(float open)
    {
        if (_doorForward==null || _doorRear==null) return;
        float x=1.354f+.087f*Mathf.SmoothStep(0,.2f,open);
        float slide=.335f+.66f*Mathf.SmoothStep(.16f,1,open);
        _doorForward.Position=new(x,0,1.24f-slide);
        _doorRear.Position=new(x,0,1.24f+slide);
        _coachDoorLight!.LightEnergy=.68f*Mathf.SmoothStep(0,.32f,open);
    }

    private void WalkOffCoach(Node3D body, Camera3D destination, float t, float before)
    {
        float Ease(float start,float end) => Mathf.SmoothStep(start,end,t);
        void Foot(float time,string surface,int take,float gain)
        {
            if (before>=time || t<time) return;
            var position=_coachView!.GlobalPosition-Vector3.Up*1.55f;
            PlayNightmareSample($"res://assets/audio/act1/footsteps/step_{surface}_0{take}.wav", position,gain,10,1.4f);
        }
        SetCoachDoor(Ease(8.53f,9.68f)*(1-Ease(13.02f,14.45f)));
        if (before<9.07f && t>=9.07f)
        {
            // The listener crosses the door. Keep the wind off the eye path
            // so it does not drown out boots and the answering steps.
            var gust=UiFoley.PlayWorld(this,body.ToGlobal(new(1.68f,1.16f,-.74f)),"forest/wind_gust",-15,16,2.35f);
            if (gust is not null) gust.MaxDb=-12;
        }
        if (before<12.98f && t>=12.98f) PlayCoachAirBrake(body);
        // Match the quieter second and third rubber-floor recordings.
        Foot(9.73f,"interior_floor",0,-4);
        Foot(10.26f,"interior_floor",1,-1);
        Foot(10.79f,"interior_floor",2,2);
        Foot(11.17f,"interior_floor",0,-3);
        Foot(11.57f,"snow_packed",1,-7);
        Foot(12.11f,"snow_packed",0,-9);
        Foot(12.67f,"snow_soft",1,-8);
        Foot(13.42f,"snow_soft",2,-10);
        var view=_coachView!;
        float stand=Ease(8.54f,9.5f), aisle=Ease(9.0f,10.38f), descend=Ease(10.14f,11.78f);
        var eye = new Vector3(.36f-.215f*stand+.21f*aisle,1.29f+.37f*stand,.044f+1.19f*aisle);
        eye.X+=1.31f*descend;
        eye.Y-=.195f*Ease(10.34f,10.79f)+.202f*Ease(10.79f,11.17f)+.29f*Ease(11.17f,11.57f);
        // Keep the last footstep aligned to the live player, including their FOV.
        var landing=body.ToLocal(destination.GlobalPosition);
        float stepOut=Ease(11.25f,13.98f);
        eye=eye.Lerp(landing,stepOut);
        // Read the treads before looking back towards the side of the coach.
        float pitch=-11f+2*stand-51*Ease(9.33f,10.52f)+29*Ease(10.71f,12.04f);
        // Settle on the prints before the door draws the eye back. Turn once,
        // on level ground, without banking the horizon into the player's view.
        float yaw=-83f-39*Ease(8.54f,9.48f)+39*Ease(9.48f,10.64f);
        var finish=(body.GlobalBasis.Inverse()*destination.GlobalBasis).Orthonormalized().GetEuler();
        var turn=Ease(11.74f,15.12f);
        var lift=Ease(13.1f,WalkOffEnd);
        var gaze=new Vector3(Mathf.Lerp(Mathf.DegToRad(pitch),finish.X,lift),
            Mathf.Lerp(Mathf.DegToRad(yaw),finish.Y,turn),finish.Z*lift);
        view.Transform=new Transform3D(Basis.FromEuler(gaze),eye);
        view.Fov=Mathf.Lerp(60,destination.Fov,Ease(9.4f,14.4f));
    }
}
