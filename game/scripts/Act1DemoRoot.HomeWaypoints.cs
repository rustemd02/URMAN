using System;
using System.Collections.Generic;
using Godot;
using static Urman.Godot.BabaiHousePlan;

namespace Urman.Godot;

public partial class Act1DemoRoot
{
    private const float StairDoorZ = StairStart + StairWidth * .5f;
    private const float UpperFloor = Storey + .05f;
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

    private static bool TryGetHomeStoreyWaypoint(Node3D home, Vector3 player, Node3D target,
        out Vector3 waypoint, out string label)
    {
        waypoint = default;
        label = string.Empty;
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
            // Clear the lobby return before aiming at the family or the stairs.
            // From the changing bench, line up on the lobby side of the jamb.
            var inLobby = feet.X < LobbyEast && feet.Z > LobbyBack;
            var offset = Mathf.Abs(feet.X - LobbyAxis);
            var inOpening = offset < LobbyPassage * .5f && feet.Z > walk[0].Z + .12f;
            if (!exit && (bedroom || goal.X > LobbyEast || goal.Z < LobbyBack) && (inLobby || inOpening))
            {
                label = "Пройдите в зал";
                waypoint = home.ToGlobal(inLobby && offset > LobbyPassage * .5f - .40f
                    ? StyleBenchmarkInteriorFactory.Entry : walk[0]);
                return true;
            }
            // Turn along the aisle before approaching Mansur or the book.
            // A diagonal straight to the table runs through Gulsina's place.
            if (!exit && !bedroom && goal.X > walk[1].X && goal.Z < LobbyBack
                && feet.X > ZalWest && feet.X < walk[1].X - .17f && feet.Z > .10f && feet.Z < LobbyBack)
            {
                label = "Пройдите в зал";
                waypoint = home.ToGlobal(walk[1]);
                return true;
            }
            var atLobby = offset < .30f || inLobby;
            if (!bedroom && (feet.Z < 1.5f || feet.X < .55f)
                && (!exit || atLobby || feet.Z < 0f)) return false;
            if (bedroom && feet.X > 1.65f && feet.Z < 1.55f)
            {
                // Reach the aisle beside the daybed before turning towards
                // the stair door. Its eastern side is a separate passage.
                label = "К лестнице наверх";
                waypoint = home.ToGlobal(feet.X > 4f ? new Vector3(4.60f, .05f, StairDoorZ)
                    : new Vector3(1.94f, .05f, feet.X > 2.03f ? -1.43f : walk[3].Z));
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
        if (next < 0 || next >= walk.Count || (bedroom && !pc && next == walk.Count - 1)) return false;
        label = upstairs
            ? !bedroom ? "К лестнице вниз" : next <= BedroomTurn + 1 ? "В спальню" : pc ? "К компьютеру" : "К полке"
            : bedroom ? "К лестнице наверх" : exit ? "К выходу из дома" : "Пройдите в зал";
        waypoint = home.ToGlobal(walk[next]);
        return true;
    }
}
