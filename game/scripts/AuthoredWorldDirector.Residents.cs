using System.Text.Json;
using Godot;

namespace Urman.Godot;

public partial class AuthoredWorldDirector
{
    // Presentation data belongs to the placed resident. The shared character
    // kit, named NPCs, greeting IDs and routine ownership remain unchanged.
    private static void ConfigureResidentPresentation(Node3D character, JsonElement parameters)
    {
        var height = parameters.TryGetProperty("scale", out var scale) ? scale.GetSingle() : 1f;
        character.Scale = Vector3.One * height;
        if (!parameters.TryGetProperty("residentAppearance", out var appearance)) return;

        var width = appearance.TryGetProperty("width", out var widthValue) ? Mathf.Clamp(widthValue.GetSingle(), .94f, 1.06f) : 1f;
        var depth = appearance.TryGetProperty("depth", out var depthValue) ? Mathf.Clamp(depthValue.GetSingle(), .95f, 1.05f) : 1f;
        character.Scale = new Vector3(height * width, height, height * depth);
        var prefix = character.GetMeta("characterPrefix").AsString();
        var id = character.GetMeta("characterId").AsString();
        if (id.StartsWith("resident-kid-", StringComparison.Ordinal))
        {
            // The authored school heights are already staggered. Keep the
            // narrow shoulder line and avoid a second random growth pass.
            character.Scale *= new Vector3(.94f, 1f, .98f);
            character.SetMeta("proportionVariant", true);
        }
        foreach (var mesh in character.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            var name = mesh.Name.ToString();
            if (!mesh.Visible || !name.StartsWith(prefix + "_", StringComparison.Ordinal) || mesh.Mesh is null) continue;
            var piece = name.Split('_')[1];
            var colorKey = piece switch
            {
                "Coat" or "CoatSkirt" or "Skirt" or "WorkJacket" => "coatColor",
                "Sash" or "WinterWrap" => "accentColor",
                "Hat" or "Cap" or "Scarf" => "headwearColor",
                _ => null
            };
            // Only the shell takes the household dye. Retain the inner layers,
            // fasteners and the cap's own artwork on the same skinned asset.
            if (colorKey == null || !appearance.TryGetProperty(colorKey, out var color)
                || mesh.Mesh.GetSurfaceCount() == 0 || mesh.Mesh.SurfaceGetMaterial(0)?.ResourceName == "KazanCap") continue;
            if (VillageFabric.ForPiece(prefix, id, piece, 0, color.GetString()) is { } fabric)
                mesh.SetSurfaceOverrideMaterial(0, fabric);
        }

        character.SetMeta("residentAppearance", Text(appearance, "profile", "authored winter resident"));
        character.SetMeta("residentPresentationScale", character.Scale);
        character.SetMeta("residentPresentationPolicy", "household dyes on tailored outerwear; retained lining and rig");
    }
}
