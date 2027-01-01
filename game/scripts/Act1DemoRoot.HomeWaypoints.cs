using System;
using System.Collections.Generic;
using Godot;
using static Urman.Godot.BabaiHousePlan;

namespace Urman.Godot;

public partial class Act1DemoRoot
{
    private const float StairDoorZ = StairStart + StairWidth * .5f;
    private const float UpperFloor = Storey + .05f;
    private const float LobbyClearance = .40f; // 35 cm capsule plus room to turn past the jamb
    private const int StairFoot = 6, StairHead = 9, BedroomTurn = 13;

    // Standing points in house_old_pc. The same passage works in reverse
    // when the next task takes the player back to the family or the yard.
    internal static IReadOnlyList<Vector3> HomePcWalk { get; } = Array.AsReadOnly<Vector3>(
    [
        new(LobbyAxis, .05f, .60f), new(-.65f, .05f, .60f),
        new(.38f, .05f, 1.78f), new(1.75f, .05f, 1.78f),
        new(1.75f, .05f, StairDoorZ), new(4f, .05f, StairDoorZ),
        new(StairX, .05f, StairDoorZ),
        new(StairX, StairRise, StairStart - StairTread * .5f),
        new(StairX, Storey, StairEnd),
        new(StairX, UpperFloor, StairEnd - .70f), new(4.32f, UpperFloor, StairEnd - .70f),
        new(-1.05f, UpperFloor, -1.55f), new(-1.60f, UpperFloor, -1.55f),
        new(-2.70f, UpperFloor, -1.55f), new(-2.70f, UpperFloor, -3.25f),
        new(-2.70f, UpperFloor, -3.90f), new(StyleBenchmarkInteriorFactory.PcApproach.X, UpperFloor, -3.90f),
        StyleBenchmarkInteriorFactory.PcApproach
    ]);

    // Each family conversation has its own target at the same seat.
    private static bool IsGulsinaTarget(Vector3 localTarget) =>
        localTarget.DistanceSquaredTo(StyleBenchmarkInteriorFactory.GulsinaTalkAnchor) < .02f * .02f;

    private static Vector3? HomeKitchenAisle(Vector3 feet)
    {
        if (feet.Z < ZalBack)
        {
            // Clear the basin on its west side before turning through the door.
            const float basinAisle = WashroomWest + .45f;
            if (feet.X > WashroomWest && Mathf.Abs(feet.Z - WashroomDoorZ) > .12f)
            {
                var northOfBasin = feet.Z < -6.12f && feet.X > basinAisle + .03f;
                return new Vector3(basinAisle, .05f, northOfBasin ? -6.62f : WashroomDoorZ);
            }

            // Round the nearer end of the kitchen table, keeping the north
            // and south aisles clear of the stools until their eastern edge.
            if (feet.X < -1.30f)
            {
                var fromTable = feet.Z - KitchenTableZ;
                var lane = KitchenTableZ + (fromTable < 0f ? -1.105f : 1.105f);
                if (feet.X < Kitchen.X - .43f && Mathf.Abs(fromTable) < 1.025f)
                    return new Vector3(-4.05f, .05f, feet.X > -3.88f ? feet.Z : lane);
                return new Vector3(-1.10f, .05f, lane);
            }
            if ((feet.X > WashroomWest - .45f && feet.Z < WashroomDoorZ + .55f)
                || (feet.X < 1.42f && feet.Z < WashroomDoorZ + .15f))
                return new Vector3(1.60f, .05f, WashroomDoorZ);
            if (feet.X < KitchenDoor - .08f || feet.X > KitchenDoor + .15f || feet.Z < ZalBack - .95f)
                return new Vector3(KitchenDoor, .05f, Mathf.Max(feet.Z, ZalBack - .58f));
        }

        // Stay beside the east end of the family table until past its corner.
        if (feet.X > 1.65f && feet.Z < -1.56f)
            return new Vector3(KitchenDoor, .05f, feet.X > KitchenDoor + .18f ? Mathf.Min(feet.Z, -2.04f) : -1.42f);
        return null;
    }

    private static Vector3? HomeStairAisle(Vector3 feet)
    {
        if (feet.X > 4f) return new Vector3(4.60f, .05f, StairDoorZ);

        // A standing player fits between Mansur and the daybed at X=1.86…2.03.
        // Round the head of the bed first when coming from Rinat's side.
        const float aisleX = 1.94f;
        if (feet.X > 1.99f && feet.Z < -1.12f) return new Vector3(aisleX, .05f, -1.24f);

        // From behind him, move out to the nearer side before heading south.
        // The next point stays on that same side until his contact is clear.
        var mansur = StyleBenchmarkInteriorFactory.MansurAnchor;
        if (feet.Z < mansur.Z - .23f && Mathf.Abs(feet.X - mansur.X) < .66f)
            return new Vector3(feet.X < mansur.X ? HomePcWalk[2].X : aisleX, .05f, .10f);
        if (feet.X > 1.65f) return new Vector3(aisleX, .05f, HomePcWalk[3].Z);
        return null;
    }

    private static bool TryGetHomeStoreyWaypoint(Node3D home, Vector3 player, Node3D target,
        out Vector3 waypoint, out string label, out float? routeDistance)
    {
        waypoint = default;
        label = string.Empty;
        routeDistance = null;
        var feet = home.ToLocal(player);
        var goal = home.ToLocal(target.GlobalPosition);
        var bedroom = goal.Y >= Storey && goal.Y < Loft && goal.X < .08f && goal.Z < -3.25f;
        if (!bedroom && goal.Y >= Storey) return false;
        var pc = bedroom && target.Name == "OldPc";
        var exit = target.Name == "HouseExit";
        var walk = HomePcWalk;

        // Both flights occupy the same XZ. Compare foot height with the
        // actual pitch so that a tread cannot resolve to the floor below it.
        var tread = (StairStart - feet.Z) / StairTread;
        var above = feet.Y - Mathf.Clamp(tread, 0, StairCount) * StairRise;
        var upperFlight = above > Storey * .5f;
        var up = bedroom && !upperFlight;
        // Enter the run as soon as the player turns onto its axis. When
        // leaving, release it early enough to turn away without reacquiring it.
        if (Mathf.Abs(feet.X - StairX) < .26f && feet.Z > StairEnd - (up ? .46f : .65f)
            && feet.Z < StairDoorZ - (up ? .05f : .17f)
            && (Mathf.Abs(above) < .65f || Mathf.Abs(above - Storey) < .65f))
        {
            label = up ? "Поднимитесь на второй этаж" : upperFlight ? "Спуститесь на второй этаж" : "Спуститесь в зал";
            var step = Mathf.FloorToInt(tread) + (up ? 4 : -3);
            var point = step < 0 ? walk[StairFoot] : step >= StairCount ? walk[StairHead]
                : new Vector3(StairX, (step + 1) * StairRise, StairStart - (step + .5f) * StairTread);
            waypoint = home.ToGlobal(upperFlight ? point + Vector3.Up * Storey : point);
            return true;
        }

        if (feet.Y > Storey * 1.5f)
        {
            // The bed and crate stand west of the loft landing.
            label = "Спуститесь на второй этаж";
            var approach = feet.X < ShaftWest
                ? new Vector3(feet.Z > -3.8f ? Mathf.Min(feet.X, 2.30f) : StairX, Loft + .05f, -4.05f)
                : walk[StairHead - 1] + Vector3.Up * Storey;
            waypoint = home.ToGlobal(approach);
            return true;
        }

        var upstairs = feet.Y > Storey * .5f;
        if (upstairs && feet.X > 3.42f && feet.Z > StairEnd - .15f)
        {
            // The upper return is separated from the stair by a balustrade.
            label = "К лестничной площадке";
            var turn = walk[StairHead + 1];
            waypoint = home.ToGlobal(feet.X > 4.77f && feet.Z > ShaftSouth ? turn with { Z = StairDoorZ } : turn);
            return true;
        }

        if (!upstairs)
        {
            if (feet.X < 4f && (bedroom || goal.Z > ZalBack) && HomeKitchenAisle(feet) is { } passage)
            {
                label = feet.Z < ZalBack ? "Пройдите в зал" : "Обойдите стол";
                waypoint = home.ToGlobal(passage);
                return true;
            }
            // From the kitchen side, pass south of the chair before aiming
            // across the hall at Gulsina or turning back to the lobby.
            if (!bedroom && goal.X < walk[1].X && goal.Z > -1f
                && feet.X > walk[2].X && feet.X < 4f && feet.Z < 0f)
            {
                label = exit ? "К выходу из дома" : IsGulsinaTarget(goal) ? "К Гөлсинә" : "К столу";
                waypoint = home.ToGlobal(new Vector3(0f, .05f, .12f));
                return true;
            }

            // Clear the lobby return before aiming at the family or the stairs.
            // From the changing bench, line up on the lobby side of the jamb.
            var inLobby = feet.X < LobbyEast && feet.Z > LobbyBack;
            var offset = Mathf.Abs(feet.X - LobbyAxis);
            var inOpening = offset < LobbyPassage * .5f && feet.Z > walk[0].Z + .12f;
            // Beside the chest, the nearest leg points diagonally through
            // SeniReturn. Follow the wall back to the carpet until the whole
            // capsule clears the near face of the 12 cm partition.
            if (exit && feet.X >= LobbyEast && feet.X < walk[1].X && feet.Z > LobbyBack - .06f - LobbyClearance)
            {
                waypoint = home.ToGlobal(walk[0] with { X = feet.X });
                label = "К выходу из дома";
                return true;
            }
            var carryingAlbum = target.Name == "PhotoWorldFamilyBookTarget";
            if (carryingAlbum && inOpening && !inLobby)
            {
                // Once the player can round the jamb, lead along the carpet
                // towards the tea tray instead of back to the doorway centre.
                var jamb = new Vector2(LobbyAxis + LobbyPassage * .5f, LobbyBack - .06f);
                var nearest = Geometry2D.GetClosestPointToSegment(jamb,
                    new Vector2(feet.X, feet.Z), new Vector2(walk[1].X, walk[1].Z));
                inOpening = nearest.DistanceSquaredTo(jamb) < .35f * .35f;
            }
            if (!exit && (bedroom || goal.X > LobbyEast || goal.Z < LobbyBack) && (inLobby || inOpening))
            {
                label = carryingAlbum && !inLobby ? "К столу" : "Пройдите в зал";
                var throughDoor = carryingAlbum && !inLobby
                    ? walk[0] with { X = Mathf.Clamp(feet.X, LobbyAxis, LobbyAxis + LobbyPassage * .5f - .40f) } : walk[0];
                waypoint = home.ToGlobal(inLobby && offset > LobbyPassage * .5f - .40f
                    ? StyleBenchmarkInteriorFactory.Entry : throughDoor);
                return true;
            }
            // Turn along the aisle before approaching Mansur or the book.
            // A diagonal straight to the table runs through Gulsina's place.
            if (!exit && !bedroom && goal.X > walk[1].X && goal.Z < LobbyBack
                && feet.X > ZalWest && feet.X < walk[1].X - .17f && feet.Z > .10f && feet.Z < LobbyBack)
            {
                // After speaking to Gulsina the player may already be past
                // the turn. Don't point back at the doorway from a clear aisle.
                if (carryingAlbum)
                {
                    var from = new Vector2(feet.X, feet.Z);
                    var to = new Vector2(goal.X, goal.Z);
                    bool Clears(Vector3 anchor)
                    {
                        var centre = new Vector2(anchor.X, anchor.Z);
                        return centre.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(centre, from, to))
                            > .66f * .66f;
                    }
                    if (Clears(StyleBenchmarkInteriorFactory.GulsinaAnchor)
                        && Clears(StyleBenchmarkInteriorFactory.FamilyChairAnchor)) return false;
                    label = "К столу";
                }
                else label = target.Name == "MansurNpc" ? "К бабаю" : "Пройдите в зал";
                waypoint = home.ToGlobal(walk[1]);
                return true;
            }
            // Once aligned with the opening, aim through it at the visible
            // door. The last approach point is beside the player at this turn.
            var atLobby = offset < .30f || inLobby;
            if (exit && feet.Z >= walk[0].Z - .3f && feet.Z <= LobbyBack && goal.Z > LobbyBack)
            {
                // Check the line to the door where it crosses the jamb. On a
                // diagonal approach the player's current X can still be outside.
                var jambX = Mathf.Lerp(feet.X, goal.X, (LobbyBack - feet.Z) / (goal.Z - feet.Z));
                atLobby |= Mathf.Abs(jambX - LobbyAxis) <= LobbyPassage * .5f - LobbyClearance;
            }
            if (!bedroom && (feet.Z < 1.5f || feet.X < .55f)
                && (!exit || atLobby || (feet.Z < 0f && feet.X < walk[1].X)))
            {
                if (!exit) return false;
                // Keep the same door destination while the authored interior
                // route hands over from the hall to the final approach.
                waypoint = target.GlobalPosition;
                label = "К выходу из дома";
                return true;
            }
            if (bedroom && feet.Z < 1.55f && HomeStairAisle(feet) is { } aisle)
            {
                label = "К лестнице наверх";
                waypoint = home.ToGlobal(aisle);
                return true;
            }
        }

        // Restrict projection to the current room and floor. In particular
        // the shelf and the computer sit just behind the bedroom partition.
        var first = upstairs ? StairHead : 0;
        var last = upstairs ? walk.Count - (bedroom && !pc ? 2 : 1) : StairFoot;
        if (upstairs && feet.Z > walk[BedroomTurn + 1].Z) last = BedroomTurn + 1;
        var closest = float.PositiveInfinity;
        var remaining = float.PositiveInfinity;
        var next = first;
        for (var i = first; i < last; i++)
        {
            var leg = walk[i + 1] - walk[i];
            var t = Mathf.Clamp((feet - walk[i]).Dot(leg) / leg.LengthSquared(), 0f, 1f);
            var distance = feet.DistanceSquaredTo(walk[i] + leg * t);
            if (distance >= closest) continue;
            closest = distance;
            remaining = (bedroom ? 1f - t : t) * leg.Length();
            next = bedroom ? i + 1 : i;
        }
        // Step past a reached corner in the intended direction, even at
        // the shared endpoint of two legs or following a mid-flight load.
        if (remaining < .17f && closest < .27f * .27f) next += bedroom ? 1 : -1;
        if (next < 0 || next >= walk.Count || (bedroom && !pc && next == walk.Count - 1))
        {
            if (!exit) return false;
            waypoint = target.GlobalPosition;
            label = "К выходу из дома";
            return true;
        }
        label = upstairs
            ? !bedroom ? "К лестнице вниз" : next <= BedroomTurn + 1 ? "В спальню" : pc ? "К компьютеру" : "К полке"
            : bedroom ? "К лестнице наверх" : exit ? "К выходу из дома" : "Пройдите в зал";
        if (exit && !upstairs) routeDistance = HomeExitRouteDistance(feet, goal, walk);
        waypoint = home.ToGlobal(walk[next]);
        return true;
    }

    private static float HomeExitRouteDistance(Vector3 feet, Vector3 goal, IReadOnlyList<Vector3> walk)
    {
        // Once the player has reached the entrance lobby, the exit is directly
        // ahead of the same doorway route. Projecting back to HomePcWalk[0]
        // first adds a false detour through the hall (the door can read 6 m
        // while it is already in reach).
        var lobbyOffset = Mathf.Abs(feet.X - LobbyAxis);
        var inLobby = feet.X < LobbyEast && feet.Z > LobbyBack;
        var atLobby = lobbyOffset < .30f || inLobby;
        if (feet.Z >= walk[0].Z - .3f && feet.Z <= LobbyBack && goal.Z > LobbyBack)
        {
            var jambX = Mathf.Lerp(feet.X, goal.X, (LobbyBack - feet.Z) / (goal.Z - feet.Z));
            atLobby |= Mathf.Abs(jambX - LobbyAxis) <= LobbyPassage * .5f - LobbyClearance;
        }
        if (feet.Y < Storey * .5f && (feet.Z < 1.5f || feet.X < .55f)
            && (atLobby || (feet.Z < 0f && feet.X < walk[1].X)))
            return feet.DistanceTo(goal);

        var closest = float.PositiveInfinity;
        var remaining = float.PositiveInfinity;
        for (var i = 0; i < walk.Count - 1; i++)
        {
            var leg = walk[i + 1] - walk[i];
            var t = Mathf.Clamp((feet - walk[i]).Dot(leg) / leg.LengthSquared(), 0f, 1f);
            var point = walk[i] + leg * t;
            var distance = feet.DistanceTo(point);
            if (distance >= closest) continue;

            closest = distance;
            var alongToLobby = t * leg.Length();
            for (var previous = i - 1; previous >= 0; previous--)
                alongToLobby += walk[previous + 1].DistanceTo(walk[previous]);
            remaining = distance + alongToLobby
                + walk[0].DistanceTo(StyleBenchmarkInteriorFactory.Entry)
                + StyleBenchmarkInteriorFactory.Entry.DistanceTo(goal);
        }
        return remaining;
    }
}
