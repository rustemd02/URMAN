using Godot;
using Field = Urman.Experiments.AgentBAct1.AgentBAct1HeightField;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private void AddSummerRiver(Node3D gorge)
    {
        foreach (var child in gorge.GetChildren())
            if (child is Node3D stream && stream.Name.ToString().StartsWith("GorgeStream"))
                stream.Hide();

        // Both outer rims rise. Build upstream from the common low point, keeping
        // the cross sections level and the current downhill over terrain noise.
        var mouth = Mathf.Round(RavineCentreX(GorgeCentreZ(50)));
        var water = new ShaderMaterial { Shader = new Shader { Code = RapidsShader } };
        var stone = new StandardMaterial3D { AlbedoColor = new Color("47483f"), Roughness = .31f };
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

            // In flow coordinates the upstream distance is negative on both arms.
            var shoals = new System.Collections.Generic.List<Vector2>();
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
                    float radius = .52f + rng.NextSingle() * .52f;
                    float height = Mathf.Max(.48f, level[row] - bed + .32f);
                    var scale = new Vector3(radius * 1.18f, height * .78f, radius);
                    var basis = new Basis(Vector3.Up, x) * Basis.FromScale(scale);
                    rocks.AppendFrom(shape, 0, new Transform3D(basis, new(x, bed + height * .28f, z)));
                    shoals.Add(new(-row / 3f, lateral));
                    if (k == 0 && Mathf.Abs(x - SuspensionBridgeX) < 25)
                        AddRiverSpray(gorge, new(x + side * radius, level[row], z), -side);
                }
            }

            using var sheet = new SurfaceTool();
            sheet.Begin(Mesh.PrimitiveType.Triangles);
            for (int i = 0; i <= rows; i++)
            {
                float x = X(i), z = GorgeCentreZ(x);
                for (int j = 0; j <= across; j++)
                {
                    float lateral = side * (j - across / 2) * .32f;
                    var uv = new Vector2(-i / 3f, lateral);
                    float wake = 0;
                    foreach (var rock in shoals)
                    {
                        var d = uv - rock;
                        if (d.X < -1.6f || d.X > 6) continue;
                        float width = .94f + .18f * Mathf.Max(0, d.X);
                        float trail = Mathf.SmoothStep(-1.6f, -.55f, d.X) * (1 - Mathf.SmoothStep(.3f, 6, d.X));
                        wake = Mathf.Max(wake, trail * (1 - Mathf.SmoothStep(.25f, width, Mathf.Abs(d.Y))));
                    }
                    sheet.SetColor(new Color(wake, Mathf.Abs(lateral) / 6.4f, 0));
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
        gorge.AddChild(new MeshInstance3D { Name = "WetBoulders", Mesh = rocks.Commit(), MaterialOverride = stone });
        if (DisplayServer.GetName() != "headless") gorge.AddChild(new RiverRush { World = this });
    }

    private static void AddRiverSpray(Node3D gorge, Vector3 at, int direction)
    {
        gorge.AddChild(new CpuParticles3D {
            Position = at, Amount = 32, Lifetime = .62, Direction = new(direction * .72f, 1, 0),
            Spread = 38, InitialVelocityMin = 2.1f, InitialVelocityMax = 4.1f,
            Gravity = new(0, -9.8f, 0), ScaleAmountMin = .35f, ScaleAmountMax = 1,
            Mesh = new SphereMesh { Radius = .042f, Height = .12f, RadialSegments = 5, Rings = 2,
                Material = new StandardMaterial3D { AlbedoColor = new Color("dcece2") } },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 38
        });
    }

    private const string RapidsShader = """
        shader_type spatial;
        render_mode cull_disabled;
        float grain(vec2 p) {
            vec2 i = floor(p);
            vec2 f = smoothstep(vec2(0.), vec2(1.), fract(p));
            vec4 h = dot(i, vec2(1., 157.)) + vec4(0., 1., 157., 158.);
            h = fract(sin(h) * 43758.54);
            return mix(mix(h.x,h.y,f.x), mix(h.z,h.w,f.x), f.y);
        }
        void vertex() {
            float a = UV.x * 4.3 + sin(UV.y * 3.) - TIME * 9.;
            float b = UV.x * 6.7 - UV.y * 2.4 - TIME * 12.;
            VERTEX.y += (sin(a) + .52 * sin(b)) * (.043 + .116 * COLOR.r);
        }
        void fragment() {
            float wake = COLOR.r;
            vec2 p = UV - vec2(TIME * 2.35, 0.);
            p.y += .16 * sin(p.x * 1.7 + UV.y * 2.) + wake * .22 * sin(UV.x * 4. + TIME * 3.);
            float swell = grain(p * vec2(1.7, 2.8));
            float froth = grain((p + vec2(TIME * .46, swell * .24)) * vec2(4., 8.));
            float bubbles = grain(p * vec2(11., 16.));
            float crest = .52 * swell + .31 * froth + .17 * bubbles;
            float foam = smoothstep(.69, .86, crest + .41 * wake + .09 * COLOR.g);
            vec3 deep = mix(vec3(.019,.074,.072), vec3(.105,.235,.198), COLOR.g);
            ALBEDO = mix(deep + vec3(.09,.15,.15) * crest, vec3(.72,.84,.79) * (.72 + .28*bubbles), foam);
            ROUGHNESS = mix(.19, .74, foam);
            vec3 slope = cross(dFdx(VERTEX), dFdy(VERTEX));
            NORMAL = normalize(faceforward(normalize(slope), -VIEW, normalize(slope))
                + vec3(froth - .5, swell - .5, 0.) * .38);
        }
        """;
}
