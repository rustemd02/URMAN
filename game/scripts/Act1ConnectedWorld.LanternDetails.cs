using System;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private const string PorchPaintTinSlug = "babai-yard-porch-paint-tin";
    private const string EntryWallJointSlug = "babai-yard-entry-wall-joint";
    private const string NeedsLightTextId = "urman.chapter1:text/needs-light";

    // EX06.1/EX06.2/EX06.4: the two authored places the portable lantern
    // actually changes. Both details exist in the geometry and stay visible as
    // dark marks in daylight; the ordinary interaction only offers itself when
    // a lit lantern - carried or left standing on a support - reaches the
    // place. Reading them grants the existing knowledge/journal entry, so the
    // lamp stays a light rather than a scanner, and no second persistence owner
    // appears: the found state is the authored knowledge status.
    private void BuildAct1LanternDetails()
    {
        var village = _zoneInstances["village_day"] as StyleBenchmarkZone
            ?? throw new InvalidOperationException(
                "Connected Act I layout is missing the village_day interaction zone.");
        var core = GetNodeOrNull<Node3D>("Act1CoreWorldGreybox")
            ?? throw new InvalidOperationException(
                "Act I core world is missing its presentation root.");
        var shell = _babaiNewExterior
            ?? throw new InvalidOperationException("The lantern details need the finished Babai porch.");
        var landing = shell.GetNode<CollisionShape3D>("BabaiContinuousShellContacts/EntranceLandingContact");
        if (landing.Shape is not BoxShape3D deck)
            throw new InvalidOperationException("The porch paint tin needs the landing footprint.");

        var details = new Node3D { Name = "Ex06LanternDetails" };
        details.SetMeta("presentationOnly", true);
        details.SetMeta("visualOnly", true);
        details.SetMeta("collisionOwner", "none");
        details.SetMeta("evidenceRole", "authored light details; readable in the portable lantern's pool");
        details.SetMeta("runtimeStateOwner", "RuntimeBridge knowledge/discovery statuses");
        core.AddChild(details);

        // Keep the existing prop paths, in the same frame as the finished
        // door casing. Sample ground in world space after the yard has moved.
        details.GlobalTransform = shell.GlobalTransform;
        Vector3 BesideDeck(float offset, float inset) => details.ToLocal(GroundedYardPoint(
            landing.ToGlobal(new(deck.Size.X * .5f + offset, 0, deck.Size.Z * .5f - inset))));

        // The narrow strip under the right eave is clear of the steps, the
        // movable crate on the other side and the approach to the photograph.
        var tinAt = BesideDeck(.21f, .65f);
        DiscoveryCylinder(details, "PorchPaintTin", .087f, .081f, .094f,
            tinAt + Vector3.Up * .047f, "6f6c64");
        DiscoveryCylinder(details, "PorchPaintDrip", .077f, .077f, .004f,
            tinAt + Vector3.Up * .095f, "cfd2cb");
        AddVisualBox(details, "PorchTrimScrap", new(.15f, .026f, .05f),
            BesideDeck(.14f, .46f) + Vector3.Up * .013f, "d5cfc0", "painted", yawDegrees: -22f);
        var tinTarget = DiscoveryTarget(village, PorchPaintTinSlug,
            new(.38f, .34f, .48f),
            village.ToLocal(details.ToGlobal(tinAt + Vector3.Up * .15f)), journal: false);
        tinTarget.GlobalBasis = shell.GlobalBasis;
        GateOnLamp(tinTarget, "paint tin at the entrance step");

        // On the right door stile, the two ivory beads leave a flat 10 cm
        // strip. The scratch and the old plugs sit on the painted face of the
        // board (centre .166 m out from the wall, thickness .085 m).
        const float jointX = StyleBenchmarkInteriorFactory.DoorX + .755f;
        const float jointZ = BabaiHousePlan.WallFront + .166f + .085f * .5f;
        var joint = new Vector3(jointX, 1.08f, jointZ);
        AddVisualBox(details, "StreetWallScratch", new(.009f, .255f, .003f),
            joint + Vector3.Back * .001f, "534734", "wood", rollDegrees: 7f);
        AddVisualBox(details, "StreetWallScratchFoot", new(.049f, .009f, .003f),
            joint + new Vector3(.003f, -.11f, .0015f), "534734", "wood", rollDegrees: 12f);
        foreach (var (offset, suffix) in new[] { (-.026f, "Low"), (.026f, "High") })
            DiscoveryCylinder(details, $"StreetWallOldHole{suffix}", .011f, .011f, .004f,
                joint + new Vector3(offset, -.165f, .001f), "3a322b").RotationDegrees = new(90f, 0f, 0f);

        // Align the ray volume to the jamb so it cannot mask the door leaf.
        var jointTarget = DiscoveryTarget(village, EntryWallJointSlug, new(.22f, .54f, .19f),
            village.ToLocal(details.ToGlobal(joint + new Vector3(0f, -.02f, .09f))), journal: false);
        jointTarget.GlobalBasis = shell.GlobalBasis;
        GateOnLamp(jointTarget, "street wall scratch joint");
    }

    private void GateOnLamp(InteractionTarget target, string role)
    {
        _observationRayExclusions.Add(target.GetRid());
        target.SetMeta("lightGateRole", role);
        target.SetMeta("lightGateTextId", NeedsLightTextId);
        target.PresentationGate = () => PortableLight.IsLit(this, target.GlobalPosition, target);
    }
}
