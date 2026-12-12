using System;
using Godot;
using Field = Urman.Experiments.AgentBAct1.AgentBAct1HeightField;

namespace Urman.Godot;

// One moving source represents the nearest stretch of the channel.
public partial class RiverRush : AudioStreamPlayer3D
{
    internal Act1ConnectedWorld World = null!;
    internal bool UnderIce { get; init; }
    internal RiverRush? MainChannel { get; init; }
    internal float Openness { get; set; }
    private const int Rate = 22050, Frames = Rate * 9;
    private System.Threading.Tasks.Task<byte[]>? _samples;
    private float _sourceAlong = float.NaN;

    public override void _Ready()
    {
        Bus = AudioSettingsService.OutdoorBus;
        UnitSize = 10;
        MaxDistance = UnderIce ? 35 : 49;
        VolumeDb = UnderIce ? -60 : -8;
        if (MainChannel is not null)
        {
            UnitSize = 5;
            MaxDistance = 21;
            PitchScale = 1.13f;
            return;
        }
        var winter = UnderIce;
        _samples = System.Threading.Tasks.Task.Run(() => MakeRush(winter));
    }

    public override void _Process(double delta)
    {
        if (_samples is { IsCompleted: true, IsCompletedSuccessfully: false } failed)
        {
            GD.PushWarning($"River audio unavailable: {failed.Exception?.GetBaseException().Message ?? "cancelled"}");
            _samples = null;
        }
        var channel = MainChannel ?? this;
        var tributary = MainChannel is not null;
        var active = UnderIce ? IsInstanceValid(channel) && channel.IsInsideTree() && channel.Openness > 0f && VillageSeason.Winter
                              : World.ActiveZoneId == "village_day";
        if (!active || !IsVisibleInTree() || GetViewport().GetCamera3D() is not { } camera)
        {
            if (Playing) Stop();
            return;
        }
        var listener = ((Node3D)GetParent()).ToLocal(camera.GlobalPosition);
        float x, z;
        if (tributary)
        {
            // Only the iced reach beside the village path, including the bridge.
            z = Mathf.Clamp(listener.Z, -84f, 66f);
            x = (float)Field.RavineCentre(z);
        }
        else
        {
            x = Mathf.Clamp(listener.X, Field.MinX + 2f, Field.MaxX - 2f);
            z = Act1ConnectedWorld.GorgeCentreZ(x);
            if (UnderIce) z += .8f * Mathf.Sin(x / 7f);
        }
        var lateral = new Vector2(listener.X - x, listener.Z - z).Length();
        if (lateral >= MaxDistance)
        {
            if (Playing) Stop();
            return;
        }
        var along = tributary ? z : x;
        if (!float.IsFinite(_sourceAlong) || Mathf.Abs(along - _sourceAlong) >= .25f)
        {
            Position = new(x, Field.CollisionGround(x, z) + (UnderIce ? .08f : 1f), z);
            _sourceAlong = along;
        }
        if (UnderIce)
        {
            var shore = 1f - Mathf.SmoothStep(tributary ? 10f : 19f, MaxDistance, lateral);
            var level = (tributary ? -17f : -14f) + Mathf.LinearToDb(Mathf.Max(.005f, shore * channel.Openness));
            if (Mathf.Abs(VolumeDb - level) > .05f) VolumeDb = level;
        }
        if (Playing) return;
        if (Stream is null && !channel.PrepareStream()) return;
        if (tributary && Stream is null) Stream = channel.Stream;
        Play(tributary ? 3.17f : 0f);
    }

    // Both players share one PCM buffer but start at different phases and speeds.
    private bool PrepareStream()
    {
        if (Stream is null)
        {
            if (_samples is not { IsCompletedSuccessfully: true } ready) return false;
            Stream = new AudioStreamWav { MixRate = Rate, Data = ready.Result, Format = AudioStreamWav.FormatEnum.Format16Bits,
                LoopMode = AudioStreamWav.LoopModeEnum.Forward, LoopEnd = Frames };
            _samples = null;
        }
        return true;
    }

    private static byte[] MakeRush(bool underIce)
    {
        const int frames = Frames;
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
            // Ice absorbs most of the spray. Let the low current surge on
            // integer periods of the same loop, without a separate voice.
            float sample = underIce
                ? low * (1.55f + .27f * Mathf.Sin(2*t + Mathf.Sin(t))) + mid * .13f + (high - mid) * spray * .07f
                : low * 1.24f + mid * .36f + (high - mid) * spray;
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(
                pcm.AsSpan(i * 2, 2), (short)(Mathf.Clamp(sample, -1, 1) * 32767));
        }
        return pcm;
    }
}
