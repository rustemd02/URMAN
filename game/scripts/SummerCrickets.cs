using System;
using System.Buffers.Binary;
using Godot;

namespace Urman.Godot;

// Two insects in the grasses on either side of the road. Render the short
// stridulation pulses once; the audio thread only has a quiet PCM loop to play.
public partial class SummerCrickets : AudioStreamPlayer
{
    private Act1ConnectedWorld _world = null!;
    private float _gain;

    public override void _Ready()
    {
        _world = (Act1ConnectedWorld)GetParent();
        _world.VisibilityChanged += FollowVisibility;
        Bus = AudioSettingsService.OutdoorBus;
        Stream = Choir();
        VolumeDb = -80f;
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(_world)) _world.VisibilityChanged -= FollowVisibility;
    }

    private void FollowVisibility()
    {
        if (_world.IsVisibleInTree()) return;
        _gain = 0;
        VolumeDb = -80f;
        Stop();
    }

    public override void _Process(double delta)
    {
        var target = _world.IsVisibleInTree() && _world.ActiveZoneId == "village_day" && VillageSeason.Summer
            ? (VillageSeason.IsNight(false) ? 1f : .26f) : 0f;
        if (target == _gain) return;
        _gain = Mathf.MoveToward(_gain, target, (float)delta * .95f);
        VolumeDb = -29f + Mathf.LinearToDb(Mathf.Max(.002f, _gain));
        if (_gain == 0) Stop();
        else if (!Playing) Play();
    }

    private static AudioStreamWav Choir()
    {
        const int rate = 22050, frames = 17 * rate;
        var samples = new float[frames * 2];
        var rng = new Random(5261);
        void Chirps(float pitch, float pan, float gap, float delay, float level)
        {
            for (float start = delay; start < 16.65f; start += gap * (.77f + rng.NextSingle() * .52f))
            {
                if (rng.NextSingle() < .19f) continue;
                var pulses = rng.Next(3, 6);
                var spacing = .034f + rng.NextSingle() * .012f;
                var gain = level * (.44f + rng.NextSingle() * .56f);
                for (int j = 0; j < pulses; j++)
                {
                    var onset = (int)((start + j * spacing) * rate);
                    var hz = pitch + 52 * rng.NextSingle();
                    var length = (int)(rate * (.018f + .007f * rng.NextSingle()));
                    for (int n = 0; n < length; n++)
                    {
                        float u = n / (float)length, t = n / (float)rate;
                        var envelope = Mathf.Sin(Mathf.Pi * u);
                        var phase = Mathf.Tau * t * (hz - 47 * u);
                        var pulse = gain * envelope * envelope * (Mathf.Sin(phase)
                            + .13f * Mathf.Sin(phase * 2.035f) + .08f * (rng.NextSingle() - .5f));
                        samples[(onset + n) * 2] += pulse * (1f - pan);
                        samples[(onset + n) * 2 + 1] += pulse * pan;
                    }
                }
            }
        }
        Chirps(3690f, .29f, .71f, .12f, .92f);
        Chirps(4250f, .81f, .48f, .37f, .62f);
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2), (short)(Math.Clamp(samples[i], -1f, 1f) * 32000));
        return new AudioStreamWav { MixRate = rate, Format = AudioStreamWav.FormatEnum.Format16Bits,
            Stereo = true, Data = bytes, LoopBegin = 0, LoopEnd = frames, LoopMode = AudioStreamWav.LoopModeEnum.Forward };
    }
}
