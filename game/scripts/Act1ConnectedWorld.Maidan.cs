using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private void DressMaidan(MeshInstance3D paving)
    {
        var square = paving.GetParent<Node3D>();
        if (VillageSeason.Autumn) BuildAutumnFair(square);
        else PlantMaidan(square);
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
        Trim("OldSchool", 11.9f, 3.45f, 5.64f, 2);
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

    // Keep the square open through the middle. These four beds fit inside the
    // carriageway loop, behind the existing seats and clear of the porches.
    private void PlantMaidan(Node3D square)
    {
        var core = square.GetParent<Node3D>();
        var lamps = new WinterLightCell();
        var lighting = new Node3D { Name = "GardenLanterns" };
        square.AddChild(lighting);
        lighting.GlobalTransform = Transform3D.Identity;
        var edge = Mat("aca190", "stone_foundation");
        var earth = Mat("4b3828", "earth");
        var iron = RuralPropMaterials.Surface("steel","284642");
        var wood = RuralPropMaterials.Surface("plywood");
        var frost = Mat("e7eff5","snow_ground");
        var winter = VillageSeason.Winter;
        // All four beds are built together. The feeder roof is below the
        // building footprint threshold, so the same roofs cover every tree.
        var winterRoofs = winter ? AgentBAct1ExteriorLayer.BuildingRoofBounds(core) : null;

        void Bed(string name, float x, float z, float length, float height, bool west, bool feeder)
        {
            var bed = new StaticBody3D
            {
                Name = name, Position = new(x,AgentBAct1HeightField.CollisionGround(x,z)+.022f,z),
                RotationDegrees = new(0,west ? 90 : 0,0), CollisionLayer = 2, CollisionMask = 0
            };
            square.AddChild(bed);
            float half = length*.5f;
            void Contact(Vector3 p, Vector3 size) => bed.AddChild(new CollisionShape3D
                { Position = p, Shape = new BoxShape3D { Size = size } });
            void Part(string key, Vector3 size, Vector3 p, Material mat, float radius = .008f, float tilt = 0)
                => RuralPropGeometry.Block(bed,key,size,p,mat,radius,new(0,0,tilt));
            Contact(new(0,.044f,0),new(length,.31f,1.08f));
            Part("Soil",new(length-.20f,.30f,.88f),new(0,.014f,0),earth);
            for (int side = -1; side <= 1; side += 2)
            {
                Part("Headstone",new(.11f,.34f,.86f),new(side*(half-.055f),.03f,0),edge,.014f);
                for (int i=0; i<3; i++)
                    Part("Edging",new(length/3-.006f,.34f,.11f),new((i-1)*length/3,.03f,side*.485f),edge,.014f);
            }
            if (winter)
                Part("SnowCap",new(length-.028f,.16f,1.04f),new(0,.204f,0),frost,.075f);
            else
                PlantMaidanFlowers(bed,length,z < 48);
            // The main tree binding pass is already over at street-fit time.
            // Bind just this tree; the seasonal canopy pass still follows.
            float trunk = west ? 0 : .54f;
            var tree = AddAuthoredWinterTree(bed,"GardenBirch",new(trunk,0,0),height,"WinterBirch_1");
            BindAuthoredWinterTrees(core, tree, winterRoofs);
            if (tree.Visible) Contact(new(trunk,1.31f,0),new(.19f,2.4f,.19f));
            if (!west)
            {
                float post = -.91f;
                Contact(new(post,1.42f,0),new(.15f,2.65f,.15f));
                Part("Foot",new(.24f,.45f,.24f),new(post,.40f,0),iron,.035f);
                Part("Column",new(.104f,2.35f,.104f),new(post,1.76f,0),iron,.025f);
                Part("Cap",new(.155f,.07f,.155f),new(post,2.93f,0),iron,.02f);
                lamps.Lantern(lighting,bed.ToGlobal(new(post,2.72f,0)),Vector3.Left);
            }
            if (feeder)
            {
                const float at = .68f;
                Contact(new(at,.93f,0),new(.075f,1.6f,.075f));
                Part("FeederPost",new(.072f,1.39f,.072f),new(at,.83f,0),wood);
                Part("BirdTable",new(.44f,.039f,.34f),new(at,1.54f,0),wood);
                for (int side=-1;side<=1;side+=2)
                {
                    Part("Lip",new(.44f,.044f,.022f),new(at,1.575f,side*.159f),wood);
                    Part("GablePost",new(.025f,.38f,.025f),new(at,1.736f,side*.142f),wood);
                    Part("FeederRoof",new(.305f,.028f,.455f),new(at+side*.126f,1.854f,0),iron,.006f,-side*30);
                    if (winter) Part("RoofSnow",new(.304f,.046f,.46f),new(at+side*.143f,1.883f,0),frost,.018f,-side*30);
                }
            }
            BatchFairParts(bed);
        }
        Bed("ClubBirch",-17.97f,43.84f,1.92f,6.6f,true,true);
        Bed("SchoolBirch",-18.32f,50.23f,1.62f,5.4f,true,false);
        Bed("PostGarden",-11.66f,42.12f,3.15f,6.1f,false,false);
        Bed("StreetGarden",-11.46f,53.67f,3.05f,7.2f,false,false);
        lamps.Publish(lighting,new BoxMesh { Material = new ShaderMaterial { Shader = new Shader { Code = WinterFixtureShader } } },
            lamps.Parts,"LampFrames");
        lamps.Publish(lighting,new QuadMesh { Material = new ShaderMaterial { Shader = new Shader { Code = WinterHaloShader } } },
            lamps.Halos,"LampGlow");
    }

    private static void PlantMaidanFlowers(Node3D bed, float length, bool sunny)
    {
        // One two-sided mesh per bed, with low marigolds along the stone and
        // taller, pale flower heads through the middle.
        using var s = new SurfaceTool();
        s.Begin(Mesh.PrimitiveType.Triangles);
        var random = new System.Random((int)(bed.Position.Z*101));
        float Rand() => (float)random.NextDouble();
        Vector3 Dir(float angle) => new(Mathf.Cos(angle),0,Mathf.Sin(angle));
        void Triangle(Vector3 a,Vector3 b,Vector3 c,Color color)
        {
            s.SetColor(color);
            s.AddVertex(a); s.AddVertex(b); s.AddVertex(c);
        }
        var green = new Color("48722a");
        var gold = new Color("ffac25");
        for (int i=0;i<length*44;i++)
        {
            float z = (Rand()-.5f)*.81f;
            var root = new Vector3((Rand()-.5f)*(length-.27f),.156f,z);
            var head = root + Dir(i*2.4f)*.052f + Vector3.Up*(.24f+.23f*Rand()-.25f*Mathf.Abs(z));
            var leaf = green.Lerp(new Color("91ac3f"),Rand()*.72f);
            for (int j=0;j<7;j++)
            {
                var dir = Dir(i+j*2.4f);
                var a = root.Lerp(head,j*.10f);
                var b = a + dir*.132f + Vector3.Up*(.06f+.08f*Rand());
                var side = dir.Cross(Vector3.Up)*.04f;
                Triangle(a,(a+b)*.5f+side,b,leaf);
                Triangle(a,b,(a+b)*.5f-side,leaf.Darkened(.16f));
            }
            Triangle(root,head,root+Vector3.Right*.013f,green);
            Triangle(root,head,root+Vector3.Back*.013f,green);
            var petal = i%3==0 ? new Color("fff7de") : sunny ? new Color("f88420") : new Color("e26078");
            for (int j=0;j<9;j++)
            {
                var dir = Dir(j*Mathf.Tau/9);
                var tip = head+dir*.057f+Vector3.Up*(.005f+.027f*Rand());
                var side = dir.Cross(Vector3.Up)*.021f;
                Triangle(head,tip+side,tip-side,petal);
                Triangle(head+Vector3.Up*.021f,head+dir*.022f+side*.45f,head+dir*.022f-side*.45f,gold);
            }
        }
        s.GenerateNormals();
        bed.AddChild(new MeshInstance3D { Name="Flowers", Mesh=s.Commit(), VisibilityRangeEnd=42,
            MaterialOverride=new StandardMaterial3D { VertexColorUseAsAlbedo=true, VertexColorIsSrgb=true,
                CullMode=BaseMaterial3D.CullModeEnum.Disabled, Roughness=.91f } });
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
