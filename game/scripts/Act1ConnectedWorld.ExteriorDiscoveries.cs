using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private Node3D? _arrivalBenchSnow;
    private Node3D? _arrivalBenchNotches;
    private Node3D? _arrivalWellMitten;
    private Action? _fitArrivalWell;
    private static readonly Vector3 WellDetailSize = new(.46f, .52f, .40f);
    private static readonly Vector3 SignFaceSize = new(1.31f, .48f, .23f);
    private Node3D? _mainStreetSignBoard;
    private Node3D? _mainStreetSignReverseSide;
    private InteractionTarget? _mainStreetSignTarget;
    private bool? _arrivalBenchFound;
    private InteractionTarget? _benchStart;
    private Tween? _benchRun;
    private Label3D? _benchFinish;
    private float _benchBest = float.PositiveInfinity;
    private bool? _arrivalWellFound;
    private bool? _mainStreetSignFound;
    private Tween? _arrivalWellMittenTurn;
    private Tween? _mainStreetSignTurn;
    private StaticBody3D? _arrivalDiscoveryCollision;

    private void BuildAct1ExteriorDiscoveries(Node3D? streetWell = null)
    {
        var village = (StyleBenchmarkZone)_zoneInstances["village_day"];
        var core = GetNode<Node3D>("Act1CoreWorldGreybox");
        var arrival = core.GetNode<Node3D>("Arrival");
        var mainStreet = core.GetNode<Node3D>("MainStreet");
        var handle = streetWell as MeshInstance3D
            ?? core.GetNodeOrNull<MeshInstance3D>("BabaiEbiYard/BabaiYardSweepWell/WellRope");

        var benchGround = (float)AgentBAct1HeightField.CollisionGround(4.9f, 6.1f);
        // West of the 1.36 m footpath, beyond the crossing and clear of the well.
        // Both the arrival cache and the full street use this world-space anchor.
        const float signX = -4.46f, signZ = 6.95f;
        var signFoot = new Vector3(signX, AgentBAct1HeightField.CollisionGround(signX, signZ), signZ);
        BuildArrivalBenchDiscovery(arrival, benchGround);
        if (handle is not null) BuildArrivalWellDiscovery(mainStreet, village, handle);
        BuildMainStreetSignDiscovery(mainStreet, signFoot);
        _arrivalDiscoveryCollision = new StaticBody3D { Name = "ArrivalDiscoveryCollision" };
        // These contacts and their props already use the final street frame.
        _arrivalDiscoveryCollision.SetMeta("babaiRelocated", true);
        village.AddChild(_arrivalDiscoveryCollision);
        foreach (var (name, size, at) in new (string, Vector3, Vector3)[]
        {
            ("BenchSeat", new(1.8f, .53f, .42f), new(4.9f, benchGround + .265f, 6.1f)),
            ("BenchBack", new(1.8f, .50f, .12f), new(4.9f, benchGround + .75f, 6.27f)),
            ("SignPost", new(.11f, 1.80f, .11f), signFoot + Vector3.Up * .90f)
        })
            _arrivalDiscoveryCollision.AddChild(new CollisionShape3D
            {
                Name = name, Position = village.ToLocal(at), Shape = new BoxShape3D { Size = size },
                RotationDegrees = name == "SignPost" ? new Vector3(0, SignVergeYaw, 0) : Vector3.Zero
            });

        // The targets remain owned by the existing logical village zone. The
        // visible counterparts live in Act1CoreWorldGreybox because the legacy
        // StyleBenchmarkZone presentation is intentionally suppressed.
        _benchStart = DiscoveryTarget(village, "arrival-bench-race-notches", new(1.55f, .23f, .20f),
            new(4.9f, benchGround + .78f, 6.285f), true);
        _benchStart.PresentationRepeatAvailable = () => _arrivalBenchFound == true
            && ActiveZoneId == "village_day" && IsInstanceValid(_babaiYardSideGatePivot);
        _benchStart.PresentationRepeat = StartBenchRun;
        var board = _mainStreetSignBoard!;
        var face = board.GetNode<MeshInstance3D>("BoardFace");
        // The authored action still records the word. Leave the turning board in view.
        var sign = DiscoveryTarget(village, "main-street-sign-reverse", SignFaceSize,
            village.ToLocal(board.GlobalPosition), journal: false);
        _mainStreetSignTarget = sign;
        sign.GlobalBasis = board.GlobalBasis;
        // The fixed target's +Z faces the street both before and after the board turns.
        sign.PresentationGate = () => GetViewport().GetCamera3D() is { } camera
            && camera.GlobalPosition.X > BabaiFenceX && ObservationMeshPresent(face, camera)
            && sign.ToLocal(camera.GlobalPosition).Normalized().Z > .25f;
    }

    private void EndBenchRun()
    {
        _benchRun?.Kill();
        _benchRun = null;
        if (IsInstanceValid(_benchFinish)) _benchFinish!.QueueFree();
        _benchFinish = null;
    }

    // The four notches are already a memory of racing Marat to the gate.
    // A repeat is local play, never a second journal dispatch or a quest.
    private void StartBenchRun()
    {
        if (_runtimeBridge?.SessionIdentity is not { } session
            || _babaiYardSideGatePivot is not { } gate
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.VehicleControlled || player.InIntro || player.ModalOpen) return;
        EndBenchRun();
        var start = player.GlobalPosition;
        var finish = gate.GlobalPosition + Vector3.Back * .75f;
        var marker = new Label3D
        {
            Name = "BenchRunFinish", Text = "Калитка бабая", FontSize = 34,
            PixelSize = .005f, OutlineSize = 7, Modulate = new Color("ffe6af"),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Shaded = false
        };
        AddChild(marker);
        marker.GlobalPosition = finish + Vector3.Up * 2.45f;
        _benchFinish = marker;
        player.NotifyTraversal("До калитки бабая! Время пойдёт с первого шага.");
        float began = -1f;
        int lastTenth = -1;
        _benchRun = CreateTween().SetProcessMode(Tween.TweenProcessMode.Physics);
        _benchRun.TweenMethod(Callable.From<float>(elapsed =>
        {
            if (!ReferenceEquals(session, _runtimeBridge?.SessionIdentity) || ActiveZoneId != "village_day"
                || !IsInstanceValid(player) || player.VehicleControlled || player.ModalOpen || player.InIntro)
            { EndBenchRun(); return; }
            var feet = player.GlobalPosition;
            if (began < 0f)
            {
                var step = feet - start;
                if (step.X * step.X + step.Z * step.Z < .04f) return;
                began = elapsed;
            }
            var seconds = elapsed - began;
            var gap = feet - finish;
            if (gap.X * gap.X + gap.Z * gap.Z <= 1.65f * 1.65f && Mathf.Abs(gap.Y) < 2f)
            {
                var first = !float.IsFinite(_benchBest);
                var faster = seconds < _benchBest;
                _benchBest = Mathf.Min(seconds, _benchBest);
                player.NotifyTraversal(first ? $"{seconds:F2} с. Марат бы сказал, что я раньше начал."
                    : faster ? $"Новый рекорд прогулки — {seconds:F2} с!"
                    : $"{seconds:F2} с   ·   Лучшее время за прогулку — {_benchBest:F2} с");
                EndBenchRun();
                return;
            }
            var tenth = (int)(seconds * 10);
            if (tenth == lastTenth) return;
            lastTenth = tenth;
            marker.Text = $"Калитка бабая  ·  {seconds:F1} с";
        }), 0f, 60f, 60d);
        _benchRun.TweenCallback(Callable.From(EndBenchRun));
    }

    private void BuildArrivalBenchDiscovery(Node3D parent, float groundY)
    {
        var bench = new Node3D
        {
            Name = "DiscoveryArrivalBench",
            Position = new(4.9f, groundY, 6.1f)
        };
        bench.SetMeta("visualOnly", true);
        bench.SetMeta("presentationRole", "arrival bench with snow-covered childhood race notches");
        parent.AddChild(bench);

        var seat = RuralPropModels.SlattedBench(bench, "Seat", Vector3.Zero, 180f, 1.8f, .53f, .42f);

        _arrivalBenchSnow = new Node3D { Name = "SnowCap" };
        bench.AddChild(_arrivalBenchSnow);
        if (VillageSeason.Winter)
        {
            AddSettledPowder(_arrivalBenchSnow, "SeatSnow", new(0, .53f, 0), new(1.81f, .081f, .424f), .3f);
            // Top edge of the third back plank after SlattedBench fitting.
            var top = new Vector3(0, .46f, -.224f)
                + new Basis(Vector3.Right, Mathf.DegToRad(-12f)) * new Vector3(0, .438f, .036f);
            AddSettledPowder(_arrivalBenchSnow, "BackSnow", seat.Transform * top, new(1.81f, .059f, .067f), 2.7f);
        }

        // Rear face of the middle slat in build_village_bench.py, before
        // width/depth fitting. Keep the four marks inside the bevels.
        var tilt = Mathf.DegToRad(-12f);
        var rail = new Basis(Vector3.Right, tilt);
        _arrivalBenchNotches = new Node3D
        {
            Name = "RaceNotches", Basis = rail,
            Position = new Vector3(0, .46f, -.224f) + rail * new Vector3(0, .248f, .019f)
        };
        seat.AddChild(_arrivalBenchNotches);
        for (var index = 0; index < 4; index++)
        {
            AddVisualBox(_arrivalBenchNotches, $"RaceNotch{index}", new(.012f, .088f, .003f),
                new(-.56f + index * .37f, 0, 0), "402716", "wood_furniture",
                rollDegrees: index % 2 == 0 ? -4f : 3f);
        }
    }

    private void BuildArrivalWellDiscovery(Node3D parent, StyleBenchmarkZone village, MeshInstance3D handle)
    {
        var detail = new Node3D { Name = "DiscoveryArrivalWellDetail", Position = parent.ToLocal(handle.GlobalPosition) };
        detail.SetMeta("babaiRelocated", true);
        detail.SetMeta("visualOnly", true);
        detail.SetMeta("anchorPresentationProp", handle.GetPath().ToString());
        detail.SetMeta("presentationRole", "old mitten and polished hook on active arrival well");
        parent.AddChild(detail);

        // The zinc bail is a 16.3 cm semicircle. The hook starts on its rear
        // edge and carries the cuff just clear of the pail, fingers down.
        var hook = AddVisualBox(detail, "PolishedHook", new(.17f, .026f, .032f),
            new(-.195f, .10f, -.015f), "3f4441", "metal");
        AddVisualBox(detail, "MittenTie", new(.035f, .09f, .045f),
            new(-.27f, .067f, -.004f), "8a7a5e", "fabric");
        _arrivalWellMitten = new Node3D
        {
            Name = "TiedMitten",
            Position = new(-.28f, .012f, 0)
        };
        detail.AddChild(_arrivalWellMitten);
        AddVisualBox(_arrivalWellMitten, "Cuff", new(.14f, .08f, .11f),
            Vector3.Zero, "725348", "fabric");
        var feltHand = new MeshInstance3D
        {
            Name = "FeltHand",
            Position = new(0f, -.15f, 0f),
            Mesh = new SphereMesh { Radius = .10f, Height = .24f, RadialSegments = 12, Rings = 6 },
            MaterialOverride = PainterlyMaterialLibrary.ForColor("98614f", "fabric")
        };
        feltHand.RotationDegrees = new(0f, 0f, -7f);
        feltHand.SetMeta("visualOnly", true);
        _arrivalWellMitten.AddChild(feltHand);
        var thumb = new MeshInstance3D
        {
            Name = "Thumb",
            Position = new(.075f, -.14f, -.02f),
            Mesh = new SphereMesh { Radius = .045f, Height = .13f, RadialSegments = 10, Rings = 5 },
            MaterialOverride = PainterlyMaterialLibrary.ForColor("98614f", "fabric")
        };
        thumb.RotationDegrees = new(0f, -12f, 12f);
        thumb.SetMeta("visualOnly", true);
        _arrivalWellMitten.AddChild(thumb);
        BindWellObservation(village, handle, detail, hook, feltHand);
    }

    private const float SignVergeYaw = 29f;

    private void BuildMainStreetSignDiscovery(Node3D parent, Vector3 signFoot)
    {
        var sign = new Node3D
        {
            Name = "DiscoveryMainStreetSign",
            Position = parent.ToLocal(signFoot),
            RotationDegrees = new(0, SignVergeYaw, 0)
        };
        sign.SetMeta("visualOnly", true);
        sign.SetMeta("babaiRelocated", true);
        sign.SetMeta("presentationRole", "reused wayfinding board with readable reverse word");
        parent.AddChild(sign);

        AddVisualBox(sign, "Post", new(.11f, 1.80f, .11f), new(0f, .90f, 0f), "594939", "wood");
        _mainStreetSignBoard = new Node3D
        {
            Name = "Board",
            // Move the board face clear of the centered post so both sides
            // remain readable before and after the 180-degree turn.
            Position = new(0f, 1.68f, .16f),
            RotationDegrees = new(0f, -4f, 0f)
        };
        sign.AddChild(_mainStreetSignBoard);
        AddVisualBox(_mainStreetSignBoard, "BoardFace", new(1.15f, .28f, .08f),
            Vector3.Zero, "806b4f", "wood");
        var frontArrow = DiscoveryLabel(_mainStreetSignBoard, "FrontArrow", "→", new(.36f, 0f, .058f), .0015f);
        frontArrow.Modulate = new Color("c8b794");
        var frontText = DiscoveryLabel(_mainStreetSignBoard, "FrontText", "ФАП",
            new(-.23f, 0f, .058f), .0015f);
        frontText.Modulate = new Color("c8b794");

        _mainStreetSignReverseSide = new Node3D { Name = "ReverseSide", Visible = false };
        _mainStreetSignBoard.AddChild(_mainStreetSignReverseSide);
        AddVisualBox(_mainStreetSignReverseSide, "PeelingPaintStrip", new(.74f, .045f, .012f),
            new(0f, .10f, -.047f), "d1c3a0", "wood_furniture");
        var reverseArrow = DiscoveryLabel(_mainStreetSignReverseSide, "ReverseArrow", "←",
            new(-.38f, 0f, -.058f), .0015f);
        reverseArrow.RotationDegrees = new(0f, 180f, 0f);
        reverseArrow.Modulate = new Color("e2d5b8");
        var reverseText = DiscoveryLabel(_mainStreetSignReverseSide, "ReverseText", "юл",
            new(-.08f, 0f, -.058f), .0015f);
        reverseText.RotationDegrees = new(0f, 180f, 0f);
        reverseText.Modulate = new Color("e2d5b8");
    }

    // The arrival sector and full world can project different subsets. Each
    // group resets its own nullable flags before applying a newly loaded slot,
    // even if the new save has the same flag as a still-running animation.
    private bool DiscoverySessionChanged(ref object? previous)
    {
        var current = _runtimeBridge?.ProjectionSessionIdentity;
        if (ReferenceEquals(previous, current)) return false;
        previous = current;
        return true;
    }

    private bool CanAnimateDiscovery() => _runtimeBridge?.SessionIdentity is not null
        && GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController { ReducedMotion: true };

    private object? _exteriorDiscoverySession;

    private void UpdateAct1ExteriorDiscoveries()
    {
        if (_runtimeBridge?.ActiveSceneId is null) return;
        _fitArrivalWell?.Invoke();
        _fitArrivalWell = null;
        if (DiscoverySessionChanged(ref _exteriorDiscoverySession))
        {
            EndBenchRun();
            _benchBest = float.PositiveInfinity;
            _arrivalBenchFound = _arrivalWellFound = _mainStreetSignFound = null;
        }
        if (_arrivalDiscoveryCollision is not null)
            _arrivalDiscoveryCollision.CollisionLayer = ActiveZoneId is "village_day" or "zirat_road" or "kara_urman_night" ? 1u : 0u;
        var state = _runtimeBridge.SelectRuntimeState();
        var knowledge = state.GetProperty("knowledge");
        bool Found(string slug) => knowledge.TryGetProperty(DiscoveryPrefix + slug, out var entry)
            && entry.GetProperty("status").GetString() is "confirmed" or "hypothesis";

        var benchFound = Found("arrival-bench-race-notches");
        if (benchFound && _benchStart is not null && IsInstanceValid(_babaiYardSideGatePivot))
            _benchStart.Prompt = "Пробежать до калитки бабая на время";
        if (_arrivalBenchSnow is not null && _arrivalBenchNotches is not null && _arrivalBenchFound != benchFound)
        {
            _arrivalBenchSnow.Visible = !benchFound;
            _arrivalBenchNotches.Visible = benchFound;
            _arrivalBenchFound = benchFound;
        }

        var wellFound = Found("arrival-insulated-well");
        if (_arrivalWellMitten is not null && _arrivalWellFound != wellFound)
        {
            _arrivalWellMittenTurn?.Kill();
            var targetYaw = wellFound ? Mathf.Pi : 0f;
            if (_arrivalWellFound == false && wellFound && ActiveZoneId == "village_day" && CanAnimateDiscovery())
            {
                _arrivalWellMittenTurn = CreateTween();
                _arrivalWellMittenTurn.TweenProperty(_arrivalWellMitten, "rotation:y", targetYaw, .55f);
            }
            else
            {
                _arrivalWellMitten.Rotation = new(0f, targetYaw, 0f);
            }
            _arrivalWellFound = wellFound;
        }

        if (_mainStreetSignTarget is not null)
            _mainStreetSignTarget.Prompt = "Повернуть указатель";
        if (_mainStreetSignBoard is not null && _mainStreetSignReverseSide is not null
            && _mainStreetSignFound != Found("main-street-sign-reverse"))
        {
            var signFound = Found("main-street-sign-reverse");
            _mainStreetSignTurn?.Kill();
            var targetYaw = Mathf.DegToRad(signFound ? 176f : -4f);
            _mainStreetSignReverseSide.Visible = signFound;
            if (_mainStreetSignFound == false && signFound && ActiveZoneId == "village_day" && CanAnimateDiscovery())
            {
                _mainStreetSignTurn = CreateTween();
                _mainStreetSignTurn.TweenProperty(_mainStreetSignBoard, "rotation:y", targetYaw, .60f);
            }
            else
            {
                _mainStreetSignBoard.Rotation = new(0f, targetYaw, 0f);
            }
            _mainStreetSignFound = signFound;
        }
    }
}
