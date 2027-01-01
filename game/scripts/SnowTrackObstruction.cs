using Godot;

namespace Urman.Godot;

/// <summary>
/// VIS-016: the two session track owners — the footprint field
/// (<see cref="SnowTrampleField"/>) and the Niva's pressed ruts
/// (<see cref="VehicleSnowTracks"/>) — must never draw a trace through a solid object
/// or at a height that is not the one they walked on. Both already reject a stamp that
/// leaves the exterior terrain surface, but the interpolated segment between two frames
/// can still cut a corner of a fence, a wall or a stack, and a stamp written on one
/// level can be read at another.
///
/// This helper is the single answer to both questions, with the same height band the
/// snow shader already uses (K02: <c>abs(position.y - support) &lt; 0.12</c> in
/// PainterlyMaterialLibrary), so the CPU gate and the GPU gate cannot disagree.
/// Presentation-only: no collider, no navigation, no save state is touched here.
/// </summary>
internal static class SnowTrackObstruction
{
    /// <summary>K02 — the height a snow impression may disagree with its support by, in
    /// metres. The same number the trample shader uses; raising it would let a print show
    /// on a roof, a stack or the far side of a kerb.</summary>
    public const float MaximumSupportStep = .12f;

    /// <summary>Terrain (1), authored blockers such as rim fences (2) and prop bodies (4).</summary>
    private const uint SolidLayers = 1u | 2u | 4u;

    /// <summary>The only collision owner that is ground rather than an object.</summary>
    private const string TerrainOwner = "act1-exterior-terrain";

    // Exclude the owner and its own interaction hull, never a fence or another vehicle.
    public static bool CrossesSolid(World3D space, Vector2 from, Vector2 to, float footY, Rid owner,
        CollisionObject3D? proxy = null)
    {
        if (space is null || from.DistanceSquaredTo(to) <= .0004f) return false;
        var start = new Vector3(from.X, footY + .14f, from.Y);
        var end = new Vector3(to.X, footY + .14f, to.Y);
        var excluded = new global::Godot.Collections.Array<Rid> { owner };
        if (proxy is not null) excluded.Add(proxy.GetRid());
        using var query = PhysicsRayQueryParameters3D.Create(start, end, SolidLayers, excluded);
        using var hit = space.DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0 || hit["collider"].AsGodotObject() is not Node body) return false;
        if (body.GetMeta("collisionOwner", "").AsString() == TerrainOwner) return false;
        if (body.GetMeta("presentationOnly", false).AsBool() || body.GetMeta("visualOnly", false).AsBool()) return false;
        return hit["normal"].AsVector3().Y < .6f;
    }

    /// <summary>Height-consistency gate: a print may only be written where the surface the
    /// walker is standing on is the surface the trace will be read from.</summary>
    public static bool SupportMatches(float support, float reference)
        => !float.IsNaN(support) && !float.IsNaN(reference) && Mathf.Abs(support - reference) <= MaximumSupportStep;
}
