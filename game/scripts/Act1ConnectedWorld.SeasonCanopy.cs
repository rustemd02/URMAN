using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Both maps use the same curled grass blades and wider, folded woodland leaves.
    // The roots are buried and stay pinned while gusts travel across cell boundaries.
    internal static Mesh Meadow(bool fern = false)
    {
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        var mat = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_disabled, diffuse_lambert_wrap;
            uniform vec3 green : source_color;
            uniform vec3 lime : source_color;
            varying vec3 tint;
            void vertex() {
                vec2 patch_pos = MODEL_MATRIX[3].xz;
                float phase = dot(patch_pos, vec2(.63,.37));
                float wind = sin(phase + TIME * 1.94) + .43 * sin(phase * 2.7 + TIME * 2.51);
                VERTEX.xz += vec2(.041,.019) * UV.y * UV.y * wind;
                float shade = .47 + .28 * sin(phase) + .22 * sin(dot(patch_pos, vec2(3.21,6.11)));
                tint = mix(green, lime, shade) * mix(.26, 1.28, UV.y) * (.79 + .38 * UV.x);
            }
            void fragment() {
                ALBEDO = tint;
                BACKLIGHT = tint * .42;
                SPECULAR = .09;
                ROUGHNESS = .92;
            }
            """ } };
        mat.SetShaderParameter("green", new Color(VillageSeason.Autumn ? "704329" : fern ? "254d31" : "35502a"));
        mat.SetShaderParameter("lime", new Color(VillageSeason.Autumn ? "d99a45" : fern ? "82a346" : "b3b755"));
        tool.SetMaterial(mat);
        var rng = new Random(207);
        for (int i = 0; i < (fern ? (GraphicsQuality.Low ? 6 : 8) : GraphicsQuality.Low ? 10 : 16); i++)
        {
            var outwards = new Vector3(Mathf.Cos(i * 2.4f), 0, Mathf.Sin(i * 2.4f));
            var right = outwards.Cross(Vector3.Up);
            var f = rng.NextSingle();
            var root = outwards * (fern ? .025f : rng.NextSingle() * .115f);
            var h = fern ? .27f + f * .28f : .155f + f * .24f;
            var spread = fern ? .51f - f * .31f : .07f + rng.NextSingle() * .16f;
            var elbow = root + Vector3.Up * h * (fern ? .84f : .69f) + outwards * spread * .41f;
            var tip = root + Vector3.Up * h + outwards * spread;
            var width = right * (fern ? .037f + f*.023f : .012f);
            var foot = right * (fern ? .008f : .018f);
            tool.SetNormal((Vector3.Up + outwards * .55f).Normalized());
            void V(Vector3 v, float y)
            {
                tool.SetUV(new(f, y));
                tool.AddVertex(v);
            }
            if (fern)
            {
                // A narrow stem, a folded blade and a drooping point. Offset
                // the two margins so the leaf reads in profile on the bank.
                var baseLeaf = root.Lerp(elbow, .48f);
                var bend = elbow + Vector3.Up * .023f;
                tip.Y -= spread * .34f;
                V(root - foot, 0); V(root + foot, 0); V(baseLeaf + foot, .3f);
                V(root - foot, 0); V(baseLeaf + foot, .3f); V(baseLeaf - foot, .3f);
                V(baseLeaf - foot, .3f); V(baseLeaf + foot, .3f); V(bend, .67f);
                V(baseLeaf - foot, .3f); V(bend, .67f); V(elbow - width, .6f);
                V(baseLeaf + foot, .3f); V(elbow + width, .6f); V(bend, .67f);
                V(elbow - width, .6f); V(bend, .67f); V(tip, 1);
                V(bend, .67f); V(elbow + width, .6f); V(tip, 1);
                continue;
            }
            V(root - foot, 0); V(root + foot, 0); V(elbow - width, .62f);
            V(root + foot, 0); V(elbow + width, .62f); V(elbow - width, .62f);
            V(elbow - width, .62f); V(elbow + width, .62f); V(tip, 1);
        }
        return tool.Commit();
    }

    internal static Mesh ForestLeafCluster() => VillageCanopy.LeafCluster(forest: true);
    internal static Vector3[] ForestBranchTips(Mesh wood) => VillageCanopy.BranchTips(wood);

    private sealed class VillageCanopy(Mesh birchBranches)
    {
        private readonly record struct Spray(Transform3D Pose, Color Tint);
        private sealed class Grove
        {
            public readonly List<Spray> Leaves = [];
            public readonly List<Spray> Verges = [];
            public readonly List<Spray> Herbs = [];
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
            var pose = tree.GlobalTransform;
            if (variant.StartsWith("WinterBirch", StringComparison.Ordinal))
            {
                // LOD2 is only two crossed cards. Fit the shared rooted LOD1
                // branches to this variant's actual per-axis envelope.
                pose.Basis *= Basis.FromScale(mesh.GetAabb().Size / birchBranches.GetAabb().Size);
                mesh = birchBranches;
            }
            Crown(mesh, pose, variant);
        }

        // Keep a branch end in each compass sector instead of centring every
        // crown on the vertical trunk axis. This preserves bent and leaning trees.
        private Vector3[] Tips(Mesh wood)
        {
            if (_tips.TryGetValue(wood, out var cached)) return cached;
            return _tips[wood] = BranchTips(wood);
        }

        public static Vector3[] BranchTips(Mesh wood)
        {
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
            return ends.Where(v => v.Y > 0).Append(top).ToArray();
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
            if (p.Z > -56 || p.Z < -86) GroundCover(p, .68f, 9);
            for (int i = 0; i < tips.Length; i++)
            {
                var top = i == tips.Length - 1;
                var tip = t.Basis * tips[i];
                var centre = p + new Vector3(tip.X * .83f, tip.Y * (top ? .90f : 1f), tip.Z * .83f);
                var variation = VegetationHash(centre, 28);
                var width = h * (birch ? .38f : cherry ? .60f : .46f) * (.77f + variation * .42f);
                var depth = width * (.72f + phase * .24f);
                var rise = h * (willow ? .57f : birch ? .43f : .37f) * (.8f + variation * .36f);
                var turn = new Basis(Vector3.Up, Mathf.Tau * variation);
                var pose = new Transform3D(turn * Basis.Identity.Scaled(new(width, rise, depth)), centre);
                var c = tree.Lerp(_tones[(i + 1) % _tones.Length], .13f);
                var colour = c.SrgbToLinear() * ((top ? 1.22f : .73f) + variation * .34f);
                colour.A = 1;
                grove.Leaves.Add(new(pose, colour));
            }
            if (!cherry || h > 2.1f) return;
            for (int i = 0; i < 4; i++)
            {
                var turn = new Basis(Vector3.Up, phase * 6f + i * 2.4f);
                var centre = p + (turn.X * .19f + Vector3.Up * (.30f + i * .06f)) * h;
                var pose = new Transform3D(turn * Basis.FromScale(new Vector3(.65f,.59f,.55f) * h), centre);
                grove.Leaves.Add(new(pose, tree.Darkened(.16f).SrgbToLinear()));
            }
        }

        // A single small cutout shared by every branch. The mask encodes
        // interlocking leaflets, their midribs and alternating sunlit faces.
        private static Texture2D LeafSprayMask()
        {
            const int size = 160;
            var data = new byte[size * size * 2];
            var rng = new Random(1907);
            for (int twig = 0; twig < 34; twig++)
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
        public static Mesh LeafCluster(bool forest = false)
        {
            var material = new ShaderMaterial { Shader = new Shader { Code = LeafShader } };
            material.SetShaderParameter("leaf_mask", LeafSprayMask());
            material.SetShaderParameter("forest", forest);
            material.SetShaderParameter("shade", new Color(VillageSeason.Autumn ? "9e4019" : "255435"));
            material.SetShaderParameter("sun", new Color(VillageSeason.Autumn ? "f2b537" : "91ac39"));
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
                    var p = direction * (.19f + .048f * (i % 4))
                        + tangent * ((.29f + .052f * (i % 3)) * a) + across * (.37f * b);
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
            for (int i = 0; i < 16; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                var p = gate + along * (side * (opening + .61f + VegetationHash(gate, 51 + i) * 4.1f))
                    - inward * (.23f + VegetationHash(gate, 85 + i) * .62f);
                GroundCover(p, .49f, 6);
            }
        }

        private void GroundCover(Vector3 centre, float radius, int count, float height = 1f)
        {
            var phase = VegetationHash(centre, 13);
            for (int i = 0; i < (GraphicsQuality.Low ? count / 2 : count); i++)
            {
                var dir = Vector2.FromAngle(phase * 6f + i * 2.4f);
                var p = centre + new Vector3(dir.X, 0, dir.Y) * (radius * VegetationHash(centre, 27 + i));
                var road = AgentBAct1HeightField.RoadInfo(p.X, p.Z);
                if (road.Distance < road.HalfWidth + .18 || AgentBAct1HeightField.InsideGorgeOrRavine(p.X, p.Z)) continue;
                p.Y = AgentBAct1HeightField.CollisionGround(p.X, p.Z);
                var seed = VegetationHash(p, 32);
                var size = .65f + VegetationHash(p, 17) * .69f;
                var herb = i == 0 && phase > .63f;
                float reach = (herb ? .56f : .34f) * size;
                if (road.Distance < road.HalfWidth + reach) continue;
                float tall = height * size * (.75f + phase * .41f);
                p.Y -= .029f * Mathf.Min(1f, tall);
                var t = new Transform3D(new Basis(Vector3.Up, seed * Mathf.Tau)
                    * Basis.FromScale(new Vector3(size, tall, size)), p);
                var grove = At(p);
                (herb ? grove.Herbs : grove.Verges).Add(new(t, Colors.White));
            }
        }

        public void Publish(Node3D root, Mesh sapling)
        {
            // Short grass on the banks of the wheel ruts. RoadInfo also
            // catches cross streets and the footpaths entering the village.
            foreach (var axis in new[] { AgentBAct1Layout.MainRoadAxis, AgentBAct1Layout.KaraRoadAxis })
            for (int i = 1; i < axis.Length; i++)
            {
                var a = axis[i - 1];
                var direction = a.DirectionTo(axis[i]);
                var length = a.DistanceTo(axis[i]);
                for (float m = .22f; m < length; m += .91f)
                {
                    var centre = a + direction * m;
                    var halfWidth = (float)AgentBAct1HeightField.RoadInfo(centre.X, centre.Y).HalfWidth;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var seed = VegetationHash(new Vector3(centre.X, 0, centre.Y), 43 + side);
                        if (seed < .27f) continue;
                        var edge = centre + direction.Orthogonal() * side * (halfWidth + .47f + seed * .61f);
                        GroundCover(new(edge.X, 0, edge.Y), .6f, 6, .69f);
                    }
                }
            }
            // The open grassland beyond the last northern plots. Use the same
            // streamed groves and ground contacts as the street verges.
            var meadowSeed = new Random(12122026);
            for (int i = 0; i < 720; i++)
            {
                float x = -24f + meadowSeed.NextSingle()*61f;
                float z = 155f + meadowSeed.NextSingle()*38f;
                float patch = .5f + .27f*Mathf.Sin(x*.57f + z*.32f) + .21f*Mathf.Cos(z*.92f);
                GroundCover(new(x,0,z), 1.6f, 5 + (int)(patch*11), .93f + patch*1.52f);
            }
            var spray = LeafCluster();
            var meadow = Meadow();
            var herbs = Meadow(fern: true);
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
                        VisibilityRangeEnd = mesh == meadow || mesh == herbs ? 46f : GraphicsQuality.Low ? 96f : 151f,
                        CastShadow = mesh == meadow || mesh == herbs || GraphicsQuality.Low ? GeometryInstance3D.ShadowCastingSetting.Off
                            : GeometryInstance3D.ShadowCastingSetting.On });
                }
                Batch(meadow, grove.Verges, "Meadow", null);
                Batch(herbs, grove.Herbs, "Herbs", null);
                Batch(spray, grove.Leaves, "Leaves", null);
                Batch(sapling, grove.Saplings, "FruitTrees", bark);
            }
        }

        private const string LeafShader = """
            shader_type spatial;
            render_mode cull_disabled, diffuse_lambert_wrap;
            uniform sampler2D leaf_mask : filter_linear_mipmap, repeat_disable;
            uniform bool forest;
            uniform vec3 shade : source_color;
            uniform vec3 sun : source_color;
            varying float lit;
            varying vec3 tint;
            void vertex() {
                vec3 centre = MODEL_MATRIX[3].xyz;
                float tone = .45 + .22 * sin(centre.x * .56 + centre.z * .72) + .19 * sin(centre.z * 3.1)
                    + .15 * smoothstep(2.0, 9.0, centre.y);
                tint = forest ? mix(shade, sun, tone) : COLOR.rgb;
                float gust = sin(dot(centre.xz, vec2(0.35, 0.21)) + TIME * 1.77 + VERTEX.y);
                VERTEX.xz += vec2(0.019, 0.009) * gust * (0.8 + VERTEX.y);
                lit = 0.72 + 0.63 * (VERTEX.y + 0.45);
            }
            void fragment() {
                vec2 leaflet = texture(leaf_mask, UV).rg;
                ALPHA = leaflet.g;
                ALPHA_SCISSOR_THRESHOLD = 0.41;
                ALBEDO = tint * lit * (0.35 + leaflet.r * 1.03);
                ROUGHNESS = 0.94;
                SPECULAR = 0.14;
                BACKLIGHT = ALBEDO * 0.39;
            }
            """;
    }
}
