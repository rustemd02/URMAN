using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private Node3D? _kazan;
    private ShaderMaterial? _bridgeSurface;
    private SpotLight3D? _coachWindowSpill;
    private const float CitySeconds = 16f;
    private const float BridgeSpeed = 6.7f, PassingSpeed = 12f;
    private readonly List<Node3D> _passingWheels = new();
    private AudioStreamPlayer3D? _tyreSpray;
    private readonly List<(Node3D Car, Vector3 Start, float Speed)> _kazanTraffic = new();

    // A compact forced-perspective view across the Kazanka. All distances on the
    // bridge are in metres, but the other bank has its own baked aerial perspective.
    private void BuildKazan()
    {
        var city = _kazan = new Node3D { Name = "KazankaEvening", Position = new(0,420,0) };
        AddChild(city);
        var batches = new Dictionary<Material, List<Transform3D>>();
        void Box(Material finish, Vector3 at, Vector3 size, float roll=0)
        {
            if (!batches.TryGetValue(finish, out var boxes)) batches[finish] = boxes = new();
            boxes.Add(new Transform3D(new Basis(Vector3.Back,roll)*Basis.FromScale(size),at));
        }
        // The beam and the piers span many metres. Project the same finish
        // across their joints without changing the village material cache.
        static StandardMaterial3D Surface(string kind, string tint, float repeat)
        {
            var paint = (StandardMaterial3D)RuralPropMaterials.Surface(kind, tint).Duplicate();
            paint.DisableFog = true;
            paint.Uv1Triplanar = paint.Uv1WorldTriplanar = true;
            paint.Uv1Scale = Vector3.One * repeat;
            paint.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
            return paint;
        }

        // A distant curved bank behind the moving traffic. Its angular span
        // keeps both edges beyond the glass as the passenger turns away.
        using var bank = new SurfaceTool();
        bank.Begin(Mesh.PrimitiveType.Triangles);
        void Shore(int step, int bottom)
        {
            float u = step / 72f;
            float angle = (u - .61f) * 3.02f - .14f;
            bank.SetUV(new(u, bottom));
            bank.AddVertex(new(126f*Mathf.Cos(angle), 81f-bottom*127f, 126f*Mathf.Sin(angle)));
        }
        for (var i=0; i<72; i++)
        {
            Shore(i,0); Shore(i,1); Shore(i+1,0);
            Shore(i+1,0); Shore(i,1); Shore(i+1,1);
        }
        var backdrop = new StandardMaterial3D {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, DisableFog = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, AlbedoColor = new("d9e3ef"),
            AlbedoTexture = PrologueTextureSlot("kazanka_dusk",null)
        };
        city.AddChild(new MeshInstance3D { Name="FarBank", Mesh=bank.Commit(), MaterialOverride=backdrop,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });

        var concrete = Surface("concrete", "e3e1dc", .38f);
        var footing = Surface("concrete", "838783", .72f);
        var iron = Surface("zinc", "d3d8df", 1.15f);
        var frame = Surface("steel", "605e5c", 1.2f);
        var marking = Surface("concrete", "f7e9c3", 1.6f);
        var lamp = new StandardMaterial3D { AlbedoColor=new("fff0d6"), EmissionEnabled=true,
            Emission=new("ffbc6e"), EmissionEnergyMultiplier=2.2f };
        var road = _bridgeSurface = new ShaderMaterial { Shader = new Shader { Code = KazanRoad } };
        road.SetShaderParameter("to_city",city.GlobalTransform.AffineInverse());
        if (backdrop.AlbedoTexture is { } skyline) road.SetShaderParameter("skyline", skyline);
        if (iron.AlbedoTexture is { } grit) road.SetShaderParameter("grit", grit);

        Box(road,new(0,-.31f,-28),new(14,.6f,370));
        Box(road,new(11,-.49f,-28),new(7,.5f,460));
        for(int i=-32;i<22;i++)
        {
            Box(marking,new(1.95f,-.006f,i*6),new(.13f,.01f,2.9f));
            Box(footing,new(6.05f,.05f,i*6),new(.9f,.14f,5.98f));
        }

        // Two folds of a W-beam catch the streetlights and passing headlamps separately.
        for(int fold=0;fold<4;fold++)
            Box(iron,new(6.39f,.50f+fold*.074f,-28),new(.014f,.111f,370),fold%2==0 ? .77f : -.77f);
        Box(iron,new(6.45f,.764f,-28),new(.134f,.02f,370));
        Box(frame,new(14.25f,.14f,-28),new(.12f,.18f,460));
        for(int i=-74;i<=55;i++)
        {
            var z=i*2.3f;
            Box(frame,new(6.49f,.376f,z),new(.12f,.75f,.13f));
            Box(frame,new(14.25f,-.35f,z),new(.09f,.94f,.09f));
            if (i%3==0)
            {
                Box(frame,new(6.34f,.602f,z),new(.035f,.258f,.135f));
                Box(marking,new(6.316f,.605f,z),new(.014f,.135f,.082f));
            }
        }
        if (VillageSeason.Winter) BuildBridgeSnow(city);

        for(int i=-7;i<=5;i++)
        {
            var z=i*17.6f+6.6f;
            if (z < -45f) continue;
            Box(iron,new(6.66f,3.8f,z),new(.17f,7.6f,.17f));
            Box(frame,new(6.66f,.82f,z),new(.29f,1.6f,.29f));
            Box(marking,new(6.66f,1.42f,z),new(.31f,.095f,.31f));
            Box(iron,new(4.93f,7.59f,z),new(3.55f,.085f,.115f));
            Box(lamp,new(3.32f,7.44f,z),new(.94f,.19f,.45f));
            city.AddChild(new OmniLight3D { Name="SodiumPool",Position=new(3.32f,6.9f,z),
                LightColor=new Color(i%4==0 ? "c0d8ed":"ffc687"),LightEnergy=3.1f,
                OmniRange=9.35f, OmniAttenuation=1.16f,LightSpecular=.54f,ShadowEnabled=false });
        }

        Box(footing,new(0,6.65f,-69),new(46,1.2f,48));
        Box(concrete,new(0,6.14f,-45.05f),new(46,.42f,.38f));
        Box(frame,new(15.9f,2.55f,-81),new(1.1f,6.7f,38));
        for(int panel=0;panel<10;panel++)
        {
            var z=-63.95f-panel*3.79f;
            Box(footing,new(15.27f,2.6f,z),new(.2f,6.8f,3.76f));
            Box(concrete,new(15.06f,1.92f,z),new(.23f,6.03f,.38f));
        }
        Box(frame,new(15.01f,3.86f,-81),new(.16f,.18f,38));

        for (var i=0;i<7;i++)
        {
            var z=-46.4f-5.9f*i;
            Box(concrete,new(7.15f,2.67f,z),new(1.02f,6.75f,1.24f));
            Box(concrete,new(7.15f,5.58f,z),new(2.23f,.85f,2.35f));
            Box(footing,new(7.15f,.68f,z),new(1.14f,1.81f,1.37f));
            Box(footing,new(0,5.87f,z),new(44,.4f,.63f));
            // Recessed amber fixture below the cap, with a supply conduit and visor.
            Box(frame,new(6.616f,4.52f,z),new(.065f,1.33f,.068f));
            Box(frame,new(6.55f,3.75f,z),new(.19f,.31f,.99f));
            Box(frame,new(6.41f,3.90f,z),new(.17f,.035f,1.03f));
            Box(lamp,new(6.44f,3.716f,z),new(.055f,.134f,.833f));
            city.AddChild(new OmniLight3D { Name="UnderpassLight",Position=new(5.96f,3.56f,z),
                LightColor=new("ffaf61"),LightEnergy=2.3f,OmniRange=6.9f,LightSpecular=.43f });
        }

        foreach(var (paint,transforms) in batches)
        {
            Mesh shape = paint==concrete || paint==frame
                ? RuralPropGeometry.ChamferBox(Vector3.One,.045f) : RuralPropGeometry.Box(Vector3.One);
            var mesh=new MultiMesh { TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
                Mesh=shape, InstanceCount=transforms.Count };
            for(int i=0;i<transforms.Count;i++) mesh.SetInstanceTransform(i,transforms[i]);
            city.AddChild(new MultiMeshInstance3D { Name="KazankaBuildingsAndBridge", Multimesh=mesh,
                MaterialOverride=paint,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
        }
        BuildKazanTraffic(city, backdrop.AlbedoTexture);
        TickKazan(0);
    }

    // Break the reflected bank into broad pools and narrow slush tracks.
    // Reuse the actual skyline, fading it out where the flyover blocks it.
    private const string KazanRoad = """
        shader_type spatial;
        render_mode fog_disabled;
        uniform mat4 to_city;
        uniform vec2 pass_xz;
        uniform sampler2D skyline : source_color, filter_linear_mipmap, repeat_disable;
        uniform sampler2D grit : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        varying vec3 p;
        void vertex() {
            p = (to_city * MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }
        void fragment() {
            vec3 eye = (to_city * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz;
            vec2 ray = normalize(p.xz - eye.xz);
            float d = dot(eye.xz, ray);
            vec2 hit = eye.xz + ray * (sqrt(max(0.0, d*d + 126.0*126.0 - dot(eye.xz,eye.xz))) - d);
            float u = (atan(hit.y,hit.x) + 0.14) / 3.02 + 0.61;
            float grain = smoothstep(0.20,0.49,texture(grit,p.xz * vec2(0.49,0.11),1.6).g);
            float melt = smoothstep(0.24,0.45,texture(grit,p.xz * vec2(0.12,0.035),2.2).g);
            float lane = p.x < 7.0 ? 3.94 : 9.35;
            float tyre = abs(abs(p.x - lane + (melt-.5)*.11) - .74);
            float rut = 1.0 - smoothstep(.10,.24,tyre);
            float wet = clamp(.13 + melt*.55 + rut*.42,0.,1.);
            vec3 bank = texture(skyline,vec2(u + (grain-.5)*.007,.60-.048*grain),1.3).rgb;
            float sky = smoothstep(-50.,-42.,p.z);
            ALBEDO = vec3(.064,.074,.087) * (.58+.85*grain) * (1.-.56*wet);
            EMISSION = bank * wet * (.23+.2*grain) * sky;
            if (p.x > 1.3 && p.x < 6.39) {
                // The folded rail interrupts the far bank reflected in the slush.
                float height = p.y + (6.39-p.x)*(eye.y-p.y)/(p.x-eye.x) + .11*(grain-.5);
                float rail = smoothstep(.40,.52,height)*(1.-smoothstep(.72,.80,height));
                EMISSION *= 1.-.87*rail;
                vec2 rel = p.xz - pass_xz;
                if (abs(rel.y) < 8.) {
                    float shade = (1.-smoothstep(.68,1.18,abs(rel.x)))*(1.-smoothstep(1.55,2.24,abs(rel.y)));
                    ALBEDO *= 1.-.73*shade;
                    EMISSION *= 1.-.92*shade;
                    // Project to the pair of lenses facing us. Smear along the view ray only.
                    float dz = eye.z - pass_xz.y;
                    float aft = step(0.,dz);
                    vec2 lens = mix(vec2(.62,-1.73),vec2(.52,1.87),aft);
                    vec2 miss = rel + (p.xz-eye.xz)*((mix(.78,.71,aft)-p.y)/(eye.y-p.y));
                    miss -= vec2(sign(miss.x)*lens.x,lens.y);
                    float across = dot(miss,vec2(ray.y,-ray.x)) + (grain-.5)*.16;
                    float along = dot(miss,ray);
                    float streak = exp2(-34.*across*across-.64*along*along);
                    EMISSION += mix(vec3(1.,.79,.49),vec3(1.,.035,.012),aft)
                        * streak * wet * (.20+.72*grain) * smoothstep(1.8,3.8,abs(dz));
                }
            }
            ROUGHNESS = mix(.77,.19,wet);
            SPECULAR = .45;
        }
        """;

    private static void BuildBridgeSnow(Node3D city)
    {
        using var bank = new SurfaceTool();
        bank.Begin(Mesh.PrimitiveType.Triangles);
        // The plough leaves a dirty scalloped toe at the edge of the passing lane.
        static Vector3 Point(float z, int band)
        {
            float open = Mathf.SmoothStep(-51,-43,z);
            float drift = open * (.14f + .055f*Mathf.Sin(z*1.72f) + .043f*Mathf.Sin(z*.54f));
            return band switch {
                0 => new(5.48f-drift*1.6f,-.024f,z),
                1 => new(5.57f-drift*.53f,.135f+drift*.49f,z),
                2 => new(6.14f+drift*.47f,.151f+drift,z),
                _ => new(6.57f,.126f,z)
            };
        }
        for(int i=-190;i<116;i++)
        for(int k=0;k<3;k++)
        {
            float z=i*.5f;
            var a=Point(z,k); var b=Point(z,k+1);
            var c=Point(z+.5f,k); var d=Point(z+.5f,k+1);
            bank.AddVertex(a);bank.AddVertex(b);bank.AddVertex(c);
            bank.AddVertex(c);bank.AddVertex(b);bank.AddVertex(d);
        }
        bank.Index();
        bank.GenerateNormals();
        city.AddChild(new MeshInstance3D { Name="PloughedMedian", Mesh=bank.Commit(),
            MaterialOverride=PainterlyMaterialLibrary.ForColor("c4ced7", "snow_roof", sheltered:true),
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
    }

    // Trace the coach flank at its actual distance in the passing car's panes.
    // The window pillars slide across the glass at a different speed to the far bank.
    private const string PassingGlass = """
        shader_type spatial;
        render_mode unshaded, fog_disabled, cull_disabled;
        uniform mat4 to_city;
        uniform sampler2D skyline : source_color, filter_linear_mipmap, repeat_disable, hint_default_black;
        void fragment() {
            vec3 p = (to_city * INV_VIEW_MATRIX * vec4(VERTEX,1.)).xyz;
            vec3 r = mat3(to_city) * mat3(INV_VIEW_MATRIX) * reflect(-VIEW,NORMAL);
            vec2 sky_uv = vec2(.5+.32*r.z,clamp(.53-.55*r.y,.08,.605));
            vec3 shine = textureLod(skyline,sky_uv,2.3).rgb * vec3(.44,.55,.72);
            if (r.x < -.08) {
                float coach_z = (to_city * vec4(CAMERA_POSITION_WORLD,1.)).z - .044;
                vec2 panel = p.yz + r.yz*((1.235-p.x)/r.x) - vec2(.73,coach_z);
                float body = (1.-smoothstep(3.21,3.35,abs(panel.y+.5)))
                    * (1.-smoothstep(2.15,2.27,panel.x));
                float post = abs(mod(panel.y-.50+.89,1.78)-.89);
                float pane = smoothstep(.065,.16,post)*smoothstep(.75,.82,panel.x)
                    * (1.-smoothstep(1.77,1.84,panel.x));
                vec3 coach = mix(vec3(.015,.033,.036),vec3(.049,.052,.054),smoothstep(.26,.32,panel.x));
                vec3 cabin = vec3(.009,.015,.025) + vec3(.137,.069,.026)*smoothstep(.88,1.76,panel.x);
                float trim = 1.-smoothstep(.008,.045,abs(post-.15));
                float pool = 1.-smoothstep(.005,.047,abs(panel.x-1.25));
                cabin += vec3(.15,.081,.028) * (.44*trim + pool*(1.-smoothstep(.26,.72,abs(panel.y+.39))));
                shine = mix(shine,mix(coach,cabin,pane),body);
            }
            // The broad window is already reflected here. Do not reflect its fill a second time.
            shine /= 1.+5.*max(shine.r,max(shine.g,shine.b));
            ALBEDO = vec3(.008,.015,.022) + shine * (.57+.40*pow(1.-clamp(abs(dot(NORMAL,VIEW)),0.,1.),3.));
        }
        """;

    private static void BuildPrologueNiva(Node3D car, ShaderMaterial? passingGlass = null)
    {
        VehicleVisualFactory.BuildParkedNiva(car, district:false);
        foreach (var part in Descendants<MeshInstance3D>(car))
        for (int i=0; i<part.Mesh.GetSurfaceCount(); i++)
        {
            if (part.GetSurfaceOverrideMaterial(i) is not StandardMaterial3D finish) continue;
            switch (part.Mesh.SurfaceGetMaterial(i)?.ResourceName)
            {
                case "NivaEnamel": finish.AlbedoColor=new("ad3026"); break;
                case "83988c__glass":
                    if (passingGlass is null) finish.AlbedoColor=new(.049f,.078f,.105f,.97f);
                    else part.SetSurfaceOverrideMaterial(i,passingGlass);
                    break;
                case "NivaHeadlamps":
                case "NivaTailLamps": finish.EmissionEnabled=true; finish.EmissionEnergyMultiplier=3f; break;
            }
        }
    }

    private void BuildKazanTraffic(Node3D city, Texture2D? skyline)
    {
        // A familiar red silhouette overtakes on the bridge. Use the parked
        // shell and its own material overrides, never a second live vehicle.
        var passing = new Node3D { Name = "PassingNiva" };
        var glass = new ShaderMaterial { Shader = new Shader { Code = PassingGlass } };
        glass.SetShaderParameter("to_city",city.GlobalTransform.AffineInverse());
        if (skyline != null) glass.SetShaderParameter("skyline",skyline);
        BuildPrologueNiva(passing, glass);
        city.AddChild(passing);
        // A broad patch of reading light sweeps across the lacquer as the car passes the window.
        _coachWindowSpill = new SpotLight3D {
            Name="PassengerWindowSpill", Position=new(1.31f,1.48f,-.39f), RotationDegrees=new(-22,-90,0),
            LightColor=new("ffdfa9"), LightEnergy=.68f, LightSpecular=0f,
            SpotRange=3.85f, SpotAngle=43, SpotAngleAttenuation=1.6f, ShadowEnabled=false };
        _coach!.AddChild(_coachWindowSpill);
        foreach (var child in passing.GetChildren())
            if (child is Node3D wheel && wheel.HasMeta("roadTyreRadius")) _passingWheels.Add(wheel);
        passing.AddChild(new SpotLight3D { Position=new(0,.76f,-1.95f), RotationDegrees=new(-5,0,0),
            SpotRange=13,SpotAngle=34,LightEnergy=2.6f,LightColor=new("fff0ce"),ShadowEnabled=false });
        passing.AddChild(new OmniLight3D { Position=new(-.68f,.77f,2.08f),LightColor=new("ff2814"),
            OmniRange=2.46f, LightEnergy=.88f,LightSpecular=.23f });
        if (!GraphicsQuality.Low && !_accessibility.ReducedMotion)
        {
            // In the car's frame the spray falls behind the axle and catches the tail lamps.
            var spray = new QuadMesh { Size=new(.34f,.19f), Material=new StandardMaterial3D {
                AlbedoTexture=SoftDot(),AlbedoColor=new Color(.70f,.79f,.89f,.30f),
                Transparency=BaseMaterial3D.TransparencyEnum.Alpha,VertexColorUseAsAlbedo=true,
                BillboardMode=BaseMaterial3D.BillboardModeEnum.Particles,Roughness=.86f } };
            foreach (var side in new[] {-1f,1f})
                passing.AddChild(new CpuParticles3D {
                    Name="WheelSpray",Position=new(side*.80f,.074f,1.32f),
                    LocalCoords=true,Emitting=true,Amount=56,Lifetime=.56f,LifetimeRandomness=.19f,
                    Direction=new Vector3(side*.16f,.35f,1).Normalized(),Spread=9,Gravity=new(0,-8.7f,0),
                    InitialVelocityMin=5.8f,InitialVelocityMax=8.6f,ScaleAmountMin=.17f,ScaleAmountMax=1.58f,
                    ColorRamp=WinterParticleSurfaces.Fade(), Mesh=spray,ProcessMode=Node.ProcessModeEnum.Pausable,
                    CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
        }
        _kazanTraffic.Add((passing,new Vector3(3.94f,0,38+(PassingSpeed-BridgeSpeed)*3.26f),-PassingSpeed));
        _tyreSpray = new AudioStreamPlayer3D
        {
            Name = "SlushUnderTyres", Position = new(-.73f,.17f,-.88f), Bus=AudioSettingsService.SfxBus,
            MaxDistance=14, UnitSize=4, MaxDb=-6, VolumeDb=-6, Stream=BridgeTyres()
        };
        passing.AddChild(_tyreSpray);

        // The far carriageway is below the barrier. The headlamps skim the
        // bridge deck. Parked snow caps do not travel with moving traffic.
        foreach (var (pass,paint) in new[]{ (1.72f,"626a79"),(6.45f,"858c91"),(12.82f,"544649") })
        {
            const float speed=15.8f;
            var car=VehicleVisualFactory.BuildResidentCar(false,paint);
            car.RotationDegrees=new(0,180,0);
            if (car.FindChild("VAZSettledSnow",true,false) is Node3D snow) snow.Hide();
            city.AddChild(car);
            car.AddChild(new SpotLight3D { Position=new(0,.71f,-2.24f),RotationDegrees=new(-5,0,0),
                SpotRange=14,SpotAngle=27,LightEnergy=2.2f,LightColor=new Color("ffebc9"),ShadowEnabled=false });
            _kazanTraffic.Add((car,new Vector3(9.35f,-.23f,38-(speed+BridgeSpeed)*pass),speed));
        }
    }

    private static AudioStreamWav BridgeTyres()
    {
        // Filter the road wash twice, as heard through a closed coach window.
        // The moving front axle supplies the pan and the distance envelope.
        const int rate=22050;
        var data=new byte[rate*10];
        var random=new System.Random(7624);
        float wet=0,low=0,rumble=0;
        for (int i=0;i<data.Length/2;i++)
        {
            float t=i/(float)rate;
            wet+=.33f*(random.NextSingle()*2-1-wet);
            low+=.13f*(wet-low);
            rumble+=.036f*(low-rumble);
            float level=Mathf.SmoothStep(0,.65f,t)*(1-Mathf.SmoothStep(4.1f,5,t));
            float tread=1+.075f*Mathf.Sin(Mathf.Tau*t*PassingSpeed/(Mathf.Tau*.345f));
            short sample=(short)(short.MaxValue*level*tread*(.19f*low+.59f*rumble));
            data[2*i]=(byte)sample;
            data[2*i+1]=(byte)(sample>>8);
        }
        return new AudioStreamWav { MixRate=rate, Format=AudioStreamWav.FormatEnum.Format16Bits,Data=data };
    }

    private void TickKazan(float seconds)
    {
        foreach (var wheel in _passingWheels)
            wheel.Rotation = new(-PassingSpeed*seconds/(float)wheel.GetMeta("roadTyreRadius"),0,0);
        foreach(var (car,start,speed) in _kazanTraffic)
        {
            car.Position=start+Vector3.Back*(seconds*speed);
            if (speed < 0) _bridgeSurface?.SetShaderParameter("pass_xz",new Vector2(car.Position.X,car.Position.Z));
        }
    }

    private void DropKazan()
    {
        if (_kazan != null && IsInsideTree()) ForestAir()?.SetForestHush(false);
        _tyreSpray=null;
        _bridgeSurface=null;
        if (GodotObject.IsInstanceValid(_coachWindowSpill)) _coachWindowSpill!.QueueFree();
        _coachWindowSpill=null;
        _passingWheels.Clear();
        _kazanTraffic.Clear();
        if (GodotObject.IsInstanceValid(_kazan)) _kazan!.QueueFree();
        _kazan = null;
    }
}
