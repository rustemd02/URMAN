using System.Collections.Generic;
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
        // Keep only the triangles under the building and approach for all
        // measurements below. GetFaces returns a copy, not the live shape.
        var count = 0;
        for (var i = 0; i < faces.Length; i += 3)
        {
            var a = toRoom * faces[i]; var b = toRoom * faces[i + 1]; var c = toRoom * faces[i + 2];
            var min = a.Min(b).Min(c); var max = a.Max(b).Max(c);
            if (min.X > 5.2f || max.X < -5.2f || min.Z > 12.11f || max.Z < -2.6f) continue;
            faces[count++] = a; faces[count++] = b; faces[count++] = c;
        }
        System.Array.Resize(ref faces, count);
        var site = MosqueTerrainBounds(faces, new(-5.2f, 0, -2.6f), new(5.2f, 0, 7.6f));
        var porch = MosqueTerrainBounds(faces, new(-1.98f, 0, 7.56f), new(1.98f, 0, 9.12f));
        var ramp = MosqueTerrainBounds(faces, new(-1.2f, 0, 9.11f), new(1.2f, 0, 12.11f));
        var toe = ramp.Maximum + .023f;
        var level = Mathf.Max(site.Maximum, Mathf.Max(porch.Maximum, ramp.Maximum)) + .07f;
        room.Position += Vector3.Up * level;
        room.Set("plinth_depth", level - Mathf.Min(site.Minimum, porch.Minimum) + .08f);
        room.Set("ramp_drop", level - toe);
        core.AddChild(room);
        BuildCanteenApron(room, faces, level, toe);
        SquareWeatherShelter(room, new(0, 1.72f, 2.50f), new(5.2f, 1.72f, 5.1f));
        SquareWeatherShelter(room, new(0, 1.48f, 8.32f), new(1.72f, 1.48f, .76f));
        SuppressSquareFoliage(room, 5.55f, 3f, 8f);
        var entry = new Node3D { Name = "EntranceApproach", Position = new(0, 0, 10.1f) };
        room.AddChild(entry);
        SuppressSquareFoliage(entry, 1.98f, 2.6f, 2.4f);
        ClipSnowInside(room, new(0, 1.5f, 2.50f), new(5.22f, 2f, 5.12f));
        ClipSnowInside(entry, Vector3.Zero, new(1.98f, .8f, 2.6f));
    }

    // At the last post the whole width meets the straight ramp. At the lane
    // contact follows the ground exactly, with the same 19 mm skin as LaneBatch.
    private static void BuildCanteenApron(Node3D room, Vector3[] faces, float level, float toe)
    {
        const float half = 1.20f, start = 11.31f, end = 12.11f, skin = .019f;
        static float Blend(Vector3 p) => Mathf.Clamp((p.Z - start) / (end - start), 0f, 1f);
        Vector3 Finish(Vector3 p) => new(p.X, Mathf.Lerp(toe, p.Y + skin, Blend(p)) - level, p.Z);
        using var stone = new SurfaceTool();
        stone.Begin(Mesh.PrimitiveType.Triangles);
        var top = new List<Vector3>();
        for (var i = 0; i < faces.Length; i += 3)
        {
            var a = faces[i]; var b = faces[i + 1]; var c = faces[i + 2];
            var min = a.Min(b).Min(c); var max = a.Max(b).Max(c);
            if (min.X >= half || max.X <= -half || min.Z >= end || max.Z <= start) continue;
            var polygon = ClipFoundationTriangle([a, b, c], p => p.X + half);
            polygon = ClipFoundationTriangle(polygon, p => half - p.X);
            polygon = ClipFoundationTriangle(polygon, p => p.Z - start);
            polygon = ClipFoundationTriangle(polygon, p => end - p.Z);
            for (var j = 2; j < polygon.Count; j++)
            {
                var p = polygon[0]; var q = polygon[j - 1]; var r = polygon[j];
                if (Mathf.Abs((r - p).Cross(q - p).Y) < .0000001f) continue;
                AddCrossingTopTriangle(stone, Finish(p), Finish(q), Finish(r), top);
            }
            // Return the exposed edges into the soil. Only the top carries feet.
            for (var j = 0; j < polygon.Count; j++)
            {
                var p = polygon[j]; var q = polygon[(j + 1) % polygon.Count];
                var side = Mathf.IsEqualApprox(Mathf.Abs(p.X), half) && Mathf.IsEqualApprox(p.X, q.X);
                var front = Mathf.IsEqualApprox(p.Z, end) && Mathf.IsEqualApprox(q.Z, end);
                if ((!side && !front) || p.IsEqualApprox(q)) continue;
                var lowP = p - Vector3.Up * (level + .02f); var lowQ = q - Vector3.Up * (level + .02f);
                AddCrossingTopTriangle(stone, Finish(p), lowP, Finish(q));
                AddCrossingTopTriangle(stone, Finish(q), lowP, lowQ);
            }
        }
        room.AddChild(new MeshInstance3D { Name = "EntranceApron", Mesh = stone.Commit(),
            MaterialOverride = RuralPropMaterials.Surface("concrete", "908f8a") });
        for (var i = 0; i < top.Count; i++) top[i] -= Vector3.Up * (skin * Blend(top[i]));
        var shape = new ConcavePolygonShape3D();
        shape.SetFaces(top.ToArray());
        room.GetNode<StaticBody3D>("DiningRoomCollision").AddChild(
            new CollisionShape3D { Name = "EntranceApronContact", Shape = shape });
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
