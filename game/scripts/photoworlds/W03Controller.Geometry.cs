using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Urman.Godot;

public partial class W03Controller
{
    private const string HouseKitScenePath = "res://assets/models/act1/urman_village_exterior_kit.glb";
    private const string HouseForestEdgeScenePath = "res://assets/models/act1/urman_kara_forest_edge_kit.glb";
    private const string HeroHouseRootName = "HeroHouse_TimberPlaster";
    private const uint ShutterBounceLayer = 1u << 14;
    private const float HouseGroundMinX = -48f;
    private const float HouseGroundMaxX = 48f;
    private const float HouseGroundMinZ = -8f;
    private const float HouseGroundMaxZ = 94f;
    private const float HouseGroundStep = .75f;

    private static readonly Vector2[][] HouseWalkRoutes =
    [
        [new(0, 0), new(0, 7), new(0, 10), new(0, 8.6f), new(-9.5f, 8.6f), new(-10, 20)],
        [new(0, 10), new(0, 8.6f), new(3.5f, 8.6f), new(6.6f, 12), new(8.2f, 14.5f), new(9.3f, 17.4f), new(10, 20)],
        [new(-10, 20), new(-10, 21.25f), new(-13.5f, 22.4f), new(-18.5f, 25.4f), new(-23.5f, 28.8f), new(-25, 30)],
        [new(-25, 30), new(-25, 34), new(-25, 38)],
        [new(-25, 48), new(-25, 43), new(-25, 38)],
        [new(-25, 38), new(-20, 38), new(-14, 38), new(-8, 38), new(-2, 38), new(4, 38), new(10, 38), new(16, 38), new(22, 38), new(26, 39), new(28, 40)],
        [new(28, 40), new(29.3f, 43), new(30, 46.5f), new(30, 50), new(30, 53)],
        [new(30, 53), new(27, 58), new(23, 62), new(18, 67), new(12, 72)],
        [new(12, 72), new(8.5f, 76), new(4.3f, 80), new(0, 83)]
    ];

    private Node3D _world = null!;
    private Aabb? _houseRoomBounds;

    private void BuildHouseWorld()
    {
        _world = new Node3D { Name = "W03World", Visible = true };
        _world.SetMeta("presentationRole", "walkable summer courtyard; paired doors lead to the same H04 garden");
        AddChild(_world);

        var house = BuildImportedHeroHouse();
        BuildHouseGround();
        BuildHouseDistantTreeLine();
        BuildGardenVerge();
        BuildOrchardOverhang();
        BuildHousePassageFrames();
        BuildHouseYardFences();
        BuildH04AppleTree();
        BuildH04GardenTable();
        BuildH04GardenChair();
        BuildH07ShadeTree();
        BuildH07GardenBench();
        BuildH05PhotographerStudy();
        BuildH06Window();
        BuildH05OrchardEdge();
        BuildHouseShutter(house);
    }

    private void BuildHouseGround()
    {
        var columns = Mathf.RoundToInt((HouseGroundMaxX - HouseGroundMinX) / HouseGroundStep) + 1;
        var rows = Mathf.RoundToInt((HouseGroundMaxZ - HouseGroundMinZ) / HouseGroundStep) + 1;
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        var faces = new List<Vector3>((columns - 1) * (rows - 1) * 6);
        var points = new Vector3[columns * rows];

        Vector3 Point(int column, int row)
        {
            var x = HouseGroundMinX + column * HouseGroundStep;
            var z = HouseGroundMinZ + row * HouseGroundStep;
            return new Vector3(x, HouseGroundHeightAt(x, z), z);
        }

        Vector3 NormalAt(Vector3 point)
        {
            const float delta = .20f;
            var dx = (HouseGroundHeightAt(point.X + delta, point.Z)
                - HouseGroundHeightAt(point.X - delta, point.Z)) / (2f * delta);
            var dz = (HouseGroundHeightAt(point.X, point.Z + delta)
                - HouseGroundHeightAt(point.X, point.Z - delta)) / (2f * delta);
            return new Vector3(-dx, 1f, -dz).Normalized();
        }

        // Share the painted ground samples between adjacent triangles. Keep
        // the original unindexed face order for the physical support below.
        for (var row = 0; row < rows; row++)
        for (var column = 0; column < columns; column++)
        {
            var point = Point(column, row);
            points[row * columns + column] = point;
            surface.SetNormal(NormalAt(point));
            surface.SetColor(HouseGroundColor(point.X, point.Z));
            surface.SetUV(new Vector2(point.X, point.Z) * .12f);
            surface.AddVertex(point);
        }

        void Emit(int a, int b, int c)
        {
            surface.AddIndex(a);
            surface.AddIndex(b);
            surface.AddIndex(c);
            faces.Add(points[a]);
            faces.Add(points[b]);
            faces.Add(points[c]);
        }

        for (var row = 0; row + 1 < rows; row++)
        for (var column = 0; column + 1 < columns; column++)
        {
            var a = row * columns + column;
            var b = a + columns;
            var c = a + 1;
            var d = b + 1;
            // Keep the same clockwise upward ground winding used by W02.
            Emit(a, d, b);
            Emit(a, c, d);
        }

        var terrain = new MeshInstance3D
        {
            Name = "W03GroundSurface",
            Layers = 1u | ShutterBounceLayer,
            Mesh = surface.Commit(),
            MaterialOverride = HouseGroundMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        terrain.SetMeta("presentationRole", "continuous planted ground with broad stone-and-earth walk links");
        terrain.SetMeta("footstepSurface", "grass");
        _world!.AddChild(terrain);

        var body = new StaticBody3D
        {
            Name = "W03GroundBody",
            CollisionLayer = 1u,
            CollisionMask = 1u
        };
        body.SetMeta("contactPolicy", "same authored height field as W03GroundSurface and the player guard");
        body.SetMeta("footstepSurface", "grass");
        _world.AddChild(body);
        body.AddChild(new CollisionShape3D
        {
            Name = "W03GroundTriangles",
            Shape = new ConcavePolygonShape3D { BackfaceCollision = true, Data = faces.ToArray() }
        });
    }

    private static float HouseSmoothRange(float from, float to, float value) =>
        Mathf.SmoothStep(0f, 1f, Mathf.Clamp((value - from) / (to - from), 0f, 1f));

    private void BuildHouseDistantTreeLine()
    {
        var packed = ResourceLoader.Load<PackedScene>(HouseForestEdgeScenePath)
            ?? throw new InvalidOperationException("The W03 distant forest kit is missing.");
        var source = packed.Instantiate<Node3D>();
        using var mixed = new OrchardCrown(3553, distant: true);
        using var birches = new OrchardCrown(3557, distant: true);
        try
        {
            (string Name, Vector3 Position, float Yaw, Vector3 Scale)[] placements =
            [
                ("MixedTreeCluster_Left", new(-57f, 0f, 104f), -14f, Vector3.One * 1.65f),
                ("BirchEdgeMass", new(-43f, 0f, 107f), 20f, Vector3.One * 1.27f),
                ("MixedTreeCluster_Right", new(-29f, 0f, 103f), 163f, Vector3.One * 1.55f),
                ("MixedTreeCluster_Left", new(-15f, 0f, 111f), 22f, Vector3.One * 1.72f),
                ("BirchEdgeMass", new(0f, 0f, 104f), -26f, Vector3.One * 1.32f),
                ("MixedTreeCluster_Right", new(15f, 0f, 108f), 181f, Vector3.One * 1.68f),
                ("MixedTreeCluster_Left", new(30f, 0f, 103f), -10f, Vector3.One * 1.58f),
                ("BirchEdgeMass", new(44f, 0f, 110f), 25f, Vector3.One * 1.30f),
                ("MixedTreeCluster_Right", new(58f, 0f, 106f), -169f, Vector3.One * 1.72f),
                ("MixedTreeCluster_Left", new(-60f, 0f, 3f), -85f, Vector3.One * 1.67f),
                ("MixedTreeCluster_Right", new(-64f, 0f, 25f), 90f, Vector3.One * 1.58f),
                ("BirchEdgeMass", new(-62f, 0f, 48f), 64f, Vector3.One * 1.30f),
                ("MixedTreeCluster_Left", new(-65f, 0f, 71f), 95f, Vector3.One * 1.70f),
                ("MixedTreeCluster_Right", new(-58f, 0f, 91f), -98f, Vector3.One * 1.60f),
                ("MixedTreeCluster_Right", new(59f, 0f, 12f), 86f, Vector3.One * 1.65f),
                ("MixedTreeCluster_Left", new(64f, 0f, 34f), -93f, Vector3.One * 1.54f),
                ("BirchEdgeMass", new(62f, 0f, 57f), -112f, Vector3.One * 1.32f),
                ("MixedTreeCluster_Right", new(66f, 0f, 78f), -79f, Vector3.One * 1.72f),
                ("MixedTreeCluster_Left", new(58f, 0f, 94f), 108f, Vector3.One * 1.62f),
                // Continue the grove behind the house so a turn never reveals
                // an abrupt edge or a row of isolated horizon props.
                ("MixedTreeCluster_Left", new(-39f, 0f, -18f), 176f, Vector3.One * 1.55f),
                ("BirchEdgeMass", new(-19f, 0f, -26f), 160f, Vector3.One * 1.30f),
                ("MixedTreeCluster_Right", new(2f, 0f, -21f), 181f, Vector3.One * 1.68f),
                ("MixedTreeCluster_Left", new(23f, 0f, -29f), 194f, Vector3.One * 1.60f),
                ("BirchEdgeMass", new(42f, 0f, -17f), 154f, Vector3.One * 1.35f)
            ];
            foreach (var (name, position, yaw, scale) in placements)
            {
                var component = FindNamedNode<Node3D>(source, name)
                    ?? throw new InvalidOperationException($"The W03 distant forest kit is missing {name}.");
                var placement = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(yaw)) * Basis.FromScale(scale), position);
                // Use the kit's actual stands and stem heights. Grow the fork
                // and all its leaves from one ground sample on the sloping rim.
                foreach (var part in component.GetChildren().OfType<MeshInstance3D>())
                {
                    var partName = part.Name.ToString();
                    if (part.Mesh is not { } mesh || !partName.Contains("Trunk", StringComparison.Ordinal)) continue;
                    var bounds = placement * part.Transform * mesh.GetAabb();
                    var foot = bounds.GetCenter();
                    foot.Y = MeadowHeight(foot.X, foot.Z);
                    bool pale = partName.Contains("PaleTrunk", StringComparison.Ordinal);
                    (pale ? birches : mixed).RidgeTree(foot, bounds.Size.Y, pale);
                }
                // A staggered second depth breaks up the evenly spaced stands.
                var outward = (position - new Vector3(0, 0, 43)).Normalized();
                float phase = Mathf.Sin(position.X * .63f + position.Z * .87f);
                var back = position + outward * (6f + 2f * phase) + outward.Cross(Vector3.Up) * (5.6f + phase);
                back.Y = MeadowHeight(back.X, back.Z);
                mixed.RidgeTree(back, (3.85f + 1.48f * phase) * scale.Y, false);
            }
        }
        finally
        {
            source.Free();
        }

        var forest = new Node3D { Name = "DistantSummerTreeLine" };
        var paleGrove = new Node3D { Name = "Birches" };
        _world.AddChild(forest);
        forest.AddChild(paleGrove);
        mixed.Publish(forest, OrchardLeaves(), 0f);
        birches.Publish(paleGrove, OrchardLeaves(), 0f, PainterlyMaterialLibrary.ForColor("aba58a", "bark_birch", sheltered: true));

        // Continue all four edges on a coarser grid. The rim samples the same
        // height as the yard and never extends its collision or guard bounds.
        using var apron = new SurfaceTool();
        apron.Begin(Mesh.PrimitiveType.Triangles);
        const float spacing = HouseGroundStep * 4f;
        const int border = 20;
        var width = Mathf.RoundToInt((HouseGroundMaxX - HouseGroundMinX) / spacing);
        var depth = Mathf.RoundToInt((HouseGroundMaxZ - HouseGroundMinZ) / spacing);
        var stride = width + border * 2 + 1;
        for (var row = -border; row <= depth + border; row++)
        for (var col = -border; col <= width + border; col++)
        {
            var x = HouseGroundMinX + spacing * col;
            var z = HouseGroundMinZ + spacing * row;
            var dx = MeadowHeight(x - 1, z) - MeadowHeight(x + 1, z);
            var dz = MeadowHeight(x, z - 1) - MeadowHeight(x, z + 1);
            apron.SetNormal(new Vector3(dx, 2, dz).Normalized());
            apron.SetColor(HouseGroundColor(x, z));
            apron.SetUV(new Vector2(x, z) * .12f);
            apron.AddVertex(new Vector3(x, MeadowHeight(x, z), z));
        }
        // The eastern grade is the one non-flat edge. Match each of its
        // quarter-steps so a grazing view cannot see through the join.
        var eastEdge = stride * (depth + border * 2 + 1);
        for (var i = 0; i <= depth * 4; i++)
        {
            var x = HouseGroundMaxX;
            var z = HouseGroundMinZ + i * HouseGroundStep;
            apron.SetNormal(Vector3.Up);
            apron.SetColor(HouseGroundColor(x, z));
            apron.SetUV(new Vector2(x, z) * .12f);
            apron.AddVertex(new Vector3(x, HouseGroundHeightAt(x, z), z));
        }
        for (var row = -border; row < depth + border; row++)
        for (var col = -border; col < width + border; col++)
        {
            if (row >= 0 && row < depth && col >= 0 && col < width) continue;
            var a = (row + border) * stride + col + border;
            if (col == width && row >= 0 && row < depth)
            {
                for (var i = 0; i < 4; i++)
                {
                    apron.AddIndex(eastEdge + row * 4 + i);
                    apron.AddIndex(a + stride + 1);
                    apron.AddIndex(eastEdge + row * 4 + i + 1);
                }
            }
            else
            {
                apron.AddIndex(a);
                apron.AddIndex(a + stride + 1);
                apron.AddIndex(a + stride);
            }
            apron.AddIndex(a);
            apron.AddIndex(a + 1);
            apron.AddIndex(a + stride + 1);
        }
        _world.AddChild(new MeshInstance3D
        {
            Name = "DistantSummerMeadow",
            Mesh = apron.Commit(),
            MaterialOverride = _world.GetNode<MeshInstance3D>(HouseGroundSurfaceName).MaterialOverride,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private float MeadowHeight(float x, float z)
    {
        var outside = Mathf.Max(Mathf.Abs(x) - HouseGroundMaxX, Mathf.Max(HouseGroundMinZ - z, z - HouseGroundMaxZ));
        var rise = HouseSmoothRange(0, 27, outside);
        var ridge = 3.5f + 1.32f * Mathf.Sin(x * .096f + z * .063f) + .98f * Mathf.Sin(z * .135f - x * .084f);
        return HouseGroundHeightAt(x, z) + rise * ridge;
    }

    private float HouseGroundHeightAt(float x, float z)
    {
        var frontRise = HouseSmoothRange(0f, 10f, z);
        var frontFall = 1f - HouseSmoothRange(20f, 31f, z);
        var houseReach = 1f - HouseSmoothRange(11f, 19f, Mathf.Abs(x));
        var houseYard = .30f * frontRise * frontFall * houseReach;

        var eastwardYardGrade = .20f
            * HouseSmoothRange(-25f, 28f, x)
            * HouseSmoothRange(32f, 36f, z)
            * (1f - HouseSmoothRange(56f, 64f, z));
        var ground = Mathf.Max(houseYard, eastwardYardGrade);

        // The same actual inner wall bounds own shelter and the raised floor.
        // Feather outside those bounds; the full room remains at its real floor.
        if (_houseRoomBounds is not { } room) return ground;
        var roomX = HouseSmoothRange(room.Position.X - .60f, room.Position.X, x)
            * (1f - HouseSmoothRange(room.End.X, room.End.X + .60f, x));
        var roomZ = HouseSmoothRange(room.Position.Z - .60f, room.Position.Z, z)
            * (1f - HouseSmoothRange(room.End.Z, room.End.Z + .60f, z));
        var roomFloor = roomX * roomZ;
        return Mathf.Lerp(ground, room.Position.Y, roomFloor);
    }

    private static Color HouseGroundColor(float x, float z)
    {
        var point = new Vector2(x, z);
        // The pale, most worn line goes through the middle of the opening
        // (z 5.6) before forking off the porch walk towards the second window.
        // Its last patch is a standing place, a metre short of the hinge.
        const float reach = 2.5f;
        var approach = reach;
        if (x is > -6.1f and < 2.5f && z is > -2.5f and < 11.6f)
        {
            float Distance(Vector2 a, Vector2 b) =>
                point.DistanceTo(Geometry2D.GetClosestPointToSegment(point, a, b));
            approach = Mathf.Min(Distance(Vector2.Zero, new(0, 5.9f)), Distance(new(0, 5.9f), new(-.46f, 6.89f)));
            approach = Mathf.Min(approach, Distance(new(-.46f, 6.89f), new(-1.6f, 7.98f)));
            approach = Mathf.Min(approach, Distance(new(-1.6f, 7.98f), new(-2.2f, 9.05f)));
        }
        var fringe = Mathf.Sin(1.63f * x - .86f * z) * Mathf.Cos(.79f * x + 1.36f * z);
        var wash = .5f + .30f * Mathf.Sin(x * .29f + z * .19f)
            + .20f * Mathf.Sin(z * .52f - x * .34f + fringe);
        // Preserve the distances through interpolation, then resolve the
        // broken edge of the path at the scale of the painted leaves.
        return new Color(wash, Mathf.Min(1f, HouseWalkRouteDistance(point) / reach),
            Mathf.Min(1f, approach / reach));
    }

    private const string YardSwardPath = "res://assets/textures/painterly/grass_verge_v2_albedo.png";
    private const string YardEarthPath = "res://assets/textures/painterly/damp_earth_v6_albedo.png";

    private static ShaderMaterial HouseGroundMaterial()
    {
        var material = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            uniform sampler2D sward : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
            uniform sampler2D earth : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
            varying vec2 yard;
            void vertex() {
                yard = VERTEX.xz;
            }
            void fragment() {
                vec2 warp = .056 * sin(yard.yx * vec2(.93, .69) + yard * .39);
                vec2 patch_uv = mat2(vec2(.12, .09), vec2(-.09, .12)) * yard + warp;
                vec3 mass = texture(sward, patch_uv).rgb;
                vec3 leaves = texture(sward, yard * .43 - warp).rgb;
                vec3 clay = texture(earth, yard * vec2(.31, .23) + warp).rgb;
                vec3 clods = texture(earth, patch_uv.yx * 5.9 - warp).rgb;
                float span = length(fwidth(yard));
                float near_detail = 1.0 - smoothstep(.012, .085, span);
                float edge = (mass.g - .085) * 2.2 + (leaves.g - .085) * 2.5
                    + (clods.r - .16) * 1.45 + (COLOR.r - .5) * .28;
                float worn = 1.0 - smoothstep(.42, 1.12, COLOR.g * 2.5 + edge);
                float approach = 1.0 - smoothstep(.48, 1.06, COLOR.b * 2.5 + edge * .78);
                float bare = max(.86 * worn, approach);
                vec3 green = mix(mass, leaves, .32 + .46 * near_detail)
                    * mix(vec3(.82, 1.04, .85), vec3(1.62, 1.68, .87), COLOR.r);
                // Dry, compacted clay on the high traffic line. In the grass
                // the same clods hold moisture and break up the warm dust.
                float dry = smoothstep(.09, .24, clay.r + (clods.r - .16) * .6 + .038 * approach);
                vec3 soil = mix(clay, clods, .22 + .27 * near_detail)
                    * mix(vec3(.71, .76, .86), vec3(1.64, 1.55, 1.36), dry);
                soil *= .87 + .26 * approach;
                ALBEDO = mix(green, soil, bare);
                // A few millimetres of relief from those same brush strokes.
                // Use the surface derivatives so the light follows the grade
                // without displacing the shared walkable triangles.
                float height = mix(leaves.g * .024, clods.r * .032, bare);
                vec3 dx = dFdx(VERTEX), dy = dFdy(VERTEX);
                vec3 u = cross(dy, NORMAL), v = cross(NORMAL, dx);
                float det = dot(dx, u);
                vec3 slope = (u * dFdx(height) + v * dFdy(height)) * sign(det) / max(abs(det), .000001);
                NORMAL = normalize(NORMAL - clamp(slope, vec3(-.25), vec3(.25)) * near_detail);
                ROUGHNESS = .96 - bare * (.22 - dry * .12);
                SPECULAR = .17;
            }
            """ } };
        material.SetShaderParameter("sward", ResourceLoader.Load<Texture2D>(YardSwardPath));
        material.SetShaderParameter("earth", ResourceLoader.Load<Texture2D>(YardEarthPath));
        return material;
    }

    private void BuildGardenVerge()
    {
        // A single opaque batch. Cut the grass short beside the route, leave
        // taller straw at the pickets, and keep both camera studies clear.
        var grass = new SummerVerge();
        var random = new Random(43011);
        void Tuft(Vector2 centre, float height)
        {
            if (HouseWalkRouteDistance(centre) < 1.18f
                || (Mathf.Abs(centre.X) < 7f && centre.Y is > 9f and < 20f)
                || (centre.X is > 26f and < 34f && centre.Y is > 38f and < 56f)) return;
            var origin = new Vector3(centre.X, HouseGroundHeightAt(centre.X, centre.Y), centre.Y);
            var hue = random.NextSingle();
            grass.Add(random, origin, height, hue * hue);
        }

        foreach (var route in HouseWalkRoutes)
        for (var i = 1; i < route.Length; i++)
        {
            var delta = route[i] - route[i - 1];
            var side = new Vector2(delta.Y, -delta.X).Normalized();
            for (var j = 0; j < delta.Length() * 2.5f; j++)
            {
                var patch = route[i - 1] + delta * random.NextSingle()
                    + side * ((j % 2 == 0 ? 1f : -1f) * (1.42f + random.NextSingle() * 3.2f));
                for (var k = 0; k < 5; k++)
                    Tuft(patch + Vector2.FromAngle(random.NextSingle() * Mathf.Tau) * random.NextSingle() * .65f,
                        .13f + random.NextSingle() * .23f);
            }
        }
        for (var i = 0; i < 520; i++)
        {
            var centre = i < 340
                ? new Vector2((i % 2 == 0 ? -1f : 1f) * (2.35f + random.NextSingle() * 11f), 5.13f + random.NextSingle() * .94f)
                : new Vector2(-29.62f + random.NextSingle() * .95f, 32f + random.NextSingle() * 15f);
            Tuft(centre, .16f + .37f * random.NextSingle());
        }
        grass.Plant(_world, "GardenVerge");
    }

    private static float HouseWalkRouteDistance(Vector2 point)
    {
        var closest = float.MaxValue;
        foreach (var route in HouseWalkRoutes)
        for (var index = 0; index + 1 < route.Length; index++)
        {
            var start = route[index];
            var run = route[index + 1] - start;
            var t = run.LengthSquared() < .0001f
                ? 0f
                : Mathf.Clamp((point - start).Dot(run) / run.LengthSquared(), 0f, 1f);
            closest = Mathf.Min(closest, point.DistanceTo(start + run * t));
        }

        return closest;
    }

    private Node3D BuildImportedHeroHouse()
    {
        if (!ResourceLoader.Exists(HouseKitScenePath))
            throw new InvalidOperationException($"The authored W03 house kit is missing: {HouseKitScenePath}");
        var packed = ResourceLoader.Load<PackedScene>(HouseKitScenePath)
            ?? throw new InvalidOperationException($"The authored W03 house kit could not load: {HouseKitScenePath}");
        var importedRoot = packed.Instantiate<Node3D>()
            ?? throw new InvalidOperationException($"The authored W03 house kit has no Node3D root: {HouseKitScenePath}");
        var component = FindNamedNode<Node3D>(importedRoot, HeroHouseRootName)
            ?? throw new InvalidOperationException($"The authored W03 house component is missing: {HeroHouseRootName}");
        var sourceParent = component.GetParent()
            ?? throw new InvalidOperationException($"The authored W03 house component has no GLB parent: {HeroHouseRootName}");
        var importedBasis = Act1ConnectedWorld.ComposeImportedAncestorBasis(component);
        sourceParent.RemoveChild(component);
        Act1ConnectedWorld.ClearExtractedSceneOwnership(component);
        importedRoot.Free();

        var placement = new Node3D
        {
            Name = "HeroHousePlacement",
            // The authored porch deck centre becomes H01; the street facade
            // faces the H00 approach instead of presenting the rear glazing.
            Position = new Vector3(-1.1644f, .085f, 11.546f),
            RotationDegrees = new Vector3(0f, 180f, 0f)
        };
        placement.SetMeta("assetSource", HouseKitScenePath);
        placement.SetMeta("componentSource", HeroHouseRootName);
        _world!.AddChild(placement);
        component.Transform = new Transform3D(importedBasis, Vector3.Zero);
        placement.AddChild(component);

        // Only the actual main room is enclosed. The porch and the two garden
        // passage frames remain outdoors; terrain's soft floor blend is not a
        // room boundary. Inner wall faces also follow this imported placement.
        Aabb RoomWall(string side)
        {
            var mesh = FindNamedNode<MeshInstance3D>(component, $"HeroHouse_{side}_Wall_LOD0")
                ?? throw new InvalidOperationException($"The W03 room is missing its authored {side} wall.");
            return PublicBuildingShell.Bounds(_world, mesh);
        }
        var leftWall = RoomWall("Left");
        var rightWall = RoomWall("Right");
        var rearWall = RoomWall("Rear");
        var streetWall = RoomWall("Street");
        var roomMin = new Vector3(Mathf.Min(leftWall.End.X, rightWall.End.X),
            Mathf.Max(Mathf.Max(leftWall.Position.Y, rightWall.Position.Y),
                Mathf.Max(rearWall.Position.Y, streetWall.Position.Y)), Mathf.Min(rearWall.End.Z, streetWall.End.Z));
        var roomMax = new Vector3(Mathf.Max(leftWall.Position.X, rightWall.Position.X),
            Mathf.Min(Mathf.Min(leftWall.End.Y, rightWall.End.Y),
                Mathf.Min(rearWall.End.Y, streetWall.End.Y)), Mathf.Max(rearWall.Position.Z, streetWall.Position.Z));
        if (roomMax.X <= roomMin.X || roomMax.Y <= roomMin.Y || roomMax.Z <= roomMin.Z)
            throw new InvalidOperationException("The W03 authored walls do not enclose a valid room.");
        _houseRoomBounds = new Aabb(roomMin, roomMax - roomMin);

        // The old print shows the first window next to the porch. The kit's
        // meter covers its trim. Leave both pieces out of this summer copy.
        FindNamedNode<MeshInstance3D>(component, "HeroHouse_ServiceDrop_LOD0")?.Free();
        FindNamedNode<MeshInstance3D>(component, "HeroHouse_ServiceDropInsulator_LOD0")?.Free();
        var panes = (ShaderMaterial)VillageWindowMaterials.For("W03FamilyWindow").Duplicate();
        panes.SetShaderParameter("curtain_phase", .29f);
        panes.SetShaderParameter("room_color", new Color("c4d2d7"));
        panes.SetShaderParameter("occupancy", .84f);
        panes.SetShaderParameter("frost_strength", 0f);
        panes.SetShaderParameter("television", 0f);
        panes.SetShaderParameter("lamp_energy", 0f);
        // The kit backs a .96 x 1.30 pane with a solid 1.06 x 1.40 blank.
        // Keep its painted rebate around the glass, including in the shadow pass.
        var rebate = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            varying vec2 jamb;
            void vertex() { jamb = VERTEX.xy; }
            void fragment() {
                if (abs(jamb.x) < .468 && abs(jamb.y) < .638) discard;
                ALBEDO = vec3(.24, .29, .26);
                ROUGHNESS = .78;
            }
            """ } };
        var gardenGlass = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(.55f, .69f, .72f, .16f),
            Roughness = .17f
        };
        var backing = PainterlyMaterialLibrary.ForColor("483e36", "wood_facade", sheltered: true);
        var doorPaint = PainterlyMaterialLibrary.ForColor("365673", "wood_painted_trim", sheltered: true);
        var porchOak = PainterlyMaterialLibrary.ForColor("796953", "wood_facade", sheltered: true);
        ShaderMaterial? gable = null;
        var summerMaterials = new Dictionary<string, Material>(StringComparer.Ordinal)
        {
            ["URMAN_Hero_Log"] = PainterlyMaterialLibrary.ForColor("635b54", "wood_log_uv", sheltered: true),
            ["URMAN_Hero_LogEnd"] = PainterlyMaterialLibrary.ForColor("76604e", "wood_cut", sheltered: true),
            ["URMAN_Wood_Weathered"] = PainterlyMaterialLibrary.ForColor("75583e", "wood_facade", sheltered: true),
            ["URMAN_Wood_WetShadow"] = PainterlyMaterialLibrary.ForColor("624934", "wood_facade", sheltered: true),
            ["URMAN_Hero_Trim_Teal"] = PainterlyMaterialLibrary.ForColor("657582", "wood_painted_trim", sheltered: true),
            ["URMAN_Hero_Trim_Ivory"] = PainterlyMaterialLibrary.ForColor("a7a499", "wood_painted_trim", sheltered: true),
            ["URMAN_Roof_WetSlate"] = PainterlyMaterialLibrary.ForColor("535961", "roof_metal", sheltered: true)
        };
        foreach (var mesh in FindNamedNodes<MeshInstance3D>(component))
        {
            var name = mesh.Name.ToString();
            if (name == "HeroHouse_StreetDoorClosed_LOD0")
            {
                // This copy has a walk-through portal, just as on the print.
                mesh.Visible = false;
                continue;
            }
            if (name is "HeroHouse_Street_Window2_Glass_LOD0" or "HeroHouse_Street_Window3_Glass_LOD0")
                mesh.MaterialOverride = panes;
            if (name == "HeroHouse_Street_Window1_Glass_LOD0") mesh.MaterialOverride = gardenGlass;
            if (name == "HeroHouse_Street_Window1_Recess_LOD0")
                mesh.Position += Vector3.Forward * .14f; // Leave the depth of the wall for the pot.
            if (name.StartsWith("HeroHouse_Rear_Window", StringComparison.Ordinal)
                || name.StartsWith("HeroHouse_Left_Window", StringComparison.Ordinal)
                || name.StartsWith("HeroHouse_Right_Window", StringComparison.Ordinal))
            {
                if (name.EndsWith("_Recess_LOD0", StringComparison.Ordinal)) mesh.MaterialOverride = rebate;
                if (name.EndsWith("_Glass_LOD0", StringComparison.Ordinal)) mesh.MaterialOverride = gardenGlass;
            }
            if (name == "HeroHouse_Street_Window1_Sill_LOD0")
                mesh.Layers |= ShutterBounceLayer;
            if (IsW03WinterDecoration(name))
            {
                mesh.Visible = false;
                mesh.SetMeta("seasonalFilter", "confirmed winter snow and icicle decoration hidden for the summer photo-world copy");
                continue;
            }

            if (mesh.Mesh is not { } authoredMesh) continue;
            for (var surface = 0; surface < authoredMesh.GetSurfaceCount(); surface++)
            {
                var source = authoredMesh.SurfaceGetMaterial(surface);
                if (source is null || !summerMaterials.TryGetValue(source.ResourceName, out var material)) continue;
                if (source.ResourceName == "URMAN_Hero_Log")
                {
                    // Only the rounded courses and deck have grain UVs. The
                    // gable boards run along local X, with dark chinking behind.
                    if (name.Contains("GableLog", StringComparison.Ordinal))
                    {
                        if (gable is null)
                        {
                            gable = (ShaderMaterial)PainterlyMaterialLibrary.PreserveSourceCulling(material, source).Duplicate();
                            gable.SetShaderParameter("authored_uv_texture", false);
                            gable.SetShaderParameter("local_wood_texture", true);
                        }
                        material = gable;
                    }
                    else if (name.EndsWith("_Wall_LOD0", StringComparison.Ordinal)
                        || name.EndsWith("_BoardedGable_LOD0", StringComparison.Ordinal)
                        || name.StartsWith("HeroHouse_PorchDeckSeam", StringComparison.Ordinal))
                        material = backing;
                }
                else if (source.ResourceName == "URMAN_Hero_Trim_Teal")
                {
                    if (name.StartsWith("HeroHouse_Street_Portal", StringComparison.Ordinal)) material = doorPaint;
                    else if (name.StartsWith("HeroHouse_Porch", StringComparison.Ordinal)) material = porchOak;
                }
                mesh.SetSurfaceOverrideMaterial(surface, PainterlyMaterialLibrary.PreserveSourceCulling(material, source));
            }
            if (name.Contains("_Log", StringComparison.Ordinal) || name.Contains("GableLog", StringComparison.Ordinal))
            {
                // Keep the same weathering across cuts in one course.
                var y = mesh.Position.Y;
                var tone = (.92f + .12f * Mathf.Sin(y * 16.7f))
                    * Mathf.Lerp(.64f, 1f, HouseSmoothRange(.3f, 1.12f, y));
                mesh.SetInstanceShaderParameter("instance_pigment_mul", Vector3.One * tone);
            }
        }

        var houseBody = new StaticBody3D
        {
            Name = "HeroHouseBody",
            CollisionLayer = 1u,
            CollisionMask = 1u
        };
        houseBody.SetMeta("contactPolicy", "actual imported LOD0 house faces; carved door opening remains open");
        houseBody.SetMeta("footstepSurface", "wood");
        _world.AddChild(houseBody);
        var contacts = 0;
        foreach (var mesh in FindNamedNodes<MeshInstance3D>(component))
        {
            if (mesh.Mesh is null || !mesh.Name.ToString().EndsWith("_LOD0", StringComparison.Ordinal)
                || mesh.Name.ToString().Contains("DoorClosed", StringComparison.Ordinal)
                || IsW03WinterDecoration(mesh.Name.ToString()))
                continue;

            var vertices = mesh.Mesh.GetFaces();
            if (vertices.Length < 3) continue;
            houseBody.AddChild(Act1ConnectedWorld.AuthoredSurfaceContact(houseBody, mesh));
            contacts++;
        }
        if (contacts == 0)
            throw new InvalidOperationException("The imported W03 hero house produced no authored collision surfaces.");
        houseBody.SetMeta("authoredContactSurfaceCount", contacts);
        // HouseGroundHeightAt already supplies the walkable surface. The kit's
        // foundation is a perimeter ring, so finish only the measured opening.
        var floor = roomMin.Y + .006f;
        RuralPropGeometry.Part(houseBody, "RoomFloorboards",
            new PlaneMesh { Size = new(roomMax.X - roomMin.X, roomMax.Z - roomMin.Z) },
            ((roomMin + roomMax) * .5f) with { Y = floor }, PainterlyMaterialLibrary.ForPlankedFloor("a17a56"));
        if (FindNamedNode<MeshInstance3D>(component, "HeroHouse_Left_Window0_Glass_LOD0") is { } sidePane)
            SetWindowTable(new Vector3(roomMax.X - .39f, floor, PublicBuildingShell.Bounds(_world, sidePane).GetCenter().Z));
        return component;

        void SetWindowTable(Vector3 at)
        {
            // Tuck the setting against the side wall, clear of the straight
            // walk from the porch and the sightline to the rear mullion.
            var source = new Node3D { Name = "WindowTableSource", Position = at };
            houseBody.AddChild(source);
            var wood = RuralPropMaterials.Surface("wood", "9e7956");
            RuralPropGeometry.Block(source, "Top", new(.64f, .05f, 1.18f), new(0, .74f, 0), wood);
            foreach (var x in new[] { -.25f, .25f })
            foreach (var z in new[] { -.52f, .52f })
                RuralPropGeometry.Block(source, "Leg", new(.06f, .72f, .06f), new(x, .36f, z), wood);
            RuralPropGeometry.Part(source, "Cotton", RuralPropGeometry.DrapedCloth(.64f, 1.18f, .18f),
                new(0, .768f, 0), RuralPropMaterials.Surface("cloth"));
            RuralPropModels.Samovar(source, "Samovar", new(-.04f, .77f, .22f)).RotationDegrees = new(0, -117, 0);
            RuralPropModels.Cup(source, "Cup", new(-.16f, .77f, -.34f));
            var stool = new Vector3(-.04f, 0, -.81f);
            RuralPropModels.Stool(source, "Stool", stool);
            AddBoxContact(houseBody, "WindowTableContact", new(.64f, .765f, 1.18f), at + Vector3.Up * .3825f);
            AddBoxContact(houseBody, "StoolContact", new(.32f, .46f, .32f), at + stool + Vector3.Up * .23f);

            // Batch the fixed tea service by finish, separating indexed tubes
            // from non-indexed turned parts as in the village's outdoor tables.
            var setting = new ArrayMesh();
            var inverse = source.GlobalTransform.AffineInverse();
            foreach (var group in FindNamedNodes<MeshInstance3D>(source).GroupBy(part =>
                (Material: part.MaterialOverride, Indexed: part.Mesh is ArrayMesh m && m.SurfaceGetArrayIndexLen(0) > 0)))
            {
                using var surface = new SurfaceTool();
                surface.Begin(Mesh.PrimitiveType.Triangles);
                foreach (var part in group) surface.AppendFrom(part.Mesh!, 0, inverse * part.GlobalTransform);
                surface.SetMaterial(group.Key.Material);
                surface.Commit(setting);
            }
            source.Free();
            houseBody.AddChild(new MeshInstance3D { Name = "WindowTeaTable", Mesh = setting, Position = at });
        }
    }

    private void BuildHousePassageFrames()
    {
        var blue = BuildFrameAtAnchor("H02PassageFrame", "H02", blueAccents: true);
        var pale = BuildFrameAtAnchor("H03PassageFrame", "H03", blueAccents: false);
        AddFoldedGardenGate(blue, BuildPortalFrame("H02PassageExitFrame", new(-25f, 0f, 30f), 0f, true), true);
        AddFoldedGardenGate(pale, BuildPortalFrame("H03PassageExitFrame", new(-25f, 0f, 48f), 180f, false), false);
        BuildHouseReturnPrint();
    }

    // Both ends of a crossing share the same hinge side and silhouette.
    // The leaves fold flat against the fence, above the existing stone feet.
    private static void AddFoldedGardenGate(Node3D entrance, Node3D landing, bool blue)
    {
        var side = blue ? -1f : 1f;
        using var boards = new SurfaceTool();
        boards.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i < 12; i++)
        {
            var u = (i - 5.5f) / 5.5f;
            var height = blue ? 1.43f : 1.26f - .29f * u * u;
            var size = new Vector3(blue ? .153f : .103f, height, .045f);
            var center = new Vector3(side * (1.14f + i * .16f), .13f + height * .5f, -.153f);
            boards.AppendFrom(RuralPropGeometry.InteriorBox(size), 0, new Transform3D(Basis.Identity, center));
        }
        var leaf = boards.Commit();
        var paint = PainterlyMaterialLibrary.ForColor(blue ? "386b85" : "dfd3b6", "wood_painted_trim", sheltered: true);
        var timber = RuralPropMaterials.Surface("wood", "654631");
        var iron = RuralPropMaterials.Surface("metal", "3e4748");
        foreach (var frame in new[] { entrance, landing })
        {
            var body = frame.GetNode<StaticBody3D>("TimberGateStructure");
            body.AddChild(new MeshInstance3D { Name = "FoldedLeaf", Mesh = leaf, MaterialOverride = paint });
            foreach (var y in new[] { .41f, blue ? 1.28f : .91f })
            {
                AddSolidBlock(body, y < .5f ? "LowerHingeRail" : "UpperHingeRail",
                    new(1.94f, .092f, .052f), new(side * 2f, y, -.2f), timber, .007f);
                var pin = new Vector3(side * 1.06f, y, -.153f);
                RuralPropGeometry.Tube(body, y < .5f ? "LowerPintle" : "UpperPintle",
                    pin - Vector3.Up * .087f, pin + Vector3.Up * .087f, .034f, iron, 8);
            }
            if (blue)
                AddSolidBlock(body, "GateBrace", new(1.86f, .091f, .047f), new(side * 2.02f, .845f, -.2f),
                    timber, .007f, new Vector3(0, 0, side * 24.7f));
        }
    }

    private void BuildHouseReturnPrint()
    {
        var frame = BuildFrameAtAnchor("H08ReturnFrame", "H08", blueAccents: true);
        frame.Position += frame.Basis.Z * .48f;
        var body = frame.GetNode<StaticBody3D>("TimberGateStructure");
        var timber = RuralPropMaterials.Surface("wood", "765a43");
        var leafWood = PainterlyMaterialLibrary.ForColor("8c7557", "wood_fence_vertical", sheltered: true);
        var fadedPaint = PainterlyMaterialLibrary.ForColor("567781", "wood_painted_trim", sheltered: true);
        var iron = RuralPropMaterials.Surface("metal", "4a4c48");
        foreach (var name in new[] { "LeftOakPost", "RightOakPost", "BlueLintelInlay", "CarvedLintelEndLeft", "CarvedLintelEndRight" })
            body.GetNode<MeshInstance3D>(name).MaterialOverride = fadedPaint;

        // The approach is on local -Z. Rest the print against the front of the
        // pickets and keep the two solid rails and diagonal brace on the back.
        for (var i = 0; i < 10; i++)
        {
            float x = (i - 4.5f) * .185f;
            float height = 2.12f - .29f * x * x;
            RuralPropGeometry.Block(body, $"GatePicket_{i:00}", new(.154f, height, .075f),
                new(x, .12f + height * .5f, -.012f), leafWood, .008f);
        }
        foreach (var y in new[] { .44f, 1.83f })
        {
            AddSolidBlock(body, y < 1f ? "LowerRail" : "UpperRail",
                new(1.82f, .105f, .08f), new(0f, y, .0655f), timber);
            RuralPropGeometry.Block(body, y < 1f ? "HingeLower" : "HingeUpper",
                new(.39f, .058f, .026f), new(.867f, y, -.062f), iron, .005f);
        }
        RuralPropGeometry.Block(body, "GateRisingBrace", new(.092f, 1.97f, .075f),
            new(0f, 1.135f, .063f), timber, .008f, new Vector3(0f, 0f, 51.4f));
        AddSolidBlock(body, "PrintMount", new(1.42f, 1f, .045f), new(0f, 1.25f, -.072f), fadedPaint);
        if (JournalUi.PhotoBookFrontTexture("P-HOUSE") is not { } photo) return;
        var paper = SolidMaterial("ffffff", .92f);
        paper.AlbedoTexture = photo;
        frame.AddChild(new MeshInstance3D
        {
            Name = "FamilyYardPrint",
            Position = new Vector3(0f, 1.27f, -.098f),
            Rotation = new Vector3(0f, Mathf.Pi, 0f),
            Mesh = new QuadMesh { Size = new Vector2(1.30f, .86f) },
            MaterialOverride = paper
        });
        foreach (var x in new[] { -.615f, .615f })
        foreach (var y in new[] { .875f, 1.665f })
        {
            RuralPropGeometry.Block(frame, $"PhotoCornerClip_{(x < 0f ? "L" : "R")}_{(y < 1f ? "B" : "T")}",
                new(.045f, .045f, .018f), new(x, y, -.105f), iron, .006f);
        }
    }

    private void BuildHouseYardFences()
    {
        var wood = PainterlyMaterialLibrary.ForColor("987f65", "wood_fence_vertical", sheltered: true);
        BuildHouseFenceRun("FrontFenceWest", new(-13.5f, 5.6f), new(-2.25f, 5.6f), .88f, wood);
        BuildHouseFenceRun("FrontFenceEast", new(2.25f, 5.6f), new(13.5f, 5.6f), .88f, wood);

        // The wings meet the outside of each portal's posts. Keep the approach
        // lines, the landings and the opening on the main path clear.
        foreach (var anchorName in new[] { "H02", "H03" })
        {
            var anchor = RequireAnchor(anchorName).Position;
            var centre = new Vector2(anchor.X, anchor.Z);
            BuildHouseFenceRun(anchorName + "WestWing", centre + new Vector2(-4.42f, 0),
                centre + new Vector2(-1.24f, 0), 1.02f, wood);
            BuildHouseFenceRun(anchorName + "EastWing", centre + new Vector2(1.24f, 0),
                centre + new Vector2(4.42f, 0), 1.02f, wood);
        }

        // Turn the orchard fence into both gates. Leave the entire east
        // side between the two short returns open for the walk to H05.
        var south = _world.GetNode<Node3D>("H02PassageExitFrame").Position;
        var north = _world.GetNode<Node3D>("H03PassageExitFrame").Position;
        BuildHouseFenceRun("OrchardFence", new(-29f, south.Z), new(-29f, north.Z), .98f, wood);
        foreach (var gate in new[] { south, north })
        {
            var name = gate == south ? "South" : "North";
            BuildHouseFenceRun(name + "OrchardWing", new(-29f, gate.Z), new(gate.X - 1.24f, gate.Z),
                .98f, wood, sharedStartPost: true);
            BuildHouseFenceRun(name + "OrchardReturn", new(gate.X + 1.24f, gate.Z), new(gate.X + 3.2f, gate.Z), .98f, wood);
        }
    }

    private void BuildHouseFenceRun(string name, Vector2 start, Vector2 end, float height, Material wood,
        bool sharedStartPost = false)
    {
        var length = start.DistanceTo(end);
        var direction = (end - start) / length;
        var rotation = new Basis(Vector3.Up, -direction.Angle());
        var panels = Mathf.CeilToInt(length / 2f);
        var panelLength = length / panels;
        using var boards = new SurfaceTool();
        boards.Begin(Mesh.PrimitiveType.Triangles);

        void Board(float offset, Vector3 size, float baseHeight)
        {
            var at = start + direction * offset;
            var y = HouseGroundHeightAt(at.X, at.Y) + baseHeight + size.Y * .5f;
            boards.AppendFrom(RuralPropGeometry.Box(size), 0,
                new Transform3D(rotation, new Vector3(at.X, y, at.Y)));
        }

        for (var panel = sharedStartPost ? 1 : 0; panel <= panels; panel++)
            Board(panel * panelLength, new Vector3(.12f, height + .13f, .14f), -.035f);

        for (var panel = 0; panel < panels; panel++)
        {
            var offset = panel * panelLength;
            var rail = new Vector3(panelLength, .075f, .085f);
            Board(offset + panelLength * .5f, rail, height * .27f);
            Board(offset + panelLength * .5f, rail, height * .71f);
            var slats = Mathf.FloorToInt(panelLength / .18f);
            var spacing = panelLength / (slats + 1);
            for (var slat = 1; slat <= slats; slat++)
                Board(offset + slat * spacing, new Vector3(.11f, height - .04f, .06f), .04f);
        }

        var mesh = boards.Commit();
        var body = new StaticBody3D { Name = name, CollisionLayer = 1u, CollisionMask = 1u };
        body.SetMeta("footstepSurface", "wood");
        _world.AddChild(body);
        body.AddChild(new MeshInstance3D { Name = "Boards", Mesh = mesh, MaterialOverride = wood });
        body.AddChild(new CollisionShape3D { Name = "BoardsContact", Shape = mesh.CreateTrimeshShape() });
    }

    private Node3D BuildFrameAtAnchor(string name, string anchorName, bool blueAccents)
    {
        var anchor = GetNodeOrNull<Node3D>($"Anchors/{anchorName}")
            ?? throw new InvalidOperationException($"W03 is missing its fixed passport anchor: {anchorName}");
        var frame = new Node3D { Name = name };
        _world!.AddChild(frame);
        frame.GlobalTransform = anchor.GlobalTransform;
        BuildPortalFrameDecoration(frame, blueAccents);
        return frame;
    }

    private Node3D BuildPortalFrame(string name, Vector3 position, float yawDegrees, bool blueAccents)
    {
        var frame = new Node3D
        {
            Name = name,
            Position = position,
            RotationDegrees = new Vector3(0f, yawDegrees, 0f)
        };
        _world!.AddChild(frame);
        BuildPortalFrameDecoration(frame, blueAccents);
        return frame;
    }

    private static void BuildPortalFrameDecoration(Node3D frame, bool blueAccents)
    {
        var frameBody = new StaticBody3D
        {
            Name = "TimberGateStructure",
            CollisionLayer = 1u,
            CollisionMask = 1u
        };
        frameBody.SetMeta("footstepSurface", "grass");
        frame.AddChild(frameBody);
        var timber = RuralPropMaterials.Surface("wood", "765a43");
        var paint = PainterlyMaterialLibrary.ForColor(blueAccents ? "5788a2" : "b0aaa0",
            "wood_painted_trim", sheltered: true);
        var lime = RuralPropMaterials.Surface("concrete", "ddd0b3");
        AddSolidBlock(frameBody, "LeftStoneFoot", new Vector3(.52f, .12f, .48f), new Vector3(-1.12f, .02f, 0f), lime, .025f);
        AddSolidBlock(frameBody, "RightStoneFoot", new Vector3(.52f, .12f, .48f), new Vector3(1.12f, .02f, 0f), lime, .025f);
        AddSolidBlock(frameBody, "LeftOakPost", new Vector3(.22f, 2.62f, .26f), new Vector3(-1.08f, 1.31f, 0f), paint, .016f);
        AddSolidBlock(frameBody, "RightOakPost", new Vector3(.22f, 2.62f, .26f), new Vector3(1.08f, 1.31f, 0f), paint, .016f);
        AddSolidBlock(frameBody, "DeepLintel", new Vector3(2.56f, .24f, .32f), new Vector3(0f, 2.61f, 0f), timber, .025f);
        AddSolidBlock(frameBody, "BlueLintelInlay", new Vector3(1.43f, .075f, .345f), new Vector3(0f, 2.60f, .005f), paint, .014f);
        AddSolidBlock(frameBody, "LeftFootIronCollar", new Vector3(.27f, .16f, .31f), new Vector3(-1.08f, .30f, 0f), paint, .012f);
        AddSolidBlock(frameBody, "RightFootIronCollar", new Vector3(.27f, .16f, .31f), new Vector3(1.08f, .30f, 0f), paint, .012f);
        AddSolidBlock(frameBody, "FlushStoneSill", new Vector3(1.78f, .035f, .26f), new Vector3(0f, .008f, 0f), lime, .012f);
        AddSolidTube(frameBody, "LeftDiagonalBrace", new Vector3(-1.04f, 1.99f, 0), new Vector3(-.46f, 2.56f, 0), .048f, timber);
        AddSolidTube(frameBody, "RightDiagonalBrace", new Vector3(1.04f, 1.99f, 0), new Vector3(.46f, 2.56f, 0), .048f, timber);
        AddSolidBlock(frameBody, "CarvedLintelEndLeft", new Vector3(.20f, .31f, .36f), new Vector3(-1.16f, 2.62f, .02f), paint, .02f);
        AddSolidBlock(frameBody, "CarvedLintelEndRight", new Vector3(.20f, .31f, .36f), new Vector3(1.16f, 2.62f, .02f), paint, .02f);
        frame.SetMeta("portalClearWidthMetres", 1.86f);
        frame.SetMeta("portalClearHeightMetres", 2.37f);
        frame.SetMeta("landingPolicy", "flush stone apron over the same continuous ground height field");
    }

    private void BuildH04AppleTree()
    {
        var anchor = RequireAnchor("H04");
        var position = anchor.GlobalPosition + new Vector3(-2f, 2.34f, 3.12f);
        var tree = new StaticBody3D
        {
            Name = "H04AppleTreeWitness",
            Position = position,
            CollisionLayer = 1u,
            CollisionMask = 1u
        };
        tree.SetMeta("presentationRole", "one mature apple tree; the visible fruit is the composition witness");
        _world!.AddChild(tree);

        var root = new Node3D { Name = "AppleTreeModel", Position = new Vector3(.5f, -2.34f, -.62f) };
        tree.AddChild(root);
        var trunk = PainterlyMaterialLibrary.ForColor("937960", "bark_spruce", sheltered: true);
        var barkLight = PainterlyMaterialLibrary.ForColor("a18769", "bark_spruce", sheltered: true);
        RuralPropGeometry.Tube(root, "CrookedMainTrunk", new Vector3(0f, .04f, 0f), new Vector3(.07f, 2.10f, -.04f), .18f, trunk, 12);
        RuralPropGeometry.Tube(root, "NorthBough", new Vector3(.02f, 1.32f, -.02f), new Vector3(-.52f, 2.65f, -.08f), .10f, barkLight, 10);
        RuralPropGeometry.Tube(root, "WestBough", new Vector3(.04f, 1.52f, -.02f), new Vector3(-1.05f, 2.43f, .16f), .095f, trunk, 10);
        RuralPropGeometry.Tube(root, "EastBough", new Vector3(.06f, 1.58f, -.03f), new Vector3(.78f, 2.68f, -.16f), .10f, barkLight, 10);
        RuralPropGeometry.Tube(root, "UpperFork", new Vector3(.05f, 1.86f, -.04f), new Vector3(.24f, 3.18f, .10f), .075f, trunk, 10);
        RuralPropGeometry.Tube(root, "LowReach", new Vector3(0f, 1.18f, 0f), new Vector3(.76f, 1.98f, .36f), .075f, barkLight, 10);

        var applePositions = new[]
        {
            new Vector3(-.50f, 2.34f, .62f), new Vector3(-.98f, 2.72f, .16f),
            new Vector3(.30f, 2.56f, .46f), new Vector3(.72f, 2.94f, -.40f),
            new Vector3(-.18f, 3.28f, -.38f), new Vector3(.55f, 3.27f, .16f),
            new Vector3(-.42f, 2.82f, -.48f)
        };
        var stemTips = new Vector3[applePositions.Length];
        var appleIndex = 0;
        foreach (var apple in applePositions)
        {
            var radius = appleIndex == 0 ? .14f : .095f;
            var tint = appleIndex % 3 == 0 ? "bd5b43" : appleIndex % 3 == 1 ? "c78a45" : "9a573a";
            var node = RuralPropGeometry.Part(root, "AppleFruit" + appleIndex, LowPolySphere(radius), apple,
                SolidMaterial(tint, .70f));
            AddSphereContact(tree, "AppleFruitContact" + appleIndex, root.Position + apple, radius + .035f);
            stemTips[appleIndex] = apple + new Vector3(.015f, radius * 1.35f, 0f);
            RuralPropGeometry.Tube(root, "AppleStem" + appleIndex, apple + new Vector3(0f, radius * .68f, 0f),
                stemTips[appleIndex], .012f, trunk, 8);
            if (appleIndex == 0)
                tree.SetMeta("witnessFruitNode", node.GetPath().ToString());
            appleIndex++;
        }
        BuildOrchardAppleCrown(root, stemTips);

        tree.AddChild(new CollisionShape3D
        {
            Name = "AppleTreeTrunkContact",
            Shape = new CylinderShape3D { Radius = .19f, Height = 1.92f },
            Position = root.Position + new Vector3(0f, 1.0f, 0f)
        });
    }

    private void BuildH04GardenTable()
    {
        var anchor = RequireAnchor("H04");
        var table = new StaticBody3D
        {
            Name = "H04GardenTable",
            Position = anchor.GlobalPosition + new Vector3(-2.2f, 0f, 1.9f),
            CollisionLayer = 1u,
            CollisionMask = 1u
        };
        table.SetMeta("presentationRole", "one hand-built plank table beneath the H04 apple canopy");
        table.SetMeta("footstepSurface", "wood");
        _world!.AddChild(table);

        var wood = RuralPropMaterials.Surface("wood", "765a41");
        var wornEdge = RuralPropMaterials.Surface("wood", "987858");
        for (var plank = -1; plank <= 1; plank++)
            AddSolidBlock(table, "TabletopPlank" + plank, new Vector3(1.52f, .105f, .255f),
                new Vector3(0f, .77f, plank * .258f), plank == 0 ? wornEdge : wood, .014f);
        AddSolidBlock(table, "TableApronFront", new Vector3(1.38f, .16f, .075f), new Vector3(0f, .64f, .36f), wood, .012f);
        AddSolidBlock(table, "TableApronBack", new Vector3(1.38f, .16f, .075f), new Vector3(0f, .64f, -.36f), wood, .012f);
        AddSolidBlock(table, "TableApronLeft", new Vector3(.075f, .16f, .64f), new Vector3(-.69f, .64f, 0f), wornEdge, .012f);
        AddSolidBlock(table, "TableApronRight", new Vector3(.075f, .16f, .64f), new Vector3(.69f, .64f, 0f), wornEdge, .012f);
        foreach (var x in new[] { -.62f, .62f })
        foreach (var z in new[] { -.27f, .27f })
            AddSolidBlock(table, "TurnedTableLeg", new Vector3(.11f, .68f, .11f), new Vector3(x, .35f, z), wood, .012f);
        AddSolidBlock(table, "LowerTableCrossRail", new Vector3(1.14f, .075f, .08f), new Vector3(0f, .30f, 0f), wornEdge, .008f);
        BuildGardenSnack(table);
    }

    private void BuildH04GardenChair()
    {
        var anchor = RequireAnchor("H04");
        var seatPosition = anchor.GlobalPosition + new Vector3(4f, .46f, .8f);
        var chair = new StaticBody3D
        {
            Name = "H04GardenChairWitness",
            Position = seatPosition,
            RotationDegrees = new Vector3(0, 37f, 0),
            CollisionLayer = 1u,
            CollisionMask = 1u
        };
        chair.SetMeta("presentationRole", "one weathered hand-built garden chair; seat surface is the witness");
        chair.SetMeta("footstepSurface", "wood");
        _world!.AddChild(chair);
        var root = new Node3D { Name = "GardenChairModel", Position = new Vector3(0f, -.46f, 0f) };
        chair.AddChild(root);
        var wood = RuralPropMaterials.Surface("wood", "795d45");
        var edge = RuralPropMaterials.Surface("wood", "9b7857");
        foreach (var z in new[] { -.13f, 0f, .13f })
            RuralPropGeometry.Block(root, "SeatSlat", new Vector3(.48f, .045f, .12f), new Vector3(0f, .457f, z), wood, .012f);
        RuralPropGeometry.Block(root, "UpperBackSlat", new Vector3(.46f, .11f, .042f), new Vector3(0f, .80f, -.218f), edge, .014f, new Vector3(-7f, 0f, 0f));
        RuralPropGeometry.Block(root, "LowerBackSlat", new Vector3(.44f, .095f, .04f), new Vector3(0f, .65f, -.19f), wood, .012f, new Vector3(-7f, 0f, 0f));
        foreach (var x in new[] { -.19f, .19f })
        {
            RuralPropGeometry.Tube(root, "FrontTurnedLeg", new Vector3(x * 1.08f, -.012f, .19f), new Vector3(x, .432f, .145f), .025f, wood, 12);
            RuralPropGeometry.Tube(root, "RearLeg", new Vector3(x * 1.05f, -.012f, -.22f), new Vector3(x, .84f, -.225f), .025f, edge, 12);
            RuralPropGeometry.Tube(root, "SideSeatRail", new Vector3(x, .405f, .16f), new Vector3(x, .405f, -.20f), .022f, wood, 10);
            RuralPropGeometry.Tube(root, "BackSupport", new Vector3(x, .42f, -.17f), new Vector3(x, .86f, -.235f), .026f, wood, 12);
        }
        RuralPropGeometry.Tube(root, "LowerCrossBrace", new Vector3(-.19f, .21f, -.16f), new Vector3(.19f, .21f, -.16f), .018f, edge, 10);
        AddBoxContact(chair, "SeatSurfaceContact", new Vector3(.52f, .09f, .47f), Vector3.Zero);
        AddBoxContact(chair, "BackrestContact", new Vector3(.48f, .31f, .07f), new Vector3(0f, .29f, -.22f));
    }

    private void BuildH07ShadeTree()
    {
        var anchor = RequireAnchor("H07");
        var tree = new StaticBody3D
        {
            Name = "H07ShadeTree",
            Position = anchor.GlobalPosition + new Vector3(.5f, 0f, 3.0f),
            CollisionLayer = 1u,
            CollisionMask = 1u
        };
        tree.SetMeta("presentationRole", "broad summer shade tree beside the H07 resting place");
        _world!.AddChild(tree);
        var model = new Node3D { Name = "BroadleafShadeTreeModel" };
        tree.AddChild(model);

        BuildBenchCanopy(model);
        AddBoxContact(tree, "ShadeTreeTrunkContact", new Vector3(.40f, 2.72f, .40f), new Vector3(.02f, 1.38f, 0f));
    }

    private void BuildH07GardenBench()
    {
        var anchor = RequireAnchor("H07");
        var bench = new StaticBody3D
        {
            Name = "H07GardenBench",
            Position = anchor.GlobalPosition + new Vector3(2.4f, 0f, 1.2f),
            RotationDegrees = new Vector3(0f, 45f, 0f),
            CollisionLayer = 1u,
            CollisionMask = 1u
        };
        bench.SetMeta("presentationRole", "slatted garden bench in the H07 tree shadow, facing back toward the house");
        bench.SetMeta("footstepSurface", "wood");
        _world!.AddChild(bench);
        var wood = RuralPropMaterials.Surface("wood", "74583f");
        var pale = RuralPropMaterials.Surface("wood", "987756");
        for (var slat = -1; slat <= 1; slat++)
            AddSolidBlock(bench, "BenchSeatSlat" + slat, new Vector3(1.56f, .052f, .14f),
                new Vector3(0f, .455f, slat * .15f), slat == 0 ? pale : wood, .01f);
        AddSolidBlock(bench, "BenchBackLowerSlat", new Vector3(1.48f, .13f, .055f), new Vector3(0f, .69f, -.28f), wood, .01f,
            new Vector3(-5f, 0f, 0f));
        AddSolidBlock(bench, "BenchBackUpperSlat", new Vector3(1.52f, .13f, .055f), new Vector3(0f, .90f, -.31f), pale, .01f,
            new Vector3(-5f, 0f, 0f));
        foreach (var x in new[] { -.62f, .62f })
        {
            AddSolidBlock(bench, "BenchFrontLeg", new Vector3(.09f, .44f, .10f), new Vector3(x, .23f, .18f), wood, .01f);
            AddSolidBlock(bench, "BenchRearLeg", new Vector3(.09f, .87f, .10f), new Vector3(x, .44f, -.26f), pale, .01f,
                new Vector3(-4f, 0f, 0f));
            AddSolidBlock(bench, "BenchArmRest", new Vector3(.09f, .09f, .48f), new Vector3(x, .77f, -.01f), wood, .012f);
            AddSolidTube(bench, "BenchSideRail", new Vector3(x, .36f, .19f), new Vector3(x, .36f, -.24f), .032f, wood, 10);
        }
        AddSolidBlock(bench, "BenchCrossBrace", new Vector3(1.16f, .075f, .08f), new Vector3(0f, .24f, -.22f), wood, .008f);
        AddBoxContact(bench, "BenchSeatContact", new Vector3(1.62f, .10f, .50f), new Vector3(0f, .455f, 0f));
    }

    private void BuildH05PhotographerStudy()
    {

        var board = new StaticBody3D
        {
            Name = "H05CameraStudyFence",
            Position = new Vector3(30f, .2f, 41f),
            CollisionLayer = 1u,
            CollisionMask = 1u
        };
        board.SetMeta("presentationRole", "orchard fence with a camera hanging from the weathered centre post");
        board.SetMeta("footstepSurface", "grass");
        _world.AddChild(board);
        // Keep the original contacts for movement and the two sight lines.
        AddBoxContact(board, "LimewashedFenceInfillContact", new(.10f, 1.85f, 1.54f), new(0f, .99f, 0f));
        AddBoxContact(board, "FenceCapRailContact", new(.18f, .14f, 1.72f), new(0f, 1.98f, 0f));
        AddBoxContact(board, "FencePostLeftContact", new(.18f, 2.02f, .14f), new(0f, 1.02f, -.82f));
        AddBoxContact(board, "FencePostRightContact", new(.18f, 2.02f, .14f), new(0f, 1.02f, .82f));
        AddBoxContact(board, "FenceMasonryToeContact", new(.58f, .10f, 1.95f), new(.02f, .05f, 0f));
        BuildPhotographerFenceTimber(board);
        var nickel = RuralPropMaterials.Surface("metal", "ded6c2");
        var black = RuralPropMaterials.Surface("metal", "393c3b");
        var peg = new Vector3(-.27f, 1.65f, .07f);
        RuralPropGeometry.Tube(board, "PegWasher", new(-.088f, peg.Y, peg.Z), new(-.101f, peg.Y, peg.Z), .049f, black, 12);
        AddSolidTube(board, "UpperPeg", peg + Vector3.Right * .24f, peg + Vector3.Left * .04f, .027f, black, 16);
        RuralPropGeometry.Tube(board, "PegLip", peg + Vector3.Left * .034f, peg + Vector3.Left * .047f, .041f, nickel, 16);

        // Keep the strap clear of the post in the reverse view from the window.
        var strap = new StaticBody3D
        {
            Name = "H05StrapShadowWitness",
            Position = new Vector3(29.80f, 1.42f, 40.96f),
            CollisionLayer = 1u,
            CollisionMask = 1u
        };
        strap.SetMeta("presentationRole", "fabric camera strap with a cast shadow on the orchard fence");
        _world.AddChild(strap);
        var strapRibbon = new Node3D { Name = "CameraStrapRibbon" };
        strap.AddChild(strapRibbon);
        var cameraRig = new Node3D { Name = "CameraRig", Position = new(-.28f, .52f, .07f) };
        board.AddChild(cameraRig);
        Vector3 Lug(float sign)
        {
            var eye = new Vector3(.01f, .046f, sign * .097f);
            RuralPropGeometry.Tube(cameraRig, "StrapStud", eye - Vector3.Back * (sign * .012f),
                eye + Vector3.Back * (sign * .007f), .014f, nickel, 12);
            return strap.ToLocal(cameraRig.ToGlobal(eye));
        }
        var cameraAttachmentLeft = Lug(-1);
        var cameraAttachmentRight = Lug(1);
        var pin = strap.ToLocal(board.ToGlobal(peg));
        // The middle of the 6 mm webbing clears the 27 mm peg by half its thickness.
        var points = new List<Vector3>(29);
        for (int i = 0; i < 8; i++)
            points.Add(cameraAttachmentLeft.Lerp(pin + Vector3.Forward * .03f, i / 8f));
        for (int i = 0; i <= 12; i++)
        {
            var angle = Mathf.Pi * i / 12f;
            points.Add(pin + new Vector3(0, Mathf.Sin(angle), -Mathf.Cos(angle)) * .03f);
        }
        for (int i = 1; i <= 8; i++)
            points.Add((pin + Vector3.Back * .03f).Lerp(cameraAttachmentRight, i / 8f));
        AddRibbon(strapRibbon, "WovenShoulderStrap", points, .043f, .006f, RuralPropMaterials.Surface("cloth", "79492d"));
        for (int i = 1; i < 8; i += 2)
        {
            AddSphereContact(strap, "StrapLoopContact", points[i], .075f);
            AddSphereContact(strap, "StrapLoopContact", points[points.Count - 1 - i], .075f);
        }
        AddSphereContact(strap, "StrapWitnessContact", Vector3.Zero, .11f);
        AddSphereContact(strap, "CameraStrapAttachmentLeft", cameraAttachmentLeft, .07f);
        AddSphereContact(strap, "CameraStrapAttachmentRight", cameraAttachmentRight, .07f);

        // A leatherette case, bright finder housing and stepped metal barrel.
        // Keep the original body and lens contacts clear of both sight lines.
        RuralPropGeometry.Block(cameraRig, "MetalCameraBody", new(.166f, .113f, .188f), new(.041f, -.013f, 0),
            RuralPropMaterials.Surface("cloth", "352f2b"), .014f);
        RuralPropGeometry.Block(cameraRig, "BasePlate", new(.166f, .012f, .19f), new(.041f, -.074f, 0), nickel, .004f);
        RuralPropGeometry.Block(cameraRig, "FinderHousing", new(.165f, .032f, .19f), new(.041f, .056f, 0), nickel, .007f);
        RuralPropGeometry.Block(cameraRig, "Viewfinder", new(.008f, .018f, .027f), new(-.043f, .056f, -.066f), black, .003f);
        foreach (var sign in new[] { -1f, 1f })
            RuralPropGeometry.Tube(cameraRig, "FilmKnob", new(.046f, .07f, sign * .062f), new(.046f, .08f, sign * .062f),
                sign < 0 ? .022f : .017f, nickel, 16);
        var mount = new Vector3(-.04f, .013f, 0f);
        void Barrel(string name, Material finish, Vector2[] profile) =>
            RuralPropGeometry.Part(cameraRig, name, RuralPropGeometry.Lathe("H05" + name, profile, 24),
                mount, finish, new Vector3(0, 0, 90));
        Barrel("CameraLens", black, [
            new(.064f, 0), new(.065f, .012f), new(.056f, .018f), new(.052f, .105f),
            new(.058f, .111f), new(.058f, .139f), new(.05f, .144f), new(.05f, .20f),
            new(.054f, .204f), new(.054f, .238f), new(.051f, .241f), new(.038f, .241f), new(.035f, .222f)]);
        Barrel("FocusRing", nickel, [
            new(.05f, .146f), new(.055f, .149f), new(.055f, .16f), new(.052f, .162f),
            new(.052f, .187f), new(.055f, .189f), new(.055f, .199f), new(.05f, .201f)]);
        Barrel("BlueGlassLens", SolidMaterial("233e4b", .095f), [
            new(.036f, .222f), new(.031f, .227f), new(.018f, .231f), new(0, .233f)]);
        AddBoxContact(board, "CameraBodyContact", new Vector3(.25f, .16f, .19f), new Vector3(-.28f, .52f, .07f));
        AddSphereContact(board, "CameraLensContact", new Vector3(-.50f, .54f, .07f), .065f);

    }

    private static void BuildPhotographerFenceTimber(StaticBody3D board)
    {
        // Meet both metre-high orchard wings at their shared posts. The two
        // rails continue at the same levels behind the face-nailed pickets.
        using var pickets = new SurfaceTool();
        pickets.Begin(Mesh.PrimitiveType.Triangles);
        void Upright(float z, float top, float lean = 0f, bool post = false)
        {
            var bottom = post ? -.04f : .103f;
            var size = new Vector3(post ? .15f : .054f, top - bottom, post ? .132f : .11f);
            pickets.AppendFrom(RuralPropGeometry.InteriorBox(size), 0,
                new Transform3D(new Basis(Vector3.Right, lean), new(post ? 0f : -.029f, (top + bottom) * .5f, z)));
        }
        Upright(-.82f, 1.245f, post: true);
        Upright(-.655f, 1.15f, -.015f);
        Upright(-.48f, 1.13f, .009f);
        Upright(-.305f, 1.17f);
        Upright(-.129f, 1.19f, -.012f);
        Upright(.35f, 1.18f, .014f);
        Upright(.513f, 1.125f, -.018f);
        Upright(.675f, 1.146f, -.006f);
        Upright(.82f, 1.26f, post: true);
        RuralPropGeometry.Part(board, "OrchardPickets", pickets.Commit(), Vector3.Zero,
            PainterlyMaterialLibrary.ForColor("856b51", "wood_fence_vertical", sheltered: true));

        using var rails = new SurfaceTool();
        rails.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var level in new[] { .27f, .71f })
            rails.AppendFrom(RuralPropGeometry.InteriorBox(new(.064f, .075f, 1.64f)), 0,
                new Transform3D(Basis.Identity, new(.028f, level * 1.15f + .0375f, 0f)));
        RuralPropGeometry.Part(board, "OrchardRails", rails.Commit(), Vector3.Zero,
            PainterlyMaterialLibrary.ForColor("77624d", "wood_fence_rail", sheltered: true));

        // From H05 the offset peg projects onto z = .18 on the post's face.
        // Keep pale timber behind the ribbon on that oblique approach.
        RuralPropGeometry.Part(board, "CameraPegPost", RuralPropGeometry.ChamferBox(new(.18f, 1.88f, .276f), .012f),
            new(0f, .90f, .132f), PainterlyMaterialLibrary.ForColor("b5ab92", "wood_fence_vertical", sheltered: true));

        using var footing = new SurfaceTool();
        footing.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i < 5; i++)
            footing.AppendFrom(RuralPropGeometry.ChamferBox(new(.52f, .16f, .38f), .057f), 0,
                new Transform3D(new Basis(Vector3.Up, .046f * Mathf.Sin(i * 4f)),
                    new(.02f + .018f * Mathf.Cos(i * 3f), .009f * Mathf.Sin(i * 2f), (i - 2) * .385f)));
        RuralPropGeometry.Part(board, "PostFooting", footing.Commit(), Vector3.Zero,
            PainterlyMaterialLibrary.ForColor("706652", "stone", sheltered: true));
    }

    private void BuildH06Window()
    {
        var anchor = RequireAnchor("H06");
        var window = new Node3D { Name = "H06WindowFrame", Position = anchor.GlobalPosition };
        window.SetMeta("presentationRole", "the photographer's fence seen through the marked inner sash");
        _world!.AddChild(window);

        var body = new StaticBody3D
        {
            Name = "H06TimberWallBody",
            CollisionLayer = 1u,
            CollisionMask = 1u
        };
        body.SetMeta("footstepSurface", "grass");
        window.AddChild(body);
        var timber = RuralPropMaterials.Surface("wood", "76583f");
        var paleTimber = RuralPropMaterials.Surface("wood", "a18a67");
        var plaster = RuralPropMaterials.Surface("concrete", "d4c4a3");

        AddSolidBlock(body, "GroundSillBeam", new Vector3(3.0f, .20f, .34f), new Vector3(0f, .11f, 0f), plaster, .025f);
        AddSolidBlock(body, "LeftStructuralPost", new Vector3(.24f, 2.92f, .26f), new Vector3(-1.23f, 1.51f, 0f), timber, .018f);
        AddSolidBlock(body, "RightStructuralPost", new Vector3(.24f, 2.92f, .26f), new Vector3(1.23f, 1.51f, 0f), timber, .018f);
        AddSolidBlock(body, "LowerWallUnderWindow", new Vector3(2.22f, .70f, .22f), new Vector3(0f, .55f, .02f), plaster, .012f);
        AddSolidBlock(body, "UpperWallOverWindow", new Vector3(2.22f, .42f, .22f), new Vector3(0f, 2.61f, .02f), plaster, .012f);
        AddSolidBlock(body, "WideExteriorLintel", new Vector3(2.62f, .15f, .36f), new Vector3(0f, 2.91f, 0f), timber, .018f);
        var jambs = PainterlyMaterialLibrary.ForColor("89998c", "wood_fence_vertical", sheltered: true);
        var casing = PainterlyMaterialLibrary.ForColor("a7afa0", "wood_fence_rail", sheltered: true);
        AddSolidBlock(body, "LeftWindowJamb", new Vector3(.12f, 1.25f, .27f), new Vector3(-.70f, 1.73f, -.015f), jambs, .014f);
        AddSolidBlock(body, "RightWindowJamb", new Vector3(.12f, 1.25f, .27f), new Vector3(.70f, 1.73f, -.015f), jambs, .014f);
        AddSolidBlock(body, "WindowHeadCasing", new Vector3(1.55f, .13f, .31f), new Vector3(0f, 2.36f, -.02f), casing, .014f);
        AddSolidBlock(body, "StoneWindowSill", new Vector3(1.66f, .12f, .42f), new Vector3(0f, 1.08f, -.055f), RuralPropMaterials.Surface("concrete", "c4b493"), .02f);
        AddSolidBlock(body, "SillDripMoulding", new Vector3(1.56f, .045f, .08f), new Vector3(0f, 1.015f, -.24f), paleTimber, .008f);
        // The inner and outer rails share the same worn paint. The knife
        // marks sit in the bare wood on the room side only.
        var rail = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            uniform sampler2D grain : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
            uniform bool inscribed = false;
            uniform float mark_x = 0.0;
            varying vec3 stock;
            float cut(vec2 p, vec2 a, vec2 b) {
                vec2 d = b - a;
                float t = clamp(dot(p - a, d) / dot(d, d), 0.0, 1.0);
                return length(p - a - t*d) - mix(.00065, .00165, 4.0*t*(1.0-t));
            }
            void vertex() { stock = VERTEX; }
            void fragment() {
                float fibre = texture(grain, vec2(stock.x * .72, .37 + stock.y * 1.45 + stock.z * .47)).r;
                float rub = 1.0 - smoothstep(.40, .59, abs(stock.x) + .64 * (.12 - fibre));
                rub *= smoothstep(.040, .059, abs(stock.z)) * (1.0 - smoothstep(.032, .046, abs(stock.y)));
                ALBEDO = mix(vec3(.23, .29, .24), vec3(.83, .67, .44), rub) * clamp(.73 + 2.1 * fibre, .76, 1.15);
                if (inscribed && stock.z > .059) {
                    vec2 p = stock.xy - vec2(mark_x, 0.0);
                    float d = cut(p, vec2(-.084,-.006), vec2(-.043,-.004));
                    d = min(d, cut(p, vec2(-.024,-.023), vec2(-.019,.025)));
                    d = min(d, cut(p, vec2(-.020,.024), vec2(.001,-.009)));
                    d = min(d, cut(p, vec2(.000,-.009), vec2(.022,.027)));
                    d = min(d, cut(p, vec2(.021,.026), vec2(.024,-.020)));
                    d = min(d, length(p - vec2(.038,-.019)) - .0027);
                    float aa = max(.00025, fwidth(d));
                    float lip = 1.0 - smoothstep(.0008-aa, .0008+aa, d);
                    ALBEDO = mix(ALBEDO, vec3(.96,.75,.49), lip);
                    ALBEDO *= mix(.068, 1.0, smoothstep(-aa, aa, d));
                }
                ROUGHNESS = .78 - .24 * rub;
                SPECULAR = .22;
            }
            """ } };
        rail.SetShaderParameter("grain", timber.AlbedoTexture);
        RuralPropGeometry.Block(body, "WindowMullion", new Vector3(.055f, 1.20f, .105f), new Vector3(0f, 1.73f, -.1125f), jambs, .008f);
        RuralPropGeometry.Block(body, "WindowCrossRail", new Vector3(1.30f, .092f, .12f), new Vector3(0f, 1.70f, -.12f), rail, .008f);
        // Keep the exterior contacts and the saved approach position.
        AddBoxContact(body, "WindowMullionContact", new(.055f, 1.20f, .12f), new(0, 1.73f, -.12f));
        AddBoxContact(body, "WindowCrossRailContact", new(1.30f, .06f, .12f), new(0, 1.70f, -.12f));
        // The return wall already supplies a real backdrop .9 m beyond the
        // glass. Leave the second sash open so both depths move in parallax.
        using var sash = new SurfaceTool();
        sash.Begin(Mesh.PrimitiveType.Triangles);
        void Bar(float x, float y, float w, float h) => sash.AppendFrom(
            RuralPropGeometry.ChamferBox(new(w, h, .035f), .004f), 0, new Transform3D(Basis.Identity, new(x, y, 0)));
        foreach (var side in new[] { -1f, 1f })
        {
            Bar(.624f * side, 0, .052f, 1.16f);
            Bar(0, .554f * side, 1.196f, .052f);
        }
        Bar(0, 0, .04f, 1.056f);
        RuralPropGeometry.Part(body, "RecessedBlueShadow", sash.Commit(), new(0, 1.73f, .086f), casing);
        var inside = (ShaderMaterial)rail.Duplicate();
        inside.SetShaderParameter("inscribed", true);
        inside.SetShaderParameter("mark_x", HouseFrameMark.X);
        RuralPropGeometry.Block(body, "InnerWindowCrossRail", new(1.25f, .092f, .12f),
            new(0, HouseFrameMark.Y, .086f), inside, .008f);
        BuildHouseFrameInscription(window);
        AddBoxContact(body, "RecessedBlueShadowContact", new(1.30f, 1.16f, .035f), new(0, 1.73f, .086f));
        var glass = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode blend_mix, depth_draw_never, cull_back, specular_schlick_ggx;
            varying vec2 pane;
            void vertex() { pane = VERTEX.xy; }
            void fragment() {
                vec2 p = abs(pane);
                float rim = min(min(.64 - p.x, .577 - p.y), min(p.x - .027, abs(pane.y + .018) - .046));
                float dust = 1.0 - smoothstep(.0, .032, rim);
                float grazing = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
                NORMAL = normalize(NORMAL + vec3(.012 * sin(pane * vec2(37.0, 18.0)), 0.0));
                ALBEDO = mix(vec3(.12, .21, .22), vec3(.22, .23, .18), dust);
                SPECULAR = .64;
                ROUGHNESS = .12 + .26 * dust;
                ALPHA = .24 + .53 * grazing * grazing + .14 * dust;
            }
            """ } };
        RuralPropGeometry.Block(body, "DimBlueWindowPane", new Vector3(1.29f, 1.17f, .022f), new Vector3(0f, 1.718f, -.068f),
            glass, .002f).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        AddBoxContact(body, "DimBlueWindowPaneContact", new(1.23f, 1.10f, .022f), new(0, 1.73f, -.068f));
        AddSolidBlock(body, "LeftRafter", new Vector3(.13f, .62f, 2.35f), new Vector3(-.87f, 3.10f, -.16f), timber, .012f,
            new Vector3(-8f, 0f, -14f));
        AddSolidBlock(body, "RightRafter", new Vector3(.13f, .62f, 2.35f), new Vector3(.87f, 3.10f, -.16f), timber, .012f,
            new Vector3(-8f, 0f, 14f));
        AddSolidBlock(body, "LeanToRoofBoard", new Vector3(3.25f, .13f, 2.55f), new Vector3(0f, 3.35f, -.22f),
            RuralPropMaterials.Surface("wood", "5b534b"), .02f, new Vector3(-8f, 0f, 0f));

        var shelf = new Node3D
        {
            Name = "ClothShelf",
            Position = new Vector3(0f, 1.22f, -.27f)
        };
        window.AddChild(shelf);
        AddSolidBlock(body, "ClothShelfBoard", new Vector3(1.10f, .075f, .33f), shelf.Position - Vector3.Up * .04f, paleTimber, .014f);
        AddSolidTube(body, "ClothShelfBracketLeft", new Vector3(-.43f, .84f, -.10f), new Vector3(-.43f, 1.13f, -.15f), .028f, timber);
        AddSolidTube(body, "ClothShelfBracketRight", new Vector3(.43f, .84f, -.10f), new Vector3(.43f, 1.13f, -.15f), .028f, timber);
        BuildWindowLinen(shelf);
        window.SetMeta("windowClearOpeningMetres", new Vector2(1.30f, 1.16f));
        window.SetMeta("supportPolicy", "paired ground-set posts, lower wall, lintel, and cantilevered roof braces");
    }

    private void BuildHouseShutter(Node3D house)
    {
        var window = FindNamedNode<MeshInstance3D>(house, "HeroHouse_Street_Window1_Glass_LOD0")
            ?? throw new InvalidOperationException("Missing the courtyard window beside the porch.");
        var backing = FindNamedNode<MeshInstance3D>(house, "HeroHouse_Street_Window1_Recess_LOD0")
            ?? throw new InvalidOperationException("Missing the courtyard window recess.");
        RuralPropGeometry.Block(window, "InnerSill", new(.966f, .036f, .178f), new(0, -.668f, -.103f),
            PainterlyMaterialLibrary.ForColor("d6c6a9", "wood_painted_trim", sheltered: true), .004f);
        Act1ConnectedWorld.DressBabaiWindowGeranium(window, new(.234f, -.65f, -.105f)).Scale = Vector3.One * .72f;

        // Put the curtains behind the real flower, not on the front glass.
        var glass = (ShaderMaterial)VillageWindowMaterials.For("W03FamilyWindow").Duplicate();
        var at = window.GlobalPosition;
        glass.SetShaderParameter("curtain_phase", Mathf.PosMod(.46f - at.X * .327f - at.Z * .583f, 1f));
        glass.SetShaderParameter("room_color", new Color("ffe1ad"));
        glass.SetShaderParameter("occupancy", 1f);
        glass.SetShaderParameter("television", 0f);
        glass.SetShaderParameter("frost_strength", 0f);
        glass.SetShaderParameter("lamp_energy", 0f);
        glass.SetShaderParameter("day_gain", 1f);
        backing.MaterialOverride = glass;
        _shutterGlass = glass;

        // Local +Z faces out of the window. The uncovered pane reflects the
        // afternoon sun down across the sill and the stone approach only.
        _shutterBounce = new SpotLight3D
        {
            Name = "WindowSunOnApron", Position = new(-.19f, .09f, .06f),
            Basis = Basis.LookingAt(new Vector3(-.48f, -.68f, .56f).Normalized(), Vector3.Up),
            LightColor = new("ffe1a9"), LightCullMask = ShutterBounceLayer,
            LightEnergy = 0f, LightSpecular = .06f, SpotRange = 4.1f, SpotAngle = 29f,
            SpotAttenuation = .68f, SpotAngleAttenuation = .86f, ShadowEnabled = false, Visible = false
        };
        window.AddChild(_shutterBounce);

        // The left jamb is 56.5 cm from the glass centre. Put both pins on
        // the swing axis, proud of the rails, and fix their feet to the jamb.
        var axis = new Vector3(.54f, 0f, .211f);
        var pivot = new Node3D
        {
            Name = "ShutterPivot",
            Transform = _world.GlobalTransform.AffineInverse() * window.GlobalTransform
                * new Transform3D(Basis.Identity, axis)
        };
        _world!.AddChild(pivot);
        var shutter = new StaticBody3D
        {
            Name = "TimberShutterBody",
            CollisionLayer = 1u,
            CollisionMask = 1u
        };
        pivot.AddChild(shutter);
        var wood = PainterlyMaterialLibrary.ForColor("628db0", "wood_painted_trim", sheltered: true);
        var edge = PainterlyMaterialLibrary.ForColor("537998", "wood_painted_trim", sheltered: true);
        var iron = RuralPropMaterials.Surface("metal", "626966");
        for (var plank = 0; plank < 3; plank++)
            AddSolidBlock(shutter, "VerticalShutterPlank" + plank, new Vector3(.158f, 1.36f, .062f),
                new Vector3(-.14f - plank * .16f, 0f, -.072f), wood, .005f);
        foreach (var y in new[] { .545f, -.545f })
        {
            var upper = y > 0;
            AddSolidBlock(shutter, upper ? "UpperCrossRail" : "LowerCrossRail",
                new(.478f, .09f, .044f), new(-.30f, y, -.024f), edge, .006f);
            AddSolidTube(shutter, upper ? "HingeTop" : "HingeBottom",
                new(0f, y - .066f, 0f), new(0f, y + .066f, 0f), .019f, iron, 12);
            RuralPropGeometry.Block(window, upper ? "TopPintleFoot" : "BottomPintleFoot",
                new(.061f, .036f, .08f), axis + new Vector3(.012f, y - .051f, -.033f), iron, .004f);
            RuralPropGeometry.Block(shutter, upper ? "UpperIronStrap" : "LowerIronStrap",
                new(.285f, .041f, .014f), new(-.143f, y, .003f), iron, .003f);
        }
        AddSolidBlock(shutter, "DiagonalBrace", new(.058f, 1.09f, .036f), new(-.30f, 0f, -.029f), edge, .005f,
            new Vector3(0f, 0f, 19f));
        var target = new Marker3D { Name = "ShutterTarget", Position = new Vector3(-.30f, .05f, .13f) };
        pivot.AddChild(target);
        pivot.SetMeta("actionSurface", "three real planks, two rails, a diagonal brace, and two metal pin hinges");
    }

    private Node3D RequireAnchor(string name) => GetNodeOrNull<Node3D>($"Anchors/{name}")
        ?? throw new InvalidOperationException($"W03 is missing its fixed passport anchor: {name}");

    private static bool IsW03WinterDecoration(string nodeName) =>
        nodeName.Contains("RoofSnow", StringComparison.Ordinal)
        || nodeName.Contains("PorchRoofSnow", StringComparison.Ordinal)
        || nodeName.Contains("Icicle", StringComparison.Ordinal);

    private static MeshInstance3D AddSolidBlock(
        Node3D parent, string name, Vector3 size, Vector3 at, Material material, float bevel = .01f,
        Vector3? rotationDegrees = null)
    {
        var rotation = rotationDegrees ?? Vector3.Zero;
        var mesh = RuralPropGeometry.Block(parent, name, size, at, material, bevel, rotation);
        if (parent is StaticBody3D body)
        {
            body.AddChild(new CollisionShape3D
            {
                Name = name + "Contact",
                Shape = new BoxShape3D { Size = size },
                Position = at,
                RotationDegrees = rotation
            });
        }
        return mesh;
    }

    private static MeshInstance3D AddSolidTube(
        Node3D parent, string name, Vector3 a, Vector3 b, float radius, Material material, int sides = 16)
    {
        var mesh = RuralPropGeometry.Tube(parent, name, a, b, radius, material, sides);
        if (parent is StaticBody3D body)
        {
            body.AddChild(new CollisionShape3D
            {
                Name = name + "Contact",
                Shape = new CylinderShape3D { Radius = radius + .012f, Height = a.DistanceTo(b) },
                Transform = mesh.Transform
            });
        }
        return mesh;
    }

    private static void AddBoxContact(StaticBody3D body, string name, Vector3 size, Vector3 at)
        => body.AddChild(new CollisionShape3D
        {
            Name = name,
            Shape = new BoxShape3D { Size = size },
            Position = at
        });

    private static void AddSphereContact(StaticBody3D body, string name, Vector3 at, float radius)
        => body.AddChild(new CollisionShape3D
        {
            Name = name,
            Shape = new SphereShape3D { Radius = radius },
            Position = at
        });

    private static void AddRibbon(
        Node3D parent, string name, IReadOnlyList<Vector3> centreline, float width, float thickness, Material material)
    {
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        void Vertex(Vector3 point, float u, float v)
        {
            surface.SetUV(new Vector2(u, v));
            surface.AddVertex(point);
        }

        // Share a section at each bend. The webbing lies flat across the peg,
        // twists towards the eye on each hanging run and narrows at the studs.
        var previous = new Vector3[4];
        var ring = new Vector3[4];
        var run = 0f;
        var top = centreline[centreline.Count / 2].Y - .03f;
        for (var i = 0; i < centreline.Count; i++)
        {
            var p = centreline[i];
            var tangent = centreline[Math.Max(0, i - 1)].DirectionTo(centreline[Math.Min(centreline.Count - 1, i + 1)]);
            var fall = Mathf.Clamp((top - p.Y) / (top - centreline[0].Y), 0f, 1f);
            var across = Vector3.Right.Rotated(tangent, 1.12f * Mathf.Sin(Mathf.Pi * fall));
            var side = across * (width * .5f * (1f - .46f * HouseSmoothRange(.84f, 1f, fall)));
            var face = tangent.Cross(across) * (thickness * .5f);
            ring[0] = p - side + face;
            ring[1] = p + side + face;
            ring[2] = p + side - face;
            ring[3] = p - side - face;
            if (i > 0)
            {
                var end = run + p.DistanceTo(centreline[i - 1]);
                for (int j = 0; j < 4; j++)
                {
                    var k = (j + 1) % 4;
                    var span = (j & 1) == 0 ? width : thickness;
                    Vertex(previous[j], 0, run); Vertex(previous[k], span, run); Vertex(ring[k], span, end);
                    Vertex(previous[j], 0, run); Vertex(ring[k], span, end); Vertex(ring[j], 0, end);
                }
                run = end;
            }
            (previous, ring) = (ring, previous);
        }

        surface.GenerateNormals();
        RuralPropGeometry.Part(parent, name, surface.Commit(), Vector3.Zero, material);
    }

    private static Mesh LowPolySphere(float radius)
        => new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 12, Rings = 6 };

    private static StandardMaterial3D SolidMaterial(string hex, float roughness)
        => new()
        {
            AlbedoColor = Color.FromHtml(hex),
            Roughness = roughness,
            Metallic = 0f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

    private static T? FindNamedNode<T>(Node root, string name) where T : Node
    {
        if (root is T match && root.Name.ToString() == name) return match;
        foreach (var child in root.GetChildren())
        {
            if (child is not Node node) continue;
            if (FindNamedNode<T>(node, name) is { } found) return found;
        }
        return null;
    }

    private static IEnumerable<T> FindNamedNodes<T>(Node root) where T : Node
    {
        if (root is T match) yield return match;
        foreach (var child in root.GetChildren())
        {
            if (child is not Node node) continue;
            foreach (var found in FindNamedNodes<T>(node)) yield return found;
        }
    }
}
