using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private AudioStreamPlayer? _coachScore, _cameraCurtain;

    private const float CoachExposureAt = 14.5f;

    // The album calls this only after a successful entry. Mounting W01 also
    // happens on Continue and under the coach, neither of which should cue it.
    internal bool TryRevealForestPrint()
    {
        // A later visit may start on the far side of the trees at F11.
        if (!IsInsideTree() || IsQueuedForDeletion() || DisplayServer.GetName() == "headless"
            || !ForestEpisodeReady || _bridge?.ActiveSceneId != ForestSceneId
            || GetNodeOrNull<Node3D>("Anchors/F10") is not { } entry
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.GlobalPosition.DistanceSquaredTo(entry.GlobalPosition) > .25f) return false;
        if (entry.GetNodeOrNull<Camera3D>("PForestPhotoCamera") is { } lens) player.MatchPrintLens(lens.Fov);
        UiFoley.PlayTitlePhrase(this, "ForestPrintTheme", 0f, -18f, sample: "forest_memory");
        return true;
    }

    private void TickCoachScore(bool paused, float previousTime)
    {
        if (_coachScore is null)
        {
            if (paused) return;
            AudioSettingsService.EnsureBuses();
            AudioStreamPlayer Track(string sample, string bus, float volume)
            {
                var player = new AudioStreamPlayer
                {
                    Name = sample, Bus = bus, VolumeDb = volume,
                    Stream = AudioSettingsService.LoadSound($"res://assets/audio/act1/foley/{sample}.wav")
                };
                _coachOverlay!.AddChild(player);
                return player;
            }
            _coachScore = Track("coach_score", AudioSettingsService.AmbienceBus, -10f);
            _cameraCurtain = Track("camera_curtain", AudioSettingsService.SfxBus, -7f);
            if (_coachScore.Stream is not null) _coachScore.Play(_coachTime);
        }

        _coachScore.StreamPaused = _cameraCurtain!.StreamPaused = paused;
        if (paused) return;
        // A slow frame can leave the audio clock ahead of the game clock.
        if (_coachScore.Playing && Mathf.Abs(_coachScore.GetPlaybackPosition() - _coachTime) > .18f)
            _coachScore.Seek(_coachTime);
        if (_coachTime >= CoachExposureAt && previousTime < CoachExposureAt
            && _cameraCurtain.Stream is not null)
            _cameraCurtain.Play();
    }

    private void StopCoachScore()
    {
        // The overlay owns both players and is freed even if the bus drives away.
        _coachScore?.Stop();
        _cameraCurtain?.Stop();
        _coachScore = _cameraCurtain = null;
    }
}
