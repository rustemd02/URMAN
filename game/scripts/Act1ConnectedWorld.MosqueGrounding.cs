using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    internal sealed record MosqueGroundSpan(Vector3 Min, Vector3 Max, float TerrainMin, float TerrainMax,
        double CoveredArea, int TerrainTriangles);
    internal sealed record MosqueGroundingRecord(MeshInstance3D Mesh, Vector3 OriginalSize,
        Transform3D OriginalTransform, float HeightAboveTerrain, bool VisualOnly, MosqueGroundSpan[] Spans);
    internal sealed record MosqueTerrainCutRecord(MeshInstance3D Mesh, ArrayMesh Source, ArrayMesh Published,
        CollisionShape3D Contact, Transform3D MeshTransform, Transform3D RoomTransform, Transform3D CutTransform, Vector2 HalfSize,
        int ChangedTriangles, int OutputVertices, float SourcePhysicsMaximumError,
        MeshInstance3D BabaiApron, Mesh BabaiApronMesh, Transform3D BabaiApronTransform);
    private readonly List<MosqueGroundingRecord> _mosqueGrounding = new();
    internal IReadOnlyList<MosqueGroundingRecord> MosqueGrounding => _mosqueGrounding;
    internal MosqueTerrainCutRecord? MosqueTerrainCut { get; private set; }

    private static (float Minimum, float Maximum, double Area, int Triangles) MosqueTerrainBounds(
        Vector3[] faces, Vector3 min, Vector3 max)
    {
        var low = float.PositiveInfinity;
        var high = float.NegativeInfinity;
        double area = 0;
        var triangles = 0;
        for (var i = 0; i < faces.Length; i += 3)
        {
            var a = faces[i]; var b = faces[i + 1]; var c = faces[i + 2];
            if (Math.Max(a.X, Math.Max(b.X, c.X)) < min.X || Math.Min(a.X, Math.Min(b.X, c.X)) > max.X
                || Math.Max(a.Z, Math.Max(b.Z, c.Z)) < min.Z || Math.Min(a.Z, Math.Min(b.Z, c.Z)) > max.Z) continue;
            var polygon = new List<Vector3> { a, b, c };
            polygon = ClipFoundationTriangle(polygon, p => p.X - min.X);
            polygon = ClipFoundationTriangle(polygon, p => max.X - p.X);
            polygon = ClipFoundationTriangle(polygon, p => p.Z - min.Z);
            polygon = ClipFoundationTriangle(polygon, p => max.Z - p.Z);
            if (polygon.Count < 3) continue;
            double pieceArea = 0;
            for (var p = 0; p < polygon.Count; p++)
                pieceArea += (double)polygon[p].X * polygon[(p + 1) % polygon.Count].Z
                    - (double)polygon[(p + 1) % polygon.Count].X * polygon[p].Z;
            pieceArea = Math.Abs(pieceArea) * .5;
            if (pieceArea < 1e-8) continue;
            area += pieceArea; triangles++;
            foreach (var point in polygon) { low = Math.Min(low, point.Y); high = Math.Max(high, point.Y); }
        }
        var expected = (double)(max.X - min.X) * (max.Z - min.Z);
        if (!float.IsFinite(low) || Math.Abs(area - expected) > Math.Max(.0001, expected * .0001))
            throw new InvalidOperationException($"Incomplete courtyard terrain coverage {area}/{expected}.");
        return (low, high, area, triangles);
    }

    private static float MosqueTerrainHeight(Vector3[] faces, float x, float z)
    {
        for (var i = 0; i < faces.Length; i += 3)
        {
            var a = faces[i]; var b = faces[i + 1]; var c = faces[i + 2];
            var determinant = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (Math.Abs(determinant) < 1e-9f) continue;
            var u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / determinant;
            var v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / determinant;
            if (u >= -.00001f && v >= -.00001f && u + v <= 1.00001f)
                return u * a.Y + v * b.Y + (1 - u - v) * c.Y;
        }
        throw new InvalidOperationException($"Missing actual courtyard terrain at {x}/{z}.");
    }

    private void ExcludeMosqueHallTerrain()
    {
        var room = _mosqueRoom!;
        var exterior = GetNode<AgentBAct1ExteriorLayer>("Act1CoreWorldGreybox/AgentBExteriorWorld");
        var mesh = FindDescendants<MeshInstance3D>(exterior.GetNode<Node3D>("AgentB_TerrainRoadKit"))
            .Single(node => node.Name == "Terrain_Main");
        var contact = exterior.GetNode<CollisionShape3D>("AgentB_TerrainCollision/AgentB_TerrainFaces");
        if (mesh.Mesh is not ArrayMesh original || original.GetSurfaceCount() != 1
            || contact.Shape is not ConcavePolygonShape3D terrain)
            throw new InvalidOperationException("Mosque terrain cut lost the existing single render/physics owner.");
        var toContact = contact.GlobalTransform.AffineInverse() * mesh.GlobalTransform;
        var beforeVisible = original.GetFaces();
        var beforePhysical = terrain.GetFaces();
        if (beforeVisible.Length != beforePhysical.Length) throw new InvalidOperationException("Terrain owners disagree before mosque cut.");
        var priorError = 0f;
        for (var i = 0; i < beforeVisible.Length; i++)
            priorError = Math.Max(priorError, (toContact * beforeVisible[i]).DistanceTo(beforePhysical[i]));
        if (priorError > .0001f) throw new InvalidOperationException("Terrain owner transform mismatch before mosque cut: " + priorError);
        // Asymmetric west extension uses a centred cut frame, while the room origin/entrance stay stable.
        var cutFrame = new Node3D { Name = "MosqueTerrainCutFrame", Position = new(-.7f, 0, 0) };
        room.AddChild(cutFrame);
        var halfSize = new Vector2(6.20f, 4.85f); // Existing wall centre lines; the cut stays under those walls.
        var apron = FindDescendants<MeshInstance3D>(exterior.GetNode<Node3D>("AgentB_TerrainRoadKit"))
            .Single(node => node.Name == "Apron_BabaiYard");
        var apronMesh = apron.Mesh;
        var apronTransform = apron.GlobalTransform;
        var (result, changed, vertices) = AgentBAct1ExteriorLayer.ClipGroundFootprint(mesh, original, cutFrame, halfSize);
        if (changed == 0) { result.Dispose(); throw new InvalidOperationException("Mosque terrain cut removed no intersecting ground."); }
        // The small west annex needs the same paired render/physics cut: the
        // hillside must not rise through its floor. Cut only to its wall centre
        // lines; the courtyard and the hall's foundation remain as authored.
        var officeFrame = new Node3D { Name = "MosqueOfficeTerrainCutFrame", Position = new(-8.20f, 0, 2.22f) };
        room.AddChild(officeFrame);
        var officeHalf = new Vector2(1.30f, 2.01f);
        var (withOffice, officeChanged, officeVertices) = AgentBAct1ExteriorLayer.ClipGroundFootprint(mesh, result, officeFrame, officeHalf);
        if (officeChanged > 0)
        {
            result.Dispose(); result = withOffice;
            changed += officeChanged; vertices = officeVertices;
        }
        else withOffice.Dispose();
        room.SetMeta("mosqueOfficeTerrainCutHalfSize", officeHalf);
        room.SetMeta("mosqueOfficeTerrainCutFrame", officeFrame.GetPath().ToString());
        mesh.Mesh = result;
        var published = result.GetFaces();
        terrain.SetFaces(published.Select(p => toContact * p).ToArray());
        // Do not overwrite the earlier home's metadata or call its apron/fence
        // fitting routine. Only this mesh and its existing paired shape change.
        mesh.SetMeta("mosqueRoomTerrainCut", room.GetPath().ToString());
        contact.SetMeta("mosqueRoomTerrainCut", room.GetPath().ToString());
        room.SetMeta("mosqueTerrainCutHalfSize", halfSize);
        MosqueTerrainCut = new(mesh, original, result, contact, mesh.GlobalTransform, room.GlobalTransform, cutFrame.GlobalTransform,
            halfSize, changed, vertices, priorError, apron, apronMesh, apronTransform);
        GD.Print($"act1-mosque-terrain-cut: affectedTriangles={changed} publishedVertices={published.Length} physicsVertices={terrain.GetFaces().Length} sameOwner=true");
    }
}
