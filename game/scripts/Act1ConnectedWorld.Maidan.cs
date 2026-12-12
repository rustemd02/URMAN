using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private void DressMaidan(MeshInstance3D paving)
    {
        var square = paving.GetParent<Node3D>();
        if (VillageSeason.Autumn) BuildAutumnFair(square);
        var garden = square.GetNode<Node3D>("WinterCivicGarden");
        var finish = new ShaderMaterial { Shader = new Shader { Code = MaidanSurface } };
        finish.SetShaderParameter("centre", new Vector2(SquareRingCentre.X, SquareRingCentre.Z));
        finish.SetShaderParameter("winter", VillageSeason.Winter);
        finish.SetShaderParameter("autumn", VillageSeason.Autumn);
        finish.SetShaderParameter("stone", GD.Load<Texture2D>("res://assets/textures/realism_20260929/public_concrete_source_v1_basecolor.png"));
        paving.MaterialOverride = finish;

        // Keep the four real entrance bearings. Only the terrain-fitted skin
        // should render here; the old prop and ramp meshes intersect it.
        int axis = 0;
        foreach (var child in garden.GetChildren())
        {
            if (child is MeshInstance3D path && path.Name.ToString().EndsWith("ApproachPath"))
            {
                var vertices = path.Mesh.GetFaces();
                var mid = (vertices[0] + vertices[1]) * .5f;
                finish.SetShaderParameter("axis" + axis++, new Vector2(mid.X, mid.Z).Normalized());
            }
            var name = child.Name.ToString();
            if (name == "FestivalDeck" || name.StartsWith("PlatformStep") || name.EndsWith("PlatformRamp"))
            {
                garden.RemoveChild(child);
                child.Free();
                continue;
            }
            if (child is Node3D shrub && shrub.Name.ToString().StartsWith("WinterSpirea"))
                DressSpirea(shrub);
        }
        if (VillageSeason.Summer && !VillageSeason.Cozy) return;
        var lights = new WinterLightCell();
        void Trim(string name, float span, float y, float z, uint seed)
        {
            var house = square.GetNode<Node3D>(name);
            var front = house.GlobalBasis.Z.Normalized();
            for (int side = -1; side <= 1; side += 2)
                lights.Festoon(house.ToGlobal(new(side * 1.94f, y, z)),
                    house.ToGlobal(new(side * span, y, z)), front, seed);
        }
        Trim("OldSchool", 9.9f, 3.45f, 5.5f, 2);
        Trim("HouseOfCulture", 7.9f, 4.25f, 6f, 5);
        Trim("PostOffice", 4.42f, 3.16f, 3.5f, 3);
        var root = new Node3D { Name = "MaidanLights" };
        square.AddChild(root);
        root.GlobalTransform = Transform3D.Identity;
        lights.Publish(root, new BoxMesh { Material = new ShaderMaterial { Shader = new Shader { Code = WinterFixtureShader } } },
            lights.Parts, "EaveLights");
        lights.Publish(root, new QuadMesh { Material = new ShaderMaterial { Shader = new Shader { Code = WinterHaloShader } } },
            lights.Halos, "EaveGlow");
    }

    private const string MaidanSurface = """
        shader_type spatial;
        uniform sampler2D stone : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
        uniform vec2 centre;
        uniform vec2 axis0;
        uniform vec2 axis1;
        uniform vec2 axis2;
        uniform vec2 axis3;
        uniform bool winter;
        uniform bool autumn;
        float lane(vec2 p, vec2 dir) {
            return length(p - dir * max(0.,dot(p,dir)));
        }
        void fragment() {
            vec2 p = UV * 4. - centre;

            float d = min(min(lane(p,axis0),lane(p,axis1)),min(lane(p,axis2),lane(p,axis3)));
            float grain = texture(stone,p*.42).r;
            float wash = texture(stone,p*.095+vec2(.3)).r;
            vec2 tile = p / .6;
            vec2 edge = abs(fract(tile)-.5);
            vec2 aa = clamp(fwidth(tile),vec2(.001),vec2(.18));
            vec2 joint = smoothstep(vec2(.489)-aa,vec2(.489)+aa,edge);
            float seam = max(joint.x,joint.y)*(1.-smoothstep(.055,.18,max(aa.x,aa.y)));
            float band = abs(d-.8);
            float border = 1.-smoothstep(.068,.086,band);
            float walk = 1.-smoothstep(.78,.83,d);
            float variation = fract(sin(dot(floor(tile),vec2(11.9,71.2)))*7462.);
            vec3 paving = mix(vec3(.29,.265,.225),vec3(.46,.395,.29),walk);
            paving = mix(paving,vec3(.255,.108,.061),border);
            paving *= (.66+.55*grain+.36*wash+.13*variation)*(1.-.33*seam);
            float wet = autumn ? smoothstep(.21,.48,wash+.16*grain)*(1.-.7*walk) : 0.;
            if (winter) {
                float drift = smoothstep(.55,1.58,d+wash*.9+grain*.32);
                vec3 snow = mix(vec3(.45,.54,.62),vec3(.86,.91,.96),drift);
                paving = mix(paving,snow*(.84+.27*grain+.18*wash),mix(.49,.99,drift));
            }
            ALBEDO = paving*(1.-.29*wet);
            ROUGHNESS = .87-.54*wet;
            SPECULAR = .22+.18*wet;
        }
        """;

    private static void DressSpirea(Node3D shrub)
    {
        using var s = new SurfaceTool();
        s.Begin(Mesh.PrimitiveType.Triangles);
        var random = new System.Random((int)(shrub.Position.X * 1031));
        float Rand() => (float)random.NextDouble();
        Vector3 Radial(float a) => new(Mathf.Cos(a), 0, Mathf.Sin(a));
        void Face(Vector3 a, Vector3 b, Vector3 c, Color tint)
        {
            s.SetColor(tint);
            s.AddVertex(a); s.AddVertex(b); s.AddVertex(c);
        }
        void Leaf(Vector3 origin, Vector3 length, float width, Color tint)
        {
            var side = length.Cross(Vector3.Up).Normalized() * width;
            var middle = origin + length * .53f;
            var ridge = middle + Vector3.Up * width * .38f;
            var end = origin + length;
            Face(origin, middle + side, ridge, tint);
            Face(ridge, middle + side, end, tint);
            Face(origin, ridge, middle - side, tint.Darkened(.13f));
            Face(ridge, end, middle - side, tint.Darkened(.13f));
        }

        if (VillageSeason.Winter)
        {
            // Wind-rounded snow pockets at the foot of the exposed shoots.
            for (int i = 0; i < 9; i++)
            {
                var centre = Radial(i * 2.4f) * (.28f * Rand());
                float radius = .14f + Rand() * .14f;
                Vector3 Point(int j, int k)
                {
                    float t = k * Mathf.Pi / 10;
                    return centre + Radial(j * Mathf.Tau / 12) * radius * Mathf.Cos(t)
                        + Vector3.Up * (radius * .85f * Mathf.Sin(t) - .025f);
                }
                for (int j = 0; j < 12; j++)
                for (int k = 0; k < 5; k++)
                {
                    var tint = new Color("b0c5d7").Lerp(new Color("fbfcff"), k / 4f);
                    Face(Point(j,k), Point(j+1,k), Point(j,k+1), tint);
                    if (k < 4) Face(Point(j,k+1), Point(j+1,k), Point(j+1,k+1), tint);
                }
            }
        }
        else
        {
            var autumn = VillageSeason.Autumn;
            var dark = new Color(autumn ? "9b3720" : "386127");
            var light = new Color(autumn ? "ffb42c" : "aaca53");
            for (int i = 0; i < 62; i++)
            {
                var dir = Radial(i * 2.4f);
                var extent = Mathf.Sqrt(Rand());
                var tip = dir * (.38f * extent) + Vector3.Up * (.62f - extent * extent * .32f + Rand() * .12f);
                var root = dir * (.09f * extent);
                Leaf(root, tip - root, .009f, dark);
                for (int j = 1; j <= 9; j++)
                {
                    var along = j * .1f;
                    var blade = Radial(j * 2.4f + i) * .112f + Vector3.Up * (Rand() * .095f - .025f);
                    Leaf(root.Lerp(tip, along), blade, .039f, dark.Lerp(light, along * Rand()));
                }
                if (autumn || i % 2 == 0) continue;
                var petals = new Color(i % 3 == 0 ? "fff6da" : "f68fa0");
                for (int j = 0; j < 15; j++)
                {
                    var v = Radial(j * 2.4f) * (.027f + Rand() * .043f);
                    Leaf(tip, v + Vector3.Up * (.075f - v.Length() * .74f), .019f, petals);
                }
            }
        }
        s.GenerateNormals();
        shrub.AddChild(new MeshInstance3D
        {
            Name = "SeasonCrown", Mesh = s.Commit(), VisibilityRangeEnd = 48,
            MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true,
                VertexColorIsSrgb = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = .89f }
        });
    }
}
