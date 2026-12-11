using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Urman.Godot;

/// <summary>
/// ACT1-DEPTH.10 / author photo reference T2 (09.10.2026): the street dwellings of
/// the village exterior kit (VillageParcel variants and the plain dwelling facade)
/// stand on 0.2 m wall slabs ("*_Wall_LOD0", URMAN_Wood_Weathered), so every log
/// house reads as a crate with a striped texture. Each such wall now carries round
/// log courses: 0.26 m crowns whose outer skin stands only ~4 cm proud of the slab
/// (the TimberHomeStyle casings already planted on that face stay in front), the
/// four main walls run their logs past the corners, side walls are offset half a
/// course as a notched frame is laid, and every window/door recess on the same
/// side is cut out. The plain corner posts give way to the crossing log ends.
/// Plaster walls, sheds and bathhouses keep their authored walls. On the hero
/// house the outer slab plane gives way to full round crowns; the backing and
/// opening reveals remain. One crown mesh per wall keeps the cost bounded;
/// collision and LOD are untouched.
/// </summary>
public partial class Act1ConnectedWorld
{
    private const float WallCourse = .26f;
    private const float WallLogDepth = .245f;
    private const float WallLogProud = .035f;
    private const float WallLogOverhang = .18f;
    private const int WallLogSegments = 14;
    private static readonly string[] MainWallSides = ["_Street_Wall_", "_Rear_Wall_", "_Left_Wall_", "_Right_Wall_"];
    private static readonly string[] SkippedWallOwners = ["HeroYardShed", "OutbuildingShed", "_Shed_", "_Banya_"];

    // Snapshot the authored members once, before placing any new crowns.
    // Generated members must never become input to a later wall or opening.
    private sealed class WallLayout
    {
        public readonly Vector3 Centre;
        public readonly Vector3? EntryCentre;
        public readonly bool HasFoundation;
        public readonly List<(MeshInstance3D Mesh, string Name)> Openings = new();
        public readonly List<MeshInstance3D> Corners = new();
        public readonly List<MeshInstance3D> HeroTrim = new();
        public bool CornersHidden;

        public WallLayout(Node3D owner)
        {
            var wallSum = Vector3.Zero;
            var count = 0;
            var widest = -1f;
            foreach (var mesh in owner.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
            {
                if (mesh.Mesh is null) continue;
                var name = mesh.Name.ToString();
                if (name.EndsWith("_LogCrown", StringComparison.Ordinal)) continue;
                if (name.Contains("_Wall_LOD0", StringComparison.Ordinal))
                {
                    wallSum += mesh.GlobalTransform * mesh.GetAabb().GetCenter();
                    count++;
                }
                else if (name.EndsWith("_SeniFooting_LOD0", StringComparison.Ordinal))
                    EntryCentre = mesh.GlobalTransform * mesh.GetAabb().GetCenter();
                else if (name.Contains("_Foundation_LOD0", StringComparison.Ordinal)
                    || name.Contains("_FootingCap_LOD0", StringComparison.Ordinal))
                {
                    var box = mesh.GetAabb();
                    var area = box.Size.X * box.Size.Z;
                    if (area <= widest) continue;
                    widest = area;
                    Centre = mesh.GlobalTransform * box.GetCenter();
                    HasFoundation = true;
                }
                else if (name.Contains("Recess", StringComparison.Ordinal)
                    || name.Contains("_Glass", StringComparison.Ordinal) || name.Contains("_Leaf", StringComparison.Ordinal))
                    Openings.Add((mesh, name));
                else if (name.Contains("_Corner_", StringComparison.Ordinal))
                    Corners.Add(mesh);
                else if (name.StartsWith("HeroHouse_", StringComparison.Ordinal))
                    HeroTrim.Add(mesh);
            }
            if (!HasFoundation) Centre = count == 0 ? owner.GlobalPosition : wallSum / count;
        }
    }

    private static int BuildDwellingLogWalls(Node3D root)
    {
        // Authored Variant A already ships all seven crown meshes. Generating
        // another full set here only to hide it during the graft wasted the
        // mesh data and forced every address pass to traverse both layers.
        if (root.GetParent() is AuthoredWorldDirector world && root.HasMeta(AuthoredWorldPlot.AuthoredIdMeta)
            && UsesVariantAPbr(world, root.GetMeta(AuthoredWorldPlot.AuthoredIdMeta).AsString())) return 0;

        var walls = 0;
        var pieces = 0;
        var ownerless = 0;
        var footed = 0;
        var layouts = new Dictionary<Node3D, WallLayout>();
        foreach (var wall in root.FindChildren("*_Wall_LOD0*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            if (wall.HasMeta("logCrownBuilt")) continue;
            var name = wall.Name.ToString();
            if (SkippedWallOwners.Any(owner => name.Contains(owner, StringComparison.Ordinal))) continue;
            if (!wall.Visible || wall.Mesh is not ArrayMesh mesh || mesh.GetSurfaceCount() != 1) continue;
            // The hero house (ACT1-DEPTH.9) stands on slabs that carry the log texture
            // itself; its thin course pieces only showed as dark rods along the wall.
            var hero = name.StartsWith("HeroHouse_", StringComparison.Ordinal);
            // Variant C's *dwelling* shares a yard with a bathhouse. A broad
            // "Banya" token used to reject its whole house and all its windows.
            var darkHouse = name.StartsWith("VariantC_BanyaYard_Dwelling_", StringComparison.Ordinal);
            var materialName = mesh.SurfaceGetMaterial(0)?.ResourceName;
            if (materialName != (hero ? "URMAN_Hero_Log" : "URMAN_Wood_Weathered")
                && !(darkHouse && materialName == "URMAN_Wood_WetShadow")) continue;
            if (wall.GetParent() is not Node3D parent) continue;
            // Public buildings borrow dwelling facades but must read as their own
            // type (ACT1-PUBLIC.FACADES): shop, school and council/DK stay unlogged.
            if (IsPublicFacadeWall(wall)) continue;
            wall.SetMeta("logCrownBuilt", true);

            var bounds = mesh.GetAabb();
            var min = bounds.Position;
            var max = bounds.End;
            var size = max - min;
            var alongX = size.X >= size.Z;
            var thickness = alongX ? size.Z : size.X;
            if (thickness is < .08f or > .4f || size.Y < 1.2f || Mathf.Max(size.X, size.Z) < 1.0f) continue;

            // Outward: away from the dwelling's own centre, measured in the wall's space.
            // The house is the nearest "*_Dwelling"/"*Facade" ancestor: kit meshes can each sit
            // in their own node, so the direct parent alone does not know where "inside" is.
            var owner = DwellingOwner(wall);
            if (owner is null) { ownerless++; owner = parent; }
            if (!layouts.TryGetValue(owner, out var layout))
                layouts.Add(owner, layout = new WallLayout(owner));
            // The annex entry faces the street even when its centre lies
            // behind the centre of the much larger main house.
            var annex = name.Contains("_Seni", StringComparison.Ordinal);
            var houseCentre = annex ? layout.EntryCentre ?? layout.Centre : layout.Centre;
            if (layout.HasFoundation || (annex && layout.EntryCentre.HasValue)) footed++;
            var toWall = wall.GlobalTransform.AffineInverse();
            var centreLocal = toWall * houseCentre;
            var mid = (min + max) * .5f;
            var outward = (alongX ? mid.Z - centreLocal.Z : mid.X - centreLocal.X) >= 0f ? 1f : -1f;
            var face = alongX ? (outward > 0 ? max.Z : min.Z) : (outward > 0 ? max.X : min.X);

            // Openings on this side: every recess/door/glass of the same side prefix.
            var sidePrefix = name[..name.IndexOf("Wall_LOD0", StringComparison.Ordinal)];
            var openings = new List<Aabb>();
            foreach (var (part, partName) in layout.Openings)
                if (partName.StartsWith(sidePrefix, StringComparison.Ordinal))
                    openings.Add(toWall * part.GlobalTransform * part.GetAabb());
            // The hero portal's jamb/rail names and removable door leaf miss the generic opening-name filter.
            if (name == "HeroHouse_Street_Wall_LOD0")
            {
                var portalFrame = layout.HeroTrim.Where(part => part.Name.ToString() is
                    "HeroHouse_Street_Portal0_Jamb-1_LOD0" or "HeroHouse_Street_Portal0_Jamb1_LOD0"
                    or "HeroHouse_Street_Portal0_Rail-1_LOD0" or "HeroHouse_Street_Portal0_Rail1_LOD0").ToArray();
                if (portalFrame.Length == 4)
                {
                    Aabb? portalOpening = null;
                    foreach (var part in portalFrame)
                    {
                        var box = part.GetAabb();
                        foreach (var corner in Enumerable.Range(0, 8)
                                     .Select(i => toWall * (part.GlobalTransform * box.GetEndpoint(i))))
                        {
                            portalOpening = portalOpening is { } current
                                ? current.Expand(corner)
                                : new Aabb(corner, Vector3.Zero);
                        }
                    }
                    if (portalOpening is { } opening) openings.Add(opening);
                }
            }

            // The hero house keeps its own notched corner ends, so its crown stops at the corners.
            var main = !hero && MainWallSides.Any(side => name.Contains(side, StringComparison.Ordinal));
            var sideWall = name.Contains("_Left_Wall_", StringComparison.Ordinal)
                || name.Contains("_Right_Wall_", StringComparison.Ordinal)
                || name.Contains("_SeniOuter_Wall_", StringComparison.Ordinal);
            using var surface = new SurfaceTool();
            surface.Begin(Mesh.PrimitiveType.Triangles);
            var courses = Mathf.Max(3, Mathf.RoundToInt(size.Y / WallCourse));
            var course = size.Y / courses;
            var start = (alongX ? min.X : min.Z) - (main ? WallLogOverhang : 0f);
            var end = (alongX ? max.X : max.Z) + (main ? WallLogOverhang : 0f);
            var logRadiusDepth = hero ? .12f : WallLogDepth * .5f;
            var depthCentre = face + outward * (WallLogProud - logRadiusDepth);
            var logs = 0;
            // Cut the first and last side course in half at the sill plate
            // and the wall plate. Simply offsetting full logs by half a course
            // left two unsupported 13 cm strips at every side wall.
            var staggered = sideWall && !hero;
            for (var k = 0; k < courses + (staggered ? 1 : 0); k++)
            {
                var bottom = min.Y + course * (k - (staggered ? .5f : 0f));
                if (hero && sideWall) bottom += course * .5f;
                if (hero && bottom + course > max.Y + .01f) continue;
                var top = Math.Min(max.Y, bottom + course);
                bottom = Math.Max(min.Y, bottom);
                var centreY = (bottom + top) * .5f;
                var radius = (top - bottom) * (hero ? .49f : .518f);
                var reach = hero ? course * .42f : radius - .002f;
                var cuts = openings.Where(o => centreY + reach > o.Position.Y && centreY - reach < o.End.Y)
                    .Select(o => alongX ? (o.Position.X - .02f, o.End.X + .02f) : (o.Position.Z - .02f, o.End.Z + .02f))
                    .ToList();
                foreach (var (from, to) in SubtractSpans(start, end, cuts))
                {
                    if (to - from < .2f) continue;
                    AppendWallLog(surface, alongX, from, to, centreY, depthCentre, radius, logRadiusDepth, hero);
                    logs++;
                }
            }
            if (logs == 0) continue;
            var timber = hero ? "8b7763" : parent.HasMeta("householdWallFinish")
                ? parent.GetMeta("householdWallFinish").AsString() : "85715c";
            if (annex && parent.Name.ToString().Contains("PlasterAnnex", StringComparison.Ordinal)) timber = "80705c";
            surface.SetMaterial(PainterlyMaterialLibrary.ForColor(timber, "wood_log_uv"));
            surface.Index();
            if (hero)
            {
                // The old slender courses of this side would poke through as rods.
                var sideLogs = sidePrefix + "Log";
                foreach (var oldCourse in layout.HeroTrim.Where(m =>
                {
                    var sourceName = m.Name.ToString();
                    return sourceName.StartsWith(sideLogs, StringComparison.Ordinal)
                        && sourceName.Length > sideLogs.Length
                        && sourceName[sideLogs.Length] is >= '0' and <= '9';
                }))
                {
                    oldCourse.Visible = false;
                    oldCourse.SetMeta("suppressionReason", "hero wall crown replaces the slender course (ACT1-DEPTH.9/T2)");
                }
            }
            var crown = new MeshInstance3D
            {
                Name = name.Replace("_Wall_LOD0", "_LogCrown"),
                Mesh = surface.Commit(),
                Transform = wall.Transform,
                VisibilityRangeEnd = wall.VisibilityRangeEnd,
                VisibilityRangeEndMargin = wall.VisibilityRangeEndMargin,
                VisibilityRangeFadeMode = wall.VisibilityRangeFadeMode
            };
            crown.SetMeta("presentationOnly", true);
            crown.SetMeta("reference", "author photo T2 09.10.2026: round log courses with crossing corner ends");
            parent.AddChild(crown);
            if (hero)
            {
                // Remove only the exterior plane that masks the crown profile.
                // Keep the wall's inner face and window/door reveal surfaces,
                // as well as the separately authored collision proxy.
                wall.Mesh = RemoveHeroWallFront(mesh, alongX, face);
                wall.SetMeta("logCrownBacking", "T2: exterior plane replaced; inner backing and opening reveals preserved");
            }
            walls++;
            pieces += logs;

            if (!main || layout.CornersHidden) continue;
            layout.CornersHidden = true;
            var cornerPrefix = sidePrefix[..sidePrefix.LastIndexOf('_', sidePrefix.Length - 2)] + "_Corner_";
            foreach (var post in layout.Corners)
            {
                if (!post.Name.ToString().StartsWith(cornerPrefix, StringComparison.Ordinal)) continue;
                post.Visible = false;
                post.SetMeta("suppressionReason", "crossing log ends replace the plain corner post (ACT1-DEPTH.10/T2)");
            }
        }
        if (walls > 0) GD.Print($"act1-dwelling-log-walls: walls={walls} logs={pieces} ownerless={ownerless} footed={footed}");
        return walls;
    }

    private static ArrayMesh RemoveHeroWallFront(ArrayMesh source, bool alongX, float face)
    {
        using var arrays = source.SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var uv = arrays[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.Nil
            ? Array.Empty<Vector2>() : arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        if (indices.Length == 0) indices = Enumerable.Range(0, vertices.Length).ToArray();
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        bool OnFront(int i) => Mathf.Abs((alongX ? vertices[i].Z : vertices[i].X) - face) < .001f;
        for (var i = 0; i + 2 < indices.Length; i += 3)
        {
            if (OnFront(indices[i]) && OnFront(indices[i + 1]) && OnFront(indices[i + 2])) continue;
            for (var j = 0; j < 3; j++)
            {
                var index = indices[i + j];
                tool.SetNormal(normals[index]);
                // The source wall slab has no UV channel. Give retained backing
                // and reveals metric coordinates; keep authored UVs when present.
                tool.SetUV(index < uv.Length ? uv[index]
                    : new Vector2(alongX ? vertices[index].X : vertices[index].Z, vertices[index].Y));
                tool.AddVertex(vertices[index]);
            }
        }
        tool.SetMaterial(source.SurfaceGetMaterial(0));
        var result = tool.Commit();
        result.ResourceName = source.ResourceName + "_CrownBacking";
        return result;
    }

    private static Node3D? DwellingOwner(Node wall)
    {
        for (var node = wall.GetParent(); node is not null; node = node.GetParent())
        {
            var name = node.Name.ToString();
            if (node is Node3D owner && (name.EndsWith("_Dwelling", StringComparison.Ordinal)
                || name.EndsWith("Facade", StringComparison.Ordinal) || name.Contains("_Dwelling_", StringComparison.Ordinal)))
                return owner;
        }
        return null;
    }

    private static readonly string[] PublicFacadeOwners = ["WestReturnMidFacade", "EastReturnMidFacade", "EastStreetHorizonFacade"];

    private static bool IsPublicFacadeWall(Node wall)
    {
        for (var node = wall.GetParent(); node is not null; node = node.GetParent())
            if (PublicFacadeOwners.Contains(node.Name.ToString())) return true;
        return false;
    }

    private static IEnumerable<(float From, float To)> SubtractSpans(float a, float b, List<(float From, float To)> cuts)
    {
        cuts.Sort(static (left, right) => left.From.CompareTo(right.From));
        var cursor = a;
        foreach (var (from, to) in cuts)
        {
            if (to <= cursor) continue;
            if (from >= b) break;
            if (from > cursor) yield return (cursor, from);
            cursor = to;
            if (cursor >= b) yield break;
        }
        if (cursor < b) yield return (cursor, b);
    }

    private static void AppendWallLog(SurfaceTool surface, bool alongX, float from, float to, float y, float d, float ry, float rd, bool referenceHero)
    {
        Vector3 P(float along, float depth, float height) => alongX ? new(along, height, depth) : new(depth, height, along);
        void Tri((Vector3 P, Vector3 N, Vector2 U) a, (Vector3 P, Vector3 N, Vector2 U) b, (Vector3 P, Vector3 N, Vector2 U) c)
        {
            // Godot front faces wind clockwise when seen from the outward normal.
            if ((b.P - a.P).Cross(c.P - a.P).Dot(a.N + b.N + c.N) > 0f) (b, c) = (c, b);
            surface.SetNormal(a.N); surface.SetUV(a.U); surface.AddVertex(a.P);
            surface.SetNormal(b.N); surface.SetUV(b.U); surface.AddVertex(b.P);
            surface.SetNormal(c.N); surface.SetUV(c.U); surface.AddVertex(c.P);
        }
        var ring = new (float D, float Y, Vector3 N, float Arc)[WallLogSegments + 1];
        var arc = 0f;
        for (var i = 0; i <= WallLogSegments; i++)
        {
            var t = Mathf.Tau * i / WallLogSegments;
            var dd = rd * Mathf.Cos(t);
            var yy = ry * Mathf.Sin(t);
            if (i > 0) arc += new Vector2(dd - ring[i - 1].D, yy - ring[i - 1].Y).Length();
            ring[i] = (dd, yy, P(0f, dd / (rd * rd), yy / (ry * ry)).Normalized(), arc);
        }
        for (var i = 0; i < WallLogSegments; i++)
        {
            var r0 = ring[i];
            var r1 = ring[i + 1];
            // W01's photographed fibre runs along V. Stagger the seam on
            // neighbouring courses instead of vertically repeating one knot.
            Vector2 Uv(float length, float girth) => referenceHero ? new(girth, length) : new(girth + y, length + y * .67f);
            var a = (P(from, d + r0.D, y + r0.Y), r0.N, Uv(from, r0.Arc));
            var b = (P(to, d + r0.D, y + r0.Y), r0.N, Uv(to, r0.Arc));
            var c = (P(to, d + r1.D, y + r1.Y), r1.N, Uv(to, r1.Arc));
            var e = (P(from, d + r1.D, y + r1.Y), r1.N, Uv(from, r1.Arc));
            Tri(a, b, c);
            Tri(a, c, e);
        }
        foreach (var (at, sign) in new[] { (from, -1f), (to, 1f) })
        {
            var normal = P(sign, 0f, 0f);
            var hub = (P(at, d, y), normal, new Vector2(.5f, .5f));
            for (var i = 0; i < WallLogSegments; i++)
            {
                var r0 = ring[i];
                var r1 = ring[i + 1];
                Tri(hub, (P(at, d + r0.D, y + r0.Y), normal, new Vector2(.5f + .5f * r0.D / rd, .5f + .5f * r0.Y / ry)),
                    (P(at, d + r1.D, y + r1.Y), normal, new Vector2(.5f + .5f * r1.D / rd, .5f + .5f * r1.Y / ry)));
            }
        }
    }
}
