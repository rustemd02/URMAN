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
    private const float NearTreeVisibilityEnd = 460f;
    private const float NearTreeVisibilityFade = 60f;
    private const float FarTreeVisibilityEnd = 900f;
    private const float FarTreeVisibilityFade = 140f;

    private readonly RandomNumberGenerator _rng = new() { Seed = 0x55524d32 };

    /// <summary>Ends the field mesh where the rendered road meets existing terrain.</summary>
    public bool TrimGroundAtRoadEnd { get; set; }
    public Node3D? EdgeFigure { get; private set; }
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
        // AlignPhotoNivaApproachToVillage sets this node's final transform just
        // after AddChild returns. Build the distant continuation after that so
        // it can sit below the real village terrain where the two overlap.
        CallDeferred(nameof(BuildDistantGround));
        BuildRoad();
        BuildTrees();
        BuildPowerLine();
        BuildBusStop();
        BuildVillageSign();
        BuildEdgeFigure();
    }

    private static float FieldSurface(float px, float pz)
    {
        // Keep the coarse field below both tyre channels even on a bend.
        var offset = Mathf.Abs(px - RoadX(pz));
        var rolls = Mathf.Sin(px * .086f + pz * .042f) * .46f
            + Mathf.Sin(px * .053f - pz * .108f) * .26f;
        var field = Ground(px, pz) + rolls * Mathf.SmoothStep(28f, 75f, offset)
            * Mathf.SmoothStep(0f, 24f, FieldHalfWidth - Mathf.Abs(px))
            * Mathf.SmoothStep(RoadEndZ, RoadEndZ + 80f, pz);
        return Mathf.Lerp(.16f, field, Mathf.SmoothStep(5f, 10f, offset));
    }

    private void BuildGround()
    {
        const float cell = 5f;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var groundEndZ = TrimGroundAtRoadEnd ? RoadEndZ : -RoadLength - 60f;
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
    /// passenger-camera far plane. Where it crosses the authored village, it
    /// sinks below the real height field instead of covering it.
    /// </summary>
    private void BuildDistantGround()
    {
        const float fieldStartZ = 40f;
        const float innerHalfWidth = FieldHalfWidth;
        const int sideCellsX = 68;   // 5 m samples, matching ApproachFields
        var sideCellsZ = TrimGroundAtRoadEnd ? 144 : 148;  // 5 m samples, matching ApproachFields
        // Spend the triangles close to the car. Preserve the first ~5 m
        // spacing at the rim and coarsen the rings beyond the visible fields.
        const int radialRings = 23;
        const float outerHalfWidth = 6500f;
        const float outerHalfDepth = 6500f;

        var groundEndZ = TrimGroundAtRoadEnd ? RoadEndZ : -RoadLength - 60f;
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
                    foreach (var vertex in new[] { innerA, outerA, innerB, innerB, outerA, outerB })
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
        var height = Mathf.Lerp(Ground(x, z), broadRelief, transition);

        // The village and its collision terrain own the arrival side. Fade the
        // underlay below those authored surfaces after a short transition, so
        // this horizon mesh cannot draw over streets, yards, or buildings.
        if (distance > 55f)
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
            Vector3 Point(float offset, float y) => new(axis + side * offset, .2f + y, z);
            row[0] = Point(0f, .09f + .014f * Mathf.Sin(z * .18f));
            // PhotoNivaApproachPoint follows the +1.35 m lane. Wheel
            // centres on the presentation vehicle are 0.78 m either side.
            for (var wheel = 0; wheel < 2; wheel++)
            {
                var centre = 1.35f + (wheel == 0 ? -.78f : .78f) + .048f * drift;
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

        static void Emit(SurfaceTool surface, Vector3 v)
        {
            surface.SetUV(new Vector2(v.X, v.Z) * .3f);
            surface.AddVertex(v);
        }

        foreach (var side in new[] { -1f, 1f })
        {
            var previous = new Vector3[samples];
            var current = new Vector3[samples];
            Profile(previous, 40f, side);
            for (var z = 37f; z >= RoadEndZ; z -= 3f)
            {
                Profile(current, z, side);
                for (var i = 0; i < samples - 1; i++)
                {
                    var surface = i >= 9 ? banks : i is 2 or 6 ? ruts : road;
                    var left = side < 0 ? i + 1 : i;
                    var right = side < 0 ? i : i + 1;
                    Emit(surface, previous[left]); Emit(surface, current[left]); Emit(surface, previous[right]);
                    Emit(surface, previous[right]); Emit(surface, current[left]); Emit(surface, current[right]);
                }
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
        Finish(road, "ApproachRoad", "bcc4c9", "snow_road");
        Finish(banks, "ApproachSnowbanks", "d9dfe2", "snow_ground");
        Finish(ruts, "ApproachWheelRuts", "929ea6", "snow_road");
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
        // The GLB tree meshes are authored at exactly one metre tall; height is
        // the intended world-space height, while the lower X/Z multiplier keeps
        // their crowns from turning into overlapping walls.
        void Birch(float x, float z, float height)
        {
            if (birch is null || birchNear is null) { Tree(x, z, height, true); return; }
            var width = height * _rng.RandfRange(.34f, .48f);
            var pose = new Transform3D(new Basis(Vector3.Up, _rng.RandfRange(0, Mathf.Tau))
                * Basis.FromScale(new Vector3(width, height, width)), new(x, FieldSurface(x, z) - .10f, z));
            (Mathf.Abs(x - RoadX(z)) < 27f ? roadsideBirches : fieldBirches).Add(pose);
        }
        void Tree(float x, float z, float height, bool leafless, bool sapling = false)
        {
            var girth = height * (leafless ? _rng.RandfRange(.36f, .50f) : _rng.RandfRange(.30f, .43f));
            if (sapling) girth *= 1.55f;
            var t = new Transform3D(new Basis(Vector3.Up, _rng.RandfRange(0, Mathf.Tau)) * Basis.FromScale(new Vector3(girth, height, girth)),
                new Vector3(x, FieldSurface(x, z) - .12f, z));
            if (leafless) bare.Add(t);
            else if (!sapling && Mathf.Abs(x - RoadX(z)) < 22f) near.Add(t);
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
        foreach (var (centre, side) in new[] { (-55f, -1f), (-135f, 1f), (-270f, -1f), (-340f, 1f) })
            for (var index = 0; index < 5; index++)
            {
                var along = (index - 2) / 2f;
                var z = centre + (index - 2) * 4.8f + _rng.RandfRange(-1.4f, 1.4f);
                var arc = 2.4f * (1f - along * along);
                Birch(RoadX(z) + side * (_rng.RandfRange(17f, 25f) + arc), z, _rng.RandfRange(9f, 14f));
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
                // growth below the tall canopy. Reuse their original LOD2
                // slots and random draws. Leave the figure's approach, the
                // second clearing and the final reveal open.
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
        Add("GroveAndForestFar", pine.Value, far);
        Add("ForestNear", pineNear.Value, near);
        Add("LeaflessGroves", dead.Value, bare);
        if (birch is { } farBirch && birchNear is { } closeBirch)
        {
            Add("FieldBirchFar", farBirch, fieldBirches);
            Add("RoadsideBirchNear", closeBirch, roadsideBirches);
        }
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
        for (var z = 30f; z > RoadEndZ + 5f; z -= 46f)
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
        var x = RoadX(EdgeFigureZ) - 26f;
        EdgeFigure = new Node3D { Name = "ForestEdgeFigure", Position = new Vector3(x, Ground(x, EdgeFigureZ), EdgeFigureZ) };
        var dark = new StandardMaterial3D { AlbedoColor = new Color(.03f, .03f, .035f), Roughness = 1f };
        EdgeFigure.AddChild(new MeshInstance3D { Position = new Vector3(0, 1.6f, 0), Scale = new Vector3(.6f, 1f, .5f), Mesh = new CapsuleMesh { Radius = .28f, Height = 3.2f }, MaterialOverride = dark });
        EdgeFigure.AddChild(new MeshInstance3D { Position = new Vector3(0, 3.35f, 0), Mesh = new SphereMesh { Radius = .17f, Height = .36f }, MaterialOverride = dark });
        AddChild(EdgeFigure);
    }
}
