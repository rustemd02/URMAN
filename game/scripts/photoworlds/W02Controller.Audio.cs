using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W02Controller
{
    private const string BoardContactAudioPath = "res://assets/audio/act1/foley/plank.wav";
    private const string WaterAnswerSample = "river_wake";
    private const string WaterAnswerAudioPath = $"res://assets/audio/act1/foley/{WaterAnswerSample}.wav";
    private readonly List<WorldFoleyPlayer> _waterResponseFoley = [];
    private object? _waterAudioSession;
    private int? _waterAnswerAudioGeneration;
    private bool WaterAudioTransitionActive => GetTree().GetFirstNodeInGroup("player_controller")
        is not FirstPersonController { SessionTransitionActive: false };

    private void ProcessWaterResponseAudio()
    {
        if (_waterAudioSession is null) return;
        // The pause menu freezes both the live departure and world foley.
        // Preserve that playback, but still reject a different world or session.
        var paused = _encounterWasResolved && GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true };
        if (!TryGetCurrentEncounterProjection(allowModal: paused, allowResolved: true, out var projection)
            || projection is null || !ReferenceEquals(projection.SessionIdentity, _waterAudioSession)
            || WaterAudioTransitionActive)
        {
            CancelWaterResponseAudio();
            return;
        }
        for (var index = _waterResponseFoley.Count - 1; index >= 0; index--)
            if (!GodotObject.IsInstanceValid(_waterResponseFoley[index]) || _waterResponseFoley[index].IsQueuedForDeletion())
                _waterResponseFoley.RemoveAt(index);
        if (_waterResponseFoley.Count == 0 && _waterAnswerAudioGeneration is null) _waterAudioSession = null;
    }

    // The existing rings start just under this end of the pier. Let the
    // player hear one of them before the loose plank is within reach.
    private void TryPlayPierRipple()
    {
        if (!_waterSafetyActive || _waterSafetyPlayer is not { } player || !GodotObject.IsInstanceValid(player)
            || player.GlobalPosition.DistanceSquaredTo(ToGlobal(FarPierRoute[^1])) > 25f
            || !player.IsOnFloor() || player.SessionTransitionActive || player.InIntro
            || _encounterTarget is not { IsLiveAvailable: true }
            || _bridge is not { } bridge || IsWaterSafetySuspended(bridge, player)
            || !ReferenceEquals(bridge.SessionIdentity, _encounterProjectionSession)) return;
        _pierRippleHeard = true;
        var source = ToGlobal(_boardRest.Origin with { Y = WaterLevel });
        if (UiFoley.PlayWorld(_world!, source, "ripple", -10f, 10f, 3f) is not WorldFoleyPlayer ripple) return;
        _waterAudioSession = _encounterProjectionSession;
        _waterResponseFoley.Add(ripple);
    }

    private void PlayEncounterBoardContact()
    {
        if (_looseBoard is not { } board || !GodotObject.IsInstanceValid(board)
            || WaterAudioTransitionActive
            || !TryGetCurrentEncounterProjection(allowModal: false, allowResolved: false, out var projection)
            || projection is null) return;
        _waterAudioSession = projection.SessionIdentity;
        if (UiFoley.PlayWorld(_world!, board.GlobalPosition, "plank", -14f, 12f, 1.5f) is WorldFoleyPlayer player)
            _waterResponseFoley.Add(player);
    }

    private void PlayWaterAnswerAudio(object session, int generation)
    {
        // Consume only the pending command's token. Cancellation, load or
        // opening another modal before the acknowledgement clears it.
        if (_waterAnswerAudioGeneration != generation || !ReferenceEquals(_waterAudioSession, session)) return;
        _waterAnswerAudioGeneration = null;
        if (!TryGetCurrentEncounterProjection(allowModal: false, allowResolved: true, out var projection)
            || projection is not { EncounterResolved: true } || !ReferenceEquals(projection.SessionIdentity, session)
            || WaterAudioTransitionActive
            || DisplayServer.GetName() == "headless") return;
        // The keeper already follows the waterline and sinks with the last
        // swell. Attach at her origin so the source never trails by a frame.
        // Reduced motion holds a still pose and needs just the short ripple.
        var moving = !CurrentPlayerUsesReducedMotion() && GodotObject.IsInstanceValid(_suAnasy);
        var source = moving ? _suAnasy! : _world!;
        var position = moving ? source.GlobalPosition : source.ToGlobal(AnswerAtWater);
        if (UiFoley.PlayWorld(source, position, moving ? WaterAnswerSample : "ripple",
            -12f, moving ? 20f : 14f, moving ? 4f : 2f) is not WorldFoleyPlayer player) return;
        player.Name = "W02WaterAnswer";
        _waterResponseFoley.Add(player);
    }

    private void CancelWaterResponseAudio()
    {
        foreach (var player in _waterResponseFoley)
        {
            if (!GodotObject.IsInstanceValid(player) || player.IsQueuedForDeletion()) continue;
            player.Cancel();
            player.QueueFree();
        }
        _waterResponseFoley.Clear();
        _waterAudioSession = null;
        _waterAnswerAudioGeneration = null;
    }
}
