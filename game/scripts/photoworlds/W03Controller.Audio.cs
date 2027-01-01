using Godot;

namespace Urman.Godot;

public partial class W03Controller
{
    private WorldFoleyPlayer? _houseShutterFoley;
    private object? _houseShutterAudioSession;
    private int _houseContactAudioGeneration = -1;

    internal bool TryRevealCourtyardPrint()
    {
        if (_bridge?.ActiveSceneId != HouseSceneId || !_world.IsVisibleInTree()
            || GetNodeOrNull<Node3D>("Anchors/H00") is not { } entry
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.GlobalPosition.DistanceSquaredTo(entry.GlobalPosition) > .25f) return false;

        // The print clears on the first high note. Save the cadence for the garden.
        UiFoley.PlayTitlePhrase(this, "CourtyardPrint", 0f, -19f, end: 5.31, fadeOut: .78);
        if (player.ReducedMotion || entry.GetNodeOrNull<Camera3D>("PHousePhotoCamera") is not { } lens) return false;
        player.MatchPrintLens(lens.Fov);
        return true;
    }

    private void PlayGardenView(bool secondView)
    {
        if (DisplayServer.GetName() == "headless" || !_world.IsVisibleInTree()
            || _bridge is not { IsPhotoWorldPresentationDeferred: false } || HouseActionModalOpen()) return;

        if (secondView)
            UiFoley.PlayTitlePhrase(this, "CourtyardRecognition", 11.82f, -18f);

        PlayCanopyCall(throughLens: false, secondView);
    }

    private void PlayCanopyCall(bool throughLens, bool secondView = false)
    {
        // The two gates face each other. Keep the call on the same branch,
        // so the listener hears the apple tree change sides with the chair.
        if (_houseAppleWitness is not { } apple || !GodotObject.IsInstanceValid(apple)
            || !apple.IsVisibleInTree() || apple.GetNodeOrNull<WorldFoleyPlayer>("CanopyCall") is not null
            || AudioSettingsService.LoadSound("res://assets/audio/act1/sound_mood/tit.wav") is not { } call) return;
        var bird = new WorldFoleyPlayer
        {
            Name = "CanopyCall", Stream = call, Bus = AudioSettingsService.AmbienceBus,
            PitchScale = secondView ? .955f : 1f,
            StartOffsetSeconds = throughLens ? .12f : 0f,
            VolumeDb = throughLens ? -13f : -15f, MaxDb = -16f,
            UnitSize = throughLens ? 48f : 8f, MaxDistance = throughLens ? 100f : 32f
        };
        apple.AddChild(bird);
        bird.GlobalPosition = (apple.GetNodeOrNull<Node3D>("AppleTreeModel/CrownNorth") ?? apple).GlobalPosition;
        UiFoley.StartWorldPlayer(bird);
    }

    private void StartHouseShutterAudio()
    {
        if (_housePhysicalPhase != HousePhysicalPhase.Moving
            || _houseContactAudioGeneration == _housePhysicalActionGeneration
            || !CanKeepHouseShutterAudio(_housePhysicalActionSession)
            || !TryGetHouseShutterAudioPosition(out var at))
            return;

        CancelHouseShutterAudio();
        // One request per actual moving action, including silent headless playback.
        // Pose projections and the reduced-motion instant path never call this hook.
        _houseContactAudioGeneration = _housePhysicalActionGeneration;
        _houseShutterAudioSession = _housePhysicalActionSession;
        _houseShutterFoley = UiFoley.PlayWorld(_world, at, "shutter", -14f, 8f, 1.5f)
            as WorldFoleyPlayer;
    }

    private void ProcessHouseShutterAudio()
    {
        if (_houseShutterFoley is not { } player) return;
        if (!GodotObject.IsInstanceValid(player) || player.IsQueuedForDeletion()
            || !CanKeepHouseShutterAudio(_houseShutterAudioSession)
            || !TryGetHouseShutterAudioPosition(out var at))
        {
            CancelHouseShutterAudio();
            return;
        }

        // Follow the two actual pin hinges, rather than putting the sound at
        // the player or an authored marker that may not match the live shutter.
        player.GlobalPosition = at;
    }

    private bool CanKeepHouseShutterAudio(object? session) =>
        _world is not null && GodotObject.IsInstanceValid(_world) && _world.IsVisibleInTree()
        && IsHousePhysicalActionCurrent(_bridge, session, allowModal: false)
        && GetTree().GetFirstNodeInGroup("player_controller")
            is FirstPersonController { SessionTransitionActive: false };

    private bool TryGetHouseShutterAudioPosition(out Vector3 at)
    {
        at = default;
        if (_shutterPivot is null || !GodotObject.IsInstanceValid(_shutterPivot)
            || _shutterPivot.GetNodeOrNull<Node3D>("TimberShutterBody/HingeTop") is not { } top
            || _shutterPivot.GetNodeOrNull<Node3D>("TimberShutterBody/HingeBottom") is not { } bottom
            || !GodotObject.IsInstanceValid(top) || !GodotObject.IsInstanceValid(bottom)
            || !top.IsInsideTree() || !bottom.IsInsideTree()
            || top.IsQueuedForDeletion() || bottom.IsQueuedForDeletion())
            return false;

        at = (top.GlobalPosition + bottom.GlobalPosition) * .5f;
        return true;
    }

    private void CancelHouseShutterAudio()
    {
        static void Cancel(WorldFoleyPlayer? player)
        {
            if (player is null || !GodotObject.IsInstanceValid(player) || player.IsQueuedForDeletion()) return;
            player.Cancel();
            player.QueueFree();
        }
        Cancel(_houseShutterFoley);
        _houseShutterFoley = null;
        _houseShutterAudioSession = null;
    }
}
