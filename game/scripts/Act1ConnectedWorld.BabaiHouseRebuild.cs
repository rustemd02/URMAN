using Godot;
using System.Collections.Generic;
using System.Linq;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private Node3D? _babaiNewExterior;

    private IEnumerable<Action> BuildBabaiRebuiltHouseJobs(Node3D facade)
    {
        var room = _zoneInstances["house_old_pc"];
        var weather = GetNode<AgentBAct1ExteriorLayer>("Act1CoreWorldGreybox/AgentBExteriorWorld");
        var terrain = weather.GetNode<Node3D>("AgentB_TerrainRoadKit");
        var terrainContacts = new Dictionary<string, List<CollisionShape3D>>(StringComparer.Ordinal);
        var shell = new Node3D { Name = "BabaiWide_Dwelling" };
        var roof = PainterlyMaterialLibrary.ForColor("596568", "roof_metal");
        yield return () =>
        {
            // Collect the road contacts while retiring the old collision.
            // No later overlay should have to walk the entire village again.
            RetireBabaiFacade(facade, terrain.GetPath().ToString() + "/", terrainContacts);
            facade.AddChild(shell);
            shell.GlobalTransform = room.GlobalTransform;
            shell.SetMeta("babaiRelocated", true);
            shell.SetMeta("assetSource", BabaiHousePlan.JoineryScene);
            shell.SetMeta("occupiedInterior", room.GetPath().ToString());
            _babaiNewExterior = shell;
            facade.SetMeta("rebuiltBabaiHouse", true);
        };
        yield return () => BuildBabaiNewExteriorGeometry(shell,
            PainterlyMaterialLibrary.ForColor("76543b", "wood_facade"), roof,
            PainterlyMaterialLibrary.ForColor("dce4ea", "snow_roof"));
        yield return () =>
        {
            BuildBabaiHouseFoundation(shell);
            _babaiHouseLamps.Clear();
            var joinery = DressBabaiLandmarkHouse(shell);
            BuildBabaiPorchNook(facade, shell, joinery);
            BuildBabaiClock(room);
            BuildBabaiRadio(room);
            BuildUpstairsReading(room);
            BuildBabaiLightSwitches(room);
        };
        yield return () => BuildBabaiTelevision(room);
        yield return () => BuildBabaiTea(room);
        yield return () => BuildBabaiTextiles(room, shell);
        yield return () => AttachBabaiHouseOccluder(shell, roof);
        yield return () =>
        {
            RegisterBabaiIndoorLights(room, shell);
            UpdateBabaiHouseLight(ActiveZoneId == "kara_urman_night");
            ShelterBabaiLoft(weather, shell);
        };
        yield return () => weather.ReconcileBuildingFoliage(shell);
        yield return () => ExcludeBabaiRebuiltTerrain(weather, shell, terrain, terrainContacts);
        yield return () => PublishBabaiHouseFootprint();
    }

    private void RetireBabaiFacade(Node3D facade, string terrainPrefix,
        Dictionary<string, List<CollisionShape3D>> terrainContacts)
    {
        // Keep the original closed door and stationary photo references. Only
        // their retired geometry is hidden; IDs and the entry datum stay put.
        var retiredPaths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var old in FindDescendants<MeshInstance3D>(facade))
        {
            if (old.Name == "HeroHouse_StreetDoorClosed_LOD0") continue;
            retiredPaths.Add(old.GetPath().ToString());
            old.Visible = false;
            old.SetMeta("heroWindowExteriorOriginalVisibility", false);
            old.SetMeta("babaiShellRetired", true);
        }
        foreach (var shape in FindDescendants<CollisionShape3D>(this))
        {
            var source = shape.HasMeta("authoredSourceMesh") ? shape.GetMeta("authoredSourceMesh").AsString() : null;
            if (source is not null && source.StartsWith(terrainPrefix, StringComparison.Ordinal))
            {
                if (!terrainContacts.TryGetValue(source, out var group)) terrainContacts.Add(source, group = new());
                group.Add(shape);
            }
            var oldSource = source is not null && retiredPaths.Contains(source);
            var rear = shape.HasMeta(HeroRearBoundaryOwnerMeta)
                && shape.GetMeta(HeroRearBoundaryOwnerMeta).AsString() == HeroHouseRecipe.EntityId;
            if (!oldSource && !rear) continue;
            shape.Disabled = true;
            shape.SetMeta("babaiShellRetired", true);
        }
    }

    private static void ShelterBabaiLoft(AgentBAct1ExteriorLayer weather, Node3D shell)
    {
        // Fit nested shelter bands inside the roof's slopes. A single wide,
        // tall box also cleared outdoor flakes above the smaller roof.
        var slope=(BabaiHousePlan.Ridge-BabaiHousePlan.Eave)/(BabaiHousePlan.Width*.5f);
        foreach(var (bottom,top) in new[]{(7.4f,8.4f),(8.4f,9f),(9f,9.5f)})
            weather.RegisterWeatherShelter(shell,
                new(BabaiHousePlan.CentreX,(bottom+top)*.5f,BabaiHousePlan.CentreZ),
                new((BabaiHousePlan.Ridge-top)/slope-.05f,(top-bottom)*.5f,BabaiHousePlan.Depth*.5f+.1f));
        weather.RegisterWeatherShelter(shell, new(StyleBenchmarkInteriorFactory.DoorX,1.22f,4.30f), new(1.40f,1.27f,.91f));
    }

    private static void AttachBabaiHouseOccluder(Node3D shell, Material roofMaterial)
    {
        var liningMaterial = PainterlyMaterialLibrary.ForColor("d5c9ae", "plaster_domestic", sheltered: true);
        var opaqueLining = IsOpaqueBabaiOccluderMaterial(liningMaterial);
        var opaqueRoof = IsOpaqueBabaiOccluderMaterial(roofMaterial);
        var points = new List<Vector3>();
        var acceptedSurfaces = 0;
        var shellFromWorld = shell.GlobalTransform.AffineInverse();
        foreach (var child in shell.GetChildren())
        {
            if (child is not MeshInstance3D { Visible: true, Mesh: { } mesh } source) continue;
            var name = source.Name.ToString();
            var lining = name.StartsWith("BabaiInnerLining", StringComparison.Ordinal);
            if (lining ? !opaqueLining : !opaqueRoof || name is not ("BabaiRoof-1" or "BabaiRoof1")) continue;
            if (mesh.GetSurfaceCount() != 1
                || !ReferenceEquals(source.GetActiveMaterial(0), lining ? liningMaterial : roofMaterial)) continue;

            var faces = mesh.GetFaces();
            if (faces.Length == 0 || faces.Length % 3 != 0) continue;
            var sourceToShell = shellFromWorld * source.GlobalTransform;
            foreach (var vertex in faces) points.Add(sourceToShell * vertex);
            acceptedSurfaces++;
        }

        var triangleCount = points.Count / 3;
        GD.Print($"act1-babai-occlusion|shell|surfaces={acceptedSurfaces}|triangles={triangleCount}");
        if (points.Count == 0) return;
        var occluder = new ArrayOccluder3D();
        occluder.SetArrays(points.ToArray(), Enumerable.Range(0, points.Count).ToArray());
        var instance = new OccluderInstance3D { Name = "BabaiContinuousShellOccluder", Occluder = occluder };
        instance.SetMeta("sourceGeometry", "exact pierced interior lining planes and two solid roof sheets");
        instance.SetMeta("openingPolicy", "source wall meshes retain their authored window and door cuts");
        instance.SetMeta("sourceTriangleCount", triangleCount);
        shell.AddChild(instance);
    }

    private static bool IsOpaqueBabaiOccluderMaterial(Material expected)
    {
        if (expected is BaseMaterial3D { Transparency: BaseMaterial3D.TransparencyEnum.Disabled }) return true;
        if (expected is not ShaderMaterial { Shader: { } shader }) return false;

        var code = shader.Code;
        return !code.Contains("render_mode blend", StringComparison.Ordinal)
            && !code.Contains("ALPHA =", StringComparison.Ordinal)
            && !code.Contains("ALPHA=", StringComparison.Ordinal)
            && !code.Contains("ALPHA_SCISSOR_THRESHOLD", StringComparison.Ordinal);
    }

    private void RegisterBabaiIndoorLights(Node3D room, Node3D shell)
    {
        // Keep the normal camera / sun layers and add one receiver bit per
        // floor. Even on low quality a shadowless lamp cannot light the yard
        // or the room above it through a solid slab.
        static uint Receiver(float y) => 1u << (y >= BabaiHousePlan.Loft-.10f ? 13
            : y >= BabaiHousePlan.Storey-.10f ? 12 : 11);
        var local = room.GlobalTransform.AffineInverse();
        void RegisterSurface(MeshInstance3D mesh)
        {
            if (mesh.Mesh is null || mesh.Layers == 0) return;
            var centre = local * (mesh.GlobalTransform * mesh.GetAabb().GetCenter());
            mesh.Layers |= Receiver(centre.Y);
        }
        foreach (var mesh in FindDescendants<MeshInstance3D>(room)) RegisterSurface(mesh);
        foreach (var child in shell.GetChildren())
        {
            var name = child.Name.ToString();
            if (child is MeshInstance3D surface && (name.StartsWith("BabaiInnerLining", StringComparison.Ordinal)
                || name.StartsWith("Loft", StringComparison.Ordinal))) RegisterSurface(surface);
            if (name.StartsWith("BabaiActiveWindow", StringComparison.Ordinal))
                foreach (var part in FindDescendants<MeshInstance3D>(child)) RegisterSurface(part);
        }
        foreach (var light in FindDescendants<Light3D>(room))
        {
            if (light is not (OmniLight3D or SpotLight3D)) continue;
            // Keep story-driven glows, the CRT and all interaction cues under
            // their existing owner. Only real domestic fixtures follow dusk.
            if (light.Name.ToString() is "WindowFill" or "RoomFill" or "HouseDocumentTaskLight" or "WarmTableLamp"
                or "CeilingLampLight" or "SeniBulb" or "KitchenBulb" or "HallBulb" or "BedroomBulb"
                or "ToiletBulb" or "AtticBulb" or "AtticBedLamp" or "BedsideGlow" or "ReadingRoomLight")
            {
                _babaiHouseLamps.Add((light, light.LightEnergy));
                light.LightCullMask = Receiver((local * light.GlobalPosition).Y);
            }
            else if (light.Name == "CrtScreenGlow") light.LightCullMask = Receiver((local * light.GlobalPosition).Y);
            else continue;
            light.DistanceFadeEnabled = true;
            light.DistanceFadeBegin = 18f;
            light.DistanceFadeShadow = 12f;
            light.DistanceFadeLength = 8f;
        }
    }

    private static void BuildBabaiHouseFoundation(Node3D shell)
    {
        var bottom = -.28f;
        foreach (var x in new[] { BabaiHousePlan.WallWest-.05f, BabaiHousePlan.CentreX, BabaiHousePlan.WallEast+.05f })
        foreach (var z in new[] { BabaiHousePlan.WallBack-.05f, BabaiHousePlan.CentreZ, BabaiHousePlan.WallFront+.05f })
        {
            var at = shell.ToGlobal(new(x, 0, z));
            bottom = Math.Min(bottom, AgentBAct1HeightField.CollisionGround(at.X, at.Z) - shell.GlobalPosition.Y - .08f);
        }
        var material = PainterlyMaterialLibrary.ForColor("847d70", "stone");
        var body = new StaticBody3D { Name = "ContinuousHouseFooting", CollisionLayer = 1, CollisionMask = 0 };
        shell.AddChild(body);
        foreach (var (size, at) in new[] {
            (new Vector3(BabaiHousePlan.Width+.5f,-bottom,.30f),new Vector3(BabaiHousePlan.CentreX,bottom*.5f,BabaiHousePlan.WallBack)),
            (new Vector3(BabaiHousePlan.Width+.5f,-bottom,.30f),new Vector3(BabaiHousePlan.CentreX,bottom*.5f,BabaiHousePlan.WallFront)),
            (new Vector3(.30f,-bottom,BabaiHousePlan.Depth+.2f),new Vector3(BabaiHousePlan.WallWest,bottom*.5f,BabaiHousePlan.CentreZ)),
            (new Vector3(.30f,-bottom,BabaiHousePlan.Depth+.2f),new Vector3(BabaiHousePlan.WallEast,bottom*.5f,BabaiHousePlan.CentreZ)) })
        {
            body.AddChild(new MeshInstance3D { Mesh = RuralPropGeometry.BevelBox(size,.012f), Position = at, MaterialOverride = material });
            body.AddChild(new CollisionShape3D { Position = at, Shape = new BoxShape3D { Size = size } });
        }
    }

    private static void ExcludeBabaiRebuiltTerrain(AgentBAct1ExteriorLayer weather, Node3D shell, Node3D terrain,
        Dictionary<string, List<CollisionShape3D>> terrainContacts)
    {
        var footprint = new Node3D { Name = "BabaiHouseTerrainFootprint", Position = new(BabaiHousePlan.CentreX, 0, BabaiHousePlan.CentreZ) };
        shell.AddChild(footprint);
        weather.ExcludeOccupiedRoomTerrain(footprint, new(BabaiHousePlan.Width*.5f, BabaiHousePlan.Depth*.5f), fitBabaiYard: false);
        var volume = new Aabb(new(BabaiHousePlan.West, -40, BabaiHousePlan.Back), new(BabaiHousePlan.Width, 80, BabaiHousePlan.Depth));
        var local = shell.GlobalTransform.AffineInverse();
        foreach (var overlay in FindDescendants<MeshInstance3D>(terrain))
        {
            if (overlay.Name == "Terrain_Main" || overlay.Mesh is not ArrayMesh mesh) continue;
            var localBounds = local * overlay.GlobalTransform * mesh.GetAabb();
            if (!localBounds.Intersects(volume)) continue;
            CutBabaiMeshOpening(overlay, shell, volume);
            if (!terrainContacts.TryGetValue(overlay.GetPath().ToString(), out var contacts)) continue;
            var collision = overlay.Mesh.GetSurfaceCount() == 0 ? null : overlay.Mesh.CreateTrimeshShape();
            foreach (var contact in contacts)
            {
                if (collision is null) contact.Disabled = true;
                else contact.Shape = collision;
            }
        }
    }
}
