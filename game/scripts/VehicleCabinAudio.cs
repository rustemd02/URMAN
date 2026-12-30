using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

/// <summary>
/// The Niva cabin mix. While the player sits inside, the exterior buses are
/// gently muffled on the existing Ambience and Loudspeaker chains (a low-pass
/// plus a high-shelf cut; no bus volume or mute is ever written, so the user's
/// saved settings stay exact), the car radio keeps its clear dash sound by
/// riding a dedicated Cabin bus, and a quiet synthesised heater bed joins. On
/// exit the effects are removed by identity, the radio returns to the Ambience
/// bus and the bed fades out. The bed is project-original synthesis (the same
/// approach as VehicleMechanicalAudio), so there are no new recordings to
/// license; one player, about 172 KiB of PCM, no per-frame allocations.
/// </summary>
public partial class VehicleCabinAudio : Node3D
{
    /// <summary>Interior sources (radio, heater bed) ride this bus while seated.
    /// It mirrors the Ambience volume so the existing slider still works.</summary>
    public const string CabinBus = "Cabin";

    // --- mix numbers ----------------------------------------------------------
    // Through the glass the high band dies first: a 12 dB/octave low-pass at
    // 2.1 kHz is about -3 dB at 2.1 kHz and -19 dB at 8 kHz, and the high-shelf
    // cut (950 Hz, x0.45 = -6.9 dB) takes another ~7 dB off the hiss that makes
    // the weather bed read as "outside". The PA cones are further away and
    // cheaper: 1.3 kHz low-pass and -6 dB overall.
    private const float AmbienceLowPassHz = 2100f;
    private const float AmbienceLowPassResonance = .18f;
    private const float AmbienceShelfHz = 950f;
    private const float AmbienceShelfGain = .45f; // linear gain, ~ -6.9 dB
    private const float ShelfResonance = .5f;
    private const AudioEffectFilter.FilterDB FilterOrder = AudioEffectFilter.FilterDB.Filter12Db;
    private const float PaLowPassHz = 1300f;
    private const float PaLowPassResonance = .12f;
    private const float PaAmplifyDb = -6f;
    // --- heater bed -----------------------------------------------------------
    private const int BedRate = 22050;
    private const int BedSeconds = 4;
    private const float BedRunningDb = -24f; // engine running: vent fan and block rumble
    private const float BedIdleDb = -30f;    // seated, ignition off: quiet cabin tone
    private const float BedSilentDb = -60f;
    private const float BedFadeDbPerSecond = 90f; // ~0.4 s from silence to -24 dB

    private readonly List<(int BusIndex, AudioEffect Effect)> _applied = new(4);
    private readonly List<AudioStreamPlayer3D> _movedRadioSpeakers = new(2);

    private VehicleController? _controller;
    private VehicleMechanicalAudio? _rideMotor;
    private AudioStreamPlayer? _bedPlayer;
    private AudioStreamPlayer? _rolling;
    private static System.Threading.Tasks.Task<byte[]>? _rollingPcm;
    private float _rollingSpeed;
    private bool _rollingUnavailable;
    // Share only the immutable PCM. Godot resources stay on the scene thread.
    private static System.Threading.Tasks.Task<byte[]>? _heaterPcm;
    private bool _inside;
    private bool _passengerCar;
    private float _glass;
    private AudioEffectLowPassFilter? _ambientLow, _paLow;
    private AudioEffectHighShelfFilter? _shelf;
    private AudioEffectAmplify? _paLevel;

    public override void _Ready()
    {
        // The mix must complete even when the tree is paused for a menu.
        ProcessMode = ProcessModeEnum.Always;
        SetMeta("presentationOwnership", "presentation-only; no collision, no save state");
        SetMeta("cabinMixOwner", "VehicleCabinAudio.cs; effects added on entry, removed on exit");
        SetMeta("ambienceLowPassHz", AmbienceLowPassHz);
        SetMeta("ambienceShelf", $"hz={AmbienceShelfHz};gain={AmbienceShelfGain}");
        SetMeta("paMix", $"lowPassHz={PaLowPassHz};amplifyDb={PaAmplifyDb}");
        _controller = GetParent() is { } visual ? visual.GetParent() as VehicleController : null;
        _passengerCar = _controller is null && GetParent().Name.ToString() is "PhotoWorldNivaArrival" or "PrologueNivaRide";
        if (DisplayServer.GetName() != "headless")
            _heaterPcm ??= System.Threading.Tasks.Task.Run(GenerateHeaterPcm);
    }

    public override void _Process(double delta)
    {
        if (_controller is not null && !GodotObject.IsInstanceValid(_controller))
        {
            _controller = null;
        }

        var dt = Mathf.Min((float)delta, .05f);
        // The arrival ride uses a camera on the visual, without a driver
        // controller. Hand the exterior back as soon as the player gets out.
        var inside = _controller?.Driver is not null || (_passengerCar
            && GetViewport().GetCamera3D() is { } camera && camera.GetParent() == GetParent());
        if (inside != _inside)
        {
            _inside = inside;
            if (inside) ApplyCabinMix();
            else ReleaseCabinMix();
        }

        if (_inside)
        {
            EnsureBedPlayer();
            if (_bedPlayer is not null && !_bedPlayer.Playing)
            {
                _bedPlayer.VolumeDb = BedSilentDb;
                _bedPlayer.Play();
            }
        }

        UpdateGlass(dt);
        FadeBed(dt);
        UpdateRolling(dt);
    }

    private void UpdateRolling(float dt)
    {
        if (_rollingUnavailable) return;
        var active = _inside && !GetTree().Paused;
        var driving = active && _controller?.Definition?.Kind == VehicleKind.Niva;
        var motor = active && _rideMotor is not null && IsInstanceValid(_rideMotor) ? _rideMotor : null;
        if (!driving && motor is null && _rolling is null) return;
        if (_rolling is null)
        {
            if (DisplayServer.GetName() == "headless")
            {
                _rollingUnavailable = true;
                return;
            }
            var pcm = _rollingPcm ??= System.Threading.Tasks.Task.Run(() => GenerateCabinPcm(true));
            if (!pcm.IsCompletedSuccessfully)
            {
                if (pcm.IsFaulted || pcm.IsCanceled)
                {
                    _rollingUnavailable = true;
                    GD.PushWarning($"Cabin road audio unavailable: {pcm.Exception?.GetBaseException().Message ?? "cancelled"}");
                }
                return;
            }
            _rolling = new AudioStreamPlayer
            {
                Name = "CabinRolling", Bus = CabinBus,
                Stream = BuildHeaterBed(pcm.Result), VolumeDb = BedSilentDb
            };
            AddChild(_rolling);
        }

        // Road noise follows chassis speed even in neutral or with the engine off.
        var speed = driving ? Mathf.Abs(_controller!.Speed) : motor?.RollingSpeed ?? 0f;
        _rollingSpeed = Mathf.Lerp(_rollingSpeed, speed, 1f - Mathf.Exp(-dt * 13f));
        if (_rollingSpeed < .2f && speed < .2f)
        {
            if (_rolling.Playing) _rolling.Stop();
            return;
        }
        var travel = Mathf.Clamp(_rollingSpeed / 16f, 0f, 1f);
        _rolling.PitchScale = .69f + .63f * travel;
        _rolling.VolumeDb = -22f + Mathf.LinearToDb(Mathf.Max(.01f, travel));
        if (!_rolling.Playing) _rolling.Play();
    }

    public override void _ExitTree()
    {
        _inside = false;
        _rideMotor = null;
        _rolling?.Stop();
        _rollingSpeed = 0f;
        RemoveAppliedEffects();
        RestoreRadioBus();
        SetMeta("cabinMix", "outside");
        if (_bedPlayer is not null && GodotObject.IsInstanceValid(_bedPlayer))
        {
            _bedPlayer.Stop();
            _bedPlayer.VolumeDb = BedSilentDb;
        }
        // A detached visual may be reattached. Rebind its controller and
        // reuse the existing child rather than adding a second heater.
        RequestReady();
    }

    private void ApplyCabinMix()
    {
        AudioSettingsService.EnsureBuses();
        // The passenger motor joins after _Ready and leaves when the car parks.
        if (_passengerCar) _rideMotor = GetParent().GetNodeOrNull<VehicleMechanicalAudio>("PhotoNivaDriveAudio");
        // Turning back through the door can reverse an unfinished release.
        if (_applied.Count != 0)
        {
            MoveRadioToCabin();
            SetMeta("cabinMix", "inside");
            return;
        }
        var ambience = AudioServer.GetBusIndex(AudioSettingsService.AmbienceBus);
        if (ambience != -1)
        {
            // No AudioEffectAmplify on Ambience: AmbientAudioDirector's voice
            // duck is the one Amplify owner on that bus.
            AppendEffect(ambience, _ambientLow = new AudioEffectLowPassFilter
            {
                CutoffHz = 19500f, Resonance = AmbienceLowPassResonance, Db = FilterOrder
            });
            AppendEffect(ambience, _shelf = new AudioEffectHighShelfFilter
            {
                CutoffHz = AmbienceShelfHz, Gain = 1f, Resonance = ShelfResonance
            });
        }

        var loudspeaker = AudioServer.GetBusIndex(AudioSettingsService.LoudspeakerBus);
        if (loudspeaker != -1)
        {
            AppendEffect(loudspeaker, _paLow = new AudioEffectLowPassFilter
            {
                CutoffHz = 19500f, Resonance = PaLowPassResonance, Db = FilterOrder
            });
            AppendEffect(loudspeaker, _paLevel = new AudioEffectAmplify { VolumeDb = 0f });
        }

        MoveRadioToCabin();
        SetMeta("cabinMix", "inside");
        SetMeta("appliedCabinEffects", _applied.Count);
    }

    private void ReleaseCabinMix()
    {
        RestoreRadioBus();
        SetMeta("cabinMix", "outside");
    }

    private void UpdateGlass(float dt)
    {
        if (_applied.Count == 0 || (_inside && _glass >= 1f)) return;
        _glass = Mathf.MoveToward(_glass, _inside ? 1f : 0f, dt / (_inside ? .26f : .42f));
        var mix = Mathf.SmoothStep(0f, 1f, _glass);
        if (_ambientLow is not null) _ambientLow.CutoffHz = 19500f * Mathf.Pow(AmbienceLowPassHz / 19500f, mix);
        if (_shelf is not null) _shelf.Gain = Mathf.Lerp(1f, AmbienceShelfGain, mix);
        if (_paLow is not null) _paLow.CutoffHz = 19500f * Mathf.Pow(PaLowPassHz / 19500f, mix);
        if (_paLevel is not null) _paLevel.VolumeDb = PaAmplifyDb * mix;
        if (!_inside && _glass == 0f) RemoveAppliedEffects();
    }

    private void AppendEffect(int busIndex, AudioEffect effect)
    {
        AudioServer.AddBusEffect(busIndex, effect);
        _applied.Add((busIndex, effect));
    }

    /// <summary>Removes exactly the effects this node appended, newest first so
    /// earlier owners keep their cached indices.</summary>
    private void RemoveAppliedEffects()
    {
        for (var applied = _applied.Count - 1; applied >= 0; applied--)
        {
            var (busIndex, effect) = _applied[applied];
            for (var index = AudioServer.GetBusEffectCount(busIndex) - 1; index >= 0; index--)
            {
                if (AudioServer.GetBusEffect(busIndex, index) == effect)
                {
                    AudioServer.RemoveBusEffect(busIndex, index);
                    break;
                }
            }
        }

        _applied.Clear();
        _glass = 0f;
        _ambientLow = _paLow = null;
        _shelf = null;
        _paLevel = null;
        SetMeta("appliedCabinEffects", 0);
    }

    /// <summary>
    /// The radio speakers are inside the cabin, so they must not pass through
    /// the muffling chain: only this vehicle's own radio players are moved, and
    /// only those still on the Ambience bus (a fixture or a rebus by the radio
    /// lane is left alone).
    /// </summary>
    private void MoveRadioToCabin()
    {
        _movedRadioSpeakers.Clear();
        if (_controller?.Radio is not { } radio)
        {
            return;
        }

        for (var index = 0; index < radio.GetChildCount(); index++)
        {
            if (radio.GetChild(index) is not AudioStreamPlayer3D speaker) continue;
            if (!speaker.Name.ToString().StartsWith("RadioSpeaker", StringComparison.Ordinal)) continue;
            if (speaker.Bus != AudioSettingsService.AmbienceBus) continue;
            // A bus change must never move the needle: keep the exact playback
            // position and playing state across the swap (the radio smoke
            // asserts the delivered audio follows its saved segment).
            var position = speaker.GetPlaybackPosition();
            var playing = speaker.Playing;
            speaker.Bus = CabinBus;
            if (playing && position > .0001d) speaker.Seek(position);
            _movedRadioSpeakers.Add(speaker);
        }
    }

    private void RestoreRadioBus()
    {
        foreach (var speaker in _movedRadioSpeakers)
        {
            if (GodotObject.IsInstanceValid(speaker) && speaker.Bus == CabinBus)
            {
                var position = speaker.GetPlaybackPosition();
                var playing = speaker.Playing;
                speaker.Bus = AudioSettingsService.AmbienceBus;
                if (playing && position > .0001d) speaker.Seek(position);
            }
        }

        _movedRadioSpeakers.Clear();
    }

    private void FadeBed(float dt)
    {
        if (_bedPlayer is null || !GodotObject.IsInstanceValid(_bedPlayer) || !_bedPlayer.Playing)
        {
            return;
        }

        var target = !_inside ? BedSilentDb : (_controller?.EngineRunning == true || _passengerCar ? BedRunningDb : BedIdleDb);
        if (Mathf.Abs(_bedPlayer.VolumeDb - target) > .05f)
        {
            _bedPlayer.VolumeDb = Mathf.MoveToward(_bedPlayer.VolumeDb, target, dt * BedFadeDbPerSecond);
        }
        else if (_bedPlayer.VolumeDb != target)
        {
            _bedPlayer.VolumeDb = target;
        }

        if (!_inside && _bedPlayer.VolumeDb <= BedSilentDb + .05f)
        {
            _bedPlayer.Stop();
        }
    }

    private void EnsureBedPlayer()
    {
        if (_bedPlayer is not null && GodotObject.IsInstanceValid(_bedPlayer)) return;
        _bedPlayer = null;
        if (_heaterPcm is not { IsCompleted: true } pcm) return;
        if (!pcm.IsCompletedSuccessfully)
        {
            _heaterPcm = null;
            GD.PushWarning($"Cabin heater audio unavailable: {pcm.Exception?.GetBaseException().Message ?? "cancelled"}");
            return;
        }
        _bedPlayer = new AudioStreamPlayer
        {
            Name = "CabinHeaterBed",
            Bus = CabinBus,
            Stream = BuildHeaterBed(pcm.Result),
            VolumeDb = BedSilentDb,
            Autoplay = false
        };
        AddChild(_bedPlayer);
    }

    // ------------------------------------------------------------------------
    // Heater bed: project-original synthesis. A fan hiss (one-pole low-passed
    // white noise) over a body rumble (a second, darker low-pass) with a faint
    // 118 Hz / 59.5 Hz motor hum; both filters run several laps around the
    // ring buffer, so the loop is exactly periodic at the seam and there is
    // nothing to crossfade. 4 s of 22.05 kHz mono PCM16 is 172 KiB.
    // ------------------------------------------------------------------------
    private static byte[] GenerateHeaterPcm() => GenerateCabinPcm(false);

    private static byte[] GenerateCabinPcm(bool rolling)
    {
        const int frames = BedRate * BedSeconds;
        const int laps = 4;
        var fanCoefficient = 1f - Mathf.Exp(-Mathf.Tau * (rolling ? 310f : 1500f) / BedRate);
        var bodyCoefficient = 1f - Mathf.Exp(-Mathf.Tau * (rolling ? 52f : 260f) / BedRate);
        var samples = new float[frames];
        var peak = GenerateBedSamples(samples, laps, fanCoefficient, bodyCoefficient, rolling);
        var gain = peak > .0001f ? .58f / peak : 0f;
        var data = new byte[frames * 2];
        for (var index = 0; index < frames; index++)
        {
            var value = Mathf.Clamp(samples[index] * gain, -.98f, .98f);
            var sample = (short)Math.Round(value * 32000f);
            data[index * 2] = (byte)(sample & 0xff);
            data[index * 2 + 1] = (byte)((sample >> 8) & 0xff);
        }
        return data;
    }

    private static AudioStreamWav BuildHeaterBed(byte[] data)
    {
        return new AudioStreamWav
        {
            Data = data,
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = BedRate,
            Stereo = false,
            LoopMode = AudioStreamWav.LoopModeEnum.Forward,
            LoopBegin = 0,
            LoopEnd = BedRate * BedSeconds
        };
    }

    private static float GenerateBedSamples(float[] samples, int laps, float fanCoefficient, float bodyCoefficient, bool rolling)
    {
        var fan = 0f;
        var body = 0f;
        var peak = 0f;
        for (var lap = 0; lap < laps; lap++)
        {
            // Warm up on the same ring that the last lap will render.
            var random = new System.Random(rolling ? 0x31B7 : 0x5A1A);
            for (var index = 0; index < samples.Length; index++)
            {
                var white = (float)(random.NextDouble() * 2.0 - 1.0);
                fan += fanCoefficient * (white - fan);
                body += bodyCoefficient * (white - body);
                if (lap != laps - 1) continue;
                // Retain the exact final-lap samples while measuring their peak;
                // encoding then needs no second replay of the RNG and filters.
                samples[index] = rolling ? fan - body : BedSample(fan, body, index);
                var magnitude = Mathf.Abs(samples[index]);
                if (magnitude > peak) peak = magnitude;
            }
        }

        return peak;
    }

    private static float BedSample(float fan, float body, int index)
    {
        var seconds = index / (float)BedRate;
        var hum = .16f * Mathf.Sin(Mathf.Tau * 118f * seconds)
            + .07f * Mathf.Sin(Mathf.Tau * 59.5f * seconds + .8f);
        return fan * .55f + body * 1.15f + hum * .10f;
    }
}
