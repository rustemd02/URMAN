using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private OmniLight3D? _coachReadingLight;

    private void BuildPassengerRow(Node3D body)
    {
        var metal = PainterlyMaterialLibrary.ForColor("766b5c", "metal", sheltered:true);
        var edge = PainterlyMaterialLibrary.ForColor("584a3c", "leather", sheltered:true);
        var thread = new StandardMaterial3D { AlbedoColor = new("c7a779"), Roughness = .89f };
        var cloth = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_disabled;
            void fragment(){
                vec2 phase=UV*vec2(1650.,1450.);
                vec2 thread_wave=sin(phase)*(1.-smoothstep(vec2(1.5),vec2(3.2),fwidth(phase)));
                float weave=.85+.09*thread_wave.x+.06*thread_wave.y;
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
            render_mode unshaded, cull_disabled, depth_draw_never;
            uniform sampler2D frost : source_color, filter_linear_mipmap, repeat_disable;
            void fragment(){
                vec2 uv=UV;
                // The wide pane has the same cold edge as the window at the stop.
                // Keep the crossing traffic legible through the thawed centre.
                float ice=texture(frost,uv.yx).g;
                vec2 edge=abs(uv*2.-1.);
                float rim=smoothstep(.63,1.,max(edge.x,edge.y));
                float band=1.-smoothstep(.0,.028,abs(uv.y-.18-.13*uv.x));
                ALBEDO=mix(vec3(.074,.115,.159),vec3(.46,.61,.71),ice)+band*vec3(.16,.11,.056);
                ALPHA=.018+rim*.037+ice*mix(.10,.30,rim)+band*.035;
            }
            """ } };
        glass.SetShaderParameter("frost",ResourceLoader.Load<Texture2D>(
            "res://assets/textures/painterly/frost_window_v1_albedo.png"));
        foreach(var side in new[]{-1f,1f})
        for(int i=0;i<3;i++)
        {
            if (side > 0 && i == 0) continue;
            body.AddChild(new MeshInstance3D { Name="SideGlass", Mesh=new QuadMesh { Size=new(1.775f,1.06f) },
                Position=new(side*1.205f,1.29f,1.39f-i*1.78f), RotationDegrees=new(0,i == 1 ? -90 : 90,0),
                MaterialOverride=glass, CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });

        }
        BuildCoachDoor(body,metal,glass);
        var row = new Node3D { Name="SeatAhead", Position=new(.718f,.97f,-.79f) };
        body.AddChild(row);
        // The weave stays in the cushion's metric UVs as the coach moves between worlds.
        var upholstery = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            uniform sampler2D bolt : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
            uniform bool vinyl = false;
            void fragment(){
                float grain = texture(bolt, UV * 1.21 + .5).g - .46;
                if (vinyl) {
                    float wear = smoothstep(.032, .10, abs(UV.y)) + grain * .46;
                    ALBEDO = mix(vec3(.106,.049,.028), vec3(.184,.088,.047), wear);
                    ROUGHNESS = .59 - .14 * wear;
                    SPECULAR = .29;
                } else {
                    vec2 cell = UV * vec2(10.0, 10.8);
                    cell.x += floor(cell.y) * .5;
                    vec2 q = fract(cell) - .5;
                    q.x += .4 * q.y;
                    float band = abs(q.y + .54 * q.x);
                    float dash = 1. - smoothstep(.105, .13, abs(q.x));
                    float echo = 1. - smoothstep(.14, .17, abs(q.x + .21));
                    float weight = 1. - smoothstep(.04, .13, fwidth(UV.y) * 10.8);
                    vec3 dye = mix(vec3(.029,.092,.111), vec3(.059,.171,.172), smoothstep(-.25,.25,grain));
                    dye = mix(dye,vec3(.435,.292,.129),dash * (1.-smoothstep(.064,.090,band)) * weight);
                    dye = mix(dye,vec3(.096,.231,.215),echo * (1.-smoothstep(.04,.065,abs(q.y+.54*q.x-.17))) * weight);
                    float joint = smoothstep(.076,.1,abs(UV.x));
                    float shade = smoothstep(.0,.046,min(.329-UV.y,UV.y+.012));
                    ALBEDO = dye * (1. + grain * .86) * (1. - joint * .48) * (.55 + .45 * shade);
                    ROUGHNESS = .88 - grain * .10;
                    SPECULAR = .17;
                    RIM = .15;
                    RIM_TINT = .72;
                }
            }
            """ } };
        upholstery.SetShaderParameter("bolt", ResourceLoader.Load<Texture2D>(
            "res://assets/textures/painterly/old_fabric_v3_albedo.png"));
        var leather = (ShaderMaterial)upholstery.Duplicate();
        leather.SetShaderParameter("vinyl", true);
        var bolster = VillageFabric.ForPlayer("284247", "canvas");
        RuralPropGeometry.Block(row,"SeatBack",new(.745f,.94f,.126f),new(0,0,-.01f),bolster,.06f);
        var pad = RuralPropGeometry.BowedPanel(.198f,.705f,.035f,.023f,-.013f);
        for (int i = -1; i <= 1; i++)
            RuralPropGeometry.Part(row,"FlutedPad",pad,new(.2f*i,-.034f,.060f),upholstery);
        RuralPropGeometry.Block(row,"Headrest",new(.72f,.194f,.166f),new(0,.389f,.013f),leather,.049f);
        RuralPropGeometry.Tube(row,"LowerWelt",new(-.311f,.319f,.091f),new(.311f,.319f,.091f),.004f,leather,10);
        RuralPropGeometry.Block(row,"Pocket",new(.597f,.297f,.048f),new(0,-.183f,.077f),leather,.02f);
        RuralPropGeometry.Block(row,"Binding",new(.6f,.021f,.046f),new(0,-.036f,.083f),leather,.009f);
        foreach(var side in new[]{-1,1})
        {
            RuralPropGeometry.Block(row,"SideRoll",new(.084f,.754f,.131f),new(.332f*side,-.052f,.015f),bolster,.04f);
            RuralPropGeometry.Tube(row,"Piping",new(.299f*side,-.351f,.066f),new(.299f*side,.305f,.066f),.004f,leather);
            RuralPropGeometry.Tube(row,"GripPost",new(.137f*side,.46f,0),new(.137f*side,.52f,0),.014f,metal);
        }
        RuralPropGeometry.Tube(row,"Grip",new(-.138f,.52f,0),new(.138f,.52f,0),.017f,metal);
        var stitches = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new CylinderMesh { TopRadius = .00095f, BottomRadius = .00095f,
                Height = .006f, RadialSegments = 5, Rings = 1 },
            InstanceCount = 100
        };
        for (var i = 0; i < stitches.InstanceCount; i++)
            stitches.SetInstanceTransform(i, new Transform3D(new Basis(Vector3.Back, Mathf.Pi * .5f),
                new(-.287f + (i % 50) * .0117f, i < 50 ? -.059f : .335f, i < 50 ? .101f : .096f)));
        row.AddChild(new MultiMeshInstance3D { Name = "Lockstitch", Multimesh = stitches,
            MaterialOverride = thread, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _coachReadingLight=new OmniLight3D { Name="ReadingPool",Position=new(.55f,1.43f,.15f),
            LightColor=new("ffdfa9"),LightEnergy=.44f,OmniRange=1.36f,LightSpecular=.04f,ShadowEnabled=false };
        body.AddChild(_coachReadingLight);
        BuildCoachCab(body, glass, metal, edge);
        if (ResourceLoader.Load<PackedScene>(BagScenePath) is { } bagScene)
        {
            var bag=bagScene.Instantiate<Node3D>();
            bag.Position=new(-.8f,.489f,-.32f);
            bag.RotationDegrees=new(0,35,0);
            body.AddChild(bag);
        }
    }

    private static void BuildCoachCab(Node3D body, Material glass, Material metal, Material leather)
    {
        var rubber = PainterlyMaterialLibrary.ForColor("212729", "rubber", sheltered:true);
        var enamel = PainterlyMaterialLibrary.ForColor("c9c4a4", "metal");
        var headlamp = new StandardMaterial3D { AlbedoColor=new("f5e5c4"), EmissionEnabled=true,
            Emission=new("ffd5a1"), EmissionEnergyMultiplier=3.1f };
        RuralPropGeometry.Block(body,"FrontApron",new(2.54f,.96f,.16f),new(0,.326f,-3.78f),enamel,.055f);
        RuralPropGeometry.Block(body,"Dash",new(2.45f,.14f,.22f),new(0,.79f,-3.635f),rubber,.036f);
        RuralPropGeometry.Block(body,"WindscreenHeader",new(2.52f,.18f,.15f),new(0,2.095f,-3.78f),enamel);
        RuralPropGeometry.Block(body,"WindscreenSeal",new(.044f,1.22f,.054f),new(0,1.41f,-3.79f),rubber);
        var pane = new QuadMesh { Size=new(1.19f,1.22f) };
        foreach (float side in new[] { -1f, 1f })
        {
            RuralPropGeometry.Block(body,"CabPillar",new(.105f,1.24f,.15f),new(1.216f*side,1.41f,-3.78f),enamel,.026f);
            RuralPropGeometry.Part(body,"Windscreen",pane,new(.603f*side,1.41f,-3.79f),glass,
                new Vector3(0,side>0 ? 180 : 0,0)).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            RuralPropGeometry.Tube(body,"Wiper",new(.98f*side,.802f,-3.822f),new(.19f*side,.89f,-3.822f),.012f,rubber,8);
            var centre = new Vector3(.94f*side,.20f,-3.853f);
            RuralPropGeometry.Tube(body,"LampBezel",centre,centre+Vector3.Forward*.065f,.163f,rubber);
            RuralPropGeometry.Tube(body,"LowBeamLens",centre+Vector3.Forward*.06f,centre+Vector3.Forward*.08f,.13f,headlamp);
        }

        // A fixed seated pose in the same coat, joint and head proportions as CodePerson.
        // The bus carries an anonymous driver, independent of the Niva's character rig.
        var driver = new Node3D { Name="CoachDriver", Position=new(-.72f,0,-2.88f) };
        body.AddChild(driver);
        var jacket = PainterlyMaterialLibrary.ForColor("384550", "cloth", sheltered:true);
        var skin = PainterlyMaterialLibrary.ForColor("b88464", "leather", sheltered:true);
        var wool = PainterlyMaterialLibrary.ForColor("302e2a", "cloth", sheltered:true);
        var ellipsoid = new SphereMesh { Radius=.5f, Height=1, RadialSegments=16, Rings=8 };
        void Round(string name, Vector3 at, Vector3 size, Material material) =>
            RuralPropGeometry.Part(driver,name,ellipsoid,at,material).Scale = size;
        RuralPropGeometry.Block(driver,"Pedestal",new(.34f,.48f,.32f),new(0,.24f,0),rubber);
        RuralPropGeometry.Block(driver,"Cushion",new(.52f,.12f,.47f),new(0,.535f,0),leather,.045f);
        RuralPropGeometry.Block(driver,"Backrest",new(.49f,.65f,.11f),new(0,.866f,.172f),leather,.042f,new Vector3(6,0,0));
        Round("Coat",new(0,.908f,-.027f),new(.407f,.659f,.296f),jacket);
        Round("Shoulders",new(0,1.136f,-.067f),new(.488f,.194f,.258f),jacket);
        Round("Collar",new(0,1.224f,-.086f),new(.236f,.138f,.211f),wool);
        Round("Head",new(0,1.357f,-.121f),new(.191f,.26f,.214f),skin);
        Round("Nose",new(0,1.342f,-.223f),new(.042f,.057f,.049f),skin);
        Round("Mouth",new(0,1.298f,-.215f),new(.056f,.011f,.019f),leather);
        Round("KnitCap",new(0,1.428f,-.104f),new(.227f,.179f,.242f),wool);
        RuralPropGeometry.Tube(driver,"CapCuff",new(0,1.398f,-.109f),new(0,1.442f,-.115f),.119f,wool);

        var hub = new Vector3(0,1.095f,-.5f);
        var rim = RuralPropGeometry.Part(driver,"SteeringWheel",
            new TorusMesh { InnerRadius=.20f, OuterRadius=.23f, Rings=32, RingSegments=8 },
            hub,rubber,new Vector3(40,0,0));
        RuralPropGeometry.Tube(driver,"Column",hub-rim.Basis.Y*.34f,hub,.044f,rubber);
        RuralPropGeometry.Tube(driver,"Spokes",hub-Vector3.Right*.215f,hub+Vector3.Right*.215f,.017f,metal);
        Round("Horn",hub,new(.14f,.118f,.119f),rubber);
        foreach (float side in new[] { -1f, 1f })
        {
            Round("Brow",new(.039f*side,1.373f,-.217f),new(.03f,.014f,.02f),wool);
            var shoulder = new Vector3(.185f*side,1.14f,-.076f);
            var elbow = new Vector3(.236f*side,.953f,-.278f);
            var grip = rim.Transform * new Vector3(.19f*side,0,-.10f);
            RuralPropGeometry.Tube(driver,"Sleeve",shoulder,elbow,.075f,jacket,12);
            Round("Elbow",elbow,new(.15f,.15f,.15f),jacket);
            RuralPropGeometry.Tube(driver,"Forearm",elbow,elbow.Lerp(grip,.91f),.058f,jacket,12);
            Round("Hand",grip,new(.092f,.113f,.102f),skin);
            var knee = new Vector3(.137f*side,.635f,-.425f);
            RuralPropGeometry.Tube(driver,"Thigh",new(.10f*side,.673f,0),knee,.091f,wool,12);
            RuralPropGeometry.Tube(driver,"Shin",knee,new(.137f*side,.108f,-.54f),.068f,wool,12);
            RuralPropGeometry.Block(driver,"Boot",new(.115f,.135f,.26f),new(.137f*side,.072f,-.598f),leather,.04f);
        }
        driver.AddChild(new OmniLight3D { Name="DashBounce", Position=new(.255f,1.13f,-.635f),
            LightColor=new("ffce93"), LightEnergy=.24f, OmniRange=.94f, LightSpecular=.03f, ShadowEnabled=false });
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
        // The curved outer panel already runs down to the rear wheel arch.
        RuralPropGeometry.Block(body,"TailPost",new(.125f,1.955f,.38f),new(1.23f,1.2275f,2.11f),paint);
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
