using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Adapted from the partner branch's FarBank workshop rebuild (3c89c147).
    // Only the trade buildings use this shell. Police retains a walkable interior.
    private static void WorkshopMember(SurfaceTool target, Vector3 centre, Vector3 size,
        Basis? axes = null, float edge = 0f)
    {
        var placement = new Transform3D((axes ?? Basis.Identity) * Basis.FromScale(size), centre);
        if (edge > 0) TimberHomeStyle.AppendChamferedBox(target, placement, edge);
        else TimberHomeStyle.AppendMetricBox(target, placement);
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
        var wall = Batch("Walls", forestry ? PainterlyMaterialLibrary.ForColor("77543e", "wood_facade")
            : bakery ? PoliceExteriorBrickMaterial() : CivicSurfaceLibrary.PublicFacade(spec.Id, "c4d6d3"));
        var stone = Batch("Plinth", PainterlyMaterialLibrary.ForColor("8a8275", "stone_foundation"));
        var trim = Batch("Joinery", PainterlyMaterialLibrary.ForColor(bakery ? "f1e0bb" : "e2dfcb", "wood_painted_trim"));
        var paint = Batch("PaintedFrames", PainterlyMaterialLibrary.ForColor(
            forestry ? "285448" : dairy ? "326489" : "703629", "wood_painted_trim"));
        var wood = Batch("SawnTimber", RuralPropMaterials.Surface("wood", "d3b88c"));
        var steel = Batch("Ironwork", RuralPropMaterials.Surface("steel", "666b67"));
        var sheet = Batch("WorkshopRoof", PainterlyMaterialLibrary.ForColor(
            forestry ? "4d6358" : dairy ? "657678" : "8b5748", "roof_metal"));
        var snow = VillageSeason.Winter ? Batch("WorkshopRoofSnow", PainterlyMaterialLibrary.ForColor("e8edf0", "snow_roof")) : null;
        var glass = new List<Transform3D>();

        FarBankContact(body, new(0, height * .5f, 0), new(width, height, depth));
        var footing = new Vector3(width + .18f, foundation, depth + .18f);
        var footCentre = new Vector3(0, -foundation * .5f, 0);
        WorkshopMember(stone, footCentre, footing, edge: .012f);
        FarBankContact(body, footCentre, footing);

        void Elevation(float angle, float span, float offset, float[] windows, float opening, bool street = false)
        {
            var frame = new Basis(Vector3.Up, angle);
            Vector3 P(float x, float y, float outwards) => frame * new Vector3(x, y, offset + outwards);
            void Part(SurfaceTool group, float x, float y, float z, float w, float h, float d, float bevel = 0)
                => WorkshopMember(group, P(x, y, z), new(w, h, d), frame, bevel);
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
                bakery ? [-1.52f, 1.52f] : dairy && side > 0 ? [-3.45f, 3.45f] : [-3f, 0, 3f],
                dairy ? 1.88f : 1.28f);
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
        if (dairy) AddMilkStorage(building, body, stone, steel, paint, width * .5f);
        if (forestry) AddForestVeranda(building, body, wood, paint, sheet, snow, width * .5f);
        if (bakery) AddBreadShop(building, paint, trim, steel, front);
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
        var infill = PainterlyMaterialLibrary.ForColor(dairy ? "95b6bc" : bakery ? "793d30" : "735038",
            dairy ? "plaster" : "wood_facade");
        foreach (var side in new[] { -1f, 1f })
        {
            var end = new Vector3(0, height + rise * .5f, side * (depth * .5f - .105f));
            var face = RuralPropGeometry.Part(building, "Gable" + side, gable, frame * end, infill);
            face.Basis = frame;
            // The sawn gable boards are battened vertically against rain.
            // Keep the cheeks of the louvre clear, including the rear elevation.
            if (!dairy)
            {
                var pitchX = bakery ? .345f : .284f;
                for (var x = pitchX; x < half - .12f; x += pitchX)
                foreach (var hand in new[] { -1f, 1f })
                {
                    if (x < .58f) continue;
                    var h = rise - slope * x;
                    WorkshopMember(paint, new(x * hand, height + h * .5f, side * (depth * .5f + .015f)),
                        new(.046f, h, .04f), edge: .003f);
                }
                WorkshopMember(trim, new(0, height, side * (depth * .5f + .074f)),
                    new(half * 2f, .081f, .11f), edge: .006f);
            }
            var vent = new Vector3(0, height + .49f * rise, side * depth * .5f);
            WorkshopMember(paint, frame * (vent + new Vector3(0, 0, side * .025f)), new(1.09f, .68f, .07f), frame);
            for (var i = -2; i <= 2; i++)
                WorkshopMember(trim, frame * (vent + new Vector3(0, i * .112f, side * .088f)),
                    new(.96f, .057f, .105f), frame * new Basis(Vector3.Right, side * .38f), .003f);

            var plane = frame * new Basis(Vector3.Back, -side * pitch);
            var centre = frame * new Vector3(side * run * .5f, ridge - run * .5f * slope, 0);
            var normal = plane.Y;
            WorkshopMember(sheet, centre + normal * .067f, new(rafter + .025f, .14f, length), plane);
            WorkshopMember(trim, frame * new Vector3(side * (run - .046f), ridge - (run - .046f) * slope, 0),
                new(.092f, .198f, length), frame, .006f);
            foreach (var edge in new[] { -1f, 1f })
                WorkshopMember(trim, centre + frame.Z * (edge * (length * .5f - .037f)),
                    new(rafter + .042f, .19f, .086f), plane, .005f);
            if (snow is not null)
                WorkshopMember(snow, centre + normal * .187f, new(rafter, .10f, length - .036f), plane, .013f);
            else
                for (var at = -.5f * length + .38f; at < .5f * length - .16f; at += .64f)
                    WorkshopMember(sheet, centre + normal * .151f + frame.Z * at, new(rafter, .04f, .027f), plane);
        }
        WorkshopMember(sheet, new(0, ridge + .124f, 0), new(.26f, .11f, length + .03f), frame, .028f);
        if (snow is not null)
            WorkshopMember(snow, new(0, ridge + .225f, 0), new(.29f, .099f, length - .03f), frame, .029f);

        if (!bakery) return;
        // The oven stack rises from below the roof plane. Apron flashing follows
        // that plane even on the downhill side of the stack.
        var stack = new Vector3(1.64f, height, -1.12f);
        var top = ridge + .88f;
        var brick = PoliceExteriorBrickMaterial();
        RuralPropGeometry.Block(building, "BakeryChimney", new(.69f, top - height, .82f),
            stack with { Y = (height + top) * .5f }, brick, .012f);
        WorkshopMember(steel, stack with { Y = ridge - stack.X * slope + .166f },
            new(1.15f, .065f, 1.17f), new Basis(Vector3.Back, -pitch));
        WorkshopMember(trim, stack with { Y = top - .095f }, new(.79f, .102f, .93f), edge: .012f);
        WorkshopMember(steel, stack with { Y = top + .01f }, new(.55f, .04f, .69f));
        foreach (var dx in new[] { -.27f, .27f })
        foreach (var dz in new[] { -.325f, .325f })
            WorkshopMember(steel, new(stack.X + dx, top + .145f, stack.Z + dz), new(.034f, .3f, .034f));
        WorkshopMember(sheet, stack with { Y = top + .318f }, new(.87f, .066f, 1f), edge: .012f);
        if (snow is not null)
            WorkshopMember(snow, stack with { Y = top + .381f }, new(.85f, .07f, .97f), edge: .014f);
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
            WorkshopMember(stone, at, size, edge: .006f);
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
            WorkshopMember(paint, post, new(.131f, 2.33f, .131f), edge: .006f);
            FarBankContact(body, post, new(.131f, 2.33f, .131f));
            WorkshopMember(trim, new(x, .12f, post.Z), new(.175f, .24f, .175f), edge: .008f);
            WorkshopMember(paint, new(x, 2.22f, front + .95f),
                new(.093f, .748f, .093f), new Basis(Vector3.Right, -.75f), .005f);
        }
        WorkshopMember(paint, new(0, 2.341f, front + 1.2f), new(2.68f, .125f, .14f), edge: .005f);
        WorkshopMember(paint, new(0, 2.541f, front + .07f), new(2.68f, .122f, .14f));
        FarBankLeanRoof(sheet, snow, 0, front, 2.65f, 2.93f, 1.61f);

        // Keep the original label and board node as first-level children.
        // Set the name on the fascia, where the covering cannot hide it.
        var boardAt = new Vector3(0, 2.273f, front + 1.624f);
        WorkshopMember(paint, boardAt + new Vector3(0, 0, -.057f), new(2.94f, .39f, .08f), edge: .007f);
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
        WorkshopMember(sheet, at, new(width, .093f, length), frame, .006f);
        if (snow is not null)
            WorkshopMember(snow, at + frame.Y * .081f, new(width - .026f, .074f, length - .024f), frame, .009f);
        else
            for (var i = 1; i < 6; i++)
                WorkshopMember(sheet, at + frame.Y * .052f + Vector3.Right * (width * (i / 6f - .5f)),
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
            WorkshopMember(frame, at, post, edge: .004f);
            FarBankContact(body, at, post);
            WorkshopMember(frame, new(postX, high - .338f, front + .60f), new(.065f, .62f, .065f),
                new Basis(Vector3.Right, -.75f), .003f);
            var rear = Mathf.Min(Foot(postX, front + .17f), shelf - .1f);
            var rearAt = new Vector3(postX, (rear + shelf) * .5f, front + .17f);
            var rearPost = new Vector3(.08f, shelf - rear, .08f);
            WorkshopMember(frame, rearAt, rearPost);
            FarBankContact(body, rearAt, rearPost);
            WorkshopMember(frame, new(postX, shelf - .118f, front + .49f), new(.084f, .106f, .736f));
        }
        WorkshopMember(frame, new(x, high - .24f, front + .801f), new(w, .11f, .08f));
        WorkshopMember(dairy ? steel : wood, new(x, shelf - .035f, front + .494f), new(w, .07f, .794f), edge: .005f);
        FarBankContact(body, new(x, shelf - .035f, front + .494f), new(w, .07f, .794f));

        if (forestry)
        {
            // Stickers between sawn boards let the stock dry. Alternate shorter
            // and longer stacks on the same pair of bearers under the shed.
            for (var layer = 0; layer < 9; layer++)
            {
                var y = shelf + layer * .126f;
                foreach (var gap in new[] { -.72f, .72f })
                    WorkshopMember(paint, new(x + gap, y + .021f, front + .454f), new(.052f, .042f, .586f));
                for (var row = 0; row < 3; row++)
                {
                    var cut = ((layer * 5 + row * 3) % 7) * .053f;
                    WorkshopMember(wood, new(x + cut * .34f, y + .084f, front + .248f + row * .193f),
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
                WorkshopMember(steel, at + new Vector3(0, .619f, 0), new(.29f, .026f, .035f), edge: .004f);
                foreach (var side in new[] { -1f, 1f })
                {
                    foreach (var level in new[] { .331f, .42f })
                        WorkshopMember(steel, at + new Vector3(side * .193f, level, 0), new(.07f, .018f, .024f));
                    WorkshopMember(steel, at + new Vector3(side * .224f, .375f, 0), new(.018f, .096f, .024f));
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
                WorkshopMember(wood, at + Vector3.Up * .014f, new(.654f, .028f, .508f));
                foreach (var sign in new[] { -1f, 1f })
                {
                    WorkshopMember(wood, at + new Vector3(sign * .31f, .101f, 0), new(.034f, .147f, .508f));
                    var face = at + new Vector3(0, 0, sign * .235f);
                    WorkshopMember(wood, face + Vector3.Up * .055f, new(.586f, .054f, .038f));
                    WorkshopMember(wood, face + Vector3.Up * .154f, new(.586f, .042f, .038f), edge: .004f);
                }
            }
            FarBankContact(body, new(centre, shelf + .0875f * count, front + .49f), new(.654f, .175f * count, .508f));
        }
    }
    // Twin insulated vessels at the windowless middle of the east gable.
    // Clear the roof overhang and keep the foundation outside the delivery lane.
    private static void AddMilkStorage(Node3D owner, StaticBody3D body, SurfaceTool stone,
        SurfaceTool steel, SurfaceTool paint, float side)
    {
        var x = side + 1.43f;
        var bottom = -.3f;
        foreach (var u in new[] { side + .09f, side + 2.51f })
        foreach (var z in new[] { -2.22f, 2.22f })
        {
            var p = owner.ToGlobal(new(u, 0, z));
            bottom = Mathf.Min(bottom, AgentBAct1HeightField.CollisionGround(p.X, p.Z) - p.Y - .12f);
        }
        var slab = new Vector3(2.42f, .14f - bottom, 4.44f);
        var at = new Vector3(side + 1.3f, (.14f + bottom) * .5f, 0);
        WorkshopMember(stone, at, slab, edge: .012f);
        FarBankContact(body, at, slab);

        var tank = RuralPropGeometry.Lathe("far-bank-milk-store",
            [new(.75f, 0), new(.87f, .025f), new(.87f, .14f), new(.82f, .17f),
             new(.82f, 1.55f), new(.842f, 1.56f), new(.842f, 1.61f), new(.82f, 1.62f),
             new(.82f, 3.18f), new(.842f, 3.19f), new(.842f, 3.24f), new(.82f, 3.25f),
             new(.82f, 4.54f), new(.86f, 4.56f), new(.86f, 4.63f), new(.81f, 4.67f),
             new(.69f, 4.78f), new(.44f, 4.88f), new(.23f, 4.92f), new(.23f, 5f),
             new(.26f, 5.01f), new(.26f, 5.07f), new(.001f, 5.08f)], 32);
        var zinc = RuralPropMaterials.Surface("zinc", "ced9d7");
        foreach (var z in new[] { -1.12f, 1.12f })
        {
            var foot = new Vector3(x, .14f, z);
            RuralPropGeometry.Part(owner, "MilkVessel" + z, tank, foot, zinc);
            body.AddChild(new CollisionShape3D
            {
                Shape = new CylinderShape3D { Radius = .84f, Height = 5.08f },
                Position = foot + Vector3.Up * 2.54f
            });
            RuralPropGeometry.Tube(owner, "PlantFeed" + z, new(side, 3.44f, z), new(x - .79f, 3.44f, z), .086f, zinc);
            WorkshopMember(paint, new(side + .027f, 3.44f, z), new(.075f, .33f, .33f), edge: .017f);
            WorkshopMember(steel, new(x, 5.26f, z), new(.29f, .04f, .035f), edge: .006f);
            foreach (var dx in new[] { -.12f, .12f })
                WorkshopMember(steel, new(x + dx, 5.22f, z), new(.035f, .08f, .035f));
            // Narrow gauge glass behind paired painted guards.
            WorkshopMember(steel, new(x + .821f, 2.21f, z), new(.05f, 3.47f, .067f));
            foreach (var sign in new[] { -1f, 1f })
                WorkshopMember(paint, new(x + .83f, 2.21f, z + sign * .056f), new(.079f, 3.48f, .034f));
            for (var k = 0; k < 15; k++)
                WorkshopMember(paint, new(x + .853f, .6f + .23f * k, z), new(.02f, .022f, .102f));
        }
    }

    // Open timber gallery along the western elevation, with real support
    // positions clear of each of the three windows and no wall across the ends.
    private static void AddForestVeranda(Node3D owner, StaticBody3D body, SurfaceTool wood,
        SurfaceTool paint, SurfaceTool sheet, SurfaceTool? snow, float side)
    {
        const float span = 8.86f, run = 2.25f, pitch = .17f, high = 2.885f;
        var slope = new Basis(Vector3.Back, pitch);
        var at = new Vector3(-side - run * .5f, high - run * .5f * Mathf.Tan(pitch), 0);
        var length = run / Mathf.Cos(pitch);
        WorkshopMember(sheet, at, new(length, .095f, span), slope, .006f);
        if (snow is not null)
            WorkshopMember(snow, at + slope.Y * .088f, new(length - .04f, .085f, span - .03f), slope, .01f);
        else
            for (var i = -7; i <= 7; i++)
                WorkshopMember(sheet, at + slope.Y * .059f + Vector3.Back * (i * .56f), new(length, .036f, .03f), slope);
        var x = -side - 1.96f;
        var top = high - 1.96f * Mathf.Tan(pitch) - .22f;
        WorkshopMember(paint, new(x, top + .084f, 0), new(.145f, .17f, span), edge: .007f);
        WorkshopMember(wood, new(-side - .066f, high - .14f, 0), new(.14f, .16f, span), edge: .006f);
        for (var i = -6; i <= 6; i++)
            WorkshopMember(wood, at - slope.Y * .10f + Vector3.Back * (.7f * i), new(length, .11f, .081f), slope);
        foreach (var z in new[] { -4.18f, -1.5f, 1.5f, 4.18f })
        {
            var p = owner.ToGlobal(new(x, 0, z));
            var bottom = AgentBAct1HeightField.CollisionGround(p.X, p.Z) - p.Y - .10f;
            var centre = new Vector3(x, (top + bottom) * .5f, z);
            var post = new Vector3(.157f, top - bottom, .157f);
            WorkshopMember(wood, centre, post, edge: .009f);
            FarBankContact(body, centre, post);
            WorkshopMember(paint, new(x, bottom + .175f, z), new(.19f, .35f, .19f), edge: .008f);
            foreach (var sign in new[] { -1f, 1f })
            {
                if (Mathf.Abs(z + sign * .57f) > span * .5f) continue;
                WorkshopMember(wood, new(x, top - .232f, z + sign * .293f),
                    new(.079f, .67f, .098f), new Basis(Vector3.Right, sign * Mathf.Pi * .25f), .004f);
            }
        }
    }

    private static void AddBreadShop(Node3D owner, SurfaceTool paint, SurfaceTool trim,
        SurfaceTool steel, float front)
    {
        // Soldier lintels and a painted awning identify the shop window.
        foreach (var x in new[] { -2.7f, 2.7f })
        {
            WorkshopMember(paint, new(x, 2.585f, front + .021f), new(2.07f, .163f, .06f));
            for (var i = -7; i <= 7; i++)
                WorkshopMember(paint, new(x + i * .135f, 2.594f, front + .066f), new(.123f, .158f, .057f), edge: .005f);
        }
        var slope = new Basis(Vector3.Right, .38f);
        var centre = new Vector3(-2.7f, 2.594f, front + .47f);
        for (var i = -5; i <= 5; i++)
        {
            var at = centre + Vector3.Right * (i * .214f);
            var colour = i % 2 == 0 ? trim : paint;
            WorkshopMember(colour, at, new(.214f, .036f, 1.05f), slope);
            WorkshopMember(colour, at + slope.Z * .508f - Vector3.Up * .083f,
                new(.214f, .18f, .033f), edge: .006f);
        }
        foreach (var x in new[] { -3.76f, -1.64f })
        {
            WorkshopMember(steel, new(x, 2.27f, front + .45f), new(.042f, .042f, .937f),
                new Basis(Vector3.Right, -.248f));
            WorkshopMember(steel, new(x, 2.41f, front + .036f), new(.066f, .64f, .08f));
        }
        // Keep the trays on the opposite side. Rolls sit inside, not above the grips.
        var crust = new StandardMaterial3D
        {
            AlbedoColor = new Color("d18a43"), Roughness = .89f, MetallicSpecular = .11f
        };
        var loaf = new SphereMesh { Radius = .071f, Height = .116f, RadialSegments = 12, Rings = 6 };
        var rolls = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = loaf, InstanceCount = 12 };
        for (var row = 0; row < 2; row++)
        for (var i = 0; i < 6; i++)
        {
            var y = .844f + (row == 0 ? .35f : 0f) + .086f;
            rolls.SetInstanceTransform(row * 6 + i, new Transform3D(Basis.FromScale(new(1.23f, 1f, 1.22f)),
                new(2.32f + row * .76f + (i % 3 - 1) * .19f, y, front + .49f + (i / 3 - .5f) * .21f)));
        }
        owner.AddChild(new MultiMeshInstance3D { Name = "CounterRolls", Multimesh = rolls,
            MaterialOverride = crust, VisibilityRangeEnd = 26f, VisibilityRangeEndMargin = 3f });
    }

    // Keep the open doorway, reception window, physical signage and original
    // brick skin intact. All additions sit on the exterior side of the wall.
    private static void DetailDistrictOffice(Node3D room)
    {
        var body = room.GetNode<StaticBody3D>("FarBankPublicBody");
        using var brick = new SurfaceTool();
        using var trim = new SurfaceTool();
        using var metal = new SurfaceTool();
        using var paint = new SurfaceTool();
        foreach (var batch in new[] { brick, trim, metal, paint })
            batch.Begin(Mesh.PrimitiveType.Triangles);

        // Lift the enamel plate clear of the sightline across the canopy.
        var sign = room.GetNode<Node3D>("PoliceMainEnamelSign");
        sign.Position = new(0, 3.37f, 4.57f);
        foreach (var y in new[] { 3.12f, 3.61f })
            WorkshopMember(metal, new(0, y, 4.54f), new(3.08f, .046f, .05f));

        var steps = room.GetChildren().OfType<MeshInstance3D>()
            .Where(node => node.Name.ToString().StartsWith("PorchStep", StringComparison.Ordinal))
            .OrderBy(node => node.Position.Z).ToArray();
        // Each step is a nested box reaching back to the landing.
        var run = steps.Length * .34f;
        var drop = steps.Length == 0 ? 0f : -(steps[^1].Position.Y + steps[^1].GetAabb().Size.Y / 2);
        foreach (var s in new[] { -1f, 1f })
        {
            // Keep the entire doorway swing and over two metres free between posts.
            var upright = new Vector3(s * 1.15f, 1.17f, 5.69f);
            var section = new Vector3(.093f, 2.34f, .093f);
            WorkshopMember(paint, upright, section, edge: .006f);
            FarBankContact(body, upright, section);
            WorkshopMember(metal, upright with { Y = .094f }, new(.14f, .188f, .14f), edge: .009f);
            WorkshopMember(paint, new(s * 1.15f, 2.13f, 5.468f),
                new(.06f, .64f, .06f), new Basis(Vector3.Right, -.7854f), .003f);
            WorkshopMember(trim, new(s * 1.15f, 2.394f, 5.205f), new(.094f, .115f, 1.344f));
            WorkshopMember(trim, new(s * .683f, 1.125f, 4.55f), new(.078f, 2.25f, .08f));

            // Painted steel returns land on the outer tread, outside the door arc.
            if (steps.Length > 0)
            {
                var x = s * 1.035f;
                var end = 6f + run - .12f;
                var start = 5.88f;
                foreach (var point in new[] { new Vector3(x, 0, start), new Vector3(x, -drop, end) })
                {
                    WorkshopMember(metal, point + Vector3.Up * .016f, new(.112f, .032f, .112f), edge: .004f);
                    WorkshopMember(paint, point + Vector3.Up * .45f, new(.041f, .9f, .041f), edge: .005f);
                }
                var slope = new Basis(Vector3.Right, Mathf.Atan2(drop, run));
                var length = Mathf.Sqrt(run * run + drop * drop);
                foreach (var height in new[] { .45f, .9f })
                {
                    WorkshopMember(paint, new(x, height - drop / 2, start + run / 2),
                        new(.052f, .047f, length + .044f), slope, .009f);
                    WorkshopMember(paint, new(s * 1.0925f, height, 5.785f),
                        new(.045f, .045f, .23f), new Basis(Vector3.Up, -s * .544f), .006f);
                }
            }

            // Continuous drip edge above the foundation and folded canopy sides.
            WorkshopMember(metal, new(s * 3.67f, .042f, 4.58f), new(4.72f, .045f, .15f), edge: .006f);
            WorkshopMember(metal, new(s * 6.076f, .042f, 0), new(.15f, .045f, 9.16f), edge: .006f);
            WorkshopMember(paint, new(s * 1.39f, 2.473f, 5.205f), new(.05f, .156f, 1.41f), edge: .005f);
            var wx = s * 3.6f;
            foreach (var dx in new[] { -.696f, .696f })
                WorkshopMember(trim, new(wx + dx, 1.75f, 4.545f), new(.097f, 1.30f, .072f), edge: .006f);
            WorkshopMember(trim, new(wx, 1.056f, 4.575f), new(1.61f, .094f, .197f), edge: .009f);
            WorkshopMember(trim, new(wx, 2.452f, 4.561f), new(1.57f, .107f, .124f), edge: .007f);
            for (var i = -6; i <= 6; i++)
                WorkshopMember(brick, new(wx + i * .118f, 2.624f, 4.541f),
                    new(.11f, .229f, .063f), edge: .003f);

            // The exterior windowless walls enclose a store and office. Keep
            // them opaque; use recessed brick bays and high ventilation grilles.
            foreach (var z in new[] { -4.31f, -1.6f, 1.6f, 4.31f })
            {
                WorkshopMember(brick, new(s * 6.058f, 1.46f, z), new(.078f, 2.92f, .314f));
                WorkshopMember(trim, new(s * 6.074f, 2.88f, z), new(.117f, .11f, .394f));
                WorkshopMember(brick, new(s * 6.069f, .175f, z), new(.119f, .35f, .385f));
            }
            WorkshopMember(trim, new(s * 6.07f, 2.971f, 0), new(.15f, .104f, 9.066f));
            WorkshopMember(metal, new(s * 6.044f, 2.48f, -3f), new(.055f, .43f, .78f));
            for (var i = -2; i <= 2; i++)
                WorkshopMember(trim, new(s * 6.096f, 2.48f + i * .078f, -3f),
                    new(.094f, .042f, .70f), new Basis(Vector3.Back, -s * .32f));
            WorkshopMember(metal, new(s * 6.47f, 3.035f, 0), new(.123f, .105f, 9.78f), edge: .028f);
            var pipe = s * 6.109f;
            var zinc = RuralPropMaterials.Surface("zinc", "849492");
            RuralPropGeometry.Tube(room, "OfficeRainPipe" + s, new(pipe, .16f, -3.84f),
                new(pipe, 2.68f, -3.84f), .052f, zinc, 12);
            RuralPropGeometry.Tube(room, "OfficeRainElbow" + s, new(pipe, 2.65f, -3.84f),
                new(s * 6.47f, 3.04f, -3.84f), .052f, zinc, 12);
            foreach (var y in new[] { .34f, 1.43f, 2.53f })
                WorkshopMember(metal, new(s * 6.09f, y, -3.84f), new(.16f, .048f, .132f), edge: .009f);

            // Raking fascia follows the actual police roof pitch (2 : 6.4).
            foreach (var edge in new[] { -1f, 1f })
                WorkshopMember(trim, new(edge * 3.2f, 4.092f, s * 4.919f),
                    new(6.72f, .163f, .066f), new Basis(Vector3.Back, -edge * Mathf.Atan2(2, 6.4f)), .006f);
            WorkshopMember(paint, new(0, 4.105f, s * 4.535f), new(1.16f, .643f, .064f));
            for (var i = -2; i <= 2; i++)
                WorkshopMember(trim, new(0, 4.105f + i * .115f, s * 4.595f),
                    new(1.045f, .067f, .103f), new Basis(Vector3.Right, s * .44f), .004f);
        }
        foreach (var x in new[] { -5.81f, -2.05f, 2.05f, 5.81f })
            WorkshopMember(brick, new(x, 1.49f, -4.549f), new(.322f, 2.98f, .069f));
        WorkshopMember(trim, new(0, 2.962f, -4.562f), new(12.04f, .125f, .144f));
        WorkshopMember(paint, new(0, 2.397f, 5.849f), new(2.824f, .145f, .121f), edge: .008f);
        WorkshopMember(trim, new(0, 2.304f, 4.554f), new(1.52f, .11f, .097f), edge: .004f);

        void Finish(SurfaceTool batch, string name, Material material)
        {
            batch.Index();
            RuralPropGeometry.Part(room, name, batch.Commit(), Vector3.Zero, material);
        }
        Finish(brick, "DistrictMasonry", room.GetNode<MeshInstance3D>("PoliceGableInfill").MaterialOverride!);
        Finish(trim, "DistrictCornice", RuralPropMaterials.Surface("steel", "e2dfd0"));
        Finish(metal, "DistrictGutters", RuralPropMaterials.Surface("zinc", "849492"));
        Finish(paint, "DistrictPorch", RuralPropMaterials.Surface("steel", "365071"));
    }
}
