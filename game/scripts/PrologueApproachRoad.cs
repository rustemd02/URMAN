using Godot;

namespace Urman.Godot;

/// <summary>
/// The first part of the Niva ride (author feedback 2026-09-29): the winter
/// road from the district bus stop to Kara-Urman - open snow fields, birch
/// and pine groves, a power line, the village sign - and then the forest wall
/// the road cuts through before the bridge. This is the "far half shown in
/// transit": normally isolated from the village terrain, but attachable to the
/// real village-road endpoint for the photo-world arrival. It writes no story or save state.
/// </summary>
public partial class PrologueApproachRoad : Node3D
{
    public static readonly Vector3 Origin = new(0f, 0f, 6000f);
    public const float RoadLength = 640f;
    public const float RoadEndZ = -RoadLength - 40f;
    public const float ForestStart = -390f;
    private const float FieldHalfWidth = 170f;
    private const float FieldCell = 5f;
    private const float NearTreeVisibilityEnd = 460f;
    private const float NearTreeVisibilityFade = 60f;
    private const float FarTreeVisibilityEnd = 900f;
    private const float FarTreeVisibilityFade = 140f;

    private readonly RandomNumberGenerator _rng = new() { Seed = 0x55524d32 };

    // The campaign road and the real northern outskirts overlap in world space.
    // A little scenery past the join keeps a through road in the windscreen
    // during the handover. The travel distance is still measured to RoadEndZ.
    internal const uint PassengerLayer = 1u << 10;
    internal bool PassengerApproach { get; init; }
    private const float ShadeSamplesPerMetre = 2f;
    private Vector2[] _windowShade = [];
    private float SceneryEndZ => PassengerApproach ? RoadEndZ - 90f : RoadEndZ;
    private float FieldEndZ => PassengerApproach ? SceneryEndZ : -RoadLength - 60f;
    private W01Controller.WatchSilhouette? _edge;
    public Node3D? EdgeFigure => _edge?.Actor;
    public float EdgeFigureZ { get; private set; }

    public static float RoadX(float z) => 13f * Mathf.Sin(z / 95f) + 5f * Mathf.Sin(z / 38f + .7f);

    public static float Ground(float x, float z)
    {
        var rolls = .9f * Mathf.Sin(x / 41f) * Mathf.Cos(z / 57f) + .35f * Mathf.Sin((x + z) / 23f);
        var d = Mathf.Abs(x - RoadX(z));
        return .2f + rolls * Mathf.SmoothStep(4f, 18f, d);
    }

    /// <summary>World position on the road centre at local Z.</summary>
    public Vector3 RoadPoint(float z) => Origin + new Vector3(RoadX(z), Ground(RoadX(z), z) + .06f, z);

    public override void _Ready()
    {
        Name = "PrologueApproachRoad";
        Position = Origin;
        SetMeta("presentationOnly", true);
        SetMeta("presentationOwner", nameof(Act1DemoRoot));
        BuildGround();
        // The distant continuation also needs the right layer when built later.
        CallDeferred(nameof(BuildDistantGround));
        BuildRoad();
        BuildTrees();
        if (PassengerApproach && VillageSeason.Winter && !GraphicsQuality.Low) BuildDriftingSnow();
        BuildPowerLine();
        BuildBusStop();
        BuildVillageSign();
        BuildEdgeFigure();
        if (!PassengerApproach) return;
        foreach (var node in FindChildren("*", nameof(GeometryInstance3D), true, false))
        {
            if (node is not GeometryInstance3D scenery) continue;
            scenery.Layers = PassengerLayer;
            // House occluders use the whole viewport, regardless of its mask.
            scenery.IgnoreOcclusionCulling = true;
        }
    }

    private float FieldGround(float x, float z)
    {
        var ground = Ground(x, z);
        if (!PassengerApproach) return ground;
        // Keep the road, wires and the figure at 26 m on their original ground.
        // The same folds carry the tree roots and continue across the field rim.
        var distance = Mathf.Max(Mathf.Abs(x - RoadX(z)), SceneryEndZ - z);
        var rise = 6.8f + 2.4f * Mathf.Sin(x * .029f + z * .017f)
            + 1.7f * Mathf.Cos(z * .043f - x * .013f)
            + .8f * Mathf.Sin(x * .061f + z * .037f);
        return ground + rise * Mathf.SmoothStep(30f, 115f, distance);
    }

    // The title looks straight down the approach. Let the tyre tracks go
    // over a low crest instead of ending in sight. The car never reaches it:
    // the first 10 m past the join stay level for the 5 m camera overlap.
    private float SceneryCrest(float z)
    {
        const float start = RoadEndZ - 10f;
        if (!PassengerApproach || z >= start || z <= SceneryEndZ) return 0f;
        var rise = Mathf.Sin(Mathf.Pi * (start - z) / (start - SceneryEndZ));
        return 2.4f * rise * rise;
    }

    private float FieldSurface(float px, float pz)
    {
        // Keep the coarse field below both tyre channels even on a bend.
        var offset = Mathf.Abs(px - RoadX(pz));
        var rolls = Mathf.Sin(px * .086f + pz * .042f) * .46f
            + Mathf.Sin(px * .053f - pz * .108f) * .26f;
        var field = FieldGround(px, pz) + rolls * Mathf.SmoothStep(28f, 75f, offset)
            * Mathf.SmoothStep(0f, 24f, FieldHalfWidth - Mathf.Abs(px))
            * Mathf.SmoothStep(RoadEndZ, RoadEndZ + 80f, pz);
        return Mathf.Lerp(.16f, field, Mathf.SmoothStep(5f, 10f, offset))
            + SceneryCrest(pz) * Mathf.SmoothStep(0f, 70f, FieldHalfWidth - Mathf.Abs(px));
    }

    private void BuildGround()
    {
        const float cell = FieldCell;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var groundEndZ = FieldEndZ;
        for (var z = 40f; z > groundEndZ; z -= cell)
        for (var x = -FieldHalfWidth; x < FieldHalfWidth; x += cell)
        {
            Vector3 P(float px, float pz) => new(px, FieldSurface(px, pz), pz);
            var a = P(x, z); var b = P(x + cell, z); var c = P(x, z - cell); var d = P(x + cell, z - cell);
            foreach (var v in new[] { a, c, b, b, c, d }) { st.SetUV(new Vector2(v.X, v.Z) * .08f); st.AddVertex(v); }
        }
        st.Index();
        st.GenerateNormals();
        AddChild(new MeshInstance3D { Name = "ApproachFields", Mesh = st.Commit(), MaterialOverride = PainterlyMaterialLibrary.ForColor("d7dde2", "snow_ground") });
    }

    /// <summary>
    /// Continue the open snow fields into broad, low landforms. The near patch
    /// used to stop at x=±170 m and at the road ends; from the passenger seat
    /// those straight edges were visible whenever the camera turned away from
    /// the sparse groves. This visual-only annulus follows the exact near-ground
    /// boundary, then eases into large rolling forms and runs beyond the normal
    /// passenger-camera far plane. Only the shared-layer demo scene needs to
    /// sink this patch below the real height field.
    /// </summary>
    private void BuildDistantGround()
    {
        const float fieldStartZ = 40f;
        const float innerHalfWidth = FieldHalfWidth;
        const int sideCellsX = 68;   // 5 m samples, matching ApproachFields
        var groundEndZ = FieldEndZ;
        var sideCellsZ = (int)((fieldStartZ - groundEndZ) / 5f);
        // Spend the triangles close to the car. Preserve the first ~5 m
        // spacing at the rim and coarsen the rings beyond the visible fields.
        const int radialRings = 23;
        const float outerHalfWidth = 6500f;
        const float outerHalfDepth = 6500f;

        var centreZ = (fieldStartZ + groundEndZ) * .5f;
        var innerHalfDepth = (fieldStartZ - groundEndZ) * .5f;
        var boundary = new Vector2[(sideCellsX + sideCellsZ) * 2];
        var cursor = 0;
        for (var i = 0; i < sideCellsX; i++)
            boundary[cursor++] = new Vector2(-innerHalfWidth + i * 5f, fieldStartZ);
        for (var i = 0; i < sideCellsZ; i++)
            boundary[cursor++] = new Vector2(innerHalfWidth, fieldStartZ - i * 5f);
        for (var i = 0; i < sideCellsX; i++)
            boundary[cursor++] = new Vector2(innerHalfWidth - i * 5f, groundEndZ);
        for (var i = 0; i < sideCellsZ; i++)
            boundary[cursor++] = new Vector2(-innerHalfWidth, groundEndZ + i * 5f);

        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        Vector3[]? previousRing = null;
        for (var ring = 0; ring <= radialRings; ring++)
        {
            var t = ring / (float)radialRings;
            // Dense rings preserve the 5 m field edge and the first few hundred
            // metres; the far end becomes coarse only well beyond the fog band.
            var spread = t * t * (.4f + .6f * t);
            var halfWidth = Mathf.Lerp(innerHalfWidth, outerHalfWidth, spread);
            var halfDepth = Mathf.Lerp(innerHalfDepth, outerHalfDepth, spread);
            var currentRing = new Vector3[boundary.Length];
            for (var i = 0; i < boundary.Length; i++)
            {
                float x, z;
                if (ring == 0)
                {
                    x = boundary[i].X;
                    z = boundary[i].Y;
                }
                else
                {
                    var edge = i;
                    if (edge < sideCellsX)
                    {
                        x = Mathf.Lerp(-halfWidth, halfWidth, edge / (float)sideCellsX);
                        z = centreZ + halfDepth;
                    }
                    else if ((edge -= sideCellsX) < sideCellsZ)
                    {
                        x = halfWidth;
                        z = Mathf.Lerp(centreZ + halfDepth, centreZ - halfDepth, edge / (float)sideCellsZ);
                    }
                    else if ((edge -= sideCellsZ) < sideCellsX)
                    {
                        x = Mathf.Lerp(halfWidth, -halfWidth, edge / (float)sideCellsX);
                        z = centreZ - halfDepth;
                    }
                    else
                    {
                        edge -= sideCellsX;
                        x = -halfWidth;
                        z = Mathf.Lerp(centreZ - halfDepth, centreZ + halfDepth, edge / (float)sideCellsZ);
                    }
                }

                var height = DistantGroundHeight(x, z, centreZ, innerHalfWidth, innerHalfDepth);
                if (ring == 0) height = FieldSurface(x, z);
                currentRing[i] = new Vector3(x, height, z);
            }

            if (previousRing is not null)
            {
                for (var i = 0; i < boundary.Length; i++)
                {
                    var next = (i + 1) % boundary.Length;
                    var innerA = previousRing[i];
                    var outerA = currentRing[i];
                    var innerB = previousRing[next];
                    var outerB = currentRing[next];
                    // Same upward face as the adjacent ApproachFields triangles.
                    foreach (var vertex in new[] { innerA, innerB, outerA, innerB, outerB, outerA })
                    {
                        surface.SetUV(new Vector2(vertex.X, vertex.Z) * .08f);
                        surface.AddVertex(vertex);
                    }
                }
            }
            previousRing = currentRing;
        }

        surface.Index();
        surface.GenerateNormals();
        var mesh = surface.Commit();
        AddChild(new MeshInstance3D
        {
            Name = "DistantSnowfield",
            Layers = PassengerApproach ? PassengerLayer : 1u,
            IgnoreOcclusionCulling = PassengerApproach,
            Mesh = mesh,
            MaterialOverride = PainterlyMaterialLibrary.ForColor("d7dde2", "snow_ground"),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private float DistantGroundHeight(float x, float z, float centreZ, float innerHalfWidth, float innerHalfDepth)
    {
        var edgeX = Mathf.Max(Mathf.Abs(x) - innerHalfWidth, 0f);
        var edgeZ = Mathf.Max(Mathf.Abs(z - centreZ) - innerHalfDepth, 0f);
        var distance = new Vector2(edgeX, edgeZ).Length();
        var transition = Mathf.SmoothStep(0f, 420f, distance);
        // Three broad, low folds overlap beyond the close field. They give
        // the snow horizon a few natural breaks without raising the road or
        // changing its collision height field.
        var broadRelief = .2f
            + 2.2f * Mathf.Sin((x + z * .22f) / 640f)
            + 1.7f * Mathf.Cos((z - x * .15f) / 790f)
            + .85f * Mathf.Sin((x * .8f + z) / 380f);
        var height = Mathf.Lerp(FieldGround(x, z), broadRelief, transition);

        // The village and its collision terrain own the arrival side. Fade the
        // underlay below those authored surfaces after a short transition, so
        // this horizon mesh cannot draw over streets, yards, or buildings.
        if (!PassengerApproach && distance > 55f)
        {
            var world = GlobalTransform * new Vector3(x, height, z);
            var mapGround = Urman.Experiments.AgentBAct1.AgentBAct1HeightField.CollisionGround(world.X, world.Z);
            var localMapGround = mapGround - GlobalPosition.Y;
            var underlayWeight = Mathf.SmoothStep(55f, 230f, distance);
            height = Mathf.Lerp(height, Mathf.Min(height, localMapGround - .35f), underlayWeight);
        }

        return height;
    }

    private void BuildRoad()
    {
        var winterRide = PassengerApproach && VillageSeason.Winter;
        const float laneCentre = 1.35f;
        using var road = new SurfaceTool();
        using var banks = new SurfaceTool();
        using var ruts = new SurfaceTool();
        road.Begin(Mesh.PrimitiveType.Triangles);
        banks.Begin(Mesh.PrimitiveType.Triangles);
        ruts.Begin(Mesh.PrimitiveType.Triangles);

        // A single continuous cross-section from the snowy crown to the
        // field. The wheel channels share edges with the packed snow, so
        // there are no overlaid strips flickering at shallow viewing angles.
        const int samples = 15;
        void Profile(Vector3[] row, float z, float side)
        {
            var axis = RoadX(z);
            var wind = Mathf.Sin(z * .117f + side * 2f);
            var drift = Mathf.Sin(z * .33f - side) * .55f + wind * .45f;
            var settle = Mathf.SmoothStep(RoadEndZ, RoadEndZ + 52f, z);
            var pile = (.38f + .115f * wind + .075f * Mathf.Cos(z * .61f + side)) * settle;
            var level = .2f + SceneryCrest(z);
            Vector3 Point(float offset, float y) => new(axis + side * offset, level + y, z);
            row[0] = Point(0f, .09f + .014f * Mathf.Sin(z * .18f));
            // PhotoNivaApproachPoint follows the +1.35 m lane. Wheel
            // centres on the presentation vehicle are 0.78 m either side.
            for (var wheel = 0; wheel < 2; wheel++)
            {
                var centre = laneCentre + (wheel == 0 ? -.78f : .78f) + .048f * drift;
                var width = .135f + .024f * Mathf.Sin(z * .42f + wheel + side);
                var lip = .074f + .012f * wind;
                var i = 1 + wheel * 4;
                row[i] = Point(centre - width - .105f, lip);
                row[i + 1] = Point(centre - width, .044f);
                row[i + 2] = Point(centre + width, .044f);
                row[i + 3] = Point(centre + width + .105f, lip);
            }
            row[9] = Point(2.78f + .12f * drift, .085f + .02f * wind);
            row[10] = Point(3.12f + .13f * drift, .08f + pile * .70f);
            row[11] = Point(3.54f + .19f * drift, .065f + pile);
            row[12] = Point(3.98f + .23f * drift, .06f + pile * .87f);
            row[13] = Point(4.62f + .30f * drift, .04f + pile * .45f);
            row[14] = Point(6.4f, -.34f);
        }

        void Emit(SurfaceTool surface, Vector3[] row, int index, float along)
        {
            var v = row[index];
            // Same mapping as village lanes: one U span per carriageway, V in
            // metres. Mirror at the crown so both halves share U=0 there.
            // Extend U into the windblown verge: clamping breaks the shader's
            // width estimate from the UV gradient.
            surface.SetUV(winterRide && surface == road
                ? new Vector2(Mathf.Abs(v.X - row[0].X) / (2f * laneCentre), along)
                : new Vector2(v.X, v.Z) * .3f);
            surface.AddVertex(v);
        }

        foreach (var side in new[] { -1f, 1f })
        {
            var previous = new Vector3[samples];
            var current = new Vector3[samples];
            Profile(previous, 40f, side);
            var along = 0f;
            for (var z = 37f; z >= SceneryEndZ; z -= 3f)
            {
                Profile(current, z, side);
                var nextAlong = along + previous[0].DistanceTo(current[0]);
                for (var i = 0; i < samples - 1; i++)
                {
                    var surface = i >= 9 ? banks : !winterRide && (i is 2 or 6) ? ruts : road;
                    var left = side < 0 ? i + 1 : i;
                    var right = side < 0 ? i : i + 1;
                    Emit(surface, previous, left, along);
                    Emit(surface, current, left, nextAlong);
                    Emit(surface, previous, right, along);
                    Emit(surface, previous, right, along);
                    Emit(surface, current, left, nextAlong);
                    Emit(surface, current, right, nextAlong);
                }
                along = nextAlong;
                (previous, current) = (current, previous);
            }
        }
        void Finish(SurfaceTool surface, string name, string color, string material)
        {
            surface.Index();
            surface.GenerateNormals();
            AddChild(new MeshInstance3D { Name = name, Mesh = surface.Commit(),
                MaterialOverride = PainterlyMaterialLibrary.ForColor(color, material) });
        }
        Finish(road, "ApproachRoad", winterRide ? "bec8cf" : "bcc4c9", "snow_road");
        Finish(banks, "ApproachSnowbanks", "d9dfe2", "snow_ground");
        if (!winterRide) Finish(ruts, "ApproachWheelRuts", "929ea6", "snow_road");
    }

    private static (Mesh Mesh, Transform3D Local)? TreeMesh(string scene, string node)
    {
        if (ResourceLoader.Load<PackedScene>(scene) is not { } packed) return null;
        var root = packed.Instantiate<Node3D>();
        try
        {
            if (root.FindChild(node, true, false) is not MeshInstance3D mesh || mesh.Mesh is null) return null;
            var local = Transform3D.Identity;
            for (Node? cursor = mesh; cursor is Node3D spatial && cursor != root; cursor = cursor.GetParent())
                local = spatial.Transform * local;
            return (node.StartsWith("WinterPine", System.StringComparison.Ordinal) ? VillageSeason.Pine(mesh.Mesh) : mesh.Mesh, local);
        }
        finally { root.Free(); }
    }

    // Sample the two rendered triangles of a field cell. On a bank the
    // continuous height at a young tree can sit above the snow we actually see.
    private float PlantedHeight(float x, float z)
    {
        var left = Mathf.Floor(x / FieldCell) * FieldCell;
        var top = Mathf.Ceil(z / FieldCell) * FieldCell;
        var u = (x - left) / FieldCell;
        var v = (top - z) / FieldCell;
        var b = FieldSurface(left + FieldCell, top);
        var c = FieldSurface(left, top - FieldCell);
        return u + v <= 1f
            ? (1f - u - v) * FieldSurface(left, top) + u * b + v * c
            : (u + v - 1f) * FieldSurface(left + FieldCell, top - FieldCell) + (1f - v) * b + (1f - u) * c;
    }

    // Short, uneven stands between the taller field belts. The right pair
    // stays below and on the road side of the wires. Keep the final bend open.
    private static readonly (float Z, float Offset, float Height)[] PassengerVergePines =
    [
        (-226f, -11.8f, 5.3f), (-231f, -8.3f, 2.4f), (-234f, -9.7f, 3.8f),
        (-257f, 7.6f, 3.4f), (-261f, 7.1f, 1.8f),
        (-306f, -8.2f, 2.7f), (-309f, -11.7f, 5.8f), (-314f, -9.5f, 3.1f),
        (-581f, -9.6f, 3.6f), (-586f, -7.9f, 2.1f)
    ];

    // Groves in the fields, then a dense tall forest the road cuts through.
    private void BuildTrees()
    {
        var pine = TreeMesh("res://assets/models/act1/urman_winter_pine_meshy_v1.glb", "WinterPine_LOD2");
        var pineNear = TreeMesh("res://assets/models/act1/urman_winter_pine_meshy_v1.glb", "WinterPine_LOD1");
        var dead = TreeMesh("res://assets/models/act1/urman_winter_dead_tree.glb", "WinterDeadTree_LOD2");
        var birch = TreeMesh("res://assets/models/act1/urman_winter_birch_meshy_v2.glb", "WinterBirch_LOD2");
        var birchNear = TreeMesh("res://assets/models/act1/urman_winter_birch_meshy_v2.glb", "WinterBirch_LOD1");
        if (pine is null || pineNear is null || dead is null) return;
        var far = new List<Transform3D>(); var near = new List<Transform3D>(); var bare = new List<Transform3D>();
        var fieldBirches = new List<Transform3D>(); var roadsideBirches = new List<Transform3D>();
        var winterRide = PassengerApproach && VillageSeason.Winter;
        // The one-metre Meshy pine is already only 0.44 m across. Match the
        // night forest's proportions, leaving the power line and the view
        // towards the figure at the forest entrance as open as before.
        bool WidenCrown(float x, float z)
        {
            var offset = x - RoadX(z);
            return PassengerApproach && Mathf.Abs(offset - 11f) > 7f
                && !(offset < 0f && offset > -32f && z > ForestStart - 35f && z < ForestStart + 32f);
        }
        void Birch(float x, float z, float height)
        {
            if (birch is null || birchNear is null) { Tree(x, z, height, true); return; }
            var width = height * (WidenCrown(x, z) ? _rng.RandfRange(.7f, .9f) : _rng.RandfRange(.34f, .48f));
            var pose = new Transform3D(new Basis(Vector3.Up, _rng.RandfRange(0, Mathf.Tau))
                * Basis.FromScale(new Vector3(width, height, width)), new(x, FieldSurface(x, z) - .10f, z));
            (Mathf.Abs(x - RoadX(z)) < 27f ? roadsideBirches : fieldBirches).Add(pose);
        }
        void Tree(float x, float z, float height, bool leafless, bool sapling = false)
        {
            var girth = height * (leafless ? _rng.RandfRange(.36f, .50f) : _rng.RandfRange(.30f, .43f));
            // Young pines keep their low whorls. Bury the exposed stem in the
            // drift rather than shrinking an adult tree to a narrow spike.
            if (sapling) girth *= winterRide ? 3.1f : 1.55f;
            else if (!leafless && WidenCrown(x, z)) girth *= 2f;
            var ground = PassengerApproach && sapling ? PlantedHeight(x, z) : FieldSurface(x, z);
            var sink = winterRide && sapling ? height * .16f : .12f;
            var t = new Transform3D(new Basis(Vector3.Up, _rng.RandfRange(0, Mathf.Tau)) * Basis.FromScale(new Vector3(girth, height, girth)),
                new Vector3(x, ground - sink, z));
            if (leafless) bare.Add(t);
            else if (Mathf.Abs(x - RoadX(z)) < 22f) near.Add(t);
            else far.Add(t);
        }
        // Field groves: birch-like leafless clumps and small pine islands.
        for (var grove = 0; grove < 18; grove++)
        {
            var gz = _rng.RandfRange(-RoadLength * .58f, 20f);
            var side = _rng.Randf() < .5f ? -1f : 1f;
            var gx = RoadX(gz) + side * _rng.RandfRange(28f, 150f);
            var leafless = _rng.Randf() < .55f;
            for (var index = 0; index < 5 + _rng.RandiRange(0, 6); index++)
            {
                // Open up the far groves into staggered windbreaks. Keep
                // the near islands and the strip under the power line clear.
                var x = gx + _rng.RandfRange(-9f, 9f);
                var z = gz + _rng.RandfRange(-9f, 9f);
                if (Mathf.Abs(gx - RoadX(gz)) > 60f)
                {
                    z += (index - 3) * 5.3f;
                    x = Mathf.Clamp(x + (z - gz) * .35f * side, -165f, 165f);
                }
                if (leafless) Birch(x, z, _rng.RandfRange(8f, 14f));
                else Tree(x, z, _rng.RandfRange(11f, 19f), false);
            }
        }
        // Field boundaries pass close to the window: ordinary birch shelter
        // belts give depth and parallax without turning farmland into forest.
        var nextVergePine = 0;
        foreach (var (centre, side) in new[] { (-55f, -1f), (-135f, 1f), (-270f, -1f), (-340f, 1f) })
            for (var index = 0; index < 5; index++)
            {
                var along = (index - 2) / 2f;
                var z = centre + (index - 2) * 4.8f + _rng.RandfRange(-1.4f, 1.4f);
                var arc = 2.4f * (1f - along * along);
                var x = RoadX(z) + side * (_rng.RandfRange(17f, 25f) + arc);
                var height = _rng.RandfRange(9f, 14f);
                // The passenger wakes at Z=-200. Trade only existing near
                // birches behind the car, keeping both RNG draws and all LOD2 slots.
                if (PassengerApproach && centre > -200f && nextVergePine < PassengerVergePines.Length
                    && birch is not null && birchNear is not null && Mathf.Abs(x - RoadX(z)) < 27f)
                {
                    var (station, offset, youngHeight) = PassengerVergePines[nextVergePine++];
                    Tree(RoadX(station) + offset, station, youngHeight, false, sapling: true);
                }
                else
                {
                    if (winterRide && centre < -200f)
                    {
                        // The two visible birch stands break into a tall pair
                        // with younger stems on one flank, clear of the wires.
                        height *= index switch { 0 => .43f, 1 => .68f, 2 => 1.05f, 3 => .91f, _ => .52f };
                        x += side * (side < 0f ? 5f * along - 3f : 3.2f * (1f - along));
                    }
                    Birch(x, z, height);
                }
            }
        // A single jittered grid caps the forest at 480 candidate instances
        // (40 rows × 6 lanes × 2 sides), rather than 3,750 densely repeated
        // slots. It enters gradually, opens a paired roadside sightline, then thins
        // over the final 135 m so the already-built village yards appear ahead.
        const float forestRowStep = 8f;
        const float villageRevealLength = 135f;
        const float sightlineWindowZ = -468f;
        const float sightlineWindowHalfLength = 12f;
        var forestLanes = new[] { 14f, 27f, 41f, 57f, 75f, 96f };
        for (var rowZ = ForestStart + 24f; rowZ > RoadEndZ; rowZ -= forestRowStep)
        {
            var forestEntry = 1f - Mathf.SmoothStep(ForestStart - 18f, ForestStart + 24f, rowZ);
            var villageReveal = 1f - Mathf.SmoothStep(RoadEndZ, RoadEndZ + villageRevealLength, rowZ);
            var density = forestEntry * (1f - villageReveal);
            var clearNearRoad = Mathf.Abs(rowZ - sightlineWindowZ) < sightlineWindowHalfLength;
            foreach (var side in new[] { -1f, 1f })
            for (var lane = 0; lane < forestLanes.Length; lane++)
            {
                if (clearNearRoad && lane < 2) continue;
                if (density <= 0f || _rng.Randf() >= density) continue;

                // Keep the same two RNG draws and utility-corridor decision as
                // before; widen their placement effect without shifting the
                // later power-line jitter sequence.
                var rowJitter = _rng.RandfRange(-1.8f, 1.8f);
                var laneJitter = _rng.RandfRange(-1.8f, 1.8f);
                var z = rowZ + rowJitter * (2.8f / 1.8f);
                var corridorOffset = forestLanes[lane] + laneJitter;
                var offset = forestLanes[lane] + laneJitter * (2.6f / 1.8f);
                var x = RoadX(z) + side * offset;
                var roadOffset = (RoadX(z) + side * corridorOffset) - RoadX(z);
                // The utility corridor continues into the settlement; trunks
                // stay out of the existing poles and wires on the right.
                if (Mathf.Abs(roadOffset - 11f) < 3f) continue;

                var species = _rng.Randf();
                // Bring a few distant conifers into loose groups of young
                // growth below the tall canopy. Keep their slots and random
                // draws, but use solid near trees here too. Leave the figure's
                // approach, the second clearing and the final reveal open.
                if (lane >= 3 && species >= .36f && z > RoadEndZ + villageRevealLength
                    && (side > 0f || z < ForestStart - 45f)
                    && Mathf.Abs(z - sightlineWindowZ) > sightlineWindowHalfLength + 5f
                    && Mathf.Sin(rowZ * .19f + side * 2f) > -.28f)
                {
                    var nearZ = z + (lane - 4f) * 2.4f;
                    var verge = (side > 0 ? 7f : 8.5f) + laneJitter * .45f;
                    Tree(RoadX(nearZ) + side * verge, nearZ, _rng.RandfRange(1.45f, 4.1f), false, sapling: true);
                    continue;
                }
                if (species < .28f) Birch(x, z, _rng.RandfRange(11f, 17f));
                else if (species < .36f) Tree(x, z, _rng.RandfRange(10f, 15f), true);
                else Tree(x, z, _rng.RandfRange(16f, 23f), false);
            }
        }
        if (PassengerApproach)
        {
            // Stagger small stands across the slopes behind the existing trees.
            // Use only the four-triangle, shadowless pine in the far batches.
            // A separate seed leaves the roadside trees and poles unchanged.
            using var ridge = new RandomNumberGenerator { Seed = 0x52494447 };
            void RidgePine(float x, float z, float height, bool young = false)
            {
                var width = height * (young ? ridge.RandfRange(.94f, 1.34f) : ridge.RandfRange(.70f, .90f));
                var basis = new Basis(Vector3.Up, ridge.RandfRange(0f, Mathf.Tau))
                    * Basis.FromScale(new Vector3(width, height, width));
                var sink = young ? height * .17f : .28f;
                far.Add(new Transform3D(basis, new Vector3(x, PlantedHeight(x, z) - sink, z)));
            }
            foreach (var side in new[] { -1f, 1f })
            for (var centre = -125f; centre > SceneryEndZ + 22f; centre -= ridge.RandfRange(42f, 68f))
            {
                var across = side * ridge.RandfRange(85f, 137f);
                var count = ridge.RandiRange(11, 19);
                for (var index = 0; index < count; index++)
                {
                    var along = ((index + ridge.RandfRange(.15f, .85f)) / count - .5f) * 44f;
                    var z = centre + along;
                    var x = across + along * .36f + ridge.RandfRange(-9f, 9f);
                    var height = ridge.RandfRange(10f, 20f) - .16f * Mathf.Abs(along);
                    // Draw part of each outer grove down the slope on the
                    // open stretches only. Retain the ridge behind the gap.
                    if (index < count / 3 && (z is < -205f and > -355f || z is < -545f and > -645f))
                    {
                        var slope = 52f + (Mathf.Abs(across) - 85f) * .35f;
                        x = RoadX(z) + side * slope + (x - across) * .5f;
                        height *= .78f;
                    }
                    RidgePine(x, z, height);
                }
            }
            // Frame the open road beyond the join. Keep the low centre clear
            // for the title and the first view of the street behind it.
            foreach (var side in new[] { -1f, 1f })
            for (var offset = side < 0f ? 12f : 20f; offset < 82f; offset += ridge.RandfRange(2.4f, 5.8f))
            {
                var z = SceneryEndZ + ridge.RandfRange(5f, 22f) + offset * .32f;
                var height = ridge.RandfRange(6f, 10f) + Mathf.SmoothStep(25f, 65f, offset) * 5f;
                RidgePine(RoadX(z) + side * offset, z, height);
            }
            if (winterRide)
            {
                // Low fingers of woodland reach down from the ridge. Alternate
                // banks around the bends, leaving the fields between them open.
                // Only four-triangle crowns here, beyond the solid verge trees.
                foreach (var (toe, offset, sweep, count) in new[]
                {
                    (-231f, -26f, -16f, 10), (-256f, 32f, 19f, 8),
                    (-268f, -32f, -23f, 9), (-311f, -25f, 14f, 13),
                    (-342f, 29f, -18f, 12), (-350f, -37f, 19f, 8),
                    (-408f, 27f, -14f, 8), (-511f, -28f, 16f, 9)
                })
                {
                    var side = Mathf.Sign(offset);
                    for (int i = 0; i < count; i++)
                    {
                        var rise = (i + ridge.Randf()) / count;
                        var z = toe + sweep * rise + ridge.RandfRange(-1f, 1f) * (4f + rise * 9f);
                        var distance = Mathf.Abs(offset) + rise * 31f + ridge.RandfRange(-2f, 2f);
                        var height = (4.3f + rise * 10.5f) * ridge.RandfRange(.64f, 1.18f);
                        RidgePine(RoadX(z) + side * distance, z, height, young: true);
                    }
                    // A coppice at the foot of the stand moves past the side
                    // window. Sink the bare trunks so only their forks show.
                    var foot = side < 0f ? ridge.RandfRange(9f, 16f) : ridge.RandfRange(17f, 21f);
                    var stems = ridge.RandiRange(2, 4);
                    for (int i = 0; i < stems; i++)
                    {
                        var z = toe + ridge.RandfRange(-2f, 2f);
                        var x = RoadX(z) + side * (foot + ridge.RandfRange(-1.1f, 1.1f));
                        var h = ridge.RandfRange(1.7f, 3.8f);
                        var basis = new Basis(Vector3.Up, ridge.RandfRange(0f, Mathf.Tau))
                            * new Basis(Vector3.Forward, ridge.RandfRange(-.30f, .30f))
                            * Basis.FromScale(new Vector3(h * 1.4f, h, h * 1.4f));
                        bare.Add(new Transform3D(basis, new Vector3(x, PlantedHeight(x, z) - h * .42f, z)));
                    }
                }
            }
        }
        if (winterRide)
        {
            _windowShade = new Vector2[1 + (int)(-RoadEndZ * ShadeSamplesPerMetre)];
            BakeWindowShade(near, pineNear.Value, 1f);
            if (birchNear is { } branches) BakeWindowShade(roadsideBirches, branches, .38f);
        }
        Add("GroveAndForestFar", pine.Value, far);
        Add("ForestNear", pineNear.Value, near);
        Add("LeaflessGroves", dead.Value, bare);
        if (birch is { } farBirch && birchNear is { } closeBirch)
        {
            Add("FieldBirchFar", farBirch, fieldBirches);
            Add("RoadsideBirchNear", closeBirch, roadsideBirches);
        }
    }

    // Wind scours the exposed fields, leaving the cut through the forest still.
    // Integrate only the air between the windscreen and the first solid surface.
    private void BuildDriftingSnow()
    {
        var material = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode unshaded, cull_front, depth_test_disabled, depth_draw_never, shadows_disabled, fog_disabled;
            uniform sampler2D depth_map : hint_depth_texture, filter_nearest, repeat_disable;
            uniform sampler2D snow : filter_linear_mipmap, repeat_enable;
            uniform vec3 sun_axis;
            uniform vec3 sun_color : source_color;
            uniform float wind;
            varying vec3 eye;
            varying vec3 corner;
            void vertex() {
                eye = transpose(mat3(MODEL_MATRIX)) * (CAMERA_POSITION_WORLD - MODEL_MATRIX[3].xyz);
                corner = VERTEX;
            }
            void fragment() {
                vec3 ray = normalize(corner-eye);
                vec3 extent = vec3(24.,2.,12.);
                vec3 a = (-extent-eye)/(ray+vec3(.000001));
                vec3 b = (extent-eye)/(ray+vec3(.000001));
                vec3 front = min(a,b);
                float start = max(max(front.x, front.z),max(front.y,2.4));
                float depth = textureLod(depth_map,SCREEN_UV,0.).r;
                #if CURRENT_RENDERER == RENDERER_COMPATIBILITY
                    depth = depth*2.-1.;
                #endif
                vec4 pos = INV_PROJECTION_MATRIX * vec4(SCREEN_UV*2.-1.,depth,1.);
                float end = min(length(corner-eye),length(pos.xyz)/max(.00001,pos.w));
                if (start >= end) discard;
                float step_size = (end-start)*.2;
                float powder = 0.;
                float glint = 0.;
                for (int i=0; i<5; i++) {
                    vec3 p = eye + ray*(start+(float(i)+.5)*step_size);
                    vec2 flow = p.xz + vec2(-wind, .13*wind+.28*p.x);
                    float roll = textureLod(snow,flow*vec2(.036,.103),3.).r;
                    float lift = p.y+.92-.23*roll-.23*sin(.46*p.z+.23*p.x-.16*wind);
                    float edge = 1.-smoothstep(.42,1.,max(abs(p.x)/24.,abs(p.z)/12.));
                    float layer = (1.-smoothstep(.04,.40+roll*.68,abs(lift)))*edge;
                    float grains = textureLod(snow,flow*vec2(.12,.46) + p.y*.4,2.).g;
                    powder += layer*(.22+roll)*grains;
                    glint += layer*roll*roll;
                }
                float against = smoothstep(.62,1.,dot(normalize(mat3(MODEL_MATRIX)*ray),sun_axis));
                vec3 warm = sun_color*(.6+.6*glint/max(.5,powder));
                ALBEDO = mix(vec3(.33,.46,.66),warm,.75*against);
                ALPHA = (1.-exp(-.094*powder*step_size))*(1.-smoothstep(66.,92.,start));
            }
            """ } };
        var profile = VillageSeason.Exterior(false);
        material.SetShaderParameter("sun_axis", Basis.FromEuler(profile.SunRotation * (Mathf.Pi / 180f)).Z);
        material.SetShaderParameter("sun_color", profile.SunColor);
        material.SetShaderParameter("snow", ResourceLoader.Load<Texture2D>("res://assets/textures/painterly/snow_micro_response.png"));
        _snowDrift = material;
        var bank = new BoxMesh { Size = new(48f, 4f, 24f), Material = material };
        foreach (var (z, side, yaw) in new[] { (-242f, 5f, -.26f), (-303f, -7f, .29f),
            (-365f, 5f, -.34f), (-555f, -4f, .16f), (-626f, 6f, -.16f) })
            AddChild(new MeshInstance3D
            {
                Name = "GroundDrift", Mesh = bank, Position = new(RoadX(z) + side, 1.53f, z),
                Rotation = new(0f, yaw, 0f), VisibilityRangeEnd = 124f,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
    }

    private ShaderMaterial? _snowDrift;
    private W01Controller.CrowFlight? _wireCrows;
    private float _takeoffAt = -1f;

    internal void UpdatePassengerSky(float seconds, float distance, bool still)
    {
        if (!still) _snowDrift?.SetShaderParameter("wind", seconds * 2.8f);
        if (_wireCrows is not { } birds) return;
        if (still || (_takeoffAt >= 0f && seconds - _takeoffAt > 5f))
        {
            birds.Root.QueueFree();
            _wireCrows = null;
            return;
        }
        if (distance < 49f) return;
        if (_takeoffAt < 0f) _takeoffAt = seconds;
        PoseWireCrows(birds, seconds - _takeoffAt);
    }

    private static void PoseWireCrows(W01Controller.CrowFlight birds, float age)
    {
        for (var i = 0; i < 3; i++)
        {
            var t = Mathf.Max(0f, age - i * .24f);
            var leap = Mathf.SmoothStep(0f, .22f, t);
            var beat = t * (23f + i * 1.6f);
            var speed = 7.4f - i * .53f;
            // Drop off the crossarm before gaining height over the road.
            var climb = .88f + i * .24f;
            var position = new Vector3((i - 1) * .54f - speed * t + 1.1f * (1f - Mathf.Exp(-4f * t)),
                .105f + (i == 1 ? .45f : 0f) + climb * t - 1.65f * (1f - Mathf.Exp(-2f * t))
                    + .05f * Mathf.Sin(beat) * leap, -(2f + i) * t);
            var heading = new Vector3(-speed, leap * (climb - 3.3f * Mathf.Exp(-2f * t)), -2f - i);
            var pose = new Transform3D(Basis.LookingAt(-heading, Vector3.Up), position);
            birds.Pose(i, pose, (.12f + .94f * Mathf.Sin(beat)) * leap, 1.35f * (1f - leap));
        }
    }

    // The snow bounce through each window follows the planted crowns. Project
    // them onto the passenger lane before the transforms become cell-relative.
    private void BakeWindowShade(List<Transform3D> trees, (Mesh Mesh, Transform3D Local) source, float opacity)
    {
        var crown = source.Local * source.Mesh.GetAabb();
        foreach (var tree in trees)
        {
            var bounds = tree * crown;
            var centre = bounds.GetCenter();
            var laneX = RoadX(centre.Z) + 1.35f;
            var offset = centre.X - laneX;
            var slope = (RoadX(centre.Z + 1f) - RoadX(centre.Z - 1f)) * .5f;
            var station = -(centre.Z + offset * slope / (1f + slope * slope));
            var height = Mathf.Max(0f, bounds.End.Y - Ground(laneX, centre.Z) - .8f);
            var cover = opacity * Mathf.Clamp((height * .5f + bounds.Size.Z * 1.6f) / Mathf.Max(1f, Mathf.Abs(offset)), 0f, 1f);
            var radius = Mathf.Clamp(2.6f + bounds.Size.Z * .6f, 3.5f, 8f);
            var first = Mathf.Max(0, Mathf.FloorToInt((station - radius) * ShadeSamplesPerMetre));
            var last = Mathf.Min(_windowShade.Length - 1, Mathf.CeilToInt((station + radius) * ShadeSamplesPerMetre));
            for (var i = first; i <= last; i++)
            {
                var weight = cover * (1f - Mathf.SmoothStep(0f, radius, Mathf.Abs(i / ShadeSamplesPerMetre - station)));
                ref var shade = ref _windowShade[i];
                if (offset < 0f) shade.X = Mathf.Max(shade.X, weight);
                else shade.Y = Mathf.Max(shade.Y, weight);
            }
        }
    }

    internal Vector2 WindowShade(float localZ)
    {
        if (_windowShade.Length == 0) return Vector2.Zero;
        var sample = Mathf.Clamp(-localZ * ShadeSamplesPerMetre, 0f, _windowShade.Length - 1f);
        var left = Mathf.Min((int)sample, _windowShade.Length - 2);
        return _windowShade[left].Lerp(_windowShade[left + 1], sample - left);
    }

    private void Add(string name, (Mesh Mesh, Transform3D Local) source, List<Transform3D> transforms)
    {
        if (transforms.Count == 0) return;
        // One 700 m batch forced every near tree into rendering whenever any
        // part of the road was visible. Keep the same trees in local cells.
        foreach (var cell in transforms.GroupBy(t => new Vector2I(
                     Mathf.FloorToInt(t.Origin.X / 48f), Mathf.FloorToInt(t.Origin.Z / 48f))))
        {
            var items = cell.ToArray();
            var origin = new Vector3(cell.Key.X * 48f, 0, cell.Key.Y * 48f);
            var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = source.Mesh, InstanceCount = items.Length };
            for (var index = 0; index < items.Length; index++)
            {
                var local = items[index];
                local.Origin -= origin;
                multi.SetInstanceTransform(index, local * source.Local);
            }
            var isNear = name.EndsWith("Near", StringComparison.Ordinal);
            AddChild(new MultiMeshInstance3D { Name = name + "_" + cell.Key.X + "_" + cell.Key.Y,
                Position = origin, Multimesh = multi,
                VisibilityRangeEnd = isNear ? NearTreeVisibilityEnd : FarTreeVisibilityEnd,
                VisibilityRangeEndMargin = isNear ? NearTreeVisibilityFade : FarTreeVisibilityFade,
                VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
                CastShadow = name.EndsWith("Near", StringComparison.Ordinal) ? GeometryInstance3D.ShadowCastingSetting.On
                    : GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    private void BuildPowerLine()
    {
        var wood = PainterlyMaterialLibrary.ForColor("5a4a3a", "wood");
        var wire = new StandardMaterial3D { AlbedoColor = new Color(.1f, .1f, .1f), Roughness = 1f };
        Vector3? previous = null;
        for (var z = 30f; z > SceneryEndZ + 5f; z -= 46f)
        {
            var x = RoadX(z) + 11f;
            var foot = new Vector3(x, FieldSurface(x, z) - .12f, z);
            var pole = new MeshInstance3D { Name = $"Pole{(int)-z}",
                RotationDegrees = new Vector3(_rng.RandfRange(-2, 2), 0, _rng.RandfRange(-3, 3)),
                Mesh = new CylinderMesh { TopRadius = .1f, BottomRadius = .14f, Height = 8.4f, RadialSegments = 7 },
                MaterialOverride = wood };
            pole.Position = foot + pole.Basis.Y * 4.2f;
            AddChild(pole);
            var crossarm = foot + pole.Basis.Y * 7.9f;
            AddChild(new MeshInstance3D { Position = crossarm, Mesh = new BoxMesh { Size = new Vector3(1.6f, .1f, .1f) }, MaterialOverride = wood });
            var top = crossarm + Vector3.Up * .05f;
            if (PassengerApproach && z == -292f)
            {
                _wireCrows = new W01Controller.CrowFlight(3);
                _wireCrows.Root.Position = top;
                PoseWireCrows(_wireCrows, 0f);
                _wireCrows.Show(3);
                AddChild(_wireCrows.Root);
            }
            if (previous is { } last)
            {
                foreach (var side in new[] { -.7f, .7f })
                {
                    var a = last + Vector3.Right * side; var b = top + Vector3.Right * side;
                    var mid = (a + b) * .5f + Vector3.Down * .6f;
                    Span(a, mid, wire); Span(mid, b, wire);
                }
            }
            previous = top;
        }
    }

    private void Span(Vector3 a, Vector3 b, Material material)
    {
        var length = a.DistanceTo(b);
        var segment = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = .012f, BottomRadius = .012f, Height = length, RadialSegments = 4 }, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(segment);
        var up = (b - a).Normalized();
        var side = up.Cross(Vector3.Forward).LengthSquared() > .01f ? up.Cross(Vector3.Forward).Normalized() : Vector3.Right;
        segment.Transform = new Transform3D(new Basis(side, up, side.Cross(up)), (a + b) * .5f);
    }

    // The district bus stop where babai picked Aidar up (the bus is backstory).
    private void BuildBusStop()
    {
        const float z = 26f;
        var x = RoadX(z) - 6.2f;
        var stop = new Node3D { Name = "DistrictBusStop", Position = new Vector3(x, Ground(x, z), z), RotationDegrees = new Vector3(0, 90, 0) };
        AddChild(stop);
        var metal = PainterlyMaterialLibrary.ForColor("5d6f7c", "wood_painted_blue");
        stop.AddChild(new MeshInstance3D { Position = new Vector3(0, 1.2f, -.9f), Mesh = new BoxMesh { Size = new Vector3(3.4f, 2.4f, .08f) }, MaterialOverride = metal });
        stop.AddChild(new MeshInstance3D { Position = new Vector3(0, 2.45f, -.35f), Mesh = new BoxMesh { Size = new Vector3(3.6f, .1f, 1.3f) }, MaterialOverride = metal });
        stop.AddChild(new MeshInstance3D { Position = new Vector3(0, 2.52f, -.35f), Mesh = new BoxMesh { Size = new Vector3(3.6f, .1f, 1.3f) }, MaterialOverride = PainterlyMaterialLibrary.ForColor("e8ecef", "snow_roof") });
        foreach (var side in new[] { -1.7f, 1.7f })
            stop.AddChild(new MeshInstance3D { Position = new Vector3(side, 1.2f, -.35f), Mesh = new BoxMesh { Size = new Vector3(.08f, 2.4f, 1.2f) }, MaterialOverride = metal });
        stop.AddChild(new MeshInstance3D { Position = new Vector3(0, .45f, -.6f), Mesh = new BoxMesh { Size = new Vector3(2.8f, .08f, .4f) }, MaterialOverride = PainterlyMaterialLibrary.ForColor("6b5846", "wood") });
        stop.AddChild(new Label3D { Text = "Кара-Урман борылышы\nПоворот на Кара-Урман", Position = new Vector3(0, 2.15f, -.84f), FontSize = 42, PixelSize = .006f, Modulate = new Color(.95f, .95f, .9f), OutlineSize = 6 });
    }

    private void BuildVillageSign()
    {
        const float z = -205f;
        var x = RoadX(z) + 4.6f;
        var sign = new Node3D { Name = "VillageSign", Position = new Vector3(x, FieldSurface(x, z), z) };
        AddChild(sign);
        var post = PainterlyMaterialLibrary.ForColor("7c858c", "wood");
        foreach (var side in new[] { -.7f, .7f })
            sign.AddChild(new MeshInstance3D { Position = new Vector3(side, 1.2f, 0), Mesh = new CylinderMesh { TopRadius = .04f, BottomRadius = .04f, Height = 2.4f }, MaterialOverride = post });
        sign.AddChild(new MeshInstance3D { Position = new Vector3(0, 2.1f, 0), Mesh = new BoxMesh { Size = new Vector3(1.9f, .8f, .05f) }, MaterialOverride = PainterlyMaterialLibrary.ForColor("f1f0ea", "plastic_abs") });
        sign.AddChild(new Label3D { Text = "КАРА УРМАН\nКАРА-УРМАН", Position = new Vector3(0, 2.1f, .03f), FontSize = 64, PixelSize = .005f, Modulate = new Color(.08f, .09f, .1f), OutlineSize = 0 });
        sign.AddChild(new MeshInstance3D { Position = new Vector3(0, 2.1f, -.03f), Mesh = new BoxMesh { Size = new Vector3(1.94f, .84f, .02f) }, MaterialOverride = PainterlyMaterialLibrary.ForColor("30343a", "plastic_abs") });
    }

    // Someone stands in the snow where the forest begins, too far to make out.
    private void BuildEdgeFigure()
    {
        EdgeFigureZ = ForestStart - 30f;
        if (DisplayServer.GetName() == "headless") return;
        // On the passenger road the far treeline is behind the mirror charm.
        var x = RoadX(EdgeFigureZ) - (PassengerApproach ? 6.6f : 26f);
        _edge = new W01Controller.WatchSilhouette("ForestEdgeFigure");
        var actor = _edge.Actor;
        actor.Position = new Vector3(x, PlantedHeight(x, EdgeFigureZ) - .09f, EdgeFigureZ);
        _edge.Skin.MaterialOverride = new StandardMaterial3D { AlbedoColor = new("272b35"), Roughness = .92f };
        AddChild(actor);
        var bend = EdgeFigureZ + 52f;
        actor.LookAt(ToGlobal(new Vector3(RoadX(bend), actor.Position.Y, bend)), Vector3.Up);
        _edge.Motion?.Play("noticed");
        _edge.Pose(0f);
        actor.Show();
    }

    // The hand follows the car through the clearing, even when the passenger
    // is reading. Keep the gesture on the ride clock, independent of the bark.
    internal void PassEdgeFigure(float gap, bool reducedMotion)
    {
        if (_edge is null || gap >= 61f) return;
        if (gap <= 17f) { _edge.Actor.Hide(); return; }
        float reach = Mathf.SmoothStep(0f, 1f, (61f - gap) / 16f);
        float withdraw = Mathf.SmoothStep(0f, 1f, (35f - gap) / 12f);
        if (!reducedMotion) _edge.Pose(reach * (1f - withdraw), withdraw);
        _edge.Skin.Transparency = Mathf.SmoothStep(0f, 1f, (23f - gap) / 6f);
    }
}
