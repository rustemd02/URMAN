using Godot;

namespace Urman.Godot;

public static partial class StyleBenchmarkInteriorFactory
{
    // Keep the stove, cupboard, stair flights, PC and all saved room coordinates
    // fixed. A hanging screen under the three collar beams breaks the largest
    // open floor into a warm sleeping bay and a quieter storage / TV room.
    private static void FitBabaiSoftRooms(Node3D interior)
    {
        const float loft = 5.60f;
        const float railHeight = 2.37f;
        const float divide = .98f;
        var root = new Node3D { Name = "LoftSleepingBay", Position = new(divide, loft, 0) };
        interior.AddChild(root);
        var timber = PainterlyMaterialLibrary.ForColor("65472e", "wood_prop", sheltered:true);
        var iron = PainterlyMaterialLibrary.ForColor("493c33", "iron", sheltered:true);
        var rail = new Vector3(0, railHeight, 0);
        RuralPropGeometry.Tube(root, "BirchRail", rail+Vector3.Back*BabaiHousePlan.Back,
            rail+Vector3.Back*BabaiHousePlan.Front, .025f, timber, 12);
        // The beam underside is 2.40 m above the finished floor. Saddles
        // close the remaining gap and keep the rail clear of the pendant.
        foreach (float z in new[] { -5f, -2f, 1.4f })
            RuralPropGeometry.Block(root, "RailSaddle", new(.078f,.070f,.046f),
                new(0,2.365f,z), iron,.005f);
        var ticking = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_disabled, specular_disabled;
            uniform bool hanging = true;
            uniform sampler2D fibres : source_color, repeat_enable, filter_linear_mipmap;
            void vertex() {
                if (hanging) {
                    // UV2 holds the centre and half-width of the pair. Both
                    // leaves gather along the pole as the walker approaches.
                    // The hanging cloth can never trap an old save or camera.
                    vec3 eye = transpose(mat3(MODEL_MATRIX)) *
                        (CAMERA_POSITION_WORLD - MODEL_MATRIX[3].xyz);
                    float across = abs(eye.x - UV2.x);
                    float near_panel = 1.0 - smoothstep(UV2.y,UV2.y+.49,across);
                    float pull = near_panel * (1.0-smoothstep(.33,1.52,abs(eye.z)));
                    pull *= smoothstep(-2.6,-1.9,eye.y) * (1.0-smoothstep(.1,.7,eye.y));
                    float side = sign(VERTEX.x-UV2.x);
                    // At either end draw both leaves away from that jamb.
                    // Otherwise the gathered cloth would cover a sidelong entry.
                    float edge = smoothstep(.47,.78,across/UV2.y);
                    side = mix(side,-sign(eye.x-UV2.x),edge);
                    VERTEX.x = mix(VERTEX.x, UV2.x + side*UV2.y, pull*.82);
                    VERTEX.z *= 1.0 + pull*.24;
                }
            }
            void fragment() {
                // Warm flax, worn madder bands and fine contrasting picks.
                float h = UV.y;
                float aa = max(fwidth(h),.0008);
                float border = 1.0-smoothstep(.038,.038+aa,abs(h-.117));
                float thread = 1.0-smoothstep(.004,.004+aa,abs(abs(h-.117)-.060));
                float hem = 1.0-smoothstep(.010,.010+aa,abs(h-.019));
                float warp = sin(UV.x*510.)*sin(h*582.)*(1.-smoothstep(.002,.012,aa));
                vec3 flax = hanging ? vec3(.50,.364,.214) : vec3(.62,.49,.30);
                vec3 dye = mix(vec3(.24,.041,.021),vec3(.30,.078,.030),.5+.5*cos(h*990.));
                vec3 cloth = mix(flax,dye,max(hem,border));
                vec3 weave = texture(fibres,UV * vec2(.91,.67)).rgb;
                ALBEDO = mix(cloth,vec3(.035,.117,.102),thread) * (1.+.065*warp)
                    * (.74 + .51 * weave);
                ROUGHNESS = .96;
            }
            """ } };
        ticking.SetShaderParameter("fibres",GD.Load<Texture2D>(
            "res://assets/textures/painterly/urman_t04_v01_basecolor.png"));
        // Keep the central 2.6 m permanently open beside the guest runner.
        HangBabaiLinen(root, "LinenWest", new(0,railHeight,-5.375f), 4.12f, 2.27f,
            -90, ticking);
        HangBabaiLinen(root, "LinenEast", new(0,railHeight,1.375f), 4.12f, 2.27f,
            -90, ticking);

        // Only the rebuilt main branch has this return wall and casing.
        // Leave the actual 2.25 m opening clear under the short valance.
        if (interior.GetNodeOrNull<Node3D>("SeniHeader") is not null)
        {
            var centre = new Vector3(-2.76f,2.50f,1.405f);
            var fixedLinen = (ShaderMaterial)ticking.Duplicate();
            fixedLinen.SetShaderParameter("hanging",false);
            RuralPropGeometry.Tube(interior,"VestibuleRail",centre-Vector3.Right*.91f,
                centre+Vector3.Right*.91f,.018f,timber,10);
            foreach (float sign in new[] {-1f,1f})
                RuralPropGeometry.Block(interior,"RailEnd",new(.044f,.053f,.098f),
                    centre + new Vector3(sign*.888f,0,-.026f),iron,.005f);
            HangBabaiLinen(interior,"VestibuleLinen",centre,1.73f,.211f,0,fixedLinen);
        }
    }

    private static void HangBabaiLinen(Node3D parent, string name, Vector3 rail, float width,
        float length, float yaw, ShaderMaterial material)
    {
        var folds = Mathf.RoundToInt(width/.40f);
        int cols = folds*8;
        const int rows = 9;
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var side in new[] { -1, 1 })
        {
            void Vertex(int i, int j)
            {
                float u=(float)i/cols,v=(float)j/rows;
                float wave = Mathf.Sin((u*folds + .084f*v + .023f*Mathf.Sin(11*u))*Mathf.Tau);
                float sag = .008f*v*wave + .009f*Mathf.Sin(Mathf.Pi*u);
                float x = side*Mathf.Lerp(.012f,width*.5f,u);
                tool.SetUV(new(x, length*(1-v)));
                tool.SetUV2(new(0,width*.5f));
                tool.AddVertex(new(x,-v*length-sag,wave*(.013f+.026f*v)));
            }
            for (int j=0;j<rows;j++)
            for (int i=0;i<cols;i++)
            {
                int a=side>0?i:i+1,b=side>0?i+1:i;
                Vertex(a,j); Vertex(b,j); Vertex(b,j+1);
                Vertex(a,j); Vertex(b,j+1); Vertex(a,j+1);
            }
        }
        tool.Index();
        tool.GenerateNormals();
        var panel = RuralPropGeometry.Part(parent,name,tool.Commit(),rail,material,new(0,yaw,0));
        panel.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        panel.VisibilityRangeEnd=34;
    }
}
