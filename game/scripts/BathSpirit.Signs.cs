using Godot;

namespace Urman.Godot;

public partial class BathSpirit
{
    private enum Trace { None, Crossing, Pane, Reply, Glass, Behind, Ceiling, Steam, Power }
    private readonly RandomNumberGenerator _random = new();
    private float _gaze, _delay, _level, _startFade;
    private float _quiet, _nextBeat, _nextTrace;
    private Trace _trace, _previous;
    private int _beat;
    private bool _inBath, _inSteam;
    private AudioStream? _tap, _splash;
    internal bool LampOff { get; set; }
    internal event Action<string>? Sign;

    internal void ResetVisit()
    {
        _inBath = _inSteam = _visitSpent = false;
        _phase = Phase.Dormant;
        _phaseTime = _cooldownLeft = _breathClock = 0;
        _trace = _previous = Trace.None;
        _nextTrace = _quiet = _nextBeat = 0;
        _bedDb = SilentDb;
        _bedVoice?.Stop();
        _cueVoice?.Stop();
        Visible = false;
        ResetPose();
        if (_breathSteam is { } steam) steam.Visible = steam.Emitting = false;
    }

    internal void Disturb(string cause)
    {
        if (!_alone || Manifesting || _quiet > 0 || _trace != Trace.None) return;
        var trace = cause switch
        {
            "mirror" => Trace.Glass,
            "radio" => Trace.Power,
            "dark" => Trace.Behind,
            "steam" => Trace.Steam,
            "outside" => Trace.Pane,
            "coat" => Trace.Ceiling,
            "water" => Trace.Crossing,
            _ => Trace.Reply
        };
        if (trace == _previous) return;
        QueueTrace(trace, cause switch
        {
            "mirror" or "outside" => .37f,
            "radio" => 2.8f,
            "steam" => 1.7f,
            _ => _random.RandfRange(.8f, 2.25f)
        });
    }

    private void QueueTrace(Trace trace, float delay)
    {
        _trace = trace;
        _nextBeat = delay;
        _beat = 0;
    }

    // One sequence at a time. Individual beats use the same spatial voice
    // as the figure. The figure always takes precedence over indirect signs.
    private void TickSigns(float step, bool inside, bool wet, Vector3 local, bool dim)
    {
        _quiet = Mathf.Max(0, _quiet - step);
        if (inside && !_inBath) _nextTrace = _random.RandfRange(3, 7);
        if (inside && !wet && _inSteam && _quiet <= 0 && _trace == Trace.None && dim)
            QueueTrace(_previous == Trace.Glass ? Trace.Crossing : Trace.Glass, .8f);
        _inBath = inside;
        _inSteam = wet;
        if (!_alone || Manifesting || local.LengthSquared() > 36 ||
            (!inside && _trace is not (Trace.Pane or Trace.Reply)))
        {
            _trace = Trace.None;
            return;
        }
        if (_trace == Trace.None)
        {
            if (!dim || _quiet > 0 || (_nextTrace -= step) > 0) return;
            var pick = wet
                ? (_random.RandiRange(0, 1) == 1 ? Trace.Pane : Trace.Behind)
                : (_random.RandiRange(0, 1) == 1 ? Trace.Glass : Trace.Ceiling);
            QueueTrace(pick == _previous ? Trace.Crossing : pick, .2f);
        }
        if ((_nextBeat -= step) > 0) return;
        void At(AudioStream? stream, Vector3 position, float pitch, float db)
        {
            PlayCue(stream, pitch, db);
            if (_cueVoice != null) _cueVoice.GlobalPosition = _bathRoot!.ToGlobal(position);
        }
        var beat = _beat++;
        switch (_trace)
        {
            case Trace.Crossing:
                // Wet steps travel through the closed partition, then stop.
                At(_wetStepStream, new(beat == 1 ? .78f : .45f, .09f, wet ? 1.92f - beat*.8f : -1.7f + beat*.85f),
                    .82f + beat*.073f, -21 + beat*2);
                if (beat < 2) { _nextBeat = beat == 0 ? .84f : 1.13f; return; }
                break;
            case Trace.Reply:
                At(_tap, new(.38f, 1.54f, -2.29f), .69f + beat*.11f, -13);
                if (beat == 0) { _nextBeat = .45f; return; }
                break;
            case Trace.Steam:
                if (beat == 0)
                {
                    At(_splash, new(1.51f, .95f, -1.85f), .69f, -17);
                    _nextBeat = 1.45f;
                    return;
                }
                goto case Trace.Pane;
            case Trace.Pane:
                At(_tap, new(.65f, 1.72f, -2.4f), .87f, -15);
                Sign?.Invoke("glass");
                break;
            case Trace.Glass:
                Sign?.Invoke("mirror");
                At(_creakStream, new(1, 1.69f, 2.18f), .81f, -21);
                break;
            case Trace.Power:
                Sign?.Invoke("bulb");
                At(_exhaleStream, new(-1.6f, .89f, .68f), .83f, -16);
                break;
            case Trace.Ceiling:
                At(_creakStream, new(beat == 0 ? -1.4f : .62f, 2.41f, 1.55f), .77f + beat*.13f, -17);
                if (beat == 0) { _nextBeat = 1.84f; return; }
                break;
            case Trace.Behind:
                At(_exhaleStream, new(local.X > 0 ? -.66f : 1.1f, 1.54f, wet ? .08f : 2.09f), .86f, -18);
                break;
        }
        _previous = _trace;
        _trace = Trace.None;
        _quiet = _random.RandfRange(4, 8);
        _nextTrace = _random.RandfRange(12, 31);
    }
}
