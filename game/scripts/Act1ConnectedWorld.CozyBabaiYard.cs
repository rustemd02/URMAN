using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Everything is seated after the yard's rigid move. Carryables enter the tree
    // only afterwards, so their authored reset/save pose is the actual new storage.
    private void BuildCozyBabaiStorage()
    {
        var core=GetNode<Node3D>("Act1CoreWorldGreybox");
        // A separate store facing the yard. Keep the aisle from the
        // well to the bathhouse free, including the full door swing.
        var x=-11.0f;var z=7.0f;
        var ground=AgentBAct1HeightField.CollisionGround(x,z);
        var shed=new Node3D {Name="BabaiStorageBarn",Position=new(x,ground,z),RotationDegrees=new(0,180,0)};
        core.AddChild(shed);
        shed.SetMeta("presentationRole","one orderly tool store; original item/mechanism IDs remain available");
        var body=new StaticBody3D {Name="TimberMembers",CollisionLayer=2,CollisionMask=0};shed.AddChild(body);
        void Piece(string name,Vector3 size,Vector3 at,string paint="87745b",bool solid=true)
        {
            var surface = name switch
            {
                "Floor" => "wood_floor_planked", "Ridge" => "roof_metal", "Handle" => "iron",
                "DoorHead" or "OpenDoor" => "wood_painted_trim",
                _ when name.StartsWith("DoorJamb", StringComparison.Ordinal) => "wood_painted_trim",
                _ => "wood_fence_vertical"
            };
            RuralPropGeometry.Block(shed, name, size, at, PainterlyMaterialLibrary.ForColor(paint, surface), .004f);
            if(solid)body.AddChild(new CollisionShape3D {Name=name+"Contact",Position=at,Shape=new BoxShape3D {Size=size}});
        }
        Piece("Floor",new(5f,.10f,4.4f),new(0,.05f,0));
        // At the back, the real workshop window is retained as the storage's window.
        Piece("RearLeft",new(1.8f,2.6f,.09f),new(-1.6f,1.35f,-2.2f));
        Piece("RearRight",new(1.8f,2.6f,.09f),new(1.6f,1.35f,-2.2f));
        Piece("RearSill",new(1.4f,.95f,.09f),new(0,.575f,-2.2f));
        Piece("RearHead",new(1.4f,.72f,.09f),new(0,2.29f,-2.2f));
        foreach(var side in new[]{-1f,1f})
        {
            Piece("Side"+side,new(.10f,2.6f,4.4f),new(side*2.5f,1.35f,0));
            Piece("FrontPier"+side,new(1.65f,2.6f,.10f),new(side*1.675f,1.35f,2.2f));
            Piece("DoorJamb"+side,new(.10f,2.4f,.15f),new(side*.84f,1.25f,2.23f),"3f6161");
        }
        Piece("DoorHead",new(1.78f,.25f,.16f),new(0,2.53f,2.22f),"3f6161");
        // A modest pitched barn roof: snow uses its own material, not white wood.
        var pitch=Mathf.Atan2(.75f,2.7f);
        var slopeLength=Mathf.Sqrt(2.7f*2.7f+.75f*.75f);
        foreach(var side in new[]{-1f,1f})
        {
            var centre=new Vector3(side*1.35f,3.125f,0);
            var rotation=new Vector3(0,0,-side*pitch);
            var roof=RuralPropGeometry.Block(shed,"PitchedRoof"+side,new(slopeLength,.13f,4.8f),centre,
                PainterlyMaterialLibrary.ForColor("5f665b","roof_metal"),.004f);
            roof.Rotation=rotation;
            body.AddChild(new CollisionShape3D {Name="RoofContact"+side,Position=centre,Rotation=rotation,
                Shape=new BoxShape3D {Size=new(slopeLength,.13f,4.8f)}});
            if (VillageSeason.Winter)
            {
                var normal = new Vector3(side * Mathf.Sin(pitch), Mathf.Cos(pitch), 0);
                var snow = RuralPropGeometry.Block(shed, "RoofSnow" + side, new(slopeLength, .05f, 4.7f),
                    centre + normal * .087f, PainterlyMaterialLibrary.ForColor("e6edf1", "snow_roof"), .008f);
                snow.Rotation = rotation;
            }
        }
        Piece("Ridge", new(.12f, .14f, 4.85f), new(0, 3.54f, 0), "525853", false);
        FitStorageGables(shed, body, pitch, slopeLength);
        // Open leaf lies beside the entrance, giving a full 1.58m standing doorway.
        Piece("OpenDoor",new(.10f,2.30f,.78f),new(-.87f,1.25f,2.65f),"697960");
        Piece("Handle",new(.055f,.16f,.06f),new(-.80f,1.25f,2.9f),"5b5c52",false);
        var workshop=core.GetNode<Node3D>("YardRepairCorner");
        var before=workshop.GlobalTransform;
        workshop.GlobalTransform=new Transform3D(new Basis(Vector3.Up,Mathf.Pi),shed.ToGlobal(new(0,.10f,-1.42f)));
        var workshopMove=workshop.GlobalTransform*before.AffineInverse();
        workshop.SetMeta("storedIn","BabaiStorageBarn");
        // Tiny redundant canopy disappears inside the larger store roof.
        foreach(var member in workshop.GetChildren().OfType<Node3D>().Where(n=>n.Name.ToString().StartsWith("Roof",StringComparison.Ordinal)))
            HidePresentationNode(member);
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
        BuildBabaiOuthouse(core,new(-19.25f,0,-9.3f));
        RegisterAddressInheritedBuilding(shed,"act1/babai-storage-barn","ADR-BABAI","shed");
        RegisterAddressInheritedBuilding(core.GetNode<Node3D>("BabaiMoonOuthouse"),"act1/babai-moon-outhouse","ADR-BABAI","outhouse");
        SetMeta("babaiStorageBuilt",true);
    }

    private static void FitStorageGables(Node3D shed, StaticBody3D body, float pitch, float slopeLength)
    {
        // The underside of each pitched sheet bears on the same pair of
        // plates. Both gables close against those plates and the ridge.
        const float span = 5.10f, wallTop = 2.65f;
        var ridge = 3.50f - .065f / Mathf.Cos(pitch);
        var rise = span * .5f * Mathf.Tan(pitch);
        var bed = ridge - rise;
        var infill = new PrismMesh { Size = new(span, rise, .095f), LeftToRight = .5f };
        var shape = infill.CreateConvexShape();
        var boards = PainterlyMaterialLibrary.ForColor("8a755b", "wood_fence_vertical");
        using var joinery = new SurfaceTool();
        joinery.Begin(Mesh.PrimitiveType.Triangles);
        void Member(Vector3 centre, Vector3 size, float angle = 0f)
        {
            var axes = new Basis(Vector3.Back, angle) * Basis.FromScale(size);
            TimberHomeStyle.AppendChamferedBox(joinery, new(axes, centre), .004f);
        }
        foreach (var side in new[] { -1f, 1f })
        {
            var end = new Vector3(0, bed + rise * .5f, side * 2.20f);
            RuralPropGeometry.Part(shed, "BoardedGable" + side, infill, end, boards);
            body.AddChild(new CollisionShape3D { Name = "GableContact" + side, Shape = shape, Position = end });
            var height = bed - wallTop + .015f;
            var centre = (wallTop + bed) * .5f;
            Member(new(0, centre, side * 2.2f), new(span, height, .14f));
            Member(new(side * 2.5f, centre, 0), new(.14f, height, 4.28f));
            Member(new(side * 2.68f, 2.72f, 0), new(.077f, .155f, 4.79f));
            foreach (var direction in new[] { -1f, 1f })
            {
                Member(new(direction * 1.35f, 3.09f, side * 2.395f), new(slopeLength, .148f, .066f), -direction * pitch);
                Member(new(direction * 2.50f, 1.368f, side * 2.222f), new(.154f, 2.59f, .11f));
            }
        }
        // The workshop at the rear retains the operable window and its
        // interactive glass. Case the existing aperture without covering it.
        foreach (var side in new[] { -1f, 1f })
            Member(new(side * .70f, 1.49f, -2.265f), new(.09f, 1.05f, .064f));
        Member(new(0, 1.036f, -2.294f), new(1.59f, .075f, .16f));
        Member(new(0, 1.955f, -2.275f), new(1.59f, .09f, .11f));
        // Two rails and a diagonal on the open door, on the outside of
        // the passage. No boards or leaf contacts across the centre aisle.
        foreach (var y in new[] { .37f, 2.12f })
            Member(new(-.94f, y, 2.65f), new(.045f, .119f, .75f));
        var across = new Vector3(0f, 1.66f, .63f);
        var basis = new Basis(Vector3.Right, Mathf.Atan2(across.Z, across.Y));
        TimberHomeStyle.AppendChamferedBox(joinery, new(basis * Basis.FromScale(new(.042f, across.Length(), .103f)),
            new(-.94f, 1.245f, 2.65f)), .004f);
        joinery.Index();
        RuralPropGeometry.Part(shed, "LappedStorageJoinery", joinery.Commit(), Vector3.Zero,
            PainterlyMaterialLibrary.ForColor("71583f", "wood_fence_rail"));
    }

    private void TidyBanyaYardAndBuriedAxe(Node3D core, CarryCoordinator carry)
    {
        // Keep the entire tool discovery at the woodpile end, clear of the
        // stairs; the carried item, handle and bank share the final location.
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

    private static void BuildBabaiOuthouse(Node3D core,Vector3 at)
    {
        at.Y=AgentBAct1HeightField.CollisionGround(at.X,at.Z);
        var root=new Node3D {Name="BabaiMoonOuthouse",Position=at,RotationDegrees=new(0,90,0)};core.AddChild(root);
        var body=new StaticBody3D {Name="WoodenShell",CollisionLayer=2,CollisionMask=0};root.AddChild(body);
        void Box(string name,Vector3 size,Vector3 p,string colour="9c8565")
        {
            var material = name switch { "Roof" => "roof_metal", "DoorHandle" => "iron", _ => "wood_fence_vertical" };
            RuralPropGeometry.Block(root,name,size,p,PainterlyMaterialLibrary.ForColor(colour,material),.004f);
            body.AddChild(new CollisionShape3D {Position=p,Shape=new BoxShape3D{Size=size}});
        }
        Box("Floor",new(1.40f,.11f,1.5f),new(0,.055f,0));
        Box("Back",new(1.4f,2.18f,.07f),new(0,1.16f,-.75f));
        foreach(var sign in new[]{-1f,1f})Box("Side"+sign,new(.07f,2.18f,1.5f),new(sign*.70f,1.16f,0));
        Box("Roof",new(1.65f,.10f,1.8f),new(0,2.31f,0),"606456");
        if (VillageSeason.Winter)
            RuralPropGeometry.Block(root,"SnowRoof",new(1.62f,.045f,1.76f),new(0,2.38f,0),
                PainterlyMaterialLibrary.ForColor("eaf0f4","snow_roof"),.008f);
        const float width = 1.25f, height = 2.12f;
        RuralPropGeometry.Part(root, "MoonCutTimberDoor", OuthouseDoor(width, height), Vector3.Zero,
            PainterlyMaterialLibrary.ForColor("aa9371", "wood_fence_vertical"));
        body.AddChild(new CollisionShape3D {Shape=new BoxShape3D {Size=new(width,height,.06f)},Position=new(0,height*.5f+.13f,.77f)});
        Box("DoorHandle",new(.045f,.15f,.045f),new(.46f,1.1f,.82f),"59584e");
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
        Plank(-width * .5f, -patch, baseY, baseY + height);
        Plank(patch, width * .5f, baseY, baseY + height);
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
