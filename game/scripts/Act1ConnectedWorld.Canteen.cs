using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private void BuildCanteen()
    {
        var core = GetNode<Node3D>("Act1CoreWorldGreybox");
        var room = ResourceLoader.Load<PackedScene>("res://assets/babai_evening/canteen.tscn").Instantiate<Node3D>();
        room.Name = "Ashkhana";
        // Face the east lane. The original origin is at the counter, 2.5 m
        // behind the centre of the room. Sample the finished terrain like Milash.
        room.Position = new(39.30f, 0, 54.20f);
        room.RotationDegrees = new(0, -90, 0);
        var terrain = core.GetNode<CollisionShape3D>("AgentBExteriorWorld/AgentB_TerrainCollision/AgentB_TerrainFaces");
        var toRoom = (core.GlobalTransform * room.Transform).AffineInverse() * terrain.GlobalTransform;
        var faces = ((ConcavePolygonShape3D)terrain.Shape).GetFaces();
        for (var i = 0; i < faces.Length; i++) faces[i] = toRoom * faces[i];
        var site = MosqueTerrainBounds(faces, new(-5.2f, 0, -2.6f), new(5.2f, 0, 7.6f));
        var porch = MosqueTerrainBounds(faces, new(-1.98f, 0, 7.56f), new(1.98f, 0, 9.12f));
        var toe = MosqueTerrainBounds(faces, new(-1.2f, 0, 11.30f), new(1.2f, 0, 11.32f));
        var verge = MosqueTerrainBounds(faces, new(-1.2f, 0, 12.10f), new(1.2f, 0, 12.12f));
        var level = Mathf.Max(site.Maximum, Mathf.Max(porch.Maximum, toe.Maximum)) + .07f;
        room.Position += Vector3.Up * level;
        room.Set("plinth_depth", level - Mathf.Min(site.Minimum, porch.Minimum) + .08f);
        room.Set("ramp_drop", level - toe.Maximum);
        room.Set("apron_drop", level - verge.Minimum + .01f);
        core.AddChild(room);
        SquareWeatherShelter(room, new(0, 1.72f, 2.50f), new(5.2f, 1.72f, 5.1f));
        SquareWeatherShelter(room, new(0, 1.48f, 8.32f), new(1.72f, 1.48f, .76f));
        SuppressSquareFoliage(room, 5.55f, 3f, 8f);
        var entry = new Node3D { Name = "EntranceApproach", Position = new(0, 0, 10.1f) };
        room.AddChild(entry);
        SuppressSquareFoliage(entry, 1.98f, 2.6f, 2.4f);
        ClipSnowInside(room, new(0, 1.5f, 2.50f), new(5.22f, 2f, 5.12f));
        ClipSnowInside(entry, Vector3.Zero, new(1.98f, .8f, 2.6f));
    }

    // Only the former dining room, vestibule and inclined entry had these
    // support heights. Never move a pedestrian standing on the road below.
    internal bool TryResolveLegacyCanteenPose(FirstPersonController player, out PlayerTransform pose)
    {
        pose = player.CapturePortableTransform();
        if (ActiveZoneId != "village_day" || player.VehicleControlled
            || GetNodeOrNull<Node3D>("Act1CoreWorldGreybox/Ashkhana") is not { } room) return false;
        var feet = player.GlobalPosition;
        var local = new Vector3(-feet.X, 0, 32f - feet.Z);
        var x = Mathf.Abs(local.X);
        if (local.Z < -2.6f || local.Z > 12.45f || x > (local.Z <= 7.6f ? 5.2f : 1.975f))
            return false;
        if (local.Z > 9.11f)
        {
            const float slope = .77f / 3.34f;
            var oldHeight = -.37f + .06f * Mathf.Sqrt(1f + slope * slope) - (local.Z - 10.746f) * slope;
            if (Mathf.Abs(feet.Y - oldHeight) > .016f) return false;
            var t = (local.Z - 9.11f) / 3.34f;
            local.X *= 1.2f / 1.92f;
            local.Z = 9.11f + t * 2.2f;
            local.Y = -Mathf.Lerp(.005f, room.Get("ramp_drop").AsSingle(), t);
        }
        else
        {
            if (Mathf.Abs(feet.Y - .075f) > .004f) return false;
            local.Y = -.005f;
        }

        using var ray = PhysicsRayQueryParameters3D.Create(feet + Vector3.Up * .04f, feet - Vector3.Up * .06f,
            player.CollisionMask, new global::Godot.Collections.Array<Rid> { player.GetRid() });
        using var support = player.GetWorld3D().DirectSpaceState.IntersectRay(ray);
        if (support.Count != 0) return false;
        var target = room.ToGlobal(local + Vector3.Up * .008f);
        if (!player.CanCrouchAt(target)) return false;
        var rotation = pose.RotationDegrees;
        pose = new(new(target.X, target.Y, target.Z),
            new(rotation.X, Mathf.Wrap((float)rotation.Y + 90f, -180f, 180f), rotation.Z));
        return true;
    }
}
