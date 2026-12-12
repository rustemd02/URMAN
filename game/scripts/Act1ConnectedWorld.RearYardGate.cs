using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    /// <summary>
    /// The deliberate rear passage (R123/W5 composition fix, 2026-09-28):
    /// the authored Babai house volume and the west neighbour parcel sealed
    /// every old route to the rear field, orphaning the rear minaret-view
    /// discovery. The neighbour picket now stops short, and this gate dresses
    /// the opening on the yard's own visual language: two squared posts and
    /// a leaf held open inside the yard, clear of the route into the field.
    /// Presentation only; the passage's physical width comes from the
    /// shortened authored fence and its auto-retired trimesh collision.
    /// </summary>
    private void BuildRearYardGate(Node3D core)
    {
        RetireNeighborPicketRun(core);
        var presentation = new Node3D { Name = "RearYardGate" };
        presentation.SetMeta("babaiRelocated", true);
        presentation.SetMeta("placementOwner", nameof(Act1ConnectedWorld));
        presentation.SetMeta("presentationOnly", true);
        presentation.SetMeta("visualOnly", true);
        presentation.SetMeta("presentationOwner", nameof(Act1ConnectedWorld));
        presentation.SetMeta("visualZone", "BabaiEbiYard");
        presentation.SetMeta("interactionOwner", "none; always-open passage");
        presentation.SetMeta("runtimeStateOwner", "RuntimeBridge");
        presentation.SetMeta(
            "routePolicy",
            "always-open rear gate reconnects the yard to the rear field behind the house");
        core.AddChild(presentation);

        // Survey directly in the final street frame. The old diagonal
        // crossed the enlarged west wall. Take the rear boundary from the
        // lot and the return from the same room datum as the front door.
        const float line = BabaiRelocation.DoorX + BabaiRelocation.YardBack + .30f;
        const float west = BabaiRelocation.DoorZ + StyleBenchmarkInteriorFactory.DoorX - BabaiHousePlan.WallWest;
        Vector3 Station(float z) => GroundedYardPoint(new(line, 0, west + z));
        var end = Station(.41f);
        var latch = Station(.93f);
        var pivot = Station(2.42f);
        var far = Station(3.43f);
        using var paint = YardSurface();
        using var caps = YardSurface();
        using var oak = YardSurface();
        using var steel = YardSurface();
        foreach (var post in new[] { end, latch, pivot, far })
        {
            var bed = SupportBase(new(post.X, post.Z), Basis.Identity, .07f, .07f) - .035f;
            var top = post.Y + 1.18f;
            CivicMember(paint, post with { Y = (bed + top) * .5f }, new(.14f, top - bed, .14f), edge: .006f);
            CivicMember(caps, post + Vector3.Up * 1.20f, new(.18f, .055f, .18f), edge: .005f);
        }
        foreach (var (a, b) in new[] { (end, latch), (pivot, far) })
        {
            var beam = BeamBasis(a, b);
            foreach (var y in new[] { .27f, .84f })
                CivicMember(oak, (a + b) * .5f + Vector3.Up * y, new(.067f, .09f, a.DistanceTo(b) - .13f), beam, .004f);
            var count = Mathf.RoundToInt((b.Z - a.Z - .14f) / .16f);
            for (var k = 0; k < count; k++)
            {
                var station = a.Lerp(b, (.07f + (b.Z - a.Z - .14f) * (k + .5f) / count) / (b.Z - a.Z));
                station.X += .046f;
                var bottom = GroundedYardPoint(station).Y + .058f;
                var top = station.Y + 1.04f;
                CivicMember(oak, station with { Y = (top + bottom) * .5f }, new(.032f, top - bottom, .112f), edge: .004f);
            }
        }

        // Closed, the leaf runs along -Z between the jambs. It swings into
        // this yard (+X), never onto the neighbouring lot or across a wall.
        const float openAngle = -94f;
        var width = pivot.Z - latch.Z - .21f;
        var pin = pivot + new Vector3(.085f, 0, -.09f);
        pin.Y = YardLeafSweepGround(pin, width + .02f, 180f, openAngle) + .065f;
        var hinge = new Node3D { Name = "RearGateLeafHinge", Position = presentation.ToLocal(pin), RotationDegrees = new(0, 180, 0) };
        hinge.SetMeta("presentationOnly", true);
        presentation.AddChild(hinge);
        var leaf = new Node3D { Name = "RearGateLeaf", RotationDegrees = new(0, openAngle, 0) };
        hinge.AddChild(leaf);
        AddBoardedLeaf(leaf, "RearGateLeafBoard", new(.09f, 1.02f, width), new(0, .51f, width * .5f + .02f), "827052");
        DiscoveryCylinder(hinge, "RearGateLeafHingePin", .026f, .026f, .88f, new(0, .52f, 0), "42352b");
        foreach (var y in new[] { .224f, .816f })
            CivicMember(steel, pin + new Vector3(-.035f, y, .045f), new(.107f, .064f, .13f), edge: .005f);
        MountYardSurface(presentation, "RearGatePosts", paint, PainterlyMaterialLibrary.ForColor("52766e", "wood_painted_trim"));
        MountYardSurface(presentation, "RearGateCaps", caps, PainterlyMaterialLibrary.ForColor("d4c9ad", "wood_painted_trim"));
        MountYardSurface(presentation, "RearNeighborPicketWest", oak, PainterlyMaterialLibrary.ForColor("896f54", "wood_fence_vertical"));
        MountYardSurface(presentation, "RearGateIronwork", steel, PainterlyMaterialLibrary.ForColor("474d48", "iron"));
    }

    private static float YardLeafSweepGround(Vector3 pin, float reach, float closed, float turn)
    {
        // At build time only, clear both the toe and the belly of the leaf
        // throughout the swing. Contacts and interaction follow the same pin.
        var high = GroundedYardPoint(pin).Y;
        for (var sample = 0; sample <= 6; sample++)
        {
            var angle = Mathf.DegToRad(closed + turn * sample / 6f);
            var tip = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)) * reach;
            high = Math.Max(high, GroundedYardPoint(pin + tip * .5f).Y);
            high = Math.Max(high, GroundedYardPoint(pin + tip).Y);
        }
        return high;
    }

    // The authored picket component stays placed for the parcel's own book-
    // keeping, but its meshes and the RearBoundary_ trimesh collision built
    // from them are retired so the gate opening is truly walkable.
    private static void RetireNeighborPicketRun(Node3D core)
    {
        var fence = core.GetNodeOrNull<Node3D>(
            "Act1AuthoredExteriorKitPresentation/NeighborParcels/HouseExterior/WestSideParcel/HouseExteriorWestNeighborFence");
        if (fence is null)
        {
            throw new InvalidOperationException(
                "The rear neighbour picket fence is missing; the rear gate cannot replace its span.");
        }
        var retired = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mesh in FindDescendants<MeshInstance3D>(fence))
        {
            mesh.Visible = false;
            mesh.SetMeta("agentBPresentationSuppressed", true);
            mesh.SetMeta("suppressionReason", "RearYardGate replaces the picket run with an authored span plus the deliberate rear gate opening");
            retired.Add("RearBoundary_" + mesh.Name);
        }
        // The bypass collision body is parented to the connected world
        // itself, next to the zone roots - not under the greybox core.
        var bypass = core.GetParent()?.GetNodeOrNull<StaticBody3D>("village-main-road/Act1BypassCollision");
        var disabled = 0;
        if (bypass is { } bypassBody)
        {
            foreach (var shape in FindDescendants<CollisionShape3D>(bypassBody))
            {
                // Name match covers the west-neighbour run; a second picket
                // set comes from the approach dwelling boundary with the
                // same mesh names, so anything RearBoundary_* physically
                // standing inside the gate corridor goes too.
                var name = shape.Name.ToString();
                if (retired.Contains(name))
                {
                    // Removed outright: SetBypassCollisionEnabled re-enables
                    // every shape on zone updates, so a one-off Disabled flag
                    // would not survive the first logical-zone refresh.
                    shape.GetParent()?.RemoveChild(shape);
                    shape.QueueFree();
                    disabled++;
                }
            }
        }
        GD.Print($"act1-rear-gate: retired_meshes={retired.Count} disabled_shapes={disabled} bypass={(bypass is null ? "missing" : bypass.GetPath())}");
    }
}
