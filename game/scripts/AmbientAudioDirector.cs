using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace Urman.Godot;

/// <summary>
/// Presentation-only zone ambience owner. The runtime kernel emits narrative
/// audio requests separately; this director owns only the continuous bed that
/// follows the active physical zone and never mutates story state.
/// </summary>
public partial class AmbientAudioDirector : Node
{
    public const string ManifestPath = "res://assets/audio/ambient_manifest.json";
    public const double CrossfadeDurationSeconds = 0.65;

    private const float TargetVolumeDb = -12f;
    private const float MutedVolumeDb = -60f;
    private const float VoiceDuckDb = -6f;
    private const double VoiceDuckTransitionSeconds = 0.08;

    private readonly Dictionary<string, AmbientStem> _stemsByZone = new(StringComparer.Ordinal);
    private readonly AudioStreamPlayer[] _players = new AudioStreamPlayer[2];
    private readonly string?[] _recordings = new string?[2];
    private Tween? _crossfadeTween;
    private LoadingScreenUi? _houseWindow;
    private Tween? _voiceDuckTween;
    private float _activeStemVolumeDb = TargetVolumeDb;
    private bool _bedEnabled = true;
    private bool _headless;
    private bool _lifecycleReady;
    private bool _voiceDuckActive;
    private int _activePlayerIndex = -1;
    private AudioEffectAmplify? _voiceDuckEffect;
    private static readonly string[] DuckBuses =
        [AudioSettingsService.AmbienceBus, AudioSettingsService.LoudspeakerBus, VehicleCabinAudio.CabinBus];
    private bool _cueDuck;
    private double _voiceHold;
    private int _voiceBus;
    private bool _physicalShelter;
    private bool _forestHush;
    private AudioEffectLowPassFilter? _wallFilter;
    private AudioEffectAmplify? _wallLevel;
    private float _shelterMix;
    private static readonly string[] ExteriorBuses =
        [AudioSettingsService.OutdoorBus, AudioSettingsService.LoudspeakerBus];
    private VillageSeason.Setting _season;
    private VillageSeason.Lighting _light;
    private float BedTargetDb => _bedEnabled && !_forestHush ? _activeStemVolumeDb : MutedVolumeDb;
    private string _requestedZone = string.Empty;
    private string? _requestedSubKey;

    /// <summary>
    /// The weather bed breathes: a slow two-sine gain drift with rare shallow
    /// dips so the blizzard stops sounding like a static loop (Widows Bay vibe
    /// brief, item 12). Applied only to the active bed player, never to the
    /// village or household players on the same bus.
    /// </summary>
    private double _breathTime;
    private double _nextDipAt = 25d;
    private double _dipStart = double.MinValue;
    private double _dipLength;
    private readonly RandomNumberGenerator _breathRandom = new();

    public string CurrentZoneId { get; private set; } = string.Empty;

    internal string? CurrentSubKey => _requestedSubKey;

    public string CurrentStemId { get; private set; } = string.Empty;

    public string CurrentStreamPath { get; private set; } = string.Empty;

    public int PlayerCount { get; private set; }

    public int ActivePlayerIndex => _activePlayerIndex;

    public double ConfiguredCrossfadeDurationSeconds => CrossfadeDurationSeconds;

    public bool VoiceDuckActive => _voiceDuckActive;

    /// <summary>
    /// Keeps the authored manifest gain while true. The debug sound panel can
    /// switch the continuous bed (the blizzard/wind weather bed) off so local
    /// village life is heard without it; switching back on restores the
    /// authored stem volume.
    /// </summary>
    public bool BedEnabled => _bedEnabled;

    public override void _Ready()
    {
        AddToGroup("ambient_audio");
        _breathRandom.Randomize();
        _headless = string.Equals(DisplayServer.GetName(), "headless", StringComparison.Ordinal);
        for (var index = 0; index < _players.Length; index++)
        {
            AudioSettingsService.EnsureBuses();
            var player = new AudioStreamPlayer
            {
                Name = $"AmbientPlayer{index + 1}",
                VolumeDb = MutedVolumeDb,
                Autoplay = false,
                Bus = AudioSettingsService.AmbienceBus
            };
            AddChild(player);
            _players[index] = player;
        }
        PlayerCount = _players.Length;
        LoadManifest();
        SetupVoiceDuckEffect();
        _wallFilter = new AudioEffectLowPassFilter { CutoffHz = 19500f, Resonance = .12f };
        _wallLevel = new AudioEffectAmplify { VolumeDb = 0f };
        foreach (var bus in ExteriorBuses)
        {
            var index = AudioServer.GetBusIndex(bus);
            AudioServer.AddBusEffect(index, _wallFilter);
            AudioServer.AddBusEffect(index, _wallLevel);
        }
        SetMeta("manifestPath", ManifestPath);
        SetMeta("ambientPlayerCount", PlayerCount);
        SetMeta("ambientCrossfadeSeconds", CrossfadeDurationSeconds);
        SetMeta("activePlayerIndex", _activePlayerIndex);
        SetMeta("ambientStatus", "manifest-loaded-awaiting-zone");
        _lifecycleReady = true;
    }

    public override void _ExitTree()
    {
        if (_voiceDuckEffect is not null)
        {
            _voiceDuckEffect.VolumeDb = 0f;
        }

        _lifecycleReady = false;
        _houseWindow = null;
        _crossfadeTween?.Kill();
        _voiceDuckTween?.Kill();
        RemoveEffects(ExteriorBuses, _wallFilter, _wallLevel);
        _wallLevel = null;
        _wallFilter = null;
        RemoveVoiceDuckEffect();
        foreach (var player in _players)
        {
            if (!IsUsablePlayer(player))
            {
                continue;
            }

            player.Stop();
            player.Stream = null;
        }

        _activePlayerIndex = -1;
        CurrentZoneId = string.Empty;
        CurrentStemId = string.Empty;
        CurrentStreamPath = string.Empty;
    }

    public override void _Process(double delta)
    {
        if (_headless || !_lifecycleReady)
        {
            return;
        }

        FollowVoiceBus(delta);
        FollowShelter(delta);
        if (CurrentZoneId is "village_day" or "kara_urman_night" && CurrentStemId.Length > 0
            && (_season != VillageSeason.Scene || _light != VillageSeason.Light))
            ApplyZone(_requestedZone, _requestedSubKey);
        var player = GetActivePlayer();
        if (player is null || !IsUsablePlayer(player) || player.Stream is null || !player.Playing)
        {
            return;
        }

        // Never fight an authored fade: crossfades and the panel's on/off
        // toggle own the volume while they run.
        if (_houseWindow is not null || _crossfadeTween?.IsValid() == true)
        {
            return;
        }

        if (!UsesWeatherBreath(CurrentStemId))
        {
            player.VolumeDb = BedTargetDb;
            return;
        }

        _breathTime += delta;
        var baseDb = BedTargetDb;
        if (baseDb <= MutedVolumeDb + 1f)
        {
            player.VolumeDb = baseDb;
            return;
        }

        var breath = 1.5f * Mathf.Sin((float)(_breathTime * Mathf.Tau / 28d))
            + 0.7f * Mathf.Sin((float)(_breathTime * Mathf.Tau / 9.5d));

        if (_breathTime >= _nextDipAt)
        {
            _dipStart = _breathTime;
            _dipLength = 2.0 + _breathRandom.Randf();
            _nextDipAt = _breathTime + 25d + _breathRandom.Randf() * 20d;
        }

        var dip = 0f;
        var age = _breathTime - _dipStart;
        if (age >= 0d && age <= _dipLength)
        {
            var half = (float)(_dipLength * .5d);
            dip = -3f * Mathf.Max(0f, 1f - Mathf.Abs((float)age - half) / Mathf.Max(.01f, half));
        }

        player.VolumeDb = baseDb + breath + dip;
    }

    private void FollowShelter(double delta)
    {
        if (_wallFilter is null || _wallLevel is null) return;
        var enclosed = _physicalShelter || CurrentZoneId is "house_old_pc" or "fap_clinic";
        var target = enclosed ? 1f : 0f;
        if (_shelterMix == target) return;
        // A door closes faster than distant detail returns on the way out.
        // Reverse from the current value when the player steps back.
        _shelterMix = Mathf.MoveToward(_shelterMix, target, (float)delta / (enclosed ? .34f : .56f));
        var wall = Mathf.SmoothStep(0f, 1f, _shelterMix);
        _wallFilter.CutoffHz = 19500f * Mathf.Pow(900f / 19500f, wall);
        _wallLevel.VolumeDb = -17f * wall;
        if (_shelterMix == 0f && GetActivePlayer() is { } player)
            player.Bus = AudioSettingsService.AmbienceBus;
    }

    internal void SetForestHush(bool hush)
    {
        if (CurrentZoneId != "photoworld_forest" || _forestHush == hush) return;
        _forestHush = hush;
        if (GetActivePlayer() is { } player) FadeBed(player, GetPlayer(1 - _activePlayerIndex));
    }

    public void StopForEnding()
    {
        _houseWindow = null;
        _crossfadeTween?.Kill();
        foreach (var player in _players) ReleasePlayer(player);
        _activePlayerIndex = -1;
        CurrentStemId = string.Empty;
        CurrentStreamPath = string.Empty;
        SetMeta("ambientStatus", "chapter-ended-silent");
    }

    public void SetZone(string zoneId) => SetZone(zoneId, subKey: null);

    // The same crossfade owner moves from outdoor wind to the licensed room
    // bed when the player physically enters a room inside the village zone.
    // Local stove/door/radio sources retain their own spatial playback.
    public void SetPhysicalShelter(bool sheltered)
    {
        if (_physicalShelter == sheltered) return;
        _physicalShelter = sheltered;
        SetMeta("physicalSheltered", sheltered);
        if (_requestedZone.Length > 0 && CurrentStemId.Length > 0)
            ApplyZone(_requestedZone, _requestedSubKey);
    }

    /// <summary>
    /// Temporarily lowers the ambience bus while a physical voice cue is
    /// active. The user volume remains owned by AudioSettingsService and is
    /// re-applied when the transient duck ends.
    /// </summary>
    public void SetVoiceDuck(bool enabled)
    {
        _cueDuck = enabled;
        // The caption queue owns its exact release time, including silent cues.
        _voiceHold = 0;
        ApplyVoiceDuck(enabled);
    }

    private void FollowVoiceBus(double delta)
    {
        // Prologue and spatial voices can play outside the caption queue.
        // Hold through the gaps between words without latching on room noise.
        if (_cueDuck || _voiceBus < 0) return;
        var peak = Mathf.Max(AudioServer.GetBusPeakVolumeLeftDb(_voiceBus, 0),
            AudioServer.GetBusPeakVolumeRightDb(_voiceBus, 0));
        _voiceHold = peak > -44f && !AudioServer.IsBusMute(_voiceBus)
            ? .24 : Math.Max(0, _voiceHold - delta);
        ApplyVoiceDuck(_voiceHold > 0, release: .32);
    }

    private void ApplyVoiceDuck(bool enabled, double release = VoiceDuckTransitionSeconds)
    {
        if (_voiceDuckEffect is null || _voiceDuckActive == enabled)
        {
            return;
        }

        _voiceDuckActive = enabled;
        _voiceDuckTween?.Kill();
        _voiceDuckTween = CreateTween();
        _voiceDuckTween.TweenProperty(
            _voiceDuckEffect,
            "volume_db",
            enabled ? VoiceDuckDb : 0f,
            enabled ? VoiceDuckTransitionSeconds : release);
    }

    /// <summary>
    /// Switches the whole active continuous bed on or off (a fade to silence,
    /// not a stop) so the debug sound panel can mute the blizzard bed without
    /// losing its loop position. The manifest stem gain is never edited.
    /// </summary>
    public void SetBedEnabled(bool enabled)
    {
        if (_bedEnabled == enabled)
        {
            return;
        }

        _bedEnabled = enabled;
        SetMeta("ambientBedEnabled", _bedEnabled);
        var player = GetActivePlayer();
        if (player is null || !IsUsablePlayer(player) || player.Stream is null)
        {
            return;
        }

        FadeBed(player, GetPlayer(1 - _activePlayerIndex));
    }

    /// <summary>
    /// AUDIO-003: a logical zone may carry sub-zone beds keyed
    /// `zoneId@subKey` in the manifest (e.g. `village_day@from_house`); the
    /// plain zone bed remains the fallback when no sub-key matches.
    /// </summary>
    public void SetZone(string zoneId, string? subKey)
    {
        if (!_lifecycleReady)
        {
            return;
        }

        _requestedZone = zoneId;
        _requestedSubKey = subKey;
        ApplyZone(zoneId, subKey);
    }

    /// <summary>
    /// Changes the route and the physical shelter state as one selection, so
    /// callers leaving or entering a shelter do not schedule an intermediate
    /// bed transition for the old route.
    /// </summary>
    public void SetZone(string zoneId, string? subKey, bool physicalShelter)
    {
        _physicalShelter = physicalShelter;
        SetMeta("physicalSheltered", physicalShelter);
        if (!_lifecycleReady)
        {
            return;
        }

        _requestedZone = zoneId;
        _requestedSubKey = subKey;
        ApplyZone(zoneId, subKey);
    }

    internal bool TryRestorePhotoAmbience(string zoneId, string? subKey, bool sheltered, string stemId)
    {
        if (!_lifecycleReady) return false;
        var key = sheltered ? ResolveBedKey("house_old_pc", null) : ResolveBedKey(zoneId, subKey);
        if (!_stemsByZone.TryGetValue(key, out var saved) || saved.Id != stemId)
        {
            // Older tickets paired the physical respawn point with the sound
            // of a different approach, e.g. the yard after cancelling at the bank.
            // Recover only an unambiguous match in this same outdoor zone.
            if (sheltered) return false;
            var prefix = zoneId + "@";
            string? match = null;
            foreach (var (candidate, stem) in _stemsByZone)
            {
                if (stem.Id != stemId || (candidate != zoneId && !candidate.StartsWith(prefix, StringComparison.Ordinal)))
                    continue;
                if (match is not null) return false;
                match = candidate;
            }
            if (match is null) return false;
            subKey = match == zoneId ? null : match[prefix.Length..];
        }
        SetZone(zoneId, subKey, sheltered);
        return CurrentZoneId == zoneId && CurrentStemId == stemId;
    }

    internal void LeadHouseWind(LoadingScreenUi print, JsonElement snapshot)
    {
        // The window leads only to the outdoor winter yard. Older mismatched
        // tickets still go through the ordinary restoration path unchanged.
        if (_headless || !_lifecycleReady || !VillageSeason.Winter
            || !snapshot.TryGetProperty("zoneId", out var zone) || zone.ValueKind != JsonValueKind.String || !zone.ValueEquals("village_day")
            || !snapshot.TryGetProperty("physicalSheltered", out var shelter) || shelter.ValueKind != JsonValueKind.False
            || !snapshot.TryGetProperty("stemId", out var stem) || stem.ValueKind != JsonValueKind.String
            || !snapshot.TryGetProperty("spawnPointId", out var spawn) || spawn.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)
            || !_stemsByZone.TryGetValue("village_day@from_house", out var yard)
            || !_stemsByZone.TryGetValue(ResolveBedKey("village_day", spawn.GetString()), out var saved)
            || !stem.ValueEquals(saved.Id) || saved.File != yard.File) return;

        LeadWinterWind(print, W03Controller.CourtyardAmbienceZoneId, "from_house");
    }

    internal void LeadBankWind(LoadingScreenUi print, RuntimeBridge bridge)
    {
        const string bank = "urman.fullgame:scene/pw-bank-approach";
        if (CurrentZoneId != "photoworld_common" || bridge.ActiveSceneId != bank
            || bridge.SessionIdentity is not { } session) return;
        LeadWinterWind(print, "photoworld_common", "pw-bank-approach",
            () => IsInstanceValid(bridge) && !bridge.IsQueuedForDeletion()
                && ReferenceEquals(session, bridge.SessionIdentity) && bridge.ActiveSceneId == bank);
    }

    private void LeadWinterWind(LoadingScreenUi print, string summerZone, string spawn, Func<bool>? stillReturning = null)
    {
        if (_headless || !_lifecycleReady || !VillageSeason.Winter
            || !_stemsByZone.TryGetValue(ResolveBedKey("village_day", spawn), out var winter)) return;
        // The lamp or spread has come into view. A faster load removes this
        // tween with the print, or has already handed the bed to the village.
        var lead = print.CreateTween();
        lead.TweenInterval(15d * .63);
        lead.TweenCallback(Callable.From(() =>
        {
            if (!IsInstanceValid(this) || !_lifecycleReady || print.IsQueuedForDeletion()
                || !VillageSeason.Winter || !_bedEnabled || _physicalShelter || _houseWindow is not null
                || CurrentZoneId != summerZone || stillReturning?.Invoke() == false
                || GetActivePlayer() is not { Playing: true } || CurrentStreamPath == winter.File) return;
            ApplyZone("village_day", spawn, print);
        }));
    }

    private void ApplyZone(string zoneId, string? subKey, LoadingScreenUi? window = null)
    {
        var bedKey = _physicalShelter ? ResolveBedKey("house_old_pc", null) : ResolveBedKey(zoneId, subKey);
        if (!_stemsByZone.TryGetValue(bedKey, out var stem))
        {
            throw new InvalidOperationException($"Ambient audio manifest has no stem for zone '{zoneId}'.");
        }

        // Keep the story stem as the return-ticket identity even when a
        // different season supplies its actual recording.
        _season = VillageSeason.Scene;
        _light = VillageSeason.Light;
        if (zoneId != "photoworld_forest") _forestHush = false;
        var (path, gain) = SelectRecording(zoneId, stem);
        var active = GetActivePlayer();
        if (CurrentZoneId == zoneId && CurrentStemId == stem.Id && CurrentStreamPath == path
            && _activeStemVolumeDb == gain && (active?.Playing == true || _headless)) return;

        var continuing = active?.Playing == true && CurrentStreamPath == path;
        var index = continuing ? _activePlayerIndex : _activePlayerIndex < 0 ? 0 : 1 - _activePlayerIndex;
        var incoming = GetPlayer(index);
        if (incoming is null) return;
        var claimWind = _houseWindow is not null && zoneId == "village_day"
            && (CurrentZoneId, subKey) is (W03Controller.CourtyardAmbienceZoneId, "from_house")
                or ("photoworld_common", "pw-bank-approach")
            && incoming.Playing && _recordings[index] == path;
        // A quick step back through a doorway can reverse a running fade.
        // Reuse both playheads, including the one still fading out.
        if (!incoming.Playing || _recordings[index] != path)
        {
            var stream = AudioSettingsService.LoadSound(path)
                ?? throw new InvalidOperationException($"Ambient audio stem could not be loaded: {path}.");
            ConfigureNativeLoop(stream, stem);
            ReleasePlayer(incoming);
            _recordings[index] = path;
            incoming.Stream = stream;
            if (!_headless) incoming.Play();
        }

        // Route only the outdoor side of the doorway through the wall filter.
        // On a reversal keep both playheads and the current filter envelope.
        var interior = stem.Id is "ambient.house-room" or "ambient.fap-institutional";
        if (interior && active is { Playing: true } && active != incoming
            && CurrentStemId is not ("ambient.house-room" or "ambient.fap-institutional"))
            active.Bus = AudioSettingsService.OutdoorBus;
        incoming.Bus = !interior && _shelterMix > 0f
            ? AudioSettingsService.OutdoorBus : AudioSettingsService.AmbienceBus;
        if (window is not null)
        {
            if (active is null || !incoming.Playing) return;
            // Keep the summer playhead and the visit's logical stem intact
            // until the actual spawn claims this same second player.
            FadeBed(incoming, active, window, gain);
            window.TreeExiting += () =>
            {
                if (_lifecycleReady && ReferenceEquals(_houseWindow, window))
                    FadeBed(active, incoming);
            };
            return;
        }
        _activeStemVolumeDb = gain;
        var transition = active?.Playing == true;
        CurrentZoneId = zoneId;
        CurrentStemId = stem.Id;
        CurrentStreamPath = path;
        _activePlayerIndex = index;
        SetMeta("currentZoneId", CurrentZoneId);
        SetMeta("currentStemId", CurrentStemId);
        SetMeta("currentStreamPath", CurrentStreamPath);
        SetMeta("loop", stem.Loop);
        SetMeta("activePlayerIndex", index);
        SetMeta("ambientTransition", transition ? "crossfade" : "initial-or-headless");
        SetMeta("ambientStatus", _headless ? "godot-audiostream-ready-headless" : "godot-audiostream-playing");
        if (claimWind)
        {
            // A fast build can finish mid-dissolve. Let that envelope finish
            // at its original speed rather than starting a second transition.
            _houseWindow = null;
            if (_crossfadeTween?.IsValid() != true) ReleasePlayer(active);
            return;
        }
        FadeBed(incoming, GetPlayer(1 - index));
    }

    private (string Path, float Gain) SelectRecording(string zoneId, AmbientStem stem)
    {
        if (_physicalShelter || VillageSeason.Winter || zoneId is not ("village_day" or "kara_urman_night"))
            return (stem.File, stem.VolumeDb);

        var night = VillageSeason.IsNight(zoneId == "kara_urman_night");
        var yard = stem.Id == "ambient.village-yard";
        if (VillageSeason.Autumn)
            return ("res://assets/audio/act1/foley/autumn_air.wav", night ? -17f : yard ? -16f : -12f);
        if (night) return ("res://assets/audio/act1/foley/still_air.wav", -16f);
        var garden = VillageSeason.Cozy || yard;
        var summer = _stemsByZone[garden ? "photoworld_house_courtyard" : "photoworld_common"];
        return (summer.File, summer.VolumeDb - (yard ? 3f : 1f));
    }

    private void FadeBed(AudioStreamPlayer incoming, AudioStreamPlayer? outgoing,
        LoadingScreenUi? window = null, float windowGain = MutedVolumeDb)
    {
        _crossfadeTween?.Kill();
        _houseWindow = window;
        var target = window is null ? BedTargetDb : windowGain;
        if (_headless || !incoming.Playing)
        {
            incoming.VolumeDb = target;
            ReleasePlayer(outgoing);
            return;
        }

        // Interpolate power, not dB. Two unrelated recordings at equal
        // nominal level should each be down 3 dB at the midpoint.
        static float Power(float db) => Mathf.DbToLinear(db * 2f);
        static float Gain(float power) => .5f * Mathf.LinearToDb(power);
        var start = Power(incoming.VolumeDb);
        var end = Power(target);
        var old = Power(outgoing?.VolumeDb ?? MutedVolumeDb);
        var floor = Power(MutedVolumeDb);
        _crossfadeTween = CreateTween();
        _crossfadeTween.TweenMethod(Callable.From<float>(u =>
        {
            var mix = Mathf.SmoothStep(0f, 1f, u);
            incoming.VolumeDb = Gain(Mathf.Lerp(start, end, mix));
            if (outgoing?.Playing == true)
                outgoing.VolumeDb = Gain(Mathf.Lerp(old, floor, mix));
        }), 0f, 1f, window is null ? CrossfadeDurationSeconds : 15d * (.98 - .63));
        _crossfadeTween.TweenCallback(Callable.From(() =>
        {
            if (_houseWindow is null) ReleasePlayer(outgoing);
        }));
    }

    private static bool UsesWeatherBreath(string stemId) => stemId is
        "ambient.village-day" or
        "ambient.kara-urman-edge" or
        "ambient.zirat-wind" or
        "ambient.village-arrival" or
        "ambient.village-yard" or
        "ambient.village-return";

    private string ResolveBedKey(string zoneId, string? subKey)
    {
        if (!string.IsNullOrWhiteSpace(subKey)
            && _stemsByZone.ContainsKey($"{zoneId}@{subKey}"))
        {
            return $"{zoneId}@{subKey}";
        }

        return zoneId;
    }

    private void LoadManifest()
    {
        if (!global::Godot.FileAccess.FileExists(ManifestPath))
        {
            throw new InvalidOperationException($"Ambient audio manifest is missing: {ManifestPath}.");
        }

        var source = global::Godot.FileAccess.GetFileAsString(ManifestPath);
        var manifest = JsonSerializer.Deserialize<AmbientManifest>(source, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });
        if (manifest?.Stems is null || manifest.Stems.Count == 0)
        {
            throw new InvalidOperationException("Ambient audio manifest contains no stems.");
        }

        foreach (var stem in manifest.Stems)
        {
            if (string.IsNullOrWhiteSpace(stem.Id) || string.IsNullOrWhiteSpace(stem.File) || stem.Zones is null || stem.Zones.Count == 0)
            {
                throw new InvalidOperationException("Ambient audio manifest contains an incomplete stem entry.");
            }

            if (!float.IsFinite(stem.VolumeDb) || stem.VolumeDb < MutedVolumeDb || stem.VolumeDb > 0f)
                throw new InvalidOperationException($"Ambient stem has invalid volumeDb: {stem.Id}.");

            foreach (var zone in stem.Zones)
            {
                if (!_stemsByZone.TryAdd(zone, stem))
                {
                    throw new InvalidOperationException($"Ambient audio manifest assigns more than one stem to zone '{zone}'.");
                }
            }
        }

        SetMeta("stemCount", manifest.Stems.Count);
        SetMeta("zoneCount", _stemsByZone.Count);
    }

    private void SetupVoiceDuckEffect()
    {
        _voiceBus = AudioServer.GetBusIndex(AudioSettingsService.VoiceBus);
        _voiceDuckEffect = new AudioEffectAmplify { VolumeDb = 0f };
        // One envelope across the outdoor mix, horns and the clean receiver.
        foreach (var bus in DuckBuses)
            AudioServer.AddBusEffect(AudioServer.GetBusIndex(bus), _voiceDuckEffect);
    }

    private void RemoveVoiceDuckEffect()
    {
        if (_voiceDuckEffect is null) return;
        RemoveEffects(DuckBuses, _voiceDuckEffect);
        _voiceDuckEffect = null;
        _cueDuck = _voiceDuckActive = false;
        _voiceHold = 0;
    }

    private static void RemoveEffects(string[] buses, params AudioEffect?[] effects)
    {
        // Cabin filters may have been inserted while a doorway was closing.
        foreach (var bus in buses)
        {
            var index = AudioServer.GetBusIndex(bus);
            if (index < 0) continue;
            for (var slot = AudioServer.GetBusEffectCount(index) - 1; slot >= 0; slot--)
                if (effects.Contains(AudioServer.GetBusEffect(index, slot)))
                    AudioServer.RemoveBusEffect(index, slot);
        }
    }

    private static void ConfigureNativeLoop(AudioStream stream, AmbientStem stem)
    {
        // The manifest owns these ambience resources. Restarting from Finished
        // left a main-thread-sized hole after each prepared seamless WAV, and
        // could also cut off the outgoing bed during a zone crossfade. Keep the
        // loop inside the mixer so its seam does not depend on scene frames.
        switch (stream)
        {
            case AudioStreamWav wav:
                wav.LoopBegin = 0;
                wav.LoopEnd = checked((int)Math.Round(wav.GetLength() * wav.MixRate));
                wav.LoopMode = stem.Loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled;
                break;
            case AudioStreamOggVorbis ogg:
                ogg.Loop = stem.Loop;
                ogg.LoopOffset = 0d;
                break;
            case AudioStreamMP3 mp3:
                mp3.Loop = stem.Loop;
                mp3.LoopOffset = 0d;
                break;
            default:
                throw new InvalidOperationException($"Ambient audio stem has no supported native loop: {stem.File}.");
        }
    }

    private AudioStreamPlayer? GetActivePlayer() => _lifecycleReady && _activePlayerIndex >= 0 && _activePlayerIndex < _players.Length
        ? GetPlayer(_activePlayerIndex)
        : null;

    private AudioStreamPlayer? GetPlayer(int index) => index >= 0 && index < _players.Length && IsUsablePlayer(_players[index])
        ? _players[index]
        : null;

    private static void ReleasePlayer(AudioStreamPlayer? player)
    {
        if (!IsUsablePlayer(player))
        {
            return;
        }

        player!.Stop();
        player.Stream = null;
        player.VolumeDb = MutedVolumeDb;
    }

    private static bool IsUsablePlayer(AudioStreamPlayer? player) =>
        player is not null && GodotObject.IsInstanceValid(player);

    private sealed class AmbientManifest
    {
        [JsonPropertyName("stems")]
        public List<AmbientStem> Stems { get; set; } = [];
    }

    private sealed class AmbientStem
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("file")]
        public string File { get; set; } = string.Empty;

        [JsonPropertyName("zones")]
        public List<string> Zones { get; set; } = [];

        [JsonPropertyName("volumeDb")]
        public float VolumeDb { get; set; } = TargetVolumeDb;

        [JsonPropertyName("loop")]
        public bool Loop { get; set; }
    }
}
