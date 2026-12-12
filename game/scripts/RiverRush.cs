using System;
using Godot;
using Field = Urman.Experiments.AgentBAct1.AgentBAct1HeightField;

namespace Urman.Godot;

// One moving source represents the nearest stretch of the channel.
public partial class RiverRush : AudioStreamPlayer3D
{
    internal Act1ConnectedWorld World = null!;

    public override void _Ready()
    {
        Bus = AudioSettingsService.AmbienceBus;
        UnitSize = 10;
        MaxDistance = 49;
        VolumeDb = -8;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || World.ActiveZoneId != "village_day" || GetViewport().GetCamera3D() is not { } camera)
        {
            if (Playing) Stop();
            return;
        }
        var listener = ((Node3D)GetParent()).ToLocal(camera.GlobalPosition);
        var x = Mathf.Clamp(listener.X, Field.MinX, Field.MaxX);
        var z = Act1ConnectedWorld.GorgeCentreZ(x);
        if (Mathf.Abs(listener.Z - z) >= MaxDistance)
        {
            if (Playing) Stop();
            return;
        }
        Position = new(x, Field.CollisionGround(x, z) + 1, z);
        if (Playing) return;
        Stream ??= MakeRush();
        Play();
    }

    private static AudioStreamWav MakeRush()
    {
        const int rate = 22050, frames = rate * 9;
        var random = new System.Random(4128);
        var pcm = new byte[frames * 2];
        float low = 0, mid = 0, high = 0;
        // Warm up the filters with the same noise as the tail for a seamless loop.
        var noise = new float[frames];
        for (int i = 0; i < frames; i++) noise[i] = random.NextSingle() * 2 - 1;
        for (int i = -512; i < frames; i++)
        {
            float n = noise[(i + frames) % frames];
            low += .027f * (n - low);
            mid += .18f * (n - mid);
            high += .68f * (n - high);
            if (i < 0) continue;
            float t = Mathf.Tau * i / frames;
            float spray = .16f + .047f * Mathf.Sin(5*t + Mathf.Sin(3*t)) + .028f * Mathf.Sin(13*t);
            float sample = low * 1.24f + mid * .36f + (high - mid) * spray;
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(
                pcm.AsSpan(i * 2, 2), (short)(Mathf.Clamp(sample, -1, 1) * 32767));
        }
        return new AudioStreamWav { MixRate = rate, Data = pcm, Format = AudioStreamWav.FormatEnum.Format16Bits,
            LoopMode = AudioStreamWav.LoopModeEnum.Forward, LoopEnd = frames };
    }
}
