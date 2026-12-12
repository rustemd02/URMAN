using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

/// <summary>
/// A short directed replay of the accident: the guy with the phone turns the
/// player's crash into a village video while Tamara Gennadievna treats it as a
/// household problem. Presentation only — the crash, the quest gate and the
/// broken fence were already committed before this scene starts, and a skip,
/// load or error restores the controls and leaves people at their rest spots.
/// </summary>
public partial class TamaraFenceCutscene : Node, IAccessibilitySettingsTarget
{
    private readonly TamaraFenceQuest _quest;
    private readonly RuntimeBridge _bridge;
    private readonly object _session;
    private readonly FirstPersonController _player;
    private readonly VehicleController? _car;
    private readonly Vector3 _impact;

    private Camera3D _camera = null!;
    private Camera3D? _returnCamera;
    private CaptionStrip _captions = null!;
    private PanelContainer _skipPanel = null!;
    private Label _skipHint = null!;
    private bool _skipRequested;
    private bool _running;
    private bool _controlsReleased;
    private bool _playerWasInCar;
    private bool _reducedMotion;
    private Input.MouseModeEnum _previousMouse;
    internal bool InterruptedByLoad { get; private set; }
    private double _speed = 1.0;
    private Vector3 _camFrom;
    private Vector3 _camTo;
    private Vector3 _lookTo, _authoredLook;
    private float _fovFrom;
    private float _fovTo;
    private double _shotElapsed;
    private double _shotLength;
    private bool _handheld;
    private string _shotTag = "";
    private Node3D? _subject;
    private Node3D? _phone;
    private Aabb? _vehicleBounds;
    private float _fenceX;
    private float _guyEyeHeight, _tamaraEyeHeight;
    private LookAtModifier3D? _tamaraLook;
    private Node3D? _tamaraLookTarget;
    private Vector3 _tamaraLookGoal;
    private TaskCompletionSource<bool>? _beat;
    private Action<float>? _advance;
    private double _beatTime, _beatDuration;
    private AudioStreamPlayer3D? _footfall;
    private readonly AudioStream?[] _steps = new AudioStream?[6];
    private readonly Func<bool> _captionCancelled;
    private string? _previousSpeaker;

    public bool SkipRequested => _skipRequested;

    /// <summary>Test/capture hook: fires when a subtitle line goes up.</summary>
    internal event Action<string>? LineShown;

    /// <summary>Test/capture hook: fires at every cut, with the shot's tag.</summary>
    internal event Action<string>? ShotShown;

    internal void SetLineListenerForTest(Action<string> listener) => LineShown += listener;

    internal void SetShotListenerForTest(Action<string> listener) => ShotShown += listener;

    public TamaraFenceCutscene(TamaraFenceQuest quest, RuntimeBridge bridge, object session,
        FirstPersonController player, VehicleController? car, Vector3 impact)
    {
        _quest = quest;
        _bridge = bridge;
        _session = session;
        _player = player;
        _car = car;
        _impact = impact;
        _captionCancelled = () => _skipRequested || !StillCurrent();
    }

    public override void _Ready()
    {
        _camera = new Camera3D { Name = "TamaraFenceCutsceneCamera", Fov = 55f, Near = .05f, Current = false };
        AddChild(_camera);
        _captions = CaptionStrip.Ensure(GetTree());
        var canvas = new CanvasLayer { Name = "SkipHintLayer", Layer = 16 };
        AddChild(canvas);
        _skipPanel = new PanelContainer
        {
            Name = "SkipPlate", Visible = false, ThemeTypeVariation = UrmanUiTheme.SubtitlePanel,
            MouseFilter = Control.MouseFilterEnum.Ignore, GrowHorizontal = Control.GrowDirection.Begin
        };
        canvas.AddChild(_skipPanel);
        _skipPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        _skipPanel.OffsetLeft = _skipPanel.OffsetRight = -UrmanUiTheme.Space.L;
        _skipPanel.OffsetTop = _skipPanel.OffsetBottom = UrmanUiTheme.Space.L;
        _skipHint = new Label
        {
            Name = "SkipHint", ThemeTypeVariation = UrmanUiTheme.Subtitle,
            Text = _bridge.ResolveText("urman.chapter1:text/tamara-cutscene-skip-hint"),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _skipPanel.AddChild(_skipHint);
        AddToGroup(AccessibilityPresentation.TargetGroup);
        ApplyAccessibilitySettings(_player.Accessibility);
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        if (!_reducedMotion && settings.ReducedMotion && _shotLength > 0)
        {
            // Switching this on mid-shot holds the current frame instead of
            // snapping back to the original focal length or starting position.
            _camFrom = _camTo = _camera.GlobalPosition;
            _fovFrom = _fovTo = _camera.Fov;
        }
        _reducedMotion = settings.ReducedMotion;
        if (!GodotObject.IsInstanceValid(_skipHint)) return;
        _skipPanel.Theme = UrmanUiTheme.For(settings);
        var scale = Mathf.Clamp((float)settings.TextScale, .8f, 1.6f);
        _skipHint.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(UrmanUiTheme.Size.Body * scale));
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (!_running || _controlsReleased) return;
        if (inputEvent.IsActionPressed("ui_cancel") || inputEvent is InputEventKey
            {
                Pressed: true, Echo: false, PhysicalKeycode: Key.Space
            })
        {
            GetViewport().SetInputAsHandled();
            RequestSkip();
        }
    }

    /// <summary>Test hook: the same scene at an accelerated clock.</summary>
    internal void AccelerateForTest(double speed) => _speed = speed;

    internal void RequestSkip()
    {
        _skipRequested = true;
        if (_running) StopPresentation();
    }

    public async Task<bool> RunAsync()
    {
        // The crash checkpoint may have yielded through load-start, before
        // this scene could subscribe. Never take input back from that loader.
        if (_player.SessionTransitionActive || !StillCurrent())
        {
            InterruptedByLoad = true;
            return false;
        }
        if (_player.UiModalOpen) return false;
        _skipPanel.Visible = true;
        _playerWasInCar = _player.VehicleControlled;
        _previousMouse = Input.MouseMode;
        _returnCamera = GetViewport().GetCamera3D();
        _running = true;
        _bridge.PlayTimeBoundary += OnSessionBoundary;
        try
        {
            CheckContinuation();
            _player.SetModalOpen(true);
            Input.MouseMode = Input.MouseModeEnum.Hidden;
            await Script();
            return !_skipRequested && StillCurrent();
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            StopPresentation();
        }
    }

    public override void _ExitTree()
    {
        if (!_running) return;
        // A world teardown is not a player's skip. Suppress the quest's
        // banner and checkpoint before resuming the interrupted script.
        InterruptedByLoad = true;
        RequestSkip();
    }

    private void OnSessionBoundary(string boundary)
    {
        if (boundary != "load-start") return;
        // Release this scene's gate before the loader owns the next session.
        InterruptedByLoad = true;
        RequestSkip();
    }

    private void StopPresentation()
    {
        if (!_running) return;
        _running = false;
        if (GodotObject.IsInstanceValid(_bridge)) _bridge.PlayTimeBoundary -= OnSessionBoundary;
        ClearTamaraLook();
        if (GodotObject.IsInstanceValid(_footfall)) _footfall!.Stop();
        if (GodotObject.IsInstanceValid(_skipPanel)) _skipPanel.Visible = false;
        ReleaseControls();
        // Clear ownership before resuming the script: a completed waiter may
        // synchronously run its finally block and hand control back to the quest.
        var beat = _beat;
        _beat = null;
        _advance = null;
        if (GodotObject.IsInstanceValid(_captions)) _captions.Dismiss(_captionCancelled);
        beat?.TrySetCanceled();
    }

    private void ReleaseControls()
    {
        if (_controlsReleased || !GodotObject.IsInstanceValid(_player) || !_player.IsInsideTree()
            || !GodotObject.IsInstanceValid(_bridge) || !ReferenceEquals(_session, _bridge.ProjectionSessionIdentity)) return;
        _controlsReleased = true;
        _player.SetModalOpen(false);
        Input.MouseMode = _previousMouse;
        var camera = _returnCamera;
        if (_playerWasInCar && _player.VehicleControlled && _car is { } car && GodotObject.IsInstanceValid(car))
            camera = car.VehicleCamera;
        if (camera is null || ReferenceEquals(camera, _camera) || !GodotObject.IsInstanceValid(camera)
            || !camera.IsInsideTree() || camera.IsQueuedForDeletion())
            camera = _player.GetNodeOrNull<Camera3D>("Head/Camera3D");
        camera?.MakeCurrent();
    }

    private bool StillCurrent() => IsInsideTree() && !IsQueuedForDeletion()
        && GodotObject.IsInstanceValid(_bridge) && ReferenceEquals(_session, _bridge.SessionIdentity)
        && GodotObject.IsInstanceValid(_player) && _player.IsInsideTree();

    // ---- script ---------------------------------------------------------------

    /// <summary>The scene's direction is authored data (URMAN Studio, spec CINE01), played action by action.</summary>
    public const string ScriptPath = "res://content/cutscenes/tamara_fence.cutscene.v1.json";

    /// <summary>Studio preview / tests: play edited direction instead of the saved file.</summary>
    internal static string? ScriptJsonOverride { get; set; }

    private async Task Script()
    {
        using var document = System.Text.Json.JsonDocument.Parse(ScriptJsonOverride ?? global::Godot.FileAccess.GetFileAsString(ScriptPath));
        var actors = new Dictionary<string, Node3D>(StringComparer.Ordinal) { ["guy"] = _quest.GuyActor, ["tamara"] = _quest.TamaraActor };
        // Use the intact fence plane even after the boards have begun to fall.
        var panel = _quest.Panels[0];
        _fenceX = panel.Root.GetParent<Node3D>().ToGlobal(panel.IntactTransform.Origin).X;
        _guyEyeHeight = EyeHeight(_quest.GuyActor);
        _tamaraEyeHeight = EyeHeight(_quest.TamaraActor);
        _phone = _quest.GuyActor.FindChild("Phone", true, false) as Node3D;
        var car = _impact + new Vector3(-1.6f, 0f, .9f);
        var guyOffsetZ = 0f;
        if (_car is { } wreck && GodotObject.IsInstanceValid(wreck) && wreck.IsInsideTree())
        {
            var hull = wreck.GlobalTransform * new Aabb(
                wreck.Definition.HullCenter - wreck.Definition.HullSize * .5f, wreck.Definition.HullSize);
            // A stale or remote vehicle cannot be the foreground of this breach.
            if (hull.Grow(2f).HasPoint(_impact))
            {
                car = wreck.GlobalPosition;
                _vehicleBounds = hull.Grow(.18f);
                // Keep the entire sequence of authored sidesteps clear of the
                // tail, including the last step after the cut back to the yard.
                var closestZ = TamaraFenceQuest.GuyFilmingSpot.Z;
                foreach (var cue in document.RootElement.GetProperty("entities").EnumerateArray())
                {
                    var move = cue.GetProperty("params");
                    if (!move.GetProperty("action").ValueEquals("move") || !move.GetProperty("actor").ValueEquals("guy")) continue;
                    foreach (var stop in move.GetProperty("stops").EnumerateArray())
                        closestZ = Mathf.Min(closestZ, stop[1].GetSingle());
                }
                guyOffsetZ = Mathf.Max(0f, hull.End.Z + .7f - closestZ);
            }
        }
        var towardFence = (_impact - car) with { Y = 0 };
        if (towardFence.LengthSquared() < .01f) towardFence = Vector3.Right;
        var streetSide = -towardFence.Normalized();
        var quarter = new Vector3(-streetSide.Z, 0, streetSide.X);

        Vector3 Point(System.Text.Json.JsonElement spec, Vector3? camera = null)
        {
            if (spec.TryGetProperty("point", out var point))
            {
                var value = new Vector3(point[0].GetSingle(), point[1].GetSingle(), point[2].GetSingle());
                if (spec.TryGetProperty("guyOffset", out var offset) && offset.GetBoolean()
                    || spec.TryGetProperty("guyArrival", out var arrival) && arrival.GetBoolean())
                    value.Z += guyOffsetZ;
                value.Y += GroundAt(value.X, value.Z);
                return value;
            }

            if (spec.TryGetProperty("betweenActors", out _) && camera is { } position)
            {
                // Bisect the two actual viewing angles, not the distance on the
                // ground. The filming spot moves when the car stops at an angle.
                var guy = _quest.GuyActor.GlobalPosition + Vector3.Up * (_guyEyeHeight - .45f);
                var tamara = _quest.TamaraActor.GlobalPosition + Vector3.Up * (_tamaraEyeHeight - .45f);
                var direction = (guy - position).Normalized() + (tamara - position).Normalized();
                return position + direction.Normalized() * 5f;
            }

            var anchor = spec.GetProperty("car");
            var away = anchor.TryGetProperty("awayFromImpact", out var distance) ? distance.GetSingle() : 0f;
            var quarterDistance = anchor.TryGetProperty("quarter", out var q) ? q.GetSingle() : 0f;
            var at = anchor.TryGetProperty("towardImpact", out var fraction)
                ? car.Lerp(_impact, fraction.GetSingle()) : car + streetSide * away + quarter * quarterDistance;
            at.Y = GroundAt(at.X, at.Z) + anchor.GetProperty("height").GetSingle();
            return at;
        }

        Vector3 Target(System.Text.Json.JsonElement spec)
        {
            if (spec.TryGetProperty("impact", out _)) return _impact + Vector3.Up * .15f;
            if (spec.TryGetProperty("actor", out var other)) return Eyes(actors[other.GetString()!]);
            var point = spec.GetProperty("point");
            var x = point[0].GetSingle();
            var z = point[1].GetSingle();
            var height = _shotTag == "boards-talk" ? .16f : _shotTag == "tamara-reaction" ? .62f : 1.28f;
            return new Vector3(x, GroundAt(x, z) + height, z);
        }

        foreach (var entity in document.RootElement.GetProperty("entities").EnumerateArray())
        {
            CheckContinuation();
            var p = entity.GetProperty("params");
            Node3D Actor() => actors[p.GetProperty("actor").GetString()!];
            bool Flag(string name) => p.TryGetProperty(name, out var value) && value.GetBoolean();
            switch (p.GetProperty("action").GetString())
            {
                case "show": Show(Actor(), p.GetProperty("visible").GetBoolean()); break;
                case "place":
                {
                    var at = p.GetProperty("at");
                    var x = at[0].GetSingle();
                    var z = at[1].GetSingle();
                    if (Actor() == _quest.GuyActor) z = Mathf.Max(z, TamaraFenceQuest.GuyFilmingSpot.Z + guyOffsetZ + .5f);
                    Place(Actor(), new Vector3(x, GroundAt(x, z), z));
                    break;
                }
                case "clip": Clip(Actor(), p.GetProperty("clip").GetString()!); break;
                case "cut":
                {
                    var tag = p.GetProperty("tag").GetString()!;
                    var position = Point(p.GetProperty("position"));
                    var look = p.GetProperty("look");
                    if (look.TryGetProperty("betweenActors", out _))
                        position.Y = Mathf.Max(position.Y, GroundAt(position.X, position.Z) + 2.95f);
                    Cut(tag, position, Point(look, position), p.GetProperty("fov").GetSingle(),
                        p.GetProperty("seconds").GetSingle(), Flag("handheld"), Flag("pushIn"));
                    break;
                }
                case "wait": await Pause(p.GetProperty("seconds").GetDouble()); break;
                case "say":
                {
                    var actor = p.TryGetProperty("talk", out var talker) ? actors[talker.GetString()!] : null;
                    await Say(p.GetProperty("speaker").GetString()!, p.GetProperty("text").GetString()!,
                        p.GetProperty("seconds").GetSingle(), Flag("deadpan"), actor);
                    break;
                }
                case "move":
                {
                    var actor = Actor();
                    var offset = actor == _quest.GuyActor ? guyOffsetZ : 0f;
                    var stops = p.GetProperty("stops").EnumerateArray()
                        .Select(stop => new Vector2(stop[0].GetSingle(), stop[1].GetSingle() + offset)).ToArray();
                    Vector2? finalFacing = p.TryGetProperty("finalFacing", out var face)
                        ? new Vector2(face[0].GetSingle(), face[1].GetSingle()) : null;
                    await MoveAlong(actor, stops, p.GetProperty("speed").GetSingle(), finalFacing);
                    CheckContinuation();
                    if (actor == _quest.TamaraActor && finalFacing.HasValue) BeginTamaraLook(actor);
                    break;
                }
                case "face":
                    if (Actor() == _quest.GuyActor) await TurnGuyTowards(Target(p.GetProperty("target")));
                    else FaceTowards(Actor(), Target(p.GetProperty("target")));
                    break;
                case "filming": Filming(p.GetProperty("on").GetBoolean()); break;
                case "laugh": SetGuyLaugh(p.GetProperty("level").GetSingle()); break;
                default:
                    GD.PushError($"Cutscene action {p.GetProperty("action").GetString()} ({entity.GetProperty("id").GetString()}) has no executor; it needs a new mechanic.");
                    break;
            }
        }
    }

    // ---- direction helpers ----------------------------------------------------

    /// <summary>Diagnostic: with URMAN_CUTSCENE_TRACE=&lt;file&gt; every direction call is recorded, so the scene played from data can be compared with the scripted original.</summary>
    private static ulong? _traceStart;

    private static void Trace(string line)
    {
        if (System.Environment.GetEnvironmentVariable("URMAN_CUTSCENE_TRACE") is { Length: > 0 } path)
        {
            _traceStart ??= Time.GetTicksMsec();
            System.IO.File.AppendAllText(path, FormattableString.Invariant($"{(Time.GetTicksMsec() - _traceStart.Value) / 1000.0:0.00} ") + line + "\n");
        }
    }

    private static string V(Vector3 v) => FormattableString.Invariant($"{v.X:0.###},{v.Y:0.###},{v.Z:0.###}");

    private string ActorName(Node3D actor) => actor == _quest.GuyActor ? "guy" : actor == _quest.TamaraActor ? "tamara" : actor.Name.ToString();

    private static float GroundAt(float x, float z) =>
        Urman.Experiments.AgentBAct1.AgentBAct1HeightField.CollisionGround(x, z);

    private static float EyeHeight(Node3D actor)
    {
        foreach (var rig in actor.FindChildren("*", nameof(Skeleton3D), true, false).OfType<Skeleton3D>())
        {
            var head = rig.FindBone("Head");
            if (head < 0) head = rig.FindBone("head");
            if (head < 0) continue;
            var height = rig.ToGlobal(rig.GetBoneGlobalRest(head).Origin).Y - actor.GlobalPosition.Y + .075f;
            if (height is > 1.25f and < 1.95f) return height;
        }
        return 1.56f;
    }

    private Vector3 Eyes(Node3D actor) => actor.GlobalPosition + Vector3.Up *
        (actor == _quest.TamaraActor ? _tamaraEyeHeight : _guyEyeHeight);

    private void FaceTowards(Node3D actor, Vector3 worldPoint)
    {
        Trace($"face {ActorName(actor)} {V(worldPoint)}");
        if (actor == _quest.TamaraActor && _tamaraLookTarget is not null)
        {
            var eye = Eyes(actor);
            _tamaraLookGoal = eye + (worldPoint - eye).Normalized() * 3f;
            return;
        }
        FaceAlong(actor, worldPoint - actor.GlobalPosition);
    }

    private static void FaceAlong(Node3D actor, Vector3 direction)
    {
        if (direction.X * direction.X + direction.Z * direction.Z > .0001f)
            actor.Rotation = new(0, Mathf.Atan2(direction.X, direction.Z), 0);
    }

    private async Task TurnGuyTowards(Vector3 worldPoint)
    {
        CheckContinuation();
        var guy = _quest.GuyActor;
        var direction = worldPoint - guy.GlobalPosition;
        direction.Y = 0;
        if (direction.LengthSquared() < .0001f) return;
        var from = guy.Rotation.Y;
        var to = Mathf.Atan2(direction.X, direction.Z);
        var angle = Mathf.Abs(Mathf.AngleDifference(from, to));
        if (angle < Mathf.DegToRad(3)) return;
        var duration = Mathf.Clamp(angle / Mathf.DegToRad(150), .15f, .8f);
        await Beat(duration, t => guy.Rotation = new(0, Mathf.LerpAngle(from, to, Ease(t)), 0));
        CheckContinuation();
    }

    private void BeginTamaraLook(Node3D tamara)
    {
        var body = tamara.FindChildren("*", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().First(mesh => mesh.Name == "Tamara_Body_LOD0");
        var rig = body.GetNode<Skeleton3D>(body.Skeleton);
        _tamaraLookTarget = new Node3D { Name = "TamaraLookTarget" };
        AddChild(_tamaraLookTarget);
        _tamaraLookGoal = Eyes(tamara) + tamara.GlobalBasis.Z.Normalized() * 3f;
        _tamaraLookTarget.GlobalPosition = _tamaraLookGoal;
        _tamaraLook = new LookAtModifier3D
        {
            Name = "TamaraConversationLook", BoneName = "Head", Influence = 0,
            ForwardAxis = SkeletonModifier3D.BoneAxis.PlusZ,
            PrimaryRotationAxis = Vector3.Axis.Y, UseSecondaryRotation = true,
            SecondaryLimitAngle = Mathf.DegToRad(17),
            UseAngleLimitation = true, SymmetryLimitation = true,
            PrimaryLimitAngle = Mathf.DegToRad(35), Duration = (float)(.25 / _speed)
        };
        rig.AddChild(_tamaraLook);
        _tamaraLook.TargetNode = _tamaraLook.GetPathTo(_tamaraLookTarget);
    }

    private void ClearTamaraLook()
    {
        if (_tamaraLook is not null && GodotObject.IsInstanceValid(_tamaraLook))
        {
            _tamaraLook.Active = false;
            _tamaraLook.QueueFree();
        }
        _tamaraLook = null;
        // The target is owned by this cutscene and freed with it.
        _tamaraLookTarget = null;
    }

    private static float Ease(float t) => t * t * (3f - 2f * t);

    private void Cut(string tag, Vector3 position, Vector3 look, float fov, float seconds,
        bool handheld = false, bool pushIn = false)
    {
        CheckContinuation();
        _shotTag = tag;
        _subject = tag switch
        {
            "guy-arrives" or "filming" or "punchline" => _quest.GuyActor,
            "tamara-comes-out" or "explains" or "tamara-reaction" or "boards-talk" => _quest.TamaraActor,
            _ => null
        };
        if (_subject is { } tamara && tamara == _quest.TamaraActor)
        {
            var face = Eyes(tamara);
            // Give the reply a reverse angle on the same side of the line of
            // action. A camera across intact palings would frame the fence.
            if (tag == "explains" && position.X > face.X) position.X = 2 * face.X - position.X;
            if (tag == "tamara-comes-out" || !OpenSightline(position, face))
                position.X = Mathf.Max(position.X, _fenceX + .42f);
        }
        if (_subject is not null)
        {
            if (_vehicleBounds is { } hull && hull.HasPoint(position))
                position.Z = hull.End.Z + .25f;
            position.Y = Mathf.Max(position.Y, GroundAt(position.X, position.Z) + .75f);
            // The authored side of a conversation is consistent even when a
            // diagonal impact moved the phone operator further up the street.
            if (tag is "filming" or "explains" or "punchline" or "tamara-reaction" or "boards-talk")
            {
                var guy = _quest.GuyActor.GlobalPosition;
                var axis = (_quest.TamaraActor.GlobalPosition - guy) with { Y = 0 };
                var normal = new Vector3(-axis.Z, 0, axis.X).Normalized();
                var side = (position - guy).Dot(normal);
                if (side < .52f) position += normal * (.52f - side);
            }
        }

        _camFrom = position;
        _fovFrom = fov;
        _shotElapsed = 0;
        _shotLength = Math.Max(.05, seconds);
        _handheld = handheld;
        _lookTo = _authoredLook = look;
        var arrival = tag is "tamara-comes-out" or "guy-arrives";
        if (_subject is { } lead && !(_reducedMotion && arrival))
            _lookTo = FrameSubject(lead, position);
        var push = pushIn && !_reducedMotion ? Mathf.Min(.24f, position.DistanceTo(_lookTo) * .085f) : 0f;
        _camTo = position.MoveToward(_lookTo, push);
        _fovTo = push > 0 ? fov - 2.5f : fov;
        _camera.GlobalPosition = position;
        _camera.LookAt(_lookTo);
        _camera.Fov = fov;
        _camera.MakeCurrent();
        _camera.ResetPhysicsInterpolation();
        Trace(FormattableString.Invariant($"cut {tag} {V(position)} {V(_lookTo)} {fov:0.##} {seconds:0.##} {handheld} {pushIn}"));
        ShotShown?.Invoke(tag);
    }

    private bool OpenSightline(Vector3 from, Vector3 to)
    {
        if (from.X >= _fenceX + .28f || to.X <= _fenceX) return true;
        if (from.X > _fenceX - .28f) return false;
        var crossing = Mathf.Lerp(from.Z, to.Z, (_fenceX - from.X) / (to.X - from.X));
        foreach (var panel in _quest.Panels)
        {
            if (!panel.Broken || panel.Body.GetChild(0) is not CollisionShape3D { Shape: BoxShape3D shape }) continue;
            var centre = panel.Root.GetParent<Node3D>().ToGlobal(panel.IntactTransform.Origin);
            if (Mathf.Abs(centre.Z - crossing) < shape.Size.Z * .5f - .20f) return true;
        }
        return false;
    }

    private Vector3 FrameSubject(Node3D actor, Vector3 position)
    {
        var eye = Eyes(actor);
        var direction = eye - position;
        var halfHeight = Mathf.Tan(Mathf.DegToRad(_fovFrom * .5f)) * direction.Length();
        var right = direction.Cross(Vector3.Up).Normalized();
        var other = actor == _quest.GuyActor ? _quest.TamaraActor : _quest.GuyActor;
        var lookAt = other.Visible ? Eyes(other) : _impact;
        var lead = right.Dot((lookAt - eye).Normalized());
        // Hold the eyes slightly above centre. Leave space on the side the
        // speaker is addressing and keep the bottom clear for the dialogue.
        var aim = eye - Vector3.Up * Mathf.Min(.56f, halfHeight * .245f)
            + right * (halfHeight * .32f * lead);
        if (actor == _quest.GuyActor && _phone is { Visible: true })
            aim = aim.Lerp(_phone.GlobalPosition, .17f);
        // Studio still controls the static composition. On the two entrances
        // the actor can walk through the entire frame, so follow the live mark.
        return _shotTag is "guy-arrives" or "tamara-comes-out" ? aim : aim.Lerp(_authoredLook, .2f);
    }

    private void HoldArrivalFrame(Node3D actor, Vector3 end)
    {
        // Reduced motion gets one fixed setup spanning the entire walk. The
        // midpoint in metres favours the far end of the walk and clips faces.
        var start = Eyes(actor) - Vector3.Up * .38f;
        end.Y = GroundAt(end.X, end.Z) + start.Y - actor.GlobalPosition.Y;
        var from = (start - _camFrom).Normalized();
        var to = (end - _camFrom).Normalized();
        _lookTo = _camFrom + (from + to).Normalized() * 4f;
        _camera.LookAt(_lookTo);
        _camera.ResetPhysicsInterpolation();
    }

    private float _guyLaughLevel;

    private void Clip(Node3D actor, string clip)
    {
        Trace($"clip {ActorName(actor)} {clip}");
        GeneratedCharacterKitDressing.PlayClip(actor, clip, .18 / _speed);
    }

    private void Show(Node3D actor, bool visible)
    {
        Trace($"show {ActorName(actor)} {visible}");
        actor.Visible = visible;
    }

    private void Filming(bool on)
    {
        Trace($"filming {on}");
        _quest.SetGuyFilming(on);
    }

    private void Place(Node3D actor, Vector3 position)
    {
        Trace($"place {ActorName(actor)} {V(position)}");
        actor.GlobalPosition = position;
    }

    private void SetGuyLaugh(float level)
    {
        Trace(FormattableString.Invariant($"laugh {level:0.##}"));
        _guyLaughLevel = level;
    }

    // Each wait, turn or walk has one completion, not a new signal awaiter and
    // wall-clock sample per frame. Animation and camera advance on the same clock.
    private Task Beat(double seconds, Action<float>? advance = null)
    {
        CheckContinuation();
        if (seconds <= 0)
        {
            advance?.Invoke(1);
            return Task.CompletedTask;
        }
        _advance = advance;
        _beatTime = 0;
        _beatDuration = seconds;
        _beat = new TaskCompletionSource<bool>();
        return _beat.Task;
    }

    private void AdvanceBeat(double delta)
    {
        if (_beat is not { } beat) return;
        _beatTime += delta;
        try
        {
            var progress = (float)Math.Min(1, _beatTime / _beatDuration);
            _advance?.Invoke(progress);
            if (progress < 1) return;
        }
        catch (Exception error)
        {
            _beat = null;
            _advance = null;
            beat.TrySetException(error);
            return;
        }
        _beat = null;
        _advance = null;
        beat.TrySetResult(true);
    }

    public override void _Process(double delta)
    {
        if (!_running) return;
        if (_skipRequested || !StillCurrent()) { RequestSkip(); return; }
        var scaled = delta * _speed;
        AdvanceBeat(scaled);
        if (!_running || _shotLength <= 0) return;
        var dt = (float)scaled;
        if (_tamaraLook is not null && _tamaraLookTarget is not null)
        {
            _tamaraLook.Influence = Mathf.MoveToward(_tamaraLook.Influence, 1f, dt / .25f);
            _tamaraLookTarget.GlobalPosition = _tamaraLookTarget.GlobalPosition.Lerp(
                _tamaraLookGoal, 1f - Mathf.Exp(-10f * dt));
        }
        _shotElapsed += scaled;
        if (!_reducedMotion)
        {
            var t = Ease(Mathf.Clamp((float)(_shotElapsed / _shotLength), 0f, 1f));
            var position = _camFrom.Lerp(_camTo, t);
            if (_subject is { } actor)
            {
                var response = _shotTag is "guy-arrives" or "tamara-comes-out" ? 6.5f : 3.2f;
                _lookTo = _lookTo.Lerp(FrameSubject(actor, position), 1f - Mathf.Exp(-response * dt));
            }
            if (_handheld)
            {
                var time = (float)_shotElapsed;
                // The first jolt dies away with the boards. The phone close-up
                // has only the operator's small breathing movement.
                var recoil = _shotTag == "hit" ? Mathf.Exp(-5f * time) * Mathf.Sin(time * 21f) : 0f;
                var sway = new Vector3(Mathf.Sin(time * 1.7f) * .009f,
                    Mathf.Sin(time * 1.2f) * .006f + .026f * recoil, .015f * recoil);
                position += _camera.GlobalBasis * sway;
            }
            _camera.GlobalPosition = position;
            _camera.Fov = Mathf.Lerp(_fovFrom, _fovTo, t);
            _camera.LookAt(_lookTo);
        }
        _quest.UpdateGuyFilming(scaled, _guyLaughLevel);
    }

    private void CheckContinuation()
    {
        if (_skipRequested || !StillCurrent()) throw new OperationCanceledException();
    }

    private Task Pause(double seconds)
    {
        Trace(FormattableString.Invariant($"wait {seconds:0.###}"));
        return Beat(seconds);
    }

    private async Task Say(string speaker, string textSuffix, float seconds, bool deadpan = false, Node3D? actor = null)
    {
        CheckContinuation();
        var text = _bridge.ResolveText($"urman.chapter1:text/{textSuffix}");
        // Preserve the written silences. A continuation needs only a breath,
        // a change of voice a beat; the final dry observation has no lead-in.
        if (!deadpan) await Beat(_previousSpeaker == speaker ? .105 : .205);
        CheckContinuation();
        _previousSpeaker = speaker;
        var talking = actor is not null && GeneratedCharacterKitDressing.PlayClip(actor, "Talk", .14 / _speed);
        if (actor is not null) Trace($"talk {ActorName(actor)}");
        if (deadpan && _shotTag == "boards-talk") FrameBrokenBoards();
        Trace(FormattableString.Invariant($"say {speaker} {textSuffix} {seconds:0.##} {deadpan}"));
        var readable = Mathf.Max(seconds, text.Length * .055f + .9f);
        var showing = _captions.ShowAsync(speaker, text, (float)(readable / _speed), _captionCancelled);
        LineShown?.Invoke(textSuffix);
        await showing;
        CheckContinuation();
        if (talking) GeneratedCharacterKitDressing.PlayClip(actor!, "Idle", .16 / _speed);
    }

    private void FrameBrokenBoards()
    {
        // Match Tamara's downward glance on the last line to the actual toppled
        // section. Never use an intact neighbour in an off-centre accident.
        TamaraFenceQuest.FencePanel? nearest = null;
        var best = float.PositiveInfinity;
        foreach (var panel in _quest.Panels)
        {
            if (!panel.Broken) continue;
            var distance = Mathf.Abs(panel.Root.GlobalPosition.Z - _impact.Z);
            if (distance >= best) continue;
            nearest = panel;
            best = distance;
        }
        if (nearest is null) return;
        var boards = nearest.Mesh.ToGlobal(nearest.Mesh.GetAabb().GetCenter());
        var position = boards + new Vector3(1.46f, 1.63f, 1.36f);
        // Keep the lens over the fallen section on the courtyard side.
        position.X = Mathf.Max(position.X, _fenceX + .48f);
        Cut("broken-boards", position, boards, 48f, 2f);
    }

    private async Task MoveAlong(Node3D actor, Vector2[] stops, float metresPerSecond,
        Vector2? finalFacing = null)
    {
        Trace(FormattableString.Invariant($"move {ActorName(actor)} {string.Join(";", stops.Select(stop => FormattableString.Invariant($"{stop.X:0.###},{stop.Y:0.###}")))} {metresPerSecond:0.##}"));
        CheckContinuation();
        using var path = new Curve3D { BakeInterval = .05f };
        var points = new[] { new Vector3(actor.GlobalPosition.X, 0, actor.GlobalPosition.Z) }
            .Concat(stops.Select(stop => new Vector3(stop.X, 0, stop.Y))).ToArray();
        if (_reducedMotion && _subject == actor && (_shotTag is "guy-arrives" or "tamara-comes-out"))
            HoldArrivalFrame(actor, points[^1]);
        for (var index = 0; index < points.Length; index++)
        {
            var handle = Vector3.Zero;
            if (finalFacing is { } facing)
            {
                var direction = index == points.Length - 1
                    ? new Vector3(facing.X, 0, facing.Y) - points[index]
                    : points[index + 1] - points[Math.Max(0, index - 1)];
                handle = direction.Normalized() * .4f;
            }
            path.AddPoint(points[index], -handle, handle);
        }
        var distance = path.GetBakedLength();
        var firstFacing = actor.GlobalPosition + path.SampleBaked(Mathf.Min(.03f, distance), true) - points[0];
        if (actor == _quest.GuyActor)
        {
            await TurnGuyTowards(firstFacing);
            CheckContinuation();
            GeneratedCharacterKitDressing.PlayClip(actor, "Walk", .18 / _speed);
        }
        else FaceTowards(actor, firstFacing);
        // The curved arrival finishes with a step and a stop, not a full-speed
        // pivot. Slow the existing clip with the root; Play(Idle) resets its
        // per-play speed on completion, skip and session projection.
        var brakeDistance = finalFacing.HasValue ? Mathf.Min(.6f, distance) : 0f;
        var cruiseTime = (distance - brakeDistance) / metresPerSecond;
        var brakeTime = 2f * brakeDistance / metresPerSecond;
        // Both in-place clips cover 1.4 metres per second at unit rate.
        // Use the authored path velocity, including the final deceleration.
        var clip = actor == _quest.GuyActor ? "PhoneGuy_Walk" : "Tamara_Walk";
        var walkPlayer = actor.FindChildren("*", nameof(AnimationPlayer), true, false).OfType<AnimationPlayer>()
            .FirstOrDefault(player => player.HasAnimation(clip) && player.CurrentAnimation.ToString() == clip);
        var cadence = metresPerSecond / 1.4f * (float)_speed;
        walkPlayer?.Play(customSpeed: cadence);
        var duration = cruiseTime + brakeTime;
        var stride = walkPlayer is null ? .60f
            : Mathf.Clamp((float)walkPlayer.GetAnimation(clip).Length * .70f, .43f, .78f);
        var nextContact = stride * .44f;
        var step = 0;
        var actorBank = actor == _quest.TamaraActor ? 3 : 0;
        PrepareSteps(actorBank);
        await Beat(duration, progress =>
        {
            var elapsed = progress * duration;
            var brake = brakeTime > 0f ? Mathf.Clamp((elapsed - cruiseTime) / brakeTime, 0f, 1f) : 0f;
            var travelled = progress >= 1 ? distance : elapsed <= cruiseTime ? elapsed * metresPerSecond
                : distance - brakeDistance + brakeDistance * (2f * brake - brake * brake);
            if (brake > 0) walkPlayer?.Play(customSpeed: (1f - brake) * cadence);
            var next = path.SampleBaked(travelled, true);
            next.Y = GroundAt(next.X, next.Z);
            actor.GlobalPosition = next;
            var tangent = path.SampleBaked(Mathf.Min(distance, travelled + .03f), true)
                - path.SampleBaked(Mathf.Max(0, travelled - .03f), true);
            FaceAlong(actor, tangent);
            if (travelled < nextContact) return;
            // Do not play a burst of missed contacts after a long frame.
            nextContact += stride * (1 + Mathf.Floor((travelled - nextContact) / stride));
            if (_footfall is not null && _steps[actorBank + step++ % 3] is { } sound)
            {
                _footfall.GlobalPosition = next + Vector3.Up * .035f;
                _footfall.Stream = sound;
                _footfall.VolumeDb = -15f - 6f * brake;
                _footfall.Play();
            }
        });
        CheckContinuation();
        // His two short moves are followed by pauses without an Idle cue.
        if (actor == _quest.GuyActor && walkPlayer is not null)
            GeneratedCharacterKitDressing.PlayClip(actor, "Idle", .16 / _speed);
    }

    // The quest owns the impact and splinter sounds. Only the approaching
    // footsteps belong to the scene and must stop on skip or a session change.
    private void PrepareSteps(int bank)
    {
        if (_steps[bank] is not null || _speed != 1 || DisplayServer.GetName() == "headless") return;
        if (_footfall is null)
        {
            AudioSettingsService.EnsureBuses();
            _footfall = new AudioStreamPlayer3D
            {
                Name = "ApproachingSteps", Bus = AudioSettingsService.SfxBus, UnitSize = 2.4f, MaxDistance = 11f
            };
            AddChild(_footfall);
        }
        var surface = bank == 0 ? (VillageSeason.Winter ? "snow_packed" : "wet_road")
            : VillageSeason.Winter ? "snow_soft" : VillageSeason.Autumn ? "mud" : "grass";
        for (var i = 0; i < 3; i++)
        {
            var path = $"res://assets/audio/act1/footsteps/step_{surface}_{i:00}.wav";
            if (ResourceLoader.Exists(path)) _steps[bank + i] = ResourceLoader.Load<AudioStream>(path);
        }
    }

}

/// <summary>
/// Bottom-centre caption strip shared by the cutscene and ambient remarks.
/// Presentation only: it never blocks input or owns state.
/// </summary>
public partial class CaptionStrip : CanvasLayer, IAccessibilitySettingsTarget
{
    private Control _screen = null!;
    private Label _speaker = null!;
    private Label _line = null!;
    private VBoxContainer _layout = null!;
    private float _scale = 1;
    private double _remaining;
    private TaskCompletionSource<bool>? _active;
    private Func<bool>? _cancelled;

    public static CaptionStrip Ensure(SceneTree tree)
    {
        if (tree.GetFirstNodeInGroup("caption_strip") is CaptionStrip existing
            && GodotObject.IsInstanceValid(existing) && !existing.IsQueuedForDeletion())
        {
            return existing;
        }

        var strip = new CaptionStrip { Name = "CaptionStrip" };
        tree.Root.CallDeferred(Node.MethodName.AddChild, strip);
        return strip;
    }

    public override void _Ready()
    {
        AddToGroup("caption_strip");
        Layer = 14;
        _screen = new Control { Name = "Screen", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        AddChild(_screen);
        _screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _layout = new VBoxContainer
        {
            Name = "Caption", MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = .5f, AnchorRight = .5f, AnchorTop = 1, AnchorBottom = 1,
            GrowHorizontal = Control.GrowDirection.Both, GrowVertical = Control.GrowDirection.Begin
        };
        _screen.AddChild(_layout);
        _layout.AddThemeConstantOverride("separation", UrmanUiTheme.Space.Xs);
        _speaker = new Label
        {
            Name = "Speaker", ThemeTypeVariation = UrmanUiTheme.Speaker,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _layout.AddChild(_speaker);
        var panel = new PanelContainer
        {
            Name = "Panel", ThemeTypeVariation = UrmanUiTheme.SubtitlePanel, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _layout.AddChild(panel);
        _line = new Label
        {
            Name = "Line", ThemeTypeVariation = UrmanUiTheme.Subtitle, MouseFilter = Control.MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        panel.AddChild(_line);
        AddToGroup(AccessibilityPresentation.TargetGroup);
        _screen.Resized += LayoutCaption;
        ApplyAccessibilitySettings((GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)?.Accessibility
            ?? AccessibilitySettingsSnapshot.Default);
        SetProcess(false);
    }

    // These are the dialogue itself, not a transcription of a voiced track.
    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        _screen.Theme = UrmanUiTheme.For(settings);
        _scale = Mathf.Clamp((float)settings.TextScale, .8f, 1.6f);
        var speaker = UrmanUiTheme.Size.Speaker + (settings.HighContrast ? 0 : 6);
        _speaker.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(speaker * _scale));
        _line.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(UrmanUiTheme.Size.Subtitle * _scale));
        LayoutCaption();
    }

    private void LayoutCaption()
    {
        var size = _screen.Size;
        if (size.X <= 0 || size.Y <= 0) return;
        var half = Mathf.Min(size.X * .45f, 398f * Mathf.Max(1f, _scale));
        _layout.OffsetLeft = -half;
        _layout.OffsetRight = half;
        _layout.OffsetBottom = -Mathf.Clamp(size.Y * .075f, 20f, 72f);
        _layout.OffsetTop = _layout.OffsetBottom;
    }

    public async Task ShowAsync(string speaker, string text, float seconds, Func<bool>? cancelled = null)
    {
        if (!IsNodeReady()) await ToSignal(this, Node.SignalName.Ready);
        if (!IsInsideTree() || cancelled?.Invoke() == true) return;
        var previous = _active;
        var current = new TaskCompletionSource<bool>();
        _active = current;
        _cancelled = cancelled;
        _remaining = seconds;
        _speaker.Text = speaker;
        _line.Text = text;
        LayoutCaption();
        _screen.Visible = true;
        SetProcess(true);
        previous?.TrySetResult(false);
        await current.Task;
    }

    public override void _Process(double delta)
    {
        _remaining -= delta;
        if (_remaining <= 0 || _cancelled?.Invoke() == true) CloseLine();
    }

    internal void Dismiss(Func<bool> owner)
    {
        if (ReferenceEquals(_cancelled, owner)) CloseLine();
    }

    public override void _ExitTree() => CloseLine();

    private void CloseLine()
    {
        var current = _active;
        _active = null;
        _cancelled = null;
        SetProcess(false);
        if (GodotObject.IsInstanceValid(_screen)) _screen.Visible = false;
        current?.TrySetResult(true);
    }
}
