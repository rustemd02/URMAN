using System;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private const int RingRate = 24000;
    private const float RingReachLimit = 72f;
    private const float RingPeriod = 5.35f;
    private WorldFoleyPlayer? _forestRingPlayer;
    private (Vector3 Source, float Reach)? _interruptedRing;
    private static AudioStreamWav? _forestRingStream;
    private static AudioStreamWav? _callFailedStream;

    /// <summary>Start a soft, repeating polyphonic handset melody at a W01-local point.</summary>
    private void RingInForest(Vector3 localSource, float reach = 55f)
    {
        _interruptedRing = null;
        if (DisplayServer.GetName() == "headless" || !IsInsideTree()) return;
        reach = Mathf.Clamp(reach, 4f, RingReachLimit);
        if (_forestRingPlayer is { } existing && GodotObject.IsInstanceValid(existing) && !existing.IsQueuedForDeletion())
        {
            // The loop may be paused before its first physics tick. Moving
            // the source must not start a second request or bypass the pause.
            existing.Position = localSource;
            existing.MaxDistance = reach;
            return;
        }

        _forestRingStream ??= BuildForestRing();
        var player = _forestRingPlayer = new WorldFoleyPlayer
        {
            Name = "DistantForestHandsetRing",
            Position = localSource,
            Stream = _forestRingStream,
            Bus = AudioSettingsService.SfxBus,
            VolumeDb = -5.5f,
            MaxDb = -7.5f,
            UnitSize = 25f,
            MaxDistance = reach,
            AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
            MaxPolyphony = 1,
            Autoplay = false
        };
        AddChild(player);
        player.TreeExiting += () =>
        {
            // The main menu drops world sounds even when the same walk can
            // resume. A phase change or session reset clears the owner first.
            if (!ReferenceEquals(_forestRingPlayer, player)) return;
            _forestRingPlayer = null;
            _interruptedRing = (player.Position, player.MaxDistance);
        };
        UiFoley.StartWorldPlayer(player, freeOnFinish: false);
    }

    /// <summary>Stop the repeating phone cue when the scene beat changes or resets.</summary>
    private void StopForestRing()
    {
        _interruptedRing = null;
        if (_forestRingPlayer is not { } player) return;
        _forestRingPlayer = null;
        if (!GodotObject.IsInstanceValid(player) || player.IsQueuedForDeletion()) return;
        player.Cancel();
        player.QueueFree();
    }

    /// <summary>A short, quiet descending two-tone call failure from near the handset.</summary>
    private void CallFailedTone()
    {
        if (DisplayServer.GetName() == "headless" || !IsInsideTree()) return;
        _callFailedStream ??= BuildCallFailedTone();
        var camera = GetViewport().GetCamera3D();
        var source = camera is { } view
            ? view.GlobalPosition - view.GlobalBasis.Z * .24f - view.GlobalBasis.Y * .18f + view.GlobalBasis.X * .14f
            : GlobalPosition + Vector3.Up;
        var player = new WorldFoleyPlayer
        {
            Name = "HandsetCallFailed",
            Stream = _callFailedStream,
            Bus = AudioSettingsService.SfxBus,
            VolumeDb = -15f,
            UnitSize = 1.6f,
            MaxDistance = 5f,
            AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
            MaxPolyphony = 1
        };
        StartPrologueSample(player, source);
    }

    private const string PrologueSampleGroup = "w01_prologue_sample";

    private void StartPrologueSample(WorldFoleyPlayer player, Vector3 at)
    {
        player.AddToGroup(PrologueSampleGroup);
        AddChild(player);
        player.GlobalPosition = at;
        UiFoley.StartWorldPlayer(player);
    }

    private void StopPrologueSamples()
    {
        // The forest controller can outlive the prologue in the same scene tree.
        foreach (var node in GetChildren())
        {
            if (node is not WorldFoleyPlayer player || !player.IsInGroup(PrologueSampleGroup)
                || player.IsQueuedForDeletion()) continue;
            player.Cancel();
            player.QueueFree();
        }
    }

    internal static AudioStreamWav BuildForestRing(bool fragment = false)
    {
        // In the Niva the receiver catches only the first three notes.
        var duration = fragment ? .94f : RingPeriod;
        var frames = (int)(duration * RingRate);
        var data = new byte[frames * 2];
        // A small D-pentatonic hook. Two soft lower notes make the handset ring
        // harmonically, instead of sounding like a succession of notification beeps.
        var notes = new (float At, float Hz, float Length, float Gain)[]
        {
            (0f, 587.33f, .29f, .76f), (.29f, 739.99f, .25f, .72f),
            (.57f, 880f, .36f, .78f), (.95f, 739.99f, .25f, .68f),
            (1.23f, 659.25f, .24f, .68f), (1.50f, 587.33f, .36f, .74f),
        };
        var harmony = new (float At, float Hz, float Length, float Gain)[]
        {
            (.57f, 293.66f, .43f, .18f), (1.50f, 440f, .41f, .16f)
        };
        for (var frame = 0; frame < frames; frame++)
        {
            var time = frame / (float)RingRate;
            if (time >= 1.93f) break; // The remainder of the loop is quiet.
            float value = 0f;
            foreach (var note in notes) value += Bell(time, note.At, note.Hz, note.Length, note.Gain);
            foreach (var note in harmony) value += Bell(time, note.At, note.Hz, note.Length, note.Gain);

            // A barely audible, low motor pulse under the melody, like a phone
            // vibrating against cloth. It shares the same spatial source.
            var pulse = .5f + .5f * Mathf.Cos(Mathf.Tau * time / .34f);
            var vibration = time < 1.85f ? .018f * pulse * Mathf.Sin(Mathf.Tau * 74f * time) : 0f;
            value = MathF.Tanh((value + vibration) * 1.25f) * .23f;
            if (fragment) value *= 1f - Mathf.SmoothStep(.88f, duration, time);
            var sample = (short)(Math.Clamp(value, -.78f, .78f) * short.MaxValue);
            data[frame * 2] = (byte)sample;
            data[frame * 2 + 1] = (byte)(sample >> 8);
        }
        return new AudioStreamWav
        {
            MixRate = RingRate,
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            Data = data,
            LoopBegin = 0,
            LoopEnd = frames,
            LoopMode = fragment ? AudioStreamWav.LoopModeEnum.Disabled : AudioStreamWav.LoopModeEnum.Forward
        };
    }

    private static float Bell(float time, float start, float frequency, float length, float gain)
    {
        var age = time - start;
        if (age < 0f || age >= length) return 0f;
        var attack = 1f - Mathf.Exp(-age / .012f);
        var release = (1f-Mathf.SmoothStep(length*.46f,length,age))*Mathf.Exp(-age*3.2f);
        var partials = Mathf.Sin(Mathf.Tau * frequency * age)
            + .22f * Mathf.Sin(Mathf.Tau * frequency * 2f * age + .12f)
            + .045f * Mathf.Sin(Mathf.Tau * frequency * 3f * age + .31f);
        return partials * attack * release * gain;
    }

    private static AudioStreamWav BuildCallFailedTone()
    {
        const float duration = .56f;
        var frames = (int)(duration * RingRate);
        var data = new byte[frames * 2];
        for (var frame = 0; frame < frames; frame++)
        {
            var time = frame / (float)RingRate;
            var segment = time < .19f ? 0f : time < .26f ? -1f : time < .45f ? 1f : -1f;
            float value = 0f;
            if (segment >= 0f)
            {
                var age = segment == 0f ? time : time - .26f;
                var length = .19f;
                var sweep = segment == 0f ? Mathf.Lerp(660f, 580f, age / length) : Mathf.Lerp(520f, 450f, age / length);
                var envelope = Mathf.Sin(Mathf.Pi * Mathf.Clamp(age / length, 0f, 1f));
                value = (Mathf.Sin(Mathf.Tau * sweep * age) + .28f * Mathf.Sin(Mathf.Tau * sweep * 1.5f * age))
                    * envelope * .17f;
            }
            var sample = (short)(Math.Clamp(MathF.Tanh(value * 1.2f), -.6f, .6f) * short.MaxValue);
            data[frame * 2] = (byte)sample;
            data[frame * 2 + 1] = (byte)(sample >> 8);
        }
        return new AudioStreamWav { MixRate = RingRate, Format = AudioStreamWav.FormatEnum.Format16Bits, Data = data };
    }
}
