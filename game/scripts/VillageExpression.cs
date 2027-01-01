using Godot;

namespace Urman.Godot;

// Clips drive posture, this layer articulates just the nearby face.
// The resident order is defined in rocket_village.EXPRESSIONS. The legacy
// kit has separate face and eyeball channels.
internal partial class VillageExpression : Node
{
    private MeshInstance3D _face = null!, _eyes = null!;
    private AnimationPlayer _player = null!;
    private Skeleton3D _rig = null!;
    private float _time, _wait, _talk, _worry;
    private double _elapsed;
    private int _head, _jaw, _left, _right;
    private Vector2 _gaze;
    private bool _child, _alsu, _active, _combined;

    private AlsuSpeech? _speech;
    private bool _gesture;
    private float _nextBlink, _blinkAge = 1, _beat, _glanceAge;
    private float _listening, _brow, _greeting, _lidResponse, _cheek;
    private bool _lastSpoken;
    private int _blinkCount, _glanceCount;
    private Vector2 _fixation;
    private MeshInstance3D? _silver;
    private Vector2 _swing, _swingSpeed;
    private Vector3 _pin, _pinSpeed;
    private bool _pinTracked;
    private const string Speakers = "village_speaking_face";
    private const float ListeningGazeReleaseSeconds = .55f;

    public VillageExpression() { }

    internal VillageExpression(MeshInstance3D face, MeshInstance3D eyes, AnimationPlayer player,
        uint seed, bool child, bool alsu)
    {
        Name = "VillageExpression";
        _face = face;
        _combined = face.GetBlendShapeCount() == 12;
        _eyes = eyes;
        _player = player;
        _rig = face.GetNode<Skeleton3D>(face.Skeleton);
        _head = _rig.FindBone("Head");
        _jaw = _rig.FindBone("Face_jaw");
        _left = _rig.FindBone("Face_risorius03_L");
        _right = _rig.FindBone("Face_risorius03_R");
        _time = (seed % 157) * .029f;
        _wait = 3.28f + (seed % 71) * .033f;
        _child = child;
        _alsu = alsu;
        _nextBlink = _wait - 1.12f;
        if (alsu && _combined) _speech = new AlsuSpeech();
        ProcessPriority = 5;
    }

    private void Articulate(float opening, float smile)
    {
        if (_jaw >= 0)
            _rig.SetBonePoseRotation(_jaw, new Quaternion(Vector3.Right, opening * .116f));
        void Corner(int index, float side)
        {
            if (index < 0) return;
            var rest = _rig.GetBoneRest(index).Origin;
            _rig.SetBonePosePosition(index, rest + new Vector3(side * .0014f, .00086f, 0) * smile);
        }
        Corner(_left, 1);
        Corner(_right, -1);
    }

    public override void _Ready()
    {
        if (_speech == null) return;
        AddToGroup(Speakers);
        if (GetParent().FindChild("Alsu_Silver_LOD0", true, false) is MeshInstance3D silver
            && silver.GetBlendShapeCount() == 4) _silver = silver;
        if (_eyes != _face)
        {
            var lashes = new ShaderMaterial {
                Shader = ResourceLoader.Load<Shader>("res://assets/third_party/rocketbox/alsu_lashes.gdshader")
            };
            foreach (MeshInstance3D fan in GetParent().FindChildren("Alsu_Hair_LOD*", "MeshInstance3D", true, false))
            {
                fan.SetSurfaceOverrideMaterial(0, lashes);
                fan.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
        }
        // The hairline, braid and skin share one portrait. Bind the atlas
        // after seasonal selection, including the braid over the hood.
        if (_face.GetSurfaceOverrideMaterial(0) is ShaderMaterial face)
        {
            var atlas = face.GetShaderParameter("portrait");
            foreach (var pattern in new[] { "Alsu_Wisps_LOD*", "Alsu_*Braid_LOD*" })
                foreach (MeshInstance3D mesh in GetParent().FindChildren(pattern, "MeshInstance3D", true, false))
                    if (mesh.GetSurfaceOverrideMaterial(0) is ShaderMaterial hair)
                        hair.SetShaderParameter("roots", atlas);
        }
    }

    // One mouth per line, even during a swap of seasonal scenes. A world
    // actor can be absent (journal text, narration or a remote speaker).
    internal static VillageExpression? BeginLine(SceneTree tree, string? role, string id, string text, double duration)
    {
        if (role != "alsu" || id == "urman.fullgame:text/dialogue-alsu-confession") return null;
        VillageExpression? speaker = null;
        var nearest = 100f;
        foreach (var node in tree.GetNodesInGroup(Speakers))
        {
            if (node is not VillageExpression face || !face._face.IsVisibleInTree()
                || face.GetViewport().GetCamera3D() is not { } camera) continue;
            float distance = camera.GlobalPosition.DistanceSquaredTo(((Node3D)face.GetParent()).GlobalPosition);
            if (distance >= nearest) continue;
            nearest = distance;
            speaker = face;
        }
        if (speaker?._speech is { } speech)
        {
            speech.Start(text, duration);
            speaker._greeting = id.Contains(":text/greeting-", StringComparison.Ordinal) ? 1.58f : 0;
            speaker._listening = 0;
        }
        return speaker;
    }

    internal void EndLine() => _speech?.Release();

    private void Gesture(bool speaking, string clip)
    {
        // Only borrow a standing idle. The walk controller retains the
        // legs, and can take over at any point in the sentence.
        if (_gesture && clip != "Alsu_Talk") _gesture = false;
        if (_gesture && !speaking)
        {
            GeneratedCharacterKitDressing.PlayClip((Node3D)GetParent(), "Idle", .32);
            _gesture = false;
        }
        else if (speaking && clip == "Alsu_Idle")
            _gesture = GeneratedCharacterKitDressing.PlayClip((Node3D)GetParent(), "Talk", .28);
    }

    private float Blink(float dt)
    {
        _blinkAge += dt;
        _nextBlink -= dt;
        if (_nextBlink <= 0)
        {
            _blinkAge = 0;
            _nextBlink = 3.78f + 1.25f * Mathf.Sin(++_blinkCount * 2.4f);
        }
        return Mathf.SmoothStep(0f, .075f, _blinkAge) * (1 - Mathf.SmoothStep(.102f, .245f, _blinkAge));
    }

    private void SwingDrops(Transform3D head, float dt)
    {
        if (_silver == null || dt < .0001f) return;
        // Midpoint of the two earring loops in the F07 head frame. A
        // short damped pendulum follows gravity and the wearer's motion.
        Vector3 pin = head * new Vector3(0,.041f,.019f);
        Vector3 speed = (pin-_pin)/dt;
        Vector3 acceleration = Vector3.Zero;
        if (!_pinTracked || speed.LengthSquared() > 25f)
        {
            _swing = _swingSpeed = Vector2.Zero;
            speed = Vector3.Zero;
            _pinTracked = true;
        }
        else acceleration = ((speed-_pinSpeed)/dt).LimitLength(4f);
        _pin = pin;
        _pinSpeed = speed;
        Vector3 down = head.Basis.Orthonormalized().Transposed() * (Vector3.Down - acceleration/9.81f);
        var target = new Vector2(down.X,down.Z).LimitLength(.215f);
        int steps = Mathf.CeilToInt(dt*120);
        float h = dt/steps;
        for (int i=0; i<steps; i++)
        {
            _swingSpeed += ((target-_swing)*490 - _swingSpeed*24)*h;
            _swing += _swingSpeed*h;
        }
        // Combined weights must fit the normalised morph budget.
        var tilt = _swing / Mathf.Max(.24f, Mathf.Abs(_swing.X)+Mathf.Abs(_swing.Y));
        _silver.SetBlendShapeValue(0, Mathf.Max(0,tilt.X));
        _silver.SetBlendShapeValue(1, Mathf.Max(0,-tilt.X));
        _silver.SetBlendShapeValue(2, Mathf.Max(0,tilt.Y));
        _silver.SetBlendShapeValue(3, Mathf.Max(0,-tilt.Y));
    }

    public override void _Process(double delta)
    {
        _elapsed += delta;
        // Keep short consonants and eyelid closures smooth at 40–60 fps.
        // Distant actors retain their slower visibility checks.
        bool followFrame = _speech != null && (_speech.Active || _listening > 0 || _blinkAge < .25f);
        if (_elapsed < (followFrame ? 0 : .033) || !GodotObject.IsInstanceValid(_face)
            || !GodotObject.IsInstanceValid(_eyes) || !GodotObject.IsInstanceValid(_rig)) return;
        var mouth = _speech?.Sample((float)_elapsed) ?? default;
        var dt = Mathf.Min(.1f, (float)_elapsed);
        _elapsed = 0;
        var camera = GetViewport().GetCamera3D();
        bool speaking = _speech?.Active == true;
        if (camera == null || !_face.IsVisibleInTree()
            || camera.GlobalPosition.DistanceSquaredTo(((Node3D)GetParent()).GlobalPosition) > 100f)
        {
            if (_gesture) Gesture(false, _player.CurrentAnimation.ToString());
            _speech?.Stop();
            // Keep a distant person from freezing mid-word or mid-blink.
            if (_active)
            {
                Articulate(0, 0);
                for (int i = 0; i < _face.GetBlendShapeCount(); i++) _face.SetBlendShapeValue(i, 0);
                if (_eyes != _face)
                    for (int i = 0; i < _eyes.GetBlendShapeCount(); i++) _eyes.SetBlendShapeValue(i, 0);
                _active = false;
                _talk = _worry = _lidResponse = _cheek = _brow = _listening = 0;
                _lastSpoken = false;
                _pinTracked = false;
                _gaze = Vector2.Zero;
            }
            _elapsed = -.33;
            return;
        }

        if (_speech != null)
        {
            if (_lastSpoken && !speaking) _listening = 1.12f;
            _lastSpoken = speaking;
            _listening = Mathf.Max(0, _listening-dt);
            _greeting = speaking ? Mathf.Max(0, _greeting-dt) : 0;
            _brow = Mathf.Lerp(_brow, _speech.Question, 1-Mathf.Exp(-16*dt));
            _lidResponse = Mathf.Lerp(_lidResponse, .065f*_brow + .11f*_cheek, 1-Mathf.Exp(-9*dt));
        }
        _active = true;
        _time += dt;
        var clip = _player.CurrentAnimation.ToString();
        bool talkClip = !_gesture && clip.EndsWith("_Talk", StringComparison.Ordinal);
        if (_speech != null) Gesture(speaking, clip);
        _talk = Mathf.MoveToward(_talk, speaking || talkClip ? 1f : 0f, dt*6);
        _beat = Mathf.Lerp(_beat, mouth.Accent, 1-Mathf.Exp(-11*dt));
        _worry = Mathf.MoveToward(_worry, clip.EndsWith("_Tension", StringComparison.Ordinal) ? 1f : 0f, dt*2);
        var blink = _speech != null ? Blink(dt) : 1 - Mathf.SmoothStep(.017f,.098f,Mathf.Abs(_time % _wait - .12f));
        var voice = _talk * Mathf.Clamp(.34f + .31f*Mathf.Sin(21*_time) + .27f*Mathf.Sin(13*_time), 0, 1);
        var warmth = (1-_worry) * ((_child ? .066f : _alsu ? .26f : .09f)
            + .036f*Mathf.Sin(1.64f*_time) + .20f*_talk);
        if (_speech != null)
        {
            // Reserve a visible smile for a greeting or a response. The
            // resting lip line should not oscillate while she listens.
            float smile = .09f + .012f*Mathf.Sin(1.11f*_time);
            var greeting = Mathf.SmoothStep(0,.57f,_greeting) * (1-Mathf.SmoothStep(.71f,1.58f,_greeting));
            // Let the cheeks carry the expression across consonants. After
            // the last syllable the corners settle into a listening pose.
            var answer = Mathf.SmoothStep(0,.63f,_listening)*(1-Mathf.SmoothStep(.87f,1.12f,_listening));
            var target = smile + .105f*_beat + .36f*greeting + .05f*_brow + .145f*answer;
            _cheek = Mathf.Lerp(_cheek, target, 1-Mathf.Exp(-(target>_cheek ? 12 : 7)*dt));
            warmth = (1-_worry)*Mathf.Min(.55f,_cheek);
        }
        // Keep walkers looking along their route. During a conversation
        // follow a nearby listener within the natural range of eye travel.
        var aim = new Vector2(.08f*Mathf.Sin(2.16f*_time), .034f*Mathf.Sin(1.32f*_time));
        if (_speech != null)
        {
            // Short fixations with a quick shift between them, without a
            // perpetual side-to-side oscillation of both pupils.
            _glanceAge -= dt;
            if (_glanceAge <= 0)
            {
                _glanceCount++;
                _glanceAge = 1.12f + .57f*Mathf.Sin(2.69f*_glanceCount);
                _fixation = new Vector2(.108f*Mathf.Sin(4.2f*_glanceCount),
                    .048f*Mathf.Sin(1.89f*_glanceCount) - (_glanceCount % 5 == 0 ? .105f : 0));
            }
            // Hold the first returned look, then blend it back into the
            // speaker's own fixation over the rest of the listening beat.
            aim = _fixation * (1-.73f*Mathf.SmoothStep(0,ListeningGazeReleaseSeconds,_listening));
        }
        bool listening = _alsu && _combined && clip.EndsWith("_Idle", StringComparison.Ordinal);
        if (_head >= 0 && (_talk > 0 || listening || _silver != null))
        {
            var head = _rig.GlobalTransform * _rig.GetBoneGlobalPose(_head);
            // The imported head bone uses the FBX local axes. Remove its
            // bind rotation so the aim is measured in the actor's +Z frame.
            if (_combined)
                head.Basis *= _rig.GetBoneGlobalRest(_head).Basis.Inverse();
            SwingDrops(head, dt);
            var pivot = _alsu && _combined ? new Vector3(0,.090f,.086f) : new Vector3(0,.105f,.045f);
            var view = head.AffineInverse() * camera.GlobalPosition - pivot;
            if (view.Z > .2f)
            {
                var contact = Mathf.Max(_talk, Mathf.SmoothStep(0,ListeningGazeReleaseSeconds,_listening));
                if (listening)
                {
                    float near = 1 - Mathf.SmoothStep(2f, 3.8f, view.Length());
                    float facing = 1 - Mathf.SmoothStep(.40f,.72f,Mathf.Abs(view.X/view.Z));
                    contact = Mathf.Max(contact, .98f * near * facing);
                }
                if (_speech != null)
                {
                    // The F07 eye poses span about 20 degrees horizontally
                    // but only 7.4 up and 9.8 down. Measure pitch after yaw.
                    float yaw = Mathf.Atan2(view.X, view.Z);
                    float pitch = Mathf.Atan2(view.Y, new Vector2(view.X,view.Z).Length());
                    aim += new Vector2(Mathf.Clamp(2.95f*yaw, -.88f,.88f),
                        Mathf.Clamp((pitch > 0 ? 7.7f : 5.85f)*pitch, -.84f,.84f)) * contact;
                }
                else
                    aim += new Vector2(Mathf.Clamp(3.2f*view.X/view.Z, -.62f,.62f),
                        Mathf.Clamp(4f*view.Y/view.Z, -.55f,.5f)) * contact;
            }
        }
        _gaze = _gaze.Lerp(aim, 1-Mathf.Exp(-14f*dt));
        Articulate(voice, warmth);
        var closure = Mathf.Lerp(_child ? .128f : _alsu ? .092f : .055f, 1f, blink);
        if (_combined)
        {
            // Complete visemes already include the jaw. Crossfade between
            // them rather than adding three independent jaw displacements.
            var round = Mathf.Max(0, Mathf.Sin(8.7f * _time)) * (_alsu ? .55f : .64f);
            var spread = Mathf.Max(0, -Mathf.Sin(8.7f * _time)) * .52f;
            bool line = _speech != null && !talkClip;
            _face.SetBlendShapeValue(0, Mathf.Lerp(_alsu ? .028f : .155f, 1f, blink));
            _face.SetBlendShapeValue(1, line ? mouth.Open : voice * (1-round-spread) * (_alsu ? .52f : .68f));
            _face.SetBlendShapeValue(2, line ? warmth * Mathf.Max(0, 1-1.15f*mouth.Round-.62f*mouth.Open) : warmth * .46f * (_alsu ? 1 - .65f * voice * round : 1));
            _face.SetBlendShapeValue(3, _worry * .52f + .075f * _beat + .37f*_brow);
            _face.SetBlendShapeValue(4, line ? mouth.Round : voice * round);
            _face.SetBlendShapeValue(5, line ? mouth.Closed : _alsu ? .16f * Mathf.Max(0, _talk - 3 * voice) : (_talk-voice) * .26f);
            _face.SetBlendShapeValue(6, line ? mouth.Wide : voice * spread);
            _face.SetBlendShapeValue(7, ((_alsu ? .37f : .22f)*warmth + .24f*_worry + _lidResponse) * (1-blink));
            _face.SetBlendShapeValue(8, Mathf.Max(0, _gaze.X));
            _face.SetBlendShapeValue(9, Mathf.Max(0, -_gaze.X));
            var vertical = _gaze.Y * (_alsu ? 1 - blink : 1);
            _face.SetBlendShapeValue(10, Mathf.Max(0, vertical));
            _face.SetBlendShapeValue(11, Mathf.Max(0, -vertical));
            if (_eyes != _face)
                for (int i = 0; i < 12; i++) _eyes.SetBlendShapeValue(i, _face.GetBlendShapeValue(i));
            return;
        }
        _face.SetBlendShapeValue(0, closure);
        _face.SetBlendShapeValue(1, voice);
        _face.SetBlendShapeValue(2, warmth);
        _face.SetBlendShapeValue(3, _worry);
        _face.SetBlendShapeValue(4, voice * Mathf.Max(0, Mathf.Sin(8.7f*_time)));
        _face.SetBlendShapeValue(5, (_talk-voice) * Mathf.Max(0, Mathf.Sin(16*_time)) * .53f);
        _face.SetBlendShapeValue(6, voice * Mathf.Max(0, -Mathf.Sin(8.7f*_time)));
        _face.SetBlendShapeValue(7, (.12f*warmth + .24f*_worry) * (1-blink));

        _eyes.SetBlendShapeValue(0, closure);
        _eyes.SetBlendShapeValue(1, Mathf.Max(0, _gaze.X));
        _eyes.SetBlendShapeValue(2, Mathf.Max(0, -_gaze.X));
        _eyes.SetBlendShapeValue(3, Mathf.Max(0, _gaze.Y));
        _eyes.SetBlendShapeValue(4, Mathf.Max(0, -_gaze.Y));
        _eyes.SetBlendShapeValue(5, warmth);
        _eyes.SetBlendShapeValue(6, _worry);
    }
}

// One-shot fallback for subtitled lines without phoneme timestamps.
// Each F07 mouth target includes the jaw, so blend complete poses.
internal sealed class AlsuSpeech
{
    private readonly record struct Cue(float At, float Open = 0, float Round = 0,
        float Wide = 0, float Closed = 0, float Accent = 0, bool Link = false);

    private Cue[] _keys = new Cue[96];
    private int _count, _index;
    private float _time, _rate, _cursor, _beat;
    private bool _phrase;
    private readonly List<float> _questions = new(2);

    internal float Question
    {
        get
        {
            if (!Active) return 0;
            foreach (float at in _questions)
            {
                var t = _time-at;
                if (t is > -.285f and < .245f)
                    return Mathf.SmoothStep(-.285f,-.044f,t) * (1-Mathf.SmoothStep(.085f,.245f,t));
            }
            return 0;
        }
    }
    private Cue _last;
    private float _release;

    // A skipped vowel must not teleport the lower jaw back to neutral.
    internal void Release()
    {
        _count = _index = 0;
        _release = .10f;
    }

    internal bool Active => _index + 1 < _count;

    internal void Stop()
    {
        _count = _index = 0;
        _time = _cursor = _release = 0;
        _last = default;
        _questions.Clear();
        _beat = -1;
        _phrase = true;
    }

    internal void Start(string text, double voicedSeconds = 0)
    {
        var initial = _last;
        Stop();
        if (string.IsNullOrWhiteSpace(text)) return;
        Add(initial);
        _cursor = .035f;
        var line = text.AsSpan().Trim();
        int open = line.IndexOf('«');
        if (open < 0) Say(line);
        // Greetings append a translation. Longer passages can have two
        // spoken turns separated by narration or quote a note mid-sentence.
        while (open >= 0)
        {
            var before = line[..open].TrimEnd();
            line = line[(open + 1)..];
            int close = line.IndexOf('»');
            if (close < 0) break;
            if (before.IsEmpty || before[^1] is '.' or '!' or '?' or '…' or ':' or '—')
            {
                if (_count > 1) Pause(.34f);
                Say(line[..close]);
            }
            line = line[(close + 1)..];
            open = line.IndexOf('«');
        }
        if (_count == 1) return;
        float end = _keys[_count - 1].At + .115f;
        Add(new Cue(end));
        CarryVowels();
        _rate = double.IsFinite(voicedSeconds) && voicedSeconds > 0 ? (float)(end / voicedSeconds) : 1;
    }

    // On a short consonant the tongue changes position while the lips
    // retain some of the previous vowel and anticipate the next one.
    // A held bilabial, a pause and the release of a skipped line are
    // explicit boundaries. Do this once, independently of frame rate.
    private void CarryVowels()
    {
        var prev = _keys[0];
        for (int i = 1; i < _count-1; i++)
        {
            var cue = _keys[i];
            var next = _keys[i+1];
            if (cue.Link)
            {
                static bool Vowel(Cue c) => !c.Link && c.Closed == 0 && c.Open+c.Round+c.Wide > 0;
                float a = i > 1 && Vowel(prev) ? .24f : 0;
                float b = Vowel(next) ? .32f : 0;
                float f = 1-a-b;
                _keys[i] = cue with {
                    Open = f*cue.Open + a*prev.Open + b*next.Open,
                    Round = f*cue.Round + a*prev.Round + b*next.Round,
                    Wide = f*cue.Wide + a*prev.Wide + b*next.Wide
                };
            }
            prev = cue;
        }
    }

    private void Add(Cue key)
    {
        if (_count == _keys.Length) Array.Resize(ref _keys, _count * 2);
        _keys[_count++] = key;
    }

    private void Pause(float seconds)
    {
        if (_count < 2) return;
        if (_keys[_count - 1] is not { Open: 0, Round: 0, Wide: 0, Closed: 0 })
            Add(new Cue(_keys[_count - 1].At + .084f));
        _cursor = MathF.Max(_cursor, _keys[_count - 1].At + seconds - .08f);
        if (seconds >= .23f) _phrase = true;
    }

    private void Say(ReadOnlySpan<char> line)
    {
        for (int i = 0; i < line.Length; i++)
        {
            char c = char.ToLowerInvariant(line[i]);
            if (c is 'ь' or 'ъ' or '\u0301') continue;
            if (!char.IsLetterOrDigit(c))
            {
                if (c == '?') _questions.Add(_cursor);
                if (char.IsWhiteSpace(c)) _cursor += .018f;
                else if (c is '.' or '!' or '?') Pause(.26f);
                else if (c == '…') Pause(.41f);
                else if (c is ',' or ':' or ';' or '—' or '–') Pause(.14f);
                continue;
            }
            bool vowel = "аәеёиоөуүыэюя".Contains(c);
            bool stress = c == 'ё' || (i + 1 < line.Length && line[i + 1] == '\u0301');
            bool seal = c is 'м' or 'б' or 'п';
            float length = vowel ? (stress ? .145f : .103f) : seal ? .09f : .059f;
            float at = _cursor + length * .5f;
            if (at - _keys[_count - 1].At > .175f) Add(new Cue(at - .098f));
            if ((_phrase || stress) && vowel)
            {
                _beat = at;
                _phrase = false;
            }
            float accent = Math.Clamp(1 - (at - _beat) / .32f, 0, 1);
            float strength = stress ? 1f : .84f + .12f * accent;
            Cue pose = c switch
            {
                'а' or 'я' => new(at, .45f * strength),
                'ә' or 'э' or 'е' => new(at, .22f * strength, Wide: .28f * strength),
                'о' or 'ё' or 'ө' => new(at, .13f * strength, .48f * strength),
                'у' or 'ю' or 'ү' => new(at, Round: .57f * strength),
                'и' or 'ы' or 'й' => new(at, .04f, Wide: .48f * strength),
                'м' or 'б' or 'п' => new(at, Closed: .24f),
                'в' or 'ф' => new(at, Wide: .16f, Closed: .06f),
                'ж' or 'ш' or 'щ' or 'ч' or 'җ' => new(at, Round: .24f),
                'с' or 'ц' or 'з' => new(at, Wide: .25f),
                _ => new(at, .105f, Wide: .06f)
            };
            // Hold the lip seal long enough to read at 30 Hz.
            if (seal) Add(pose with { At = at - .024f, Accent = accent });
            Add(pose with { At = seal ? at + .018f : at, Accent = accent,
                Link = !vowel && !seal && pose.Closed == 0 });
            _cursor += length;
        }
    }

    internal (float Open, float Round, float Wide, float Closed, float Accent) Sample(float delta)
    {
        if (!Active)
        {
            if (_release <= 0) return default;
            float t0 = _release;
            _release = MathF.Max(0, _release - delta);
            float f = _release / t0;
            _last = new Cue(0, _last.Open*f, _last.Round*f, _last.Wide*f, _last.Closed*f, _last.Accent*f);
            return (_last.Open, _last.Round, _last.Wide, _last.Closed, _last.Accent);
        }
        _time += MathF.Max(0, delta) * _rate;
        while (Active && _time >= _keys[_index + 1].At) _index++;
        if (!Active)
        {
            _last = default;
            return default;
        }
        var mid = Pose(_time);
        // A small symmetric window removes abrupt jaw reversals without
        // lagging behind the line. Preserve the centre of each lip seal.
        float width = MathF.Min(.031f, .031f*_rate);
        var before = Pose(_time-width);
        var after = Pose(_time+width);
        float edge = .25f*(1-Mathf.SmoothStep(.13f,.23f,mid.Closed));
        float center = 1-2*edge;
        _last = new Cue(0, center*mid.Open + edge*(before.Open+after.Open),
            center*mid.Round + edge*(before.Round+after.Round),
            center*mid.Wide + edge*(before.Wide+after.Wide),
            center*mid.Closed + edge*(before.Closed+after.Closed), mid.Accent);
        return (_last.Open, _last.Round, _last.Wide, _last.Closed, _last.Accent);
    }

    private Cue Pose(float at)
    {
        if (at <= 0) return _keys[0];
        if (at >= _keys[_count-1].At) return default;
        int i = _index;
        while (i > 0 && at < _keys[i].At) i--;
        while (i+1 < _count-1 && at >= _keys[i+1].At) i++;
        var a = _keys[i];
        var b = _keys[i+1];
        float t = (at - a.At) / (b.At - a.At);
        t *= t * (3 - 2 * t);
        return new Cue(0, a.Open + (b.Open - a.Open) * t, a.Round + (b.Round - a.Round) * t,
            a.Wide + (b.Wide - a.Wide) * t, a.Closed + (b.Closed - a.Closed) * t,
            a.Accent + (b.Accent - a.Accent) * t);
    }
}
