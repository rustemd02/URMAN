using System.Collections.Generic;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private Node3D? _canteenRoom;
    private Vector2[]? _canteenLane;
    private Vector2[]? _bakchaEast;
    private Vector2[]? _eastGardenWalk;

    private void BuildCanteenParking(Node3D room)
    {
        _canteenRoom = room;
        var lot = new Node3D { Name = "CanteenParking" };
        room.AddChild(lot);
        lot.GlobalTransform = new Transform3D(Basis.Identity, new(34.80f, 0, 41.55f));

        SuppressSquareFoliage(lot, 8.15f, 7.3f, 14f);
        ClipSnowInside(lot, Vector3.Zero, new(8.15f, 1, 7.3f));
        ClipSnowInside(lot, new(-6.3f, 0, 10.6f), new(2.7f, 1, 3.6f));

        var local = lot.GlobalTransform.AffineInverse();
        var drive = new LaneBatch(local, foot: true);
        var path = new LaneBatch(local, foot: true);
        var wear = new LaneBatch(local, foot: true);
        var lines = new LaneBatch(local, foot: true);
        var loading = new LaneBatch(local, foot: true);
        static LaneFootprint Rect(float x0, float z0, float x1, float z1) =>
            new(new(x0, z0), new(x1, z0), new(x1, z1), new(x0, z1));

        // Share the street builder's miter at both junctions. Keep the
        // existing walk-lookout, east-lane and the ramp's own slabs intact.
        var cuts = new List<LaneFootprint> { Rect(27.19f, 53f, 30.19f, 55.4f) };
        foreach (var road in OpenPartPlot().Roads)
        {
            if (road.Id == "cross84-east") _bakchaEast = road.Points;
            if (road.Id == "walk-east-gardens") _eastGardenWalk = road.Points;
            if (road.Id is not ("east-lane" or "walk-lookout")) continue;
            if (road.Id == "east-lane") _canteenLane = road.Points;
            var sides = LaneMiterOffsets(road.Points);
            for (var i = 1; i < road.Points.Length; i++)
            {
                var a = road.Points[i - 1]; var b = road.Points[i];
                var u = sides[i - 1] * (road.Width * .5f); var v = sides[i] * (road.Width * .5f);
                cuts.Add(new(a - u, a + u, b + v, b - v));
            }
        }
        var paved = new List<LaneFootprint>(cuts);

        // The terrain is the only drive/foot collision. Clip each piece,
        // including the paint, to its actual jittered triangles. This patch
        // is outside the mosque and household terrain replacements.
        void Lay(LaneBatch batch, LaneFootprint patch, float lift = 0)
        {
            var corners = patch.Corners;
            var across = corners[1] - corners[0];
            var along = corners[3] - corners[0];
            LaneVertex Vertex(Vector3 p)
            {
                var at = new Vector2(p.X, p.Z);
                var d = at - corners[0];
                return new(at, new(d.Dot(across) / across.LengthSquared(), d.Dot(along) / along.LengthSquared()), p.Y + lift);
            }
            const int step = AgentBAct1HeightField.Step;
            static int Col(float x) => Mathf.FloorToInt((x - AgentBAct1HeightField.MinX) / step);
            static int Row(float z) => Mathf.FloorToInt((z - AgentBAct1HeightField.MinZ) / step);
            var terrain = AgentBAct1HeightField.TerrainFaces;
            System.Span<LaneVertex> polygon = stackalloc LaneVertex[8];
            System.Span<LaneVertex> scratch = stackalloc LaneVertex[8];
            for (var z = Row(patch.Bounds.Position.Y) - 1; z <= Row(patch.Bounds.End.Y) + 1; z++)
            for (var x = Col(patch.Bounds.Position.X) - 1; x <= Col(patch.Bounds.End.X) + 1; x++)
            for (var tri = 0; tri < 2; tri++)
            {
                var start = (z * AgentBAct1HeightField.GridColumns + x) * 6 + tri * 3;
                for (var i = 0; i < 3; i++) polygon[i] = Vertex(terrain[start + i]);
                var n = 3;
                for (var edge = 0; edge < 4 && n >= 3; edge++)
                {
                    var a = corners[edge];
                    n = ClipLaneEdge(polygon[..n], a, corners[(edge + 1) % 4] - a, scratch, default, out _);
                    scratch[..n].CopyTo(polygon);
                }
                for (var i = 2; i < n; i++)
                    batch.Add(new(polygon[0], polygon[i - 1], polygon[i]), 1f, lift == 0 ? paved : cuts);
            }
            if (lift == 0) paved.Add(patch);
        }

        // Four 2.70 x 5.50 m bays face the low path. A full 6.10 m aisle
        // behind them opens onto the lane through a flared two-way mouth.
        const float left = 29.50f, bay = 2.70f, nose = 35.70f, tail = nose + 5.50f;
        const float end = left + 4 * bay, aisle = tail + 6.10f, outer = 42.90f;
        Lay(drive, Rect(left, nose, end, tail));
        Lay(drive, Rect(left, tail, outer, aisle));
        Lay(drive, new(new(26.9f, 39.5f), new(left, tail), new(left, aisle), new(26.9f, 48.5f)));
        for (var i = 0; i <= 4; i++)
        {
            var x = left + i * bay;
            Lay(lines, Rect(x - .052f, nose, x + .052f, tail), .008f);
            if (i == 4) continue;
            Lay(lines, Rect(x + .052f, nose, x + bay - .052f, nose + .11f), .008f);
            if (VillageSeason.Winter) Lay(wear, Rect(x, nose, x + bay, tail), .004f);
        }

        // The kitchen delivery bay shares the aisle's far end. Leave the
        // striped threshold at the walk clear for hand carts.
        Lay(loading, Rect(end + .025f, tail + .10f, end + .14f, aisle - .10f), .008f);
        Lay(loading, Rect(outer - .14f, tail + .10f, outer - .025f, aisle - .10f), .008f);
        for (int i = 0; i < 5; i++)
        {
            var x = end + .17f + i * .47f;
            Lay(loading, new(new(x, 46.62f), new(x + .14f, 46.62f),
                new(x + .38f, 47.15f), new(x + .24f, 47.15f)), .008f);
        }

        // The swept walk turns behind the manoeuvring area, then continues
        // around the end of the south handrail to the level landing.
        Lay(path, Rect(29.3f, aisle, outer, 48.70f));
        Lay(path, new(new(29.3f, 48.7f), new(30.90f, 48.7f), new(29.93f, 50.55f), new(28.31f, 50.55f)));
        Lay(path, new(new(28.31f, 50.55f), new(29.93f, 50.55f), new(27.87f, 53.35f), new(26.12f, 53.35f)));
        Lay(path, Rect(24.10f, 53f, 27.19f, 55.40f));
        Lay(path, Rect(left, 34.40f, end, nose));
        Lay(path, Rect(31.3f, 33.25f, 32.65f, 34.40f));

        drive.Publish(lot, "SweptDrive", VillageSeason.Winter
            ? PainterlyMaterialLibrary.ForColor("9da8b0", "snow_road")
            : PainterlyMaterialLibrary.ForColor("79746b", "stone_foundation"), ["canteen-parking"]);
        path.Publish(lot, "CanteenWalk", PainterlyMaterialLibrary.ForPath("cbd3d8"), ["walk-canteen"]);
        if (VillageSeason.Winter)
            wear.Publish(lot, "WheelSnow", PainterlyMaterialLibrary.ForFrozenWheelSnow("afb6b1"), []);
        lines.Publish(lot, "BayMarks", PainterlyMaterialLibrary.ForColor("f1e8cc", "enamel", sheltered: true), []);
        loading.Publish(lot, "DeliveryMarks", PainterlyMaterialLibrary.ForColor("d89b42", "enamel", sheltered: true), []);

        // Put the parking plate at the head of the first space. The approach
        // and the full width of the pedestrian strip stay clear of its post.
        var marker = new Node3D { Name = "ParkingSign", RotationDegrees = new(0, -90, 0) };
        lot.AddChild(marker);
        marker.GlobalPosition = new(left + .06f, AgentBAct1HeightField.CollisionGround(left + .06f, nose + .09f), nose + .09f);
        FacilitySolid(marker, "ParkingPost", new(.065f, 2.04f, .065f), new(0, .96f, 0), "7b817e", "metal");
        RuralPropGeometry.Block(marker, "Rim", new(.56f, .56f, .031f), new(0, 1.84f, .048f),
            PainterlyMaterialLibrary.ForColor("e6e5d8", "enamel"), .012f);
        AddVisualBox(marker, "BlueEnamel", new(.51f, .51f, .009f), new(0, 1.84f, .067f), "285483", "enamel");
        marker.AddChild(new Label3D { Name = "ParkingSymbol", Text = "P", Position = new(0, 1.84f, .074f),
            FontSize = 96, PixelSize = .005f, OutlineSize = 0, Shaded = true, DoubleSided = false });
    }

    internal bool TryGetCanteenExitWaypoint(Vector3 feet, out Vector3 waypoint, out string label)
    {
        waypoint = default;
        label = "Выход из столовой";
        if (_canteenRoom is not { } room || !IsInstanceValid(room) || !room.IsInsideTree()
            || _canteenLane is not { Length: >= 9 } lane || feet.X < 1.5f || feet.Z < 29f
            || feet.Z > (_eastGardenWalk is { Length: >= 2 } path ? path[^1].Y + 1f : 87f))
            return false;
        var local = room.ToLocal(feet);
        if (Mathf.Abs(local.X) < 5f && local.Z is > -2.4f and < 7.5f && local.Y is > -.25f and < 3.45f)
        {
            // The centre table and its chairs block the direct line from
            // the counter. Stay in the nearer aisle until past their backs.
            var aisle = local.X > .9f ? 1.8f : -1.35f;
            Vector3 next;
            if (local.Z < 4.62f)
            {
                label = "Проход между столами";
                next = Mathf.Abs(local.X - aisle) > .3f
                    ? new(aisle, .05f, Mathf.Max(1f, local.Z))
                    : new(aisle, .05f, 5.65f);
            }
            // Clear the last chair back at 3.68 + .72 + .185 + .0325
            // before turning in. Don't send the player back into the aisle.
            else if (local.Z < 5f && Mathf.Abs(local.X) > .62f)
                next = new(local.X, .05f, 5.65f);
            else next = Mathf.Abs(local.X) > .22f
                ? new(0, .05f, Mathf.Clamp(local.Z, 5.65f, 6.85f))
                : new(0, .05f, 8.45f);
            waypoint = room.ToGlobal(next);
            return true;
        }

        var position = new Vector2(feet.X, feet.Z);
        Vector2 point;
        if (Mathf.Abs(local.X) < 1.8f && local.Z is >= 7.5f and < 12.35f)
        {
            label = "Спуститесь по пандусу";
            point = new(26.65f, 54.2f);
        }
        else if (position.X > 25.9f && position.X < 27.1f && Mathf.Abs(position.Y - 54.2f) < 1.4f)
        {
            label = "К дороге";
            point = new(24.18f, 54.2f);
        }
        else if (position.X > 28.7f && position.X < 43f && position.Y is >= 34.4f and <= 48.8f)
        {
            label = "Выход со стоянки";
            point = position.Y < 41.2f ? new(Mathf.Max(position.X, 29.8f), 43.1f)
                : position.Y > 47.3f ? lane[7] : new(27.42f, 44.25f);
        }
        else
        {
            // Both the east lane by the shop and Bakcha start at Tukay.
            // On the cross street stay on the road instead of cutting through yards.
            var road = _bakchaEast is { Length: >= 2 } cross && position.Y >= cross[0].Y - 2f
                ? cross : lane;
            // North of Bakcha the same path narrows between two garden fences.
            if (_eastGardenWalk is { Length: >= 2 } walk && position.Y > walk[0].Y + 1.5f)
                road = walk;
            var closest = float.PositiveInfinity;
            var segment = 0;
            for (var i = 0; i + 1 < road.Length; ++i)
            {
                var onLane = Geometry2D.GetClosestPointToSegment(position, road[i], road[i + 1]);
                var distance = position.DistanceSquaredTo(onLane);
                if (distance >= closest) continue;
                closest = distance;
                segment = i;
            }
            // The open snow apron between the shop and the car park cuts
            // across the inside of the bend. Its nearest point can be > 3 m away.
            if (closest > 2.45f * 2.45f)
            {
                if (position.X is < 15.8f or > 28.7f || position.Y is < 32f or > 40f) return false;
                segment = 3;
            }
            if (segment > 0 && position.DistanceSquaredTo(road[segment]) < 1f) segment--;
            label = road == _eastGardenWalk ? "К перекрёстку с Бакча"
                : road == _bakchaEast ? "По Бакча к улице Тукая"
                : segment <= 3 ? "К улице Тукая" : "По дороге мимо магазина";
            point = road[segment];
            if (segment == 0 && road != _eastGardenWalk) point += Vector2.Right * .6f;
        }
        waypoint = new(point.X, AgentBAct1HeightField.CollisionGround(point.X, point.Y) + .05f, point.Y);
        return true;
    }
}
