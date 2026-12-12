using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private Node3D? _kazan;
    private const float CitySeconds = 14f;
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
        Box("b6cad6",new(6.5f,.755f,-28),new(.17f,.04f,370));
        Box("364c60",new(14.25f,.14f,-28),new(.12f,.18f,460));
        for(int i=-74;i<=55;i++)
        {
            Box("334658",new(6.55f,.39f,i*2.3f),new(.12f,.79f,.13f));
            Box("354b60",new(14.25f,-.35f,i*2.3f),new(.09f,.94f,.09f));
        }
        for(int i=-7;i<=5;i++)
        {
            var z=i*17.6f+6.6f;
            Box("2b3a4b",new(6.4f,3.8f,z),new(.17f,7.6f,.17f));
            Box("445a68",new(6.4f,.82f,z),new(.32f,1.6f,.32f));
            Box("b5b9b2",new(6.4f,1.42f,z),new(.34f,.19f,.34f));
            Box("435365",new(4.8f,7.59f,z),new(3.38f,.085f,.115f));
            Box("ffda9d",new(3.32f,7.44f,z),new(.94f,.19f,.45f));
            city.AddChild(new OmniLight3D { Name="SodiumPool",Position=new(3.32f,6.9f,z),
                LightColor=new Color(i%4==0 ? "c0d8ed":"ffc687"),LightEnergy=3.1f,
                OmniRange=9.35f, OmniAttenuation=1.16f,LightSpecular=.09f,ShadowEnabled=false });
        }
        var cube=new BoxMesh { Size=Vector3.One };
        foreach(var (tint,transforms) in batches)
        {
            var paint=Finish(tint);
            if(tint is "222d39" or "33404c" or "344556" or "a4b5c3")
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

    private void BuildKazanTraffic(Node3D city)
    {
        // One swept profile shared by all passing bodies, with separate glazing.
        using var shape=new SurfaceTool();
        shape.Begin(Mesh.PrimitiveType.Triangles);
        var ribs=new (float Z,float W,float Y,float RoofW)[] {
            (-2.21f,.76f,.79f,.69f),(-1.96f,.88f,.95f,.81f),(-1.08f,.89f,1.01f,.83f),
            (-.45f,.91f,1.44f,.67f),(.52f,.91f,1.48f,.65f),(1.32f,.89f,1.04f,.78f),
            (2.03f,.87f,.98f,.77f),(2.17f,.8f,.86f,.73f)
        };
        Vector3 Point(int i,int p)
        {
            var (z,w,y,roof)=ribs[i];
            var sign=p<3 ? -1 : 1;
            return p switch {
                0 or 5 => new Vector3(w*sign,.28f,z),
                1 or 4 => new Vector3(w*sign,Mathf.Min(.99f,y-.07f),z),
                _ => new Vector3(roof*sign,y,z)
            };
        }
        void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color tint)
        {
            shape.SetColor(tint);
            shape.AddVertex(a);shape.AddVertex(b);shape.AddVertex(c);
            shape.AddVertex(a);shape.AddVertex(c);shape.AddVertex(d);
        }
        for(int i=0;i<ribs.Length-1;i++)
        for(int p=0;p<5;p++)
        {
            bool glass=((i==2 || i==4) && p==2) || (i>=2 && i<=4 && (p==1 || p==3));
            Face(Point(i,p),Point(i+1,p),Point(i+1,p+1),Point(i,p+1),
                glass ? new Color("213344") : p==2 ? new Color("84919e"):new Color("485969"));
        }
        foreach(var i in new[]{0,ribs.Length-1})
            Face(Point(i,0),Point(i,2),Point(i,3),Point(i,5),new Color("435363"));
        var shell=shape.Commit();
        var paint=new StandardMaterial3D { VertexColorUseAsAlbedo=true,CullMode=BaseMaterial3D.CullModeEnum.Disabled,
            ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded };
        var tyre=new CylinderMesh { TopRadius=.32f,BottomRadius=.32f,Height=.2f,RadialSegments=12 };
        var rubber=new StandardMaterial3D { AlbedoColor=new Color("111923") };
        var lamps=new BoxMesh { Size=new(.38f,.135f,.065f) };
        var head=new StandardMaterial3D { AlbedoColor=new Color("fff7d4"),EmissionEnabled=true,
            Emission=new Color("ffe7b5"),EmissionEnergyMultiplier=3 };
        var tail=new StandardMaterial3D { AlbedoColor=new Color("aa1815"),EmissionEnabled=true,
            Emission=new Color("fd3115"),EmissionEnergyMultiplier=2 };
        foreach(var pass in new[]{ 2.7f, 5.85f, 9.3f, 10.1f, 13.65f })
        {
            float speed=pass==10.1f ? 12.5f : 15.8f;
            var car=new Node3D { Name="OncomingSaloon" };
            city.AddChild(car);
            car.AddChild(new MeshInstance3D { Mesh=shell,MaterialOverride=paint });
            foreach(var side in new[]{ -1,1 })
            {
                foreach(var axle in new[]{-1.36f,1.36f})
                    car.AddChild(new MeshInstance3D { Mesh=tyre,MaterialOverride=rubber,
                        Position=new(side*.829f,.322f,axle),RotationDegrees=new(0,0,90) });
                car.AddChild(new MeshInstance3D { Mesh=lamps,MaterialOverride=head,Position=new(side*.58f,.71f,2.18f) });
                car.AddChild(new MeshInstance3D { Mesh=lamps,MaterialOverride=tail,Position=new(side*.58f,.73f,-2.21f) });
            }
            car.AddChild(new SpotLight3D { Position=new(0,.71f,2.24f), RotationDegrees=new(-5,180,0),
                SpotRange=14,SpotAngle=27,LightEnergy=2.2f,LightColor=new Color("ffebc9"),ShadowEnabled=false });
            _kazanTraffic.Add((car,new Vector3(pass==10.1f ? 12.45f : 9.35f,-.23f,38-(speed+6.7f)*pass),speed));
        }
    }

    private void TickKazan(float seconds)
    {
        foreach(var (car,start,speed) in _kazanTraffic)
            car.Position=start+Vector3.Back*(seconds*speed);
    }

    private void DropKazan()
    {
        _kazanTraffic.Clear();
        if (GodotObject.IsInstanceValid(_kazan)) _kazan!.QueueFree();
        _kazan = null;
    }
}
