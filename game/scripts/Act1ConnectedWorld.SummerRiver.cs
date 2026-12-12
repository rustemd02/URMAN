using Godot;
using System.Collections.Generic;
using Field = Urman.Experiments.AgentBAct1.AgentBAct1HeightField;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private void AddSummerRiver(Node3D gorge)
    {
        foreach (var child in gorge.GetChildren())
            if (child is Node3D stream && (stream.Name.ToString().StartsWith("GorgeStream")
                || stream.Name.ToString().StartsWith("GorgeRock_")))
                stream.Hide();

        // Both outer rims rise. Build upstream from the common low point, keeping
        // the cross sections level and the current downhill over terrain noise.
        var mouth = Mathf.Round(RavineCentreX(GorgeCentreZ(50)));
        var water = new ShaderMaterial { Shader = new Shader { Code = RapidsShader } };
        var stone = PainterlyMaterialLibrary.ForColor("756c5b", "stone");
        var plants = new List<Transform3D>();
        using var bank = new SurfaceTool();
        bank.Begin(Mesh.PrimitiveType.Triangles);
        using var shape = GorgeRockMesh(47);
        using var rocks = new SurfaceTool();
        rocks.Begin(Mesh.PrimitiveType.Triangles);
        foreach (int side in new[] { -1, 1 })
        {
            const int across = 40;
            var rows = (int)Mathf.Abs((side < 0 ? Field.MinX : Field.MaxX) - mouth) * 3;
            var level = new float[rows + 1];
            float X(int i) => mouth + side * i / 3f;
            for (int i = 0; i <= rows; i++)
            {
                var x = X(i);
                var bed = Field.CollisionGround(x, GorgeCentreZ(x));
                level[i] = Mathf.Max(bed + .88f, i == 0 ? bed : level[i-1] + .002f);
            }

            foreach (int hand in new[] { -1, 1 })
                BuildSummerBank(bank, rocks, shape, plants, level, mouth, side, hand);

            // In flow coordinates the upstream distance is negative on both arms.
            var shoals = new List<Vector2>();
            var rng = new System.Random(179 + side);
            for (int i = 14; i < rows - 6; i += rng.Next(24, 49))
            {
                float offset = rng.NextSingle() * 4.4f - 2.2f;
                for (int k = -1; k <= 1; k++)
                {
                    int row = i + rng.Next(-4, 5);
                    float x = X(row), lateral = offset + k * 1.34f;
                    float z = GorgeCentreZ(x) + lateral;
                    var bed = Field.CollisionGround(x, z);
                    float radius = .56f + rng.NextSingle() * .54f;
                    float height = Mathf.Max(.48f, level[row] - bed + (k == 0 ? .65f : .32f));
                    var scale = new Vector3(radius * 1.18f, height * .78f, radius);
                    var basis = new Basis(Vector3.Up, x) * Basis.FromScale(scale);
                    rocks.AppendFrom(shape, 0, new Transform3D(basis, new(x, bed + height * .28f, z)));
                    shoals.Add(new(-row / 3f, lateral));
                    if (k == 0 && Mathf.Abs(x - SuspensionBridgeX) < 25)
                        AddRiverSpray(gorge, new(x + side * radius * .85f, level[row], z), -side);
                }
            }

            using var sheet = new SurfaceTool();
            sheet.Begin(Mesh.PrimitiveType.Triangles);
            var trails = new List<(float Offset, float Width, float Weight)>();
            for (int i = 0; i <= rows; i++)
            {
                float x = X(i), z = GorgeCentreZ(x);
                // Longitudinal wake and bank profiles are shared by all 41 vertices.
                trails.Clear();
                float u = -i / 3f;
                foreach (var rock in shoals)
                {
                    float d = u - rock.X;
                    if (d < -1.6f || d > 6) continue;
                    float trail = Mathf.SmoothStep(-1.6f, -.55f, d) * (1 - Mathf.SmoothStep(.3f, 6, d));
                    trails.Add((rock.Y, .94f + .18f * Mathf.Max(0, d), trail));
                }
                float left = BankToe(x, -1), right = BankToe(x, 1);
                for (int j = 0; j <= across; j++)
                {
                    float lateral = side * (j - across / 2) * .32f;
                    var uv = new Vector2(u, lateral);
                    float wake = 0;
                    foreach (var trail in trails)
                        wake = Mathf.Max(wake, trail.Weight * (1 - Mathf.SmoothStep(.25f, trail.Width, Mathf.Abs(lateral - trail.Offset))));
                    float toe = lateral < 0 ? left : right;
                    float shore = Mathf.SmoothStep(toe - .68f, toe + .4f, Mathf.Abs(lateral));
                    sheet.SetColor(new Color(wake, Mathf.Abs(lateral) / 6.4f, shore, side > 0 ? 1f : 0f));
                    sheet.SetUV(uv);
                    sheet.SetNormal(Vector3.Up);
                    sheet.AddVertex(new(x, level[i], z + lateral));
                    if (i == 0 || j == 0) continue;
                    int b = i * (across + 1) + j, a = b - across - 1;
                    sheet.AddIndex(a - 1); sheet.AddIndex(a); sheet.AddIndex(b);
                    sheet.AddIndex(a - 1); sheet.AddIndex(b); sheet.AddIndex(b - 1);
                }
            }
            gorge.AddChild(new MeshInstance3D {
                Name = side < 0 ? "WestRapids" : "EastRapids", Mesh = sheet.Commit(), MaterialOverride = water,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = .4f
            });
        }
        bank.GenerateNormals();
        var soil = new ShaderMaterial { Shader = new Shader { Code = BankShader } };
        soil.SetShaderParameter("earth", GD.Load<Texture2D>("res://assets/textures/painterly/damp_earth_v5_albedo.png"));
        var ferns = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = Meadow(fern: true), InstanceCount = plants.Count };
        for (int i = 0; i < plants.Count; i++) ferns.SetInstanceTransform(i, plants[i]);
        gorge.AddChild(new MultiMeshInstance3D { Name = "BankFerns", Multimesh = ferns,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        gorge.AddChild(new MeshInstance3D { Name = "SummerShingle", Mesh = bank.Commit(),
            MaterialOverride = soil });
        gorge.AddChild(new MeshInstance3D { Name = "WetBoulders", Mesh = rocks.Commit(), MaterialOverride = stone });
        if (DisplayServer.GetName() != "headless") gorge.AddChild(new RiverRush { World = this });
    }

    private static float BankToe(float x, float hand) =>
        3.38f + .56f * Mathf.Sin(.23f*x + hand*1.6f) + .28f * Mathf.Cos(.79f*x - hand)
        + .14f * Mathf.Sin(2.42f*x + hand);

    private static void BuildSummerBank(SurfaceTool bank, SurfaceTool rocks, Mesh shape,
        List<Transform3D> plants, float[] level, float mouth, int side, int hand)
    {
        var random = new System.Random(843 + 19 * side + hand);
        // Independent streams keep plant density from rearranging the rocks.
        var foliage = new System.Random(5217 + side * 197 + hand * 41);
        // Cross sections follow the channel, with a low gravel shelf, a cut
        // face and a buried seam beneath the unmodified grass at the rim.
        Vector3[] last = new Vector3[8], row = new Vector3[8];
        void Vertex(Vector3 p)
        {
            float distance = (p.Z - GorgeCentreZ(p.X)) * hand;
            int index = Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(p.X - mouth) * 3), 0, level.Length - 1);
            bank.SetUV(new(p.X, p.Y + distance*.4f));
            bank.SetUV2(new(p.Y - level[index], distance));
            bank.AddVertex(p);
        }
        for (int i = 0; i < level.Length; i++)
        {
            float x = mouth + side*i/3f, z = GorgeCentreZ(x), toe = BankToe(x, hand);
            float shelf = .45f + .23f * Mathf.Sin(x * .74f + hand) + .11f * Mathf.Cos(x*2.7f);
            float lip = 6.74f + .5f * Mathf.Sin(x*.37f + hand);
            float rise = Field.CollisionGround(x, z + hand*7.9f) - level[i];
            Vector3 At(float d, float h) => new(x, level[i] + h, z + hand*d);
            row[0] = At(toe - .48f, -.75f);
            row[1] = At(toe + .17f, .14f);
            row[2] = At(toe + .63f, shelf);
            row[3] = At(toe + 1.12f, shelf + .53f);
            row[4] = At(4.96f + .32f * Mathf.Sin(x + hand), rise*.37f);
            row[5] = At(5.47f + .29f * Mathf.Sin(x*.61f + hand), rise*.61f);
            row[6] = At(lip, rise*.92f);
            row[7] = At(7.92f, rise - .52f);
            // Leave the tributary mouth open.
            if (hand > 0 && i < 15) continue;
            if (i > (hand > 0 ? 15 : 0))
            {
                for (int j = 1; j < row.Length; j++)
                {
                    var a = last[j-1]; var b = last[j]; var c = row[j]; var d = row[j-1];
                    if (side * hand < 0) (b,d) = (d,b);
                    Vertex(a); Vertex(d); Vertex(c);
                    Vertex(a); Vertex(c); Vertex(b);
                }
            }
            float patch = Mathf.Sin(x*.57f + hand) + .66f*Mathf.Cos(x*1.35f - hand);
            // Choose pockets on the actual bank triangles. Keep bare gaps at
            // the mouth and on the steep exposed faces between ledges.
            if (i > (hand > 0 ? 15 : 0) && Mathf.Abs(x - SuspensionBridgeX) > 1.8f)
            {
                for (int k = 0; k < 2; k++)
                {
                    int band = k == 0 ? 2 : foliage.NextSingle() < .78f ? 6 : 5;
                    float clump = Mathf.Sin(.81f*x + 2.4f*band + hand)
                        + .59f*Mathf.Cos(1.63f*x - band*hand) + .27f*patch;
                    if (clump < -.36f || foliage.NextSingle() > .47f + .3f*clump) continue;
                    var a = last[band]; var c = row[band+1];
                    var b = last[band+1]; var d = row[band];
                    var first = (b-a).Cross(c-a);
                    var second = (c-a).Cross(d-a);
                    bool upper = foliage.NextSingle() * (Mathf.Abs(first.Y) + Mathf.Abs(second.Y)) < Mathf.Abs(first.Y);
                    var normal = (upper ? first : second).Normalized();
                    if (band != 6 && Mathf.Abs(normal.Y) < .44f) continue;
                    float u = foliage.NextSingle(), v = foliage.NextSingle();
                    if (u+v > 1f) { u = 1f-u; v = 1f-v; }
                    var root = a + (c-a)*u + ((upper ? b : d)-a)*v;
                    // The last bank strip is buried under the grass to seal
                    // the join. Keep roots on whichever surface is visible.
                    var terrainY = Field.CollisionGround(root.X, root.Z);
                    root.Y = Mathf.Max(terrainY, root.Y);
                    float scale = .79f + foliage.NextSingle() * .83f;
                    root.Y -= .035f * scale;
                    var spin = new Basis(Vector3.Up, foliage.NextSingle() * Mathf.Tau);
                    plants.Add(new Transform3D(spin * Basis.FromScale(new Vector3(scale,scale*1.11f,scale)), root));
                }
            }
            if (i % 3 == 0 && patch < .54f)
            {
                // Outcrops form low, broken shelves with smaller scree below.
                for (int k = 0; k < 5; k++)
                {
                    int j = k == 0 ? 3 : random.Next(0, 3);
                    float r = k == 0 ? .8f + .76f*random.NextSingle() : .11f + .39f*random.NextSingle();
                    var centre = row[j].Lerp(row[j+1], random.NextSingle());
                    centre.X += .25f * (random.NextSingle() - .5f);
                    centre.Z += hand*r*.14f;
                    var basis = new Basis(Vector3.Up, random.NextSingle()*.52f - .26f)
                        * Basis.FromScale(new Vector3(1.62f, .57f, 1f)*r);
                    rocks.AppendFrom(shape, 0, new Transform3D(basis, centre));
                }
            }
            (row,last) = (last,row);
        }
    }

    private static void AddRiverSpray(Node3D gorge, Vector3 at, int direction)
    {
        gorge.AddChild(new CpuParticles3D {
            Position = at, Amount = 64, Lifetime = .72, Direction = new(direction * .72f, 1, 0),
            Spread = 38, InitialVelocityMin = 2.1f, InitialVelocityMax = 4.8f,
            Gravity = new(0, -9.8f, 0), ScaleAmountMin = .35f, ScaleAmountMax = 1,
            Mesh = new SphereMesh { Radius = .042f, Height = .12f, RadialSegments = 5, Rings = 2,
                Material = new StandardMaterial3D { AlbedoColor = new Color("dcece2") } },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 38
        });
    }

    private const string RiverNoise = """
        float grain(vec2 p) {
            vec2 i = floor(p);
            vec2 f = smoothstep(vec2(0.), vec2(1.), fract(p));
            vec4 h = dot(i, vec2(1., 157.)) + vec4(0., 1., 157., 158.);
            h = fract(sin(h) * 43758.54);
            return mix(mix(h.x,h.y,f.x), mix(h.z,h.w,f.x), f.y);
        }
        """;

    private const string BankShader = """
        shader_type spatial;
        render_mode cull_disabled;
        uniform sampler2D earth : source_color, repeat_enable, filter_linear_mipmap;
        """ + RiverNoise + """
        void fragment() {
            float h = UV2.x;
            float blotch = grain(UV * .51);
            float grains = grain(UV * 19.7 + blotch * 1.3);
            float grit = grain(UV * 5.3);
            float layer = grain(vec2(UV.x * .37, UV.y * 3.2 + blotch * 2. + grit*.3));
            vec3 soil = mix(vec3(.073,.045,.026),vec3(.29,.194,.113),layer);
            float moss = smoothstep(.49,.74,blotch*.74 + grit*.23 + .035*h);
            vec3 green = mix(vec3(.051,.086,.025),vec3(.22,.28,.067),grit);
            float turf = smoothstep(5.5,7.3,UV2.y + blotch + .42*grit);
            vec3 pigment = mix(soil,green,max(moss,turf));
            float damp = smoothstep(.04,1.3,h + grit*.21);
            vec3 detail = texture(earth, UV*.38).rgb;
            float close = 1. - smoothstep(.02,.10,max(length(dFdx(UV)),length(dFdy(UV))));
            pigment *= 1. + (grains-.5)*.4*close;
            ALBEDO = pigment * (.56 + detail * 2.6) * mix(.39,1.,damp);
            ROUGHNESS = mix(.36,.93,damp);
            SPECULAR = .16;
        }
        """;

    private const string RapidsShader = """
        shader_type spatial;
        render_mode cull_disabled;
        """ + RiverNoise + """
        varying vec2 wave_slope;
        void vertex() {
            float warp = grain(UV * vec2(.63, .82) - vec2(TIME, 0.));
            float a = UV.x * 3.1 + 4. * warp + sin(UV.y * 3.) - TIME * 7.;
            float b = UV.x * 5.2 - UV.y * 2.4 - TIME * 10.;
            wave_slope = vec2(3.1*cos(a) + 2.704*cos(b), 3.*cos(UV.y*3.)*cos(a) - 1.248*cos(b))
                * (.034 + .125 * COLOR.r);
            VERTEX.y += (sin(a) + .52 * sin(b)) * (.034 + .125 * COLOR.r)
                + COLOR.r * .15 * warp;
        }
        void fragment() {
            float wake = COLOR.r;
            vec2 p = UV - vec2(TIME * 2.75, 0.);
            p.y += .26 * sin(p.x * 1.7 + UV.y * 2.) + wake * .31 * sin(UV.x * 4. + TIME * 3.);
            float swell = grain(p * vec2(.94, 2.3));
            float froth = grain((p + vec2(TIME * .65, swell * .38)) * vec2(3.4, 7.));
            float bubbles = grain((p + vec2(froth * .14, swell * .08)) * vec2(10., 17.));
            float crest = .46 * swell + .34 * froth + .20 * bubbles;
            float lace = 1. - smoothstep(.015,.095,abs(froth - .51));
            float boil = grain(UV * vec2(2.,2.8) - vec2(TIME*3., sin(TIME + UV.x)));
            float foam = smoothstep(.66, .845, crest + (.35 + .26*boil) * wake + .24 * COLOR.b + .11 * lace);
            vec3 deep = mix(vec3(.012,.065,.067), vec3(.092,.21,.157), COLOR.g);
            ALBEDO = mix(deep + vec3(.07,.135,.13) * crest, vec3(.82,.93,.87) * (.71 + .29*bubbles), foam);
            // Both arms use increasing U downstream. Rotate the ripples with
            // the flow, then transform to view space only for lighting.
            vec2 slope = wave_slope + vec2(froth - .5, swell - .5) * (.17 + .23*wake);
            slope *= COLOR.a * 2. - 1.;
            vec3 normal_world = normalize(vec3(slope.x, 1., -slope.y));
            NORMAL = mat3(VIEW_MATRIX) * normal_world;
            ROUGHNESS = mix(.105 + .18*wake + .07*swell, .8, foam);
            SPECULAR = mix(.38, .12, foam);
        }
        """;
}
