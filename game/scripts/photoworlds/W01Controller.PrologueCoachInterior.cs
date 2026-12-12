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
            body.AddChild(new MeshInstance3D { Name="SideGlass", Mesh=new QuadMesh { Size=new(1.775f,1.06f) },
                Position=new(side*1.205f,1.29f,1.39f-i*1.78f), RotationDegrees=new(0,90,0),
                MaterialOverride=glass, CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });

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
}
