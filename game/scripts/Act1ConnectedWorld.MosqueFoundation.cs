using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Story sightline only. All visible geometry belongs to the accessible building.
    private static void AddDistantMinaret(Node3D parent, string name, Vector3 anchor, float scale) =>
        parent.AddChild(new Marker3D { Name = name, Position = anchor, Scale = Vector3.One * scale });

    private void BuildMosqueEndWalls(Node3D room)
    {
        void Wall(string name, float x, float from, float to, float y = -.10f)
        {
            const float top = 4.54f;
            FacilitySolid(room, name, new(.55f, top-y, to-from), new(x, (top+y)/2, (from+to)/2),
                MosqueHallPaint, "wood_painted_trim");
        }
        Wall("MosqueOfficeConnectionNorth", -6.9f, -5.125f, -2.65f);
        Wall("MosqueDoorHeaderInfill", -6.9f, -2.65f, -.95f, 2.22f);
        Wall("MosqueOfficeConnectionMiddle", -6.9f, -.95f, .9f);
        Wall("MosqueOfficeConnectionHeader", -6.9f, .9f, 2.2f, 2.36f);
        Wall("MosqueOfficeConnectionSouth", -6.9f, 2.2f, 5.125f);
        Wall("MosqueEastGableWall", 5.5f, -5.125f, 5.125f);
    }

    private static List<Vector3> ClipFoundationTriangle(List<Vector3> polygon, Func<Vector3, float> insideDistance)
    {
        var output = new List<Vector3>();
        if (polygon.Count == 0) return output;
        var previous = polygon[^1]; var previousDistance = insideDistance(previous);
        foreach (var current in polygon)
        {
            var distance = insideDistance(current);
            if ((previousDistance >= 0) != (distance >= 0))
                output.Add(previous.Lerp(current, previousDistance / (previousDistance - distance)));
            if (distance >= 0) output.Add(current);
            previous = current; previousDistance = distance;
        }
        return output;
    }
}
