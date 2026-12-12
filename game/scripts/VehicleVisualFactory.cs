using Godot;

namespace Urman.Godot;

/// <summary>
/// Metre-scale vehicles assembled from URMAN controls and fitted meshes.
/// The Niva shell, drivetrain and wheels use marcteuber's CC BY 4.0 model.
/// </summary>
public static partial class VehicleVisualFactory
{
    public sealed record Visual(Node3D Root, IReadOnlyList<Node3D> Wheels, IReadOnlyList<Node3D> FrontWheels,
        IReadOnlyList<Node3D> HorseLegs, Node3D? HorseHead, Node3D? SteeringWheel, IReadOnlyList<SpotLight3D> Lamps,
        Node3D? SpeedNeedle=null, Node3D? EngineNeedle=null, Label3D? RadioDisplay=null, VehicleHorsePose? HorsePose=null,
        // The Niva is built with Charm:null on purpose: VehicleMirrorCharm
        // (VehicleVisualFactory.MirrorCharm.cs) drives the authored charm
        // itself, so VehicleController.SwingCharm must keep skipping it.
        Node3D? Charm=null, Node3D? ParkingBrakeLever=null,
        Node3D? ThrottlePedal=null, Node3D? BrakePedal=null);

    public static Visual Build(VehicleDefinition definition)
    {
        var root = new Node3D { Name = "VehicleVisual" };
        root.SetMeta("assetOrigin", "original procedural geometry authored for URMAN");
        root.SetMeta("artReview", "candidate; requires actual exterior/interior frames");
        return definition.Kind switch
        {
            VehicleKind.Niva => Niva(root, definition),
            VehicleKind.Motorcycle => Motorcycle(root),
            _ => Cart(root)
        };
    }

    /// <summary>Rest tilt of the Niva steering wheel onto its column (face up toward the driver).</summary>
    public const float NivaSteeringTiltDegrees = -28f;

    /// <summary>Lift of the Niva handbrake about its authored base when ParkingBrake is engaged.</summary>
    public const float NivaParkingBrakeRaisedXDegrees = -45f;

    private static void BuildNivaShell(Node3D root, bool district)
    {
        foreach (var part in new[] { "NivaBody", "NivaHood", "NivaHatch" })
            NivaModelPart(root, part, part, district);
        if (!district) NivaModelPart(root, "NivaRack", "NivaRack");
        BuildNivaInterior(root, district);
        NivaModelPart(root, "NivaRadio", "NivaRadio");
        root.SetMeta("roadVehicleGeometryRevision", 6);
        root.SetMeta("assetOrigin", "Lada Niva 1600 by marcteuber, CC BY 4.0 / URMAN adaptation");
        root.SetMeta("assetSource", NivaModelPath);
        root.SetMeta("cabinSource", "procedural NivaInterior; baked interior excluded");
    }

    private static Node3D NivaSteering(Node3D root)
    {
        var steering = new Node3D { Name = "SteeringWheel", Position = new(-.40f, 1.10f, -.16f),
            RotationDegrees = new(NivaSteeringTiltDegrees, 0, 0) };
        root.AddChild(steering);
        NivaModelPart(steering, "NivaSteering", "SteeringRim");
        return steering;
    }

    internal static void BuildParkedNiva(Node3D root, bool district = true)
    {
        BuildNivaShell(root, district);
        NivaSteering(root);
        foreach (var x in new[] { -.78f, .78f })
        foreach (var z in new[] { -1.18f, 1.10f })
            NivaWheel(root, new(x, .345f, z));
    }

    private static Visual Niva(Node3D root, VehicleDefinition definition)
    {
        BuildNivaShell(root, district: false);
        var parkingBrakeLever = NivaModelPart(root,"NivaHandbrake","ParkingBrakeLever");
        var throttlePedal = NivaModelPart(root,"NivaThrottlePedal","ThrottlePedal");
        var brakePedal = NivaModelPart(root,"NivaBrakePedal","BrakePedal");
        var speed=Gauge(root,"Speedometer",new(-.52f,1.102f,-.397f),.061f,"км/ч",NivaSpeedScale);
        var revs=Gauge(root,"Tachometer",new(-.36f,1.102f,-.397f),.061f,"×1000",NivaTachScale, definition.Mechanics?.MaxRpm ?? 0f);
        var radioDisplay=CabinLabel(root,"RadioTuningDisplay","101.4",new(.10f,1.008f,-.362f),.00025f,new(.76f,.83f,.43f));
        var steering = NivaSteering(root);
        // Shamail and tasbih hang under the rear-view mirror. VehicleMirrorCharm
        // (VehicleVisualFactory.MirrorCharm.cs) is a self-driven, measured damped
        // pendulum; it is deliberately NOT handed back as Visual.Charm, which
        // disables the legacy VehicleController.SwingCharm clamp-and-ring from
        // this side without editing the physics lane's controller file. Do not
        // re-attach it there; the pendulum owns its own state and limits.
        var charm = new VehicleMirrorCharm { Name="MirrorCharm", Position=new(.07f,1.548f,-.19f), Scale=Vector3.One*.82f };
        root.AddChild(charm);
        NivaModelPart(charm,"NivaCharm","MirrorCharmMesh");
        NivaPlate(root,"FrontPlate",new(0,.537f,-1.904f),180f);
        NivaPlate(root,"RearPlate",new(0,.707f,1.932f),0f);
        // Cabin presentation (windscreen snow, live wipers, high-beam dash tell)
        // and the cabin audio mix are self-driven presentation nodes: they read
        // the controller's public state, own no physics or save data and are
        // restored/removed exactly on exit (VehicleVisualFactory.Cabin.cs,
        // VehicleCabinAudio.cs).
        root.AddChild(new VehicleNivaCabin { Name="CabinPresentation" });
        root.AddChild(new VehicleCabinAudio { Name="CabinAudio" });
        var wheels = new List<Node3D>(); var front=new List<Node3D>(); var rear=new List<Node3D>();
        foreach(var x in new[]{-.78f,.78f}) foreach(var z in new[]{-1.18f,1.10f})
        {var wheel=NivaWheel(root,new(x,.345f,z)); wheels.Add(wheel);if(z<0)front.Add(wheel);else rear.Add(wheel);}
        SkinRefinement.Fit(root);
        root.AddChild(new BabayCrush { Name = "CrushField" });
        var script = GD.Load<GDScript>("res://scripts/niva_exterior/babay_finish.gd");
        var finish = script.New().As<Node3D>();
        root.AddChild(finish);
        finish.Call("apply_to", root);
        // Two continuous pressed-snow ruts behind the rear wheels. The decal
        // skips the packed carriageway, ice and water, interiors and bridge
        // decks (VehicleSnowTracks.cs owns the budget and exclusion contract).
        root.AddChild(new VehicleSnowTracks { Name="VehicleSnowTracks", TrackedWheels=rear.ToArray(), WheelRadius=.345f });
        // Five small immersion details (VehicleImmersionDetails.cs): session-only
        // presentation that reads the controller's public state and self-ticks.
        root.AddChild(new VehicleImmersionDetails { Name="ImmersionDetails" });
        var lamps=Headlights(root,new[]{new Vector3(-.623f,.784f,-1.79f),new Vector3(.623f,.784f,-1.79f)});
        return new(root,wheels,front,Array.Empty<Node3D>(),null,steering,lamps,speed,revs,radioDisplay,
            Charm:null,ParkingBrakeLever:parkingBrakeLever,ThrottlePedal:throttlePedal,BrakePedal:brakePedal);
    }

    /// <summary>Russian plate of a Tatarstan car: series, number and region 116.</summary>
    private static void NivaPlate(Node3D root,string name,Vector3 position,float yaw)
    {
        var plate=new Node3D{Name=name,Position=position,RotationDegrees=new(0,yaw,0)};root.AddChild(plate);
        CabinLabel(plate,"Number","Е 214 КМ",new(-.045f,-.004f,.006f),.0021f,new(.08f,.08f,.08f));
        CabinLabel(plate,"Region","116",new(.205f,.012f,.006f),.0012f,new(.08f,.08f,.08f));
        CabinLabel(plate,"Country","RUS",new(.205f,-.03f,.006f),.00055f,new(.08f,.08f,.08f));
    }

    // Same pivot contract as RoadWheel (metadata, axle on X); the mesh is the
    // authored stamped steel wheel with its hubcap and tyre.
    private static Node3D NivaWheel(Node3D root,Vector3 position)
    {
        var pivot=new Node3D{Name="Wheel"+root.GetChildCount(),Position=position};root.AddChild(pivot);
        pivot.SetMeta("roadTyreRadius",.345f);pivot.SetMeta("roadTyreWidth",.19f);
        var wheel = NivaModelPart(pivot,"NivaWheel","RoadWheelMesh");
        if (position.X < 0) wheel.RotateY(Mathf.Pi);
        return pivot;
    }

    private static Visual Motorcycle(Node3D root) => BuildMotorcycleModel(root);

    private static Visual Cart(Node3D root)
    {
        var cart=new Batch(root,"CartAndHarness");
        // VIS-049: the shaft tips are the same authored points the harness tug
        // rings are built around, recorded on the root so the runtime can prove
        // the animal is actually hitched to the cart.
        root.SetMeta("shaftTipLeft",ShaftTip(-1f));
        root.SetMeta("shaftTipRight",ShaftTip(1f));
        // Floor boards, rails, metal brackets and shafts share one stable body.
        for(var i=0;i<7;i++)cart.Box(new(.155f,.065f,2.1f),new(-.51f+i*.17f,.69f,1.18f),"6f6148","wood");
        foreach(var x in new[]{-.60f,.60f})
        {
            for(var i=0;i<3;i++)cart.Box(new(.045f,.115f,2.12f),new(x,.89f+i*.15f,1.18f),"76674c","wood");
            foreach(var z in new[]{.18f,1.18f,2.18f})cart.Box(new(.075f,.68f,.075f),new(x,.93f,z),"514a39","wood");
            cart.Beam(new(x,.59f,1.28f),ShaftTip(Mathf.Sign(x)),.060f,"786447","wood");
        }
        for(var i=0;i<3;i++)cart.Box(new(1.18f,.115f,.045f),new(0,.89f+i*.15f,2.22f),"716247","wood");
        cart.Box(new(1.15f,.10f,.30f),new(0,1.02f,.31f),"807056","wood");
        cart.Box(new(.69f,.065f,.28f),new(0,1.10f,.31f),"605445","cloth");
        foreach(var z in new[]{.36f,1.89f})cart.Beam(new(-.82f,.44f,z),new(.82f,.44f,z),.07f,"454d40","metal");
        cart.Beam(new(-.15f,1.24f,.34f),new(-.25f,1.72f,-1.05f),.009f,"3d3529","leather");
        cart.Beam(new(.15f,1.24f,.34f),new(.25f,1.72f,-1.05f),.009f,"3d3529","leather");
        cart.Finish();
        // Occupied-cart driver: a seated winter figure on the bench cushion,
        // inside the retained hull envelope. Presentation only: no collision,
        // no save state; the player capsule stays hidden while driving.
        // The empty bench (unoccupied cart) keeps its exact prior geometry.
        var driverRoot = new Node3D { Name = "CartDriver" };
        root.AddChild(driverRoot);
        var driver = new Batch(driverRoot, "CartDriverBody");
        driver.Sphere(new(.16f, .21f, .13f), new(0, 1.32f, .38f), "4a4238", "cloth");
        driver.Sphere(new(.13f, .10f, .11f), new(0, 1.16f, .40f), "3a332a", "cloth");
        driver.Sphere(new(.085f, .105f, .095f), new(0, 1.585f, .36f), "c9a186", "cloth");
        driver.Sphere(new(.088f, .06f, .098f), new(0, 1.66f, .365f), "2e2a26", "cloth");
        driver.Sphere(new(.089f, .035f, .099f), new(0, 1.615f, .355f), "2e2a26", "cloth");
        foreach (var x in new[] { -.13f, .13f })
        {
            driver.Beam(new(x, 1.28f, .40f), new(x * 1.5f, 1.02f, .72f), .055f, "3f382e", "cloth");
            driver.Beam(new(x * 1.15f, 1.02f, .60f), new(x * 1.15f, .78f, .62f), .06f, "33302a", "cloth");
        }
        driver.Finish();
        driverRoot.Visible = false;
        driverRoot.SetMeta("presentationOwnership", "presentation-only; no collision, no save state");
        var horse=BuildHorse(root);
        var wheels=new List<Node3D>();
        foreach(var x in new[]{-.75f,.75f})foreach(var z in new[]{.36f,1.89f})
            wheels.Add(Wheel(root,new(x,.43f,z),.43f,.075f,true,true));
        return new(root,wheels,Array.Empty<Node3D>(),horse.Legs,horse.Head,null,Array.Empty<SpotLight3D>(),HorsePose:horse.Pose);
    }

    private static void AddArch(List<Vector2> side,float center,float radius,float bottom)
    {
        for(var i=0;i<=8;i++){var a=Mathf.Pi-i*Mathf.Pi/8;side.Add(new(center+Mathf.Cos(a)*radius,bottom+Mathf.Sin(a)*radius));}
    }

    private static Label3D CabinLabel(Node3D parent,string name,string text,Vector3 position,float pixelSize,Color color)
    {
        var label=new Label3D{Name=name,Text=text,Position=position,FontSize=32,PixelSize=pixelSize,
            Modulate=color,OutlineSize=0,Shaded=false,DoubleSided=false,NoDepthTest=false};
        parent.AddChild(label);return label;
    }

    private const int NivaSpeedScale = 160, NivaTachScale = 8;

    internal static void SetNivaInstruments(Visual visual, float speedMetresPerSecond, float rpm)
    {
        static float Angle(float value) => 130f - Mathf.Clamp(value, 0f, 1f) * 260f;
        if (visual.SpeedNeedle is { } speed)
            speed.RotationDegrees = new(0, 0, Angle(Mathf.Abs(speedMetresPerSecond) * 3.6f / NivaSpeedScale));
        if (visual.EngineNeedle is { } tach)
            tach.RotationDegrees = new(0, 0, Angle(rpm / (NivaTachScale * 1000f)));
    }

    private static Node3D Gauge(Node3D parent, string name, Vector3 position, float radius, string unit,
        int maximum, float redlineRpm = 0f)
    {
        var dial = new Node3D { Name = name, Position = position };
        parent.AddChild(dial);
        dial.SetMeta("instrumentUnit", unit);
        dial.SetMeta("instrumentMaximum", maximum);
        var face = new Batch(dial, "GaugeFace");
        face.Cylinder(radius + .003f, .014f, Vector3.Zero, "676d62", "metal", new(90, 0, 0));
        face.Cylinder(radius, .004f, new(0, 0, .009f), "101513", "dial", new(90, 0, 0));

        // Front-facing print sits inside the rolled lip. Keep the ink separate
        // from the black dial so the night light can pick out just the markings.
        var ink = new Batch(dial, "ScaleInk");
        Vector3 Radial(float fraction)
        {
            var angle = Mathf.DegToRad(-130f + fraction * 260f);
            return new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0);
        }
        if (redlineRpm > 0f && redlineRpm < maximum * 1000f)
        {
            var limit = redlineRpm / (maximum * 1000f);
            var depth = Vector3.Back * .0116f;
            for (var i = 0; i < 32; i++)
            {
                var a = Radial(Mathf.Lerp(limit, 1f, i / 32f)) * radius;
                var b = Radial(Mathf.Lerp(limit, 1f, (i + 1) / 32f)) * radius;
                ink.Panel(a * .855f + depth, b * .855f + depth, b * .96f + depth, a * .96f + depth,
                    Vector3.Back, "cb392d", "dial");
            }
        }
        for (var i = 0; i <= 32; i++)
        {
            var direction = Radial(i / 32f);
            var major = i % 4 == 0;
            var halfWidth = new Vector3(direction.Y, -direction.X, 0) * radius * (major ? .024f : .011f);
            var inner = direction * radius * (major ? .735f : i % 2 == 0 ? .79f : .845f) + Vector3.Back * .0125f;
            var outer = direction * radius * .925f + Vector3.Back * .0125f;
            ink.Panel(inner - halfWidth, outer - halfWidth, outer + halfWidth, inner + halfWidth,
                Vector3.Back, "efe9ce", "dial");
            if (major) CabinLabel(dial, "Scale" + i, (i * maximum / 32).ToString(),
                direction * radius * .55f + Vector3.Back * .013f, radius * .0049f, new Color("efe9ce"));
        }
        face.Finish();
        ink.Finish();
        CabinLabel(dial, "Unit", unit, new(0, -radius * .32f, .013f), radius * .0036f, new Color("ddd9c1"));
        if (name == "Tachometer")
            CabinLabel(dial, "Rpm", "об/мин", new(0, -radius * .51f, .013f), radius * .0034f, new Color("ddd9c1"));

        var pointer = new Node3D { Name = "Needle", Position = new(0, 0, .017f), RotationDegrees = new(0, 0, 130) };
        dial.AddChild(pointer);
        var needle = new Batch(pointer, "NeedleMesh");
        needle.Panel(new(-.0022f, -radius * .18f, 0), new(-.00065f, radius * .865f, 0),
            new(.00065f, radius * .865f, 0), new(.0022f, -radius * .18f, 0),
            Vector3.Back, "ff7039", "dial");
        needle.Cylinder(.006f, .003f, Vector3.Zero, "72796a", "metal", new(90, 0, 0));
        needle.Cylinder(.0045f, .002f, new(0, 0, .0015f), "101513", "dial", new(90, 0, 0));
        needle.Finish();
        return pointer;
    }

    // Only the driveable car has a saved mileage source. The parked police car
    // and the independent passenger scene should never show invented readings.
    internal static (Label3D Kilometres, Label3D Tenths) BuildNivaOdometer(Node3D speedometer)
    {
        var frame = new Batch(speedometer, "OdometerFrame");
        frame.Box(new(.043f, .014f, .001f), new(0, -.038f, .012f), "676d62", "metal");
        frame.Box(new(.041f, .012f, .001f), new(0, -.038f, .013f), "0b0d0a", "dial");
        frame.Box(new(.008f, .012f, .001f), new(.0165f, -.038f, .014f), "e1d8b7", "dial");
        frame.Finish();
        return (CabinLabel(speedometer, "OdometerKm", "", new(-.004f, -.038f, .015f), .000325f, new Color("f5efd8")),
            CabinLabel(speedometer, "OdometerTenths", "", new(.0165f, -.038f, .015f), .000325f, new Color("4b211c")));
    }

    private static Material TrimMaterial(string color,string surface)
    {
        // Skin, vinyl and harness have their own restrained finish. Reusing the
        // image-backed cloth material gave the animal broad board-like stripes.
        if(surface=="horse_coat")
        {
            var shader=new Shader{Code="""
                shader_type spatial;
                render_mode diffuse_burley;
                uniform vec4 coat_color : source_color;
                uniform float roughness_value : hint_range(0.0,1.0) = 0.87;
                float grain(vec2 p) { return fract(sin(dot(p,vec2(127.1,311.7)))*43758.5453); }
                void fragment() {
                    vec2 cells=UV*vec2(640.0,170.0);
                    float fade=1.0-smoothstep(0.25,1.2,max(fwidth(cells.x),fwidth(cells.y)));
                    float hair=(grain(floor(cells))-0.5)*0.035*fade;
                    ALBEDO=coat_color.rgb*(1.0+hair);
                    ROUGHNESS=roughness_value;SPECULAR=0.16;
                }
                """};
            var material=new ShaderMaterial{Shader=shader};material.SetShaderParameter("coat_color",new Color(color));
            material.SetShaderParameter("roughness_value", .87f);
            material.SetMeta("surface", "horse_coat");
            material.SetMeta("vehicleSurface","horse_coat");return material;
        }
        return new StandardMaterial3D{AlbedoColor=new Color(color),Roughness=surface=="vinyl" ? .82f : .92f,
            Metallic=0,MetallicSpecular=surface=="dial" ? .1f : .2f};
    }

    private static Node3D Wheel(Node3D root,Vector3 position,float radius,float width,bool spokes=false,bool wood=false)
    {
        var pivot=new Node3D{Name="Wheel"+root.GetChildCount(),Position=position};root.AddChild(pivot);
        var b=new Batch(pivot,"WheelMesh");
        if(spokes)
        {
            b.Annulus(radius,radius*.81f,width,wood?"393a2f":"272e26",wood?"metal":"rubber");
            b.Annulus(radius*.82f,radius*.73f,width+.006f,wood?"8d7756":"7d8677",wood?"wood":"metal");
        }
        else
        {
            b.Cylinder(radius,width,Vector3.Zero,"272e26","rubber",new(0,0,90));
            b.Cylinder(radius*.66f,width+.006f,Vector3.Zero,"7d8677","metal",new(0,0,90));
        }
        if(spokes)
        {
            // Actual open wheel: the background remains visible between spokes.
            for(var i=0;i<12;i++){var a=Mathf.Tau*i/12;b.Beam(new(0,Mathf.Cos(a)*.07f,Mathf.Sin(a)*.07f),
                new(0,Mathf.Cos(a)*radius*.80f,Mathf.Sin(a)*radius*.80f),wood ? .028f : .010f,wood?"aa8f64":"b4bda7",wood?"wood":"metal");}
        }
        b.Cylinder(radius*.20f,width+.035f,Vector3.Zero,"8a907e","metal",new(0,0,90));
        for(var i=0;i<18&&!wood;i++){var a=Mathf.Tau*i/18;
            b.Box(new(width+.012f,.042f,.055f),new(0,Mathf.Cos(a)*(radius-.016f),Mathf.Sin(a)*(radius-.016f)),
                "333b2f","rubber",new(Mathf.RadToDeg(a),0,0));}
        b.Finish();return pivot;
    }

    private static IReadOnlyList<SpotLight3D> Headlights(Node3D root,IEnumerable<Vector3> positions)
    {
        var lamps=new List<SpotLight3D>();
        foreach(var position in positions)
        {
            var light=new SpotLight3D{Name="Headlight"+lamps.Count,Position=position,RotationDegrees=new(-4,0,0),
                LightColor=new(1f,.84f,.57f),LightEnergy=2.1f,SpotRange=26f,SpotAngle=29f,
                ShadowEnabled=true,Visible=false};
            root.AddChild(light);lamps.Add(light);
        }
        return lamps;
    }

    private sealed partial class Batch
    {
        private readonly Node3D _parent; private readonly string _name;
        private readonly bool _interiorFinishes;
        private readonly Dictionary<string,(SurfaceTool Tool,Material Material)> _surfaces=new(StringComparer.Ordinal);
        private int _expectedCorners;
        private int _manualCorners;
        public Batch(Node3D parent,string name,bool interiorFinishes=false)
        {_parent=parent;_name=name;_interiorFinishes=interiorFinishes;}
        private SurfaceTool Get(string color,string surface)
        {
            var key=color+"|"+surface;
            if(_surfaces.TryGetValue(key,out var found))return found.Tool;
            // VIS-105: the six transport finishes resolve through one contract
            // (VehicleVisualFactory.Materials.cs), so a procedural cart, the
            // motorcycle and the Blender Niva answer light identically. Animal
            // coat, hide, vinyl, hoof and instrument dial keep their own
            // restrained finish; wood and cloth stay village families.
            Material material=_interiorFinishes ? ModelMaterial(color+"__"+surface,isNivaInterior:true)
                : surface is "horse_coat" or "vinyl" or "leather" or "hoof" or "dial"
                ?TrimMaterial(color,surface)
                : surface switch
                {
                    "paint" or "metal" or "chrome" or "rubber" or "plastic" or "glass"
                        => ForFinish(color,surface),
                    _ => PainterlyMaterialLibrary.ForColor(color,surface,sheltered:true)
                };
            var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);st.SetMaterial(material);
            _surfaces.Add(key,(st,material));return st;
        }
        private void Add(Mesh mesh,Vector3 position,Vector3 rotation,string color,string surface,Vector3? scale=null)
        {
            var basis=Basis.FromEuler(rotation*Mathf.Pi/180f).Scaled(scale??Vector3.One);
            _expectedCorners+=AppendTriangles(Get(color,surface),mesh,new Transform3D(basis,position));
        }
        public void Box(Vector3 size,Vector3 pos,string color,string surface,Vector3 rotation=default)
            =>Add(new BoxMesh{Size=size},pos,rotation,color,surface);
        public void Sphere(Vector3 radii,Vector3 pos,string color,string surface,Vector3 rotation=default)
            =>Add(new SphereMesh{Radius=1,Height=2,RadialSegments=12,Rings=6},pos,rotation,color,surface,radii);
        public void Cylinder(float radius,float height,Vector3 pos,string color,string surface,Vector3 rotation=default)
            =>Add(new CylinderMesh{TopRadius=radius,BottomRadius=radius,Height=height,RadialSegments=18,Rings=1},pos,rotation,color,surface);
        public void Sleeve(float radius,float height,Vector3 pos,string color,string surface,Vector3 rotation=default)
            =>Add(new CylinderMesh{TopRadius=radius,BottomRadius=radius,Height=height,RadialSegments=24,Rings=1,
                CapTop=false,CapBottom=false},pos,rotation,color,surface);
        public void Mudguard(Vector3 centre,float radius,float thickness,float halfWidth,float fromDegrees,float toDegrees,string color)
        {
            var st=Get(color,"metal");
            Vector3 P(float x,float r,float angle)=>centre+new Vector3(x,Mathf.Cos(angle)*r,Mathf.Sin(angle)*r);
            for(var i=0;i<20;i++)
            {
                var a=Mathf.DegToRad(Mathf.Lerp(fromDegrees,toDegrees,i/20f));
                var b=Mathf.DegToRad(Mathf.Lerp(fromDegrees,toDegrees,(i+1)/20f));
                var lo=P(-halfWidth,radius,a);var ln=P(-halfWidth,radius,b);
                var ro=P(halfWidth,radius,a);var rn=P(halfWidth,radius,b);
                var li=P(-halfWidth,radius-thickness,a);var lj=P(-halfWidth,radius-thickness,b);
                var ri=P(halfWidth,radius-thickness,a);var rj=P(halfWidth,radius-thickness,b);
                var radial=new Vector3(0,Mathf.Cos((a+b)*.5f),Mathf.Sin((a+b)*.5f));
                Face(st,lo,ro,rn,ln,radial);Face(st,li,lj,rj,ri,-radial);
                Face(st,lo,ln,lj,li,Vector3.Left);Face(st,ro,ri,rj,rn,Vector3.Right);
                if(i==0)Face(st,lo,li,ri,ro,new(0,Mathf.Sin(a),-Mathf.Cos(a)));
                if(i==19)Face(st,ln,rn,rj,lj,new(0,-Mathf.Sin(b),Mathf.Cos(b)));
            }
        }
        public void Disc(float radius,float height,Vector3 pos,string color,bool forward)
            =>Cylinder(radius,height,pos,color,"metal",forward?new(90,0,0):Vector3.Zero);
        public void Ring(float radius,float tube,Vector3 center,string color,string surface)
        {
            for(var i=0;i<24;i++){var a=Mathf.Tau*i/24;var b=Mathf.Tau*(i+1)/24;
                Beam(center+new Vector3(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius,0),
                    center+new Vector3(Mathf.Cos(b)*radius,Mathf.Sin(b)*radius,0),tube,color,surface);}
        }
        public void Headlamp(Vector3 center,float radius)
        {
            Ring(radius+.005f,.012f,center,"222a24","rubber");
            Ring(radius,.005f,center+Vector3.Forward*.003f,"aeb6a6","metal");
            // The reflector recedes into the front wing. Its concentric surface
            // and curved clear lens catch light independently of the dark rim.
            var st=Get("bfc5af","metal");
            Vector3 Point(float fraction,float angle)=>center+new Vector3(
                Mathf.Cos(angle)*radius*fraction,Mathf.Sin(angle)*radius*fraction,.044f*(1-fraction*fraction));
            for(var i=0;i<24;i++)
            {
                var a=Mathf.Tau*i/24;var b=Mathf.Tau*(i+1)/24;
                Triangle(st,Point(1f/3,a),Point(0,a),Point(1f/3,b),reverseWinding:true);
                for(var ring=1;ring<3;ring++)
                {
                    var inner=ring/3f;var outer=(ring+1)/3f;
                    Triangle(st,Point(outer,a),Point(inner,a),Point(inner,b),reverseWinding:true);
                    Triangle(st,Point(outer,a),Point(inner,b),Point(outer,b),reverseWinding:true);
                }
            }
            Sphere(new(radius*.94f,radius*.94f,.012f),center+Vector3.Forward*.002f,"d7e1cf","glass");
            for(var line=-3;line<=3;line++)
            {
                var x=radius*line*.22f;var y=Mathf.Sqrt(radius*radius*.85f-x*x);
                Beam(center+new Vector3(x,-y,-.012f),center+new Vector3(x,y,-.012f),.0012f,"b5bba8","metal");
            }
        }
        public void Annulus(float outer,float inner,float width,string color,string surface)
        {
            var st=Get(color,surface);
            for(var i=0;i<24;i++)
            {
                var a=Mathf.Tau*i/24;var b=Mathf.Tau*(i+1)/24;
                Vector3 P(float x,float r,float angle)=>new(x,Mathf.Cos(angle)*r,Mathf.Sin(angle)*r);
                var lo=P(-width*.5f,outer,a);var ln=P(-width*.5f,outer,b);
                var ro=P(width*.5f,outer,a);var rn=P(width*.5f,outer,b);
                var li=P(-width*.5f,inner,a);var lj=P(-width*.5f,inner,b);
                var ri=P(width*.5f,inner,a);var rj=P(width*.5f,inner,b);
                Triangle(st,lo,ro,rn);Triangle(st,lo,rn,ln);
                Triangle(st,li,lj,rj);Triangle(st,li,rj,ri);
                Triangle(st,lo,ln,lj);Triangle(st,lo,lj,li);
                Triangle(st,ro,ri,rj);Triangle(st,ro,rj,rn);
            }
        }
        public void Beam(Vector3 from,Vector3 to,float radius,string color,string surface)
        {
            var direction=to-from;var length=direction.Length();if(length<.0001f)return;
            var mesh=new CylinderMesh{TopRadius=radius,BottomRadius=radius,Height=length,RadialSegments=8,Rings=1};
            var basis=new Basis(new Quaternion(Vector3.Up,direction/length));
            _expectedCorners+=AppendTriangles(Get(color,surface),mesh,new Transform3D(basis,(from+to)*.5f));
        }
        private static int AppendTriangles(SurfaceTool target,Mesh source,Transform3D transform)
        {
            // Primitive meshes are indexed. Expand their triangles explicitly so
            // later authored fenders/rings cannot be omitted by a retained index
            // buffer. Every surface follows the same non-indexed vertex contract.
            using var arrays=source.SurfaceGetArrays(0);
            var vertices=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var normals=arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var uvs=arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            var indices=arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            var normalBasis=transform.Basis.Inverse().Transposed();
            var count=indices.Length>0?indices.Length:vertices.Length;
            for(var corner=0;corner<count;corner++)
            {
                var index=indices.Length>0?indices[corner]:corner;
                var normal=(normalBasis*normals[index]).Normalized();
                var tangent=(transform.Basis*Vector3.Right).Slide(normal).Normalized();
                if(tangent.LengthSquared()<.01f)tangent=normal.Cross(Vector3.Forward).Normalized();
                target.SetNormal(normal);target.SetTangent(new Plane(tangent,1));
                target.SetUV(uvs.Length>index?uvs[index]:Vector2.Zero);
                target.AddVertex(transform*vertices[index]);
            }
            return count;
        }
        public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,string surface)
        {var st=Get("83988c",surface);Triangle(st,a,b,c);Triangle(st,a,c,d);}
        public void Profile(string name,IReadOnlyList<Vector2> polygon,float x,float depth,string color,string surface)
        {
            var p=polygon.ToArray();var triangles=Geometry2D.TriangulatePolygon(p);var st=Get(color,surface);
            foreach(var sign in new[]{-1,1})for(var i=0;i<triangles.Length;i+=3)
            {
                Vector3 Point(int index)=>new(x+sign*depth*.5f,p[index].Y,p[index].X);
                var a=Point(triangles[i]);var b=Point(triangles[i+1]);var c=Point(triangles[i+2]);
                if(sign<0)Triangle(st,a,c,b);else Triangle(st,a,b,c);
            }
            for(var i=0;i<p.Length;i++)
            {
                var a=p[i];var b=p[(i+1)%p.Length];
                var aa=new Vector3(x-depth*.5f,a.Y,a.X);var ab=new Vector3(x+depth*.5f,a.Y,a.X);
                var ba=new Vector3(x-depth*.5f,b.Y,b.X);var bb=new Vector3(x+depth*.5f,b.Y,b.X);
                Triangle(st,aa,ab,bb);Triangle(st,aa,bb,ba);
            }
        }
        private void Triangle(SurfaceTool st,Vector3 a,Vector3 b,Vector3 c,bool reverseWinding=false)
        {
            var normal=(b-a).Cross(c-a).Normalized();var tangent=Vector3.Right.Slide(normal).Normalized();
            if(tangent.LengthSquared()<.01f)tangent=normal.Cross(Vector3.Forward).Normalized();
            st.SetNormal(normal);st.SetTangent(new Plane(tangent,1));st.SetUV(Vector2.Zero);
            // The reflector supplies an outward mathematical cross normal;
            // Godot's clockwise front face needs the reversed vertex order.
            // Existing profile/annulus ordering is unchanged by this opt-in.
            st.AddVertex(a);st.AddVertex(reverseWinding?c:b);st.AddVertex(reverseWinding?b:c);
            _expectedCorners+=3;_manualCorners+=3;
        }
        public void Finish()
        {
            var mesh=new ArrayMesh();foreach(var (st,_) in _surfaces.Values){st.Index();st.Commit(mesh);st.Dispose();}
            var corners=0;
            for(var surface=0;surface<mesh.GetSurfaceCount();surface++)
            {
                using var arrays=mesh.SurfaceGetArrays(surface);
                var indices=arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                corners+=indices.Length>0?indices.Length:arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length;
            }
            if(corners!=_expectedCorners||corners%3!=0)
                throw new InvalidDataException("Vehicle geometry lost triangle indices in "+_name);
            mesh.SetMeta("expectedTriangleCorners",_expectedCorners);mesh.SetMeta("manualTriangleCorners",_manualCorners);
            var instance=new MeshInstance3D{Name=_name,Mesh=mesh};
            _parent.AddChild(instance);
        }
    }
}
