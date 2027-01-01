using System.Collections.Generic;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private Node3D? _canteenRoom;
    private Vector2[]? _canteenLane;
    private Vector2[]? _bakchaEast;
    private Vector2[]? _bakchaWest;
    private Vector2[]? _eastGardenWalk;
    private Vector2[]? _westGardenWalk;
    private readonly List<LaneFootprint> _parkingDrive = new();

    private void BuildCanteenParking(Node3D room)
    {
        _canteenRoom = room;
        var lot = new Node3D { Name = "CanteenParking" };
        room.AddChild(lot);
        lot.GlobalTransform = new Transform3D(Basis.Identity, new(34.80f, 0, 41.55f));

        _parkingDrive.Clear();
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
        var roads = OpenPartPlot().Roads;
        Vector2[]? marketApproach = null;
        _canteenLane = null;
        foreach (var road in roads)
        {
            if (road.Id == "cross84-east") _bakchaEast = road.Points;
            if (road.Id == "cross84-west") _bakchaWest = road.Points;
            if (road.Id == "walk-east-gardens") _eastGardenWalk = road.Points;
            if (road.Id == "walk-west-gardens") _westGardenWalk = road.Points;
            if (road.Id is not ("east-lane-market" or "east-lane" or "walk-lookout")) continue;
            if (road.Id == "east-lane-market") marketApproach = road.Points;
            if (road.Id == "east-lane") _canteenLane = road.Points;
            var sides = LaneMiterOffsets(road, roads);
            for (var i = 1; i < road.Points.Length; i++)
            {
                var a = road.Points[i - 1]; var b = road.Points[i];
                var u = sides[i - 1] * (road.Width * .5f); var v = sides[i] * (road.Width * .5f);
                cuts.Add(new(a - u, a + u, b + v, b - v));
            }
        }
        if (marketApproach is { Length: > 1 } && _canteenLane is { Length: > 1 } lane
            && marketApproach[^1].IsEqualApprox(lane[0]))
            _canteenLane = [.. marketApproach, .. lane.AsSpan(1)];
        var paved = new List<LaneFootprint>(cuts);

        // The terrain is the only drive/foot collision. Clip each piece,
        // including the paint, to its actual jittered triangles. The path
        // beside the shop shares the final street grade with the mosque.
        void Lay(LaneBatch batch, LaneFootprint patch, float lift = 0)
        {
            var corners = patch.Corners;
            var across = corners[1] - corners[0];
            var along = corners[3] - corners[0];
            LaneVertex Vertex(Vector3 p)
            {
                var at = new Vector2(p.X, p.Z);
                if (_marketParkingGround is { } ground && MosqueStreetGrade.HasPoint(at))
                    p.Y = MosqueTerrainHeight(ground, at.X, at.Y);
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
            if (lift == 0)
            {
                paved.Add(patch);
                if (batch == drive) _parkingDrive.Add(patch);
            }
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

        var startMarket = paved.Count;
        LayMarketParking(Lay, drive, path, wear, lines);
        var market = paved.GetRange(startMarket, paved.Count - startMarket);
        foreach (var patch in market)
        {
            var centre = patch.Bounds.GetCenter();
            var half = patch.Bounds.Size * .5f;
            ClipSnowInside(lot, lot.ToLocal(new(centre.X, 0, centre.Y)), new(half.X + .1f, 1, half.Y + .1f));
        }
        SuppressSquareFoliage(lot, 8.15f, 7.3f, 14f, market);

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
        AddParkingSign(lot, "ParkingSign", new(left + .06f, nose + .09f), -90);
        AddParkingSign(lot, "MarketParkingSign", new(17.06f, 33.65f), 90);
    }

    private void AddParkingSign(Node3D lot, string name, Vector2 point, float yaw)
    {
        var marker = new Node3D { Name = name, RotationDegrees = new(0, yaw, 0) };
        lot.AddChild(marker);
        marker.GlobalPosition = new(point.X, AgentBAct1HeightField.CollisionGround(point.X, point.Y), point.Y);
        // The post overlaps the lower 13 cm of the plate. Leave the paper
        // above its end, so the shaft cannot mask the middle line or the ray.
        FacilitySolid(marker, "ParkingPost", new(.065f, 1.75f, .065f), new(0, .815f, 0), "7b817e", "metal");
        RuralPropGeometry.Block(marker, "Rim", new(.56f, .56f, .031f), new(0, 1.84f, .048f),
            PainterlyMaterialLibrary.ForColor("e6e5d8", "enamel"), .012f);
        AddVisualBox(marker, "BlueEnamel", new(.51f, .51f, .009f), new(0, 1.84f, .067f), "285483", "enamel");
        // A slip on the reverse leaves the parking symbol visible from the lane.
        Superorganism.Note(marker, new(0, 1.89f, .030f), new(0, 180, -3), .45f,
            name == "ParkingSign" ? "Суперорганизм\nзаказал на всех." : "Машину не двигать.\nОн запомнил место.");
        marker.AddChild(new Label3D { Name = "ParkingSymbol", Text = "P", Position = new(0, 1.84f, .074f),
            FontSize = 96, PixelSize = .005f, OutlineSize = 0, Shaded = true, DoubleSided = false });
    }

    internal bool OnParkingSurface(Vector3 position)
    {
        if (position.X is < 2.25f or > 42.9f || position.Z is < 32.8f or > 50f) return false;
        var point = new Vector2(position.X, position.Z);
        foreach (var patch in _parkingDrive)
            if (patch.Bounds.HasPoint(point) && PointInPolygon(patch.Corners, point)) return true;
        return false;
    }

    internal bool TryGetCouncilStreetWaypoint(PublicBuildingRoom council, Vector3 feet, bool leaving,
        out Vector3 waypoint, out string label)
    {
        waypoint = default;
        label = string.Empty;
        if (_bakchaEast is not { Length: >= 2 } street
            || !VillagePlan.Current.LotsById.TryGetValue(council.AddressId, out var lot)
            || FrontEntrance(lot) is not { } gate) return false;
        var position = new Vector2(feet.X, feet.Z);
        var turn = street[0];
        Vector2 next;
        var offset = position - gate.Centre;
        var depth = offset.Dot(gate.Inward);
        if (leaving)
        {
            if (depth < -2.35f || !lot.Contains(position, 2.5f)) return false;
            next = gate.Centre - gate.Inward * 3.75f;
            label = "Выход на Бакча";
        }
        else if (position.Y < turn.Y - 1.45f)
        {
            // The open gate immediately before Bakcha leads to a fenced yard.
            if (position.Y > AgentBAct1Layout.MainRoadAxis[4].Y && TryGetTukayYardExit(position, out next, out label))
            {
                waypoint = new(next.X, AgentBAct1HeightField.CollisionGround(next.X, next.Y) + .05f, next.Y);
                return true;
            }
            if (Mathf.Abs(position.X) > 4f)
                return Market?.TryGetExitWaypoint(feet, out waypoint, out label) == true
                    || TryGetSquareStreetWaypoint(feet, out waypoint, out label);
            next = turn;
            label = "По Тукая до Бакча";
        }
        else if (position.X < gate.Centre.X - 1.25f && position.Y < turn.Y + 3.5f)
        {
            var first = 1;
            while (first + 1 < street.Length && street[first].X < position.X + 1f) first++;
            var end = NextStreetBend(street, position, first, reverse: false);
            next = street[end].X < gate.Centre.X - 1.25f ? street[end] : gate.Centre - gate.Inward * 3.75f;
            label = "По Бакча к сельсовету";
        }
        else if (depth <= .75f && Mathf.Abs(offset.Dot(gate.Along)) < lot.Size.X * .5f)
        {
            next = gate.Centre + gate.Inward * 1.4f;
            label = "Ворота сельсовета";
        }
        else return false;
        waypoint = new(next.X, AgentBAct1HeightField.CollisionGround(next.X, next.Y) + .05f, next.Y);
        return true;
    }

    internal bool TryGetSquareStreetWaypoint(Vector3 feet, out Vector3 waypoint, out string label)
    {
        waypoint = default;
        label = "Выход из столовой";
        var west = feet.X < 0;
        var garden = west ? _westGardenWalk : _eastGardenWalk;
        var cross = west ? _bakchaWest : _bakchaEast;
        if (_canteenRoom is not { } room || !IsInstanceValid(room) || !room.IsInsideTree()
            || _canteenLane is not { Length: >= 9 } lane || Mathf.Abs(feet.X) < 1.5f
            || feet.Z < (west ? 80.5f : 29f)
            || feet.Z > (garden is { Length: >= 2 } ? garden[^1].Y + 1f : 87f))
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
            else next = Mathf.Abs(local.X) > .22f && local.Z < 6.55f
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
        // Walk between west-facing cars before turning along their noses.
        // The last bay and its walk follow the angled mosque foundation.
        else if (position.X is > 20.3f and < 25.6f && position.Y is >= 41.77f and <= 50.25f)
        {
            label = "К дорожке у стоянки";
            var bend = Mathf.Clamp((position.Y - 47.25f) / 2.74f, 0f, 1f);
            point = new(19.55f + .6f * bend, position.Y);
        }
        else if (position.X is >= 18.5f and <= 20.3f && position.Y is > 43.25f and <= 50.25f)
        {
            label = "По дорожке у стоянки";
            point = new(19.34f, 42.5f);
        }
        else if (position.X is > 16.65f and <= 20.3f && position.Y is >= 41.77f and <= 43.25f)
        {
            label = "За магазин";
            point = new(16.15f, 42.45f);
        }
        else if (position.X is > 16.65f and < 22.5f && position.Y is > 33f and < 41.77f)
        {
            label = "Выход со стоянки";
            // The first bay opens directly onto the south lane. Pass the
            // parking sign at (17.06, 33.65) on the side we are already on.
            if (position.X >= 17.06f && position.Y < 34.05f)
                point = position.X < 17.5f && position.Y > 33.25f
                    ? new(17.9f, position.Y) : new(position.X, 32.4f);
            else point = new(16.15f, position.Y);
        }
        else if (position.X is >= 15.1f and <= 16.65f && position.Y is > 33f and <= 43.25f)
        {
            label = "Вдоль магазина";
            // Hand off inside the street resolver's 2.45 m capture distance.
            point = new(16.14f, 32.4f);
        }
        else if (position.X is >= 22.5f and <= 28.7f && position.Y is > 33f and < 41.77f)
        {
            label = "Выход со стоянки";
            point = lane[4];
        }
        else
        {
            // The council-side shoulder is closer to Bakcha than the lane
            // behind the canteen. Keep both sides of the street on this route.
            var road = lane;
            var closest = float.PositiveInfinity;
            var segment = 0;
            void Consider(Vector2[] path)
            {
                for (var i = 0; i + 1 < path.Length; ++i)
                {
                    var pointOnPath = Geometry2D.GetClosestPointToSegment(position, path[i], path[i + 1]);
                    var distance = position.DistanceSquaredTo(pointOnPath);
                    if (distance >= closest) continue;
                    closest = distance;
                    road = path;
                    segment = i;
                }
            }
            if (garden is { Length: >= 2 } && position.Y > garden[0].Y + 1.5f)
                Consider(garden);
            else
            {
                if (cross is { Length: >= 2 }) Consider(cross);
                if (!west || cross is not { Length: >= 2 }) Consider(lane);
            }
            var captureRadius = road == cross && !west ? 3.5f : 2.45f;
            if (closest > captureRadius * captureRadius) return false;
            if (segment > 0 && position.DistanceSquaredTo(road[segment]) < 1f) segment--;
            segment = NextStreetBend(road, position, segment, reverse: true);
            label = road == garden ? segment == 0 ? "К перекрёстку с Бакча" : "По тропе вдоль огородов"
                : road == cross ? "По Бакча к улице Тукая"
                : segment <= 3 ? "К улице Тукая" : "По дороге мимо магазина";
            point = road[segment];
            if (segment == 0 && road != garden) point += Vector2.Right * (west ? -.6f : .6f);
        }
        waypoint = new(point.X, AgentBAct1HeightField.CollisionGround(point.X, point.Y) + .05f, point.Y);
        return true;
    }

}
