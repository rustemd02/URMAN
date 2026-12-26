using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private Node3D? _kazan;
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
        var batches = new Dictionary<string, List<Transform3D>>();
        void Box(string tint, Vector3 at, Vector3 size, float yaw=0)
        {
            if (!batches.TryGetValue(tint, out var boxes)) batches[tint] = boxes = new();
            boxes.Add(new Transform3D(new Basis(Vector3.Up,yaw)*Basis.FromScale(size),at));
        }
        StandardMaterial3D Finish(string tint)
        {
            var glow=tint.StartsWith("ff",System.StringComparison.Ordinal);
            return new StandardMaterial3D {
                ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded, DisableFog=true,
                AlbedoColor=new Color(tint), EmissionEnabled=glow,
                Emission=new Color(tint), EmissionEnergyMultiplier=glow ? 1.15f : 0
            };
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
        var backdrop = Finish("d9e3ef");
        backdrop.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        backdrop.AlbedoTexture = PrologueTextureSlot("kazanka_dusk",null);
        city.AddChild(new MeshInstance3D { Name="FarBank", Mesh=bank.Commit(), MaterialOverride=backdrop,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });

        // The near carriageway, slushy verge, and the opposite ramp below it.
        Box("222d39",new(0,-.31f,-28),new(14,.6f,370));
        Box("33404c",new(11,-.49f,-28),new(7,.5f,460));
        for(int i=-32;i<22;i++)
        {
            Box("8c928e",new(1.95f,.002f,i*6),new(.13f,.01f,2.9f));
            Box("56616c",new(6,.05f,i*6),new(1,.14f,6));
            Box("a4b5c3",new(6.39f,.17f,i*6),new(.49f,.12f,6));
        }
        Box("344556",new(6.5f,.62f,-28),new(.145f,.24f,370));
        // Packed snow on the rail picks up the passing pools of sodium light.
        // An unshaded strip read as one continuous headlight across the glass.
        Box("a4b5c3",new(6.5f,.755f,-28),new(.17f,.04f,370));
        Box("364c60",new(14.25f,.14f,-28),new(.12f,.18f,460));
        for(int i=-74;i<=55;i++)
        {
            Box("334658",new(6.55f,.39f,i*2.3f),new(.12f,.79f,.13f));
            Box("354b60",new(14.25f,-.35f,i*2.3f),new(.09f,.94f,.09f));
        }
        for(int i=-7;i<=5;i++)
        {
            var z=i*17.6f+6.6f;
            if (z < -45f) continue; // The underpass has its own fixtures.
            Box("2b3a4b",new(6.4f,3.8f,z),new(.17f,7.6f,.17f));
            Box("445a68",new(6.4f,.82f,z),new(.32f,1.6f,.32f));
            Box("b5b9b2",new(6.4f,1.42f,z),new(.34f,.19f,.34f));
            Box("435365",new(4.8f,7.59f,z),new(3.38f,.085f,.115f));
            Box("ffda9d",new(3.32f,7.44f,z),new(.94f,.19f,.45f));
            city.AddChild(new OmniLight3D { Name="SodiumPool",Position=new(3.32f,6.9f,z),
                LightColor=new Color(i%4==0 ? "c0d8ed":"ffc687"),LightEnergy=3.1f,
                OmniRange=9.35f, OmniAttenuation=1.16f,LightSpecular=.09f,ShadowEnabled=false });
        }
        // End the long river vista with the concrete piers of the interchange.
        // The last opening between them is still visible as he lowers the phone.
        Box("202938",new(0,6.65f,-69),new(46,1.2f,48));
        Box("374152",new(0,6.14f,-45.05f),new(46,.42f,.38f));
        Box("202838",new(15.9f,2.55f,-81),new(1.1f,6.7f,38));
        for (int seam=0;seam<10;seam++)
            Box("111c2b",new(15.32f,2.55f,-62.1f-seam*4),new(.09f,6.7f,.07f));
        for (int seam=1;seam<5;seam++)
            Box("111c2b",new(15.32f,seam*1.15f,-81),new(.09f,.05f,38));
        for (var i=0;i<7;i++)
        {
            var z=-46.4f-5.9f*i;
            Box("344353",new(7.15f,2.67f,z),new(1.02f,6.75f,1.24f));
            Box("475465",new(7.15f,5.58f,z),new(2.23f,.85f,2.35f));
            Box("202939",new(7.15f,.68f,z),new(1.14f,1.81f,1.37f));
            Box("93947f",new(7.15f,1.29f,z),new(1.17f,.17f,1.4f));
            Box("202939",new(0,5.87f,z),new(44,.4f,.63f));
            Box("ffb971",new(6.60f,3.75f,z),new(.2f,.16f,.89f));
            city.AddChild(new OmniLight3D { Name="UnderpassLight",Position=new(5.96f,3.63f,z),
                LightColor=new("ffaf61"),LightEnergy=2.3f,OmniRange=6.9f,LightSpecular=.08f });
        }
        var cube=new BoxMesh { Size=Vector3.One };
        foreach(var (tint,transforms) in batches)
        {
            var paint=Finish(tint);
            if(tint is "344353" or "475465" or "202939" or "222d39" or "33404c" or "344556" or "a4b5c3")
            {
                paint.ShadingMode=BaseMaterial3D.ShadingModeEnum.PerPixel;
                paint.Roughness=.46f;
                paint.MetallicSpecular=.3f;
            }
            var mesh=new MultiMesh { TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
                Mesh=cube, InstanceCount=transforms.Count };
            for(int i=0;i<transforms.Count;i++) mesh.SetInstanceTransform(i,transforms[i]);
            city.AddChild(new MultiMeshInstance3D { Name="KazankaBuildingsAndBridge", Multimesh=mesh,
                MaterialOverride=paint,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
        }
        BuildKazanTraffic(city);
        TickKazan(0);
    }

    private static void BuildPrologueNiva(Node3D car)
    {
        VehicleVisualFactory.BuildParkedNiva(car, district:false);
        foreach (var part in Descendants<MeshInstance3D>(car))
        for (int i=0; i<part.Mesh.GetSurfaceCount(); i++)
        {
            if (part.GetSurfaceOverrideMaterial(i) is not StandardMaterial3D finish) continue;
            switch (part.Mesh.SurfaceGetMaterial(i)?.ResourceName)
            {
                case "NivaEnamel": finish.AlbedoColor=new("ad3026"); break;
                case "83988c__glass": finish.AlbedoColor=new(.049f,.078f,.105f,.97f); break;
                case "NivaHeadlamps":
                case "NivaTailLamps": finish.EmissionEnabled=true; finish.EmissionEnergyMultiplier=3f; break;
            }
        }
    }

    private void BuildKazanTraffic(Node3D city)
    {
        // A familiar red silhouette overtakes on the bridge. Use the parked
        // shell and its own material overrides, never a second live vehicle.
        var passing = new Node3D { Name = "PassingNiva" };
        BuildPrologueNiva(passing);
        city.AddChild(passing);
        foreach (var child in passing.GetChildren())
            if (child is Node3D wheel && wheel.HasMeta("roadTyreRadius")) _passingWheels.Add(wheel);
        passing.AddChild(new SpotLight3D { Position=new(0,.76f,-1.95f), RotationDegrees=new(-5,0,0),
            SpotRange=13,SpotAngle=34,LightEnergy=2.6f,LightColor=new("fff0ce"),ShadowEnabled=false });
        passing.AddChild(new OmniLight3D { Position=new(-.68f,.77f,2.08f),LightColor=new("ff2814"),
            OmniRange=2.46f, LightEnergy=.88f,LightSpecular=.23f });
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
            car.Position=start+Vector3.Back*(seconds*speed);
    }

    private void DropKazan()
    {
        _tyreSpray=null;
        _passingWheels.Clear();
        _kazanTraffic.Clear();
        if (GodotObject.IsInstanceValid(_kazan)) _kazan!.QueueFree();
        _kazan = null;
    }
}
