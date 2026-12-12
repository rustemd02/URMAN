using System.Text.Json;
using Godot;
using Urman.Core.Narrative;

namespace Urman.Godot;

/// <summary>
/// Daily routines of authored characters (URMAN Studio, spec NPC02, NPC03, A13).
/// Act I has no free-running clock: a routine block's "time" is a story
/// condition over the one runtime state (a story moment, a quest), so the
/// first block whose condition holds is where the character is. The character
/// walks its drawn route there and then does the block's activity. A route
/// that is blocked never leaves the story waiting: the block's own policy
/// decides (go straight to the place, or stay and say why). A scene or quest
/// step may claim the character; the routine yields and resumes from wherever
/// the scene left them (CINE09: a second claimant is refused with the holder's name).
/// </summary>
public partial class AuthoredWorldDirector
{
    private const float RouteProbeHeight = .9f;
    private const uint RouteProbeMask = 1u;

    // Fallbacks for a schedule block that omits a field. Names live here so the
    // cached parse and the old per-frame reads cannot drift apart.
    private const float DefaultSpeed = 1.3f;
    // Gait tuning: the ground speed the library walk loop was animated for, and
    // how fast a resident turns the body (radians per second) instead of snapping.
    private const float WalkClipGroundSpeed = 1.4f;
    private const float BodyTurnRate = 6.5f;
    private const float DefaultFollowDistance = 2.5f;
    private const float DefaultFollowLose = 30f;
    private const string DefaultWalkMotion = "urman.anim:walk";
    private const string DefaultIdleMotion = "urman.anim:idle";
    private readonly Dictionary<string, RoutineRun> _routines = new(StringComparer.Ordinal);
    private Dictionary<string, RoutineRun>? _routinesByCharacter;
    private readonly List<RoutineRun> _steppingRoutines = [];
    private bool _routineVisibilityDirty;
    private readonly List<Waypoint> _planPoints = [];

    /// <summary>A route point: where, how long to stand there, and what to look at while standing.</summary>
    private readonly record struct Waypoint(Vector3 At, float Wait, Vector3? Look, bool LookAtPlayer);

    private sealed class RoutineRun
    {
        public required AuthoredObject Item;
        public required Node3D Character;
        public required JsonElement Schedule;
        public required bool FixedBlock;
        public string? BlockId;
        public JsonElement Block;
        public bool NeedsPlan;
        public readonly List<Waypoint> Route = [];
        public int Next;
        public float WaitLeft;
        public float RepeatPauseSeconds;
        public float RepeatPauseLeft;
        public bool Following;
        public string? Claim;
        public string Status = "";

        // Block scalars are parsed once when the block is chosen. Reading them per
        // frame meant up to four JsonElement.TryGetProperty string lookups for each
        // of the 33 residents on every physics tick; the block is authored content
        // and read-only, so the values cannot change under a live run.
        public float Speed = DefaultSpeed;
        public float FollowDistance = DefaultFollowDistance;
        public float FollowLose = DefaultFollowLose;
        public string WalkMotion = DefaultWalkMotion;
        public string IdleMotion = DefaultIdleMotion;
        public string GreetingMotion = "";
        public float GreetingLeft;
        public float GreetingRestYaw;
        public bool WalkRetimed;
        public bool MotionPaused;
    }

    /// <summary>The routine block the character is in (null = no routine), and what happened on the way.</summary>
    public (string? Block, string Status, bool Walking) RoutineStatus(string id) =>
        _routines.TryGetValue(id, out var run) ? (run.BlockId, run.Status, run.Next < run.Route.Count || run.Following) : (null, "", false);

    public string? ClaimedBy(string npc) => Routine(npc)?.Claim;

    /// <summary>Studio's still editor world can let routines run so the author sees them (the game always runs them).</summary>
    public bool RoutinesLive
    {
        get => ProcessMode == ProcessModeEnum.Always;
        set => ProcessMode = value ? ProcessModeEnum.Always : ProcessModeEnum.Inherit;
    }

    /// <summary>A scene or quest step takes the character; false with the holder when another owner already has them.</summary>
    public bool Claim(string npc, string owner, out string? heldBy)
    {
        heldBy = null;
        if (Routine(npc) is not { } run) return true; // no routine: nothing to yield
        if (run.Claim is { } holder && holder != owner)
        {
            heldBy = holder;
            GD.PushWarning($"authored-world: {run.Item.Id} is already taken by {holder}; {owner} was refused.");
            return false;
        }

        run.MotionPaused = false;
        EndRoutineGreeting(run, restoreYaw: false, resumeMotion: false);
        if (_greetings.TryGetValue(run.Item.Id, out var greeting)) { greeting.Near = false; greeting.Greeted = false; }
        run.Claim = owner;
        run.Route.Clear();
        run.Next = 0;
        run.Following = false;
        run.Status = $"занят: {owner}";
        _steppingRoutines.Remove(run);
        ApplyAmbientPresence(GetTree().GetFirstNodeInGroup("player_controller") as Node3D);
        return true;
    }

    /// <summary>The scene is over: the routine resumes from where the scene left the character.</summary>
    public void Release(string npc, string owner)
    {
        if (Routine(npc) is not { } run || run.Claim != owner) return;
        run.Claim = null;
        run.BlockId = null; // re-plan the current block from the new position
        if (_bridge?.SelectRuntimeState() is { ValueKind: JsonValueKind.Object } state) ApplyRoutines(state);
        run.RepeatPauseLeft = 0; // Resume from the scene's position without another initial home pause.
    }

    // Accepts the placed object's ID or the character ID it shows.
    private RoutineRun? Routine(string npc)
    {
        if (_routines.TryGetValue(npc, out var direct)) return direct;
        if (_routinesByCharacter is null)
        {
            // Studio can place a character twice. Preserve the old first-match
            // rule, including the dictionary order after a remove/reinsert.
            _routinesByCharacter = new(StringComparer.Ordinal);
            foreach (var run in _routines.Values)
                _routinesByCharacter.TryAdd(run.Item.Params.GetProperty("characterId").GetString()!, run);
        }
        return _routinesByCharacter.GetValueOrDefault(npc);
    }

    private void RemoveRoutine(string id)
    {
        if (!_routines.Remove(id, out var run)) return;
        if (IsInstanceValid(run.Item.Root)) run.Item.Root.VisibilityChanged -= InvalidateRoutineVisibility;
        _routinesByCharacter = null;
        _steppingRoutines.Remove(run);
    }

    private void RegisterRoutine(AuthoredObject item, Node3D character)
    {
        RemoveRoutine(item.Id);
        if (item.Params.TryGetProperty("schedule", out var schedule) && schedule.ValueKind == JsonValueKind.Array && schedule.GetArrayLength() > 0)
        {
            _routinesByCharacter = null;
            _routines[item.Id] = new RoutineRun
            {
                Item = item, Character = character, Schedule = schedule,
                FixedBlock = !schedule[0].TryGetProperty("when", out _)
            };
            item.Root.VisibilityChanged += InvalidateRoutineVisibility;
            VaryProportions(item.Id, character);
        }
    }

    private void ApplyRoutines(JsonElement state)
    {
        var changed = false;
        foreach (var run in _routines.Values)
        {
            // First matching block wins, so an unconditional first block can
            // only need selecting again after Release or a Studio edit.
            if (run.Claim is not null || run.FixedBlock && run.BlockId is not null || !run.Item.Root.IsInsideTree()) continue;
            JsonElement? chosen = null;
            foreach (var block in run.Schedule.EnumerateArray())
            {
                if (!block.TryGetProperty("when", out var when) || ContentRuleEngine.EvaluateAll(when, state))
                {
                    chosen = block;
                    break;
                }
            }

            var blockId = chosen?.GetProperty("id").GetString();
            if (blockId == run.BlockId) continue;
            changed = true;
            run.MotionPaused = false;
            EndRoutineGreeting(run, resumeMotion: false);
            run.BlockId = blockId;
            run.GreetingMotion = "";
            run.Route.Clear();
            run.Next = 0;
            run.Following = false;
            if (chosen is not { } next)
            {
                run.Status = "ни один блок распорядка не подходит — стоит на исходном месте";
                continue;
            }

            run.Block = next;
            CacheBlockScalars(run, next);
            if (run.RepeatPauseSeconds > 0)
            {
                run.Status = "на месте";
                AnimationCatalog.Play(run.Character, run.IdleMotion);
            }
            run.NeedsPlan = true; // routes are probed inside the physics step
        }

        if (changed) InvalidateRoutineVisibility();
    }

    private void InvalidateRoutineVisibility() => _routineVisibilityDirty = true;

    private void RefreshSteppingRoutines()
    {
        // A whole zone may hide at once. Coalesce its signals until just
        // before movement, while retaining the original dictionary order.
        _routineVisibilityDirty = false;
        _steppingRoutines.Clear();
        foreach (var run in _routines.Values)
        {
            if (!NeedsStep(run) || !IsInstanceValid(run.Item.Root)) continue;
            // A greeting pose must still be paused when the actor disappears.
            if (run.GreetingMotion.Length > 0 || run.Item.Root.IsVisibleInTree())
                _steppingRoutines.Add(run);
        }
    }

    // Settled residents with no borrowed greeting motion keep their current
    // animation. They wake on block change or Release, never on a polling timer.
    private static bool NeedsStep(RoutineRun run) => run.Claim is null &&
        (run.NeedsPlan || run.Following || run.Next < run.Route.Count || run.GreetingMotion.Length > 0);

    /// <summary>
    /// Reads the block's scalars and motion names once, when the block becomes
    /// active, using exactly the fallbacks the per-frame reads used before.
    /// </summary>
    private static void CacheBlockScalars(RoutineRun run, JsonElement block)
    {
        var isObject = block.ValueKind == JsonValueKind.Object;
        run.Speed = isObject && block.TryGetProperty("speed", out var speedValue) ? speedValue.GetSingle() : DefaultSpeed;
        run.WalkMotion = Text(block, "walkMotion", DefaultWalkMotion);
        run.IdleMotion = Text(block, "motion", DefaultIdleMotion);
        run.GreetingMotion = Text(block, "greetingMotion", "");
        run.RepeatPauseSeconds = isObject && block.TryGetProperty("repeatPauseSeconds", out var pause)
            ? Math.Max(0, pause.GetSingle()) : 0;
        run.RepeatPauseLeft = run.RepeatPauseSeconds;
        run.FollowDistance = DefaultFollowDistance;
        run.FollowLose = DefaultFollowLose;
        if (isObject && block.TryGetProperty("follow", out var follow) && follow.ValueKind == JsonValueKind.Object)
        {
            if (follow.TryGetProperty("distance", out var distance)) run.FollowDistance = distance.GetSingle();
            if (follow.TryGetProperty("loseMetres", out var lose)) run.FollowLose = lose.GetSingle();
        }
    }

    private void StepRoutines(float delta, Node3D? player)
    {
        if (_routineVisibilityDirty) RefreshSteppingRoutines();
        if (_steppingRoutines.Count == 0) return;
        var paused = player is FirstPersonController { ModalOpen: true } or FirstPersonController { SessionTransitionActive: true };
        var kept = 0;
        for (var index = 0; index < _steppingRoutines.Count; index++)
        {
            var run = _steppingRoutines[index];
            if (!NeedsStep(run)) continue;
            if (kept != index) _steppingRoutines[kept] = run;
            kept++;
            if (!IsInstanceValid(run.Item.Root) || !run.Item.Root.IsInsideTree()) { run.GreetingLeft = 0; run.MotionPaused = false; continue; }
            if (paused || !run.Item.Root.IsVisibleInTree())
            {
                if (run.GreetingMotion.Length > 0 && !run.MotionPaused)
                {
                    run.MotionPaused = true;
                    if (run.GreetingLeft > 0) EndRoutineGreeting(run, resumeMotion: false);
                    else ResumeRoutineMotion(run, resumeMotion: false);
                }
                continue;
            }
            if (run.MotionPaused)
            {
                run.MotionPaused = false;
                if (run.GreetingLeft <= 0) ResumeRoutineMotion(run);
            }
            if (run.GreetingLeft > 0)
            {
                if (player is null || run.Item.Root.GlobalPosition.DistanceTo(player.GlobalPosition) >= GreetRelease)
                    EndRoutineGreeting(run);
                else
                {
                    if (run.GreetingLeft <= delta) EndRoutineGreeting(run);
                    else { run.GreetingLeft -= delta; Face(run.Item.Root, player.GlobalPosition); continue; }
                }
            }
            if (run.NeedsPlan)
            {
                if (run.RepeatPauseLeft > 0)
                {
                    run.RepeatPauseLeft = Math.Max(0, run.RepeatPauseLeft - delta);
                    continue;
                }
                run.NeedsPlan = false;
                Plan(run);
            }

            var speed = run.Speed;
            if (run.Following)
            {
                Follow(run, player, speed * 1.4f, delta);
                continue;
            }

            if (run.Next >= run.Route.Count) continue;
            var root = run.Item.Root;
            var waypoint = run.Route[run.Next];
            if (run.WaitLeft > 0)
            {
                // Standing at a route point: face what the author chose.
                run.WaitLeft -= delta;
                if ((waypoint.LookAtPlayer ? player?.GlobalPosition : waypoint.Look) is { } look) Face(root, look);
                if (run.WaitLeft <= 0) Advance(run);
                continue;
            }

            // Feet keep the cadence of the real ground speed, so they do not slide.
            if (!run.WalkRetimed)
                run.WalkRetimed = AnimationCatalog.TrySetMotionScale(run.Character, speed / WalkClipGroundSpeed, out _, out _);
            if (MoveTowards(root, waypoint.At, speed * delta))
            {
                run.WalkRetimed = false;
                AnimationCatalog.ResetMotionScale(run.Character);
                if (waypoint.Wait > 0)
                {
                    run.WaitLeft = waypoint.Wait;
                    run.Status = $"ждёт {waypoint.Wait:0.#} с";
                    AnimationCatalog.Play(run.Character, run.RepeatPauseSeconds > 0 ? run.IdleMotion : "urman.anim:idle");
                }
                else
                {
                    Advance(run);
                }
            }
        }
        if (kept < _steppingRoutines.Count) _steppingRoutines.RemoveRange(kept, _steppingRoutines.Count - kept);
    }

    private void BeginRoutineGreeting(RoutineRun run, FirstPersonController player)
    {
        if (run.Claim is not null || run.BlockId is null || run.GreetingMotion.Length == 0 || run.GreetingLeft > 0) return;
        var played = AnimationCatalog.Play(run.Character, run.GreetingMotion);
        if (!played.Played)
        {
            GD.PushWarning($"authored-world: {run.Item.Id} greeting motion not played: {played.Problem}");
            return;
        }
        // Borrow only pose and facing; route progress and waits stay with the routine.
        run.GreetingRestYaw = run.Item.Root.RotationDegrees.Y;
        run.GreetingLeft = (float)player.RemarkDuration;
        Face(run.Item.Root, player.GlobalPosition);
    }

    private void EndRoutineGreeting(RoutineRun run, bool restoreYaw = true, bool resumeMotion = true)
    {
        if (run.GreetingLeft <= 0) return;
        run.GreetingLeft = 0;
        if (restoreYaw) run.Item.Root.RotationDegrees = new Vector3(0, run.GreetingRestYaw, 0);
        ResumeRoutineMotion(run, resumeMotion);
    }

    private void ResumeRoutineMotion(RoutineRun run, bool resumeMotion = true)
    {
        var walking = resumeMotion && (run.Following ? run.Status == "идёт за игроком"
            : !run.NeedsPlan && run.WaitLeft <= 0 && run.Next < run.Route.Count);
        var played = AnimationCatalog.Play(run.Character, walking ? run.WalkMotion
            : run.WaitLeft > 0 && run.RepeatPauseSeconds <= 0 ? DefaultIdleMotion : run.IdleMotion);
        if (!played.Played)
        {
            GD.PushWarning($"authored-world: {run.Item.Id} greeting resume motion not played: {played.Problem}");
            AnimationCatalog.Play(run.Character, DefaultIdleMotion);
        }
    }

    private void Advance(RoutineRun run)
    {
        if (++run.Next >= run.Route.Count)
        {
            Arrive(run);
            return;
        }

        run.Status = "идёт";
        AnimationCatalog.Play(run.Character, run.WalkMotion);
    }

    // Escort: keep near the player; a player who runs far away is waited for, never chased across the map.
    private void Follow(RoutineRun run, Node3D? player, float speed, float delta)
    {
        if (player is null) return;
        var distance = run.FollowDistance;
        var lose = run.FollowLose;
        var root = run.Item.Root;
        var playerAt = player.GlobalPosition;
        var offset = playerAt - root.GlobalPosition;
        var gap = new Vector2(offset.X, offset.Z).Length();
        if (gap > lose)
        {
            if (run.Status.StartsWith("отстал", StringComparison.Ordinal)) return;
            run.Status = $"отстал от игрока ({gap:0} м) — ждёт на месте";
            AnimationCatalog.Play(run.Character, "urman.anim:idle");
            return;
        }

        if (gap <= distance)
        {
            if (gap > .05f) TurnBody(root, Mathf.Atan2(offset.X, offset.Z));
            if (run.Status != "рядом с игроком") AnimationCatalog.Play(run.Character, run.IdleMotion);
            run.Status = "рядом с игроком";
            return;
        }

        if (run.Status != "идёт за игроком") AnimationCatalog.Play(run.Character, run.WalkMotion);
        run.Status = "идёт за игроком";
        var target = playerAt - offset.Normalized() * distance;
        MoveTowards(root, root.GetParent<Node3D>().ToLocal(target), speed * delta);
    }

    // Residents share one base body; a few percent of height and shoulder width,
    // fixed by the resident's id, keeps a street from reading as copies.
    private static void VaryProportions(string id, Node3D character)
    {
        if (character.HasMeta("proportionVariant")) return;
        var hash = 2166136261u;
        foreach (var c in id) hash = (hash ^ c) * 16777619u;
        var height = 1f + ((hash & 0xff) / 255f - .5f) * .07f;
        var width = 1f + (((hash >> 8) & 0xff) / 255f - .5f) * .09f;
        character.Scale *= new Vector3(width, height, width);
        character.SetMeta("proportionVariant", true);
    }

    /// <summary>One walking step on the ground; true when the point is reached.</summary>
    private static bool MoveTowards(Node3D root, Vector3 target, float step)
    {
        var position = root.Position;
        var flat = new Vector3(target.X - position.X, 0, target.Z - position.Z);
        if (flat.Length() <= step)
        {
            root.Position = Ground(new Vector3(target.X, 0, target.Z));
            return true;
        }

        var direction = flat.Normalized();
        var at = position + direction * step;
        root.Position = Ground(new Vector3(at.X, 0, at.Z));
        TurnBody(root, Mathf.Atan2(direction.X, direction.Z));
        return false;
    }

    private static void Face(Node3D root, Vector3 look)
    {
        var position = root.GlobalPosition;
        var flat = new Vector2(look.X - position.X, look.Z - position.Z);
        if (flat.Length() > .05f) TurnBody(root, Mathf.Atan2(flat.X, flat.Y));
    }

    // Called once per physics tick by the mover: a turn of the shoulders, not a snap.
    private static void TurnBody(Node3D root, float yaw)
    {
        var rotation = root.Rotation;
        var difference = Mathf.AngleDifference(rotation.Y, yaw);
        var step = BodyTurnRate / Mathf.Max(Engine.PhysicsTicksPerSecond, 1);
        var next = new Vector3(0, rotation.Y + Mathf.Clamp(difference, -step, step), 0);
        if (rotation != next) root.Rotation = next;
    }

    private void Plan(RoutineRun run)
    {
        var block = run.Block;
        if (block.TryGetProperty("follow", out _))
        {
            run.Following = true;
            run.Status = "идёт за игроком";
            return;
        }

        var place = Ground(ReadVector(block, "place"));
        var points = _planPoints;
        points.Clear();
        if (block.TryGetProperty("route", out var route))
        {
            foreach (var point in route.EnumerateArray())
            {
                if (!TryReadWaypoint(point, out var waypoint))
                {
                    run.Route.Clear();
                    run.Next = 0;
                    run.WaitLeft = 0;
                    run.Status = $"ворота {Text(point, "gateAddress", "")} не найдены однозначно — остался на месте";
                    AnimationCatalog.Play(run.Character, run.IdleMotion);
                    return;
                }
                points.Add(waypoint);
            }
        }

        points.Add(new Waypoint(place, 0, null, false));
        // Resolve the entire route before replacing a live one or starting its motion.
        run.Route.Clear();
        run.Next = 0;
        run.WaitLeft = 0;
        var origin = run.Item.Root.Position;
        var from = origin;
        var blockedAt = (Vector3?)null;
        foreach (var point in points)
        {
            if (FirstObstacle(from, point.At) is { } hit)
            {
                blockedAt = hit;
                break;
            }

            from = point.At;
        }

        if (blockedAt is { } obstacle)
        {
            var policy = Text(block, "onBlocked", "go-directly");
            var where = $"x {obstacle.X:0.#}, z {obstacle.Z:0.#}";
            GD.PushWarning($"authored-world: {run.Item.Id} route to {run.BlockId} blocked at {where}; policy {policy}.");
            switch (policy)
            {
                case "stay":
                    run.Status = $"путь перекрыт у {where} — остался на месте";
                    if (run.RepeatPauseSeconds > 0) AnimationCatalog.Play(run.Character, run.IdleMotion);
                    return;
                case "safe-point" when block.TryGetProperty("safePoint", out _):
                    run.Item.Root.Position = Ground(ReadVector(block, "safePoint"));
                    run.Status = $"путь перекрыт у {where} — ушёл в безопасную точку";
                    Arrive(run, faceBlock: false);
                    return;
                default:
                    // The story must not wait on a path: the character is simply there.
                    run.Item.Root.Position = place;
                    run.Status = $"путь перекрыт у {where} — сразу на месте";
                    Arrive(run);
                    return;
            }
        }

        foreach (var point in points)
        {
            if (run.Route.Count == 0 && point.Wait <= 0 && point.At.DistanceTo(origin) < .05f) continue;
            run.Route.Add(point);
        }
        if (run.Route.Count == 0)
        {
            Arrive(run);
            return;
        }

        run.Status = "идёт";
        AnimationCatalog.Play(run.Character, run.WalkMotion);
    }

    // Object points may name an actual street gate instead of an authored vector.
    private bool TryReadWaypoint(JsonElement point, out Waypoint waypoint)
    {
        if (point.ValueKind == JsonValueKind.Array)
        {
            waypoint = new(Ground(AuthoredWorldPlot.ToVector3(point)), 0, null, false);
            return true;
        }
        Vector3 at;
        if (point.TryGetProperty("gateAddress", out var address))
        {
            if (!TryResolveStreetGateWorldPoint(address.GetString() ?? "", out var world)) { waypoint = default; return false; }
            at = ToLocal(world);
        }
        else at = Ground(ReadVector(point, "at"));
        var wait = point.TryGetProperty("waitSeconds", out var seconds) ? seconds.GetSingle() : 0f;
        var hasLook = point.TryGetProperty("look", out var look);
        var atPlayer = hasLook && look.ValueKind == JsonValueKind.String && look.GetString() == "player";
        Vector3? lookAt = hasLook && look.ValueKind == JsonValueKind.Array ? Ground(AuthoredWorldPlot.ToVector3(look)) : null;
        waypoint = new(at, wait, lookAt, atPlayer);
        return true;
    }

    internal bool TryResolveStreetGateWorldPoint(string address, out Vector3 world)
    {
        world = default;
        Node3D? gate = null;
        var gates = GetTree().GetNodesInGroup("authored_routine_street_gate");
        foreach (var node in gates)
        {
            if (node is not Node3D candidate || !candidate.IsVisibleInTree()
                || candidate.GetParent()?.Name != "YardFences" || candidate.GetParent()?.GetParent() != GetParent()
                || candidate.GetMeta("addressId").AsString() != address) continue;
            if (gate is not null) return false;
            gate = candidate;
        }
        if (gate is null) return false;
        // pathTarget is already grounded in the fence parent's coordinates.
        world = gate.GetParent<Node3D>().ToGlobal(gate.GetMeta("pathTarget").AsVector3());
        return true;
    }

    private void Arrive(RoutineRun run, bool faceBlock = true)
    {
        run.Route.Clear();
        run.Next = 0;
        run.WaitLeft = 0;
        var block = run.Block;
        if (faceBlock && block.TryGetProperty("yawDegrees", out var yaw)) run.Item.Root.RotationDegrees = new Vector3(0, yaw.GetSingle(), 0);
        var motion = run.IdleMotion;
        var played = AnimationCatalog.Play(run.Character, motion);
        if (!run.Status.StartsWith("путь перекрыт", StringComparison.Ordinal)) run.Status = "на месте";
        if (!played.Played) run.Status += $"; занятие не проиграно: {played.Problem}";
        run.Item.Root.SetMeta("routineBlock", run.BlockId ?? "");
        // Only explicit, non-empty loops repeat, with a finite idle pause at home.
        if (run.RepeatPauseSeconds > 0 && block.TryGetProperty("route", out var route) && route.GetArrayLength() > 0
            && !run.Status.StartsWith("путь перекрыт", StringComparison.Ordinal))
        {
            run.RepeatPauseLeft = run.RepeatPauseSeconds;
            run.NeedsPlan = true;
        }
    }

    /// <summary>First solid thing between two ground points at knee-to-chest height, sampled along the ground.</summary>
    private Vector3? FirstObstacle(Vector3 from, Vector3 to)
    {
        var space = GetWorld3D().DirectSpaceState;
        var flat = new Vector2(to.X - from.X, to.Z - from.Z);
        var steps = Math.Max(1, (int)Mathf.Ceil(flat.Length()));
        var previous = from + Vector3.Up * RouteProbeHeight;
        // Each metre still gets its own ground sample and collision result.
        // Only the two endpoints change between queries on this segment.
        using var query = new PhysicsRayQueryParameters3D { CollisionMask = RouteProbeMask, CollideWithAreas = false };
        for (var index = 1; index <= steps; index++)
        {
            var t = index / (float)steps;
            var ground = Ground(new Vector3(Mathf.Lerp(from.X, to.X, t), 0, Mathf.Lerp(from.Z, to.Z, t)));
            var point = ground + Vector3.Up * RouteProbeHeight;
            query.From = previous;
            query.To = point;
            using var hit = space.IntersectRay(query);
            if (hit.Count > 0) return (Vector3)hit["position"];
            previous = point;
        }

        return null;
    }
}
