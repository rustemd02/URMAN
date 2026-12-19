using System;
using System.Linq;
using Godot;

namespace Urman.Godot;

/// <summary>
/// PW-037 / ACT1-PERF.PROFILE: a station render histogram of the arrival street
/// (09.10.2026, C1: 6.5k visible instances, 6.0k of them shadow casters, 19-26k
/// draw calls on the GTX 970) shows every village dwelling drawn as ~160 small
/// joinery members, each repeated in every directional shadow cascade. Window
/// glass, mullions, rails, jambs, sills, drip edges, rafter tails, gutters,
/// downpipes, handles, icicles and fretwork teeth add nothing a player can read
/// in the sun's shadow — the recess, wall and roof already cast it — so those
/// members of house kits stop casting. Their own shading, ambient occlusion and
/// the casings' contact are unchanged.
/// </summary>
public partial class Act1ConnectedWorld
{
    // Occupied rooms are separate from the street lights. Keep the warm pool
    // visible through the window beyond the last close-up shadow map.
    private void ConfigureWinterFacilityShadows()
    {
        if (_studioPreview || !GraphicsQuality.AppleWinter || GraphicsQuality.Preset == "high") return;
        foreach (var lamp in _facilityLights)
        {
            if (!lamp.ShadowEnabled || lamp.DistanceFadeEnabled) continue;
            lamp.DistanceFadeEnabled = true;
            lamp.DistanceFadeShadow = Mathf.Max(12f, lamp.OmniRange * 1.5f);
            lamp.DistanceFadeBegin = Mathf.Max(32f, lamp.DistanceFadeShadow + 10f);
            lamp.DistanceFadeLength = 8f;
        }

        if (!_zoneInstances.TryGetValue("house_old_pc", out var room)) return;
        foreach (var bulb in room.FindChildren("*Bulb", nameof(OmniLight3D), true, false).OfType<OmniLight3D>())
        {
            if (!bulb.ShadowEnabled || !bulb.DistanceFadeEnabled) continue;
            bulb.DistanceFadeShadow = Mathf.Max(7.25f, bulb.OmniRange);
            bulb.DistanceFadeBegin = 30f;
            bulb.DistanceFadeLength = 3f;
        }

        // The small brass fittings and books have no legible silhouette at
        // street distance. Only the render instances fade; all contacts stay.
        foreach (var mesh in room.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            if (mesh.VisibilityRangeEnd > 0 || mesh.Mesh is null) continue;
            var name = mesh.Name.ToString();
            if (name == "Visible") name = mesh.GetParent().Name.ToString();
            var small = name is "HingePin" or "SashHingeStrap" or "FixedHingeStrap" or "InnerLatch" or "OuterPull"
                || name.StartsWith("BoundBook", StringComparison.Ordinal);
            // These fine sewing-room details are inside the two-storey house.
            // Keep them throughout the interior; at 24 m the fade begins
            // beyond the house's roughly 20 m three-dimensional extent.
            var distantInteriorDetail = name is "PinHead" or "Pin" or "NeedleBar" or "Needle" or "Presser"
                or "PresserFoot" or "SpoolPin" or "ThreadGuide" or "ThreadEnd";
            var shaftBaluster = name.StartsWith("ShaftBaluster", StringComparison.Ordinal);
            if (!small && !distantInteriorDetail && !shaftBaluster) continue;
            if (small) mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            mesh.VisibilityRangeEnd = small ? 16f : distantInteriorDetail ? 28f : 24f;
            mesh.VisibilityRangeEndMargin = distantInteriorDetail ? 4f : 3f;
            mesh.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
        }
    }

    private static readonly string[] ShadowlessJoinery =
    [
        "_Glass", "_Mullion", "_Rail", "_Jamb", "_Sill", "SillDrip", "RafterTail", "Gutter",
        "Downpipe", "_Handle", "Icicle", "Tooth", "_LatchPlate", "_Hinge", "_Recess", "Spout"
    ];
    private static readonly string[] HouseKitOwners = ["VillageParcel_", "DwellingFacade", "HeroHouse", "Variant"];

    private static int TrimHouseJoineryShadows(Node3D root)
    {
        var trimmed = 0;
        foreach (var mesh in FindDescendants<MeshInstance3D>(root))
        {
            if (mesh.CastShadow == GeometryInstance3D.ShadowCastingSetting.Off) continue;
            var name = mesh.Name.ToString();
            if (!HouseKitOwners.Any(owner => name.StartsWith(owner, StringComparison.Ordinal))) continue;
            if (!ShadowlessJoinery.Any(part => name.Contains(part, StringComparison.Ordinal))) continue;
            // Yard fence rails throw the long readable stripes on the snow; they stay.
            if (name.Contains("_Yard_", StringComparison.Ordinal)) continue;
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            trimmed++;
        }
        if (trimmed > 0) GD.Print($"act1-shadow-budget: joineryCastersOff={trimmed}");
        return trimmed;
    }
}
