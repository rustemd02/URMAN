using Godot;
using System.IO;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>
/// Local scenery baker, never mounted by either playable scene. In an isolated
/// editor build add [autoload] WinterLandmarks="*res://scenes/valley/WinterLandmarks.cs"
/// in override.cfg for one protected Act I winter dev-view run (village_day,
/// URMAN_WINTER_BAKE=1). Remove this override after the run. The ordinary
/// capture camera appears only after staged construction and terrain cuts.
/// Rebuild res://.godot/valley-*.scn when changing the source buildings.
/// </summary>
public partial class WinterLandmarks : Node
{
    private int _frames;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        SetProcess(OS.HasFeature("editor") && OS.GetEnvironment("URMAN_PROTECTED_RUN") == "1"
            && OS.GetEnvironment("URMAN_WINTER_BAKE") == "1");
    }

    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D()?.Name.ToString() != "DevViewCamera" || ++_frames < 3) return;
        SetProcess(false);
        try
        {
            if (GetTree().GetFirstNodeInGroup("act1_connected_world") is not Act1ConnectedWorld world
                || world.ActiveZoneId != "village_day" || !VillageSeason.Winter)
                throw new InvalidOperationException("The winter village has not finished loading.");
            Export(world);
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            GD.PushError($"Winter landmarks: {ex}");
            GetTree().Quit(1);
        }
    }

    private static void Export(Act1ConnectedWorld world)
    {
        var core = world.GetNode<Node3D>("Act1CoreWorldGreybox");
        var room = world.ZoneInstances["house_old_pc"];
        Bake("babai", room, room, core.GetNode<Node3D>("Act1AuthoredExteriorKitPresentation/BabaiApproachDwellingFacade"));
        foreach (var (id, name) in new[]
        {
            ("milash","WestReturnMidFacade"), ("mosque","VillageMosqueComplex"),
            ("school","OldSchool"), ("club","HouseOfCulture"), ("post","PostOffice"),
            ("office","SovkhozOffice"), ("police","FarBankPublic_police"),
            ("bakery","FarBankPublic_bakery"), ("dairy","FarBankPublic_dairy"),
            ("forestry","FarBankPublic_forestry"), ("bath","BabaiBathhouse"),
            ("council","EastStreetHorizonFacade")
        })
        {
            if (core.FindChild(name, true, false) is Node3D part) Bake(id, part, part);
            else GD.PushWarning($"Winter landmarks: missing {name}");
        }
        var clinic = world.ZoneInstances["fap_clinic"];
        var kit = core.GetNode<Node3D>("FapExterior/FapClinicAuthoredKitPresentation");
        Bake("fap", clinic, clinic, kit.GetNode<Node3D>("FapAuthoredFacade"),
            kit.GetNode<Node3D>("FapAuthoredEntryPorch"), kit.GetNode<Node3D>("FapAuthoredBench"));
        var plot = core.GetNode<Node3D>("ZiratMemoryField/ZiratRoadsideAuthoredKitPresentation");
        Bake("zirat", plot, plot.GetNode<Node3D>("ZiratAuthoredBoundaryFence"),
            plot.GetNode<Node3D>("ZiratAuthoredOpenGate"), plot.GetNode<Node3D>("ZiratAuthoredMarkerGroupLow"),
            plot.GetNode<Node3D>("ZiratAuthoredMarkerGroupFar"));
    }

    private static void Bake(string id, Node3D datum, params Node3D[] sources)
    {
        var basis = datum.GlobalBasis.Orthonormalized();
        var anchor = new Transform3D(basis, datum.GlobalPosition);
        if (id == "zirat")
        {
            var centre = (ZiratPlotLayout.NorthEastCorner + ZiratPlotLayout.SouthWestCorner) * .5f;
            anchor = datum.GlobalTransform * new Transform3D(new Basis(Vector3.Up, Mathf.Pi * .5f), centre);
        }
        var root = new Node3D { Name = "Landmark_" + id };
        try
        {
            var baker = new Snapshot(root, anchor.AffineInverse(), id);
            foreach (var src in sources) baker.Capture(src, Transform3D.Identity, true);
            baker.Finish();
            using var scene = new PackedScene();
            var path = "res://.godot/valley-" + id + ".scn";
            var staging = path.Replace(".scn", ".new.scn", StringComparison.Ordinal);
            if (scene.Pack(root) != Error.Ok || ResourceSaver.Save(scene, staging) != Error.Ok)
                throw new IOException("Cannot bake " + path);
            var file = ProjectSettings.GlobalizePath(path);
            File.Move(ProjectSettings.GlobalizePath(staging), file, true);
            GD.Print($"valley-baked {id} children={root.GetChildCount()} shapes={baker.Solid.GetChildCount()} bytes={new FileInfo(file).Length} bounds={baker.Bounds}");
        }
        finally { root.Free(); }
    }

    // The exported node graph only contains native geometry, contacts, fixed
    // lettering, and nearby lights. Never duplicate a running game subtree.
    private sealed class Snapshot(Node3D root, Transform3D toLocal, string id)
    {
        public readonly StaticBody3D Solid = new() { Name = "Contacts", CollisionLayer = 1, CollisionMask = 0 };
        public Aabb Bounds { get; private set; }
        private readonly Dictionary<(Mesh, Material?, float, GeometryInstance3D.ShadowCastingSetting),
            List<Transform3D>> _groups = new();
        private int _lights;
        private int _visible;

        private void Attach(Node3D child)
        {
            root.AddChild(child);
            child.Owner = root;
        }

        public void Capture(Node node, Transform3D offset, bool top = false)
        {
            if (node.IsQueuedForDeletion() || node is Area3D or InteractionTarget or CharacterBody3D or Skeleton3D or RigidBody3D) return;
            var name = node.Name.ToString();
            if (name is "HouseExitDoorPanel" or "HeroHouse_StreetDoorClosed_LOD0"
                or "FapFacade_DoorPanel_LOD0" or "CentralMosqueTrampledApproach"
                or "MosqueParcelFoliageFrame" or "CentralMosqueGradeFrame") return;
            // Keep the permanent architectural openings clear of detached
            // trigger-controlled hinged panels. Slide the shop leaves behind glass.
            if (name.EndsWith("Hinge", StringComparison.Ordinal) && node.GetChildren().Any(
                child => child is StaticBody3D && child.Name.ToString().EndsWith("LeafBody", StringComparison.Ordinal))) return;
            if (node is Node3D spatial)
            {
                if (!top && !spatial.Visible && node is not PhysicsBody3D and not CollisionShape3D) return;
                if (id == "milash" && name is "SlidingLeft" or "SlidingRight")
                {
                    var shift = (name == "SlidingLeft" ? -1.6425f : 1.6425f) - spatial.Position.X;
                    offset = offset.Translated(spatial.GetParent<Node3D>().GlobalBasis.X * shift);
                }
                if (id == "zirat" && (top || name.EndsWith("_LOD0", StringComparison.Ordinal)
                    && (name.Contains("_Marker_", StringComparison.Ordinal) || name.Contains("_Companion_", StringComparison.Ordinal))))
                {
                    var p = toLocal * spatial.GlobalPosition;
                    var centre = (ZiratPlotLayout.NorthEastCorner + ZiratPlotLayout.SouthWestCorner) * .5f;
                    var ground = AgentBAct1HeightField.CollisionGround(centre.X + p.Z, centre.Z - p.X);
                    offset = new Transform3D(Basis.Identity, Vector3.Down * (float)ground);
                }
                var pose = toLocal * offset * spatial.GlobalTransform;
                if (spatial is CollisionShape3D { Disabled: false, Shape: { } shape }
                    && node.GetParent() is PhysicsBody3D && shape is not HeightMapShape3D and not WorldBoundaryShape3D)
                {
                    if (Solid.GetParent() is null) Attach(Solid);
                    var copy = new CollisionShape3D { Shape = shape, Transform = pose };
                    Solid.AddChild(copy);
                    copy.Owner = root;
                }
                else if (spatial is OmniLight3D bulb && bulb.LightEnergy > 0 && _lights < 12)
                {
                    _lights++;
                    Attach(new OmniLight3D
                    {
                        Transform = pose, LightEnergy = Mathf.Min(bulb.LightEnergy, 2.4f),
                        OmniRange = Mathf.Min(bulb.OmniRange, 8), OmniAttenuation = bulb.OmniAttenuation,
                        LightColor = bulb.LightColor, ShadowEnabled = false,
                        DistanceFadeEnabled = true, DistanceFadeBegin = 16f, DistanceFadeLength = 12f
                    });
                }
                else if (spatial is GeometryInstance3D geo) Geometry(geo, pose);
            }
            foreach (var child in node.GetChildren()) Capture(child, offset);
        }

        private void Geometry(GeometryInstance3D geo, Transform3D pose)
        {
            if (geo is not (MeshInstance3D or MultiMeshInstance3D or Label3D)) return;
            var box = pose * geo.GetAabb();
            var size = box.GetLongestAxisSize();
            if (size <= .0001f) return;
            Bounds = _visible++ == 0 ? box : Bounds.Merge(box);
            float range = size switch { < .16f => 13, < .6f => 28, < 1.2f => 53, < 2.5f => 92, _ => 290 };
            var shadow = size < .32f ? GeometryInstance3D.ShadowCastingSetting.Off : geo.CastShadow;
            GeometryInstance3D copy;
            switch (geo)
            {
                case MeshInstance3D { Mesh: { } mesh } instance:
                    if (mesh.GetSurfaceCount() == 1 && geo.MaterialOverlay is null && geo.Transparency == 0
                        && instance.GetSurfaceOverrideMaterial(0) is null && pose.Basis.Determinant() > 0)
                    {
                        var key = (mesh, geo.MaterialOverride, range, shadow);
                        if (!_groups.TryGetValue(key, out var group)) _groups.Add(key, group = new());
                        group.Add(pose);
                        return;
                    }
                    var single = new MeshInstance3D { Mesh = mesh };
                    for (int i = 0; i < instance.GetSurfaceOverrideMaterialCount(); ++i)
                        if (instance.GetSurfaceOverrideMaterial(i) is { } material) single.SetSurfaceOverrideMaterial(i, material);
                    copy = single;
                    break;
                case MultiMeshInstance3D { Multimesh: { } multi }:
                    copy = new MultiMeshInstance3D { Multimesh = multi };
                    break;
                case Label3D label when label.GetChildCount() == 0 && label.GetScript().AsGodotObject() is null:
                    copy = (Label3D)label.Duplicate(0);
                    break;
                default: return;
            }
            copy.Transform = pose;
            copy.MaterialOverride = geo.MaterialOverride;
            copy.MaterialOverlay = geo.MaterialOverlay;
            copy.CastShadow = shadow;
            copy.VisibilityRangeEnd = range;
            copy.Transparency = geo.Transparency;
            Attach(copy);
        }

        public void Finish()
        {
            foreach (var ((mesh, material, range, shadow), transforms) in _groups)
            {
                if (transforms.Count < 4)
                {
                    foreach (var t in transforms) Attach(new MeshInstance3D
                    {
                        Mesh = mesh, MaterialOverride = material, Transform = t,
                        VisibilityRangeEnd = range, CastShadow = shadow
                    });
                    continue;
                }
                var group = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = mesh, InstanceCount = transforms.Count
                };
                for (int i = 0; i < transforms.Count; i++) group.SetInstanceTransform(i, transforms[i]);
                Attach(new MultiMeshInstance3D { Multimesh = group, MaterialOverride = material,
                    VisibilityRangeEnd = range, CastShadow = shadow });
            }
            if (Solid.GetParent() is null) Attach(Solid);
            if (_visible == 0) throw new InvalidDataException($"No visible geometry in {id}.");
        }
    }
}
