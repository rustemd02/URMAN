using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Tool store, cut door and yard footing adapted from partner 3c89c147.
    private static SurfaceTool YardSurface()
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        return tool;
    }

    private static void MountYardSurface(Node3D owner, string name, SurfaceTool surface, Material material)
    {
        surface.Index();
        if (material is StandardMaterial3D { NormalTexture: not null }) surface.GenerateTangents();
        var mesh = RuralPropGeometry.Part(owner, name, surface.Commit(), Vector3.Zero, material);
        mesh.SetMeta("visualOnly", true);
    }

    // Everything is seated after the yard's rigid move. Carryables enter the tree
    // only afterwards, so their authored reset/save pose is the actual new storage.
    private void BuildCozyBabaiStorage()
    {
        var core=GetNode<Node3D>("Act1CoreWorldGreybox");
        // Door-fix 2026-10-04: the relocated BabaiBathhouse stands at
        // (-18.6, 8.7) (BabaiRelocation second offset). The store's old anchor
        // (-18.0, 7.2) put its shell, floor slab and open leaf across the bath
        // interior, its firewood cluster and the bath door's 105-sample
        // outward sweep, so the door refused to open and the yard read as a
        // timber pile around the banya. The same store, yaw and inventory move
        // 7.0 m clear: bath shell 2.33 m, bath sweep 3.47 m, firewood 4.78 m,
        // well rim 0.73 m, outhouse 14.3 m, house envelope 2.6 m
        // (/tmp/urman_door_fix.md carries the arithmetic).
        var x=-11.0f;var z=7.0f;
        var ground=AgentBAct1HeightField.CollisionGround(x,z);
        var shed=new Node3D {Name="BabaiStorageBarn",Position=new(x,ground,z),RotationDegrees=new(0,180,0)};
        core.AddChild(shed);
        shed.SetMeta("presentationRole","one orderly tool store; original item/mechanism IDs remain available");
        BuildBabaiToolStore(shed);
        var workshop=core.GetNode<Node3D>("YardRepairCorner");
        var before=workshop.GlobalTransform;
        workshop.GlobalTransform=new Transform3D(new Basis(Vector3.Up,Mathf.Pi),shed.ToGlobal(new(0,.10f,-1.42f)));
        var workshopMove=workshop.GlobalTransform*before.AffineInverse();
        workshop.SetMeta("storedIn","BabaiStorageBarn");
        // The former lean-to stood on its own. Its rear boards and
        // their contacts would duplicate the new boarded wall. The two
        // rails, jambs, pane, repair strip and all uses remain live.
        foreach (var member in workshop.GetChildren().OfType<Node3D>())
        {
            var name = member.Name.ToString();
            if (name.StartsWith("Roof", StringComparison.Ordinal)
                || name.StartsWith("BackBoard", StringComparison.Ordinal)
                || name.StartsWith("WindowLowerBoard", StringComparison.Ordinal)
                || name.StartsWith("WindowUpperBoard", StringComparison.Ordinal))
                HidePresentationNode(member);
        }
        if(_carryCoordinator is { } carry)
        {
            foreach(var prop in carry.Items)
            {
                // Coordinator is still detached. Its local pose is the original authored world pose.
                var old=prop.Transform;
                if(!BabaiRelocation.InsideOldYard(old.Origin.X,old.Origin.Z,.6f))continue;
                var moved=BabaiRelocation.Transform*old;
                if(prop.ItemId is "carry-cloth" or "carry-hook" or "carry-lantern")moved=workshopMove*moved;
                else if(prop.ItemId!="carry-axe")
                {
                    var slot=prop.ItemId switch {
                        "carry-crate"=>new Vector3(-1.85f,.10f,.85f),
                        "carry-bucket"=>new Vector3(-1.1f,.10f,.85f),
                        "carry-log"=>new Vector3(1.65f,.10f,.75f),
                        "carry-board"=>new Vector3(1.40f,.10f,-.45f),
                        "carry-tool-shovel"=>new Vector3(-2.08f,.10f,-.65f),
                        "carry-tool-pole"=>new Vector3(1.98f,.10f,-.65f),
                        _=>new Vector3(1.7f,.10f,-1.0f)};
                    moved.Origin=shed.ToGlobal(slot);
                    moved.Basis=shed.GlobalBasis;
                }
                prop.Transform=moved;
                prop.SetMeta("babaiRelocated",true);
            }
            foreach(var mechanism in FindDescendants<YardMechanism>(carry))
            {
                if(mechanism.RestPoint!=Vector3.Zero&&BabaiRelocation.InsideOldYard(mechanism.RestPoint.X,mechanism.RestPoint.Z,.6f))
                    mechanism.RestPoint=workshopMove*(BabaiRelocation.Transform*mechanism.RestPoint);
                if(mechanism.AlternativeApproach is { } side&&BabaiRelocation.InsideOldYard(side.X,side.Z,.6f))
                    mechanism.AlternativeApproach=workshopMove*(BabaiRelocation.Transform*side);
                if(mechanism.Action is YardMechanism.Operation.RestBoard or YardMechanism.Operation.DetachHook)
                    mechanism.RestYaw+=180f;
            }
            TidyBanyaYardAndBuriedAxe(core,carry);
            AddChild(carry);
        }
        // The former south-west site is now inside the enlarged house.
        // Tuck the privy behind the workshop, with its door facing the open
        // strip east of the banya, still inside the household boundary.
        BuildBabaiOuthouse(core, new(-14.10f, 0, BabaiRelocation.DoorZ - BabaiRelocation.YardSideMin - 1.32f));
        RegisterAddressInheritedBuilding(shed,"act1/babai-storage-barn","ADR-BABAI","shed");
        RegisterAddressInheritedBuilding(core.GetNode<Node3D>("BabaiMoonOuthouse"),"act1/babai-moon-outhouse","ADR-BABAI","outhouse");
        PlantBabaiRowan(core);
        SetMeta("babaiStorageBuilt",true);
    }

    /// <summary>
    /// Banya-yard pass (author 2026-10-04: «около бани очень много мусора лежит»).
    /// The storage barn moved away earlier the same day; what still read as debris
    /// at the banya was a pre-relayout picket run that travelled with the bath and
    /// grazed its rear-west shell, plus the EX05 buried-axe drift that sat on the
    /// door's exit line while its axe item stayed 8.7 m away inside the barn.
    /// The stranded run is retired like every other leftover kit fence; the whole
    /// drift/handle/axe group moves to the woodpile's outer end, clear of the door
    /// band and of the stair landing. All ids, targets and interactions survive.
    /// </summary>
    private void TidyBanyaYardAndBuriedAxe(Node3D core,CarryCoordinator carry)
    {
        // 1. The authored west-yard-boundary run was within the relocation's
        // 4.6 m bath-cluster radius, so it travelled with the bath and now crosses
        // the bath's rear-west shell while bounding nothing in the new yard.
        var stranded=core.GetNodeOrNull<Node3D>("Act1AuthoredExteriorKitPresentation/BabaiYardAuthoredFence");
        if(stranded is not null)
        {
            if(FindDescendants<InteractionTarget>(stranded).Any())
                throw new InvalidOperationException("The stranded yard fence carries gameplay and must not be retired.");
            HidePresentationNode(stranded);
            stranded.SetMeta("suppressionReason",
                "banya yard 2026-10-04: pre-relayout west-boundary picket run (9.99 m, yaw 0 at -16.135,11.027), carried with the bath and crossing its rear-west shell; no boundary counterpart in the relayout v3 yard");
            SetMeta("banyaYardStrandedFenceRetired",true);
        }
        // 2. EX05 drift + handle + axe. The drift sat at bath-local (3.57,1.35),
        // 0.47 m off the stair landing and inside the door's Z band; the axe item
        // itself only took the rigid relocation move and stayed inside the
        // storage barn. Move the whole group to the woodpile's outer end:
        // bath-local (4.75,1.10) = +1.18 m local X, -0.25 m local Z.
        if(_bathhouse is null)return;
        var drift=core.GetNodeOrNull<Node3D>("ToolSnowPileWood");
        var handle=core.GetNodeOrNull<Node3D>("BuriedAxeHandleTip");
        var shift=_bathhouse.GlobalBasis.X.Normalized()*1.18f-_bathhouse.GlobalBasis.Z.Normalized()*.25f;
        void Shift(Node3D? node)
        {
            if(node is null)return;
            var before=node.GlobalPosition;
            var after=before+shift;
            after.Y=before.Y+(AgentBAct1HeightField.CollisionGround(after.X,after.Z)
                -AgentBAct1HeightField.CollisionGround(before.X,before.Z));
            node.GlobalPosition=after;
            node.SetMeta("banyaYardTidy","moved to the woodpile's outer end, clear of the banya door band and stair landing; same target and save id");
        }
        Shift(drift);
        Shift(handle);
        var axe=carry.Items.FirstOrDefault(item=>item.ItemId=="carry-axe");
        if(drift is not null&&axe is not null)
        {
            axe.Position=drift.GlobalPosition with { Y=axe.Position.Y };
            SeatAuthoredCarryOnSurface(axe,0f);
            axe.SetMeta("banyaYardTidy","reunited with its authored drift by the woodpile; the rigid-only storage move had left it inside the storage barn");
        }
    }

    private static void BuildBabaiToolStore(Node3D shed)
    {
        var body = new StaticBody3D { Name = "TimberMembers", CollisionLayer = 2, CollisionMask = 0 };
        shed.AddChild(body);
        void Contact(string name, Vector3 size, Vector3 centre, Vector3 rotation = default)
            => body.AddChild(new CollisionShape3D { Name = name, Position = centre, Rotation = rotation,
                Shape = new BoxShape3D { Size = size } });

        using var framing = YardSurface();
        using var cladding = YardSurface();
        using var trim = YardSurface();
        using var doors = YardSurface();
        using var metal = YardSurface();
        using var roof = YardSurface();
        using var snow = VillageSeason.Winter ? YardSurface() : null;
        var floorSize = new Vector3(5f, .10f, 4.4f);
        // SeatYardPropsOnSupportDecks reads this exact floor, independently of
        // the rough sill and the terrain under the other three walls.
        RuralPropGeometry.Block(shed, "Floor", floorSize, new(0, .05f, 0),
            PainterlyMaterialLibrary.ForColor("957854", "wood_floor_planked"), .004f);
        Contact("FloorContact", floorSize, new(0, .05f, 0));
        FitYardFooting(shed, floorSize);

        // Dark backing with separate sawn boards. Break the runs at the real
        // window and both jambs, leaving the existing workshop pane accessible.
        void Wall(string name, float x, float y, float z, float width, float height, float yaw)
        {
            var frame = new Basis(Vector3.Up, yaw);
            var centre = new Vector3(x, y, z);
            WorkshopMember(framing, centre - frame.Z * .016f, new(width, height, .068f), frame);
            Contact(name + "Contact", new(width, height, .10f), centre, new(0, yaw, 0));
            var count = Mathf.RoundToInt(width / .18f);
            var spacing = width / count;
            for (var i = 0; i < count; i++)
            {
                var point = centre + frame.X * (spacing * (i + .5f) - width * .5f) + frame.Z * .033f;
                WorkshopMember(cladding, point, new(spacing - .005f, height, .034f), frame, .004f);
            }
        }
        // Workshop frame, after its +.10 m floor offset: x ±.4825 m,
        // y 1.0725..2.0275. Keep 2.5 mm clearance to the physical rails.
        Wall("RearSill", 0, .56f, -2.20f, .97f, 1.02f, Mathf.Pi);
        Wall("RearHead", 0, 2.34f, -2.20f, .97f, .62f, Mathf.Pi);
        foreach (var side in new[] { -1f, 1f })
        {
            Wall(side < 0 ? "RearLeft" : "RearRight", side * 1.4925f, 1.35f, -2.20f, 2.015f, 2.60f, Mathf.Pi);
            Wall("Side" + side, side * 2.5f, 1.35f, 0, 4.40f, 2.60f, side * Mathf.Pi * .5f);
            Wall("FrontPier" + side, side * 1.675f, 1.35f, 2.20f, 1.65f, 2.60f, 0);
            WorkshopMember(trim, new(side * .49f, 1.55f, -2.245f), new(.11f, 1.01f, .11f), edge: .005f);
        }
        WorkshopMember(trim, new(0, 1.064f, -2.294f), new(1.22f, .075f, .19f), edge: .005f);
        WorkshopMember(trim, new(0, 2.03f, -2.262f), new(1.22f, .09f, .15f), edge: .005f);

        // One leaf projects into the yard, its mate folds flat against the
        // other pier. No brace, hinge or contact occupies the 1.58 m passage.
        foreach (var side in new[] { -1f, 1f })
        {
            var jamb = new Vector3(side * .84f, 1.25f, 2.23f);
            WorkshopMember(doors, jamb, new(.10f, 2.40f, .15f), edge: .005f);
            Contact("DoorJamb" + side + "Contact", new(.10f, 2.40f, .15f), jamb);
            var pivot = new Vector3(side * .87f, 0, side < 0 ? 2.26f : 2.35f);
            var yaw = side < 0 ? -Mathf.Pi * .5f : 0f;
            var frame = new Basis(Vector3.Up, yaw);
            Vector3 At(float x, float y, float z = 0) => pivot + frame * new Vector3(x, y, z);
            Contact(side < 0 ? "OpenDoorContact" : "FoldedDoorContact", new(.78f, 2.30f, .10f),
                At(.39f, 1.25f), new(0, yaw, 0));
            for (var i = 0; i < 5; i++)
                WorkshopMember(doors, At(.156f * (i + .5f), 1.25f), new(.153f, 2.30f, .096f), frame, .005f);
            foreach (var y in new[] { .37f, 2.12f })
            {
                WorkshopMember(framing, At(.39f, y, .067f), new(.763f, .119f, .045f), frame, .004f);
                WorkshopMember(metal, At(.145f, y, .097f), new(.355f, .056f, .02f), frame, .004f);
                WorkshopMember(metal, At(.008f, y, .03f), new(.05f, .146f, .15f), frame, .006f);
            }
            var brace = new Vector2(.64f, 1.66f);
            WorkshopMember(framing, At(.39f, 1.245f, .067f), new(.103f, brace.Length(), .042f),
                frame * new Basis(Vector3.Back, -Mathf.Atan2(brace.X, brace.Y)), .004f);
            WorkshopMember(metal, At(.66f, 1.22f, side < 0 ? -.074f : .074f), new(.046f, .164f, .063f), frame, .008f);
        }
        WorkshopMember(doors, new(0, 2.53f, 2.22f), new(1.78f, .25f, .16f), edge: .005f);
        Contact("DoorHeadContact", new(1.78f, .25f, .16f), new(0, 2.53f, 2.22f));
        WorkshopMember(trim, new(0, 2.56f, 2.322f), new(1.99f, .091f, .053f), edge: .005f);

        const float span = 5.10f, wallTop = 2.65f;
        var pitch = Mathf.Atan2(.75f, 2.70f);
        var length = 2.70f / Mathf.Cos(pitch);
        var ridge = 3.50f - .065f / Mathf.Cos(pitch);
        var rise = span * .5f * Mathf.Tan(pitch);
        var bed = ridge - rise;
        var infill = new PrismMesh { Size = new(span, rise, .095f), LeftToRight = .5f };
        var shape = infill.CreateConvexShape();
        foreach (var side in new[] { -1f, 1f })
        {
            var end = new Vector3(0, bed + rise * .5f, side * 2.20f);
            RuralPropGeometry.Part(shed, "BoardedGable" + side, infill, end, PainterlyMaterialLibrary.ForColor("947451", "wood_fence_vertical"));
            body.AddChild(new CollisionShape3D { Name = "GableContact" + side, Shape = shape, Position = end });
            var at = new Vector3(side * 1.35f, 3.125f, 0);
            var axes = new Basis(Vector3.Back, -side * pitch);
            var panel = new Vector3(length, .13f, 4.80f);
            WorkshopMember(roof, at, panel, axes, .005f);
            Contact("RoofContact" + side, panel, at, new(0, 0, -side * pitch));
            if (snow is not null)
                WorkshopMember(snow, at + axes.Y * .087f, new(length, .05f, 4.71f), axes, .008f);
            else for (var k = -3; k <= 3; k++)
                WorkshopMember(roof, at + axes.Y * .076f + Vector3.Back * (k * .64f), new(length, .032f, .022f), axes);
            var mid = (wallTop + bed) * .5f;
            WorkshopMember(framing, new(0, mid, side * 2.20f), new(span, bed - wallTop + .015f, .14f));
            WorkshopMember(framing, new(side * 2.50f, mid, 0), new(.14f, bed - wallTop + .015f, 4.28f));
            WorkshopMember(trim, new(side * 2.68f, 2.72f, 0), new(.077f, .155f, 4.79f), edge: .004f);
            foreach (var direction in new[] { -1f, 1f })
            {
                WorkshopMember(trim, new(side * 1.35f, 3.09f, direction * 2.395f), new(length, .148f, .066f), axes, .005f);
                WorkshopMember(framing, new(side * 2.50f, 1.368f, direction * 2.222f), new(.154f, 2.59f, .11f), edge: .005f);
            }
        }
        WorkshopMember(roof, new(0, 3.54f, 0), new(.12f, .14f, 4.85f), edge: .011f);
        FitStorageDryingRack(shed, body, framing, roof, snow);
        MountYardSurface(shed, "LappedStorageJoinery", framing, PainterlyMaterialLibrary.ForColor("705338", "wood_fence_rail"));
        MountYardSurface(shed, "StorageBoarding", cladding, PainterlyMaterialLibrary.ForColor("9b7a56", "wood_fence_vertical"));
        MountYardSurface(shed, "StorageFascia", trim, PainterlyMaterialLibrary.ForColor("d4c9ad", "wood_painted_trim"));
        MountYardSurface(shed, "StorageLeaves", doors, PainterlyMaterialLibrary.ForColor("5c8279", "wood_painted_trim"));
        MountYardSurface(shed, "StorageHardware", metal, RuralPropMaterials.Surface("steel", "666b67"));
        MountYardSurface(shed, "FoldedRoof", roof, RuralPropMaterials.Surface("zinc", "abb8b6"));
        if (snow is not null) MountYardSurface(shed, "RoofSnow", snow, PainterlyMaterialLibrary.ForColor("e6edf1", "snow_roof"));
    }

    private static void FitYardFooting(Node3D owner, Vector3 floor)
    {
        // Keep the walkable deck level. Bed a recessed masonry course into
        // the lowest point of each short run, including at the doorway.
        using var stone = YardSurface();
        foreach (var side in new[] { -1f, 1f })
        {
            Course(new(0, 0, side * (floor.Z * .5f - .07f)), Vector3.Right, floor.X);
            Course(new(side * (floor.X * .5f - .07f), 0, 0), Vector3.Back, floor.Z - .28f);
        }
        void Course(Vector3 centre, Vector3 along, float length)
        {
            var count = Mathf.CeilToInt(length / .64f);
            var step = length / count;
            for (var i = 0; i < count; i++)
            {
                var point = centre + along * (step * (i + .5f) - length * .5f);
                var world = owner.ToGlobal(point);
                var size = along == Vector3.Right ? new Vector3(step, 0, .13f) : new Vector3(.13f, 0, step);
                var bottom = SupportBase(new(world.X, world.Z), owner.GlobalBasis, size.X * .5f, size.Z * .5f) - world.Y - .04f;
                size.Y = Math.Max(.08f, .01f - bottom);
                WorkshopMember(stone, point + Vector3.Up * (.01f - size.Y * .5f), size, edge: .005f);
            }
        }
        MountYardSurface(owner, "SillFooting", stone, PainterlyMaterialLibrary.ForColor("827b69", "stone_foundation"));
    }

    private static void FitStorageDryingRack(Node3D shed, StaticBody3D body,
        SurfaceTool framing, SurfaceTool roof, SurfaceTool? snow)
    {
        // Short lengths left to dry under cover on the blind pier. Keep all
        // stock behind the open door tip, away from the workshop approach.
        const float x = -1.70f, radius = .072f, bed = .21f;
        FarBankLeanRoof(roof, snow, x, 2.26f, 1.24f, 1.41f, .62f);
        WorkshopMember(framing, new(x, 1.15f, 2.275f), new(1.31f, .09f, .10f), edge: .004f);
        foreach (var z in new[] { 2.34f, 2.65f })
            WorkshopMember(framing, new(x, bed - .045f, z), new(1.18f, .09f, .085f), edge: .004f);
        foreach (var side in new[] { -1f, 1f })
        {
            var foot = new Vector3(x + side * .55f, 0, 2.69f);
            var bottom = Math.Min(.08f, shed.ToLocal(GroundedYardPoint(shed.ToGlobal(foot))).Y - .045f);
            WorkshopMember(framing, foot with { Y = (1.12f + bottom) * .5f }, new(.084f, 1.12f - bottom, .09f), edge: .004f);
            WorkshopMember(framing, new(foot.X, .098f, 2.47f), new(.08f, .052f, .46f), edge: .004f);
        }
        using var bark = YardSurface();
        using var cuts = YardSurface();
        var end = new CylinderMesh { TopRadius = radius * .89f, BottomRadius = radius * .89f,
            Height = .008f, RadialSegments = 14, Rings = 1 };
        for (var row = 0; row < 6; row++)
        {
            var count = row == 5 ? 4 : 7 - row % 2;
            var y = bed + radius + row * radius * Mathf.Sqrt(3f);
            for (var i = 0; i < count; i++)
            {
                var centre = x + (2 * i - count + 1) * radius;
                var front = 2.695f + ((i * 3 + row) % 5) * .012f;
                AppendWallLog(bark, false, 2.27f, front, y, centre, radius, radius, false);
                cuts.AppendFrom(end, 0, new(new Basis(Vector3.Right, Mathf.Pi * .5f), new(centre, y, front + .003f)));
            }
        }
        MountYardSurface(shed, "DryingBillets", bark, PainterlyMaterialLibrary.ForColor("72533b", "wood_bark"));
        MountYardSurface(shed, "SawnEnds", cuts, PainterlyMaterialLibrary.ForColor("c49b67", "wood_split_uv"));
        body.AddChild(new CollisionShape3D { Name = "DryingRackContact", Position = new(x, .59f, 2.50f),
            Shape = new BoxShape3D { Size = new(1.18f, 1.04f, .48f) } });
    }

    private static void BuildBabaiOuthouse(Node3D core,Vector3 at)
    {
        at.Y=AgentBAct1HeightField.CollisionGround(at.X,at.Z);
        var root=new Node3D {Name="BabaiMoonOuthouse",Position=at,RotationDegrees=new(0,90,0)};core.AddChild(root);
        var body=new StaticBody3D {Name="WoodenShell",CollisionLayer=2,CollisionMask=0};root.AddChild(body);
        void Box(string name,Vector3 size,Vector3 p,string colour="9c8565")
        {
            var material = name == "DoorHandle" ? RuralPropMaterials.Surface("steel", colour)
                : PainterlyMaterialLibrary.ForColor(colour, "wood_fence_vertical");
            RuralPropGeometry.Block(root, name, size, p, material, .004f);
            body.AddChild(new CollisionShape3D {Position=p,Shape=new BoxShape3D{Size=size}});
        }
        var floor = new Vector3(1.40f, .11f, 1.5f);
        Box("Floor", floor, new(0, .055f, 0));
        FitYardFooting(root, floor);
        // Ventilate below the sloped eave. Split the rear contact at
        // the opening too, including the two piers carrying the header.
        Box("Back", new(1.4f, 1.82f, .07f), new(0, .98f, -.75f), "73604b");
        Box("VentHeader", new(1.4f, .135f, .07f), new(0, 2.1825f, -.75f), "73604b");
        foreach (var sign in new[] { -1f, 1f })
            Box("VentSide" + sign, new(.37f, .225f, .07f), new(sign * .515f, 2.0025f, -.75f), "73604b");
        foreach(var sign in new[]{-1f,1f})Box("Side"+sign,new(.07f,2.18f,1.5f),new(sign*.70f,1.16f,0));
        // The sheet falls towards the back, away from the door. The side
        // headers follow the pitch, seated just inside the two board walls.
        const float slope = -.105f, roofY = 2.39f;
        var axis = new Basis(Vector3.Right, slope);
        var roofSize = new Vector3(1.65f, .10f, 1.80f);
        var atRoof = new Vector3(0, roofY, 0);
        RuralPropGeometry.Block(root, "Roof", roofSize, atRoof, RuralPropMaterials.Surface("zinc", "abb8b6"), .005f).Basis = axis;
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = roofSize }, Transform = new(axis, atRoof) });
        if (VillageSeason.Winter)
            RuralPropGeometry.Block(root, "SnowRoof", new(1.62f, .045f, 1.76f), atRoof + axis.Y * .07f,
                PainterlyMaterialLibrary.ForColor("eaf0f4", "snow_roof"), .008f).Basis = axis;
        using var casing = YardSurface();
        foreach (var sign in new[] { -1f, 1f })
        {
            WorkshopMember(casing, new(sign * .70f, 2.23f, 0), new(.095f, .23f, 1.57f), axis, .005f);
            WorkshopMember(casing, new(sign * .659f, 1.18f, .767f), new(.084f, 2.22f, .117f), edge: .004f);
        }
        WorkshopMember(casing, new(0, 2.33f, .77f), new(1.50f, .185f, .11f), edge: .004f);
        MountYardSurface(root, "PaintedDoorCase", casing, PainterlyMaterialLibrary.ForColor("608277", "wood_painted_trim"));
        const float width = 1.25f, height = 2.12f;
        RuralPropGeometry.Part(root, "MoonCutTimberDoor", OuthouseDoor(width, height), Vector3.Zero,
            PainterlyMaterialLibrary.ForColor("aa9371", "wood_fence_vertical"));
        body.AddChild(new CollisionShape3D {Shape=new BoxShape3D {Size=new(width,height,.06f)},Position=new(0,height*.5f+.13f,.77f)});
        Box("DoorHandle",new(.045f,.15f,.045f),new(.46f,1.1f,.82f),"59584e");
    }

    private static void FitWorkshopHardware(Node3D shed)
    {
        using var joinery = YardSurface();
        using var iron = YardSurface();
        using var lights = YardSurface();
        var roofPitch = Mathf.Atan2(.75f, 2.7f);
        foreach (var side in new[] { -1f, 1f })
        {
            // Cover the end grain of the gable infill. Short battens follow
            // the underside of the actual roof all the way to the bargeboards.
            for (var i = -10; i <= 10; i++)
            {
                var h = .696f - Mathf.Abs(i * .226f) * Mathf.Tan(roofPitch);
                WorkshopMember(joinery, new(i * .226f, 2.721f + h * .5f, side * 2.256f),
                    new(.026f, h, .023f), edge: .003f);
            }
            // Tie the side wall into the eaves and support the overhang.
            for (var i = -3; i <= 3; i++)
                WorkshopMember(joinery, new(side * 2.59f, 2.686f, i * .65f), new(.21f, .103f, .081f),
                    new Basis(Vector3.Back, -side * roofPitch), .004f);
            WorkshopMember(joinery, new(side * 2.55f, .188f, 0), new(.056f, .177f, 4.36f), edge: .005f);
            // Two hanger straps on the short front beam.
            WorkshopMember(iron, new(side * .839f, 2.561f, 2.359f), new(.097f, .165f, .023f), edge: .005f);
            foreach (var y in new[] { 2.519f, 2.605f })
                WorkshopMember(iron, new(side * .839f, y, 2.375f), new(.027f, .027f, .019f), edge: .004f);
        }
        // A caged outdoor fitting with two hoops on the solid header.
        WorkshopMember(iron, new(0, 2.56f, 2.369f), new(.176f, .175f, .047f), edge: .008f);
        WorkshopMember(lights, new(0, 2.547f, 2.408f), new(.141f, .114f, .055f), edge: .012f);
        foreach (var x in new[] { -.051f, .051f })
            WorkshopMember(iron, new(x, 2.55f, 2.432f), new(.009f, .139f, .021f));
        WorkshopMember(iron, new(0, 2.618f, 2.412f), new(.223f, .026f, .168f),
            new Basis(Vector3.Right, .15f), .003f);
        MountYardSurface(shed, "WorkshopFittedMembers", joinery, PainterlyMaterialLibrary.ForColor("664939", "wood_fence_rail"));
        MountYardSurface(shed, "WorkshopStraps", iron, RuralPropMaterials.Surface("steel", "3e4543"));
        MountYardSurface(shed, "WorkshopLampGlass", lights, RuralPropMaterials.Surface("enamel", "f7e5b7"));
    }

    private static void FitPrivyBoarding(Node3D hut)
    {
        using var wood = YardSurface();
        using var pine = YardSurface();
        using var hardware = YardSurface();
        using var paint = YardSurface();
        // Use full planks of two ages ending just below the
        // sloping top plate. Back-wall pieces stop at the ventilation slot.
        foreach (var sign in new[] { -1f, 1f })
        {
            for (var i = 0; i < 10; i++)
            {
                var z = -.675f + i * .15f;
                var top = 2.18f + z * Mathf.Tan(.105f);
                WorkshopMember((i + sign) % 4 == 0 ? pine : wood, new(.741f * sign, (top + .09f) * .5f, z),
                    new(.022f, top - .09f, .145f), edge: .003f);
            }
            WorkshopMember(paint, new(.723f * sign, .175f, 0), new(.082f, .111f, 1.57f), edge: .005f);
            WorkshopMember(paint, new(.739f * sign, 2.254f, -.007f), new(.079f, .166f, 1.65f),
                new Basis(Vector3.Right, -.105f), .004f);
            WorkshopMember(wood, new(.693f * sign, 1.148f, -.77f), new(.092f, 2.144f, .098f), edge: .004f);
            WorkshopMember(paint, new(.354f * sign, 2.001f, -.814f), new(.048f, .275f, .072f), edge: .003f);
            // Original vent is left open. The two straps run only on the
            // solid boards above and below the cut, with the pintles at left.
            var hingeY = 1.19f + sign * .813f;
            WorkshopMember(hardware, new(-.659f, hingeY, .833f), new(.079f, .119f, .029f), edge: .004f);
            WorkshopMember(hardware, new(-.61f, hingeY, .824f), new(.032f, .133f, .055f), edge: .006f);
            WorkshopMember(hardware, new(-.397f, hingeY, .804f), new(.439f, .056f, .029f), edge: .004f);
            foreach (var x in new[] { -.55f, -.39f, -.232f })
                WorkshopMember(hardware, new(x, hingeY, .824f), new(.022f, .021f, .016f), edge: .004f);
        }
        for (var i = 0; i < 10; i++)
        {
            var x = (i - 4.5f) * .13f;
            var top = i is 0 or 1 or 8 or 9 ? 2.222f : 1.89f;
            WorkshopMember(i is 2 or 7 ? pine : wood, new(x, (top + .09f) * .5f, -.793f),
                new(.125f, top - .09f, .023f), edge: .003f);
        }
        for (var i = 0; i < 3; i++)
            WorkshopMember(paint, new(0, 1.923f + .079f * i, -.817f), new(.675f, .035f, .094f),
                new Basis(Vector3.Right, -.35f), .003f);
        WorkshopMember(paint, new(0, 2.136f, -.83f), new(.813f, .04f, .14f), edge: .005f);
        WorkshopMember(paint, new(0, 2.421f, .872f), new(1.63f, .094f, .059f), edge: .005f);
        WorkshopMember(hardware, new(.498f, 1.105f, .797f), new(.184f, .066f, .02f), edge: .003f);
        WorkshopMember(hardware, new(.628f, 1.105f, .834f), new(.064f, .085f, .039f), edge: .005f);
        WorkshopMember(hardware, new(.586f, 1.105f, .822f), new(.13f, .026f, .044f), edge: .004f);
        // Longitudinal folds follow the pitch of the sheet instead of the
        // global horizontal. Snow sits over them in winter.
        if (!VillageSeason.Winter)
            for (var i = -2; i <= 2; i++)
                WorkshopMember(hardware, new(i * .315f, 2.449f, -.006f), new(.021f, .024f, 1.783f),
                    new Basis(Vector3.Right, -.105f), .003f);
        MountYardSurface(hut, "RoughBoarding", wood, PainterlyMaterialLibrary.ForColor("816147", "wood_fence_vertical"));
        MountYardSurface(hut, "ReplacedPlanks", pine, PainterlyMaterialLibrary.ForColor("ac8a65", "wood_fence_vertical"));
        MountYardSurface(hut, "VentAndEaves", paint, PainterlyMaterialLibrary.ForColor("456961", "wood_painted_trim"));
        MountYardSurface(hut, "StrapsAndBolt", hardware, RuralPropMaterials.Surface("steel", "555149"));
    }

    private static ArrayMesh OuthouseDoor(float width, float height)
    {
        // Trace the edges of the original vent from the same two circles.
        // A radial section contains the centre board, an optional opening,
        // then the timber up to the perimeter. The cut has actual depth.
        const float baseY = .13f, faceZ = .7925f, rearZ = .7475f;
        const float outer = .185f, inner = .165f, patch = .23f;
        const int steps = 48;
        var centre = new Vector2(0, 1.66f);
        var offset = new Vector2(.075f, .04f);
        using var wood = new SurfaceTool();
        wood.Begin(Mesh.PrimitiveType.Triangles);
        void Plank(float x0, float x1, float y0, float y1)
        {
            var size = new Vector3(x1 - x0, y1 - y0, faceZ - rearZ);
            TimberHomeStyle.AppendMetricBox(wood, new(Basis.FromScale(size), new((x0 + x1) * .5f,
                (y0 + y1) * .5f, (faceZ + rearZ) * .5f)));
        }
        // The middle plank contains the entire opening. Cut the side
        // sections as four distinct boards instead of a second flat sheet.
        for (var i = 0; i < 2; i++)
        {
            var x0 = patch + (width * .5f - patch) * i * .5f;
            var x1 = patch + (width * .5f - patch) * (i + 1) * .5f;
            Plank(-x1, -x0 - .004f, baseY, baseY + height);
            Plank(x0 + .004f, x1, baseY, baseY + height);
        }
        Plank(-patch, patch, baseY, centre.Y - patch);
        Plank(-patch, patch, centre.Y + patch, baseY + height);
        (Vector2 Core, Vector2 Rim, Vector2 Edge) Section(int i)
        {
            var angle = Mathf.Tau * (i % steps) / steps;
            var ray = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var projection = offset.Dot(ray);
            var radius = projection + Mathf.Sqrt(inner * inner - offset.LengthSquared() + projection * projection);
            return (centre + ray * Math.Min(radius, outer), centre + ray * outer,
                centre + ray * (patch / Mathf.Max(Mathf.Abs(ray.X), Mathf.Abs(ray.Y))));
        }
        void Vertex(Vector2 p, float z, Vector3 normal)
        {
            wood.SetNormal(normal);
            wood.SetUV(p);
            wood.AddVertex(new(p.X, p.Y, z));
        }
        void Face(Vector2 a, Vector2 b, Vector2 c)
        {
            if ((b - a).Cross(c - a) > 0) (b, c) = (c, b);
            Vertex(a, faceZ, Vector3.Back); Vertex(b, faceZ, Vector3.Back); Vertex(c, faceZ, Vector3.Back);
            Vertex(a, rearZ, Vector3.Forward); Vertex(c, rearZ, Vector3.Forward); Vertex(b, rearZ, Vector3.Forward);
        }
        void Reveal(Vector2 a, Vector2 b)
        {
            var normal = new Vector3(b.Y - a.Y, a.X - b.X, 0).Normalized();
            Vertex(a, faceZ, normal); Vertex(b, faceZ, normal); Vertex(b, rearZ, normal);
            Vertex(a, faceZ, normal); Vertex(b, rearZ, normal); Vertex(a, rearZ, normal);
        }
        var previous = Section(0);
        for (var i = 1; i <= steps; i++)
        {
            var next = Section(i);
            Face(centre, previous.Core, next.Core);
            Face(previous.Rim, previous.Edge, next.Edge);
            Face(previous.Rim, next.Edge, next.Rim);
            if (previous.Core != previous.Rim || next.Core != next.Rim)
            {
                Reveal(previous.Core, next.Core);
                Reveal(next.Rim, previous.Rim);
            }
            previous = next;
        }
        wood.Index();
        return wood.Commit();
    }
}
