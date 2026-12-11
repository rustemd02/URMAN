using System;
using System.Collections.Generic;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private static readonly OutbuildingKit UtilityKit = new(
        "urman.catalog:urman_village_exterior_kit/villageparcel-variantc-banyayard",
        "VillageParcel_VariantC_BanyaYard", "res://assets/models/act1/neighbor-outbuilding-c-pbr-v1.glb",
        "VariantCOutbuildingPbrV1", "VariantC_Utility_", "URMAN_VariantC_Outbuilding_GeneratedPBR", 248);

    private static readonly HashSet<string> VariantCOutbuildingMeshNames = new(StringComparer.Ordinal)
    {
        "VariantC_Utility_Door_LOD0", "VariantC_Utility_Foundation_LOD0",
        "VariantC_Utility_OpenBay_LOD0", "VariantC_Utility_Post_00_LOD0",
        "VariantC_Utility_Post_01_LOD0", "VariantC_Utility_RearBatten_LOD0",
        "VariantC_Utility_Roof_LOD0", "VariantC_Utility_SideBatten_LOD0",
        "VariantC_Utility_Threshold_LOD0", "VariantC_Utility_Wall_LOD0"
    };

    private static int UtilityTriangles(string name) =>
        name is "VariantC_Utility_Roof_LOD0" or "VariantC_Utility_Wall_LOD0" ? 12 : 28;

    private void GraftPrivateVariantCOutbuildingPbrFamily() => MountOutbuildingFamily(UtilityKit);
}
