using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W04Controller
{
    private const string KaraForestKitPath = "res://assets/models/act1/urman_kara_forest_edge_kit.glb";
    private const string CommonBirchPath = "res://assets/models/act1/urman_winter_birch_meshy_v2.glb";
    private const string HouseKitPath = "res://assets/models/act1/urman_village_exterior_kit.glb";
    private const float GroundMinX = -90f;
    private const float GroundMaxX = 90f;
    private const float GroundMinZ = -10f;
    private const float GroundMaxZ = 190f;
    private const float GroundStep = 1f;
    private const float GroundAnchorSigma = 22f;
    private const float EntryForkZ = 10f;
    private const float CommonHouseGround = 2.45f;

    private static readonly Vector3[] GroundAnchors =
    [
        new(0f, 0f, 0f), new(-25f, 3f, 25f), new(24f, 2f, 30f),
        new(0f, 4f, 54f), new(0f, 5f, 83f), new(0f, 7f, 112f),
        new(-22f, 6f, 140f), new(25f, 6f, 143f), new(0f, 5f, 170f)
    ];

    private static readonly Vector2[][] CommonWalkRoutes =
    [
        [new(0f, 0f), new(0f, EntryForkZ)],
        [new(0f, EntryForkZ), new(-25f, 25f)], [new(0f, EntryForkZ), new(24f, 30f)],
        [new(-25f, 25f), new(0f, 54f)], [new(24f, 30f), new(0f, 54f)],
        [new(0f, 54f), new(1.7f, 64f)], [new(1.7f, 64f), new(1.35f, 74f)],
        [new(1.35f, 74f), new(0f, 83f)], [new(0f, 83f), new(-2.2f, 94f)],
        [new(-2.2f, 94f), new(-2.5f, 102f)], [new(-2.5f, 102f), new(0f, 112f)],
        [new(0f, 112f), new(-22f, 140f)], [new(0f, 112f), new(25f, 143f)],
        [new(-22f, 140f), new(0f, 170f)], [new(25f, 143f), new(0f, 170f)]
    ];

    private static readonly float[] GroundAnchorWeights = SolveGroundAnchorWeights();
    private Node3D _world = null!;
    private ArrayMesh _commonRiverWaterMesh = null!;

    private void BuildCommonWorld()
    {
        _world = new Node3D { Name = "W04World", Visible = true };
        _world.SetMeta("presentationRole", "180 by 200 metre common landscape with one inaccessible shared panorama");
        AddChild(_world);

        BuildCommonGround();
        BuildCommonHorizon();
        BuildCommonValley();
        BuildCommonFoliage();
        BuildHillBirch();
        BuildCommonUphillRidge();
        BuildCommonVerge();
        BuildCommonHouse();
        BuildCommonCaptionDesk();
    }

    private void BuildCommonGround()
    {
        var columns = Mathf.RoundToInt((GroundMaxX - GroundMinX) / GroundStep) + 1;
        var rows = Mathf.RoundToInt((GroundMaxZ - GroundMinZ) / GroundStep) + 1;
        var positions = new Vector3[columns * rows];
        var normals = new Vector3[positions.Length];
        var colors = new Color[positions.Length];

        for (var row = 0; row < rows; row++)
        for (var column = 0; column < columns; column++)
        {
            var index = row * columns + column;
            var x = GroundMinX + column * GroundStep;
            var z = GroundMinZ + row * GroundStep;
            positions[index] = new Vector3(x, CommonGroundHeightAt(x, z), z);
            const float normalDelta = .2f;
            var dx = (CommonGroundHeightAt(x + normalDelta, z) - CommonGroundHeightAt(x - normalDelta, z))
                / (2f * normalDelta);
            var dz = (CommonGroundHeightAt(x, z + normalDelta) - CommonGroundHeightAt(x, z - normalDelta))
                / (2f * normalDelta);
            normals[index] = new Vector3(-dx, 1f, -dz).Normalized();
            colors[index] = CommonGroundColor(x, z);
        }

        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        var faces = new List<Vector3>((columns - 1) * (rows - 1) * 6);
        for (var index = 0; index < positions.Length; index++)
        {
            var point = positions[index];
            surface.SetNormal(normals[index]);
            surface.SetColor(colors[index]);
            surface.SetUV(new Vector2(point.X, point.Z));
            surface.AddVertex(point);
        }
        void Emit(int index)
        {
            surface.AddIndex(index);
            faces.Add(positions[index]);
        }

        for (var row = 0; row + 1 < rows; row++)
        for (var column = 0; column + 1 < columns; column++)
        {
            var a = row * columns + column;
            var b = a + columns;
            var c = a + 1;
            var d = b + 1;
            Emit(a); Emit(d); Emit(b);
            Emit(a); Emit(c); Emit(d);
        }

        var ground = new MeshInstance3D
        {
            Name = "W04GroundSurface",
            Mesh = surface.Commit(),
            MaterialOverride = CommonMeadowMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        ground.SetMeta("presentationRole", "continuous shaped meadow with paths to the crest");
        ground.SetMeta("footstepSurface", "grass");
        ground.SetMeta("passportBoundsMetres", "180x200; x[-90,90], z[-10,190]");
        _world.AddChild(ground);

        var body = new StaticBody3D { Name = "W04GroundBody", CollisionLayer = 1u, CollisionMask = 1u };
        body.SetMeta("contactPolicy", "concave triangles generated from the same continuous passport height field");
        body.SetMeta("footstepSurface", "grass");
        _world.AddChild(body);
        body.AddChild(new CollisionShape3D
        {
            Name = "W04GroundTriangles",
            Shape = new ConcavePolygonShape3D { BackfaceCollision = true, Data = faces.ToArray() }
        });
    }

    private static float CommonGroundHeightAt(float x, float z)
    {
        var height = z * (5f / 170f);
        var denominator = 2f * GroundAnchorSigma * GroundAnchorSigma;
        for (var index = 0; index < GroundAnchors.Length; index++)
        {
            var anchor = GroundAnchors[index];
            var dx = x - anchor.X;
            var dz = z - anchor.Z;
            height += GroundAnchorWeights[index] * Mathf.Exp(-(dx * dx + dz * dz) / denominator);
        }
        return height;
    }

    private static float[] SolveGroundAnchorWeights()
    {
        var count = GroundAnchors.Length;
        var matrix = new double[count, count + 1];
        var denominator = 2d * GroundAnchorSigma * GroundAnchorSigma;
        for (var row = 0; row < count; row++)
        {
            var source = GroundAnchors[row];
            for (var column = 0; column < count; column++)
            {
                var target = GroundAnchors[column];
                var dx = source.X - target.X;
                var dz = source.Z - target.Z;
                matrix[row, column] = Math.Exp(-(dx * dx + dz * dz) / denominator);
            }
            matrix[row, count] = source.Y - source.Z * (5d / 170d);
        }

        for (var pivot = 0; pivot < count; pivot++)
        {
            var best = pivot;
            for (var row = pivot + 1; row < count; row++)
                if (Math.Abs(matrix[row, pivot]) > Math.Abs(matrix[best, pivot])) best = row;
            if (Math.Abs(matrix[best, pivot]) < 1e-10)
                throw new InvalidOperationException("W04 passport ground anchors do not define a stable height field.");
            if (best != pivot)
                for (var column = pivot; column <= count; column++)
                    (matrix[pivot, column], matrix[best, column]) = (matrix[best, column], matrix[pivot, column]);

            var scale = matrix[pivot, pivot];
            for (var column = pivot; column <= count; column++) matrix[pivot, column] /= scale;
            for (var row = 0; row < count; row++)
            {
                if (row == pivot) continue;
                var factor = matrix[row, pivot];
                for (var column = pivot; column <= count; column++)
                    matrix[row, column] -= factor * matrix[pivot, column];
            }
        }

        var weights = new float[count];
        for (var index = 0; index < count; index++) weights[index] = (float)matrix[index, count];
        return weights;
    }

    private const string CommonSwardPath = "res://assets/textures/painterly/grass_verge_v2_albedo.png";
    private const string CommonEarthPath = "res://assets/textures/painterly/damp_earth_v6_albedo.png";

    private static ShaderMaterial CommonMeadowMaterial()
    {
        var material = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            uniform sampler2D sward : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
            uniform sampler2D earth : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
            void fragment() {
                // UV is in metres across both the field and the distant shoulders.
                vec2 warp = .06 * sin(UV.yx * vec2(.89, .67) + UV * .29);
                vec2 patch_uv = mat2(vec2(.091, .065), vec2(-.065, .091)) * UV + warp;
                vec3 broad = texture(sward, patch_uv).rgb;
                vec3 leaves = texture(sward, UV * .39 - warp).rgb;
                vec3 soil = texture(earth, UV * vec2(.34, .27) + warp).rgb;
                // These two paintings ship without mipmaps. Let the small strokes
                // dissolve first, then the broad wash into its linear mean.
                float span = length(fwidth(UV));
                float fine = 1.0 - smoothstep(.009, .052, span);
                broad = mix(broad, vec3(.076, .085, .045), smoothstep(.036, .17, span));
                soil = mix(vec3(.162, .120, .072), soil, fine) * (.88 + .16 * COLOR.r + .56 * broad.g);
                vec3 turf = mix(broad, leaves, .70 * fine);
                float fringe = (turf.g - .085) * 3.2 + (soil.r - .162) * 1.8;
                float worn = 1.0 - smoothstep(.71, 1.88, 2.5 * COLOR.a + fringe);
                vec3 meadow = turf * (vec3(.50, .91, .75) + COLOR.rgb * 1.28);
                vec3 track = soil * mix(vec3(.83, .91, .89), vec3(1.59, 1.58, 1.49), worn);
                ALBEDO = mix(meadow, track, worn);
                ROUGHNESS = .96 - .07 * worn;
                SPECULAR = .14;
            }
            """ } };
        material.SetShaderParameter("sward", ResourceLoader.Load<Texture2D>(CommonSwardPath));
        material.SetShaderParameter("earth", ResourceLoader.Load<Texture2D>(CommonEarthPath));
        return material;
    }

    private static Color CommonGroundColor(float x, float z)
    {
        var distance = CommonRouteDistance(new Vector2(x, z));
        var edge = Mathf.Sin(1.43f * z - .86f * x) * Mathf.Sin(.79f * z + 1.36f * x);
        var verge = Mathf.Clamp((distance + edge * .25f) / 2.5f, 0f, 1f);
        var brush = .5f + .3f * Mathf.Sin(x * .083f + z * .061f + .46f * edge)
            + .2f * Mathf.Sin(z * .197f - x * .139f);
        return new Color(.16f, .47f, .32f, verge).Lerp(new Color(.89f, .97f, .28f, verge), brush);
    }

    private const float RiverLevel = -.85f;

    private void BuildCommonVerge()
    {
        var random = new Random(4108);
        var grasses = new SummerVerge();
        foreach (var route in CommonWalkRoutes)
        {
            var run = route[1] - route[0];
            var across = run.Orthogonal().Normalized();
            for (var i = 0; i < run.Length() * 3.2f; i++)
            {
                var point = route[0] + run * random.NextSingle();
                var side = i % 2 == 0 ? 1f : -1f;
                var band = random.NextSingle();
                point += across * side * (2f + band * band * 7f);
                var dry = .22f + .19f * Mathf.Sin(point.X * .18f - point.Y * .31f);
                for (var j = 0; j < 5; j++)
                {
                    var p = point + Vector2.FromAngle(random.NextSingle() * Mathf.Tau) * random.NextSingle();
                    var distance = CommonRouteDistance(p);
                    if (distance < 1.8f) continue;
                    var height = .13f + Mathf.SmoothStep(1.8f, 3.7f, distance) * (.15f + random.NextSingle() * .28f);
                    grasses.Add(random, new Vector3(p.X, CommonGroundHeightAt(p.X, p.Y), p.Y),
                        height, dry + random.NextSingle() * .2f);
                }
            }
        }
        // Keep the crest of the near bank low so the river reads from eye level.
        for (var i = 0; i < 540; i++)
        {
            var x = random.NextSingle() * 32f - 22f;
            var z = -9.85f + 2.4f * random.NextSingle();
            var height = .15f + .22f * random.NextSingle() + .10f * Mathf.Cos(x * 1.8f);
            grasses.Add(random, new Vector3(x, CommonGroundHeightAt(x, z), z), height, .16f);
        }
        grasses.Plant(_world, "CommonVerge");
    }

    private static float CommonRouteDistance(Vector2 point)
    {
        var closest = float.MaxValue;
        foreach (var route in CommonWalkRoutes)
        {
            var start = route[0];
            var run = route[1] - start;
            var t = Mathf.Clamp((point - start).Dot(run) / run.LengthSquared(), 0f, 1f);
            closest = Mathf.Min(closest, point.DistanceTo(start + run * t));
        }
        return closest;
    }

    private void BuildCommonHorizon()
    {
        var hillside = new ShaderMaterial { Shader = new Shader { Code = ValleyHillShader } };
        hillside.SetShaderParameter("exposure", VillageSeason.Night ? .20f : 1f);
        hillside.SetShaderParameter("sward", ResourceLoader.Load<Texture2D>(CommonSwardPath));
        hillside.SetShaderParameter("earth", ResourceLoader.Load<Texture2D>(CommonBankEarthPath));
        hillside.SetShaderParameter("waterline", RiverLevel);
        var horizon = new MeshInstance3D
        {
            Name = "CommonDistantPanorama",
            Mesh = CreateCommonPanoramaMesh(),
            MaterialOverride = hillside,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        horizon.SetMeta("presentationRole", "meadow, river and house belong to the same valley");
        horizon.SetMeta("accessPolicy", "visual-only beyond the north edge of the continuous W04 ground");
        _world.AddChild(horizon);

        AddCommonWitness("C01FrameWitness", new Vector3(-48f, 5f, -62f),
            "trees above the bend", "western forest mass");
        AddCommonWitness("C02FrameWitness", new Vector3(26f, RiverLevel, -34f),
            "reflected sky", "middle of the bend below the house");
        AddCommonWitness("C03FrameWitness", new Vector3(-4.2f, CommonHouseGround + .22f, -62f),
            "centre of the house footing", "the facade faces the hill");
        AddCommonWitness("CommonHorizonWitness", new Vector3(-18f, 1.82f, -55f),
            "far bank between the wood and the yard", "view from the crest");

        BuildCommonDistantWater();
        BuildCommonDistantSubjects();
    }

    private ArrayMesh CreateCommonPanoramaMesh()
    {
        const int columns = 161;
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        using var water = new SurfaceTool();
        water.Begin(Mesh.PrimitiveType.Triangles);
        var ridge = new Vector3[columns, 4];
        var color = new Color[columns, 4];
        for (var column = 0; column < columns; column++)
        {
            var x = -120f + column * 1.5f;
            var profile = 10.6f + 2.6f * Mathf.Sin(x * .028f + .4f)
                + 1.8f * Mathf.Sin(x * .071f - .8f) + 1.1f * Mathf.Cos(x * .013f);
            // The front two rows form one level patch under the rotated sill and porch.
            var yard = 1f - Mathf.SmoothStep(8f, 13f, Mathf.Abs(x + 4.2f));
            var bank = Mathf.Lerp(1.82f, CommonHouseGround, yard);
            ridge[column, 0] = new Vector3(x, bank, -55f);
            ridge[column, 1] = new Vector3(x, Mathf.Lerp(profile * .72f, CommonHouseGround, yard),
                Mathf.Lerp(-66f + Mathf.Sin(x * .022f) * 1.6f, -69f, yard));
            ridge[column, 2] = new Vector3(x, profile, -81f + Mathf.Cos(x * .018f) * 1.5f);
            ridge[column, 3] = new Vector3(x, -3f, -94f);
            var variation = .5f + .5f * Mathf.Sin(x * .11f) * Mathf.Sin(x * .037f + 1.2f);
            color[column, 0] = new Color(.051f, .079f, .036f).Lerp(new Color(.148f, .161f, .062f), variation);
            color[column, 1] = new Color(.024f, .049f, .035f).Lerp(new Color(.082f, .114f, .041f), variation);
            color[column, 2] = new Color(.048f, .078f, .084f);
            color[column, 3] = new Color(.028f, .048f, .048f);
        }

        float RiverRadius(Vector3 point)
        {
            var dz = point.Z + 63f;
            var dx = point.X - 117f - .5f * Mathf.Sin(dz * .6f);
            var inlet = Mathf.Sqrt(dx * dx / 64f + dz * dz / 16f);
            // Continue the water past the house and around the wooded spur.
            var x = point.X;
            var bend = Mathf.SmoothStep(67f, 115f, x);
            var centre = -34f - 18.5f * bend + 1.8f * Mathf.Sin(x * .13f) + .42f * Mathf.Sin(x * .51f);
            var halfWidth = 19.8f - 7.3f * bend + 1.3f * Mathf.Sin(x * .21f + .3f);
            var along = Mathf.Max(0f, Mathf.Max(-53f - x, x - 106f)) / 20f;
            var across = (point.Z - centre) / halfWidth;
            var reach = 1f + 2.5f * (Mathf.Sqrt(along * along + across * across) - 1f);
            // The rear bank turns into the finely tessellated C02 terrain at
            // x=96. Roll back to the untouched ground before z=-10.
            // Undercut the outer bends and leave small spits in the shallows.
            // At the house even the deepest cut finishes short of the Z=-55 sill.
            var spit = .49f + .70f * Mathf.Sin(.21f * x + .48f) + .27f * Mathf.Sin(.65f * x - .37f)
                + .14f * Mathf.Cos(1.17f * x + .8f);
            var lip = -49f + spit * (1f - Mathf.SmoothStep(70f, 95f, x));
            reach = Mathf.Max(reach, 1f + (lip - point.Z) * .29f - 3.6f * Mathf.SmoothStep(96f, 114f, x));
            reach = Mathf.Max(reach, 1f + (point.Z + 13f) * .50f);
            return Mathf.Min(inlet, Mathf.Max(0f, reach));
        }

        Vector3 CarveRiver(Vector3 point, float radius)
        {
            if (radius >= 2.5f) return point;
            var bed = RiverLevel + .34f * (radius - 1f) - .58f * Mathf.Pow(Mathf.Max(0f, 1f - radius), 2f);
            var toe = 1.75f;
            if (point.Z is > -55f and < -42f && radius > 1f)
            {
                var roll = 1.34f + .21f * Mathf.Sin(point.X * .33f) + .09f * Mathf.Sin(point.X * 1.19f);
                toe = Mathf.Lerp(roll, toe, Mathf.SmoothStep(70f, 95f, point.X));
            }
            point.Y = Mathf.Lerp(bed, point.Y, Mathf.SmoothStep(toe, 2.5f, radius));
            return point;
        }

        List<(Vector3 Point, Color Color)> Clip(
            List<(Vector3 Point, Color Color)> polygon, int axis, float cut, bool below)
        {
            var clipped = new List<(Vector3 Point, Color Color)>();
            var previous = polygon[^1];
            var previousInside = below ? previous.Point[axis] <= cut : previous.Point[axis] >= cut;
            foreach (var current in polygon)
            {
                var inside = below ? current.Point[axis] <= cut : current.Point[axis] >= cut;
                if (inside != previousInside)
                {
                    var t = (cut - previous.Point[axis]) / (current.Point[axis] - previous.Point[axis]);
                    var point = previous.Point.Lerp(current.Point, t);
                    point[axis] = cut;
                    clipped.Add((point, previous.Color.Lerp(current.Color, t)));
                }
                if (inside) clipped.Add(current);
                previous = current;
                previousInside = inside;
            }
            return clipped;
        }

        void SoilVertex((Vector3 Point, Color Color) vertex)
        {
            surface.SetColor(vertex.Color);
            surface.SetUV(new Vector2(vertex.Point.X, vertex.Point.Z) * .08f);
            surface.AddVertex(vertex.Point);
        }

        void RiverVertex(Vector3 point)
        {
            water.SetUV(new Vector2(point.X, point.Z));
            water.SetUV2(new Vector2(RiverLevel - point.Y, 0f));
            water.AddVertex(new Vector3(point.X - 117f, 0f, point.Z + 63f));
        }

        (Vector3 Point, Color Color, bool Wet) BankPoint(Vector3 point, Color tint)
        {
            var radius = RiverRadius(point);
            var shore = 1f - Mathf.SmoothStep(1.05f, 1.65f, radius);
            return (CarveRiver(point, radius), tint.Lerp(new Color(.039f, .062f, .036f), shore), radius <= 1f);
        }

        void BankTriangle((Vector3 Point, Color Color, bool Wet) a, (Vector3 Point, Color Color, bool Wet) b,
            (Vector3 Point, Color Color, bool Wet) c)
        {
            if ((b.Point - a.Point).Cross(c.Point - a.Point).LengthSquared() < 1e-10f) return;
            SoilVertex((a.Point, a.Color));
            SoilVertex((b.Point, b.Color));
            SoilVertex((c.Point, c.Color));
            if (!a.Wet && !b.Wet && !c.Wet) return;
            if (a.Wet && b.Wet && c.Wet)
            {
                RiverVertex(a.Point);
                RiverVertex(b.Point);
                RiverVertex(c.Point);
                return;
            }
            // Only a shoreline triangle needs clipping. Both surfaces share its exact edge.
            var wet = Clip([(a.Point, a.Color), (b.Point, b.Color), (c.Point, c.Color)], 1, RiverLevel, below: true);
            for (var i = 1; i + 1 < wet.Count; i++)
            {
                var p = wet[0].Point;
                var q = wet[i].Point;
                var r = wet[i + 1].Point;
                if (Mathf.Abs((q - p).Cross(r - p).Y) < .00001f) continue;
                RiverVertex(p);
                RiverVertex(q);
                RiverVertex(r);
            }
        }

        void Emit(List<(Vector3 Point, Color Color)> polygon)
        {
            if (polygon.Count < 3) return;
            var first = BankPoint(polygon[0].Point, polygon[0].Color);
            for (var i = 1; i + 1 < polygon.Count; i++)
                BankTriangle(first, BankPoint(polygon[i].Point, polygon[i].Color),
                    BankPoint(polygon[i + 1].Point, polygon[i + 1].Color));
        }

        void SubdivideRiverTriangle(List<(Vector3 Point, Color Color)> triangle)
        {
            if (triangle.Max(vertex => vertex.Point.X) < 96f || triangle.Max(vertex => vertex.Point.Z) < -74f)
            {
                Emit(triangle);
                return;
            }
            var pieces = new List<List<(Vector3 Point, Color Color)>> { triangle };
            foreach (var axis in new[] { 0, 2 })
            {
                var step = axis == 0 ? 1.5f : 1f;
                for (var cut = axis == 0 ? 96f : -74f; cut < (axis == 0 ? 138f : -55f); cut += step)
                {
                    var split = new List<List<(Vector3 Point, Color Color)>>();
                    foreach (var piece in pieces)
                    {
                        if (piece.Min(vertex => vertex.Point[axis]) < cut
                            && piece.Max(vertex => vertex.Point[axis]) > cut)
                        {
                            split.Add(Clip(piece, axis, cut, below: true));
                            split.Add(Clip(piece, axis, cut, below: false));
                        }
                        else split.Add(piece);
                    }
                    pieces = split;
                }
            }
            foreach (var piece in pieces) Emit(piece);
        }

        void Triangle(int a, int layerA, int b, int layerB, int c, int layerC)
        {
            SubdivideRiverTriangle(new List<(Vector3 Point, Color Color)>
            {
                (ridge[a, layerA], color[a, layerA]), (ridge[b, layerB], color[b, layerB]),
                (ridge[c, layerC], color[c, layerC])
            });
        }

        for (var column = 0; column + 1 < columns; column++)
        for (var layer = 0; layer < 3; layer++)
        {
            Triangle(column, layer, column + 1, layer, column + 1, layer + 1);
            Triangle(column, layer, column + 1, layer + 1, column, layer + 1);
        }

        (Vector3 Point, Color Color) EastBank(float x, float z)
        {
            for (var layer = 0; layer < 3; layer++)
            {
                var near = ridge[columns - 1, layer];
                var far = ridge[columns - 1, layer + 1];
                if (z > near.Z || z < far.Z) continue;
                var t = (z - near.Z) / (far.Z - near.Z);
                var oldEdge = near.Lerp(far, t);
                // Only the river apron extends past x=120; the old ridgeline
                // and its silhouette remain at their original coordinates.
                var height = Mathf.Lerp(oldEdge.Y, -3f,
                    Mathf.SmoothStep(0f, 1f, Mathf.Clamp((x - 120f) / 18f, 0f, 1f)));
                return (new Vector3(x, height, z), color[columns - 1, layer].Lerp(color[columns - 1, layer + 1], t));
            }
            throw new InvalidOperationException("The W04 river apron must join the existing panorama edge.");
        }

        var apronRows = Enumerable.Range(0, 20).Select(index => -74f + index)
            .Append(ridge[columns - 1, 1].Z).OrderBy(z => z).ToArray();
        for (var x = 120f; x < 138f; x += 1.5f)
        for (var row = 0; row + 1 < apronRows.Length; row++)
        {
            var a = EastBank(x, apronRows[row]);
            var b = EastBank(x + 1.5f, apronRows[row]);
            var c = EastBank(x + 1.5f, apronRows[row + 1]);
            var d = EastBank(x, apronRows[row + 1]);
            Emit([a, c, b]);
            Emit([a, d, c]);
        }
        // Join the ridge's 1.5 m knots to the exact 1 m edge of the walkable
        // meadow. Cache just two rows, including the turn into the inlet.
        var previousRow = new (Vector3 Point, Color Color, bool Wet)[259];
        var nextRow = new (Vector3 Point, Color Color, bool Wet)[259];
        var meadowEdge = Enumerable.Range(-120, nextRow.Length).Select(x => CommonGroundHeightAt(x, GroundMinZ)).ToArray();
        // Halve the step on the exposed slope only. The meadow and house
        // retain their knots, including the original colour at the ridge seam.
        for (var row = 0; row <= 21; row++)
        {
            var offset = row <= 6 ? row * 1.25f : (row - 3) * 2.5f;
            var z = -55f + offset;
            for (var i = 0; i < nextRow.Length; i++)
            {
                var x = i - 120f;
                if (row == 0) x = 1.5f * Mathf.Round(x / 1.5f);
                var knot = Mathf.Clamp(Mathf.RoundToInt((x + 120f) / 1.5f), 0, columns - 1);
                var y = Mathf.Lerp(ridge[knot, 0].Y, meadowEdge[i], offset / 45f);
                if (row is > 0 and < 5)
                {
                    var hummock = .22f * Mathf.Sin(.53f * x + .35f * offset) + .14f * Mathf.Cos(1.31f * x - .62f * offset);
                    var open = Mathf.SmoothStep(8f, 13f, Mathf.Abs(x + 4.2f));
                    y += Mathf.Min(hummock, open * .36f) * (1f - Mathf.SmoothStep(1.25f, 6.25f, offset))
                        * (1f - Mathf.SmoothStep(70f, 95f, x));
                }
                var light = .5f + .5f * Mathf.Sin(.19f * x + .24f * z) * Mathf.Sin(.51f * x - .12f * z);
                var tint = row == 0 ? color[knot, 0] :
                    new Color(.035f, .065f, .042f).Lerp(new Color(.146f, .160f, .059f), light);
                nextRow[i] = BankPoint(new Vector3(x, y, z), tint);
                if (i == 0 || row == 0) continue;
                BankTriangle(previousRow[i - 1], previousRow[i], nextRow[i]);
                BankTriangle(previousRow[i - 1], nextRow[i], nextRow[i - 1]);
            }
            (previousRow, nextRow) = (nextRow, previousRow);
        }
        surface.GenerateNormals();
        water.GenerateNormals();
        _commonRiverWaterMesh = water.Commit();
        return surface.Commit();
    }

    private void BuildCommonDistantWater()
    {
        var reflection = new ShaderMaterial { Shader = new Shader { Code = CommonRiverShader } };
        reflection.SetShaderParameter("exposure", VillageSeason.Night ? .20f : 1f);
        var water = new MeshInstance3D
        {
            Name = "CommonDistantWater",
            Mesh = _commonRiverWaterMesh,
            Position = new Vector3(117f, RiverLevel, -63f),
            MaterialOverride = reflection,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        water.SetMeta("presentationRole", "the C02 inlet turns below the house into the common C05 view");
        _world.AddChild(water);
    }

    // The entire bend is only about 23 pixels deep through the C05 lens.
    // Filter the small waves separately, before they can shimmer at walking FOV.
    private const string CommonRiverShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, fog_disabled;
        uniform float exposure;

        void fragment() {
            float t = TIME * .29;
            float a = dot(UV, vec2(.15, .36)) + t;
            float b = dot(UV, vec2(-.29, .57)) - t * .76;
            float c = dot(UV, vec2(.86, 1.19)) + 1.35 * sin(a) - t * 2.6;
            float swell = 1.0 - smoothstep(2.1, 4.0, fwidth(a));
            float detail = 1.0 - smoothstep(.9, 3.0, fwidth(b));
            float ripple = sin(c) * (1.0 - smoothstep(1.0, 3.0, fwidth(c)));
            vec2 slope = .017 * vec2(.42, 1.0) * cos(a) * swell
                       + .013 * vec2(-.51, 1.0) * cos(b) * detail
                       + .012 * vec2(.72, 1.0) * ripple;
            vec3 wave = normalize(vec3(-slope.x, 1.0, -slope.y));
            vec3 reflected = reflect(-(INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz, wave);
            float sky = smoothstep(.009, .098, reflected.y);
            // The sun is behind the viewer. Mirror the bright gap in the
            // peach cloud bank west of the house, not a second solar disc.
            float gap = dot(reflected.xz, vec2(.995, -.10)) + .016 * ripple;
            float blush = 1.0 / (1.0 + 51.0 * gap * gap);
            float glint = 1.0 / (1.0 + 1030.0 * gap * gap);
            vec3 water = mix(vec3(.061,.108,.143), vec3(.217,.286,.368), sky);
            water = mix(water, vec3(.51,.32,.294), blush * (.18 + .59 * sky) * exposure);
            water += vec3(.93,.59,.31) * glint * (.07 + .93 * sky * sky) * exposure;

            float grove = .5 + .5 * sin(UV.x * .27 + 1.7 * sin(.09 * UV.x));
            float shadow = 1.0 - smoothstep(-48.0, -36.0, UV.y - 4.8 * grove + slope.y * 113.0);
            vec3 bank = mix(vec3(.046,.070,.072), vec3(.093,.126,.112), grove);
            float deep = smoothstep(.002, .16, UV2.x);
            ALBEDO = mix(bank, water, deep * (1.0 - .88 * shadow)) * exposure;
        }
        """;

    private void BuildCommonDistantSubjects()
    {
        BuildKaraComponents(
        [
            ("DistantForestMass_Tall", "CommonForestMassTall", new Vector3(-48f, 2f, -62f), -4f, Vector3.One * .90f),
            // Stagger the low mass behind the nearer trees.
            ("DistantForestMass_Low", "CommonForestMassLow", new Vector3(-90.292f, 2.3424f, -63.5656f), 0f, Vector3.One * .88f),
            // Root the opposite silhouette in the narrow raised bank, beyond
            // the water. Keep the centre of the composition open to the house.
            ("DistantForestMass_Tall", "CommonRiverGrove", new Vector3(36f, 1.48f, -53.1f), -2f, new Vector3(.88f, .73f, .69f))
        ]);
    }

    private void BuildCommonFoliage()
    {
        BuildCommonEntryBirch();
        BuildKaraComponents(
        [
            ("MixedTreeCluster_Left", "C01NearMixedTrees", new Vector3(-39f, CommonGroundHeightAt(-39f, 24f), 24f), -12f, Vector3.One * .92f),
            ("BirchEdgeMass", "C02NearBirchEdge", new Vector3(39f, CommonGroundHeightAt(39f, 35f), 35f), 15f, Vector3.One * .95f),
            ("CrookedPineMass", "C06FarCrookedPines", new Vector3(-57f, CommonGroundHeightAt(-57f, 123f), 123f), 9f, Vector3.One * .82f)
        ]);
    }

    private void BuildCommonEntryBirch()
    {
        // The uphill tree marks the fork when the player turns inland.
        // Its lowest spray bends towards the viewer, clear of the fork.
        const float x = 5.9f, z = 5.2f;
        var birch = new StaticBody3D
        {
            Name = "C00BankBirch", CollisionLayer = 1u, CollisionMask = 1u,
            Position = new Vector3(x, CommonGroundHeightAt(x, z) - .20f, z),
            Basis = new Basis(Vector3.Back, Mathf.DegToRad(-10f)) * new Basis(Vector3.Up, Mathf.DegToRad(92f))
        };
        _world.AddChild(birch);
        birch.AddChild(new CollisionShape3D
        {
            Name = "LeaningTrunk", Position = Vector3.Up * 1.8f,
            Shape = new CylinderShape3D { Radius = .32f, Height = 3.6f }
        });

        var source = ResourceLoader.Load<PackedScene>(CommonBirchPath).Instantiate<Node3D>();
        Mesh Tier(int lod) => FindCommonNode<MeshInstance3D>(source, $"WinterBirch_LOD{lod}")?.Mesh
            ?? throw new InvalidOperationException($"Missing rooted birch LOD{lod} in {CommonBirchPath}.");
        Mesh near, far;
        try { near = Tier(0); far = Tier(1); }
        finally { source.Free(); }
        var size = new Vector3(10f, 13.6f, 10f);
        var bounds = near.GetAabb().Merge(far.GetAabb());
        var split = GraphicsQuality.Low ? 0f : 24f;
        if (split > 0f)
            birch.AddChild(new MeshInstance3D
            {
                Name = "BirchNear", Mesh = near, Scale = size, CustomAabb = bounds,
                VisibilityRangeEnd = split, VisibilityRangeEndMargin = 0f
            });
        birch.AddChild(new MeshInstance3D
        {
            Name = "BirchFar", Mesh = far, Scale = size, CustomAabb = bounds,
            VisibilityRangeBegin = split, VisibilityRangeBeginMargin = 0f
        });

        // The shared crown finder covers the upper tree. These lower forks on
        // the same rooted mesh are the ones actually visible at eye level.
        var tips = Act1ConnectedWorld.ForestBranchTips(far);
        Vector3[] forks =
        [
            new(.142f, .236f, -.129f), new(.206f, .281f, -.166f), new(.251f, .255f, -.028f),
            new(.175f, .333f, -.112f), new(.220f, .374f, .084f), new(-.141f, .355f, -.005f),
            new(-.211f, .425f, -.006f), new(.040f, .422f, .069f)
        ];
        var leaves = Act1ConnectedWorld.ForestLeafCluster();
        if (leaves.SurfaceGetMaterial(0) is ShaderMaterial summer)
        {
            summer.SetShaderParameter("shade", new Color("244937"));
            summer.SetShaderParameter("sun", new Color("8ba554"));
        }
        var crown = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = leaves,
            InstanceCount = tips.Length + forks.Length
        };
        for (int i = 0; i < crown.InstanceCount; i++)
        {
            var upper = i >= forks.Length;
            var point = upper ? tips[i - forks.Length] * new Vector3(.84f, .94f, .84f) : forks[i];
            var width = upper ? 4.4f + .38f * (i % 3) : 1.55f + .18f * i;
            var span = new Vector3(width, width * (upper ? 1.1f : .63f), width * .81f);
            crown.SetInstanceTransform(i, new Transform3D(
                new Basis(Vector3.Up, 2.4f * i) * Basis.FromScale(span), point * size));
        }
        birch.AddChild(new MultiMeshInstance3D
        {
            Name = "SummerSprays", Multimesh = crown, ExtraCullMargin = .24f,
            CastShadow = GraphicsQuality.Low ? GeometryInstance3D.ShadowCastingSetting.Off
                : GeometryInstance3D.ShadowCastingSetting.On
        });

        const float bankX = -9.7f, bankZ = -9.3f;
        var bank = (StaticBody3D)birch.Duplicate(0);
        bank.Name = "C00PrintBirch";
        bank.Position = new Vector3(bankX, CommonGroundHeightAt(bankX, bankZ) - .20f, bankZ);
        bank.Basis = new Basis(Vector3.Back, Mathf.DegToRad(13f)) * new Basis(Vector3.Up, Mathf.DegToRad(-82f));
        // Keep a gap beside the upright trunk for the sight line from the crest.
        foreach (var child in bank.GetChildren())
            if (child is GeometryInstance3D growth) growth.Scale *= new Vector3(1f, 1.2f, .55f);
        _world.AddChild(bank);
    }

    private void BuildKaraComponents((string Source, string Name, Vector3 Position, float Yaw, Vector3 Scale)[] placements)
    {
        if (!ResourceLoader.Exists(KaraForestKitPath))
            throw new InvalidOperationException($"The authored W04 forest-edge kit is missing: {KaraForestKitPath}");
        var packed = ResourceLoader.Load<PackedScene>(KaraForestKitPath)
            ?? throw new InvalidOperationException($"The authored W04 forest-edge kit could not load: {KaraForestKitPath}");
        var importedRoot = packed.Instantiate<Node3D>()
            ?? throw new InvalidOperationException($"The authored W04 forest-edge kit has no Node3D root: {KaraForestKitPath}");

        foreach (var placementData in placements)
        {
            var source = FindCommonNode<Node3D>(importedRoot, placementData.Source)
                ?? throw new InvalidOperationException($"The W04 forest-edge kit is missing {placementData.Source}.");
            var clone = source.Duplicate() as Node3D
                ?? throw new InvalidOperationException($"The W04 forest-edge component could not be duplicated: {placementData.Source}");
            var basis = Act1ConnectedWorld.ComposeImportedAncestorBasis(source);
            Act1ConnectedWorld.ClearExtractedSceneOwnership(clone);
            clone.Transform = new Transform3D(basis, Vector3.Zero);
            clone.SetMeta("assetSource", KaraForestKitPath);
            clone.SetMeta("authoredComponent", placementData.Source);
            clone.SetMeta("collisionOwner", "none; imported kit is documented presentation-only");

            var placement = new Node3D
            {
                Name = placementData.Name,
                Position = placementData.Position,
                RotationDegrees = new Vector3(0f, placementData.Yaw, 0f),
                Scale = placementData.Scale
            };
            placement.SetMeta("assetSource", KaraForestKitPath);
            _world.AddChild(placement);
            placement.AddChild(clone);
        }
        importedRoot.Free();
    }

    private void BuildCommonHouse()
    {
        if (!ResourceLoader.Exists(HouseKitPath))
            throw new InvalidOperationException($"The authored W04 house kit is missing: {HouseKitPath}");
        var packed = ResourceLoader.Load<PackedScene>(HouseKitPath)
            ?? throw new InvalidOperationException($"The authored W04 house kit could not load: {HouseKitPath}");
        var importedRoot = packed.Instantiate<Node3D>()
            ?? throw new InvalidOperationException($"The authored W04 house kit has no Node3D root: {HouseKitPath}");
        var component = FindCommonNode<Node3D>(importedRoot, "HeroHouse_TimberPlaster")
            ?? throw new InvalidOperationException("The W04 house kit is missing HeroHouse_TimberPlaster.");
        var sourceParent = component.GetParent()
            ?? throw new InvalidOperationException("The W04 HeroHouse component has no imported parent.");
        var importedBasis = Act1ConnectedWorld.ComposeImportedAncestorBasis(component);
        sourceParent.RemoveChild(component);
        Act1ConnectedWorld.ClearExtractedSceneOwnership(component);
        importedRoot.Free();

        // The kit origin is off-centre. Pivot the +Z street facade about the actual footing.
        var target = _world.GetNode<Marker3D>("C03FrameWitness").Position;
        var footing = new Vector3(1.658f, 0f, -2.634f);
        var turn = new Basis(Vector3.Up, Mathf.DegToRad(26f));
        var placement = new Node3D
        {
            Name = "CommonHousePlacement",
            Transform = new Transform3D(turn, new Vector3(target.X, CommonHouseGround, target.Z) - turn * (importedBasis * footing))
        };
        placement.SetMeta("assetSource", HouseKitPath);
        placement.SetMeta("componentSource", "HeroHouse_TimberPlaster");
        _world.AddChild(placement);
        component.Transform = new Transform3D(importedBasis, Vector3.Zero);
        placement.AddChild(component);

        // The kit's log and trim slots are white placeholders. Only some logs have UVs.
        // At this distance the roof, log courses and casings read as broad bands of tone.
        static StandardMaterial3D Finish(string tint) => new()
        {
            AlbedoColor = Color.FromHtml(tint),
            Roughness = .88f,
            MetallicSpecular = .16f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        var finishes = new Dictionary<string, Material>(StringComparer.Ordinal)
        {
            ["URMAN_Hero_Log"] = Finish("74503a"),
            ["URMAN_Hero_LogEnd"] = Finish("987450"),
            ["URMAN_Hero_Trim_Teal"] = Finish("447064"),
            ["URMAN_Hero_Trim_Ivory"] = Finish("e6d9bb"),
            ["URMAN_Roof_WetSlate"] = Finish("465565"),
            ["URMAN_Window_DimGlass"] = Finish("21333b"),
            ["URMAN_Wood_WetShadow"] = Finish("392c26")
        };
        foreach (var mesh in FindCommonNodes<MeshInstance3D>(component))
        {
            if (IsCommonWinterDecoration(mesh.Name.ToString()))
            {
                mesh.Visible = false;
                mesh.SetMeta("seasonalFilter", "only confirmed snow caps and icicles removed from the summer copy");
                continue;
            }
            if (mesh.Mesh is not { } geometry) continue;
            for (var surface = 0; surface < geometry.GetSurfaceCount(); surface++)
                if (geometry.SurfaceGetMaterial(surface) is { } source
                    && finishes.TryGetValue(source.ResourceName, out var finish))
                    mesh.SetSurfaceOverrideMaterial(surface, finish);
        }

        var body = new StaticBody3D { Name = "CommonHouseBody", CollisionLayer = 1u, CollisionMask = 1u };
        body.SetMeta("contactPolicy", "actual imported HeroHouse LOD0 surfaces; door leaf and street glazing excluded");
        body.SetMeta("footstepSurface", "wood");
        _world.AddChild(body);
        var glass = FindCommonNode<MeshInstance3D>(component, "HeroHouse_Street_Window1_Glass_LOD0");
        var contacts = 0;
        foreach (var mesh in FindCommonNodes<MeshInstance3D>(component))
        {
            var name = mesh.Name.ToString();
            if (mesh.Mesh is null || !name.EndsWith("_LOD0", StringComparison.Ordinal)
                || name.Contains("DoorClosed", StringComparison.Ordinal)
                || IsCommonWinterDecoration(name) || ReferenceEquals(mesh, glass)) continue;
            var faces = mesh.Mesh.GetFaces();
            if (faces.Length < 3) continue;
            body.AddChild(Act1ConnectedWorld.AuthoredSurfaceContact(body, mesh));
            contacts++;
        }
        if (contacts == 0) throw new InvalidOperationException("The W04 imported hero house produced no authored collision surfaces.");
        body.SetMeta("authoredContactSurfaceCount", contacts);
    }

    private void BuildCommonCaptionDesk()
    {
        const float x = 28f;
        const float z = 143f;
        var desk = new StaticBody3D
        {
            Name = "C07CaptionDesk",
            Position = new Vector3(x, CommonGroundHeightAt(x, z), z),
            CollisionLayer = 1u,
            CollisionMask = 1u
        };
        desk.SetMeta("presentationRole", "physical writing table set clear of both C05-C07 and C07-C08 links");
        desk.SetMeta("footstepSurface", "wood");
        _world.AddChild(desk);
        var wood = RuralPropMaterials.Surface("wood", "765b43");
        var paper = RuralPropMaterials.Surface("cloth", "e3d7bd");
        AddCommonSolidBlock(desk, "CaptionDeskTop", new Vector3(1.72f, .09f, 1.12f),
            new Vector3(0f, .84f, 0f), wood, .012f);
        foreach (var legX in new[] { -.72f, .72f })
        foreach (var legZ in new[] { -.43f, .43f })
            AddCommonSolidBlock(desk, "CaptionDeskLeg", new Vector3(.12f, .80f, .12f),
                new Vector3(legX, .40f, legZ), wood, .01f);
        var note = RuralPropGeometry.Block(desk, "BlankCaptionPaper", new Vector3(.72f, .018f, .48f),
            new Vector3(-.10f, .894f, .02f), paper, .006f, new Vector3(0f, -4f, 0f));
        _commonNoteInk = new Label3D
        {
            Name = "MyWrittenCaption", Position = note.Position + Vector3.Up * .011f,
            RotationDegrees = new Vector3(-90f, -4f, 0f), FontSize = 38, PixelSize = .0007f,
            Width = 880, AutowrapMode = TextServer.AutowrapMode.Arbitrary,
            OutlineSize = 0, Shaded = true, DoubleSided = false,
            Modulate = Color.FromHtml("343a38"), Visible = false
        };
        desk.AddChild(_commonNoteInk);
        RuralPropGeometry.Tube(desk, "CaptionPencil", new Vector3(.38f, .90f, -.18f),
            new Vector3(.46f, .90f, .12f), .008f, RuralPropMaterials.Surface("wood", "8f775b"), 8);
        desk.AddChild(new CollisionShape3D
        {
            Name = "BlankCaptionPaperContact",
            Shape = new BoxShape3D { Size = new Vector3(.72f, .018f, .48f) },
            Transform = note.Transform
        });

        var paperWitness = new Marker3D
        {
            Name = "CaptionPaperInteractionWitness",
            Position = new Vector3(-.10f, .916f, .02f)
        };
        paperWitness.SetMeta("presentationRole", "actual blank-caption paper surface, 1.3 cm above the paper top");
        desk.AddChild(paperWitness);
        BuildCommonCaptionSpread(desk);
    }

    private void AddCommonWitness(string name, Vector3 position, string role, string viewContract)
    {
        var witness = new Marker3D { Name = name, Position = position };
        witness.SetMeta("presentationRole", role);
        witness.SetMeta("viewContract", viewContract);
        _world.AddChild(witness);
    }

    private static MeshInstance3D AddCommonSolidBlock(
        Node3D parent, string name, Vector3 size, Vector3 at, Material material, float bevel = .01f,
        Vector3? rotationDegrees = null)
    {
        var rotation = rotationDegrees ?? Vector3.Zero;
        var mesh = RuralPropGeometry.Block(parent, name, size, at, material, bevel, rotation);
        if (parent is StaticBody3D body)
            body.AddChild(new CollisionShape3D
            {
                Name = name + "Contact",
                Shape = new BoxShape3D { Size = size },
                Position = at,
                RotationDegrees = rotation
            });
        return mesh;
    }

    private static bool IsCommonWinterDecoration(string name) =>
        name.Contains("RoofSnow", StringComparison.Ordinal)
        || name.Contains("PorchRoofSnow", StringComparison.Ordinal)
        || name.Contains("Icicle", StringComparison.Ordinal);

    private static T? FindCommonNode<T>(Node root, string name) where T : Node
    {
        if (root is T typed && root.Name.ToString() == name) return typed;
        foreach (var child in root.GetChildren())
        {
            var found = FindCommonNode<T>(child, name);
            if (found is not null) return found;
        }
        return null;
    }

    private static IEnumerable<T> FindCommonNodes<T>(Node root) where T : Node
    {
        foreach (var child in root.GetChildren())
        {
            if (child is T typed) yield return typed;
            foreach (var nested in FindCommonNodes<T>(child)) yield return nested;
        }
    }
}
