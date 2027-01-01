using Godot;

namespace Urman.Godot;

/// <summary>
/// AUDIO-010: shared UI/world foley helper. UI hosts attach a dedicated SFX-bus
/// player; world one-shots use source-positioned AudioStreamPlayer3D nodes and
/// the same cached samples. Presentation-only — no gameplay or narrative state.
/// </summary>
public static class UiFoley
{
    private const string FoleyDir = "res://assets/audio/act1/foley";
    private const string WorldFoleyGroup = "world_foley";
    private static readonly System.Collections.Generic.Dictionary<string, AudioStream?> Cache = new();
    private static readonly System.Collections.Generic.Dictionary<string, long> LastUse = new(System.StringComparer.Ordinal);
    private const int CacheCapacity = 24;
    private static long _useCounter;
    private static readonly Random Variation = new(67121);

    /// <summary>Creates and attaches an SFX-bus foley player for the host UI.</summary>
    public static AudioStreamPlayer Attach(Node host)
    {
        AudioSettingsService.EnsureBuses();
        var player = new AudioStreamPlayer
        {
            Name = "UiFoleyPlayer",
            Bus = AudioSettingsService.SfxBus,
            VolumeDb = -12f
        };
        host.AddChild(player);
        return player;
    }

    // Bind the tail to the scene, so closing the dialogue does not cut it short.
    internal static void PlayTitlePhrase(Node? owner, string name, float start, float level,
        double? end = null, double fadeOut = .6, string sample = "title")
    {
        if (owner is null || !GodotObject.IsInstanceValid(owner) || !owner.IsInsideTree()
            || owner.IsQueuedForDeletion() || DisplayServer.GetName() == "headless"
            || owner.GetNodeOrNull<AudioStreamPlayer>(name) is not null
            || LoadStream(sample) is not AudioStreamWav theme || theme.GetLength() <= start) return;

        // Never change the resource shared with the main menu.
        if (theme.LoopMode != AudioStreamWav.LoopModeEnum.Disabled)
        {
            theme = (AudioStreamWav)theme.Duplicate();
            theme.LoopMode = AudioStreamWav.LoopModeEnum.Disabled;
        }
        AudioSettingsService.EnsureBuses();
        var phrase = new AudioStreamPlayer
        {
            Name = name, Stream = theme, Bus = AudioSettingsService.AmbienceBus, VolumeDb = -60f
        };
        owner.AddChild(phrase);
        phrase.Finished += phrase.QueueFree;
        phrase.Play(start);
        var fade = phrase.CreateTween();
        const double attack = .07;
        fade.TweenProperty(phrase, "volume_db", level, attack);
        if (end is { } stop)
        {
            fade.TweenInterval(stop - start - attack - fadeOut);
            fade.TweenProperty(phrase, "volume_db", -60f, fadeOut);
            fade.TweenCallback(Callable.From(phrase.QueueFree));
        }
        if (owner.GetTree().GetFirstNodeInGroup("pause_menu") is not PauseMenuUi pause) return;
        void SetPaused(bool paused)
        {
            phrase.StreamPaused = paused;
            if (!fade.IsValid()) return;
            if (paused) fade.Pause();
            else fade.Play();
        }
        pause.PauseChanged += SetPaused;
        pause.ShowMainMenuRequested += phrase.QueueFree;
        phrase.TreeExiting += () =>
        {
            pause.PauseChanged -= SetPaused;
            pause.ShowMainMenuRequested -= phrase.QueueFree;
        };
        if (pause.IsOpen) SetPaused(true);
    }

    /// <summary>Plays a named UI foley sample; silent in headless runs.</summary>
    public static void Play(AudioStreamPlayer? player, string sample)
    {
        // Headless runs have no audio output; the ambient director applies
        // the same guard so teardown never races a playing sample.
        if (player is null || DisplayServer.GetName() == "headless")
        {
            return;
        }

        var sound = sample switch
        {
            "paper_open" => "page",
            "keyboard_key" => "keycap",
            "ui_click" => "button",
            _ => sample
        };
        var stream = LoadStream(sound);
        if (stream is null) return;

        // The print carries the same tuned cup resonance as the forest cue.
        player.PitchScale = sound == "forest_turn" ? 1f : .966f + Variation.NextSingle() * .068f;
        player.VolumeDb = sound switch
        {
            "button" => -18f,
            "keycap" or "album_open" => -15f,
            "page" or "prints" or "pencil" => -13f,
            _ => -12f
        };
        player.Stream = stream;
        player.Play();
    }

    /// <summary>
    /// Plays a one-shot at the physical source. The SFX bus keeps user volume
    /// authoritative; the bounded max distance prevents a remote gate from
    /// sounding like a UI cue at the listener.
    /// </summary>
    public static void PlayWorld(Node host, Vector3 globalPosition, string sample) =>
        PlayWorld(host, globalPosition, sample, -12f, 14f, 2f);

    /// <summary>
    /// A world one-shot with its own audible range: distant calls in the
    /// prologue forest carry tens of metres, unlike a door or a gate.
    /// Returns the player so a caller may move it (something running past).
    /// </summary>
    public static AudioStreamPlayer3D? PlayWorld(Node host, Vector3 globalPosition, string sample,
        float volumeDb, float maxDistance, float unitSize)
    {
        if (DisplayServer.GetName() == "headless"
            || !GodotObject.IsInstanceValid(host)
            || !host.IsInsideTree())
        {
            return null;
        }

        // Address doors ask for a wood tap. Keep single taps on props
        // and give the explicit knock action its two knuckle contacts.
        if (sample == "wood_tap" && host is InteractionTarget target
            && target.InteractionId.StartsWith("urman.address:knock/", StringComparison.Ordinal))
            sample = "knuckles";
        var stream = LoadStream(sample);
        if (stream is null)
        {
            return null;
        }

        AudioSettingsService.EnsureBuses();
        var player = new WorldFoleyPlayer
        {
            Name = $"WorldFoley_{sample}",
            Stream = stream,
            Bus = AudioSettingsService.SfxBus,
            VolumeDb = volumeDb,
            PitchScale = sample is "wood_tap" or "door_creak" or "knuckles" or "through_door" or "leaves"
                ? .958f + Variation.NextSingle() * .084f : 1f,
            UnitSize = unitSize,
            MaxDistance = maxDistance,
            Autoplay = false
        };
        host.AddChild(player);
        player.GlobalPosition = globalPosition;
        StartWorldPlayer(player);
        return player;
    }

    /// <summary>Register an attached spatial source for pause and scene cleanup.</summary>
    internal static void StartWorldPlayer(WorldFoleyPlayer player, bool freeOnFinish = true)
    {
        player.AddToGroup(WorldFoleyGroup);
        if (freeOnFinish) player.Finished += player.QueueFree;
        // An awaited interaction can finish after the pause menu opens. Keep
        // its request pending until Resume; StreamPaused cannot pause a native
        // playback that AudioStreamPlayer3D has not created yet.
        player.RequestPlay(player.GetTree().GetFirstNodeInGroup("pause_menu")
            is PauseMenuUi { IsOpen: true });
    }

    /// <summary>Pauses or resumes active source-positioned sounds.</summary>
    public static void SetWorldPaused(SceneTree tree, bool paused)
    {
        foreach (var node in tree.GetNodesInGroup(WorldFoleyGroup))
        {
            if (node is WorldFoleyPlayer player && GodotObject.IsInstanceValid(player)
                && !player.IsQueuedForDeletion())
            {
                player.SetWorldPaused(paused);
            }
        }
    }

    /// <summary>Stops and frees source-positioned sounds during lifecycle resets.</summary>
    public static void StopWorld(SceneTree tree)
    {
        foreach (var node in tree.GetNodesInGroup(WorldFoleyGroup))
        {
            if (node is WorldFoleyPlayer player && GodotObject.IsInstanceValid(player))
            {
                player.Cancel();
                player.QueueFree();
            }
        }
    }

    /// <summary>Test-only, like PainterlyMaterialLibrary.ClearCacheForHeadlessTests:
    /// the static stream cache would otherwise outlive the smoke scene and be
    /// reported as a resource still in use at exit.</summary>
    public static void ClearCacheForHeadlessTests()
    {
        Cache.Clear();
        LastUse.Clear();
        _useCounter = 0;
    }

    /// <summary>
    /// Bounded: foley one-shots are touched from many call sites and the set
    /// keeps growing with new sounds, so the cache evicts its least recently
    /// used entry instead of holding every sample for the session. A stream
    /// that is still playing stays alive through its player's own reference.
    /// </summary>
    private static AudioStream? LoadStream(string sample)
    {
        if (!Cache.TryGetValue(sample, out var stream))
        {
            var path = sample == "cutlery" ? "res://assets/audio/act1/village_life/cutlery.wav"
                : $"{FoleyDir}/{sample}.wav";
            stream = AudioSettingsService.LoadSound(path);
            Cache[sample] = stream;
            if (Cache.Count > CacheCapacity)
            {
                var oldest = LastUse.Where(entry => entry.Key != sample)
                    .OrderBy(entry => entry.Value).Select(entry => entry.Key).FirstOrDefault();
                if (oldest is not null)
                {
                    Cache.Remove(oldest);
                    LastUse.Remove(oldest);
                }
            }
        }

        LastUse[sample] = ++_useCounter;
        return stream;
    }
}
