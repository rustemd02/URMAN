using Godot;

namespace Urman.Godot;

public partial class Act1DemoRoot
{
    // Keep the receiver colour off the passenger dialogue. The archive is
    // always the distributed programme, including in debug exports.
    private const string RideRadioStream = "res://assets/audio/act1/radio/music-one.wav";
    private const string RadioEvpStream = "res://assets/audio/act1/foley/forest/radio_evp.wav";
    private const string RideReceiverBus = "PrologueRideReceiver";
    private const float RideRadioVolumeDb = -14f;
    private AudioStreamPlayer? _rideRadio, _rideRadioHiss, _rideRadioInterference;
    private AudioEffectLowPassFilter? _rideRadioFilter;
    private bool _ownsRideReceiver;
    private float _rideRadioStartDelay = -1f, _rideRadioFade, _rideReceptionElapsed = -1f;

    private static AudioStream RideProgramme()
    {
#if TOOLS
        if (VehicleRadioPlayer.LocalSongs() is { } songs)
        {
            var programme = new AudioStreamPlaylist { StreamCount = songs.Count, Shuffle = false, Loop = true, FadeTime = .22f };
            for (var i = 0; i < songs.Count; i++) programme.SetListStream(i, songs[i].Stream);
            return programme;
        }
#endif
        return ResourceLoader.Load<AudioStream>(RideRadioStream);
    }

    private void StartRideRadio()
    {
        if (_rideRadio is not null || _rideRadioStartDelay >= 0f || !ResourceLoader.Exists(RideRadioStream)) return;
        _rideRadioStartDelay = 2.6f;
    }

    private void EnsureRideReceiver()
    {
        AudioSettingsService.EnsureBuses();
        var bus = AudioServer.GetBusIndex(RideReceiverBus);
        if (bus < 0)
        {
            AudioServer.AddBus();
            bus = AudioServer.BusCount - 1;
            AudioServer.SetBusName(bus, RideReceiverBus);
            _ownsRideReceiver = true;
            AudioServer.SetBusSend(bus, VehicleCabinAudio.CabinBus);
            AudioServer.AddBusEffect(bus, new AudioEffectLowPassFilter { CutoffHz = 4200f, Resonance = .5f });
            AudioServer.AddBusEffect(bus, new AudioEffectHighPassFilter { CutoffHz = 180f, Resonance = .5f });
        }
        _rideRadioFilter = AudioServer.GetBusEffect(bus, 0) as AudioEffectLowPassFilter;
        if (_rideRadioFilter is { } filter) filter.CutoffHz = 4200f;
    }

    private void SetRideRadioPaused(bool paused)
    {
        void Pause(AudioStreamPlayer? player)
        {
            if (player is not null && IsInstanceValid(player)) player.StreamPaused = paused;
        }
        Pause(_rideRadio);
        Pause(_rideRadioHiss);
        Pause(_rideRadioInterference);
    }

    private void UpdateRideRadio(float delta)
    {
        delta = Mathf.Clamp(delta, 0f, .1f);
        if (_rideRadioStartDelay >= 0f)
        {
            _rideRadioStartDelay -= delta;
            if (_rideRadioStartDelay <= 0f)
            {
                _rideRadioStartDelay = -1f;
                if (_rideNiva is null || !IsInstanceValid(_rideNiva)) return;
                EnsureRideReceiver();
                _rideRadio = new AudioStreamPlayer { Name = "PrologueRideRadio", Bus = RideReceiverBus,
                    Stream = RideProgramme(), VolumeDb = -60f };
                AddChild(_rideRadio);
                _rideRadioFade = 0f;
                // The disc opens with a clipped voice and an empty groove until
                // 14 s. Join the bow in flight, its held C just after Mansur.
                var archiveRide = _photoNivaDriving && _rideRadio.Stream is AudioStreamWav;
                var lead = Mathf.Clamp((float)(_photoNivaWakeVoiceEnds - _photoNivaDriveElapsed), 3.2f, 7f);
                _rideRadio.Play(archiveRide ? 75.24f - lead : 0f);
            }
        }
        if (_rideRadio is not { } radio || !IsInstanceValid(radio)) return;
        _rideRadioFade = Mathf.Min(1f, _rideRadioFade + delta / 3f);
        var violin = _photoNivaDriving && radio.Stream is AudioStreamWav;
        // Hold the answer until the opening between the trees. The last
        // five metres take the bow away just before the receiver clicks off.
        var field = violin ? Mathf.SmoothStep(30f, 35f, PhotoNivaFieldBeforeForest - _photoNivaApproachDistance) : 1f;
        var answer = 0f;
        var turnOff = field <= 0f;
        var signal = 1f;
        if (_rideReceptionElapsed >= 0f)
        {
            _rideReceptionElapsed += delta;
            var t = _rideReceptionElapsed - (_photoNivaDriving ? 0f : 5.5f);
            if (t >= 0f)
            {
                if (_rideRadioHiss is null)
                {
                    _rideRadioHiss = new AudioStreamPlayer { Name = "PrologueRadioHiss", Bus = RideReceiverBus,
                        Stream = BuildRideReceiverHiss(), VolumeDb = -60f };
                    AddChild(_rideRadioHiss);
                    _rideRadioHiss.Play();
                }
                // Let the violin drain away first. The same little phrase the
                // player followed through the trees breaks off before the answer.
                if (_rideRadioInterference is null && (!_photoNivaDriving || t >= 1.65f)
                    && (_photoNivaDriving || ResourceLoader.Exists(RadioEvpStream)))
                {
                    _rideRadioInterference = new AudioStreamPlayer
                    {
                        Name = "PrologueRadioStatic", Bus = RideReceiverBus,
                        Stream = _photoNivaDriving ? W01Controller.BuildForestRing(fragment: true)
                            : ResourceLoader.Load<AudioStream>(RadioEvpStream),
                        VolumeDb = _photoNivaDriving ? -12f : -32f
                    };
                    AddChild(_rideRadioInterference);
                    _rideRadioInterference.Play();
                }
                // Lose the station just long enough for the three familiar notes.
                // Let the same performance come back, still running underneath.
                var recovery = violin ? Mathf.SmoothStep(2.84f, 4f, t) : 0f;
                answer = recovery * field;
                var loss = Mathf.SmoothStep(0f, violin ? 1.55f : 3.2f, t) * (1f - recovery);
                var flutter = .5f + .5f * Mathf.Sin(t * 5.2f + .45f * Mathf.Sin(t * 2.1f));
                signal = Mathf.Lerp(1f, .045f, loss) * Mathf.Lerp(1f, .55f + .45f * flutter, loss);
                if (_rideRadioFilter is { } filter) filter.CutoffHz = Mathf.Lerp(4200f, 1300f, loss);
                var hiss = Mathf.SmoothStep(0f, .8f, t) * (1f - recovery);
                _rideRadioHiss.VolumeDb = -31f + Mathf.LinearToDb(Mathf.Max(.001f, hiss));
                turnOff |= !violin && t >= 3.6f;
            }
        }
        if (turnOff)
        {
            if (_rideNiva is { } niva && IsInstanceValid(niva))
                UiFoley.PlayWorld(this, niva.ToGlobal(new Vector3(0, 1.05f, -.55f)), "switch", -16f, 6f, 2f);
            StopRideRadio(.22);
            return;
        }
        if (violin)
        {
            var afterWake = (float)(_photoNivaDriveElapsed - _photoNivaWakeVoiceEnds);
            signal *= field * Mathf.Lerp(.32f, 1f, Mathf.SmoothStep(-.55f, .08f, afterWake));
            SetRideRadioFocus(radio.Playing ? answer : 0f);
        }
        // The reply is softer than the held C. Ride the whole phrase,
        // leaving the greeting, the ring and the playlist alone.
        var trim = radio.Stream is AudioStreamPlaylist ? -5f : 6.5f * answer;
        radio.VolumeDb = RideRadioVolumeDb + trim + Mathf.LinearToDb(Mathf.Max(.001f, signal * _rideRadioFade));
    }

    private void SetRideRadioFocus(float amount)
    {
        if (_photoNivaDriveAudio is not { PassengerRide: true } motor || !IsInstanceValid(motor)) return;
        var bus = AudioServer.GetBusIndex(VehicleCabinAudio.CabinBus);
        motor.PassengerRadioFocus = amount > 0f && bus >= 0 && !AudioServer.IsBusMute(bus)
            ? amount * Mathf.Clamp(Mathf.DbToLinear(AudioServer.GetBusVolumeDb(bus)), 0f, 1f) : 0f;
    }

    // Band-limited by the receiver bus. Continuous low-level noise has no
    // impulses or clipped sample edges, unlike a full-volume crackle effect.
    private static AudioStreamWav BuildRideReceiverHiss()
    {
        const int rate = 22050, samples = rate * 4;
        var data = new byte[samples * 2];
        var random = new Random(1917);
        for (var index = 0; index < samples; index++)
        {
            var edge = Math.Min(1f, Math.Min(index, samples - 1 - index) / 220f);
            var value = (short)((random.NextDouble() * 2.0 - 1.0) * 11000 * edge);
            data[index * 2] = (byte)(value & 255);
            data[index * 2 + 1] = (byte)((value >> 8) & 255);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = rate, Stereo = false, Data = data };
    }

    private void StopRideRadio(double fadeSeconds)
    {
        SetRideRadioFocus(0f);
        _rideRadioStartDelay = _rideReceptionElapsed = -1f;
        foreach (var player in new[] { _rideRadio, _rideRadioHiss, _rideRadioInterference })
        {
            if (player is null || !IsInstanceValid(player)) continue;
            player.StreamPaused = false;
            var fade = player.CreateTween();
            fade.TweenProperty(player, "volume_db", -60f, fadeSeconds);
            fade.TweenCallback(Callable.From(player.QueueFree));
        }
        _rideRadio = _rideRadioHiss = _rideRadioInterference = null;
    }

    private void ShutDownRideReceiver()
    {
        SetRideRadioFocus(0f);
        // A normal fade relinquishes its fields before playback has stopped.
        // Include those players while the audio server can still drain them.
        _rideRadioStartDelay = _rideReceptionElapsed = -1f;
        foreach (var child in GetChildren())
        {
            if (child is not AudioStreamPlayer player || player.Bus != RideReceiverBus) continue;
            player.Stop();
            player.Stream = null;
            player.QueueFree();
        }
        _rideRadio = _rideRadioHiss = _rideRadioInterference = null;
        _rideRadioFilter = null;
        if (!_ownsRideReceiver) return;
        var index = AudioServer.GetBusIndex(RideReceiverBus);
        if (index > 0) AudioServer.RemoveBus(index);
        _ownsRideReceiver = false;
    }

    private void RadioCatchesName()
    {
        if (_rideRadio is not null && _rideReceptionElapsed < 0f) _rideReceptionElapsed = 0f;
    }
}
