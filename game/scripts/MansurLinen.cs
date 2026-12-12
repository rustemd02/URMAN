using Godot;

namespace Urman.Godot;

// Household interpretation of checked homespun and a striped everyday towel.
// References: AN RT, Samara Tatars, pp.185–187 (2015/7_Самара.pdf);
// Russian Museum of Ethnography, collection.ethnomuseum.ru/entity/ARTICLE/2512.
// The repeat, yarn colours, wear and the particular household are artistic choices.
internal static class MansurLinen
{
    // Both meshes use UVs in metres. Filter the warp and weft separately so that
    // the fine thread pattern drops out well before a distant camera aliases it.
    private const string Weave = """
        shader_type spatial;
        render_mode cull_disabled;
        uniform bool towel = false;
        uniform vec2 extent;
        float band(float x, float center, float half_width, float aa) {
            return 1.0-smoothstep(half_width-aa,half_width+aa,abs(x-center));
        }
        float yarn(float x,float aa) {
            float t=abs(fract(x/.154)-.5)*.154;
            float b=band(t,0.,.019,aa)*.73 + band(t,.026,.002,aa)*.72;
            b+=band(t,.066,.0025,aa)*.82 + band(t,.053,.001,aa)*.48;
            return mix(b,.255,smoothstep(.005,.033,aa));
        }
        void fragment() {
            if(!FRONT_FACING) NORMAL=-NORMAL;
            vec2 uv=UV;
            vec2 edge=min(uv,extent-uv);
            vec2 aa=max(vec2(.00012),fwidth(uv)*.6);
            vec2 grain=cos(uv*vec2(3960.,3810.))*(1.-smoothstep(vec2(.00014),vec2(.00088),aa));
            vec3 flax=vec3(.69,.594,.449);
            vec3 dye=vec3(.37,.036,.042);
            vec3 dark=vec3(.067,.029,.024);
            vec3 color=flax;
            if(towel) {
                float d=edge.y;
                float red=band(d,.065,.016,aa.y)+band(d,.101,.006,aa.y)
                         +band(d,.032,.003,aa.y)+band(d,.115,.002,aa.y);
                color=mix(flax,dye,min(1.,red));
                color=mix(color,vec3(.025,.128,.116),band(d,.088,.003,aa.y)+band(edge.x,.013,.002,aa.x));
                float diamond=abs(fract(uv.x/.025)-.5)*.025+abs(d-.065);
                color=mix(color,flax,band(diamond,.010,.0019,max(aa.x,aa.y)));
            } else {
                vec2 p=uv+.00065*sin(uv.yx*24.)+.00026*cos(uv.yx*53.);
                float a=yarn(p.x,aa.x);
                float b=yarn(p.y,aa.y);
                color=mix(flax,dye,clamp(.65*(a+b)+a*b*.4,0.,1.));
                vec2 t=abs(fract(p/.154)-.5)*.154;
                float pin=max(band(t.x,.039,.0011,aa.x),band(t.y,.039,.0011,aa.y));
                color=mix(color,dark,.72*pin*(1.-smoothstep(.001,.006,max(aa.x,aa.y))));
                float hem=min(edge.x,edge.y);
                float f=max(aa.x,aa.y);
                color=mix(color,dye,.78*band(hem,.043,.012,f)+.58*band(hem,.067,.002,f));
                color*=1.-.11*band(hem,.013,.002,f);
                // Fold lines left by storage in the cupboard.
                vec2 crease=abs(fract(uv/vec2(.46,.305))-.5);
                color*=1.-.048*exp(-min(crease.x,crease.y)*95.);
            }
            ALBEDO=color*(.90+.06*grain.x+.06*grain.y+.025*sin(uv.x*113.+uv.y*5.));
            ROUGHNESS=.96;
            SPECULAR=.11;
        }
        """;

    public static void Install(Node3D zone)
    {
        var cloth=zone.GetNode<MeshInstance3D>("TeaTablecloth");
        var shader=new Shader { Code=Weave };
        ShaderMaterial Fabric(bool towel, Vector2 extent)
        {
            var fabric=new ShaderMaterial { Shader=shader };
            fabric.SetShaderParameter("extent",extent);
            fabric.SetShaderParameter("towel",towel);
            return fabric;
        }
        var extent=cloth.Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        cloth.MaterialOverride=Fabric(false,new(extent.Max(p=>p.X),extent.Max(p=>p.Y)));

        var rack=new Node3D { Name="Tastymal", Position=new(1.67f,.841f,-2.31f) };
        zone.AddChild(rack);
        var oak=new StandardMaterial3D { AlbedoColor=new("815034"), Roughness=.68f };
        var brass=new StandardMaterial3D { AlbedoColor=new("91734a"), Metallic=.65f, Roughness=.49f };
        RuralPropGeometry.Tube(rack,"Rail",new(0,0,-.196f),new(0,0,.196f),.012f,oak);
        foreach (var side in new[]{-1,1})
        {
            // The bracket hooks over the edge rather than piercing the hanging cloth.
            var z=.18f*side;
            RuralPropGeometry.Tube(rack,"Hook",new(0,0,z),new(-.03f,.061f,z),.006f,brass);
            RuralPropGeometry.Tube(rack,"Clip",new(-.03f,.061f,z),new(-.108f,.061f,z),.006f,brass);
        }
        using var s=new SurfaceTool();
        s.Begin(Mesh.PrimitiveType.Triangles);
        const int nx=48,ny=48;
        void V(int i,int j)
        {
            float u=i/(float)nx, z=.30f*(u-.5f);
            float run=j<=20 ? .29f*j/20 : j<=28 ? .29f+(j-20)*.0063f : .3404f+(j-28)*.021f;
            float a=Math.Clamp((run-.29f)/.0504f,0,1)*Mathf.Pi;
            float drop=Math.Max(0,Math.Max(.29f-run,run-.3404f));
            var fold=.012f*Mathf.Sin(22*u+drop*2)+.005f*Mathf.Sin(40*u-drop*5);
            float x=-.016f*Mathf.Cos(a)+drop*(j>28?.05f:.01f)+fold*Mathf.Min(1,drop*7);
            float y=.016f*Mathf.Sin(a)-drop+.013f*drop*Mathf.Sin(u*13);
            s.SetUV(new(.30f*u,run)); s.AddVertex(new(x,y,z+drop*.035f));
        }
        for(int j=0;j<ny;j++) for(int i=0;i<nx;i++)
        {
            V(i,j);V(i+1,j);V(i,j+1);V(i,j+1);V(i+1,j);V(i+1,j+1);
        }
        s.Index(); s.GenerateNormals();
        RuralPropGeometry.Part(rack,"Towel",s.Commit(),Vector3.Zero,Fabric(true,new(.30f,.7604f)));
    }
}
