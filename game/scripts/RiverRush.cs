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
    private bool _continuousReach;
    private float _reachStart, _reachEnd, _waterLift, _leadGainDb;
    private Vector2[] _channel = Array.Empty<Vector2>();
    private float _segmentsPerMetre;
    private Rect2 _audibleBounds;

    public override void _Ready()
    {
        Bus = AudioSettingsService.OutdoorBus;
        UnitSize = 10;
        MaxDistance = UnderIce ? 35 : 49;
        VolumeDb = UnderIce ? -60 : -8;
        var tributary = MainChannel is not null;
        // The original village uses a short row of separate ice meshes.
        // AddChannelReach instead builds continuous sections up to the map edge.
        _continuousReach = UnderIce && GetParent().HasNode(tributary ? "RavineIce_0" : "GorgeIce_0");
        var inset = _continuousReach ? .25f : 2f;
        _reachStart = tributary ? -84f : Field.MinX + inset;
        _reachEnd = tributary ? 66f : Field.MaxX - inset;
        _waterLift = UnderIce ? .08f : 1f;
        if (_continuousReach)
        {
            _waterLift = tributary ? .164f : .092f;
            if (tributary)
            {
                var mouth = (float)Field.RavineCentre(-97f);
                _reachStart = Act1ConnectedWorld.GorgeCentreZ(mouth) + .8f * Mathf.Sin(mouth / 7f);
                _reachEnd = Field.MaxZ - inset;
            }
        }
        if (tributary)
        {
            UnitSize = 5;
            MaxDistance = 21;
            PitchScale = 1.13f;
        }
        // Match the row spacing and centre line used by AddChannelReach.
        // Store the longitudinal coordinate first for either branch.
        var count = Mathf.CeilToInt((_reachEnd - _reachStart) / .70f);
        _segmentsPerMetre = count / (_reachEnd - _reachStart);
        _channel = new Vector2[count + 1];
        for (var i = 0; i <= count; i++)
        {
            var d = Mathf.Lerp(_reachStart, _reachEnd, i / (float)count);
            var cross = tributary ? (float)Field.RavineCentre(d) : Act1ConnectedWorld.GorgeCentreZ(d);
            if (!tributary && UnderIce) cross += .8f * Mathf.Sin(d / 7f);
            _channel[i] = new Vector2(d, cross);
            _audibleBounds = i == 0 ? new Rect2(_channel[i], Vector2.Zero) : _audibleBounds.Expand(_channel[i]);
        }
        _audibleBounds = _audibleBounds.Grow(MaxDistance);
        if (tributary) return;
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
        var ear = tributary ? new Vector2(listener.Z, listener.X) : new Vector2(listener.X, listener.Z);
        if (!_audibleBounds.HasPoint(ear))
        {
            if (Playing) Stop();
            return;
        }
        // Start at the listener's station. Once the along-axis separation
        // exceeds the best distance, no further segment on that side can win.
        var pivot = Math.Clamp((int)((ear.X - _reachStart) * _segmentsPerMetre), 0, _channel.Length - 2);
        var nearest = _channel[pivot];
        var best = ear.DistanceSquaredTo(nearest);
        void Project(int i)
        {
            var a = _channel[i];
            var span = _channel[i + 1] - a;
            var t = Mathf.Clamp((ear - a).Dot(span) / span.LengthSquared(), 0f, 1f);
            var point = a + span * t;
            var distance = ear.DistanceSquaredTo(point);
            if (distance < best) { nearest = point; best = distance; }
        }
        Project(pivot);
        for (var i = pivot - 1; i >= 0; i--)
        {
            var gap = ear.X - _channel[i + 1].X;
            if (gap * gap >= best) break;
            Project(i);
        }
        for (var i = pivot + 1; i < _channel.Length - 1; i++)
        {
            var gap = _channel[i].X - ear.X;
            if (gap * gap >= best) break;
            Project(i);
        }
        var lateral = Mathf.Sqrt(best);
        if (lateral >= MaxDistance)
        {
            if (Playing) Stop();
            return;
        }
        var along = nearest.X;
        var x = tributary ? nearest.Y : along;
        var z = tributary ? along : nearest.Y;
        if (!float.IsFinite(_sourceAlong) || Mathf.Abs(along - _sourceAlong) >= .25f)
        {
            Position = new(x, Field.CollisionGround(x, z) + _waterLift, z);
            _sourceAlong = along;
            if (_continuousReach)
            {
                // Match the ice openings in AddChannelReach.Row. Reuse the
                // existing voice and keep the original peak at exposed water.
                var pulse = Mathf.Sin(along * .47f) * .17f + .24f * Mathf.Sin(along * .19f);
                var exposure = Mathf.SmoothStep(-.16f, .52f, Mathf.Sin(along * .29f) * .51f + pulse);
                _leadGainDb = -3f * (1f - exposure);
            }
        }
        if (UnderIce)
        {
            var shore = 1f - Mathf.SmoothStep(tributary ? 10f : 19f, MaxDistance, lateral);
            var level = (tributary ? -17f : -14f) + _leadGainDb
                + Mathf.LinearToDb(Mathf.Max(.005f, shore * channel.Openness));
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
