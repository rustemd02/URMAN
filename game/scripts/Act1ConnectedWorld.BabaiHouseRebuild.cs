using Godot;
using System.Collections.Generic;
using System.Linq;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private Node3D? _babaiNewExterior;

    private void BuildBabaiRebuiltHouse(Node3D facade)
    {
        var room = _zoneInstances["house_old_pc"];
        var oldMeshes = FindDescendants<MeshInstance3D>(facade).ToArray();
        var kit = facade.GetParent();
        var donor = FindDescendants<MeshInstance3D>(kit).Where(m =>
            m.Name.ToString().StartsWith("VariantA_TimberGable_Dwelling_", StringComparison.Ordinal)).ToArray();
        Material MaterialFrom(string token, string fallback, string surface) => HeroHouseMaterial(
            donor.FirstOrDefault(m => m.Name.ToString().Contains(token, StringComparison.Ordinal)), fallback, surface);
        var timber = MaterialFrom("_Log", "806344", "wood_facade");
        var roof = MaterialFrom("_Roof_LOD0", "704a40", "roof_metal");
        var snow = MaterialFrom("_RoofSnow", "dce4ea", "snow_roof");

        // Keep the original closed door and stationary photo references. Only
        // their retired geometry is hidden; IDs and the entry datum stay put.
        var retiredPaths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var old in oldMeshes)
        {
            if (old.Name == "HeroHouse_StreetDoorClosed_LOD0") continue;
            retiredPaths.Add(old.GetPath().ToString());
            old.Visible = false;
            old.SetMeta("heroWindowExteriorOriginalVisibility", false);
            old.SetMeta("babaiShellRetired", true);
        }
        foreach (var shape in FindDescendants<CollisionShape3D>(this))
        {
            var oldSource = shape.HasMeta("authoredSourceMesh")
                && retiredPaths.Contains(shape.GetMeta("authoredSourceMesh").AsString());
            var rear = shape.HasMeta(HeroRearBoundaryOwnerMeta)
                && shape.GetMeta(HeroRearBoundaryOwnerMeta).AsString() == HeroHouseRecipe.EntityId;
            if (!oldSource && !rear) continue;
            shape.Disabled = true;
            shape.SetMeta("babaiShellRetired", true);
        }
        var shell = new Node3D { Name = "BabaiWide_Dwelling" };
        facade.AddChild(shell);
        shell.GlobalTransform = room.GlobalTransform;
        shell.SetMeta("babaiRelocated", true);
        shell.SetMeta("assetSource", "VariantA_TimberGable materials and TimberHomeStyle joinery; compact metric architecture");
        shell.SetMeta("occupiedInterior", room.GetPath().ToString());
        _babaiNewExterior = shell;
        facade.SetMeta("rebuiltBabaiHouse", true);
        BuildBabaiNewExteriorGeometry(shell, timber, roof, snow);
        BuildBabaiHouseFoundation(shell);
        TimberHomeStyle.DressParcel(facade, "babai-wide-house", allowAddedStorey: false);
        RestoreBabaiActiveWindowGlass();
        _babaiHouseLamps.Clear();
        DressBabaiLandmarkHouse(shell);
        // Only now are the final deck and yard ground in place. Keep the
        // movable discovery out of the retired facade mesh set above.
        BuildBabaiPorchNook(facade, shell);
        AttachBabaiHouseOccluder(shell);
        RegisterBabaiIndoorLights(room, shell);
        UpdateBabaiHouseLight(ActiveZoneId == "kara_urman_night");

        var weather = GetNode<AgentBAct1ExteriorLayer>("Act1CoreWorldGreybox/AgentBExteriorWorld");
        // Fit nested shelter bands inside the roof's slopes. A single wide,
        // tall box also cleared outdoor flakes above the smaller roof.
        var slope=(BabaiHousePlan.Ridge-BabaiHousePlan.Eave)/(BabaiHousePlan.Width*.5f);
        foreach(var (bottom,top) in new[]{(7.4f,8.4f),(8.4f,9f),(9f,9.5f)})
            weather.RegisterWeatherShelter(shell,
                new(BabaiHousePlan.CentreX,(bottom+top)*.5f,BabaiHousePlan.CentreZ),
                new((BabaiHousePlan.Ridge-top)/slope-.05f,(top-bottom)*.5f,BabaiHousePlan.Depth*.5f+.1f));
        weather.RegisterWeatherShelter(shell, new(StyleBenchmarkInteriorFactory.DoorX,1.22f,4.30f), new(1.40f,1.27f,.91f));
        weather.ReconcileBuildingFoliage(shell);
        ExcludeBabaiRebuiltTerrain();
        PublishBabaiHouseFootprint();
    }

    private static void AttachBabaiHouseOccluder(Node3D shell)
    {
        var liningMaterial = PainterlyMaterialLibrary.ForColor("d5c9ae", "plaster_domestic", sheltered: true);
        var roofMaterial = PainterlyMaterialLibrary.ForColor("454e50", "roof_metal");
        static bool Lining(string name) => name.StartsWith("BabaiInnerLining", StringComparison.Ordinal);
        var roofNames = new HashSet<string>(StringComparer.Ordinal) { "BabaiRoof-1", "BabaiRoof1" };
        var sources = FindDescendants<MeshInstance3D>(shell)
            .Where(mesh => mesh.Mesh is not null
                && (Lining(mesh.Name.ToString()) || roofNames.Contains(mesh.Name.ToString())))
            .ToArray();

        var points = new List<Vector3>();
        var acceptedSurfaces = 0;
        var shellFromWorld = shell.GlobalTransform.AffineInverse();
        foreach (var source in sources)
        {
            var name = source.Name.ToString();
            var expectedMaterial = Lining(name) ? liningMaterial : roofMaterial;
            if (!source.Visible || source.Mesh is null || source.Mesh.GetSurfaceCount() != 1
                || !IsKnownOpaqueBabaiOccluderSurface(source.GetActiveMaterial(0), expectedMaterial))
                continue;

            var faces = source.Mesh.GetFaces();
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

    private static bool IsKnownOpaqueBabaiOccluderSurface(Material? active, Material expected)
    {
        if (!ReferenceEquals(active, expected)) return false;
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
            else if (light.Name == "CrtScreenGlow") light.LightCullMask = Receiver(0);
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

    private void ExcludeBabaiRebuiltTerrain()
    {
        if (_babaiNewExterior is not { } shell) return;
        var weather = GetNode<AgentBAct1ExteriorLayer>("Act1CoreWorldGreybox/AgentBExteriorWorld");
        var footprint = new Node3D { Name = "BabaiHouseTerrainFootprint", Position = new(BabaiHousePlan.CentreX, 0, BabaiHousePlan.CentreZ) };
        shell.AddChild(footprint);
        weather.ExcludeOccupiedRoomTerrain(footprint, new(BabaiHousePlan.Width*.5f, BabaiHousePlan.Depth*.5f), fitBabaiYard: false);
        var volume = new Aabb(new(BabaiHousePlan.West, -40, BabaiHousePlan.Back), new(BabaiHousePlan.Width, 80, BabaiHousePlan.Depth));
        foreach (var overlay in FindDescendants<MeshInstance3D>(weather.GetNode<Node3D>("AgentB_TerrainRoadKit"))
                     .Where(m => m.Name != "Terrain_Main" && m.Mesh is ArrayMesh).ToArray())
        {
            var localBounds = shell.GlobalTransform.AffineInverse() * overlay.GlobalTransform * overlay.Mesh.GetAabb();
            if (!localBounds.Intersects(volume)) continue;
            CutBabaiMeshOpening(overlay, shell, volume);
            var path = overlay.GetPath().ToString();
            foreach (var contact in FindDescendants<CollisionShape3D>(this).Where(c =>
                         c.HasMeta("authoredSourceMesh") && c.GetMeta("authoredSourceMesh").AsString() == path))
            {
                if (overlay.Mesh.GetSurfaceCount() == 0) contact.Disabled = true;
                else contact.Shape = overlay.Mesh.CreateTrimeshShape();
            }
        }
    }
}
