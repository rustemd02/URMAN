using Godot;
using System.IO;
using System.Security.Cryptography;

namespace Urman.Godot;

/// <summary>
/// Local derived asset for the walk from the stop to the house. Capture after
/// relocation, terrain cuts, contacts and the first physics projection. Only
/// built-in geometry, shapes and fixed labels go to disk. Never pack the running
/// tree, scripts, an NPC, the RuntimeBridge, a delegate or a player's save.
/// </summary>
internal static class WinterStreetCache
{
    internal static string ScenePath => $"res://.godot/winter-street-{VillageSeason.Light}-{DisplayServer.GetName()}.scn";
    internal const float WalkRadius = 17f;
    private static readonly Vector3 Centre = new(-3, 0, 4);
    private static readonly Aabb Near = new(Centre - Vector3.One * 24, Vector3.One * 48);
    private static readonly Aabb Mid = new(Centre - Vector3.One * 42, Vector3.One * 84);
    private static readonly Aabb Bounds = new(Centre - Vector3.One * 88, Vector3.One * 176);
    private static readonly Aabb ContactBounds = new(Centre - Vector3.One * 23, Vector3.One * 46);
    private static string PathOnDisk => ProjectSettings.GlobalizePath(ScenePath);
    private static string Revision => OS.GetEnvironment("URMAN_STREET_REVISION") + "-" +
        typeof(Main).Module.ModuleVersionId.ToString("N") + "-" + DisplayServer.GetName() + "-" + VillageSeason.Light;

    internal static bool Enabled => OS.HasFeature("macos") && OS.HasFeature("editor")
        && VillageSeason.Winter && OS.GetEnvironment("URMAN_PROTECTED_RUN") == "1"
        && OS.GetEnvironment("URMAN_STREET_REVISION").Length == 64
        && OS.GetEnvironment("URMAN_FORCE_REFRESH") != "1";

    internal static bool Outside(Vector3 point) =>
        new Vector2(point.X - Centre.X, point.Z - Centre.Z).LengthSquared() >= WalkRadius * WalkRadius;

    private static string Fingerprint(string path)
    {
        using var stream = File.OpenRead(path);
        return Revision + " " + Convert.ToHexString(SHA256.HashData(stream));
    }

    internal static bool Current()
    {
        try
        {
            var path = PathOnDisk;
            if (!File.Exists(path) || !File.Exists(path + ".key")) return false;
            var key = File.ReadAllText(path + ".key");
            return key.StartsWith(Revision + " ", StringComparison.Ordinal) && key == Fingerprint(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static void Write(Act1ConnectedWorld world)
    {
        if (!Enabled || world.ActiveZoneId != "village_day") return;
        var start = Time.GetTicksMsec();
        var street = new Node3D { Name = "WinterStreet" };
        var temporary = "res://.godot/winter-street-" + OS.GetProcessId() + ".scn";
        var file = ProjectSettings.GlobalizePath(temporary);
        try
        {
            var solids = new Dictionary<(uint Layer, uint Mask, string Owner), StaticBody3D>();
            Capture(world, street, solids);
            if (world.VehicleFleet is { } fleet)
                street.SetMeta("parking", fleet.Vehicles.Select(vehicle => vehicle.GlobalPosition).ToArray());
            if (!street.HasNode("HouseLeaf") || !street.HasNode("Well") || solids.Count == 0)
                throw new InvalidDataException("Missing house entrance or ground.");
            PainterlyMaterialLibrary.WithoutSnowTrampleForExport(() =>
            {
                using var scene = new PackedScene();
                if (scene.Pack(street) != Error.Ok || ResourceSaver.Save(scene, temporary) != Error.Ok)
                    throw new IOException("Unable to pack street geometry.");
            });
            File.WriteAllText(file + ".key", Fingerprint(file));
            File.Move(file, PathOnDisk, true);
            File.Move(file + ".key", PathOnDisk + ".key", true);
            GD.Print($"winter-street-written|objects={street.GetChildCount()}|bytes={new FileInfo(PathOnDisk).Length}|msec={Time.GetTicksMsec()-start}");
        }
        catch (Exception error) { GD.PushWarning($"Winter street cache unavailable: {error.Message}"); }
        finally
        {
            street.Free();
            try { File.Delete(file); File.Delete(file + ".key"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static bool InView(GeometryInstance3D geometry)
    {
        var box = geometry.GlobalTransform * geometry.GetAabb();
        if (box.Intersects(Near)) return true;
        // Keep the skyline, tree belts and neighbouring houses. Small props
        // inside distant rooms do not need to be resident on the street.
        var extent = box.GetLongestAxisSize();
        return (extent >= 1.5f && box.Intersects(Mid)) || (extent >= 5f && box.Intersects(Bounds));
    }

    private static bool TouchesStreet(CollisionShape3D hull, Shape3D shape)
    {
        if (shape is WorldBoundaryShape3D or HeightMapShape3D) return true;
        if (shape is ConcavePolygonShape3D soup)
        {
            var inverse = hull.GlobalTransform.AffineInverse() * ContactBounds;
            var faces = soup.GetFaces();
            for (var i = 0; i + 2 < faces.Length; i += 3)
                if (new Aabb(faces[i], Vector3.Zero).Expand(faces[i+1]).Expand(faces[i+2]).Intersects(inverse))
                    return true;
            return false;
        }
        return ContactBounds.HasPoint(hull.GlobalPosition)
            || (hull.GlobalTransform * shape.GetDebugMesh().GetAabb()).Intersects(ContactBounds);
    }

    private static void Capture(Node node, Node3D root, Dictionary<(uint, uint, string), StaticBody3D> solids)
    {
        if (node.IsQueuedForDeletion() || node is InteractionTarget or CharacterBody3D
            || node.Name.ToString() is "DiscoveryArrivalBench" or "DiscoveryArrivalWellDetail"
                or "DiscoveryMainStreetSign" or "ArrivalDiscoveryCollision" or "ArrivalBusStop"
                or "Act1NpcPresentation" or "AgentBWindStreaks" or "Npc_rinat") return;

        // The landmark remains an anchor even when its visible planks have
        // been folded into a MultiMesh outside the original subtree.
        if (node is Node3D well && node.Name == "MainStreetArrivalAuthoredWell")
        {
            var landmark = new Node3D { Name = "Well", Transform = well.GlobalTransform };
            root.AddChild(landmark);
            landmark.Owner = root;
        }
        if (node is CollisionShape3D { Disabled: false, Shape: { } shape } hull
            && node.GetParent() is PhysicsBody3D { CollisionLayer: > 0 } owner
            && TouchesStreet(hull, shape))
        {
            var key = (owner.CollisionLayer, owner.CollisionMask, Owner: owner.GetMeta("collisionOwner", "").AsString());
            if (!solids.TryGetValue(key, out var body))
            {
                body = new StaticBody3D { CollisionLayer = key.CollisionLayer, CollisionMask = key.CollisionMask };
                if (key.Owner.Length != 0) body.SetMeta("collisionOwner", key.Owner);
                root.AddChild(body);
                body.Owner = root;
                solids.Add(key, body);
            }
            var copy = new CollisionShape3D { Shape = shape, Transform = hull.GlobalTransform };
            body.AddChild(copy);
            copy.Owner = root;
        }
        // Store every mount, not the selection lit around the camera during export.
        // Continue traversing the row for its fixture and halo geometry.
        else if (node is Act1ConnectedWorld.LanternRow row && row.IsVisibleInTree())
            root.SetMeta(Act1ConnectedWorld.LanternRow.CacheKey, row.WorldPositions());
        else if (node is OmniLight3D lamp && lamp.GetParent() is not Act1ConnectedWorld.LanternRow
            && Near.HasPoint(lamp.GlobalPosition)
            && lamp.IsVisibleInTree() && lamp.GetChildCount() == 0 && lamp.GetScript().AsGodotObject() is null)
        {
            var light = (OmniLight3D)lamp.Duplicate(0);
            light.Transform = lamp.GlobalTransform;
            root.AddChild(light);
            light.Owner = root;
        }
        else if (node is GeometryInstance3D geometry && geometry.IsVisibleInTree() && InView(geometry))
        {
            var copy = CopyGeometry(geometry);
            if (copy is not null)
            {
                copy.Transform = geometry.GlobalTransform;
                copy.CastShadow = geometry.CastShadow;
                copy.Layers = geometry.Layers;
                copy.MaterialOverride = geometry.MaterialOverride;
                copy.MaterialOverlay = geometry.MaterialOverlay;
                copy.Transparency = geometry.Transparency;
                copy.LodBias = geometry.LodBias;
                copy.ExtraCullMargin = geometry.ExtraCullMargin;
                copy.VisibilityRangeBegin = geometry.VisibilityRangeBegin;
                copy.VisibilityRangeEnd = geometry.VisibilityRangeEnd;
                copy.VisibilityRangeBeginMargin = geometry.VisibilityRangeBeginMargin;
                copy.VisibilityRangeEndMargin = geometry.VisibilityRangeEndMargin;
                copy.VisibilityRangeFadeMode = geometry.VisibilityRangeFadeMode;
                if (geometry.Name == "HeroHouse_StreetDoorClosed_LOD0"
                    && geometry.GetPath().ToString().Contains("/BabaiApproachDwellingFacade/"))
                    copy.Name = "HouseLeaf";
                if (geometry.GetMeta("supportOwner", "").AsString() == "AgentB_TerrainCollision")
                {
                    copy.Name = geometry.Name;
                    copy.SetMeta("supportOwner", "AgentB_TerrainCollision");
                }
                root.AddChild(copy);
                copy.Owner = root;
            }
        }
        foreach (var child in node.GetChildren()) Capture(child, root, solids);
    }

    private static GeometryInstance3D? CopyGeometry(GeometryInstance3D source)
    {
        switch (source)
        {
            case MeshInstance3D { Mesh: { } mesh } instance:
                var copy = new MeshInstance3D { Mesh = mesh };
                for (int i = 0; i < instance.GetSurfaceOverrideMaterialCount(); ++i)
                    if (instance.GetSurfaceOverrideMaterial(i) is { } material)
                        copy.SetSurfaceOverrideMaterial(i, material);
                return copy;
            case MultiMeshInstance3D { Multimesh: { } batch }:
                return new MultiMeshInstance3D { Multimesh = batch };
            case Label3D label when label.GetChildCount() == 0 && label.GetScript().AsGodotObject() is null:
                return label.Duplicate(0) as Label3D;
            default: return null;
        }
    }
}
