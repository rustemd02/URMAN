using Godot;

namespace Urman.Godot;

/// <summary>
/// Everyday Tatar greetings when the player walks up to someone: authored
/// caption texts "urman.chapter1:text/greeting-&lt;characterId&gt;-N" (village-greetings.json)
/// shown as a subtitle with their Russian gloss, one at a time and in order.
/// Presentation only: a greeting never opens a dialogue or grants progress;
/// Tatar words already in the vocabulary are noticed as in any other line.
/// </summary>
public partial class Act1ConnectedWorld
{
    private const ulong GreetingCooldownMsec = 40_000;
    private readonly Dictionary<string, (int Next, ulong Until)> _greetings = new(StringComparer.Ordinal);

    private void GreetOnApproach(Node3D npc, ulong now)
    {
        var characterId = npc.Name.ToString().StartsWith("Npc_", StringComparison.Ordinal)
            ? npc.Name.ToString()["Npc_".Length..] : string.Empty;
        if (characterId.Length == 0 || _lifePlayer is null || _lifePlayer.ModalOpen) return;
        if (_alsuWalk is { ControlsFacing: true } && ReferenceEquals(npc, _alsuWalk.Actor)) return;
        if (GetTree().GetFirstNodeInGroup("runtime_bridge") is not RuntimeBridge bridge) return;
        var lines = bridge.TextIdsWithPrefix($"urman.chapter1:text/greeting-{characterId}-");
        if (lines.Count == 0) return;
        var state = _greetings.GetValueOrDefault(characterId);
        if (now < state.Until) return;
        var textId = lines[state.Next % lines.Count];
        // After the walk she already knows when he arrived and no longer
        // needs to ask him to get moving. Leave room for her farewell.
        if (_alsuWalk is { Arrived: true } && ReferenceEquals(npc, _alsuWalk.Actor)
            && (textId is "urman.chapter1:text/greeting-alsu-1" or "urman.chapter1:text/greeting-alsu-3"
                || _lifePlayer.CurrentRemark.Length != 0))
        {
            _greetings[characterId] = (state.Next + 1, now + GreetingCooldownMsec);
            return;
        }
        // The house can be rebuilt after a photo visit. The invitation to
        // come in belongs to the arrival, even on the first approach since load.
        if (textId == "urman.chapter1:text/greeting-mansur-1" && bridge.IsPhotoWorldsCampaign
            && bridge.ActiveSceneId == "urman.fullgame:scene/pw-home"
            && !bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-arrival-tea-talk"))
        {
            // The arrival conversation already welcomed Aidar. Skip this
            // first casual greeting instead of immediately replacing it with
            // the next line; later approaches can use the next greeting.
            _greetings[characterId] = (state.Next + 1, now + GreetingCooldownMsec);
            return;
        }
        var line = bridge.ResolveText(textId);
        _lifePlayer.ShowRemark(DialogueUi.SpeakerName(characterId.Replace('_', '-')), line, greeting: true);
        VillageExpression.BeginLine(GetTree(), characterId, textId, line, 0);
        _ = bridge.ObserveVocabularyTextAsync(line, textId);
        _greetings[characterId] = (state.Next + 1, now + GreetingCooldownMsec);
        npc.SetMeta("lastGreeting", textId);
    }
}
