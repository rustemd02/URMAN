using System.Collections.Generic;
using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private const string CanteenTextureDirectory = "res://assets/babai_evening/";
    private const string CanteenScenePath = CanteenTextureDirectory + "canteen.tscn";
    private static readonly string[] CanteenTextureNames =
    [
        "enamel", "civic", "brick", "tea_house", "tea_set", "booth", "family", "trays",
        "tulips", "pvc_height", "breakfast", "condensation", "food", "drape_left", "drape_right",
        "stockpots", "stores", "lunch", "fascia", "painted", "cards"
    ];

    private List<Texture2D>? _canteenPrefetchedTextures;

    private IEnumerable<string> MissingCanteenTextures()
    {
        if (!DeferBuildOnReady || ResourceLoader.HasCached(CanteenScenePath)
            || ResourceLoader.HasCached(CanteenTextureDirectory + "canteen.gd")) yield break;
        foreach (var name in CanteenTextureNames)
        {
            var path = CanteenTextureDirectory + name + ".png";
            if (!ResourceLoader.HasCached(path) && ResourceLoader.Exists(path)) yield return path;
        }
    }

    internal async Task PrefetchCanteenTexturesAsync()
    {
        var prefetched = _canteenPrefetchedTextures = new List<Texture2D>(CanteenTextureNames.Length);
        bool Current() => ReferenceEquals(prefetched, _canteenPrefetchedTextures)
            && IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion();
        try
        {
            foreach (var path in MissingCanteenTextures())
            {
                if (!Current()) return;
                if (await Main.PreloadVillageResourceAsync(path, GetTree(), Current) is Texture2D texture
                    && Current())
                    prefetched.Add(texture);
            }
        }
        catch (Exception error)
        {
            if (Current()) GD.PushWarning($"Canteen texture prefetch failed: {error.Message}");
        }
    }

    private void BuildCanteen()
    {
        foreach (var job in BuildCanteenJobs()) job();
    }

    private IEnumerable<Action> BuildCanteenJobs()
    {
        // Transfer ownership to the scene load and stop any outstanding prefetch.
        var textures = _canteenPrefetchedTextures ?? new List<Texture2D>();
        _canteenPrefetchedTextures = null;
        var core = GetNode<Node3D>("Act1CoreWorldGreybox");
        Node3D? room = null;
        Vector3[] faces = [];
        var faceCursor = 0;
        var keptVertices = 0;
        var toRoom = Transform3D.Identity;
        (float Minimum, float Maximum, double Area, int Triangles) site = default;
        (float Minimum, float Maximum, double Area, int Triangles) porch = default;
        (float Minimum, float Maximum, double Area, int Triangles) ramp = default;

        void FilterTerrainBatch()
        {
            const int trianglesPerJob = 4096;
            var end = System.Math.Min(faces.Length, faceCursor + trianglesPerJob * 3);
            for (; faceCursor < end; faceCursor += 3)
            {
                var a = toRoom * faces[faceCursor];
                var b = toRoom * faces[faceCursor + 1];
                var c = toRoom * faces[faceCursor + 2];
                var min = a.Min(b).Min(c);
                var max = a.Max(b).Max(c);
                if (min.X > 5.2f || max.X < -5.2f || min.Z > 12.11f || max.Z < -2.6f) continue;
                faces[keptVertices++] = a;
                faces[keptVertices++] = b;
                faces[keptVertices++] = c;
            }
        }

        try
        {
            PackedScene packed = null!;
            // The scene declares only canteen.gd. Its nested preloads resolve
            // these textures in one cold load, even before Instantiate.
            foreach (var path in MissingCanteenTextures())
                yield return () =>
                {
                    if (ResourceLoader.Load<Texture2D>(path) is { } texture) textures.Add(texture);
                };
            yield return () =>
            {
                packed = ResourceLoader.Load<PackedScene>(CanteenScenePath)
                    ?? throw new System.InvalidOperationException("Missing canteen scene.");
                textures.Clear();
            };
            yield return () =>
            {
                room = packed.Instantiate<Node3D>()
                    ?? throw new System.InvalidOperationException("Canteen scene did not instantiate.");
                if (!room.HasMethod("begin_staged_build"))
                    throw new InvalidOperationException("The canteen scene could not load its construction script.");
                room.Name = "Ashkhana";
                // Face the east lane. The original origin is at the counter, 2.5 m
                // behind the centre of the room. Sample the finished terrain like Milash.
                room.Position = new(39.30f, 0, 54.20f);
                room.RotationDegrees = new(0, -90, 0);
                room.Call("begin_staged_build");
                core.AddChild(room);
            };
            yield return () =>
            {
                var terrain = core.GetNode<CollisionShape3D>("AgentBExteriorWorld/AgentB_TerrainCollision/AgentB_TerrainFaces");
                var canteen = room ?? throw new System.InvalidOperationException("Canteen was not instantiated.");
                toRoom = (core.GlobalTransform * canteen.Transform).AffineInverse() * terrain.GlobalTransform;
                faces = ((ConcavePolygonShape3D)terrain.Shape).GetFaces();
                faceCursor = 0;
            };
            while (faceCursor < faces.Length) yield return FilterTerrainBatch;
            yield return () => System.Array.Resize(ref faces, keptVertices);
            yield return () => site = MosqueTerrainBounds(faces, new(-5.2f, 0, -2.6f), new(5.2f, 0, 7.6f));
            yield return () => porch = MosqueTerrainBounds(faces, new(-1.98f, 0, 7.56f), new(1.98f, 0, 9.12f));
            yield return () => ramp = MosqueTerrainBounds(faces, new(-1.2f, 0, 9.11f), new(1.2f, 0, 12.11f));
            yield return () =>
            {
                var canteen = room ?? throw new System.InvalidOperationException("Canteen was not instantiated.");
                var toe = ramp.Maximum + .023f;
                var level = Mathf.Max(site.Maximum, Mathf.Max(porch.Maximum, ramp.Maximum)) + .07f;
                canteen.Position += Vector3.Up * level;
                canteen.Set("plinth_depth", level - Mathf.Min(site.Minimum, porch.Minimum) + .08f);
                canteen.Set("ramp_drop", level - toe);
            };

            var stagedRoom = room ?? throw new System.InvalidOperationException("Canteen was not instantiated.");
            foreach (var job in BuildCanteenSceneJobs(stagedRoom)) yield return job;

            var finishedRoom = room ?? throw new System.InvalidOperationException("Canteen was not instantiated.");
            var finishedToe = ramp.Maximum + .023f;
            var finishedLevel = Mathf.Max(site.Maximum, Mathf.Max(porch.Maximum, ramp.Maximum)) + .07f;
            foreach (var job in BuildCanteenApronJobs(finishedRoom, faces, finishedLevel, finishedToe)) yield return job;
            yield return () =>
            {
                SquareWeatherShelter(finishedRoom, new(0, 1.72f, 2.50f), new(5.2f, 1.72f, 5.1f));
                SquareWeatherShelter(finishedRoom, new(0, 1.48f, 8.32f), new(1.72f, 1.48f, .76f));
                SuppressSquareFoliage(finishedRoom, 5.55f, 3f, 8f);
            };
            yield return () =>
            {
                var entry = new Node3D { Name = "EntranceApproach", Position = new(0, 0, 10.1f) };
                finishedRoom.AddChild(entry);
                SuppressSquareFoliage(entry, 1.98f, 2.6f, 2.4f);
                ClipSnowInside(finishedRoom, new(0, 1.5f, 2.50f), new(5.22f, 2f, 5.12f));
                ClipSnowInside(entry, Vector3.Zero, new(1.98f, .8f, 2.6f));
                finishedRoom.Call("finish_staged_build");
            };
        }
        finally
        {
            // The owning staged world handles an attached canteen on cancellation.
            if (room is not null && GodotObject.IsInstanceValid(room) && room.GetParent() is null)
                room.Free();
        }
    }

    private static IEnumerable<Action> BuildCanteenSceneJobs(Node3D room)
    {
        yield return () => room.Call("staged_begin_geometry");
        var geometrySteps = room.Call("staged_geometry_step_count").AsInt32();
        for (var index = 0; index < geometrySteps; index++)
        {
            var step = index;
            yield return () => room.Call("staged_geometry_step", step);
        }
        yield return () => room.Call("staged_begin_publish");
        var publishSteps = room.Call("staged_publish_step_count").AsInt32();
        for (var index = 0; index < publishSteps; index++)
        {
            var step = index;
            yield return () => room.Call("staged_publish_step", step);
        }
        yield return () => room.Call("staged_finish_publish");
        yield return () => room.Call("staged_add_interior");

        var interior = room.GetNode<Node3D>("CafeInterior");
        var interiorSteps = interior.Call("staged_build_step_count").AsInt32();
        for (var index = 0; index < interiorSteps; index++)
        {
            var step = index;
            if (step is 2 or 4)
            {
                var more = true;
                while (more) yield return () => more = interior.Call("staged_build_step", step).AsBool();
            }
            else yield return () => interior.Call("staged_build_step", step);
        }

        yield return () => room.Call("staged_add_serving");
        var serving = room.GetNode<Node3D>("LunchService");
        var servingSteps = serving.Call("staged_build_step_count").AsInt32();
        for (var index = 0; index < servingSteps; index++)
        {
            var step = index;
            yield return () => serving.Call("staged_build_step", step);
        }
        yield return () => serving.Call("staged_begin_flush");
        var servingFlushSteps = serving.Call("staged_flush_step_count").AsInt32();
        for (var index = 0; index < servingFlushSteps; index++)
        {
            var step = index;
            yield return () => serving.Call("staged_flush_step", step);
        }
        yield return () => serving.Call("staged_finish_build");
    }

    private static IEnumerable<Action> BuildCanteenApronJobs(Node3D room, Vector3[] faces, float level, float toe)
    {
        const float half = 1.20f, start = 11.31f, end = 12.11f, skin = .019f;
        static float Blend(Vector3 p) => Mathf.Clamp((p.Z - start) / (end - start), 0f, 1f);
        Vector3 Finish(Vector3 p) => new(p.X, Mathf.Lerp(toe, p.Y + skin, Blend(p)) - level, p.Z);
        using var stone = new SurfaceTool();
        stone.Begin(Mesh.PrimitiveType.Triangles);
        var top = new List<Vector3>();
        var cursor = 0;
        void BuildBatch()
        {
            var endAt = System.Math.Min(faces.Length, cursor + 4096 * 3);
            for (; cursor < endAt; cursor += 3)
            {
                var a = faces[cursor]; var b = faces[cursor + 1]; var c = faces[cursor + 2];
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
        }

        while (cursor < faces.Length) yield return BuildBatch;
        yield return () =>
        {
            room.AddChild(new MeshInstance3D { Name = "EntranceApron", Mesh = stone.Commit(),
                MaterialOverride = RuralPropMaterials.Surface("concrete", "908f8a") });
            for (var i = 0; i < top.Count; i++) top[i] -= Vector3.Up * (skin * Blend(top[i]));
            var shape = new ConcavePolygonShape3D();
            shape.SetFaces(top.ToArray());
            room.GetNode<StaticBody3D>("DiningRoomCollision").AddChild(
                new CollisionShape3D { Name = "EntranceApronContact", Shape = shape });
        };
    }

    // At the last post the whole width meets the straight ramp. At the lane
    // contact follows the ground exactly, with the same 19 mm skin as LaneBatch.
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
