using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private static readonly Dictionary<string,StandardMaterial3D> PoliceFinishes=new();

    private static StandardMaterial3D PoliceMetricFinish(string file,string tint,Vector3 repeat,float roughness=.9f)
    {
        var key=file+":"+tint+":"+repeat;
        if(PoliceFinishes.TryGetValue(key,out var saved))return saved;
        var material=new StandardMaterial3D
        {
            AlbedoColor=Color.FromHtml(tint), Roughness=roughness, MetallicSpecular=.12f,
            Uv1Triplanar=true, Uv1WorldTriplanar=true, Uv1Scale=repeat,
            TextureFilter=BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        var path="res://assets/textures/"+file;
        material.AlbedoTexture=ResourceLoader.Load<Texture2D>(path)
            ??throw new InvalidOperationException("Police finish is missing: "+path);
        PoliceFinishes[key]=material;
        return material;
    }

    private static StandardMaterial3D PoliceExteriorBrickMaterial()=>PoliceMetricFinish(
        "realism_20260929/public_red_brick_source_v1_basecolor.png","c4b8a8",new(1,1.5f,1));

    // Staggered precast courses share one origin across wall sections.
    // The bakery still uses the original shared brick finish.
    private static ShaderMaterial DistrictConcrete(Node3D room)
    {
        var material = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            uniform mat4 to_room;
            uniform sampler2D patina : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
            varying vec3 wall;
            varying vec3 facing;
            void vertex() {
                mat4 local = to_room * MODEL_MATRIX;
                wall = (local * vec4(VERTEX, 1.0)).xyz;
                facing = mat3(local) * NORMAL;
            }
            void fragment() {
                vec2 uv = vec2(abs(facing.x) > abs(facing.z) ? wall.z : wall.x, wall.y);
                vec2 grid = uv / vec2(1.20, 0.60);
                vec2 aa = clamp(fwidth(grid) * 0.5, vec2(0.002), vec2(0.48));
                grid.x += mod(floor(grid.y), 2.0) * 0.5;
                vec2 gap = abs(fract(grid) - 0.5);
                vec2 edge = vec2(0.492, 0.485);
                vec2 inside = 1.0 - smoothstep(edge - aa, edge + aa, gap);
                float shade = fract(52.982 * fract(dot(floor(grid), vec2(0.06711, 0.00584))));
                float grain = texture(patina, uv * 0.34).r;
                float fade = smoothstep(0.08, 0.38, aa.y);
                float bond = mix(inside.x * inside.y, 0.955, fade);
                vec3 cement = mix(vec3(0.29,0.294,0.286), vec3(0.405,0.41,0.39), mix(shade,0.5,fade));
                float pores = texture(patina, uv * 2.4).r;
                float damp = smoothstep(0.0,0.55,wall.y + (grain - 0.5) * 0.35);
                ALBEDO = mix(vec3(0.125,0.128,0.12), cement, bond)
                    * (0.54 + 0.62 * grain + 0.22 * pores) * mix(0.63,1.0,damp);
                ROUGHNESS = 0.91;
            }
            """ } };
        material.SetShaderParameter("to_room", room.GlobalTransform.AffineInverse());
        material.SetShaderParameter("patina", ResourceLoader.Load<Texture2D>(
            "res://assets/textures/painterly/aged_plaster_v3_albedo.png"));
        return material;
    }

    // One timber and one stain for fitted furniture, trim and loose pieces.
    private static StandardMaterial3D DistrictWalnut(bool dark = false) =>
        RuralPropMaterials.Surface("wood", dark ? "936f52" : "c19b73");

    private static ShaderMaterial DistrictFloorFinish()
    {
        var finish = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            uniform sampler2D parquet : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
            uniform vec3 oak : source_color = vec3(0.61, 0.49, 0.36);
            void fragment() {
                vec3 sample_rgb = texture(parquet, UV / 1.85).rgb;
                float grain = dot(sample_rgb, vec3(0.30, 0.59, 0.11));
                // Retain the stave joints without the baked highlights in the source.
                ALBEDO = oak * (0.73 + 0.56 * smoothstep(0.02, 0.54, grain));
                ROUGHNESS = 0.68;
                SPECULAR = 0.19;
            }
            """ } };
        finish.SetShaderParameter("parquet", CivicSurfaceLibrary.Parquet().AlbedoTexture);
        return finish;
    }

    // Opt in only this new placement; existing houses and drivable vehicles keep their materials.
    private static void ApplyPoliceSurfaceMaterials(Node3D room)
    {
        // The rough concrete patina belongs outside. The rooms have washable
        // enamel below the chair rail and light matte emulsion above it.
        static StandardMaterial3D Paint(string color, float roughness) => new()
        {
            AlbedoColor = new Color(color), Roughness = roughness, MetallicSpecular = .14f
        };
        var upper = Paint("efe5cd", .92f);
        var ceiling = Paint("faf9f2", .97f);
        var rails = new List<Transform3D>();
        var wallPaint=new List<Transform3D>();var skirting=new List<Transform3D>();
        foreach(var mesh in room.FindChildren("*",nameof(MeshInstance3D),true,false).OfType<MeshInstance3D>())
        {
            if(mesh.MaterialOverride is ShaderMaterial painted)
            {
                if (painted.GetMeta("surface", "").AsString() == "plaster")
                    mesh.MaterialOverride = mesh.Name == "PoliceCeiling" ? ceiling : upper;
                else if (PoliceMappedMaterial(painted) is { } mapped) mesh.MaterialOverride = mapped;
                if(mesh.Visible&&mesh.Name.ToString().StartsWith("Police",StringComparison.Ordinal)
                    &&painted.GetMeta("surface","").AsString()=="plaster")
                {
                    if(mesh.Mesh is BoxMesh box&&mesh.GetParent()==room)
                    {
                        var bottom=mesh.Position.Y-box.Size.Y*.5f;var top=Math.Min(1.10f,mesh.Position.Y+box.Size.Y*.5f);
                        if(bottom<top&&bottom<.1f)
                        {
                            var size=new Vector3(box.Size.X+.004f,top-bottom,box.Size.Z+.004f);
                            wallPaint.Add(new Transform3D(Basis.Identity.Scaled(size),new(mesh.Position.X,(bottom+top)*.5f,mesh.Position.Z)));
                            size = new(box.Size.X + .033f, .046f, box.Size.Z + .033f);
                            rails.Add(new Transform3D(Basis.FromScale(size), new(mesh.Position.X, top - .023f, mesh.Position.Z)));
                            size=new(box.Size.X+.008f,.08f,box.Size.Z+.008f);
                            skirting.Add(new Transform3D(Basis.Identity.Scaled(size),new(mesh.Position.X,.04f,mesh.Position.Z)));
                        }
                    }
                }
            }
        }
        PolicePaintBatch(room, "PoliceLowerWallPaint", wallPaint, Paint("89866b", .74f));
        PolicePaintBatch(room, "DistrictChairRail", rails, DistrictWalnut());
        PolicePaintBatch(room, "PoliceSkirting", skirting, DistrictWalnut(true));
        BuildDistrictFacades(room);
    }

    private static void BuildDistrictFacades(Node3D room)
    {
        // Thin exterior finish follows the existing structural shell and its
        // exact openings; interior paint and every physical contact stay intact.
        var concrete = DistrictConcrete(room);
        void Face(string name,Vector3 size,Vector3 at)
        {
            var mesh=new MeshInstance3D {Name=name,Mesh=new BoxMesh {Size=size},Position=at,
                MaterialOverride=concrete};
            room.AddChild(mesh);
        }
        foreach(var sign in new[]{-1f,1f})
        {
            Face("PoliceCornerReturn"+sign,new(.127f,3,.024f),new(sign*5.9635f,1.5f,4.514f));
            Face("DistrictBlockSide"+sign,new(.024f,3,12.025f),new(sign*6.014f,1.5f,-1.5f));
        }
        Face("DistrictBlockRearLeft", new(1.7625f,3,.024f), new(-5.13125f,1.5f,-7.514f));
        Face("DistrictBlockRearRight", new(8.9625f,3,.024f), new(1.53125f,1.5f,-7.514f));
        Face("DistrictBlockRearSill", new(1.3f,1.1f,.024f), new(-3.6f,.55f,-7.514f));
        Face("DistrictBlockRearHeader", new(1.3f,.6f,.024f), new(-3.6f,2.7f,-7.514f));
        foreach(var mesh in room.GetChildren().OfType<MeshInstance3D>().ToArray())
        {
            var name=mesh.Name.ToString();
            if(mesh.Mesh is not BoxMesh box||!(name.StartsWith("PoliceFrontPier",StringComparison.Ordinal)
                ||name.StartsWith("PoliceWindowBelow",StringComparison.Ordinal)
                ||name.StartsWith("PoliceWindowAbove",StringComparison.Ordinal)||name=="PoliceDoorLintel"))continue;
            Face("DistrictBlock_"+name,new(box.Size.X,box.Size.Y,.024f),new(mesh.Position.X,mesh.Position.Y,4.514f));
        }
        if(room.GetNodeOrNull<MeshInstance3D>("Plinth") is { } plinth)
        {
            // The finish floor and the legacy foundation both ended at y=0.
            // Recess just the visible concrete, leaving both physical contacts intact.
            plinth.Position = plinth.Position with { Y = -plinth.GetAabb().Size.Y * .5f - .008f };
            plinth.MaterialOverride = RuralPropMaterials.Surface("concrete", "797d79");
        }
        if(room.GetNodeOrNull<MeshInstance3D>("NameBoard") is { } signBoard)
            signBoard.MaterialOverride=RuralPropMaterials.Surface("steel","234d75");
        if(room.GetNodeOrNull<MeshInstance3D>("Canopy") is { } canopy)
            canopy.MaterialOverride=RuralPropMaterials.Surface("steel","52626b");
        room.SetMeta("exteriorStyle","12 x 12 m precast concrete, low roof, sheet metal coping");
    }
    private static void PolicePaintBatch(Node3D room,string name,List<Transform3D> transforms,Material material)
    {
        var batch=new MultiMesh {TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,Mesh=new BoxMesh(),InstanceCount=transforms.Count};
        for(var i=0;i<transforms.Count;i++)batch.SetInstanceTransform(i,transforms[i]);
        room.AddChild(new MultiMeshInstance3D {Name=name,Multimesh=batch,MaterialOverride=material});
    }
    private static Material? PoliceMappedMaterial(ShaderMaterial source)
    {
        var kind=source.GetMeta("surface","").AsString();
        var tint=source.GetShaderParameter("base_color").AsColor().ToHtml(false);
        return kind switch
        {
            "metal"=>RuralPropMaterials.Surface("steel",tint),
            "rubber"=>RuralPropMaterials.Surface("rubber",tint),
            "paper"=>CivicSurfaceLibrary.Face("quest_papers_v2_atlas.png",2,2,3),
            "floor_institution"=>RuralPropMaterials.Surface("plywood","ac8963"),
            _=>null
        };
    }
}
