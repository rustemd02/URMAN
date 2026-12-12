using Godot;
using System.Text.Json.Nodes;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1DemoRoot
{
    // He wakes with the real forest print open on his lap. The default passage
    // gives him time to inspect it, then cuts to the authored parked Niva.
    // Choosing to stay keeps the continuous road, radio and forest encounter.
    // Reading and showing the print are player actions; language selection is
    // a separate voluntary talk. Both routes use the same physical exit.

    // ---- Tuning ---------------------------------------------------------------------------
    private const float PhotoNivaFieldBeforeForest = 190f;                 // metres of open road before the trees
    private const float PhotoNivaApproachStartZ = PrologueApproachRoad.ForestStart + PhotoNivaFieldBeforeForest;
    private const float PhotoNivaApproachEndZ = PrologueApproachRoad.RoadEndZ;
    private const float PhotoNivaApproachLength = PhotoNivaApproachStartZ - PhotoNivaApproachEndZ;
    private const float PhotoNivaFieldCruise = 7.2f;
    private const float PhotoNivaForestCruise = 6.8f;
    private const float PhotoNivaVillageCruise = 4.6f;
    private const double PhotoNivaBlinkAfterVoice = 1.4;
    private const float PhotoNivaGazeDelay = 8.5f;
    private const float PhotoNivaGazeSeconds = 2.6f;                      // then the head comes up to the road
    private static readonly Vector2 PhotoNivaLapGaze = new(0f, -37f);
    private static readonly Vector2 PhotoNivaRoadGaze = new(9f, -4f);
    private const float PhotoNivaBarShare = .095f;                        // film bar height, share of the screen
    private const float PhotoNivaTitleBeforeEnd = 46f;                    // metres before the village street
    private const float PhotoNivaTitleSeconds = 6.5f;

    private double _photoNivaWakeHold = PhotoNivaBlinkAfterVoice;
    private bool _photoNivaVoiceStarted;
    private double _photoNivaWakeVoiceEnds;
    private bool _photoNivaDriving;
    private float _photoNivaDriveElapsed;
    private float _photoNivaApproachDistance;
    private bool _photoNivaVillageStarted;
    private float _photoNivaVillageDistance, _photoNivaVillageLength, _photoNivaDriveSpeed;
    private Vector3[] _photoNivaVillagePath = Array.Empty<Vector3>();
    private bool _photoNivaPlayerWasVisible;
    private Transform3D _photoNivaStopTransform;
    private VehicleVisualFactory.Visual? _photoNivaDriveVisual;
    private VehicleMechanicalAudio? _photoNivaDriveAudio;
    private double _photoNivaNextBarkReady;
    private bool _photoNivaWoke;
    private float _photoNivaWokeAt;
    private readonly bool[] _photoNivaBeat = new bool[12];
    private float _photoNivaGaze;                 // 0 on the lap .. 1 on the road
    private bool _photoNivaGazeTaken;             // the player took the look over
    private float _photoNivaBars;                 // 0 open frame .. 1 film bars in
    private float _photoNivaTitleClock = -1f;
    private ColorRect? _photoNivaBarTop, _photoNivaBarBottom, _photoNivaGrade;
    private Control? _photoNivaTitle;
    private OmniLight3D? _photoNivaCabinLight;
    private float _photoNivaLanguageOpenedAt = -1f;   // the talk about Tatar happens on the road, early
    private float _photoNivaGateClock = -1f;          // the last scene at the gate; -1 until it starts
    private bool _photoNivaGateDone, _photoNivaGateCut;
    private bool _photoNivaMittenTaken, _photoNivaParkedGate, _photoNivaGateWritePending;
    private float _photoNivaGateBlack;
    private Node3D? _photoNivaGateMitten;
    private readonly bool[] _photoNivaGateBeat = new bool[10];
    private const float PhotoNivaTalkCruise = 3.3f;   // babai eases off while they talk
    private const float PhotoNivaGateCutAt = 27.2f;   // seconds into the gate scene: black
    private static readonly bool PhotoNivaGateTest = System.Environment.GetEnvironmentVariable("URMAN_RIDE_GATE_TEST") == "1";

    /// <summary>What he brought out of the "dream" is still in his pocket when the engine stops.</summary>
    private bool PhotoNivaGatePending => (_photoNivaMittenTaken || PhotoNivaGateTest) && !_photoNivaGateDone;

    private bool PhotoNivaDialogueOpen =>
        GetTree().GetFirstNodeInGroup("dialogue_ui") is DialogueUi { IsOpen: true };

    // Development captures run unattended in the background.
    private static readonly bool PhotoNivaUnattended = W01Controller.DevForestCaptureActive
        || !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("URMAN_SHOT_DIR"));

    // A conversation in the car is part of the ride, not a pause of it.
    private bool PhotoNivaDrivePaused => MainMenuVisible || _pauseMenu?.IsOpen == true
        || (_photoNivaPlayer?.UiModalOpen != false && !PhotoNivaDialogueOpen)
        || (!DisplayServer.WindowIsFocused() && !PhotoNivaUnattended)
        || GetTree().GetFirstNodeInGroup("settings_ui") is SettingsUi { IsOpen: true };

    private bool PhotoNivaOnce(int beat, bool condition)
    {
        if (_photoNivaBeat[beat] || !condition) return false;
        _photoNivaBeat[beat] = true;
        return true;
    }

    // ---- Start ----------------------------------------------------------------------------

    private void BeginPhotoNivaDrive(VehicleVisualFactory.Visual visual)
    {
        // The street the car arrives by: the northern road in, the bridge, and the pull-over at the gate.
        var pullOverAt = Array.FindIndex(PrologueRidePath, point => point == new Vector3(1.3f, 0f, 10f));
        if (pullOverAt < 0) throw new InvalidOperationException("The Niva arrival street is missing from the ride route.");
        var northRoad = Act1ConnectedWorld.FarBankPlot().Roads.Single(road => road.Id == "yar-north");
        var northernApproach = northRoad.Points.Skip(3).Reverse()
            .Select(point => new Vector3(point.X, 0f, point.Y));
        _photoNivaVillagePath = northernApproach.Concat(PrologueRidePath.Take(pullOverAt + 1))
            .Concat(new[] { new Vector3(-1.3f, 0f, 13f), new Vector3(-1.3f, 0f, 17f) }).ToArray();
        _photoNivaDriving = true;
        ResetPhotoNivaJourney();
        _photoNivaDriveElapsed = 0f;
        _photoNivaApproachDistance = 0f;
        _photoNivaVillageStarted = false;
        _photoNivaVillageDistance = _photoNivaVillageLength = 0f;
        Array.Clear(_photoNivaBeat);
        _photoNivaWoke = false;
        _photoNivaWokeAt = 0f;
        _photoNivaPhotoInspected = _photoNivaPhotoShown = false;
        _photoNivaBookInspection = _photoNivaBookShowing = 0f;
        _photoNivaEvidenceClock = -1f;
        _photoNivaGaze = 0f;
        _photoNivaGazeTaken = false;
        _photoNivaBars = 1f;
        _photoNivaTitleClock = -1f;
        _photoNivaLanguageOpenedAt = -1f;
        _photoNivaGateClock = -1f;
        _photoNivaGateCut = _photoNivaParkedGate = _photoNivaGateWritePending = false;
        _photoNivaGateBlack = 0f;
        for (var index = 1; index < _photoNivaVillagePath.Length; index++)
            _photoNivaVillageLength += _photoNivaVillagePath[index - 1].DistanceTo(_photoNivaVillagePath[index]);
        _photoNivaDriveSpeed = PhotoNivaFieldCruise;
        _photoNivaDriveVisual = visual;
        _photoNivaStopTransform = visual.Root.GlobalTransform;
        if (_photoNivaPlayer is { } player)
        {
            _photoNivaPlayerWasVisible = player.Visible;
            player.Visible = false;
        }
        _approachRoad = new PrologueApproachRoad { TrimGroundAtRoadEnd = true };
        _main.AddChild(_approachRoad);
        AlignPhotoNivaApproachToVillage(_approachRoad);
        PlacePhotoNivaOnApproach(_approachRoad, PhotoNivaApproachStartZ, snap: true);
        _photoNivaDriveAudio = new VehicleMechanicalAudio { Name = "PhotoNivaDriveAudio" };
        visual.Root.AddChild(_photoNivaDriveAudio);
        SetPassengerNivaDrive(visual, _photoNivaDriveSpeed, audio: _photoNivaDriveAudio);
        // The heater glow of an old cabin; it sinks when the forest takes the daylight.
        _photoNivaCabinLight = new OmniLight3D
        {
            Name = "PhotoNivaCabinLight",
            Position = new(0f, 1.5f, .05f),
            LightColor = new Color(1f, .84f, .62f),
            LightEnergy = .5f,
            LightSpecular = 0f,
            OmniRange = 2.6f,
            ShadowEnabled = false
        };
        visual.Root.AddChild(_photoNivaCabinLight);
        BuildPrologueOverlay("доехать до дома", "skip_prologue");
        if (_prologueBlackout is { } blackout) blackout.Color = Colors.Black;
        BuildPhotoNivaFrame();
        // The ride's own black now covers the frame; the nightmare cut hands over without a flash.
        PrologueDreamCut.Release();
        // The same print is physically open on his lap when his eyes open.
        BuildPhotoNivaLapBook();
        _rideLook = PhotoNivaLapGaze;
        ApplyPrologueRideLook();
        BuildPhotoNivaStagingLight();
        PrologueVoice.SetPaused(false);
        // The dream's voice blend may still be finishing: babai's «уян» follows it,
        // never on top of it, and the eyes open just after he speaks.
        _photoNivaVoiceStarted = false;
        _photoNivaNextBarkReady = double.PositiveInfinity;
        if (!PrologueDreamCut.MorphActive) StartPhotoNivaWakeVoice();
        HideRouteCue();
        GD.Print($"act1-photo-niva-ride: approach={PhotoNivaApproachLength:0}m village={_photoNivaVillageLength:0}m");
    }

    /// <summary>Film bars and the title card, on the ride's own overlay.</summary>
    private void BuildPhotoNivaFrame()
    {
        if (_prologueOverlay is not { } overlay) return;
        ColorRect Bar(string name, bool top) => new()
        {
            Name = name, Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0, AnchorRight = 1, AnchorTop = top ? 0 : 1, AnchorBottom = top ? 0 : 1
        };
        _photoNivaBarTop = Bar("FilmBarTop", true);
        _photoNivaBarBottom = Bar("FilmBarBottom", false);
        // A film grade over the whole view: colour drawn back, shadows cooled, the
        // corners let go. It lifts with the bars at the gate.
        _photoNivaGrade = new ColorRect
        {
            Name = "FilmGrade", MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = new ShaderMaterial { Shader = new Shader { Code = PhotoNivaGradeShader } }
        };
        _photoNivaGrade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        overlay.AddChild(_photoNivaGrade);
        overlay.AddChild(_photoNivaBarTop);
        overlay.AddChild(_photoNivaBarBottom);
        // Behind the waking black and under the subtitles, which sit in the lower bar like a film's.
        overlay.MoveChild(_photoNivaGrade, 0);
        overlay.MoveChild(_photoNivaBarTop, 2);
        overlay.MoveChild(_photoNivaBarBottom, 3);

        var card = new Control { Name = "TitleCard", MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0) };
        card.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var scale = _player?.Accessibility.TextScale ?? 1f;
        var title = new Label
        {
            Name = "Title", Text = "УРМАН", HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0, AnchorRight = 1, AnchorTop = .19f, AnchorBottom = .19f, OffsetBottom = 150
        };
        title.AddThemeFontOverride("font", UrmanUiTheme.TitleFont);
        title.AddThemeFontSizeOverride("font_size", (int)(118 * scale));
        title.AddThemeColorOverride("font_color", new Color(.96f, .93f, .86f));
        title.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, .55f));
        title.AddThemeConstantOverride("shadow_offset_y", 3);
        title.AddThemeConstantOverride("shadow_outline_size", 10);
        // Legible over snow as well as over the dark of the cabin.
        title.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, .42f));
        title.AddThemeConstantOverride("outline_size", 7);
        var rule = new ColorRect
        {
            Name = "Rule", Color = new Color(.96f, .93f, .86f, .7f), MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = .5f, AnchorRight = .5f, AnchorTop = .19f, AnchorBottom = .19f,
            OffsetLeft = -70, OffsetRight = 70, OffsetTop = 158, OffsetBottom = 159.5f
        };
        var place = new Label
        {
            Name = "Place", Text = "Кара-Урман. Зима.", HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0, AnchorRight = 1, AnchorTop = .19f, AnchorBottom = .19f, OffsetTop = 172, OffsetBottom = 212
        };
        place.AddThemeFontOverride("font", UrmanUiTheme.HandFont);
        place.AddThemeFontSizeOverride("font_size", (int)(30 * scale));
        place.AddThemeColorOverride("font_color", new Color(.93f, .89f, .8f));
        place.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, .6f));
        place.AddThemeConstantOverride("shadow_outline_size", 6);
        card.AddChild(title);
        card.AddChild(rule);
        card.AddChild(place);
        overlay.AddChild(card);
        _photoNivaTitle = card;
        LayoutPhotoNivaFrame();
    }

    private const string PhotoNivaGradeShader = """
        shader_type canvas_item;
        uniform sampler2D screen : hint_screen_texture, filter_linear;
        uniform float amount = 1.0;
        void fragment() {
            vec3 c = texture(screen, SCREEN_UV).rgb;
            float luma = dot(c, vec3(0.2126, 0.7152, 0.0722));
            vec3 graded = mix(vec3(luma), c, 0.72);                      // colour drawn back
            graded = mix(graded * vec3(0.9, 0.97, 1.08), graded, luma);  // cool shadows, clean highlights
            graded = pow(graded, vec3(1.07));                            // a little weight
            vec2 p = UV * 2.0 - 1.0;
            float edge = smoothstep(0.45, 1.75, dot(p, p));
            graded *= 1.0 - edge * 0.55;
            COLOR = vec4(mix(c, graded, amount), 1.0);
        }
        """;

    private void LayoutPhotoNivaFrame()
    {
        if (_photoNivaGrade is { Material: ShaderMaterial grade } rect && IsInstanceValid(rect))
            grade.SetShaderParameter("amount", _photoNivaBars);
        var height = GetViewport().GetVisibleRect().Size.Y * PhotoNivaBarShare * _photoNivaBars;
        if (_photoNivaBarTop is { } top && IsInstanceValid(top)) { top.OffsetTop = 0; top.OffsetBottom = height; }
        if (_photoNivaBarBottom is { } bottom && IsInstanceValid(bottom)) { bottom.OffsetTop = -height; bottom.OffsetBottom = 0; }
        if (_photoNivaTitle is { } card && IsInstanceValid(card))
        {
            var t = _photoNivaTitleClock;
            var alpha = t < 0f ? 0f : Mathf.SmoothStep(0f, 1.6f, t) * (1f - Mathf.SmoothStep(PhotoNivaTitleSeconds - 1.8f, PhotoNivaTitleSeconds, t));
            card.Modulate = new Color(1, 1, 1, alpha);
        }
    }

    // ---- Every frame ----------------------------------------------------------------------

    private void UpdatePhotoNivaDrive(float delta)
    {
        TryPreparePhotoNivaArrival();
        var paused = PhotoNivaDrivePaused;
        var talking = PhotoNivaDialogueOpen;
        SetRideRadioPaused(paused);
        PrologueVoice.SetPaused(paused);
        PrologueDreamCut.SetVoicePaused(paused);
        if (!paused && !talking) TickPassengerCaption(Mathf.Clamp(delta, 0f, .1f));
        SetPassengerNivaDrive(_photoNivaDriveVisual, _photoNivaDriveSpeed,
            _photoNivaGateClock < 0f && _photoNivaArrivalFailure is null, _photoNivaDriveAudio, paused);
        var metresToStop = (_photoNivaVillageStarted ? 0f : PhotoNivaApproachLength - _photoNivaApproachDistance)
            + (_photoNivaVillageLength - _photoNivaVillageDistance);
        UpdatePhotoNivaScore(delta, paused, metresToStop);
        RefreshPhotoNivaLapBook(paused ? 0f : Mathf.Clamp(delta, 0f, .1f));
        if (_prologueOverlay is { } overlay)
            overlay.Visible = !MainMenuVisible && !talking && _photoNivaPlayer?.UiModalOpen == false && _pauseMenu?.IsOpen != true;
        if (paused) return;
        if (_photoNivaArrivalFailure is not null)
        {
            HoldPhotoNivaStagedFailure();
            return;
        }

        // A focus change or slow import must not jump the entire presentation.
        delta = Mathf.Clamp(delta, 0f, .1f);
        if (_photoNivaParkedGate)
        {
            UpdatePhotoNivaGate(delta);
            return;
        }
        _photoNivaDriveElapsed += delta;
        var t = _photoNivaDriveElapsed;
        if (_photoNivaJourneyCut < 0f)
        {
            UpdatePhotoNivaWake(t);
            UpdatePhotoNivaEvidence(delta);
        }
        if (_photoNivaTitleClock >= 0f) _photoNivaTitleClock += delta;
        if (UpdatePhotoNivaJourney(delta)) return;
        // The bars open for a conversation and leave for good at the gate — after its last scene, if there is one.
        var openFrame = talking || (metresToStop < 7f && (!PhotoNivaGatePending || _photoNivaGateCut));
        _photoNivaBars = Mathf.MoveToward(_photoNivaBars, openFrame ? 0f : 1f, delta * (talking ? 1.4f : .6f));
        LayoutPhotoNivaFrame();
        // Development: URMAN_RIDE_GATE_TEST=1 plays the scene at the gate half a minute after waking.
        if (PhotoNivaGateTest && _photoNivaWoke && _photoNivaGateClock < 0f && !_photoNivaGateDone
            && t > _photoNivaWokeAt + 34f && TryPreparePhotoNivaArrival())
            BeginPhotoNivaGate();
        if (_photoNivaGateClock >= 0f && UpdatePhotoNivaGate(delta)) return;

        if (!_photoNivaVillageStarted)
        {
            if (_approachRoad is { } road && _photoNivaDriveVisual is { } visual)
            {
                var d = _photoNivaApproachDistance;
                var remaining = PhotoNivaApproachLength - d;
                var inForest = d > PhotoNivaFieldBeforeForest - 12f;
                var cruise = talking || _photoNivaEvidenceClock >= 0f
                    ? PhotoNivaTalkCruise : inForest ? PhotoNivaForestCruise : PhotoNivaFieldCruise;
                // Arrive at the village street at its own speed, never with a lurch.
                var targetSpeed = Mathf.Min(cruise,
                    Mathf.Sqrt(PhotoNivaVillageCruise * PhotoNivaVillageCruise + 2f * 1.2f * Mathf.Max(0f, remaining)));
                var approachEnd = _photoNivaStagedArrival && !_photoNivaStagedPlaced
                    ? PhotoNivaApproachLength - PhotoNivaStagingStopBeforeEnd : PhotoNivaApproachLength;
                if (approachEnd < PhotoNivaApproachLength)
                    targetSpeed = Mathf.Min(targetSpeed, Mathf.Sqrt(2f * Mathf.Max(0f, approachEnd - d)));
                _photoNivaDriveSpeed = Mathf.MoveToward(_photoNivaDriveSpeed, targetSpeed, 1.1f * delta);
                _photoNivaApproachDistance = Mathf.Min(approachEnd, d + _photoNivaDriveSpeed * delta);
                var before = visual.Root.GlobalPosition;
                PlacePhotoNivaOnApproach(road, PhotoNivaApproachStartZ - _photoNivaApproachDistance, snap: false);
                SpinRideWheels(visual, before);
                if (_player?.ReducedMotion != true) TickRideRoad(delta, _photoNivaDriveSpeed);
                // Under the trees the cabin goes dim and warm.
                if (_photoNivaCabinLight is { } lamp && IsInstanceValid(lamp))
                    lamp.LightEnergy = Mathf.MoveToward(lamp.LightEnergy, inForest && remaining > 30f ? .26f : .5f, delta * .12f);
                UpdatePhotoNivaRoadBeats(road, visual, d, remaining, t);
            }
            if (_photoNivaApproachDistance >= PhotoNivaApproachLength)
            {
                _photoNivaVillageStarted = true;
                _photoNivaDriveSpeed = Mathf.Min(_photoNivaDriveSpeed, PhotoNivaVillageCruise);
                // The road endpoint and this point share the same world pose;
                // hand the route owner across without a blackout or relocation.
                PlaceRideAt(0f, eased: false, route: _photoNivaVillagePath);
            }
        }
        else
        {
            var remaining = _photoNivaVillageLength - _photoNivaVillageDistance;
            // Brake along the final straight into the existing parked pose.
            var villageCruise = _photoNivaEvidenceClock >= 0f ? PhotoNivaTalkCruise : PhotoNivaVillageCruise;
            var targetSpeed = Mathf.Min(villageCruise, Mathf.Sqrt(2f * 1.1f * Mathf.Max(0f, remaining)));
            _photoNivaDriveSpeed = Mathf.MoveToward(_photoNivaDriveSpeed, targetSpeed, 1.1f * delta);
            _photoNivaVillageDistance = Mathf.Min(_photoNivaVillageLength,
                _photoNivaVillageDistance + Mathf.Max(.2f, _photoNivaDriveSpeed) * delta);
            if (_photoNivaDriveVisual is { } visual)
            {
                var before = visual.Root.GlobalPosition;
                PlaceRideAt(_photoNivaVillageDistance / _photoNivaVillageLength, eased: false, route: _photoNivaVillagePath);
                // The parked controller grounds its whole hull rather than the
                // road centre. Ease only that height difference into the last 4m.
                var settle = Mathf.Clamp(1f - remaining / 4f, 0f, 1f);
                visual.Root.GlobalPosition = visual.Root.GlobalPosition with
                {
                    Y = Mathf.Lerp(visual.Root.GlobalPosition.Y, _photoNivaStopTransform.Origin.Y, settle)
                };
                SpinRideWheels(visual, before);
                if (_player?.ReducedMotion != true) TickRideRoad(delta, _photoNivaDriveSpeed);
            }
            // Let the last line at the gate finish before the conversation opens.
            if (_photoNivaVillageDistance >= _photoNivaVillageLength && t >= _photoNivaNextBarkReady
                && _photoNivaEvidenceClock < 0f)
            {
                if (!PhotoNivaGatePending) FinishPhotoNivaDrive();
                else if (_photoNivaGateClock < 0f) BeginPhotoNivaGate();
            }
        }
        UpdateRideLook(talking || _photoNivaGateClock >= 0f, delta);
    }

    /// <summary>The road, in the order it happens. Each beat fires once; babai never talks over himself.</summary>
    private void UpdatePhotoNivaRoadBeats(PrologueApproachRoad road, VehicleVisualFactory.Visual visual, float d, float remaining, float t)
    {
        var talking = PhotoNivaDialogueOpen;
        var ready = _photoNivaWoke && !talking && _photoNivaEvidenceClock < 0f && t >= _photoNivaNextBarkReady;
        if (PhotoNivaOnce(0, _photoNivaWoke && t >= _photoNivaWokeAt + 2.2f)) StartRideRadio();
        // This question opens only when the player deliberately addresses babai.
        if (_photoNivaLanguageActive && _photoNivaBeat[0])
        {
            // Development captures have nobody to answer: the question is shown, then let go.
            if (talking && PhotoNivaUnattended && t > _photoNivaLanguageOpenedAt + 7f)
                (GetTree().GetFirstNodeInGroup("dialogue_ui") as DialogueUi)?.CloseIfDialogue(PrologueRideDialogue);
            if (talking || t < _photoNivaLanguageOpenedAt + .6f || !_photoNivaLanguageWrite.IsCompleted) return;
            // Esc only ends the offer; an answer has already been written by its own checkpoint.
            _photoNivaLanguageActive = false;
            if (!_photoNivaLanguageWrite.GetAwaiter().GetResult())
                GD.PushWarning("PhotoWorld Niva: the language answer was not saved; it can be set in the settings.");
            else if (_bridge is { HasNivaLanguageResponse: true })
                ShowPrologueCaption("Мансур бабай: «Хорошо, улым».", 2.2);
            _photoNivaNextBarkReady = t + 2.5;
            return;
        }
        // An interrupted conversation stays quiet; it does not restart the receiver.
        if (!_photoNivaPhotoShown && !talking && PhotoNivaOnce(3, d >= PhotoNivaFieldBeforeForest + 6f))
        {
            StartRideRadio();
            RadioCatchesName();
        }
        var figure = road.EdgeFigure;
        if (figure is { Visible: true })
        {
            var gap = visual.Root.GlobalPosition.DistanceTo(figure.GlobalPosition);
            var watched = _rideCamera is { } camera
                && (-camera.GlobalBasis.Z).Dot((figure.GlobalPosition - camera.GlobalPosition).Normalized()) > .94f;
            if (ready && _photoNivaEvidenceClock < 0f && PhotoNivaOnce(4, watched && gap < 62f))
                _photoNivaNextBarkReady = t + RideBark(_bridge, "prologue-ride-bark-forest") + .7;
            if (gap < 30f) figure.Visible = false;
        }
        // The forest lets go, the village opens, and the film gets its name.
        // (When he carries the mitten, the name waits for the black after the gate.)
        if (!PhotoNivaGatePending && PhotoNivaOnce(7, remaining <= PhotoNivaTitleBeforeEnd))
        {
            _photoNivaTitleClock = 0f;
            _photoNivaNextBarkReady = Math.Max(_photoNivaNextBarkReady, t + PhotoNivaTitleSeconds + .5);
        }
    }

    private void UpdatePhotoNivaGaze(float delta)
    {
        if (!_photoNivaWoke || _rideLookManual) return;
        if (_rideActionElapsed >= 0f)
        {
            UpdatePassengerAction(delta);
            return;
        }
        if (_photoNivaGazeTaken) return;
        var since = _photoNivaDriveElapsed - _photoNivaWokeAt - PhotoNivaGazeDelay;
        if (since < 0f) return;
        // Keep the entire first reading interval. Then pick up Mansur at the
        // wheel before following the road into the next shot. No lens zoom.
        var still = _photoNivaPlayer?.ReducedMotion == true;
        if (still && _photoNivaGaze >= 1f) return;
        _photoNivaGaze = Mathf.Min(1f, _photoNivaGaze + delta / (still ? .4f : PhotoNivaGazeSeconds));
        if (still)
        {
            _rideLook = PhotoNivaLapGaze.Lerp(PhotoNivaRoadGaze, Mathf.SmoothStep(0f, 1f, _photoNivaGaze));
        }
        else if (since < 6.9f)
        {
            var driver = PhotoNivaRoadGaze.Lerp(PassengerSpeakerLook(), .78f);
            var held = PhotoNivaLapGaze.Lerp(driver, Mathf.SmoothStep(0f, 1f, _photoNivaGaze));
            _rideLook = held.Lerp(PassengerRoadLook(), Mathf.SmoothStep(3.9f, 6.9f, since));
        }
        else
        {
            var lead = _rideLook.Lerp(PassengerRoadLook(), 1f - Mathf.Exp(-2.2f * delta));
            _rideLook = _rideLook.MoveToward(lead, 22f * delta);
        }
        ApplyPrologueRideLook();
    }

    // ---- Waking ---------------------------------------------------------------------------

    // Black, the familiar voice, then the eyes open over the physical print.
    private void StartPhotoNivaWakeVoice()
    {
        _photoNivaVoiceStarted = true;
        _photoNivaWakeHold = _photoNivaDriveElapsed + PhotoNivaBlinkAfterVoice;
        var waking = PrologueVoice.PlayClip(this, "forest-wake-v2");
        _photoNivaWakeVoiceEnds = _photoNivaDriveElapsed + waking;
        _photoNivaNextBarkReady = _photoNivaWakeVoiceEnds + 3.2;
        ShowPrologueCaption("Мансур бабай: «Айдар… Айдар, уян. Килеп җитәбез.»\n(Айдар… Айдар, проснись. Уже подъезжаем.)",
            Math.Max(4.5, waking + .3));
    }

    private void UpdatePhotoNivaWake(float t)
    {
        if (!_photoNivaVoiceStarted)
        {
            if (PrologueDreamCut.MorphActive) return;
            StartPhotoNivaWakeVoice();
        }
        if (_prologueBlackout is { } blackout)
        {
            // Two lids: a first heavy blink, a second, and the cabin stays.
            float alpha;
            var since = t - (float)_photoNivaWakeHold;
            if (_player?.ReducedMotion == true) alpha = 1f - Mathf.Clamp(since / .5f, 0f, 1f);
            else if (since < 0f) alpha = 1f;
            else if (since < .22f) alpha = Mathf.Lerp(1f, .44f, Mathf.SmoothStep(0f, .22f, since));
            else if (since < .4f) alpha = Mathf.Lerp(.44f, .82f, Mathf.SmoothStep(.22f, .4f, since));
            else alpha = .82f * (1f - Mathf.SmoothStep(.4f, 1.15f, since));
            blackout.Color = Colors.Black with { A = Mathf.Max(alpha, _photoNivaGateBlack) };
        }
        if (_photoNivaWoke || t < _photoNivaWakeHold) return;
        _photoNivaWoke = true;
        _photoNivaWokeAt = t;
        // Development: URMAN_RIDE_TITLE_TEST=1 shows the title card at once, to check it without the whole road.
        if (System.Environment.GetEnvironmentVariable("URMAN_RIDE_TITLE_TEST") == "1") _photoNivaTitleClock = 0f;

        if (_rideCamera is { } camera)
            UiFoley.PlayWorld(this, camera.GlobalPosition, "forest/gasp", -8f, 6f, 2f);
    }

    // ---- The road under the car -----------------------------------------------------------

    private static Vector3 PhotoNivaApproachPoint(float localZ)
    {
        var x = PrologueApproachRoad.RoadX(localZ);
        return new Vector3(x + 1.35f, PrologueApproachRoad.Ground(x, localZ) + .06f, localZ);
    }

    private void AlignPhotoNivaApproachToVillage(PrologueApproachRoad road)
    {
        var localEnd = PhotoNivaApproachPoint(PhotoNivaApproachEndZ);
        var localForward = PhotoNivaApproachPoint(PhotoNivaApproachEndZ - 3f) - localEnd;
        var villageForward = _photoNivaVillagePath[1] - _photoNivaVillagePath[0];
        var localYaw = Mathf.Atan2(-localForward.X, -localForward.Z);
        var villageYaw = Mathf.Atan2(-villageForward.X, -villageForward.Z);
        var basis = new Basis(Vector3.Up, Mathf.Wrap(villageYaw - localYaw, -Mathf.Pi, Mathf.Pi));
        var villageStart = _photoNivaVillagePath[0];
        villageStart.Y = AgentBAct1HeightField.CollisionGround(villageStart.X, villageStart.Z) + .02f;
        road.GlobalTransform = new Transform3D(basis, villageStart - basis * localEnd);
    }

    private void PlacePhotoNivaOnApproach(PrologueApproachRoad road, float localZ, bool snap)
    {
        if (_photoNivaDriveVisual is not { } visual) return;
        var here = PhotoNivaApproachPoint(localZ);
        var ahead = PhotoNivaApproachPoint(localZ - 3f);
        var transformedHere = road.GlobalTransform * here;
        var forward = road.GlobalTransform.Basis * (ahead - here);
        var yaw = Mathf.Atan2(-forward.X, -forward.Z);
        var pitch = Mathf.Atan2(forward.Y, new Vector2(forward.X, forward.Z).Length());
        // A soft follow: the body leans into the road instead of snapping to it.
        var smoothing = snap ? 1f : 1f - MathF.Exp(-4f * (float)GetProcessDeltaTime());
        visual.Root.Rotation = new Vector3(Mathf.LerpAngle(visual.Root.Rotation.X, pitch, smoothing),
            Mathf.LerpAngle(visual.Root.Rotation.Y, yaw, smoothing), 0);
        visual.Root.GlobalPosition = transformedHere;
    }

    // ---- The gate --------------------------------------------------------------------------
    //
    // The engine stops. It was a dream: the bus, the tiredness, the road. He puts
    // his hand in his pocket. What babai says next is the end of the prologue.

    private void BeginPhotoNivaGate()
    {
        _photoNivaGateClock = 0f;
        _rideGateFrom = _rideActionElapsed >= 0f ? _rideFramedLook : _rideLook;
        _rideActionElapsed = -1f;
        _photoNivaGateCut = false;
        Array.Clear(_photoNivaGateBeat);
        StopRideRadio(1.4);
        _photoNivaDriveSpeed = 0f;
        SetPassengerNivaDrive(_photoNivaDriveVisual, 0f, running: false, audio: _photoNivaDriveAudio);
    }

    private void BeginPhotoNivaParkedGate(VehicleVisualFactory.Visual visual)
    {
        if (!_photoNivaDriving)
        {
            _photoNivaStopTransform = visual.Root.GlobalTransform;
            _photoNivaDriveVisual = visual;
            _photoNivaDriving = true;
            if (_photoNivaPlayer is { } player)
            {
                _photoNivaPlayerWasVisible = player.Visible;
                player.Visible = false;
            }
            BuildPrologueOverlay("пропустить сцену", "skip_prologue");
            BuildPhotoNivaLapBook();
        }
        visual.Root.GlobalTransform = _photoNivaStopTransform;
        if (_rideCamera is { } camera) camera.Position = RideCameraRest;
        _photoNivaParkedGate = true;
        _photoNivaGateWritePending = false;
        _photoNivaBars = 0f;
        _photoNivaTitleClock = -1f;
        LayoutPhotoNivaFrame();
        PrologueDreamCut.Release(fadeSeconds: .5);
        BeginPhotoNivaGate();
    }

    /// <returns>True when the scene has ended and the ride has been handed over.</returns>
    private bool UpdatePhotoNivaGate(float delta)
    {
        if (_photoNivaGateDone)
        {
            _photoNivaGateClock = -1f;
            _photoNivaGateBlack = 0f;
            FinishPhotoNivaDrive();
            return true;
        }
        if (_photoNivaGateWritePending) return true;
        _photoNivaGateClock += delta;
        var g = _photoNivaGateClock;
        bool At(int beat, float seconds)
        {
            if (_photoNivaGateBeat[beat] || g < seconds) return false;
            _photoNivaGateBeat[beat] = true;
            return true;
        }
        if (_photoNivaParkedGate)
        {
            if (At(0, .2f))
            {
                ShowPhotoNivaGateMitten();
                ShowPrologueCaption("Айдар (про себя): «Синяя варежка из леса. Всё ещё в кармане».", 3.2);
            }
            if (At(1, 3.7f)) ShowPrologueCaption("Мансур бабай: «Убери. Әби не показывай».", 2.8);
            if (At(2, 6.9f))
                ShowPrologueCaption("Мансур бабай: «Я тебя не на остановке подобрал, улым.\nТы вышел на дорогу из леса. Сам».", 5.0);
            FrameGateExchange(g, reveal: .2f, answer: 3.7f);
            if (g >= 12.3f) CompletePhotoNivaGate();
            return true;
        }
        if (At(0, 1.2f)) ShowPrologueCaption("Айдар (про себя): «Сон. Автобус, усталость, дорога. Просто сон».", 3.2);
        if (At(1, 4.9f))
        {
            // His hand comes out of the pocket with it and lays it on the open album.
            ShowPhotoNivaGateMitten();
            if (_rideCamera is { } ear) UiFoley.PlayWorld(this, ear.GlobalPosition, "forest/brush_rustle", -16f, 4f, 2f);
            ShowPrologueCaption("Айдар (про себя): «В кармане мокро. Что-то шерстяное».", 3.0);
        }
        if (At(2, 8.3f)) ShowPrologueCaption("Айдар (про себя): «Синяя детская варежка. Та самая. Снег на ней ещё не растаял».", 4.2);
        if (At(3, 13.0f)) ShowPrologueCaption("Мансур бабай: «…Где взял?»", 2.3);
        if (At(4, 15.6f)) ShowPrologueCaption("Айдар: «В лесу. Во сне».", 2.3);
        if (At(5, 18.4f)) ShowPrologueCaption("Мансур бабай: «Убери. Әби не показывай».", 3.2);
        if (At(6, 22.2f))
        {
            if (_rideCamera is { } ear) UiFoley.PlayWorld(this, ear.GlobalPosition, "forest/dread_drone", -14f, 6f, 3f);
            ShowPrologueCaption("Мансур бабай: «Я тебя не на остановке подобрал, улым.\nТы вышел на дорогу из леса. Сам».", 4.8);
        }
        if (g < PhotoNivaGateCutAt) FrameGateExchange(g, reveal: 4.9f, answer: 13f);
        // Black. And only now, the name.
        if (At(7, PhotoNivaGateCutAt))
        {
            _photoNivaGateCut = true;
            _photoNivaGateBlack = 1f;
            _photoNivaTitleClock = 0f;
            ShowPrologueCaption(string.Empty, .01);
            if (_rideCamera is { } ear) UiFoley.PlayWorld(this, ear.GlobalPosition, "forest/body_fall", -5f, 6f, 3f);
            if (_photoNivaGateMitten is { } mitten && IsInstanceValid(mitten)) mitten.QueueFree();
            _photoNivaGateMitten = null;
        }
        var back = PhotoNivaGateCutAt + PhotoNivaTitleSeconds + .4f;
        if (g >= back)
        {
            _photoNivaGateBlack = Mathf.MoveToward(_photoNivaGateBlack, 0f, delta / 1.3f);
            _rideLook = new Vector2(35f, 0f);
            ApplyPrologueRideLook();
            if (At(8, back + .3f)) ShowPrologueCaption("Мансур бабай: «Не сейчас. Дома».", 2.6);
        }
        if (g < back + 3.2f) return false;
        CompletePhotoNivaGate();
        return true;
    }

    private static readonly Vector3 GateMittenAt = new(.5f, 1.02f, -.2f);

    private void FrameGateExchange(float time, float reveal, float answer)
    {
        var still = _photoNivaPlayer?.ReducedMotion == true;
        if (_photoNivaGateMitten is { } mitten && IsInstanceValid(mitten))
        {
            var amount = still ? 1f : Mathf.SmoothStep(reveal, reveal + .5f, time);
            mitten.Scale = Vector3.One * Mathf.Lerp(.01f, .82f, amount);
        }
        // The reveal follows the hand. Hold the reaction on Mansur through
        // his last line, avoiding a reverse pan on every change of speaker.
        var detail = PassengerAim(GateMittenAt);
        var down = still ? (time >= reveal ? 1f : 0f) : Mathf.SmoothStep(reveal - .2f, reveal + 1.05f, time);
        var up = still ? (time >= answer ? 1f : 0f) : Mathf.SmoothStep(answer - .35f, answer + 1.45f, time);
        var start = _rideGateFrom;
        if (!still && !_photoNivaParkedGate)
            start = start.Lerp(PhotoNivaRoadGaze, Mathf.SmoothStep(.35f, 4.25f, time));
        var speaker = still ? new Vector2(51f, -4f) : PassengerSpeakerLook();
        _rideLook = start.Lerp(detail, down).Lerp(speaker, up);
        ApplyPrologueRideLook();
    }

    private void ShowPhotoNivaGateMitten()
    {
        if (_rideNiva is not { } car || !IsInstanceValid(car)) return;
        _photoNivaGateMitten = PrologueDeepForest.AddMitten(car, GateMittenAt, new Vector3(84f, 28f, 0f));
        _photoNivaGateMitten.Scale = Vector3.One * .01f;
        foreach (var mesh in _photoNivaGateMitten.FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>())
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
    }

    private void CompletePhotoNivaGate()
    {
        if (_photoNivaGateWritePending || _photoNivaSession is not { } session || !IsCurrentPhotoNivaArrival(session)) return;
        _photoNivaGateWritePending = true;
        _ = CompletePhotoNivaGateAsync(session);
    }

    private async Task CompletePhotoNivaGateAsync(object session)
    {
        try
        {
            if (_photoNivaMittenTaken && !await _bridge!.DispatchWorldPropsAsync(new JsonArray(new JsonObject
                { ["propId"] = W01Controller.PrologueMittenKey, ["gateSeen"] = true })))
                GD.PushWarning("The mitten aftermath could not be recorded; it may be shown again after loading.");
        }
        catch (Exception error)
        {
            if (IsCurrentPhotoNivaArrival(session)) GD.PushWarning($"The mitten aftermath could not be recorded: {error.Message}");
        }
        if (!IsCurrentPhotoNivaArrival(session, allowLiveMenu: true)) return;
        _photoNivaGateDone = true;
        _photoNivaGateWritePending = false;
    }

    // ---- End ------------------------------------------------------------------------------

    private void FinishPhotoNivaDrive()
    {
        if (!_photoNivaDriving || !TryPreparePhotoNivaArrival()) return;
        if (_rideNiva is { } niva) niva.GlobalTransform = _photoNivaStopTransform;
        if (_rideCamera is { } camera) camera.Position = RideCameraRest;
        SetPassengerNivaDrive(_photoNivaDriveVisual, 0f, running: false);
        ReleasePhotoNivaDrive();
        PresentParkedPhotoNiva();
    }

    private void ReleasePhotoNivaDrive()
    {
        if (!_photoNivaDriving) return;
        _photoNivaDriving = false;
        if (_rideActionElapsed >= 0f) _rideLook = _rideFramedLook;
        _rideActionElapsed = -1f;
        _photoNivaJourneyCut = -1f;
        _photoNivaParkedGate = _photoNivaGateWritePending = false;
        _photoNivaEvidenceClock = -1f;
        _photoNivaGateClock = -1f;
        _photoNivaGateBlack = 0f;
        if (_photoNivaGateMitten is { } mitten && IsInstanceValid(mitten)) mitten.QueueFree();
        _photoNivaGateMitten = null;
        ReleasePhotoNivaLapBook();
        _photoNivaDriveVisual = null;
        _photoNivaBarTop = _photoNivaBarBottom = _photoNivaGrade = null;
        _photoNivaTitle = null;
        _photoNivaEvidenceCue = null;
        if (_photoNivaCabinLight is { } lamp && IsInstanceValid(lamp)) lamp.QueueFree();
        _photoNivaCabinLight = null;
        ReleasePhotoNivaScore();
        if (_photoNivaPlayer is { } player && IsInstanceValid(player))
            player.Visible = _photoNivaPlayerWasVisible;
        if (_photoNivaDriveAudio is { } audio && IsInstanceValid(audio))
        {
            audio.ResetForSession();
            audio.QueueFree();
        }
        _photoNivaDriveAudio = null;
        ReleaseApproachRoad();
        ReleasePrologueOverlay();
        PrologueDreamCut.Cancel();
        PrologueVoice.Stop();
        PrologueVoice.SetPaused(false);
    }
}
