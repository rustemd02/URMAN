using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W04Controller
{
    private const string ValleyPineAtlasPath = "res://assets/models/act1/urman_winter_pine_meshy_v1_far-albedo-atlas.png";
    private const string ValleyWillowPath = "res://assets/photoworlds/W02/summer-willow-far-impostor-2k-v1.glb";
    private const string CommonBankEarthPath = "res://assets/textures/painterly/damp_earth_v5_albedo.png";

    private void BuildCommonValley()
    {
        var pines = new List<(Transform3D Pose, Color Tint)>();
        var willows = new List<(Transform3D Pose, Color Tint)>();
        var random = new Random(41054);
        float Range(float a, float b) => Mathf.Lerp(a, b, random.NextSingle());
        void Plant(Vector3 foot, float height, bool pine, bool scrub = false)
        {
            var width = height * (pine ? Range(.35f, .58f) : scrub ? Range(1.35f, 2.1f) : Range(.85f, 1.36f));
            var turn = new Basis(Vector3.Up, Range(0, Mathf.Tau));
            var size = new Vector3(width, height, width * Range(.82f, 1.12f));
            // The willow atlas is bare stem below V=.49. Low river scrub
            // uses the crown down to the soil, with its cut buried in the slope.
            var tint = new Color(Range(.77f, 1.17f), Range(.82f, 1.07f), Range(.83f, 1.08f),
                pine ? Range(.79f, .95f) : scrub ? Range(.37f, .49f) : Range(.55f, .69f));
            if (scrub)
            {
                tint.R *= .76f;
                tint.G *= .86f;
            }
            float sink = .18f + height * (pine ? .10f : scrub ? .25f : .14f);
            (pine ? pines : willows).Add((new Transform3D(turn.ScaledLocal(size),
                foot - Vector3.Up * sink), tint));
        }

        // Use the rendered knots of the opposite slope, including the terrain
        // cut around the inlet. Leave the door and all four witness rays in front.
        var panorama = _world.GetNode<MeshInstance3D>("CommonDistantPanorama");
        var crest = new Vector3[161];
        var shoulder = new Vector3[161];
        var sill = new Vector3[161];
        var brow = new Vector3[161];
        using (var arrays = panorama.Mesh.SurfaceGetArrays(0))
        {
            foreach (var v in arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array())
            {
                if (v.X < -120f || v.X > 120f) continue;
                var column = Mathf.RoundToInt((v.X + 120f) / 1.5f);
                if (v.Z == -55f) sill[column] = v;
                if (v.Z == -53.75f) brow[column] = v;
                if (v.Z > -64f || v.Y <= 2f) continue;
                if (v.Y > crest[column].Y) crest[column] = v;
                if (v.X > 95f && v.Z > -70f) continue;
                if (shoulder[column].Y == 0f || v.Z > shoulder[column].Z) shoulder[column] = v;
            }
        }
        for (int i = 0; i < crest.Length; i++)
        {
            var peak = crest[i];
            if (peak.Y == 0f) continue;
            float patch = .52f + .29f * Mathf.Sin(.125f * peak.X) + .19f * Mathf.Cos(.29f * peak.X);
            if (random.NextSingle() < .32f + .58f * patch)
                Plant(peak, (9f + 10f * patch) * Range(.61f, 1.22f), true);
            var foot = shoulder[i];
            if (foot.Y == 0f || foot.X is > -13f and < 3f) continue;
            // Stagger the wood down the actual sloping edges. Only the
            // uncut part has a straight run from the crest to the low bank.
            bool bank = sill[i].Z == -55f && (foot.X is > -91f and < -24f or > 6f and < 94f);
            if (random.NextSingle() < .39f + .44f * patch)
            {
                var root = bank ? sill[i].Lerp(foot, Range(.45f, 1f)) : foot;
                var height = Range(5f, 10f) + 4f * patch;
                if (foot.X is >= -24f and <= -13f)
                {
                    // Step down out of the hanging row to the left of the porch.
                    root = sill[i].Lerp(foot, .12f + .57f * patch);
                    height = Mathf.Min(height, -12.2f - foot.X);
                }
                Plant(root, height, false);
            }
            if (i % 3 == 0 && peak.DistanceSquaredTo(foot) > 25f)
                Plant(foot.Lerp(peak, Range(.22f, .78f)), Range(8f, 15f), true);
            if (bank && patch > .24f && random.NextSingle() < .42f + .5f * patch)
            {
                var toe = sill[i].Lerp(foot, Range(.12f, .54f));
                Plant(toe, Range(2.4f, 4.8f) + patch, false, scrub: true);
            }
        }

        // The original ridge ends at Z = -94, with an extra 18 m apron on
        // the water side. Start under its outside row, never over the river.
        // At Z = -10 the first row shares the uphill 3 m grid exactly.
        using var land = new SurfaceTool();
        land.Begin(Mesh.PrimitiveType.Triangles);
        const int columns = 145;
        var previous = new Vector3[columns];
        var current = new Vector3[columns];
        var edge = new float[columns];
        for (int i = 0; i < columns; i++) edge[i] = CommonGroundHeightAt(i * 3f - 216f, GroundMinZ);
        for (int row = 0; row <= 42; row++)
        {
            float z = GroundMinZ - 4f * row;
            for (int column = 0; column < columns; column++)
            {
                float x = column * 3f - 216f;
                float behind = Mathf.Max(0f, -94f - z);
                float side = Mathf.Max(0f, Mathf.Max(-120f - x, x - 138f));
                float depth = Mathf.Sqrt(side * side + behind * behind);
                // Roll the flanks down over a long saddle. A radial cutoff
                // clipped the entire east spur into a bare triangular point.
                float flank = Mathf.SmoothStep(5f, 53f, side);
                float seam = Mathf.SmoothStep(0f, 28f + 41f * flank, GroundMinZ - z);
                float rise = Mathf.SmoothStep(0f, 26f, depth) * seam;
                float baseHeight = Mathf.Lerp(edge[column], -3.4f,
                    Mathf.Clamp((GroundMinZ - z) / 45f, 0f, 1f));
                float fold = Mathf.Sin(.041f * x - .032f * z) + .57f * Mathf.Sin(.083f * x + .071f * z);
                float far = Mathf.SmoothStep(22f, 57f, depth + 6f * fold);
                float ridge = 15f + 5.5f * fold + 2.2f * Mathf.Cos(.137f * x + .067f * z)
                    + far * (17f + 6f * Mathf.Sin(.039f * x + .061f * z))
                    - 27f * Mathf.SmoothStep(65f, 88f, behind + .31f * side);
                float y = Mathf.Lerp(baseHeight, ridge, rise);
                var point = current[column] = new Vector3(x, y, z);
                float light = .5f + .22f * fold + .11f * Mathf.Cos(.17f * x - .16f * z);
                land.SetColor(new Color(.022f, .048f, .046f).Lerp(new Color(.114f, .143f, .066f), light)
                    .Lerp(new Color(.061f, .095f, .112f), far * .63f));
                land.AddVertex(point);
                if (row == 0 || column == 0 || (z > -94f && x > -117f && x <= 117f)) continue;
                var d = row * columns + column;
                land.AddIndex(d - columns - 1); land.AddIndex(d); land.AddIndex(d - columns);
                land.AddIndex(d - columns - 1); land.AddIndex(d - 1); land.AddIndex(d);

                // Root the groups on this triangle, with a different tree
                // line on each fold. The high skyline stays within C05's far plane.
                if (depth < 6f || behind + .31f * side > 71f) continue;
                float cover = .31f + .17f * Mathf.Sin(.096f * x + .113f * z)
                    + .14f * Mathf.Sin(.201f * x - .085f * z) + .27f * (1f - seam);
                if (random.NextSingle() > cover * (GraphicsQuality.Low ? .61f : .91f)) continue;
                var root = previous[column - 1].Lerp(point, Range(.06f, .96f));
                bool pine = seam > .22f && (far > .3f || random.NextSingle() > .33f);
                Plant(root, (pine ? Range(8f, 18f) : Range(5f, 11f)) * (.67f + cover), pine);
            }
            (previous, current) = (current, previous);
        }
        // Follow the rendered knuckles of the bank with low, broken groups.
        // Keep the whole yard, its approach and the horizon witness in the clear.
        for (int i = 0; i < brow.Length; i++)
        {
            var edgePoint = brow[i];
            var x = edgePoint.X;
            if (x is < -56f or > 47f or (> -13f and < 5f)) continue;
            var clump = .48f + .32f * Mathf.Cos(.47f * x - .26f) + .20f * Mathf.Sin(.79f * x);
            if (random.NextSingle() > clump + .07f) continue;
            var root = edgePoint.Lerp(sill[i], Range(.04f, .96f));
            var clear = Mathf.Min(Mathf.Abs(root.X + 4.2f) - 8f, Mathf.Abs(root.X + 18f) - .65f);
            // Even the diagonal of the widest crossed cards fits this opening.
            var height = Mathf.Min(.62f * clear, Range(.88f, 1.68f) + .74f * clump);
            if (height > .65f) Plant(root, height, false, scrub: true);
        }
        _world.AddChild(new MeshInstance3D
        {
            Name = "BeyondCommonRiver", Mesh = land.Commit(), MaterialOverride = panorama.MaterialOverride,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // Both existing LOD2s use two atlas halves on the same crossed planes.
        // Reuse the four triangles from W02 without loading the close-up pine.
        var source = ResourceLoader.Load<PackedScene>(ValleyWillowPath).Instantiate<Node3D>();
        Mesh cards;
        try
        {
            cards = FindCommonNode<MeshInstance3D>(source, "SummerWillow_Far_LOD2")?.Mesh
                ?? throw new InvalidOperationException("Missing far-bank willow mesh.");
        }
        finally { source.Free(); }
        var dimensions = cards.GetAabb().Size;
        var shader = new Shader { Code = ValleyTreeShader };
        void Grove(string name, List<(Transform3D Pose, Color Tint)> trees, Texture2D texture, bool pine)
        {
            var foliage = new ShaderMaterial { Shader = shader };
            foliage.SetShaderParameter("atlas", texture);
            foliage.SetShaderParameter("pine", pine);
            foliage.SetShaderParameter("exposure", VillageSeason.Night ? .20f : 1f);
            var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = cards, UseColors = true, InstanceCount = trees.Count };
            for (int i = 0; i < trees.Count; i++)
            {
                var (pose, tint) = trees[i];
                pose.Basis = pose.Basis.ScaledLocal(Vector3.One / dimensions);
                batch.SetInstanceTransform(i, pose);
                batch.SetInstanceColor(i, tint);
            }
            _world.AddChild(new MultiMeshInstance3D
            {
                Name = name, Multimesh = batch, MaterialOverride = foliage,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        Grove("CommonValleyPines", pines, ResourceLoader.Load<Texture2D>(ValleyPineAtlasPath), true);
        Grove("CommonValleyWillows", willows, ((BaseMaterial3D)cards.SurfaceGetMaterial(0)).AlbedoTexture!, false);
    }

    private const string ValleyHillShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, fog_disabled;
        uniform float exposure;
        uniform float waterline;
        uniform sampler2D sward : source_color, filter_linear, repeat_enable;
        uniform sampler2D earth : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        varying vec2 slope;
        varying float height;
        varying float veil;
        void vertex() {
            vec3 world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            // Unfold both scarps towards the water; no stretch across a steep face.
            slope = world.xz;
            slope.y += world.y * mix(-1.25, 1.25, smoothstep(-42.0, -22.0, world.z));
            height = world.y - waterline;
            veil = smoothstep(70.0, 315.0, distance(CAMERA_POSITION_WORLD, world));
        }
        void fragment() {
            // The broad earth wash has mipmaps. Fade the meadow's unfiltered
            // leaf marks before they break up at grazing angles or walking FOV.
            vec3 soil = texture(earth, mat2(vec2(.064,.046),vec2(-.046,.064)) * slope).rgb;
            float marks = 1.0 - smoothstep(.042, .19, length(fwidth(slope)));
            vec3 grass = texture(sward, slope * .054 + soil.gb * .46).rgb;
            float relief = clamp((soil.g - .116) * 5.2, -.42, .55);
            vec3 turf = COLOR.rgb * (.99 + relief);
            turf *= mix(vec3(1.0), clamp(.50 + 5.5 * grass, vec3(.60), vec3(1.55)), marks);
            float fringe = height + relief * 1.73 + marks * (grass.g - .085) * 2.9;
            float green = smoothstep(.30, 1.65, fringe);
            vec3 clay = soil * vec3(1.08,.88,.68) * mix(.39, 1.12, smoothstep(.0,.89,fringe));
            ALBEDO = mix(mix(clay, turf, green), vec3(.34,.27,.33), .75 * veil) * exposure;
        }
        """;

    private const string ValleyTreeShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, fog_disabled;
        uniform sampler2D atlas : source_color, filter_linear_mipmap, repeat_disable;
        uniform bool pine;
        uniform float exposure;
        varying float veil;
        void vertex() {
            COLOR.rgb *= 1.16 - .57 * UV.y;
            UV.y *= COLOR.a;
            veil = smoothstep(70.0, 315.0, distance(CAMERA_POSITION_WORLD, MODEL_MATRIX[3].xyz));
        }
        void fragment() {
            vec4 crown = texture(atlas, UV);
            ALPHA = crown.a;
            ALPHA_SCISSOR_THRESHOLD = .32;
            // Read the winter atlas as relief. Snow-lit tips become the
            // pale green upper faces, under the same rose sky as the willows.
            float relief = smoothstep(.024, pine ? .7 : .36, crown.g);
            vec3 sun = pine ? vec3(.065,.108,.073) : vec3(.152,.178,.073);
            vec3 leaves = mix(vec3(.015,.039,.037), sun, relief) * COLOR.rgb;
            ALBEDO = mix(leaves, vec3(.34,.27,.33), .75 * veil) * exposure;
        }
        """;
}
