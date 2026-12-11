using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // One late presentation pass for the two standard outbuildings. Collision,
    // thresholds and interaction anchors remain on their authored source nodes.
    private sealed record OutbuildingKit(string Catalog, string Parcel, string Asset, string Mounted,
        string Prefix, string Atlas, int Triangles)
    {
        public string Component => Parcel + "_Outbuilding";
        public string Path => "Visual/" + Parcel + "/" + Component;
    }

    private static readonly OutbuildingKit BathhouseKit = new(
        "urman.catalog:urman_village_exterior_kit/villageparcel-variantb-plasterannex",
        "VillageParcel_VariantB_PlasterAnnex", "res://assets/models/act1/neighbor-outbuilding-b-pbr-v1.glb",
        "VariantBOutbuildingPbrV1", "VariantB_Banya_", "URMAN_VariantB_Outbuilding_GeneratedPBR", 452);
    private const string VariantBRearGableName = "VariantB_Banya_GableRear_LOD0";

    private void GraftPrivateVariantBOutbuildingPbrFamily() => MountOutbuildingFamily(BathhouseKit);

    private IEnumerable<(Node3D Source, string Id)> OutbuildingSources(OutbuildingKit kit)
    {
        var world = AuthoredWorld ?? throw new InvalidOperationException("Outbuilding PBR needs the authored world.");
        foreach (var id in world.ObjectIds)
        {
            if (!world.IsAddressedCatalogProp(id, kit.Catalog) || world.HasHouseModelOverride(id)) continue;
            var house = world.ObjectRoot(id) ?? throw new InvalidOperationException($"Missing addressed household: {id}.");
            var source = house.GetNodeOrNull<Node3D>(kit.Path)
                ?? throw new InvalidOperationException($"Household {id} lost its original {kit.Component}.");
            if (!source.IsVisibleInTree()) continue;
            if (house.GetNodeOrNull<StaticBody3D>("Collision") is not { } body || body.GetChildCount() == 0)
                throw new InvalidOperationException($"Outbuilding {id} requires completed source collision.");
            yield return (source, id);
        }

        // Neighbor parcels are placed by the connected kit, outside the Studio
        // catalog. Discover the same component there even if its street changes.
        var neighbors = GetNodeOrNull<Node3D>("Act1CoreWorldGreybox/Act1AuthoredExteriorKitPresentation/NeighborParcels");
        if (neighbors is null) yield break;
        foreach (var source in neighbors.FindChildren(kit.Component, nameof(Node3D), true, false).OfType<Node3D>())
        {
            if (!source.IsVisibleInTree()) continue;
            var parcel = source.GetParent();
            var id = parcel.HasMeta("logicalAnchor") ? parcel.GetMeta("logicalAnchor").AsString() : parcel.GetPath().ToString();
            yield return (source, id);
        }
    }

    private void MountOutbuildingFamily(OutbuildingKit kit)
    {
        using var naming = InvariantNameScope();
        var cache = new ParcelBatchCache();
        PackedScene? packed = null;
        BaseMaterial3D? snowyRoof = null;
        foreach (var (source, id) in OutbuildingSources(kit))
        {
            packed ??= ResourceLoader.Load<PackedScene>(kit.Asset)
                ?? throw new InvalidOperationException($"Missing outbuilding: {kit.Asset}.");
            var mounted = MountOutbuilding(source, kit, packed, ref snowyRoof);
            TimberHomeStyle.FitOutbuilding(mounted, id);
            if (!_studioPreview) BatchParcelMeshes(mounted, kit.Prefix, cache);
        }
    }

    private static Node3D MountOutbuilding(Node3D source, OutbuildingKit kit, PackedScene packed,
        ref BaseMaterial3D? snowyRoof)
    {
        if (source.GetNodeOrNull(kit.Mounted) is not null)
            throw new InvalidOperationException($"{kit.Component} already has its PBR presentation.");
        var originals = VariantAMeshInstances(source).ToArray();
        if (originals.Any(mesh => mesh.Mesh is null || mesh.GetParent() != source))
            throw new InvalidDataException($"{kit.Component} requires direct, populated source meshes.");
        var names = UniqueVariantAMeshNames(originals, kit.Component);
        var opaque = originals.ToDictionary(mesh => mesh.Name.ToString(), StringComparer.Ordinal);
        if (kit == BathhouseKit)
        {
            if (names.Count != 20 || names.Any(name => !name.StartsWith(kit.Prefix, StringComparison.Ordinal))
                || !opaque.Remove("VariantB_Banya_RearWindow_LOD0") || !opaque.Remove("VariantB_Banya_WindowFront_Inset_LOD0")
                || names.Contains(VariantBRearGableName))
                throw new InvalidDataException("A bathhouse must retain 18 opaque meshes and both original window insets.");
            names = opaque.Keys.Append(VariantBRearGableName).ToHashSet(StringComparer.Ordinal);
        }
        else if (!names.SetEquals(VariantCOutbuildingMeshNames))
            throw new InvalidDataException("A utility shed requires its original ten semantic meshes.");

        Node3D? imported = null;
        Node3D? candidate = null;
        var hidden = new List<(MeshInstance3D Mesh, bool Visible)>();
        try
        {
            imported = packed.Instantiate<Node3D>() ?? throw new InvalidDataException($"{kit.Asset} has no 3D root.");
            var roots = new[] { imported }.Concat(FindDescendants<Node3D>(imported))
                .Where(node => node.Name == kit.Component).ToArray();
            if (roots.Length != 1 || !IsIdentityTransform(roots[0].Transform)
                || !IsIdentityBasis(ComposeImportedAncestorBasis(roots[0])))
                throw new InvalidDataException($"{kit.Asset} needs one original outbuilding root at identity.");
            candidate = roots[0];
            var nodes = new Node[] { candidate }.Concat(FindDescendants<Node>(candidate)).ToArray();
            if (nodes.Any(node => (node.GetType() != typeof(Node3D) && node.GetType() != typeof(MeshInstance3D))
                    || node.GetScript().VariantType != Variant.Type.Nil))
                throw new InvalidDataException($"{kit.Asset} allows plain presentation nodes only.");
            var meshes = nodes.OfType<MeshInstance3D>().ToArray();
            if (!UniqueVariantAMeshNames(meshes, kit.Asset).SetEquals(names) || meshes.Any(mesh => mesh.GetParent() != candidate))
                throw new InvalidDataException($"{kit.Asset} lost the required semantic mesh set.");
            var triangles = 0;
            foreach (var mesh in meshes)
            {
                if (mesh.Mesh is not ArrayMesh geometry || geometry.GetSurfaceCount() != 1
                    || geometry.SurfaceGetPrimitiveType(0) != Mesh.PrimitiveType.Triangles
                    || geometry.SurfaceGetMaterial(0) is not BaseMaterial3D material || material.ResourceName != kit.Atlas
                    || material.Transparency != BaseMaterial3D.TransparencyEnum.Disabled
                    || material.NextPass is not null || mesh.MaterialOverride is not null || mesh.MaterialOverlay is not null
                    || mesh.GetSurfaceOverrideMaterial(0) is not null)
                    throw new InvalidDataException($"{kit.Asset} requires one opaque generated PBR surface per mesh.");
                // Read the counts directly. Copying all native vertex buffers
                // for every household to count triangles dominated this pass.
                var count = geometry.SurfaceGetArrayIndexLen(0);
                if (count == 0) count = geometry.SurfaceGetArrayLen(0);
                var name = mesh.Name.ToString();
                if (count <= 0 || count % 3 != 0
                    || (name == VariantBRearGableName && count != 8 * 3)
                    || (kit == UtilityKit && count != UtilityTriangles(name) * 3))
                    throw new InvalidDataException($"{kit.Asset} changed source topology on {name}.");
                triangles += count / 3;
                if (opaque.TryGetValue(name, out var live))
                {
                    mesh.Transform = live.Transform;
                    mesh.Visible = live.Visible;
                    mesh.CastShadow = live.CastShadow;
                }
                // The kit shares one atlas. Its roof-only snow pass can also
                // be shared across the entire family without affecting walls.
                if (VillageSeason.Winter && name.EndsWith("Roof_LOD0", StringComparison.Ordinal))
                {
                    if (snowyRoof is null)
                    {
                        snowyRoof = (BaseMaterial3D)material.Duplicate();
                        snowyRoof.NextPass = PainterlyMaterialLibrary.ForImportedRoofSnow();
                    }
                    mesh.SetSurfaceOverrideMaterial(0, snowyRoof);
                }
            }
            if (triangles != kit.Triangles)
                throw new InvalidDataException($"{kit.Asset} must retain {kit.Triangles} triangles.");
            if (candidate != imported)
            {
                candidate.GetParent().RemoveChild(candidate);
                ClearExtractedSceneOwnership(candidate);
                imported.Free();
            }
            else ClearExtractedSceneOwnership(candidate);
            imported = null;
            candidate.Transform = Transform3D.Identity;
            candidate.Name = kit.Mounted;
            candidate.SetMeta("presentationOnly", true);
            candidate.SetMeta("visualOnly", true);
            candidate.SetMeta("assetSource", kit.Asset);
            candidate.SetMeta("collisionOwner", "unchanged original authored household source triangles");
            source.AddChild(candidate);
            foreach (var mesh in opaque.Values)
            {
                hidden.Add((mesh, mesh.Visible));
                mesh.Visible = false;
            }
            var mounted = candidate;
            candidate = null;
            return mounted;
        }
        catch
        {
            foreach (var (mesh, visible) in hidden)
                if (GodotObject.IsInstanceValid(mesh)) mesh.Visible = visible;
            throw;
        }
        finally
        {
            if (imported is not null && GodotObject.IsInstanceValid(imported)) imported.Free();
            if (candidate is not null && GodotObject.IsInstanceValid(candidate)) candidate.Free();
        }
    }
}
