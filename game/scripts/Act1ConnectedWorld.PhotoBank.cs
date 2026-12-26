using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>
/// A separate, older timber approach south of the collapsed village bridge.
/// It ends at the west bank; the surviving piles can be seen across the frozen
/// ravine, but they do not form a second crossing.
/// </summary>
public partial class Act1ConnectedWorld
{
    private const float PhotoBankTrailStartZ = -25.5f;
    private const float PhotoBankApproachEntryZ = -52.5f;
    private const float PhotoBankApproachBankOffset = 7.4f;
    private const float PhotoBankTrailLandingX = 43.2f;
    // Only the south handrail over the solid west bank opens for this path.
    private const float PhotoBankSouthRailStart = -5.1f;
    internal const float PhotoBankApproachEntryYawDegrees = -90f;

    internal static Vector3 PhotoBankApproachEntryPosition
    {
        get
        {
            var x = (float)AgentBAct1HeightField.RavineCentre(PhotoBankApproachEntryZ)
                - PhotoBankApproachBankOffset;
            return new Vector3(x,
                AgentBAct1HeightField.CollisionGround(x, PhotoBankApproachEntryZ) + .05f,
                PhotoBankApproachEntryZ);
        }
    }

    private static float PhotoBankTrailX(float z)
    {
        var bank = (float)AgentBAct1HeightField.RavineCentre(z) - PhotoBankApproachBankOffset;
        var blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp((-z - 29.2f) / 5.8f, 0f, 1f));
        return Mathf.Lerp(PhotoBankTrailLandingX, bank, blend);
    }

    private static readonly Vector2[] PhotoBankCrossStreet = AgentBAct1Layout.FapBranchAxis
        .Concat(AgentBAct1Layout.BridgeApproachAxis.Skip(1).TakeWhile(point => point.X < PhotoBankTrailLandingX))
        .Append(new Vector2(PhotoBankTrailLandingX, PhotoBankTrailStartZ)).ToArray();

    private static readonly Vector2[] BankTrailAxis = BuildBankTrailAxis();

    private static Vector2[] BuildBankTrailAxis()
    {
        var points = new List<Vector2>();
        for (var z = PhotoBankTrailStartZ; z > PhotoBankApproachEntryZ; z -= 3f)
            points.Add(new(PhotoBankTrailX(z), z));
        points.Add(new(PhotoBankTrailX(PhotoBankApproachEntryZ), PhotoBankApproachEntryZ));
        return points.ToArray();
    }

    // Measure to the bend, not to the next control point in a straight street.
    // All skipped points must stay near the proposed sightline in either direction.
    private static int NextStreetBend(Vector2[] road, Vector2 position, int first, bool reverse)
    {
        var step = reverse ? -1 : 1;
        var end = first;
        for (var candidate = first + step; candidate >= 0 && candidate < road.Length; candidate += step)
        {
            for (var i = first; i != candidate; i += step)
            {
                var projected = Geometry2D.GetClosestPointToSegment(road[i], position, road[candidate]);
                if (road[i].DistanceSquaredTo(projected) > .38f * .38f) return end;
            }
            end = candidate;
        }
        return end;
    }

    // The pair of street gates just before the turn are easy to mistake
    // for the side road. Come back around the open leaves on the yard side.
    private bool TryGetBankYardExit(Vector2 position, out Vector2 next, out string label)
    {
        next = default;
        label = "Выход на Тукая";
        if (_builtYardLots is null || position.Y <= AgentBAct1Layout.FapBranchAxis[0].Y
            || position.Y > 0 || position.X is < 2f or > 10f) return false;
        foreach (var lot in _builtYardLots)
        {
            if (lot.Kind != "parcel" || !lot.Contains(position, 1.4f)
                || FrontEntrance(lot) is not { } gate || gate.Inward.X < .9f) continue;
            var offset = position - gate.Centre;
            var depth = offset.Dot(gate.Inward);
            var side = offset.Dot(gate.Along);
            if (depth < 0 && Mathf.Abs(side) > gate.PostOffset) continue;
            if (depth >= 0 && !lot.Contains(position)) continue;
            if (Mathf.Abs(side) > gate.OpenPassage * .5f - .4f && depth >= 0)
            {
                var behindLeaves = gate.Cart ? 2.18f : 1.64f;
                next = gate.Centre + gate.Inward * behindLeaves;
                if (depth < behindLeaves - .15f) next += gate.Along * side;
                label = "Обойдите створку ворот";
            }
            else next = gate.Centre - gate.Inward * 1.8f;
            return true;
        }
        return false;
    }

    // The clinic yard has a second way out even when the latch is shut.
    // Follow the service lane between the shed and the fence, then clear the
    // east edge of the movable crate before turning towards the road.
    private bool TryGetClinicYardReturn(Vector2 position, out Vector2 next, out string label)
    {
        next = default;
        label = "На дорогу у ФАПа";
        var x = position.X;
        var z = position.Y;
        if (x is < 33.25f or >= 42.55f || z is < -33.6f or >= -26.4f) return false;
        if (z >= -27f)
        {
            // Already on the street side. Do not send the player back inside.
            if (x >= 39f) return false; // The crate pocket has its own recovery below.
            next = new(x, -24.4f);
        }
        else if (_fapServicePathFound == true && x < 35.3f)
        {
            next = Mathf.Abs(x - 34.5f) > .65f && z < -27.45f
                ? new(34.5f, -27.85f) : new(34.5f, -24.4f);
        }
        else if (x < 41.5f && (z < -28.8f || z > -28.15f))
        {
            // A save can resume against both faces of the closed corner.
            // Aim away from the west fence as well as away from the leaf.
            next = new(Mathf.Max(x, 34.5f), -28.4f);
            label = "Между сараем и оградой";
        }
        else
        {
            next = new(PhotoBankTrailLandingX, -28.4f);
            label = "К выходу со двора ФАПа";
        }
        return true;
    }

    internal bool TryGetPhotoBankTrailWaypoint(Vector3 playerPosition, Vector3 destination,
        out Vector3 waypoint, out string label, out float? routeDistance, bool returning = false)
    {
        waypoint = default;
        routeDistance = null;
        label = returning ? "К дороге вдоль берега" : "Тропа к старым мосткам";
        var z = playerPosition.Z;
        var position = new Vector2(playerPosition.X, z);
        var trailX = PhotoBankTrailX(z);
        var westAllowance = z <= -28.1f ? 2.2f : 1f;
        Vector2 next;
        // Enter from the east side of the clinic crate. The service loop may
        // join below it; neither approach is sent back to the street junction.
        if (returning && (position.X <= 1f || z < PhotoBankApproachEntryZ - 4f)) return false;
        var onApproach = returning ? z < PhotoBankTrailStartZ - .5f
            : z >= destination.Z + 4f && z <= PhotoBankTrailStartZ + 2f;
        if (returning && TryGetClinicYardReturn(position, out next, out var clinicLabel))
            label = clinicLabel;
        else if (TryGetBankYardExit(position, out next, out var exitLabel))
            label = exitLabel;
        else if (!returning && z >= -27f && z <= -23.5f && position.X is >= 40.6f and < 42.55f)
        {
            // The last fence post is at x=40.5. Pass the crate on its
            // street side, then join the trail without retracing the road.
            next = new(PhotoBankTrailLandingX, Mathf.Clamp(z, -26.15f, PhotoBankTrailStartZ));
            label = "Вход на береговую тропу";
        }
        else if (z >= -27f && z < -26.30f && position.X is >= 33.25f and < 42.55f)
        {
            // Cover the street side of the whole service fence up to the
            // crate. A straight bearing to the piles cuts through this fence.
            next = new(position.X, -25f);
            label = "Отойдите от ограды на дорогу";
        }
        else if (!returning && z >= -26.85f && z <= -23.5f && position.X is > 43.9f and <= 46f)
        {
            next = new(PhotoBankTrailLandingX, PhotoBankTrailStartZ);
            label = "К тропе перед перилами";
        }
        else if (onApproach && playerPosition.X >= trailX - westAllowance
            && playerPosition.X <= RavineGuardX(z, -1)
            && (returning || z < -26.85f || position.X >= 42.55f))
        {
            // Follow the same bends as the packed snow. The rim fence, not
            // the paint edge, is the eastern limit of the walkable verge.
            var first = returning ? BankTrailAxis.Length - 1 : 0;
            var step = returning ? -1 : 1;
            while (first + step >= 0 && first + step < BankTrailAxis.Length
                && (z - BankTrailAxis[first].Y) * step < 1.25f)
                first += step;
            var bend = NextStreetBend(BankTrailAxis, position, first, returning);
            next = BankTrailAxis[bend];
            routeDistance = RemainingDistance(BankTrailAxis, bend);
        }
        else if (!returning && z < destination.Z + 4f && playerPosition.X >= trailX - 2f)
            return false; // The actual interaction now owns the last metres.
        else if (z >= -26.4f && z <= -22f && playerPosition.X >= -2f && playerPosition.X <= PhotoBankTrailLandingX + 1f)
        {
            var closest = float.PositiveInfinity;
            var segment = 0;
            var projected = PhotoBankCrossStreet[0];
            for (var index = 0; index < PhotoBankCrossStreet.Length - 1; index++)
            {
                var a = PhotoBankCrossStreet[index];
                var run = PhotoBankCrossStreet[index + 1] - a;
                var fraction = Mathf.Clamp((position - a).Dot(run) / run.LengthSquared(), 0f, 1f);
                var point = a + run * fraction;
                var distance = point.DistanceSquaredTo(position);
                if (distance > closest) continue;
                closest = distance; segment = index; projected = point;
            }
            var end = returning ? segment : segment + 1;
            if (position.DistanceSquaredTo(PhotoBankCrossStreet[end]) < .8f * .8f)
                end = Mathf.Clamp(end + (returning ? -1 : 1), 0, PhotoBankCrossStreet.Length - 1);
            // Walking in the wheel tracks is still on the road. Only steer
            // back to its centre from the verges, and keep the crate guard above.
            // The outside boot can be on the shoulder with the other still
            // in the ploughed 1.9 m half-width of the clinic road.
            if (closest > 2.2f * 2.2f)
            {
                next = projected;
                label = "На дорогу у ФАПа";
            }
            else
            {
                end = NextStreetBend(PhotoBankCrossStreet, position, end, returning);
                next = PhotoBankCrossStreet[end];
                routeDistance = RemainingDistance(PhotoBankCrossStreet, end);
                label = returning ? "По дороге мимо ФАПа к Тукая"
                    : end == PhotoBankCrossStreet.Length - 1 ? "Поворот на тропу к мосткам" : "Мимо ФАПа к берегу";
            }
        }
        else if (returning) return false;
        else
        {
            var streetJoin = AgentBAct1Layout.HousePathAxis[0];
            if (Mathf.Abs(z - streetJoin.Y) <= 1.4f
                && playerPosition.X < streetJoin.X - .7f && playerPosition.X > streetJoin.X - 5f)
            {
                next = streetJoin;
                label = "Выход на главную улицу";
            }
            else if (TryPhotoBankMainStreetX(z, out var streetX) && Mathf.Abs(playerPosition.X - streetX) <= 3.5f)
            {
                var junction = AgentBAct1Layout.FapBranchAxis[0];
                // Measure to the actual intersection, not a sliding point
                // six metres ahead which can look like a nearer turn.
                next = Mathf.Abs(playerPosition.X - streetX) > 1.7f && Mathf.Abs(z - junction.Y) > 4f
                    ? new(streetX, z + Mathf.Sign(junction.Y - z) * 2f) : junction;
                label = next == junction ? "Поворот к ФАПу" : "На улицу Тукая";
            }
            else return false;
        }

        waypoint = new Vector3(next.X, AgentBAct1HeightField.CollisionGround(next.X, next.Y) + .05f, next.Y);
        return true;

        // Aim at the visible bend, but count down to the named destination.
        float RemainingDistance(Vector2[] path, int bend)
        {
            var metres = position.DistanceTo(path[bend]);
            var step = returning ? -1 : 1;
            for (var i = bend + step; i >= 0 && i < path.Length; i += step)
                metres += path[i - step].DistanceTo(path[i]);
            return metres;
        }
    }

    private static bool TryPhotoBankMainStreetX(float z, out float x)
    {
        var road = AgentBAct1Layout.MainRoadAxis;
        for (var index = 0; index < road.Length - 1; index++)
        {
            var a = road[index]; var b = road[index + 1];
            if (z > a.Y || z < b.Y) continue;
            x = Mathf.Lerp(a.X, b.X, (z - a.Y) / (b.Y - a.Y));
            return true;
        }
        x = 0f;
        return false;
    }

    private void AddPhotoBankApproach(Node3D core)
    {
        var bank = new Node3D { Name = "PhotoBankApproach", Visible = false };
        bank.SetMeta("presentationRole", "fullgame PhotoWorlds winter bank approach, separate from the collapsed village bridge");
        bank.SetMeta("routeId", "pw-bank-approach");
        bank.SetMeta("collisionOwner", "terrain plus authored approach surfaces and timber");
        core.AddChild(bank);

        AddPhotoBankTrail(bank);

        var entry = PhotoBankApproachEntryPosition;
        var entryX = entry.X;
        var entryZ = entry.Z;

        // E-BANK source relation, mapped from W02Controller.BuildOldApproach:
        // source origin (34.6, 63.5) maps to the near winter post at
        // (RavineCentre(entryZ)-4.3, entryZ). Reflect source X across that
        // anchor and preserve source Z offsets: x'=nearX-(x-34.6),
        // z'=entryZ+(z-63.5). The source (-.62,+.85) m post step therefore
        // becomes (+.62,+.85) m: seven single-file posts over a 6.3 m diagonal,
        // followed by the same four slanted broken boards. The near post is
        // 3.10 m in front of BankEntry (entry is centre-7.4; post is centre-4.3),
        // outside its 1.2 m safe-stance radius. At all seven posts the mapped
        // X offset stays within the ravine's 4.6 m half-width; the far post is
        // still 1.21 m west of the local centreline, so this is not a crossing.
        // Each post embeds 0.25 m into CollisionGround. With source tilts up to
        // 11 degrees and the minimum 0.28 m source exposure, its rotated top
        // remains at least 0.41 m above the anchor's CollisionGround sample.
        const float sourcePileOriginX = 34.6f;
        const float sourcePileOriginZ = 63.5f;
        var nearPileX = (float)AgentBAct1HeightField.RavineCentre(entryZ) - 4.3f;
        Vector2 MapOldApproach(float x, float z) => new(
            nearPileX - (x - sourcePileOriginX),
            entryZ + (z - sourcePileOriginZ));

        var sourceRandom = new Random(20261017);
        Vector3 nearPileTop = default;
        var landingDatum = 0f;
        // The individual timbers remain the observation targets. Only the
        // exposed end grain is shared, in the bank's coordinate system.
        var timbers = new BankTimbers(Vector3.Left);
        for (var pile = 0; pile < 7; pile++)
        {
            var sourceX = sourcePileOriginX - .62f * pile;
            var sourceZ = sourcePileOriginZ + .85f * pile;
            var mapped = MapOldApproach(sourceX, sourceZ);
            var floor = AgentBAct1HeightField.CollisionGround(mapped.X, mapped.Y);
            var sourceAboveWater = .28f + (float)sourceRandom.NextDouble() * .34f;
            var winterIceDatum = Mathf.Max(floor, (float)AgentBAct1HeightField.Ground(mapped.X, mapped.Y)) + .14f;
            // The first three piles supported the same landing. Their tops
            // used to follow the steep riverbed down behind the bank fence.
            if (pile == 0) landingDatum = winterIceDatum;
            var topY = (pile < 3 ? Mathf.Max(landingDatum, winterIceDatum) : winterIceDatum) + sourceAboveWater;
            var sourceTilt = new Vector3(
                4f * ((pile % 3) - 1),
                20f * pile,
                5f + 4f * ((pile % 4) - 1.5f));
            var actualTop = AddPhotoBankPile(bank, $"OldApproachPile{pile + 1}",
                mapped.X, mapped.Y, floor - .25f, topY, sourceTilt, timbers);
            if (pile == 0) nearPileTop = actualTop;
        }

        for (var board = 0; board < 4; board++)
        {
            var sourceX = 33.2f - board * .55f;
            var sourceZ = 64.1f + .35f * board;
            var mapped = MapOldApproach(sourceX, sourceZ);
            var floor = AgentBAct1HeightField.CollisionGround(mapped.X, mapped.Y);
            var winterIceDatum = Mathf.Max(floor, (float)AgentBAct1HeightField.Ground(mapped.X, mapped.Y)) + .14f;
            var centerY = winterIceDatum + .10f + board * .04f;
            var sourceRotation = new Vector3(56f + board * 6f, 24f - board * 9f, 14f);
            AddPhotoBankBrokenBoard(bank, $"OldApproachBrokenBoard{board + 1}",
                new Vector3(mapped.X, centerY, mapped.Y), sourceRotation, timbers);
        }
        timbers.AddCuts(bank, PainterlyMaterialLibrary.ForColor("a37c54", "wood_cut", sheltered: true));

        var entryMarker = new Marker3D
        {
            Name = "BankEntry",
            Position = entry,
            RotationDegrees = new Vector3(0f, PhotoBankApproachEntryYawDegrees, 0f)
        };
        bank.AddChild(entryMarker);

        AddBankMarker(bank, "OldPilesWitness", nearPileTop);

        var returnZ = entryZ + .95f;
        var returnX = PhotoBankTrailX(returnZ);
        AddBankMarker(bank, "BankReturnWitness", new Vector3(returnX,
            AgentBAct1HeightField.CollisionGround(returnX, returnZ) + .05f, returnZ));

        var leafGround = AgentBAct1HeightField.CollisionGround(entryX - 1.4f, entryZ);
        var twigBase = new Vector3(entryX - 1.4f, leafGround + .015f, entryZ);
        var twigTip = twigBase + new Vector3(-.11f, .55f, .08f);
        AddBankTimber(bank, "PersistentLeafTwig", twigBase, twigTip, .025f, "514336");
        var leafPivot = new Node3D
        {
            Name = "PersistentLeafRevealPivot",
            Position = twigTip,
            RotationDegrees = new Vector3(12f, 18f, -27f),
            Visible = false
        };
        leafPivot.SetMeta("physicalSubject", "single seasonal leaf revealed on a bare winter twig, then moved to its snow landing");
        bank.AddChild(leafPivot);

        var leaf = new MeshInstance3D
        {
            Name = "PersistentWinterLeaf",
            Mesh = BuildPersistentLeafMesh(),
            MaterialOverride = PainterlyMaterialLibrary.ForColor("5d7351", "foliage")
        };
        leaf.SetMeta("physicalSubject", "thin asymmetrical leaf blade with a tapered tip and folded midrib ridge");
        leafPivot.AddChild(leaf);
        leafPivot.AddChild(new MeshInstance3D
        {
            Name = "PersistentLeafMidrib",
            Mesh = BuildPersistentLeafMidribMesh(),
            MaterialOverride = PainterlyMaterialLibrary.ForColor("89926b", "foliage")
        });
        var leafWitnessLocal = new Vector3(.17f, .004f, .014f);
        var leafWitness = new Marker3D
        {
            Name = "LeafInteractionWitness",
            Position = leafWitnessLocal
        };
        leafPivot.AddChild(leafWitness);
        AddBankMarker(bank, "LeafWitness", leafPivot.Transform * leafWitnessLocal);

        var landingX = entryX - 2.0f;
        var landingZ = entryZ + .35f;
        var landing = AddBankMarker(bank, "LeafLanding", new Vector3(landingX,
            AgentBAct1HeightField.CollisionGround(landingX, landingZ) + .012f, landingZ));
        landing.RotationDegrees = new Vector3(-90f, 28f, 0f);

        var meetingX = entryX - 2.3f;
        var meetingZ = entryZ - 1.4f;
        var meetingPosition = new Vector3(meetingX,
            AgentBAct1HeightField.CollisionGround(meetingX, meetingZ) + .05f, meetingZ);
        var towardTwig = twigTip - meetingPosition;
        var meeting = AddBankMarker(bank, "AlsuMeeting", meetingPosition);
        // The existing NPC gait and conversation owner face local +Z.
        meeting.RotationDegrees = new Vector3(0f,
            Mathf.RadToDeg(Mathf.Atan2(towardTwig.X, towardTwig.Z)), 0f);

        // The presence owner is attached after its direct markers are stable.
        bank.AddChild(new PhotoBankApproachPresence { Name = "PhotoBankApproachPresence" });
    }

    private static void AddPhotoBankTrail(Node3D bank)
    {
        using var centerline = new Curve3D { BakeInterval = .3f };
        foreach (var point in BankTrailAxis)
            centerline.AddPoint(new Vector3(point.X, 0f, point.Y));

        var trail = AddVisualLandformSurface(bank, "PhotoBankApproachTrail", 1.8f, .018f,
            centerline.GetBakedLength(), Vector3.Zero, "cbd3d8", "snow_trampled", 0f,
            conformToTerrain: true, centerline: centerline);
        trail.SetMeta("visualOnly", false);
        trail.SetMeta("terrainRole", "packed-snow approach conformed to the shared terrain collision");
        trail.SetMeta("collisionOwner", "PhotoBankApproachTrailBody");
        var contact = new StaticBody3D { Name = "PhotoBankApproachTrailBody", CollisionLayer = 0u, CollisionMask = 0u };
        contact.SetMeta("collisionOwner", "PhotoBankApproachTrail");
        contact.SetMeta("footstepSurface", "snow_packed");
        contact.AddToGroup("photo_bank_approach_collision");
        trail.AddChild(contact);
        contact.AddChild(new CollisionShape3D
        {
            Name = "PhotoBankApproachTrailContact",
            Shape = trail.Mesh!.CreateTrimeshShape()
        });
    }

    private static Marker3D AddBankMarker(Node3D parent, string name, Vector3 position)
    {
        var marker = new Marker3D { Name = name, Position = position };
        marker.SetMeta("routeId", "pw-bank-approach");
        parent.AddChild(marker);
        return marker;
    }

    private static ArrayMesh BuildPersistentLeafMesh()
    {
        ReadOnlySpan<float> x = [0f, .052f, .118f, .190f, .258f, .320f];
        ReadOnlySpan<float> halfWidth = [0f, .036f, .061f, .057f, .031f, 0f];
        ReadOnlySpan<float> curve = [0f, .003f, -.004f, .006f, .001f, 0f];
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        for (var section = 0; section < x.Length - 1; section++)
        {
            var left = new Vector3(x[section], curve[section] - halfWidth[section], 0f);
            var ridge = new Vector3(x[section], curve[section], .008f);
            var right = new Vector3(x[section], curve[section] + halfWidth[section], 0f);
            var nextLeft = new Vector3(x[section + 1], curve[section + 1] - halfWidth[section + 1], 0f);
            var nextRidge = new Vector3(x[section + 1], curve[section + 1], .008f);
            var nextRight = new Vector3(x[section + 1], curve[section + 1] + halfWidth[section + 1], 0f);
            var u = (float)section / (x.Length - 1);
            var nextU = (float)(section + 1) / (x.Length - 1);
            AddDoubleSidedLeafTriangle(surface, left, nextLeft, ridge, new(u, 0f), new(nextU, 0f), new(u, .5f));
            AddDoubleSidedLeafTriangle(surface, ridge, nextLeft, nextRidge, new(u, .5f), new(nextU, 0f), new(nextU, .5f));
            AddDoubleSidedLeafTriangle(surface, ridge, nextRidge, right, new(u, .5f), new(nextU, .5f), new(u, 1f));
            AddDoubleSidedLeafTriangle(surface, right, nextRidge, nextRight, new(u, 1f), new(nextU, .5f), new(nextU, 1f));
        }
        return surface.Commit();
    }

    private static ArrayMesh BuildPersistentLeafMidribMesh()
    {
        ReadOnlySpan<float> x = [0f, .052f, .118f, .190f, .258f, .320f];
        ReadOnlySpan<float> width = [.0035f, .0035f, .0032f, .0028f, .0019f, 0f];
        ReadOnlySpan<float> curve = [0f, .003f, -.004f, .006f, .001f, 0f];
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        for (var section = 0; section < x.Length - 1; section++)
        {
            var left = new Vector3(x[section], curve[section] - width[section], .011f);
            var right = new Vector3(x[section], curve[section] + width[section], .011f);
            var nextLeft = new Vector3(x[section + 1], curve[section + 1] - width[section + 1], .011f);
            var nextRight = new Vector3(x[section + 1], curve[section + 1] + width[section + 1], .011f);
            var u = (float)section / (x.Length - 1);
            var nextU = (float)(section + 1) / (x.Length - 1);
            AddDoubleSidedLeafTriangle(surface, left, nextLeft, right, new(u, 0f), new(nextU, 0f), new(u, 1f));
            AddDoubleSidedLeafTriangle(surface, right, nextLeft, nextRight, new(u, 1f), new(nextU, 0f), new(nextU, 1f));
        }
        return surface.Commit();
    }

    private static void AddDoubleSidedLeafTriangle(SurfaceTool surface,
        Vector3 a, Vector3 b, Vector3 c, Vector2 uvA, Vector2 uvB, Vector2 uvC)
    {
        var normal = (b - a).Cross(c - a).Normalized();
        AddLeafVertex(surface, a, uvA, normal);
        AddLeafVertex(surface, b, uvB, normal);
        AddLeafVertex(surface, c, uvC, normal);
        AddLeafVertex(surface, c, uvC, -normal);
        AddLeafVertex(surface, b, uvB, -normal);
        AddLeafVertex(surface, a, uvA, -normal);
    }

    private static void AddLeafVertex(SurfaceTool surface, Vector3 position, Vector2 uv, Vector3 normal)
    {
        surface.SetNormal(normal);
        surface.SetUV(uv);
        surface.AddVertex(position);
    }

    // Both banks show the same wreck from opposite sides. The split faces
    // the walking bank and all the exposed end grain shares one surface.
    internal sealed class BankTimbers(Vector3 towardsBank)
    {
        private readonly BabaiShellSurface _cuts = new(144);

        internal ArrayMesh Pile(Transform3D pose, float height) =>
            PhotoBankPileMesh(pose, height, towardsBank, _cuts);

        internal ArrayMesh Board(Transform3D pose, Vector3 size) =>
            PhotoBankBrokenBoardMesh(pose, size, _cuts);

        internal void AddCuts(Node3D bank, Material wood) => bank.AddChild(new MeshInstance3D
        {
            Name = "BankTimberCuts",
            Mesh = _cuts.Build(),
            MaterialOverride = wood,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private static Vector3 AddPhotoBankPile(Node3D parent, string name,
        float x, float z, float bottomY, float topY, Vector3 sourceRotationDegrees, BankTimbers timbers)
    {
        var height = topY - bottomY;
        var center = new Vector3(x, bottomY + height * .5f, z);
        var basis = ReflectOldApproachBasis(sourceRotationDegrees);
        var pose = new Transform3D(basis, center);
        var visual = new MeshInstance3D
        {
            Name = name,
            Transform = pose,
            Mesh = timbers.Pile(pose, height),
            MaterialOverride = PainterlyMaterialLibrary.ForColor("514132", "wood")
        };
        visual.SetMeta("physicalSubject", "single salvaged timber pile from the old approach, embedded in the winter ravine ice");
        parent.AddChild(visual);

        var body = new StaticBody3D
        {
            Name = name + "Body",
            Transform = pose,
            CollisionLayer = 0u,
            CollisionMask = 0u
        };
        body.SetMeta("collisionOwner", name);
        body.SetMeta("footstepSurface", "wood");
        body.AddToGroup("photo_bank_approach_collision");
        body.AddChild(new CollisionShape3D
        {
            Name = name + "Contact",
            Shape = new CylinderShape3D { Radius = .155f, Height = height }
        });
        parent.AddChild(body);

        // The witness is on the rendered, rotated top end, not a nearby free-space marker.
        return center + basis.Y.Normalized() * (height * .5f);
    }

    private static ArrayMesh PhotoBankPileMesh(Transform3D pose, float height, Vector3 towardsBank, BabaiShellSurface cuts)
    {
        const int count = 12;
        var wood = new BabaiShellSurface(42);
        var top = Vector3.Up * (height * .5f);
        var bankSide = pose.Basis.Inverse() * towardsBank;
        var split = (count + Mathf.FloorToInt(Mathf.Atan2(bankSide.Z, bankSide.X) * count / Mathf.Tau)) % count;
        (Vector3 Foot, Vector3 Rim, Vector3 Cap) Section(int i)
        {
            var angle = (i % count) * Mathf.Tau / count;
            var radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            var wear = Mathf.Sin(3f * angle + pose.Origin.Z * 4f);
            // Snow stays on the exposed centre. A chipped bevel leaves an
            // irregular band of end grain inside the old 12 cm head radius.
            return (radial * .155f - top, radial * .12f + top - Vector3.Up * (.019f + .008f * wear),
                radial * (.081f + .013f * wear + .006f * Mathf.Cos(angle)) + top - Vector3.Up * .003f);
        }

        void Bevel(Vector3 a, Vector3 b, Vector3 c, Vector3 d) =>
            cuts.Quad(pose * a, pose * b, pose * c, pose * d, pose.Basis.Y, pose * top);

        var a = Section(0);
        for (var i = 0; i < count; i++)
        {
            var b = Section(i + 1);
            var outward = (a.Foot + b.Foot + 2f * top).Normalized();
            wood.Quad(-top, a.Foot, b.Foot, -top, Vector3.Down);
            wood.Quad(top, a.Cap, b.Cap, top, Vector3.Up);
            if (i != split)
            {
                wood.Quad(a.Foot, b.Foot, b.Rim, a.Rim, outward);
                Bevel(a.Rim, b.Rim, b.Cap, a.Cap);
            }
            else
            {
                // A drying split tapers shut down the shaft. Its two inner
                // faces catch different light without a painted black stripe.
                var middle = (a.Rim + b.Rim) * .5f;
                var tip = middle.Lerp((a.Foot + b.Foot) * .5f, .29f / height);
                var left = a.Rim.Lerp(b.Rim, .39f);
                var right = a.Rim.Lerp(b.Rim, .61f);
                var notch = middle - outward * .016f;
                var grain = (a.Cap + b.Cap) * .5f;
                var tangent = b.Rim - a.Rim;
                wood.Quad(a.Foot, b.Foot, tip, a.Foot, outward);
                wood.Quad(a.Foot, tip, left, a.Rim, outward);
                wood.Quad(b.Foot, b.Rim, right, tip, outward);
                wood.Quad(tip, left, notch, tip, tangent);
                wood.Quad(tip, notch, right, tip, -tangent);
                Bevel(a.Rim, left, grain, a.Cap);
                Bevel(left, notch, grain, left);
                Bevel(notch, right, grain, notch);
                Bevel(right, b.Rim, b.Cap, grain);
            }
            a = b;
        }
        return wood.Build();
    }

    private static void AddPhotoBankBrokenBoard(Node3D parent, string name,
        Vector3 center, Vector3 sourceRotationDegrees, BankTimbers timbers)
    {
        var basis = ReflectOldApproachBasis(sourceRotationDegrees);
        var pose = new Transform3D(basis, center);
        var size = new Vector3(.17f, .05f, 1.5f);
        var visual = new MeshInstance3D
        {
            Name = name,
            Transform = pose,
            Mesh = timbers.Board(pose, size),
            MaterialOverride = PainterlyMaterialLibrary.ForColor("806f5c", "wood")
        };
        visual.SetMeta("physicalSubject", "one of the four broken diagonal boards preserved from the old bank approach");
        parent.AddChild(visual);

        var body = new StaticBody3D
        {
            Name = name + "Body",
            Transform = pose,
            CollisionLayer = 0u,
            CollisionMask = 0u
        };
        body.SetMeta("collisionOwner", name);
        body.SetMeta("footstepSurface", "wood");
        body.AddToGroup("photo_bank_approach_collision");
        body.AddChild(new CollisionShape3D
        {
            Name = name + "Contact",
            Shape = new BoxShape3D { Size = size }
        });
        parent.AddChild(body);
    }

    private static ArrayMesh PhotoBankBrokenBoardMesh(Transform3D pose, Vector3 size, BabaiShellSurface cuts)
    {
        var half = size * .5f;
        var upEnd = pose.Basis.Z.Y > 0f ? 1f : -1f;
        var wear = 1f + .21f * Mathf.Sin(pose.Origin.X * 5.2f);
        // Only the two corners of the higher end have splintered. The
        // centre line used by the observation rays spans the full 1.5 m.
        ReadOnlySpan<Vector2> profile =
        [
            new(-half.X, .124f * wear), new(-.064f, .028f), new(-.051f, .062f * wear),
            new(-.031f, 0), new(.026f, 0), new(.045f, .079f / wear),
            new(.061f, .036f), new(half.X, .103f / wear)
        ];
        var wood = new BabaiShellSurface(25);
        var down = Vector3.Down * size.Y;
        // From the bank the tilted boards are almost edge-on. Let each
        // break run a short, tapering distance along the exposed edge.
        void Edge(Vector3 heel, Vector3 end, Vector3 normal)
        {
            var start = end.Lerp(heel, (normal.X < 0f ? .26f : .15f) * wear);
            var chip = end + down * .44f;
            wood.Quad(heel, start, chip, heel + down, normal);
            wood.Quad(heel + down, chip, end + down, heel + down, normal);
            cuts.Quad(pose * start, pose * end, pose * chip, pose * start, pose.Basis * normal, pose * end);
        }
        for (var i = 1; i < profile.Length; i++)
        {
            var a = profile[i - 1];
            var b = profile[i];
            var heelA = new Vector3(a.X, half.Y, -upEnd * half.Z);
            var heelB = new Vector3(b.X, half.Y, -upEnd * half.Z);
            var endA = new Vector3(a.X, half.Y, upEnd * (half.Z - a.Y));
            var endB = new Vector3(b.X, half.Y, upEnd * (half.Z - b.Y));
            wood.Quad(heelA + down, heelB + down, endB + down, endA + down, Vector3.Down);
            wood.Quad(heelA, heelB, heelB + down, heelA + down, Vector3.Forward * upEnd);
            if (i == 1) Edge(heelA, endA, Vector3.Left);
            if (i == profile.Length - 1) Edge(heelB, endB, Vector3.Right);
            cuts.Quad(pose * endA, pose * endB, pose * (endB + down), pose * (endA + down),
                pose.Basis.Z * upEnd, pose * new Vector3(0, 0, upEnd * half.Z));
            wood.Quad(heelA, heelB, endB, endA, Vector3.Up);
        }
        return wood.Build();
    }

    private static Basis ReflectOldApproachBasis(Vector3 sourceRotationDegrees)
    {
        // Positions are reflected across X. Apply the same reflection to the source pose,
        // then reflect the symmetric local X axis so Godot receives a proper rotation basis.
        var source = Basis.FromEuler(sourceRotationDegrees * Mathf.DegToRad(1f));
        static Vector3 ReflectX(Vector3 value) => new(-value.X, value.Y, value.Z);
        return new Basis(-ReflectX(source.X), ReflectX(source.Y), ReflectX(source.Z));
    }

    private static void AddBankTimber(Node3D parent, string name, Vector3 from, Vector3 to, float radius, string colour)
    {
        var axis = to - from;
        if (axis.LengthSquared() <= .0001f) return;
        var up = axis.Normalized();
        var side = Mathf.Abs(up.Dot(Vector3.Forward)) > .9f ? Vector3.Right : Vector3.Forward;
        var x = side.Cross(up).Normalized();
        var z = x.Cross(up).Normalized();
        var transform = new Transform3D(new Basis(x, up, z), (from + to) * .5f);
        var mesh = new CylinderMesh
        {
            TopRadius = radius * .72f,
            BottomRadius = radius,
            Height = axis.Length(),
            RadialSegments = 10,
            Rings = 1
        };
        var visual = new MeshInstance3D
        {
            Name = name,
            Transform = transform,
            Mesh = mesh,
            MaterialOverride = PainterlyMaterialLibrary.ForColor(colour, "wood")
        };
        visual.SetMeta("physicalSubject", "weathered timber support of the older bank approach");
        parent.AddChild(visual);

        var body = new StaticBody3D
        {
            Name = name + "Body",
            Transform = transform,
            CollisionLayer = 0u,
            CollisionMask = 0u
        };
        body.SetMeta("collisionOwner", visual.GetPath().ToString());
        body.SetMeta("footstepSurface", "wood");
        body.AddToGroup("photo_bank_approach_collision");
        body.AddChild(new CollisionShape3D
        {
            Shape = new CylinderShape3D { Radius = radius * .9f, Height = axis.Length() }
        });
        parent.AddChild(body);
    }
}
