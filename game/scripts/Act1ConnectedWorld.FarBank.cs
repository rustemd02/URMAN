using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>
/// Заречье (relayout v3, 2026-10-01): the far-bank quarter. Households are generic
/// authored parcels in <see cref="AgentBAct1HeightField.FarBankPlotPath"/> (built by
/// AuthoredWorldDirector with their addresses); this part draws the quarter's streets,
/// the green with its well and the four public buildings named in the same plot.
/// </summary>
public partial class Act1ConnectedWorld
{
    internal readonly NpcWalkSurface NpcStreets = new();

    internal sealed record FarBankRoad(string Id, string Street, Vector2[] Points, float Width)
    {
        public double TerrainHalfWidth { get; init; } = Width * .5;
        public bool FootOnly => Id.StartsWith("walk-", StringComparison.Ordinal);
    }

    // Both banks publish the same road axes to the notebook, snow relief
    // and terrain. Keep the narrow paths visually lighter than cart tracks.
    private static void DrawVillageLane(Node3D owner, string prefix, FarBankRoad road)
    {
        using var curve = new Curve3D();
        foreach (var point in road.Points) curve.AddPoint(new Vector3(point.X, 0f, point.Y));
        var lane = AddVisualLandformSurface(owner, prefix + road.Id, road.Width, .025f, curve.GetBakedLength(),
            new(0f, .02f, 0f), road.FootOnly ? "cbd3d8" : road.Width >= 3.5f ? "afb9c0" : "bec8cf",
            "snow_trampled", 0f, true, curve);
        NpcWalkSurface.For(owner)?.Add(lane);
    }
    internal sealed record FarBankPublic(string Id, string Label, Vector3 Position, float Yaw, Vector2 Size);

    internal static (FarBankRoad[] Roads, FarBankPublic[] Buildings, Vector3 Green) FarBankPlot()
    {
        var district = VillagePlan.Current.Far;
        return (district.Roads, district.Buildings, district.Green);
    }

    private static void AddFarBankQuarter(Node3D farBank)
    {
        var (roads, buildings, green) = FarBankPlot();
        foreach (var road in roads) DrawVillageLane(farBank, "FarBankStreet_", road);
        // The green at the bridgehead: a trampled round with the well in it.
        using (var ring = new Curve3D())
        {
            for (var a = 0; a <= 360; a += 20)
                ring.AddPoint(green + new Vector3(Mathf.Cos(Mathf.DegToRad(a)) * 3.2f, 0, Mathf.Sin(Mathf.DegToRad(a)) * 3.2f));
            AddVisualLandformSurface(farBank, "FarBankGreenPath", 1.6f, .02f, ring.GetBakedLength(), new(0f, .02f, 0f),
                "c6cfd3", "snow_trampled", 0f, true, ring);
        }
        foreach (var building in buildings) AddFarBankPublicBuilding(farBank, building);
    }

    /// <summary>A small one-storey public building: plastered walls on a plinth, a pitched
    /// roof, a porch with its door toward the street and a painted name board. Solid
    /// collision covers the walls; the board is presentation only.</summary>
    private static void AddFarBankPublicBuilding(Node3D parent, FarBankPublic spec)
    {
        var (width, depth) = (spec.Size.X, spec.Size.Y);
        var ground = new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) }
            .Select(c => new Vector3(spec.Position.X, 0, spec.Position.Z)
                + new Basis(Vector3.Up, Mathf.DegToRad(spec.Yaw)) * new Vector3(c.Item1 * width * .5f, 0, c.Item2 * depth * .5f))
            .Select(p => AgentBAct1HeightField.CollisionGround(p.X, p.Z)).ToArray();
        var floor = ground.Max() + .3f;
        var building = new Node3D
        {
            Name = "FarBankPublic_" + spec.Id.Replace("far-", ""),
            Position = new Vector3(spec.Position.X, floor, spec.Position.Z),
            RotationDegrees = new Vector3(0, spec.Yaw, 0)
        };
        building.SetMeta("publicRole", spec.Label);
        building.SetMeta("plotOwner", AgentBAct1HeightField.FarBankPlotPath);
        parent.AddChild(building);
        if (spec.Id != "far-police")
        {
            AddFarBankWorkshop(building, spec, floor - ground.Min() + .25f);
            return;
        }

        // The police owner replaces this exact shell and disables its first shape.
        const string wall = "b9c3c9", trim = "e8ecee", roofColour = "4f5b61";
        const float height = 3.1f;
        var plinth = floor - ground.Min() + .25f;
        AddVisualBox(building, "Plinth", new(width + .3f, plinth, depth + .3f), new(0, -plinth * .5f, 0), "7d786f", "stone_foundation");
        AddVisualBox(building, "Walls", new(width, height, depth), new(0, height * .5f, 0), wall, "plaster");
        AddVisualPitchedRoof(building, "Roof", width, depth, height, Mathf.Min(width, depth) * .28f, .45f, roofColour);
        AddRoofSnowCap(building, "RoofSnow", width, depth, height, Mathf.Min(width, depth) * .28f, .45f);
        var front = depth * .5f;
        // Windows on the front, either side of the door; the door faces the street (+Z).
        foreach (var x in new[] { -width * .3f, width * .3f })
        {
            AddVisualBox(building, "WindowFrame" + x, new(1.3f, 1.3f, .08f), new(x, 1.7f, front + .04f), trim, "wood_painted_trim");
            AddVisualBox(building, "WindowGlass" + x, new(1.1f, 1.1f, .09f), new(x, 1.7f, front + .05f), "37424c", "frost_window");
        }
        AddVisualBox(building, "Door", new(1.1f, 2.1f, .08f), new(0, 1.05f, front + .05f), "5b4636", "wood");
        // Porch at floor level, then ordinary 17 cm steps down to the actual ground in front.
        var porchDepth = 1.5f;
        var porchHeight = floor - ground.Min() + .3f;
        AddVisualBox(building, "Porch", new(2.6f, porchHeight, porchDepth), new(0, -porchHeight * .5f, front + porchDepth * .5f), "8c877d", "stone_foundation");
        var foot = building.ToGlobal(new Vector3(0, 0, front + porchDepth + 1.2f));
        var drop = floor - (float)AgentBAct1HeightField.CollisionGround(foot.X, foot.Z);
        var steps = drop < .05f ? 0 : Mathf.CeilToInt(drop / .17f);
        // Where a visitor stands before climbing: just past the lowest tread.
        building.SetMeta("porchFoot", building.ToGlobal(new Vector3(0, 0, front + porchDepth + .34f * steps + .6f)));
        var stepShapes = new List<(Vector3 Size, Vector3 At)>();
        for (var i = 0; i < steps; i++)
        {
            var top = -drop + (i + 1) * drop / (steps + 1);
            var run = .34f * (steps - i);
            var size = new Vector3(2.2f, top + drop + .3f, run);
            var at = new Vector3(0, top - size.Y * .5f, front + porchDepth + run * .5f);
            AddVisualBox(building, $"PorchStep{i}", size, at, "8c877d", "stone_foundation");
            stepShapes.Add((size, at));
        }
        AddVisualBox(building, "Canopy", new(2.8f, .1f, 1.4f), new(0, 2.5f, front + .7f), "e6ebef", "snow_roof");
        // Reuse the inventory's ImageGen W05 painted-wood material on the board;
        // exact lettering stays separate (see the far_bank_signs.md passport).
        AddVisualBox(building, "NameBoard", new(Mathf.Min(width - .6f, 3.2f), .62f, .06f), new(0, 2.85f, front + .07f), trim, "wood_painted_trim");
        var label = new Label3D
        {
            Name = "NameBoardText", Text = spec.Label.ToUpperInvariant(), FontSize = 64, PixelSize = .0045f,
            Modulate = new Color(.16f, .17f, .2f), Position = new Vector3(0, 2.85f, front + .105f), DoubleSided = false,
            OutlineSize = 0, Width = 640, AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        building.AddChild(label);
        AddVisualBox(building, "PoliceStripe", new(width + .01f, .22f, depth + .01f), new(0, 2.25f, 0), "2f5d9a", "plaster");

        var body = new StaticBody3D { Name = "FarBankPublicBody", CollisionLayer = 1, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(width, height, depth) }, Position = new(0, height * .5f, 0) });
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(width + .3f, plinth, depth + .3f) }, Position = new(0, -plinth * .5f, 0) });
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(2.6f, porchHeight, porchDepth) }, Position = new(0, -porchHeight * .5f, front + porchDepth * .5f) });
        foreach (var (size, at) in stepShapes)
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = at });
        building.AddChild(body);
    }

    // The trade buildings are closed. The footprint still owns one solid contact.
    // Recesses, joinery and sheet roofs are batched in building space, while glass
    // stays in a +Z-local frame for the village's shared room / frost shader.
    private static void AddFarBankWorkshop(Node3D building, FarBankPublic spec, float foundation)
    {
        var bakery = spec.Id == "far-bakery";
        var dairy = spec.Id == "far-dairy";
        var forestry = spec.Id == "far-forestry";
        var width = spec.Size.X;
        var depth = spec.Size.Y;
        var front = depth * .5f;
        var height = dairy ? 3.84f : bakery ? 3.22f : 3.12f;
        var body = new StaticBody3D { Name = "FarBankPublicBody", CollisionLayer = 1, CollisionMask = 0 };
        building.AddChild(body);
        var batches = new List<(string Name, SurfaceTool Tool, Material Finish)>();
        SurfaceTool Batch(string name, Material finish)
        {
            var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            batches.Add((name, tool, finish));
            return tool;
        }
        var wall = Batch("Walls", forestry ? PainterlyMaterialLibrary.ForColor("8f7456", "wood_facade")
            : CivicSurfaceLibrary.PublicFacade(spec.Id, dairy ? "ccd3c9" : "d9ba8d"));
        var stone = Batch("Plinth", PainterlyMaterialLibrary.ForColor("8a8275", "stone_foundation"));
        var trim = Batch("Joinery", PainterlyMaterialLibrary.ForColor(bakery ? "f1e0bb" : "e2dfcb", "wood_painted_trim"));
        var paint = Batch("PaintedFrames", PainterlyMaterialLibrary.ForColor(
            forestry ? "416054" : dairy ? "547779" : "854c38", "wood_painted_trim"));
        var wood = Batch("SawnTimber", RuralPropMaterials.Surface("wood", "d3b88c"));
        var steel = Batch("Ironwork", RuralPropMaterials.Surface("steel", "666b67"));
        var sheet = Batch("WorkshopRoof", PainterlyMaterialLibrary.ForColor(
            forestry ? "4d6358" : dairy ? "657678" : "8b5748", "roof_metal"));
        var snow = VillageSeason.Winter ? Batch("WorkshopRoofSnow", PainterlyMaterialLibrary.ForColor("e8edf0", "snow_roof")) : null;
        var glass = new List<Transform3D>();

        FarBankContact(body, new(0, height * .5f, 0), new(width, height, depth));
        var footing = new Vector3(width + .18f, foundation, depth + .18f);
        var footCentre = new Vector3(0, -foundation * .5f, 0);
        FarBankMember(stone, footCentre, footing, edge: .012f);
        FarBankContact(body, footCentre, footing);

        void Elevation(float angle, float span, float offset, float[] windows, float opening, bool street = false)
        {
            var frame = new Basis(Vector3.Up, angle);
            Vector3 P(float x, float y, float outwards) => frame * new Vector3(x, y, offset + outwards);
            void Part(SurfaceTool group, float x, float y, float z, float w, float h, float d, float bevel = 0)
                => FarBankMember(group, P(x, y, z), new(w, h, d), frame, bevel);
            void Fill(float left, float right, float low, float high)
            {
                if (right - left < .005f || high - low < .005f) return;
                var x = (left + right) * .5f;
                Part(wall, x, (low + high) * .5f, -.115f, right - left, high - low, .23f);
                if (!forestry) return;
                // The office has horizontal weatherboards on a framed wall. Keep
                // courses continuous across the piers, cut back around every jamb.
                const float pitch = .16f;
                for (var y = Mathf.Floor(low / pitch) * pitch; y < high; y += pitch)
                {
                    var bottom = Mathf.Max(y, low);
                    var top = Mathf.Min(y + pitch, high);
                    if (top - bottom > .003f)
                        Part(wall, x, (bottom + top) * .5f, .013f, right - left, top - bottom, .03f, .005f);
                }
            }

            var bays = windows.Select(x => (X: x, W: opening, Door: false)).ToList();
            if (street) bays.Add((0f, 1.24f, true));
            var cursor = -span * .5f;
            foreach (var (x, w, door) in bays.OrderBy(bay => bay.X))
            {
                var left = x - w * .5f;
                var right = x + w * .5f;
                var lower = door ? 0f : dairy ? .92f : .96f;
                var upper = door ? 2.26f : dairy ? 2.84f : 2.39f;
                var mid = (lower + upper) * .5f;
                var h = upper - lower;
                Fill(cursor, left, 0, height);
                Fill(left, right, 0, lower);
                Fill(left, right, upper, height);
                cursor = right;
                foreach (var jamb in new[] { left, right })
                {
                    Part(trim, jamb, mid, .033f, .105f, h, .09f, .005f);
                    Part(paint, jamb == left ? left + .04f : right - .04f, mid, -.068f, .08f, h, .136f);
                }
                Part(trim, x, upper + .05f, .037f, w + .23f, .10f, .114f, .006f);
                if (door)
                {
                    // Deep panels, raised rails, kick plate and pull on the closed leaf.
                    Part(paint, 0, mid, -.086f, w, h, .096f);
                    foreach (var stile in new[] { -.46f, .46f })
                        Part(wood, stile, mid, -.018f, .09f, h, .043f, .004f);
                    foreach (var y in new[] { .18f, .91f, 2.17f })
                        Part(wood, 0, y, -.018f, .84f, .105f, .043f, .004f);
                    Part(steel, 0, .068f, -.023f, 1.06f, .125f, .036f);
                    foreach (var y in new[] { .94f, 1.20f })
                        Part(steel, .46f, y, .056f, .036f, .036f, .11f);
                    Part(steel, .46f, 1.07f, .111f, .032f, .30f, .032f, .006f);
                    continue;
                }

                glass.Add(new Transform3D(frame * Basis.FromScale(new(w, h, 1f)), P(x, mid, -.122f)));
                Part(trim, x, lower, .001f, w + .24f, .081f, .345f, .007f);
                Part(paint, x, upper - .034f, -.065f, w, .068f, .14f);
                Part(paint, x, upper - h * .31f, -.074f, w, .055f, .107f, .004f);
                var lights = dairy || w > 1.6f ? 3 : 2;
                for (var j = 1; j < lights; j++)
                    Part(trim, left + w * j / lights, mid, -.078f, .048f, h, .095f, .004f);
            }
            Fill(cursor, span * .5f, 0, height);
            Part(trim, 0, height - .078f, .026f, span + .04f, .155f, .105f, .006f);
            if (dairy && !street) Part(paint, 0, .26f, .012f, span, .52f, .032f);
            foreach (var side in new[] { -1f, 1f })
            {
                Part(paint, side * (span * .5f - .079f), (height - .16f) * .5f, .036f,
                    .18f, height - .16f, .09f, .005f);
                if (dairy && street) Part(paint, side * (span + 1.35f) * .25f, .26f, .012f,
                    (span - 1.35f) * .5f, .52f, .032f);
            }
        }

        // The working bay at the dairy is wider than the offices at the bakery.
        // On the forest office street face the blank eastern bay takes the stock rack.
        float[] streetWindows = dairy ? [-5.62f, -2.72f, 2.72f, 5.62f]
            : bakery ? [-2.7f, 2.7f] : [-5.15f, -2.73f, 2.73f];
        Elevation(0, width, front, streetWindows, dairy ? 2.08f : bakery ? 1.77f : 1.32f, true);
        Elevation(Mathf.Pi, width, front, bakery ? [-2.4f, 1.7f] : [-4.84f, -1.68f, 1.68f, 4.84f],
            dairy ? 2.12f : 1.26f);
        foreach (var side in new[] { -1f, 1f })
            Elevation(side * Mathf.Pi * .5f, depth - .46f, width * .5f,
                bakery ? [-1.52f, 1.52f] : [-3f, 0, 3f], dairy ? 1.88f : 1.28f);
        var panes = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new QuadMesh { Size = Vector2.One }, InstanceCount = glass.Count
        };
        for (var i = 0; i < glass.Count; i++) panes.SetInstanceTransform(i, glass[i]);
        building.AddChild(new MultiMeshInstance3D
        {
            Name = "WindowGlass", Multimesh = panes, MaterialOverride = VillageWindowMaterials.For(spec.Id),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        AddFarBankWorkshopRoof(building, spec, height, sheet, snow, trim, paint, steel);
        AddFarBankWorkshopPorch(building, spec, body, stone, paint, trim, sheet, snow);
        AddFarBankWorkBay(building, spec, body, wood, paint, steel, sheet, snow);
        foreach (var (name, tool, finish) in batches)
        {
            using (tool)
            {
                tool.Index();
                var part = RuralPropGeometry.Part(building, name, tool.Commit(), Vector3.Zero, finish);
                if (tool == snow) part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                if (tool == wood && !forestry || tool == steel && !dairy && !bakery)
                {
                    part.VisibilityRangeEnd = 54f;
                    part.VisibilityRangeEndMargin = 5f;
                }
            }
        }
    }

    private static void FarBankMember(SurfaceTool target, Vector3 centre, Vector3 size,
        Basis? axes = null, float edge = 0f)
    {
        var placement = new Transform3D((axes ?? Basis.Identity) * Basis.FromScale(size), centre);
        if (edge > 0) TimberHomeStyle.AppendChamferedBox(target, placement, edge);
        else TimberHomeStyle.AppendMetricBox(target, placement);
    }

    private static void FarBankContact(StaticBody3D body, Vector3 centre, Vector3 size)
        => body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = centre });

    private static void AddFarBankWorkshopRoof(Node3D building, FarBankPublic spec, float height,
        SurfaceTool sheet, SurfaceTool? snow, SurfaceTool trim, SurfaceTool paint, SurfaceTool steel)
    {
        var dairy = spec.Id == "far-dairy";
        var bakery = spec.Id == "far-bakery";
        // Turn the ridge along the long plant hall. In the other two buildings
        // the ventilated gable faces the street and the eaves drain to the sides.
        var frame = dairy ? new Basis(Vector3.Up, Mathf.Pi * .5f) : Basis.Identity;
        var half = (dairy ? spec.Size.Y : spec.Size.X) * .5f;
        var run = half + .49f;
        var depth = dairy ? spec.Size.X : spec.Size.Y;
        var length = depth + 1.04f;
        var rise = dairy ? 1.64f : bakery ? 2.12f : 2.54f;
        var ridge = height + rise;
        var slope = rise / half;
        var pitch = Mathf.Atan(slope);
        var rafter = run / Mathf.Cos(pitch);
        var gable = new PrismMesh { Size = new(half * 2f, rise, .21f), LeftToRight = .5f };
        var infill = PainterlyMaterialLibrary.ForColor(dairy ? "b3c2bb" : bakery ? "bb956b" : "84694e",
            dairy ? "plaster" : "wood_facade");
        foreach (var side in new[] { -1f, 1f })
        {
            var end = new Vector3(0, height + rise * .5f, side * (depth * .5f - .105f));
            var face = RuralPropGeometry.Part(building, "Gable" + side, gable, frame * end, infill);
            face.Basis = frame;
            var vent = new Vector3(0, height + .49f * rise, side * depth * .5f);
            FarBankMember(paint, frame * (vent + new Vector3(0, 0, side * .025f)), new(1.09f, .68f, .07f), frame);
            for (var i = -2; i <= 2; i++)
                FarBankMember(trim, frame * (vent + new Vector3(0, i * .112f, side * .088f)),
                    new(.96f, .057f, .105f), frame * new Basis(Vector3.Right, side * .38f), .003f);

            var plane = frame * new Basis(Vector3.Back, -side * pitch);
            var centre = frame * new Vector3(side * run * .5f, ridge - run * .5f * slope, 0);
            var normal = plane.Y;
            FarBankMember(sheet, centre + normal * .067f, new(rafter + .025f, .14f, length), plane);
            FarBankMember(trim, frame * new Vector3(side * (run - .046f), ridge - (run - .046f) * slope, 0),
                new(.092f, .198f, length), frame, .006f);
            foreach (var edge in new[] { -1f, 1f })
                FarBankMember(trim, centre + frame.Z * (edge * (length * .5f - .037f)),
                    new(rafter + .042f, .19f, .086f), plane, .005f);
            if (snow is not null)
                FarBankMember(snow, centre + normal * .187f, new(rafter, .10f, length - .036f), plane, .013f);
            else
                for (var at = -.5f * length + .38f; at < .5f * length - .16f; at += .64f)
                    FarBankMember(sheet, centre + normal * .151f + frame.Z * at, new(rafter, .04f, .027f), plane);
        }
        FarBankMember(sheet, new(0, ridge + .124f, 0), new(.26f, .11f, length + .03f), frame, .028f);
        if (snow is not null)
            FarBankMember(snow, new(0, ridge + .225f, 0), new(.29f, .099f, length - .03f), frame, .029f);

        if (!bakery) return;
        // The oven stack rises from below the roof plane. Apron flashing follows
        // that plane even on the downhill side of the stack.
        var stack = new Vector3(1.64f, height, -1.12f);
        var top = ridge + .88f;
        var brick = PainterlyMaterialLibrary.ForColor("935e49", "stone");
        RuralPropGeometry.Block(building, "BakeryChimney", new(.69f, top - height, .82f),
            stack with { Y = (height + top) * .5f }, brick, .012f);
        FarBankMember(steel, stack with { Y = ridge - stack.X * slope + .166f },
            new(1.15f, .065f, 1.17f), new Basis(Vector3.Back, -pitch));
        FarBankMember(trim, stack with { Y = top - .095f }, new(.79f, .102f, .93f), edge: .012f);
        FarBankMember(steel, stack with { Y = top + .01f }, new(.55f, .04f, .69f));
        foreach (var dx in new[] { -.27f, .27f })
        foreach (var dz in new[] { -.325f, .325f })
            FarBankMember(steel, new(stack.X + dx, top + .145f, stack.Z + dz), new(.034f, .3f, .034f));
        FarBankMember(sheet, stack with { Y = top + .318f }, new(.87f, .066f, 1f), edge: .012f);
        if (snow is not null)
            FarBankMember(snow, stack with { Y = top + .381f }, new(.85f, .07f, .97f), edge: .014f);
    }

    private static void AddFarBankWorkshopPorch(Node3D building, FarBankPublic spec, StaticBody3D body,
        SurfaceTool stone, SurfaceTool paint, SurfaceTool trim, SurfaceTool sheet, SurfaceTool? snow)
    {
        var front = spec.Size.Y * .5f;
        const float landing = 1.38f, tread = .36f;
        float GroundDrop(float z)
        {
            var p = building.ToGlobal(new Vector3(0, 0, z));
            return p.Y - AgentBAct1HeightField.CollisionGround(p.X, p.Z);
        }
        // Sample the nose of the lowest step, not the street several metres
        // away. Each riser shares exactly one top surface with its contact.
        var start = front + landing;
        var count = 0;
        var drop = GroundDrop(start);
        while (drop > (count + 1) * .165f && count < 9)
        {
            count++;
            drop = GroundDrop(start + count * tread);
        }
        var baseY = -Mathf.Max(.22f, drop + .22f);
        void Slab(float z, float w, float d, float top)
        {
            var at = new Vector3(0, (baseY + top) * .5f, z);
            var size = new Vector3(w, top - baseY, d);
            FarBankMember(stone, at, size, edge: .006f);
            FarBankContact(body, at, size);
        }
        Slab(front + (landing + .09f) * .5f, 2.56f, landing - .09f, 0);
        for (var step = 0; step < count; step++)
            Slab(start + (step + .5f) * tread, 2.04f, tread, -(step + 1) * drop / (count + 1));
        var approach = building.ToGlobal(new Vector3(0, 0, start + count * tread + .6f));
        approach.Y = AgentBAct1HeightField.CollisionGround(approach.X, approach.Z);
        building.SetMeta("porchFoot", approach);

        // Door head, ledger, outer posts, braces and a folded drip edge.
        foreach (var x in new[] { -1.09f, 1.09f })
        {
            var post = new Vector3(x, 1.165f, front + 1.2f);
            FarBankMember(paint, post, new(.131f, 2.33f, .131f), edge: .006f);
            FarBankContact(body, post, new(.131f, 2.33f, .131f));
            FarBankMember(trim, new(x, .12f, post.Z), new(.175f, .24f, .175f), edge: .008f);
            FarBankMember(paint, new(x, 2.22f, front + .95f),
                new(.093f, .748f, .093f), new Basis(Vector3.Right, -.75f), .005f);
        }
        FarBankMember(paint, new(0, 2.341f, front + 1.2f), new(2.68f, .125f, .14f), edge: .005f);
        FarBankMember(paint, new(0, 2.541f, front + .07f), new(2.68f, .122f, .14f));
        FarBankLeanRoof(sheet, snow, 0, front, 2.65f, 2.93f, 1.61f);

        // Keep the original label and board node as first-level children.
        // Set the name on the fascia, where the covering cannot hide it.
        var boardAt = new Vector3(0, 2.273f, front + 1.624f);
        FarBankMember(paint, boardAt + new Vector3(0, 0, -.057f), new(2.94f, .39f, .08f), edge: .007f);
        var pigment = spec.Id == "far-dairy" ? "eef0ec" : spec.Id == "far-bakery" ? "efe6d4" : "d9c9ad";
        AddVisualBox(building, "NameBoard", new(2.85f, .331f, .055f), boardAt, pigment, "wood_painted_trim");
        building.AddChild(new Label3D
        {
            Name = "NameBoardText", Text = spec.Label.ToUpperInvariant(), FontSize = 64, PixelSize = .0038f,
            Position = boardAt + new Vector3(0, 0, .034f), Modulate = new Color("293431"),
            DoubleSided = false, OutlineSize = 0, Width = 700, AutowrapMode = TextServer.AutowrapMode.WordSmart
        });
    }

    private static void FarBankLeanRoof(SurfaceTool sheet, SurfaceTool? snow, float x, float front,
        float high, float width, float run)
    {
        const float pitch = .17f;
        var frame = new Basis(Vector3.Right, pitch);
        var at = new Vector3(x, high - run * Mathf.Tan(pitch) * .5f, front + run * .5f - .018f);
        var length = run / Mathf.Cos(pitch);
        FarBankMember(sheet, at, new(width, .093f, length), frame, .006f);
        if (snow is not null)
            FarBankMember(snow, at + frame.Y * .081f, new(width - .026f, .074f, length - .024f), frame, .009f);
        else
            for (var i = 1; i < 6; i++)
                FarBankMember(sheet, at + frame.Y * .052f + Vector3.Right * (width * (i / 6f - .5f)),
                    new(.026f, .022f, length), frame);
    }

    private static void AddFarBankWorkBay(Node3D building, FarBankPublic spec, StaticBody3D body,
        SurfaceTool wood, SurfaceTool paint, SurfaceTool steel, SurfaceTool sheet, SurfaceTool? snow)
    {
        var front = spec.Size.Y * .5f;
        var forestry = spec.Id == "far-forestry";
        var dairy = spec.Id == "far-dairy";
        var x = forestry ? 5.18f : dairy ? 5.62f : 2.7f;
        var w = forestry ? 2.54f : dairy ? 2.32f : 1.89f;
        var high = forestry ? 2.37f : dairy ? 3.19f : 2.675f;
        float Foot(float u, float v)
        {
            var p = building.ToGlobal(new Vector3(u, 0, v));
            return AgentBAct1HeightField.CollisionGround(p.X, p.Z) - p.Y - .08f;
        }
        var shelf = forestry ? .09f : dairy ? .745f : .844f;
        var frame = dairy ? steel : paint;
        FarBankLeanRoof(sheet, snow, x, front, high, w + .26f, 1.05f);
        foreach (var side in new[] { -1f, 1f })
        {
            var postX = x + side * (w * .5f - .082f);
            var y = high - .187f;
            var ground = Foot(postX, front + .803f);
            var at = new Vector3(postX, (ground + y) * .5f, front + .803f);
            var post = new Vector3(.081f, y - ground, .081f);
            FarBankMember(frame, at, post, edge: .004f);
            FarBankContact(body, at, post);
            FarBankMember(frame, new(postX, high - .338f, front + .60f), new(.065f, .62f, .065f),
                new Basis(Vector3.Right, -.75f), .003f);
            var rear = Mathf.Min(Foot(postX, front + .17f), shelf - .1f);
            FarBankMember(frame, new(postX, (rear + shelf) * .5f, front + .17f),
                new(.08f, shelf - rear, .08f));
            FarBankMember(frame, new(postX, shelf - .118f, front + .49f), new(.084f, .106f, .736f));
        }
        FarBankMember(frame, new(x, high - .24f, front + .801f), new(w, .11f, .08f));
        FarBankMember(dairy ? steel : wood, new(x, shelf - .035f, front + .494f), new(w, .07f, .794f), edge: .005f);
        FarBankContact(body, new(x, shelf - .035f, front + .494f), new(w, .07f, .794f));

        if (forestry)
        {
            // Stickers between sawn boards let the stock dry. Alternate shorter
            // and longer stacks on the same pair of bearers under the shed.
            for (var layer = 0; layer < 9; layer++)
            {
                var y = shelf + layer * .126f;
                foreach (var gap in new[] { -.72f, .72f })
                    FarBankMember(paint, new(x + gap, y + .021f, front + .454f), new(.052f, .042f, .586f));
                for (var row = 0; row < 3; row++)
                {
                    var cut = ((layer * 5 + row * 3) % 7) * .053f;
                    FarBankMember(wood, new(x + cut * .34f, y + .084f, front + .248f + row * .193f),
                        new(2.135f - cut, .084f, .178f), edge: .004f);
                }
            }
            FarBankContact(body, new(x, shelf + .567f, front + .444f), new(2.135f, 1.134f, .58f));
            return;
        }

        if (dairy)
        {
            // Rolled foot, taper, short neck and sealed cap. One shared lathe
            // and one draw for all cans. Hand loops and clamps use the iron batch.
            var can = RuralPropGeometry.Lathe("far-bank-milk-churn",
                [new(.169f, 0), new(.182f, .008f), new(.182f, .034f), new(.167f, .04f),
                 new(.167f, .394f), new(.173f, .4f), new(.173f, .423f), new(.163f, .433f),
                 new(.107f, .51f), new(.107f, .567f), new(.122f, .573f), new(.122f, .6f),
                 new(.109f, .606f), new(.001f, .606f)], 20);
            var cans = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = can, InstanceCount = 3 };
            for (var i = 0; i < cans.InstanceCount; i++)
            {
                var at = new Vector3(x + (i - 1) * .572f, shelf, front + (i == 1 ? .391f : .568f));
                cans.SetInstanceTransform(i, new Transform3D(Basis.Identity, at));
                FarBankMember(steel, at + new Vector3(0, .619f, 0), new(.29f, .026f, .035f), edge: .004f);
                foreach (var side in new[] { -1f, 1f })
                {
                    foreach (var level in new[] { .331f, .42f })
                        FarBankMember(steel, at + new Vector3(side * .193f, level, 0), new(.07f, .018f, .024f));
                    FarBankMember(steel, at + new Vector3(side * .224f, .375f, 0), new(.018f, .096f, .024f));
                }
                FarBankContact(body, at + Vector3.Up * .30f, new(.36f, .6f, .36f));
            }
            building.AddChild(new MultiMeshInstance3D
            {
                Name = "DairyCanRack", Multimesh = cans, MaterialOverride = RuralPropMaterials.Surface("zinc", "d3dadd"),
                VisibilityRangeEnd = 54f, VisibilityRangeEndMargin = 5f
            });
            return;
        }

        // Two stacks of slatted bread trays. Recessed grips in the end boards
        // leave actual gaps between the carry rail and the bottom.
        for (var stack = 0; stack < 2; stack++)
        {
            var centre = x + (stack == 0 ? -.38f : .38f);
            var count = stack == 0 ? 3 : 1;
            for (var row = 0; row < count; row++)
            {
                var at = new Vector3(centre, shelf + .175f * row, front + .49f);
                FarBankMember(wood, at + Vector3.Up * .014f, new(.654f, .028f, .508f));
                foreach (var sign in new[] { -1f, 1f })
                {
                    FarBankMember(wood, at + new Vector3(sign * .31f, .101f, 0), new(.034f, .147f, .508f));
                    var face = at + new Vector3(0, 0, sign * .235f);
                    FarBankMember(wood, face + Vector3.Up * .055f, new(.586f, .054f, .038f));
                    FarBankMember(wood, face + Vector3.Up * .154f, new(.586f, .042f, .038f), edge: .004f);
                }
            }
            FarBankContact(body, new(centre, shelf + .0875f * count, front + .49f), new(.654f, .175f * count, .508f));
        }
    }
}
