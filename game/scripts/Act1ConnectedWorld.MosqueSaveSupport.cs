using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Older hall saves rested on timber beneath the visible rug. Only this
    // measured support change may lift those feet; arbitrary blocked saves
    // still follow RuntimeBridge's ordinary rejection and rollback path.
    internal bool TryResolveLegacyMosqueCarpetFeet(FirstPersonController player, out Vector3 destination)
    {
        destination = player.GlobalPosition;
        if (_mosqueRoom is null) return false;
        var local = _mosqueRoom.ToLocal(destination);
        string strip = local.Z <= 3f ? "" : local.X < -3.76f ? "Library" : "East";
        if (!FacilityExteriorActive || _mosqueRoom is null || !_mosqueRoom.IsVisibleInTree()
            || player.VehicleControlled
            || _mosqueRoom.GetNodeOrNull<StaticBody3D>("MosquePrayerCarpet" + strip + "Body") is not { } carpet
            || _mosqueRoom.GetNodeOrNull<StaticBody3D>("MosqueTimberFloor" + strip + "Body") is not { } timber
            || carpet.GetNodeOrNull<CollisionShape3D>("Contact") is not { Disabled: false, Shape: BoxShape3D carpetBox } carpetShape
            || timber.GetNodeOrNull<CollisionShape3D>("Contact") is not { Disabled: false, Shape: BoxShape3D timberBox } timberShape
            || (carpet.CollisionLayer & player.CollisionMask) == 0
            || (timber.CollisionLayer & player.CollisionMask) == 0)
            return false;

        var oldFeet = player.GlobalPosition;
        var onCarpet = carpetShape.ToLocal(oldFeet);
        var onTimber = timberShape.ToLocal(oldFeet);
        if (Math.Abs(onCarpet.X) > carpetBox.Size.X * .5f || Math.Abs(onCarpet.Z) > carpetBox.Size.Z * .5f
            || Math.Abs(onTimber.X) > timberBox.Size.X * .5f || Math.Abs(onTimber.Z) > timberBox.Size.Z * .5f
            || Math.Abs(onTimber.Y - timberBox.Size.Y * .5f) > .003f
            || carpetShape.GlobalBasis.Y.Normalized().Dot(Vector3.Up) < .9999f
            || timberShape.GlobalBasis.Y.Normalized().Dot(Vector3.Up) < .9999f)
            return false;

        var space = player.GetWorld3D().DirectSpaceState;
        var exclusions = new global::Godot.Collections.Array<Rid> { player.GetRid() };
        using var exclusionsOwner = (global::Godot.Collections.Array)exclusions;
        using var ray = PhysicsRayQueryParameters3D.Create(oldFeet + Vector3.Up * .05f,
            oldFeet - Vector3.Up * .05f, player.CollisionMask, exclusions);
        using var rugHit = space.IntersectRay(ray);
        if (rugHit.Count == 0 || rugHit["collider"].AsGodotObject() != carpet
            || rugHit["normal"].AsVector3().Dot(Vector3.Up) < .9999f)
            return false;
        // A 3 mm starting clearance clears the existing 2 mm query margin.
        // Ordinary gravity then settles onto this exact surface after loading.
        var candidate = new Vector3(oldFeet.X, rugHit["position"].AsVector3().Y + .003f, oldFeet.Z);
        var motion = candidate - oldFeet;
        if (motion.Y <= 0 || motion.Y > .020f) return false;
        var floorExclude = new global::Godot.Collections.Array<Rid> { player.GetRid(), carpet.GetRid() };
        using var floorExcludeOwner = (global::Godot.Collections.Array)floorExclude;
        ray.Exclude = floorExclude;
        using var floorHit = space.IntersectRay(ray);
        if (floorHit.Count == 0 || floorHit["collider"].AsGodotObject() != timber
            || Math.Abs(floorHit["position"].AsVector3().Y - oldFeet.Y) > .003f)
            return false;

        var capsule = player.GetNode<CollisionShape3D>("CollisionShape3D");
        var capsuleExclude = new global::Godot.Collections.Array<Rid> { player.GetRid(), carpet.GetRid(), timber.GetRid() };
        using var capsuleExcludeOwner = (global::Godot.Collections.Array)capsuleExclude;
        using var query = new PhysicsShapeQueryParameters3D
        {
            Shape = capsule.Shape,
            Transform = capsule.GlobalTransform,
            CollisionMask = player.CollisionMask,
            Exclude = capsuleExclude,
            Margin = .002f
        };
        // The two known supports may touch the old capsule. No other initial
        // overlap or obstruction anywhere along the small vertical sweep is allowed.
        var initialOverlap = space.IntersectShape(query, 1);
        using var initialOverlapOwner = (global::Godot.Collections.Array)initialOverlap;
        if (initialOverlap.Count != 0) return false;
        query.Motion = motion;
        var travel = space.CastMotion(query);
        if (travel.Length < 2 || travel[0] < .999999f || travel[1] < .999999f) return false;
        query.Motion = Vector3.Zero;
        query.Transform = new Transform3D(capsule.GlobalBasis, capsule.GlobalPosition + motion);
        query.Exclude = exclusions;
        var finalOverlap = space.IntersectShape(query, 1);
        using var finalOverlapOwner = (global::Godot.Collections.Array)finalOverlap;
        if (finalOverlap.Count != 0 || !player.CanCrouchAt(candidate)
            || (_carryCoordinator is not null && !_carryCoordinator.CanCarryThroughStep(motion, Vector3.Zero, Vector3.Zero)))
            return false;
        destination = candidate;
        return true;
    }
}
