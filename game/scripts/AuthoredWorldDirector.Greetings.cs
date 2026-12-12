using System.Text.Json;
using Godot;

namespace Urman.Godot;

/// <summary>
/// Everyday greetings of authored residents: a resident whose plot entry names a
/// <c>greeting</c> pool says one line when the player walks up. Lines are content
/// texts <c>urman.chapter1:text/greeting-resident-&lt;pool&gt;-N</c> (village-greetings.json),
/// shown as a subtitle in order, never opening a dialogue and never changing story
/// state; Tatar words are noticed as in any other line. A resident may turn to the
/// player ("turn": false keeps pairs facing each other and seated people seated).
/// </summary>
public partial class AuthoredWorldDirector
{
    private const float GreetReach = 3.0f;
    private const float GreetRelease = 4.6f;
    private const ulong ResidentCooldownMsec = 60_000;
    private const ulong AnyResidentGapMsec = 7_000;
    private readonly record struct GreetingResident(AuthoredObject Item, string Pool, bool Turns, GreetState State);
    private readonly List<GreetingResident> _greetingResidents = [];
    private sealed class GreetState { public ulong RootId; public int Next; public ulong Until; public bool Near; public bool Greeted; public float RestYaw; }
    private readonly Dictionary<string, GreetState> _greetings = new(StringComparer.Ordinal);
    private readonly HashSet<string> _greetPoolWarned = new(StringComparer.Ordinal);
    private ulong _lastGreetingAt;
    private double _greetClock;

    private void IndexGreeting(AuthoredObject item)
    {
        if (!item.Params.TryGetProperty("greeting", out var pool)) return;
        var rootId = item.Root.GetInstanceId();
        if (!_greetings.TryGetValue(item.Id, out var state) || state.RootId != rootId)
            _greetings[item.Id] = state = new GreetState { RootId = rootId };
        var turns = !item.Params.TryGetProperty("turn", out var turn) || turn.ValueKind != JsonValueKind.False;
        _greetingResidents.Add(new(item, pool.GetString() ?? "", turns, state));
    }

    private void StepGreetings(double delta, FirstPersonController? player)
    {
        _greetClock += delta;
        if (_greetClock < .25) return;
        _greetClock = 0;
        if (player is null || player.ModalOpen || player.SessionTransitionActive) return;
        var now = Time.GetTicksMsec();
        var viewer = player.GlobalPosition;
        foreach (var (item, pool, turns, state) in _greetingResidents)
        {
            if (!item.Root.IsVisibleInTree()) continue;
            var routine = Routine(item.Id);
            if (routine?.Claim is not null)
            {
                state.Near = false;
                state.Greeted = false;
                continue;
            }
            var at = item.Root.GlobalPosition;
            var distance = at.DistanceTo(viewer);
            var routineFacing = routine is { GreetingMotion.Length: > 0 };
            if (!state.Near && distance <= GreetReach)
            {
                state.Near = true;
                state.RestYaw = item.Root.RotationDegrees.Y;
                if (turns && !routineFacing) TurnTo(item.Root, at, viewer);
            }

            // While the player stays close, keep trying: another resident may have just spoken.
            if (state.Near && !state.Greeted && distance <= GreetReach)
            {
                if (now >= state.Until && now - _lastGreetingAt >= AnyResidentGapMsec && _bridge is not null)
                {
                    var lines = _bridge.TextIdsWithPrefix($"urman.chapter1:text/greeting-resident-{pool}-");
                    if (lines.Count == 0 && _greetPoolWarned.Add(pool))
                        GD.PushWarning($"authored-world: {item.Id} names greeting pool '{pool}' but the content pack has no greeting-resident-{pool}-N texts.");
                    if (lines.Count > 0)
                    {
                        var textId = lines[state.Next % lines.Count];
                        var line = _bridge.ResolveText(textId);
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        player.ShowRemark(Text(item.Params, "speaker", "ЖИТЕЛЬ"), line);
                        if (turns && routineFacing) BeginRoutineGreeting(routine!, player);
                        _ = _bridge.ObserveVocabularyTextAsync(line, textId);
                        state.Next++;
                        state.Greeted = true;
                        state.Until = now + ResidentCooldownMsec;
                        _lastGreetingAt = now;
                        item.Root.SetMeta("lastGreeting", textId);
                    }
                }
            }
            else if (state.Near && distance >= GreetRelease)
            {
                state.Near = false;
                state.Greeted = false;
                if (turns && !routineFacing) item.Root.RotationDegrees = new Vector3(0, state.RestYaw, 0);
            }
        }
    }

    private static void TurnTo(Node3D root, Vector3 at, Vector3 look)
    {
        var flat = new Vector2(look.X - at.X, look.Z - at.Z);
        if (flat.Length() > .05f) root.Rotation = new Vector3(0, Mathf.Atan2(flat.X, flat.Y), 0);
    }
}
