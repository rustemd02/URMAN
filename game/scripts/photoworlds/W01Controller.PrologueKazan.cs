using Godot;
using System.Collections.Generic;

namespace Urman.Godot;

public partial class W01Controller
{
    // A passing view from the bridge. The bus and the first-person camera stay
    // together through the cut. The player and W01 physics never leave the stop.
    private Node3D? _kazan;
    private const float CitySeconds = 23.5f;

    private void BuildKazan()
    {
        var city = _kazan = new Node3D { Name = "Kazanka", Position = new(0, 420, 0) };
        AddChild(city);
        var random = new RandomNumberGenerator { Seed = 77123 };
        var batches = new Dictionary<string, List<Transform3D>>();
        void Box(string color, Vector3 at, Vector3 size, float angle = 0)
        {
            if (!batches.TryGetValue(color, out var boxes)) batches[color] = boxes = new();
            boxes.Add(new Transform3D(new Basis(Vector3.Right, angle) * Basis.FromScale(size), at));
        }
        StandardMaterial3D Finish(string color) => new()
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, DisableFog = true,
            AlbedoColor = new Color(color), EmissionEnabled = color[0] == 'f',
            Emission = new Color(color), EmissionEnergyMultiplier = 1.65f
        };
        // River ice, embankment, and an irregular skyline across the water.
        Box("243443", new(95,-8.6f,0), new(195,1,420));
        Box("182a38", new(105,-6.8f,0), new(7,3,420));
        Box("8696a1", new(103,-5.3f,0), new(5,.25f,420));
        for (int i = 0; i < 460; i++)
            Box(i%3==0 ? "344857" : "293d4c", new(random.RandfRange(8,99),-8.06f,random.RandfRange(-180,135)),
                new(random.RandfRange(.12f,1.1f),.03f,random.RandfRange(1,12)));
        for (int row=0; row<2; row++)
        for (int i=-11; i<10; i++)
        {
            var z = i * 19f + row*8f;
            float x = 119 + 47*row + random.RandfRange(0,13);
            int floors = random.RandiRange(3, row==0 ? 9 : 14);
            float h = floors*2.7f;
            Box(row==0 ? "192433" : "29394d",new(x+6,h/2-6,z),new(12,h,17.8f));
            Box("475365",new(x+6,h-6,z),new(12.4f,.3f,18));
            Box("253346",new(x+6,h-5,z+4),new(4,2,3));
            for(int f=0;f<floors;f++)
            for(int w=0;w<7;w++)
            {
                var roll=random.Randf();
                Box(roll<.71f ? "101e2d" : roll<.81f ? "96bbcf" : roll<.94f ? "d9945b" : "ffdfa0",
                    new(x-.05f,f*2.7f-4.3f,z-7.5f+w*2.5f),new(.12f,1.22f,1.48f));
            }
        }
        for (int i=-28;i<22;i++)
        {
            Box("ffc877",new(100,-3.9f,i*7), new(.32f,.48f,.42f));
            Box("594b40",new(98,-8,i*7), new(6,.05f,.24f));
        }

        // Lit copper bowl and the colonnade under its flared rim.
        var copper = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode unshaded, fog_disabled;
            varying vec3 local;
            void vertex(){ local=VERTEX; }
            void fragment(){
                float a=atan(local.z,local.x);
                float lamp=pow(max(0.,cos(a*24.)),3.);
                float seam=smoothstep(.945,.99,cos(a*80.));
                float grain=fract(sin(dot(floor(local.xy*24.),vec2(23.41,58.17)))*311.9);
                vec3 burnished=mix(vec3(.085,.021,.009),vec3(.69,.272,.066),.36+.64*lamp);
                float slope=.35+.75*max(0.,-cos(a));
                ALBEDO=burnished*slope*(1.-.27*seam)*(.92+grain*.08);
            }
            """ } };
        void Ring(float y, float bottom, float top, float height, string tint)
        {
            city.AddChild(new MeshInstance3D { Position = new(78,y,-12), MaterialOverride = tint=="b57843" || tint=="855338" ? copper : Finish(tint),
                Mesh = new CylinderMesh { TopRadius = top, BottomRadius = bottom, Height = height, RadialSegments = 64 },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        Ring(-6,27,24,4,"445567");
        Ring(-3,19,18,2,"8b6851");
        Ring(.9f,11,11,6,"e59b52");
        for (int i=0; i<44; i++)
        {
            var a=i*Mathf.Tau/44;
            Box("422e2b",new(78+12*Mathf.Cos(a),1,-12+12*Mathf.Sin(a)),new(.66f,6,.66f));
        }
        Ring(4,13,16,1,"f5ab5d");
        Ring(6,16,20,3,"855338");
        Ring(9.5f,20,22,4,"b57843");
        for(int i=0;i<6;i++) Ring(7.7f+i*.65f,20.2f+i*.325f,20.24f+i*.325f,.06f,"69412b");
        Ring(12,22,22.3f,1,"5b3e33");
        Ring(12.7f,22.4f,22.5f,.38f,"ffd18c");
        Ring(13.3f,22.5f,22.7f,.9f,"443538");
        for(int i=0;i<80;i++)
        {
            var a=i*Mathf.Tau/80;
            Box("f3bb76",new(78+22.6f*Mathf.Cos(a),12,-12+22.6f*Mathf.Sin(a)),new(.17f,.65f,.17f));
        }
        // Close rails and pools of sodium light give the window real parallax.
        Box("242d36",new(0,-.26f,0),new(11,.5f,220));
        Box("687582",new(4,.3f,0),new(.38f,.6f,220));
        Box("bbc5cd",new(4,.62f,0),new(.4f,.08f,220));
        Box("455565",new(4,1.14f,0),new(.135f,.14f,220));
        for(int i=-42;i<42;i++) Box("384755",new(4,.88f,i*2.6f),new(.075f,.55f,.08f));
        for (int i=-5;i<5;i++)
        {
            var z=i*20f+6;
            Box("253440",new(3.55f,3.8f,z),new(.13f,7.6f,.13f));
            Box("ffcf87",new(3.55f,3.4f,z),new(.17f,.82f,.16f));
            city.AddChild(new OmniLight3D { Position = new(3.2f,3.45f,z), LightColor = new("ffb866"),
                LightEnergy = 2.8f, OmniRange = 7, ShadowEnabled = false });
        }
        var cube = new BoxMesh { Size = Vector3.One };
        foreach (var (color, transforms) in batches)
        {
            var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = cube, InstanceCount = transforms.Count };
            for (int i=0; i<transforms.Count; i++) batch.SetInstanceTransform(i, transforms[i]);
            city.AddChild(new MultiMeshInstance3D { Multimesh = batch, MaterialOverride = Finish(color),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    private void DropKazan()
    {
        if (GodotObject.IsInstanceValid(_kazan)) _kazan!.QueueFree();
        _kazan = null;
    }
}
