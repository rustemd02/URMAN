using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    internal static Mesh Meadow(bool forest = false)
    {
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        tool.SetMaterial(new StandardMaterial3D { CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            VertexColorUseAsAlbedo = true,
            AlbedoColor = forest ? new Color(VillageSeason.Autumn ? "b37435" : "879e47") : Colors.White, Roughness = .89f });
        for (int i = 0; i < 23; i++)
        {
            var outwards = new Vector3(Mathf.Cos(i * 2.4f), 0, Mathf.Sin(i * 2.4f));
            var right = outwards.Cross(Vector3.Up);
            var root = outwards * (.013f * (i % 11));
            var h = .12f + (i % 8) * .036f;
            tool.SetNormal((outwards + Vector3.Up).Normalized());
            tool.SetColor(new Color(.35f,.34f,.26f));
            tool.AddVertex(root + right * .017f);
            tool.AddVertex(root - right * .017f);
            tool.SetColor(new Color(1f,1f,.86f));
            tool.AddVertex(root + Vector3.Up * h + outwards * (.17f - .28f * h));
        }
        return tool.Commit();
    }

    private sealed class VillageCanopy
    {
        private readonly record struct Spray(Transform3D Pose, Color Tint);
        private sealed class Grove
        {
            public readonly List<Spray> Leaves = [];
            public readonly List<Spray> Verges = [];
            public readonly List<Spray> Saplings = [];
        }

        private readonly Dictionary<Vector2I, Grove> _groves = [];
        private readonly Dictionary<Mesh, Vector3[]> _tips = [];
        private readonly Color[] _tones = VillageSeason.Autumn
            ? [new("ee9326"), new("d75516"), new("daae24"), new("b73916"), new("f5bd38"), new("ae6820")]
            : [new("659638"), new("518134"), new("98ab41"), new("357653"), new("79a834"), new("788e30")];

        private Grove At(Vector3 p)
        {
            var cell = new Vector2I(Mathf.FloorToInt(p.X / 42), Mathf.FloorToInt(p.Z / 42));
            if (!_groves.TryGetValue(cell, out var grove)) _groves.Add(cell, grove = new Grove());
            return grove;
        }

        public void Plant(Mesh wood, Vector3 p, float height)
        {
            p.Y = AgentBAct1HeightField.CollisionGround(p.X, p.Z) - .035f;
            var scale = height / wood.GetAabb().Size.Y;
            var yaw = VegetationHash(p, 14f) * Mathf.Tau;
            var t = new Transform3D(new Basis(Vector3.Up, yaw).Scaled(Vector3.One * scale), p);
            At(p).Saplings.Add(new(t, Colors.White));
            Crown(wood, t, "WinterBirdCherry");
        }

        public void LeafTree(MeshInstance3D tree, string variant)
        {
            if (tree.Mesh is not { } mesh || variant.StartsWith("WinterSpruce", StringComparison.Ordinal)
                || variant.StartsWith("WinterPine", StringComparison.Ordinal)
                || variant.StartsWith("WinterDead", StringComparison.Ordinal)) return;
            Crown(mesh, tree.GlobalTransform, variant);
        }

        // Keep a branch end in each compass sector instead of centring every
        // crown on the vertical trunk axis. This preserves bent and leaning trees.
        private Vector3[] Tips(Mesh wood)
        {
            if (_tips.TryGetValue(wood, out var cached)) return cached;
            const int count = 7;
            var score = new float[count];
            var ends = new Vector3[count];
            var top = Vector3.Zero;
            var height = wood.GetAabb().Size.Y;
            for (int surface = 0; surface < wood.GetSurfaceCount(); surface++)
            {
                using var arrays = wood.SurfaceGetArrays(surface);
                foreach (var v in arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array())
                {
                    if (v.Y > top.Y) top = v;
                    if (v.Y < height * .44f || v.Y > height * .94f) continue;
                    var slot = Mathf.PosMod(Mathf.FloorToInt(Mathf.Atan2(v.X, v.Z) * count / Mathf.Tau), count);
                    var radial = Mathf.Sqrt(v.X * v.X + v.Z * v.Z) - .45f * Mathf.Abs(v.Y - height * .69f);
                    if (radial <= score[slot]) continue;
                    score[slot] = radial;
                    ends[slot] = v;
                }
            }
            return _tips[wood] = ends.Where(v => v.Y > 0).Append(top).ToArray();
        }

        private void Crown(Mesh wood, Transform3D t, string variant)
        {
            var p = t.Origin;
            var h = t.Basis.Y.Length() * wood.GetAabb().Size.Y;
            if (h < .34f) return;
            var birch = variant.StartsWith("WinterBirch", StringComparison.Ordinal);
            var willow = variant.StartsWith("WinterWillow", StringComparison.Ordinal);
            var cherry = variant.StartsWith("WinterBirdCherry", StringComparison.Ordinal);
            var phase = VegetationHash(p, 31);
            var tree = _tones[Math.Min(_tones.Length - 1, (int)(phase * _tones.Length))];
            if (VillageSeason.Autumn && birch) tree = tree.Lerp(new Color("ffce32"), .74f);
            if (VillageSeason.Autumn && cherry) tree = tree.Lerp(new Color("cf441d"), .47f);
            var tips = Tips(wood);
            var grove = At(p);
            for (int i = 0; i < tips.Length; i++)
            {
                var top = i == tips.Length - 1;
                var tip = t.Basis * tips[i];
                var centre = p + new Vector3(tip.X * .72f, tip.Y * (top ? .90f : 1f), tip.Z * .72f);
                var variation = VegetationHash(centre, 28);
                var width = h * (birch ? .35f : cherry ? .55f : .45f) * (.86f + variation * .26f);
                var depth = width * (.72f + phase * .24f);
                var rise = h * (willow ? .57f : birch ? .47f : .37f);
                var turn = new Basis(Vector3.Up, Mathf.Tau * variation);
                var pose = new Transform3D(turn * Basis.Identity.Scaled(new(width, rise, depth)), centre);
                var c = tree.Lerp(_tones[(i + 1) % _tones.Length], .13f);
                var colour = c.SrgbToLinear() * ((top ? 1.22f : .73f) + variation * .34f);
                colour.A = 1;
                grove.Leaves.Add(new(pose, colour));
            }
        }

        // A single small cutout shared by every branch. The mask encodes
        // interlocking leaflets, their midribs and alternating sunlit faces.
        private static Texture2D LeafSprayMask()
        {
            const int size = 160;
            var data = new byte[size * size * 2];
            var rng = new Random(1907);
            for (int twig = 0; twig < 45; twig++)
            {
                var angle = rng.NextSingle() * Mathf.Tau;
                var reach = .5f + rng.NextSingle() * .47f;
                var dir = Vector2.FromAngle(angle);
                var brightness = .54f + .29f * rng.NextSingle();
                for (int leaf = 0; leaf < 17; leaf++)
                {
                    int side = leaf % 2 == 0 ? 1 : -1;
                    var centre = Vector2.One * 80 + dir * (reach * (12 + leaf * 3.8f))
                        + dir.Orthogonal() * side * (3 + rng.NextSingle() * 6f);
                    var axis = dir.Rotated(-side * (.5f + .52f * rng.NextSingle()));
                    var radius = 4f + 4f * rng.NextSingle();
                    for (int y = -8; y <= 8; y++)
                    for (int x = -8; x <= 8; x++)
                    {
                        var v = new Vector2(x, y);
                        var u = v.Dot(axis) / radius;
                        var w = v.Cross(axis) / radius;
                        if (u * u + Mathf.Abs(w) * 1.95f > 1f) continue;
                        var px = (int)centre.X + x;
                        var py = (int)centre.Y + y;
                        if (px < 0 || px >= size || py < 0 || py >= size) continue;
                        var idx = 2 * (px + py * size);
                        data[idx] = (byte)(255 * (brightness + (w > 0 ? .10f : 0f) + u * .06f));
                        data[idx + 1] = 255;
                    }
                }
            }
            using var image = Image.CreateFromData(size, size, false, Image.Format.Rg8, data);
            image.GenerateMipmaps();
            return ImageTexture.CreateFromImage(image);
        }

        // A loose shell of inclined sprays has volume even from overhead.
        // Normals follow the crown, so neighbouring leaf cards share shading.
        private static Mesh LeafCluster()
        {
            var material = new ShaderMaterial { Shader = new Shader { Code = LeafShader } };
            material.SetShaderParameter("leaf_mask", LeafSprayMask());
            using var surface = new SurfaceTool();
            surface.Begin(Mesh.PrimitiveType.Triangles);
            surface.SetMaterial(material);
            for (int i = 0; i < 13; i++)
            {
                var y = (i + .5f) * (2f / 13) - 1;
                var radius = Mathf.Sqrt(1f - y * y);
                var direction = new Vector3(Mathf.Cos(i * 2.4f) * radius, y, Mathf.Sin(i * 2.4f) * radius);
                var tangent = Vector3.Up.Cross(direction).Normalized();
                var across = direction.Cross(tangent);
                void V(int a, int b)
                {
                    var p = direction * .30f + tangent * (.35f * a) + across * (.36f * b);
                    surface.SetNormal((p + Vector3.Up * .18f).Normalized());
                    surface.SetUV(new Vector2(a * .5f + .5f, b * .5f + .5f));
                    surface.AddVertex(p);
                }
                V(-1,-1); V(-1,1); V(1,1);
                V(-1,-1); V(1,1); V(1,-1);
            }
            return surface.Commit();
        }

        public void Verge(Vector3 gate, Vector3 inward, Vector3 along, float opening)
        {
            // Little tufts collect against fence posts and leave the gate clear.
            for (int i = 0; i < 28; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                var p = gate + along * (side * (opening + .25f + VegetationHash(gate, 51 + i) * 2.8f))
                    - inward * (.11f + VegetationHash(gate, 85 + i) * .45f);
                var road = AgentBAct1HeightField.RoadInfo(p.X, p.Z);
                if (road.Distance < road.HalfWidth + .18) continue;
                p.Y = AgentBAct1HeightField.CollisionGround(p.X, p.Z) - .025f;
                var seed = VegetationHash(p, 32);
                var size = .46f + VegetationHash(p, 17) * .81f;
                var t = new Transform3D(new Basis(Vector3.Up, seed * Mathf.Tau).Scaled(Vector3.One * size), p);
                var tint = VillageSeason.Autumn
                    ? new Color("85402a").Lerp(new Color("e4b450"), seed)
                    : new Color("405e2e").Lerp(new Color("abcd58"), seed);
                At(p).Verges.Add(new(t, tint));
            }
        }

        public void Publish(Node3D root, Mesh sapling)
        {
            var spray = LeafCluster();
            var meadow = Meadow();
            var bark = new StandardMaterial3D { AlbedoColor = new("624333"), Roughness = .88f };
            foreach (var (key, grove) in _groves)
            {
                void Batch(Mesh mesh, List<Spray> pieces, string kind, Material? material)
                {
                    if (pieces.Count == 0) return;
                    var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                        UseColors = true, Mesh = mesh, InstanceCount = pieces.Count };
                    for (int i = 0; i < pieces.Count; i++)
                    {
                        multi.SetInstanceTransform(i, pieces[i].Pose);
                        multi.SetInstanceColor(i, pieces[i].Tint);
                    }
                    root.AddChild(new MultiMeshInstance3D { Name = $"{kind}_{key.X}_{key.Y}",
                        Multimesh = multi, MaterialOverride = material, ExtraCullMargin = .25f,
                        VisibilityRangeEnd = mesh == meadow ? 42f : GraphicsQuality.Low ? 96f : 151f,
                        CastShadow = mesh == meadow || GraphicsQuality.Low ? GeometryInstance3D.ShadowCastingSetting.Off
                            : GeometryInstance3D.ShadowCastingSetting.On });
                }
                Batch(meadow, grove.Verges, "Meadow", null);
                Batch(spray, grove.Leaves, "Leaves", null);
                Batch(sapling, grove.Saplings, "FruitTrees", bark);
            }
        }

        private const string LeafShader = """
            shader_type spatial;
            render_mode cull_disabled, diffuse_lambert_wrap;
            uniform sampler2D leaf_mask : filter_linear_mipmap, repeat_disable;
            varying float lit;
            void vertex() {
                vec3 centre = MODEL_MATRIX[3].xyz;
                float gust = sin(dot(centre.xz, vec2(0.35, 0.21)) + TIME * 1.77 + VERTEX.y);
                VERTEX.xz += vec2(0.019, 0.009) * gust * (0.8 + VERTEX.y);
                lit = 0.72 + 0.63 * (VERTEX.y + 0.45);
            }
            void fragment() {
                vec2 leaflet = texture(leaf_mask, UV).rg;
                ALPHA = leaflet.g;
                ALPHA_SCISSOR_THRESHOLD = 0.41;
                ALBEDO = COLOR.rgb * lit * (0.35 + leaflet.r * 1.03);
                ROUGHNESS = 0.94;
                SPECULAR = 0.14;
                BACKLIGHT = ALBEDO * 0.39;
            }
            """;
    }
}
