using System;
using Godot;

namespace Urman.Godot;

/// <summary>
/// Covers the handover from the forest dream to waking in the Niva while the
/// village is prepared. The cover lives on the scene root so it survives
/// the photo-world unmount. The ride takes over once its own blackout covers
/// the frame. It writes no story or save state and frees itself if nothing
/// takes it over.
/// </summary>
internal static class PrologueDreamCut
{
    private const double SafetyReleaseSeconds = 25.0;
    private static CanvasLayer? _layer;
    private static Tween? _coverFade;

    internal static bool IsActive(SceneTree? tree) =>
        tree is not null && _layer is { } layer && GodotObject.IsInstanceValid(layer)
        && layer.IsInsideTree() && !layer.IsQueuedForDeletion() && layer.GetTree() == tree;

    /// <summary>Covers the frame before the world is replaced.</summary>
    internal static void Show(SceneTree tree, double fadeSeconds, Camera3D? camera, Node3D? signal, Func<bool> paused)
    {
        if (IsActive(tree)) return;
        var layer = _layer = new CanvasLayer { Name = "PrologueDreamCut", Layer = 120 };
        var black = new ColorRect
        {
            Name = "Black",
            Color = Colors.Black,
            Modulate = Colors.White with { A = 0f },
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorRight = 1f,
            AnchorBottom = 1f
        };
        layer.AddChild(black);
        tree.Root.AddChild(layer);
        _coverFade = black.CreateTween();
        // The lens trace inherits this exact fade, even on a long frame.
        _coverFade.TweenProperty(black, "modulate:a", 1f, fadeSeconds)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        if (camera is not null && GodotObject.IsInstanceValid(camera) && camera.IsInsideTree() && camera.Current
            && signal is not null && GodotObject.IsInstanceValid(signal) && signal.IsVisibleInTree())
            RetainHeadlights(tree, layer, black, camera, signal, paused);

        tree.CreateTimer(SafetyReleaseSeconds).Timeout += () =>
        {
            if (ReferenceEquals(layer, _layer)) Release(fadeSeconds: .6);
        };
    }

    // Sample the lenses once, at the player's last actual sightline. Their
    // dim trace takes over only as the scene beneath it is covered.
    private static void RetainHeadlights(SceneTree tree, CanvasLayer layer, ColorRect black,
        Camera3D camera, Node3D signal, Func<bool> paused)
    {
        var view = camera.GetCameraTransform();
        if (camera.GetWorld3D().DirectSpaceState is not { } space) return;
        var exclude = new global::Godot.Collections.Array<Rid>();
        if (tree.GetFirstNodeInGroup("player_controller") is FirstPersonController player)
            exclude.Add(player.GetRid());
        Node2D? trace = null;
        foreach (var child in signal.GetChildren())
        {
            if (child is not SpotLight3D lamp || !lamp.IsVisibleInTree() || lamp.LightEnergy <= 0f) continue;
            foreach (var part in lamp.GetChildren())
            {
                if (part is not Sprite3D { Texture: { } texture } lens || !lens.IsVisibleInTree()
                    || (camera.CullMask & lens.Layers) == 0) continue;
                var point = lens.GlobalPosition;
                if (!camera.IsPositionInFrustum(point)) continue;
                var facing = -lamp.GlobalBasis.Z.Dot(point.DirectionTo(view.Origin));
                // The luminous lens is visible from outside the narrow beam
                // it throws onto the snow, especially on the last bend.
                var lensFacing = Mathf.SmoothStep(0f, .95f, facing);
                if (lensFacing <= 0f) continue;
                using var ray = PhysicsRayQueryParameters3D.Create(view.Origin, point, 3u, exclude);
                using var hit = space.IntersectRay(ray);
                if (hit.Count != 0) continue;
                var centre = camera.UnprojectPosition(point);
                var pixel = centre.DistanceTo(camera.UnprojectPosition(point + view.Basis.X * lens.PixelSize));
                var strength = Mathf.Min(.16f, .08f * lamp.LightEnergy * lens.Modulate.A) * lensFacing;
                trace ??= new Node2D { Name = "LensTrace" };
                trace.AddChild(new Sprite2D
                {
                    Texture = texture, Position = centre, Scale = Vector2.One * (pixel * 2.4f),
                    Modulate = lamp.LightColor with { A = strength }
                });
            }
        }
        if (trace is null) return;
        black.AddChild(trace);
        var age = 0f;
        var held = false;
        void Fade()
        {
            if (!ReferenceEquals(layer, _layer) || !GodotObject.IsInstanceValid(signal) || !signal.IsInsideTree())
            {
                trace.Hide();
                trace.QueueFree();
                return;
            }
            var hold = paused();
            if (held != hold && _coverFade is { } cover && GodotObject.IsInstanceValid(cover) && cover.IsValid())
            {
                if (hold) cover.Pause();
                else cover.Play();
            }
            held = hold;
            if (held) return;
            age += (float)trace.GetProcessDeltaTime();
            var remaining = Mathf.Max(0f, 1f - age / .76f);
            trace.Modulate = Colors.White with { A = remaining * remaining };
            if (remaining <= 0f) trace.QueueFree();
        }
        tree.ProcessFrame += Fade;
        trace.TreeExiting += () => tree.ProcessFrame -= Fade;
    }

    private const string VoiceDir = "res://assets/audio/act1/voice_preview/";
    private const string FriendBus = "PrologueDreamFriend";
    private const string BabaiBus = "PrologueDreamBabai";
    private static bool _babaiPending, _voicesPaused;
    private static Tween? _friendFade, _babaiRise;
    private static AudioStreamPlayer? _friendVoice, _babaiVoice;

    // The tween can be delayed by a synchronous load. Follow the actual
    // audio player through both the pending start and the last spoken frame.
    internal static bool MorphActive => _babaiVoice is { } voice
        && GodotObject.IsInstanceValid(voice) && !voice.IsQueuedForDeletion() && voice.IsInsideTree()
        && (_babaiPending || voice.Playing || voice.StreamPaused);

    /// <summary>
    /// In the black after the unanswered call, Marat's «Айдар…» sinks under a closing
    /// low-pass and a long echo while Mansur's «Айдар… Айдар…» comes up from
    /// muffled to clear: the same name, one voice turning into the other, the
    /// way a dream hands over to whoever is shaking you awake. The players live
    /// on the scene root so they outlast the black and the arrival loading.
    /// </summary>
    internal static void PlayVoiceMorph(SceneTree tree, string friendClip = "forest-name-call", string babaiClip = "forest-babai-name-v2")
    {
        StopVoiceMorph();
        if (DisplayServer.GetName() == "headless") return;
        if (ResourceLoader.Load<AudioStream>(VoiceDir + friendClip + ".wav") is not { } friend
            || ResourceLoader.Load<AudioStream>(VoiceDir + babaiClip + ".wav") is not { } babai) return;
        AudioSettingsService.EnsureBuses();
        var friendBus = EnsureDreamBus(FriendBus, withEcho: true);
        var babaiBus = EnsureDreamBus(BabaiBus, withEcho: false);
        var friendFilter = (AudioEffectLowPassFilter)AudioServer.GetBusEffect(friendBus, 0);
        var babaiFilter = (AudioEffectLowPassFilter)AudioServer.GetBusEffect(babaiBus, 0);
        friendFilter.CutoffHz = 9000f;
        babaiFilter.CutoffHz = 380f;

        var friendPlayer = new AudioStreamPlayer { Name = "DreamFriendVoice", Stream = friend, Bus = FriendBus, VolumeDb = -3f };
        var babaiPlayer = new AudioStreamPlayer { Name = "DreamBabaiVoice", Stream = babai, Bus = BabaiBus, VolumeDb = -34f };
        tree.Root.AddChild(friendPlayer);
        tree.Root.AddChild(babaiPlayer);
        _friendVoice = friendPlayer;
        _babaiVoice = babaiPlayer;
        friendPlayer.Finished += friendPlayer.QueueFree;
        babaiPlayer.Finished += babaiPlayer.QueueFree;

        const double friendAt = .25, babaiAt = 1.0, blend = 2.2;
        _babaiPending = true;
        var fade = _friendFade = friendPlayer.CreateTween().SetParallel();
        fade.TweenCallback(Callable.From(() => friendPlayer.Play())).SetDelay(friendAt);
        fade.TweenProperty(friendFilter, "cutoff_hz", 420f, blend).SetDelay(friendAt + .3).SetTrans(Tween.TransitionType.Sine);
        fade.TweenProperty(friendPlayer, "volume_db", -36f, blend).SetDelay(friendAt + .4).SetTrans(Tween.TransitionType.Sine);
        var rise = _babaiRise = babaiPlayer.CreateTween().SetParallel();
        rise.TweenCallback(Callable.From(() =>
        {
            if (!ReferenceEquals(babaiPlayer, _babaiVoice)) return;
            _babaiPending = false;
            babaiPlayer.Play();
        })).SetDelay(babaiAt);
        rise.TweenProperty(babaiPlayer, "volume_db", -2f, 1.6).SetDelay(babaiAt).SetTrans(Tween.TransitionType.Sine);
        rise.TweenProperty(babaiFilter, "cutoff_hz", 11000f, 2.2).SetDelay(babaiAt + .2).SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.In);
    }

    /// <summary>An interrupted transition must not speak into a loaded session.</summary>
    internal static void Cancel(double fadeSeconds = 0)
    {
        StopVoiceMorph();
        Release(fadeSeconds);
    }

    // The blend lives on the scene root, outside the car's audio subtree.
    // Pause its delayed starts, filters and playback at the same instant.
    internal static void SetVoicePaused(bool paused)
    {
        if (paused == _voicesPaused) return;
        _voicesPaused = paused;
        static void SetVoice(AudioStreamPlayer? voice, Tween? tween, bool hold)
        {
            if (voice is null || !GodotObject.IsInstanceValid(voice) || voice.IsQueuedForDeletion()) return;
            voice.StreamPaused = hold;
            if (tween is null || !GodotObject.IsInstanceValid(tween) || !tween.IsValid()) return;
            if (hold) tween.Pause();
            else tween.Play();
        }
        SetVoice(_friendVoice, _friendFade, paused);
        SetVoice(_babaiVoice, _babaiRise, paused);
    }

    private static void StopVoiceMorph()
    {
        _babaiPending = _voicesPaused = false;
        static void Stop(AudioStreamPlayer? voice, Tween? tween)
        {
            // A queued node survives the input frame. Kill the delayed Play
            // callback before releasing a cancelled or replaced session.
            if (tween is not null && GodotObject.IsInstanceValid(tween) && tween.IsValid()) tween.Kill();
            if (voice is null || !GodotObject.IsInstanceValid(voice)) return;
            voice.Stop();
            voice.QueueFree();
        }
        Stop(_friendVoice, _friendFade);
        Stop(_babaiVoice, _babaiRise);
        _friendFade = _babaiRise = null;
        _friendVoice = _babaiVoice = null;
    }

    private static int EnsureDreamBus(string name, bool withEcho)
    {
        var index = AudioServer.GetBusIndex(name);
        if (index >= 0) return index;
        AudioServer.AddBus();
        index = AudioServer.BusCount - 1;
        AudioServer.SetBusName(index, name);
        AudioServer.SetBusSend(index, AudioSettingsService.VoiceBus);
        AudioServer.AddBusEffect(index, new AudioEffectLowPassFilter { CutoffHz = 9000f, Resonance = .6f }, 0);
        if (withEcho)
            AudioServer.AddBusEffect(index, new AudioEffectReverb { RoomSize = .85f, Damping = .35f, Wet = .42f, Dry = .8f, Spread = 1f });
        return index;
    }

    /// <summary>
    /// Removes the black. The caller has already covered the frame with its
    /// own blackout, so the default is an instant hand-over with no flash.
    /// </summary>
    internal static void Release(double fadeSeconds = 0)
    {
        var layer = _layer;
        _layer = null;
        if (_coverFade is { } cover && GodotObject.IsInstanceValid(cover) && cover.IsValid()) cover.Kill();
        _coverFade = null;
        if (layer is null || !GodotObject.IsInstanceValid(layer)) return;
        if (fadeSeconds <= 0 || !layer.IsInsideTree() || layer.GetNodeOrNull<ColorRect>("Black") is not { } black)
        {
            layer.QueueFree();
            return;
        }
        black.GetNodeOrNull<Node2D>("LensTrace")?.Hide();
        var fade = layer.CreateTween();
        fade.TweenProperty(black, "modulate:a", 0f, fadeSeconds)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        fade.TweenCallback(Callable.From(layer.QueueFree));
    }
}
