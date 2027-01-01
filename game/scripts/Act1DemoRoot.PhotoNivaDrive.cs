using Godot;
using System.Text.Json.Nodes;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1DemoRoot
{
    // He wakes to Mansur at the wheel. The default passage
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
    private const float PhotoNivaFirstBlink = 1.15f;
    private const float PhotoNivaGazeDelay = 2.8f;
    private const float PhotoNivaGazeSeconds = 3.1f;
    private static readonly Vector2 PhotoNivaLapGaze = new(-6f, -32f);
    private static readonly Vector2 PhotoNivaRoadGaze = new(9f, -4f);
    private const float PhotoNivaBarShare = .095f;                        // film bar height, share of the screen
    private const float PhotoNivaTitleBeforeEnd = 46f;                    // metres before the village street
    private const float PhotoNivaTitleSeconds = 4.65f;

    private bool _photoNivaVoiceStarted;
    private bool _photoNivaWakeCaptionPending;
    private double _photoNivaWakeVoiceEnds;
    private bool _photoNivaDriving;
    private float _photoNivaDriveElapsed;
    private float _photoNivaApproachDistance;
    private float _photoNivaJoinPitch;
    private uint? _photoNivaVillageMask;
    private TextureRect? _photoNivaJoinImage;
    private Camera3D? _photoNivaJoinLens;
    private Camera3D? _photoNivaRearLens;
    private VehicleMirrorCharm? _photoNivaCharm;
    private float _photoNivaRearAt;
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
    private Vector2 _photoNivaWakeLook;
    private bool _photoNivaGazeTaken;             // the player took the look over
    private float _photoNivaBars;                 // 0 open frame .. 1 film bars in
    private float _photoNivaTitleClock = -1f;
    private ColorRect? _photoNivaBarTop, _photoNivaBarBottom, _photoNivaGrade;
    private Control? _photoNivaTitle;
    private static readonly Vector3 PhotoNivaCabinCentre = new(0f, 1.5f, .05f);
    private const float PhotoNivaFieldLight = .62f;
    private OmniLight3D? _photoNivaCabinLight;
    private float _photoNivaLanguageOpenedAt = -1f;   // the talk about Tatar happens on the road, early
    private float _photoNivaGateClock = -1f;          // the last scene at the gate; -1 until it starts
    private bool _photoNivaGateDone, _photoNivaGateCut;
    private bool _photoNivaMittenTaken, _photoNivaParkedGate, _photoNivaGateWritePending;
    private float _photoNivaGateBlack;
    private readonly bool[] _photoNivaGateBeat = new bool[10];
    private const float PhotoNivaTalkCruise = 3.3f;   // babai eases off while they talk
    private const float PhotoNivaGateCutAt = 27.2f;   // seconds into the gate scene: black
    private static readonly bool PhotoNivaGateTest = System.Environment.GetEnvironmentVariable("URMAN_RIDE_GATE_TEST") == "1";

    // Retain the explicit QA gate. Legacy mitten saves are migrated to gateSeen
    // when the ride opens, so they can continue along the ordinary arrival path.
    private bool PhotoNivaGatePending => PhotoNivaGateTest && !_photoNivaGateDone;

    // Motion in the blackout must not take over the first view of Mansur.
    private bool PhotoNivaBeforeFirstBlink => _photoNivaDriving && !_photoNivaWoke;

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
        _photoNivaDreamReplyUntil = -1;
        _photoNivaWoke = false;
        _photoNivaWokeAt = 0f;
        _photoNivaPhotoInspected = _photoNivaPhotoShown = false;
        _photoNivaBookInspection = _photoNivaBookShowing = 0f;
        _photoNivaEvidenceClock = -1f;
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
        _approachRoad = new PrologueApproachRoad { PassengerApproach = true };
        _main.AddChild(_approachRoad);
        AlignPhotoNivaApproachToVillage(_approachRoad);
        PlacePhotoNivaOnApproach(_approachRoad, PhotoNivaApproachStartZ, snap: true);
        _photoNivaDriveAudio = new VehicleMechanicalAudio { Name = "PhotoNivaDriveAudio", PassengerRide = true };
        visual.Root.AddChild(_photoNivaDriveAudio);
        SetPassengerNivaDrive(visual, _photoNivaDriveSpeed, audio: _photoNivaDriveAudio);
        // A warm fill from the snow outside the two side windows.
        _photoNivaCabinLight = new OmniLight3D
        {
            Name = "PhotoNivaCabinLight",
            Layers = 1u | PrologueApproachRoad.PassengerLayer,
            Position = PhotoNivaCabinCentre,
            LightColor = new Color(1f, .84f, .62f),
            LightEnergy = PhotoNivaFieldLight,
            LightSpecular = 0f,
            OmniRange = 2.6f,
            ShadowEnabled = false
        };
        visual.Root.AddChild(_photoNivaCabinLight);
        BuildPrologueOverlay(skipText: string.Empty);
        if (_prologueBlackout is { } blackout) blackout.Color = Colors.Black;
        BuildPhotoNivaFrame();
        // The ride's own black now covers the frame; the nightmare cut hands over without a flash.
        PrologueDreamCut.Release();
        // The first thing he recognises is the driver behind the voice.
        // The album comes into view after the driver's greeting.
        BuildPhotoNivaLapBook();
        _photoNivaCharm = visual.Root.GetNode<VehicleMirrorCharm>("MirrorCharm");
        _photoNivaCharm.SetPhysicsProcess(false); // The passenger car moves on the ride clock.
        if (_rideCamera is { } passenger)
        {
            // Only the presentation car, driver and book belong to both views.
            // Never change the live village's layers as it streams in.
            _photoNivaVillageMask = passenger.CullMask;
            foreach (var node in visual.Root.FindChildren("*", nameof(GeometryInstance3D), true, false))
                if (node is GeometryInstance3D part && (part.Layers & passenger.CullMask) != 0)
                    part.Layers |= PrologueApproachRoad.PassengerLayer;
            passenger.CullMask = PrologueApproachRoad.PassengerLayer;
            if (!GraphicsQuality.Low) BuildPhotoNivaMirrors(visual.Root, passenger);
        }
        _rideLook = _photoNivaWakeLook = _photoNivaPlayer?.ReducedMotion == true
            ? PhotoNivaRoadGaze : PassengerSpeakerLook();
        ApplyPrologueRideLook();
        BuildPhotoNivaStagingLight();
        PrologueVoice.SetPaused(false);
        // Reveal the driver while the distant call becomes his voice.
        // Only the next line waits for the sound blend to finish.
        _photoNivaVoiceStarted = false;
        _photoNivaWakeCaptionPending = false;
        _photoNivaWakeVoiceEnds = 0;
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
        // The dashboard stays dark through the roll-in. Leave the skyline,
        // mirror and first view down Tukaya clear above the chapter.
        var titleTop = .615f - .12f * Mathf.Max(0f, (float)scale - 1f);
        var title = new Label
        {
            Name = "Title", Text = "Возвращение", HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0, AnchorRight = 1, AnchorTop = titleTop, AnchorBottom = titleTop, OffsetBottom = 150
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
        var dividerY = Mathf.Max(158, title.GetCombinedMinimumSize().Y + 8);
        var rule = new ColorRect
        {
            Name = "Rule", Color = new Color(.96f, .93f, .86f, .7f), MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = .5f, AnchorRight = .5f, AnchorTop = titleTop, AnchorBottom = titleTop,
            OffsetLeft = -70, OffsetRight = 70, OffsetTop = dividerY, OffsetBottom = dividerY + 1.5f
        };
        var place = new Label
        {
            Name = "Place", Text = "Кара-Урман", HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0, AnchorRight = 1, AnchorTop = titleTop, AnchorBottom = titleTop,
            OffsetTop = dividerY + 14, OffsetBottom = dividerY + 54
        };
        place.AddThemeFontOverride("font", UrmanUiTheme.HandFont);
        place.AddThemeFontSizeOverride("font_size", (int)(36 * scale));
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
            var alpha = t < 0f ? 0f : Mathf.SmoothStep(0f, 1.15f, t) * (1f - Mathf.SmoothStep(PhotoNivaTitleSeconds - 1.45f, PhotoNivaTitleSeconds, t));
            if (_photoNivaJourneyCut < 0f && _photoNivaGateClock < 0f)
                alpha *= 1f - _photoNivaBookInspection;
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
            _photoNivaPrimary?.Hide();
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
            if (_photoNivaLanguageActive) UpdatePhotoNivaLanguage(t, talking);
            UpdatePhotoNivaEvidence(delta);
        }
        if (_photoNivaTitleClock >= 0f) _photoNivaTitleClock += delta;
        if (UpdatePhotoNivaJourney(delta))
        {
            if (_photoNivaJourneyCutPlaced)
            {
                // Re-centre under the black frame, then lose the fill before the parked view.
                FadePhotoNivaCabinLight(_photoNivaJourneyCut < 0f ? 0f : _photoNivaJourneyCutDuration - _photoNivaJourneyCut);
                EndPhotoNivaApproachView();
                UpdatePhotoNivaMirrors(delta);
                if (_photoNivaDriveVisual?.SteeringWheel is { } wheel) SetPhotoNivaSteering(wheel, 0f);
            }
            return;
        }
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
                TickPhotoNivaRoad(delta);
                if (_photoNivaApproachDistance > d) UpdatePhotoNivaCabinLight(road, delta);
                road.UpdatePassengerSky(t, _photoNivaApproachDistance, _photoNivaPlayer?.ReducedMotion == true);
                if (_photoNivaJourneyCut < 0f) UpdatePhotoNivaRoadBeats(road, visual, remaining, t);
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
            PlacePhotoNivaOnStreet(delta);
            FadePhotoNivaCabinLight((_photoNivaVillageLength - _photoNivaVillageDistance) / 3f);
            // Let the last line at the gate finish before the conversation opens.
            if (_photoNivaVillageDistance >= _photoNivaVillageLength && t >= _photoNivaNextBarkReady
                && _photoNivaEvidenceClock < 0f && !_photoNivaLanguageActive)
            {
                if (PhotoNivaGatePending)
                {
                    if (_photoNivaGateClock < 0f) BeginPhotoNivaGate();
                }
                else if (!PhotoNivaBookInUse && !PhotoNivaBookIsClosing)
                    FinishPhotoNivaDrive();
            }
        }
        UpdateRideLook(talking || _photoNivaGateClock >= 0f, delta);
        UpdatePhotoNivaApproachView();
        UpdatePhotoNivaMirrors(delta);
    }

    private void UpdatePhotoNivaCabinLight(PrologueApproachRoad road, float delta)
    {
        if (_photoNivaCabinLight is not { } lamp || !IsInstanceValid(lamp)) return;
        var d = _photoNivaApproachDistance;
        var remaining = PhotoNivaApproachLength - d;
        var daylight = Mathf.Lerp(PhotoNivaFieldLight, .31f,
            Mathf.SmoothStep(PhotoNivaFieldBeforeForest - 12f, PhotoNivaFieldBeforeForest + 8f, d));
        var approach = Mathf.SmoothStep(10f, 35f, remaining);
        var shade = _photoNivaPlayer?.ReducedMotion == true ? Vector2.Zero
            : road.WindowShade(PhotoNivaApproachStartZ - d) * (1f - .8f * _photoNivaPrintFocus);
        // The brighter window carries the fill. Keep the broad forest change
        // independent of individual trees so neighbouring crowns never compound.
        var offset = .22f * (shade.X - shade.Y) * approach;
        var energy = Mathf.Lerp(.5f, daylight * (1f - .18f * Mathf.Max(shade.X, shade.Y)), approach);
        var blend = 1f - MathF.Exp(-8f * delta);
        lamp.Position = lamp.Position.Lerp(PhotoNivaCabinCentre + Vector3.Right * offset, blend);
        lamp.LightEnergy = Mathf.Lerp(lamp.LightEnergy, energy, blend);
    }

    private void FadePhotoNivaCabinLight(float remaining)
    {
        if (_photoNivaCabinLight is not { } lamp || !IsInstanceValid(lamp)) return;
        lamp.Position = PhotoNivaCabinCentre;
        lamp.LightEnergy = .5f * Mathf.SmoothStep(0f, 1f, remaining);
    }

    private void PlacePhotoNivaOnStreet(float delta, bool cut = false)
    {
        if (_photoNivaDriveVisual is not { } visual) return;
        var before = visual.Root.GlobalPosition;
        PlaceRideAt(_photoNivaVillageDistance / _photoNivaVillageLength, eased: false, route: _photoNivaVillagePath);
        // Settle onto the parked controller's actual hull over the last four metres.
        var remaining = _photoNivaVillageLength - _photoNivaVillageDistance;
        var settle = Mathf.Clamp(1f - remaining / 4f, 0f, 1f);
        visual.Root.GlobalPosition = visual.Root.GlobalPosition with
        {
            Y = Mathf.Lerp(visual.Root.GlobalPosition.Y, _photoNivaStopTransform.Origin.Y, settle)
        };
        if (!cut) SpinRideWheels(visual, before);
        TickPhotoNivaRoad(delta);
    }

    private void TickPhotoNivaRoad(float delta)
    {
        if (_player?.ReducedMotion == true) return;
        // TickRideRoad writes a fresh seat-relative bump. Keep the driver's
        // movement, but damp the passenger's shake as he leans over the print.
        TickRideRoad(delta, _photoNivaDriveSpeed);
        if (_photoNivaPrintFocus > 0f && _rideCamera is { } camera)
            camera.Position = camera.Position.Lerp(RideCameraRest + PhotoNivaPrintLean,
                Mathf.SmoothStep(0f, 1f, _photoNivaPrintFocus));
    }

    // A reply begun at the treeline may finish after the car enters the village.
    private void UpdatePhotoNivaLanguage(float t, bool talking)
    {
        // Development captures have nobody to answer: the question is shown, then let go.
        if (talking && PhotoNivaUnattended && t > _photoNivaLanguageOpenedAt + 7f)
            (GetTree().GetFirstNodeInGroup("dialogue_ui") as DialogueUi)?.CloseIfDialogue(PrologueRideDialogue);
        if (talking || t < _photoNivaLanguageOpenedAt + .6f || !_photoNivaLanguageWrite.IsCompleted) return;
        // Esc only ends the offer; an answer has already been written by its own checkpoint.
        var saved = FinishPhotoNivaLanguageChoice();
        if (saved && _bridge?.NivaLanguageReply is { } reply)
        {
            var seconds = Math.Clamp(reply.Length / 18.0, 2.2, 5.2);
            ShowPrologueCaption("Мансур бабай: " + reply, seconds);
            _photoNivaNextBarkReady = t + seconds + .2;
        }
        else _photoNivaNextBarkReady = saved ? t : t + 4;
    }

    /// <summary>The road, in the order it happens. Each beat fires once; babai never talks over himself.</summary>
    private void UpdatePhotoNivaRoadBeats(PrologueApproachRoad road, VehicleVisualFactory.Visual visual, float remaining, float t)
    {
        var talking = PhotoNivaDialogueOpen;
        var ready = _photoNivaWoke && !talking && _photoNivaEvidenceClock < 0f && t >= _photoNivaNextBarkReady;
        if (PhotoNivaOnce(0, _photoNivaWoke && t >= _photoNivaWokeAt + 2.2f)) StartRideRadio();
        if (_photoNivaLanguageActive) return;
        // The short ride also gets the echo. Never start the receiver again
        // over a player-initiated conversation about the photograph.
        if (!_photoNivaPhotoInspected && !talking && _photoNivaVoiceStarted && _rideRadio is not null
            && PhotoNivaOnce(3, t >= _photoNivaWakeVoiceEnds && t >= _photoNivaWokeAt + 8f))
        {
            RadioCatchesName();
            _photoNivaNextBarkReady = Math.Max(_photoNivaNextBarkReady, t + 3.8);
        }
        var figure = road.EdgeFigure;
        if (figure is { Visible: true })
        {
            var gap = visual.Root.GlobalPosition.DistanceTo(figure.GlobalPosition);
            var watched = _rideLookManual && _rideCamera is { } camera
                && (-camera.GlobalBasis.Z).Dot((figure.GlobalPosition - camera.GlobalPosition).Normalized()) > .985f;
            if (ready && !_photoNivaArrivalRequested && PhotoNivaOnce(4, watched && gap is > 23f and < 53f))
                _photoNivaNextBarkReady = t + RideBark(_bridge, "prologue-ride-bark-forest") + .7;
            road.PassEdgeFigure(gap, _photoNivaPlayer?.ReducedMotion == true);
        }

        // The figure has just slipped out of view. Leave the answer to the passenger.
        if (ready && !_photoNivaBeat[4] && !_photoNivaPhotoInspected && !_photoNivaArrivalRequested
            && !_photoNivaLanguageActive && !CanOfferPhotoNivaLanguage && _bridge is { } driver
            && PhotoNivaOnce(1, _photoNivaApproachDistance - PhotoNivaFieldBeforeForest is >= 17f and < 46f))
        {
            var level = driver.TatarLanguageLevel;
            var duration = PrologueVoice.PlayText(this, "ride-dream", level);
            if (duration <= 0 || _photoNivaPlayer is { Accessibility.Subtitles: true })
                ShowPrologueCaption(level == "fluent" ? "Мансур бабай: «Төшеңә нәрсә керде?»" : "Мансур бабай: «Что приснилось?»", 2.5);
            _photoNivaNextBarkReady = t + Math.Max(2.5, duration);
            _photoNivaDreamReplyUntil = _photoNivaNextBarkReady + 7;
        }

        // Keep the chapter on the distant road. A passenger studying the
        // print gets it at the existing cut to the gate instead.
        if (!PhotoNivaGatePending && (!_photoNivaPhotoInspected || _photoNivaBookClosedForHome) && !talking
            && Mathf.Abs(_rideLook.X) < 30f && _rideLook.Y > -18f
            && PhotoNivaOnce(7, remaining <= PhotoNivaTitleBeforeEnd))
            _photoNivaTitleClock = 0f;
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
        if (_photoNivaPlayer?.ReducedMotion == true) return;
        if (since < PhotoNivaGazeSeconds)
            _rideLook = _photoNivaWakeLook.Lerp(PassengerRoadLook(), Mathf.SmoothStep(0f, PhotoNivaGazeSeconds, since));
        else
        {
            var lead = _rideLook.Lerp(PassengerRoadLook(), 1f - Mathf.Exp(-2.2f * delta));
            _rideLook = _rideLook.MoveToward(lead, 22f * delta);
        }
        ApplyPrologueRideLook();
    }

    // ---- Waking ---------------------------------------------------------------------------

    // The voice leads the image. Leave the first blink free of overlay text.
    private void StartPhotoNivaWakeVoice(bool afterCall = false)
    {
        _photoNivaVoiceStarted = true;
        // Mansur already called his name in the dream. Join this take in
        // the breath before «Уян», keeping the full greeting on a cold start.
        var waking = PrologueVoice.PlayClip(this, "forest-wake-v2", afterCall ? 5.22f : 0f, 8.74,
            out _photoNivaWakeCaptionPending);
        _photoNivaWakeVoiceEnds = _photoNivaDriveElapsed + waking;
        _photoNivaNextBarkReady = _photoNivaWakeVoiceEnds + 3.2;
    }

    private void UpdatePhotoNivaWake(float t)
    {
        // Only a live voice hand-off deferred playback in BeginPhotoNivaDrive.
        if (!_photoNivaVoiceStarted && !PrologueDreamCut.MorphActive)
            StartPhotoNivaWakeVoice(afterCall: _photoNivaSession is { } session && IsCurrentPhotoNivaArrival(session));
        if (_photoNivaWakeCaptionPending && t >= PhotoNivaFirstBlink + .4f)
        {
            _photoNivaWakeCaptionPending = false;
            if (_photoNivaPlayer is { Accessibility.Subtitles: true } passenger && t < _photoNivaWakeVoiceEnds)
                ShowPrologueCaption(passenger.TatarLanguageLevel == "fluent"
                    ? "Мансур бабай: «Уян. Килеп җитәбез»"
                    : "Мансур бабай: «Проснись. Уже подъезжаем»", _photoNivaWakeVoiceEnds - t);
        }
        if (_prologueBlackout is { } blackout)
        {
            // Two lids: a first heavy blink, a second, and the cabin stays.
            float alpha;
            var since = t - PhotoNivaFirstBlink;
            if (_player?.ReducedMotion == true) alpha = 1f - Mathf.Clamp(since / .5f, 0f, 1f);
            else if (since < 0f) alpha = 1f;
            else if (since < .22f) alpha = Mathf.Lerp(1f, .44f, Mathf.SmoothStep(0f, .22f, since));
            else if (since < .4f) alpha = Mathf.Lerp(.44f, .82f, Mathf.SmoothStep(.22f, .4f, since));
            else alpha = .82f * (1f - Mathf.SmoothStep(.4f, 1.15f, since));
            blackout.Color = Colors.Black with { A = Mathf.Max(alpha, _photoNivaGateBlack) };
        }
        if (_photoNivaWoke || t < PhotoNivaFirstBlink) return;
        _photoNivaWoke = true;
        _photoNivaWokeAt = t;
        // Development: URMAN_RIDE_TITLE_TEST=1 shows the title card at once, to check it without the whole road.
        if (System.Environment.GetEnvironmentVariable("URMAN_RIDE_TITLE_TEST") == "1") _photoNivaTitleClock = 0f;

        if (_rideCamera is { } camera)
            UiFoley.PlayWorld(this, camera.GlobalPosition, "forest/gasp", -8f, 6f, 2f);
    }

    // ---- The road under the car -----------------------------------------------------------

    private void BuildPhotoNivaMirrors(Node3D car, Camera3D passenger)
    {
        // One shot behind the bumper for all three panes. The presentation car
        // owns the texture and lens, never the material cache or the drivable car.
        var view = new SubViewport
        {
            Name = "RearRoad", Size = new(256, 96), World3D = passenger.GetWorld3D(),
            CanvasCullMask = 0, GuiDisableInput = true, PositionalShadowAtlasSize = 0,
            MeshLodThreshold = 4f, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
        };
        car.AddChild(view);
        _photoNivaRearLens = new Camera3D
        {
            Near = .3f, Far = 128f, Fov = 96f, KeepAspect = Camera3D.KeepAspectEnum.Width,
            Environment = passenger.Environment, Attributes = passenger.Attributes
        };
        view.AddChild(_photoNivaRearLens);
        _photoNivaRearLens.Current = true;
        _photoNivaRearAt = 0f;
        var texture = view.GetTexture();
        foreach (var name in new[] { "NivaBody", "NivaInterior" })
        {
            var part = car.GetNode<MeshInstance3D>(name);
            var mesh = (ArrayMesh)part.Mesh;
            for (int i = 0; i < mesh.GetSurfaceCount(); i++)
            {
                if (mesh.SurfaceGetName(i) != "9aa8a2|glass" && mesh.SurfaceGetMaterial(i)?.ResourceName != "NivaTrim") continue;
                if (part.GetActiveMaterial(i) is not ShaderMaterial pane) continue;
                if (name == "NivaInterior")
                {
                    pane = (ShaderMaterial)pane.Duplicate();
                    part.SetSurfaceOverrideMaterial(i, pane);
                }
                pane.SetShaderParameter("ride_rear", texture);
            }
        }
    }

    private void UpdatePhotoNivaMirrors(float delta)
    {
        if (_rideNiva is not { } car) return;
        if (_photoNivaPlayer?.ReducedMotion != true)
            _photoNivaCharm?.UpdateSwing(car, _photoNivaDriveSpeed, _photoNivaDriveSpeed > 0f, delta);
        if (_photoNivaRearLens is not { } lens ||
            _photoNivaDriveElapsed < _photoNivaRearAt || _photoNivaPrintFocus > .9f) return;
        _photoNivaRearAt = _photoNivaDriveElapsed + 1f / 15f;
        lens.CullMask = _photoNivaVillageMask is null ? 1u : PrologueApproachRoad.PassengerLayer;
        lens.GlobalTransform = car.GlobalTransform * new Transform3D(
            Basis.FromEuler(new(Mathf.DegToRad(-3), Mathf.Pi, 0)), new(0, 1.36f, 2.45f));
        ((SubViewport)lens.GetViewport()).RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    // The approach would run through the village's outer forest and backcloth.
    // Keep them out of the passenger's view until the car actually reaches Yar.
    // Only the first five metres on that street need the second, matching view.
    private void UpdatePhotoNivaApproachView()
    {
        if (_photoNivaVillageMask is not { } mask || _rideCamera is not { } camera) return;
        const float overlap = 5f;
        if (_photoNivaVillageDistance >= overlap)
        {
            EndPhotoNivaApproachView();
            return;
        }
        // Warm the road view just before the join, while the main lens still
        // sees that same road. Keep the 2D layer below the grade and all UI.
        if (_photoNivaApproachDistance < PhotoNivaApproachLength - 1f) return;
        if (_photoNivaJoinImage is null)
        {
            var size = camera.GetViewport().GetVisibleRect().Size;
            size /= Mathf.Max(1f, Mathf.Max(size.X / 1440f, size.Y / 900f));
            _photoNivaJoinImage = new TextureRect
            {
                Name = "PhotoNivaApproachView", ZIndex = -1, Visible = false,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _photoNivaJoinImage.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            AddChild(_photoNivaJoinImage);
            var view = new SubViewport
            {
                Size = new(Mathf.Max(2, Mathf.RoundToInt(size.X)), Mathf.Max(2, Mathf.RoundToInt(size.Y))),
                World3D = camera.GetWorld3D(), CanvasCullMask = 0, GuiDisableInput = true,
                PositionalShadowAtlasSize = 0, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
            };
            _photoNivaJoinImage.AddChild(view);
            _photoNivaJoinLens = new Camera3D
            {
                Near = camera.Near, Far = camera.Far, Fov = camera.Fov, KeepAspect = camera.KeepAspect,
                Environment = camera.Environment, Attributes = camera.Attributes,
                CullMask = PrologueApproachRoad.PassengerLayer
            };
            view.AddChild(_photoNivaJoinLens);
            _photoNivaJoinLens.Current = true;
            _photoNivaJoinImage.Texture = view.GetTexture();
        }
        var lens = _photoNivaJoinLens!;
        lens.GlobalTransform = camera.GlobalTransform;
        lens.Fov = camera.Fov;
        // A paused ride must not keep rendering a second scene in the menu.
        ((SubViewport)lens.GetViewport()).RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        if (!_photoNivaVillageStarted) return;
        if (!_photoNivaJoinImage.Visible)
        {
            camera.CullMask = mask & ~PrologueApproachRoad.PassengerLayer;
            _photoNivaJoinImage.Visible = true;
        }
        var opacity = 1f - Mathf.SmoothStep(0f, overlap, _photoNivaVillageDistance);
        _photoNivaJoinImage.Modulate = Colors.White with { A = opacity };
    }

    private void EndPhotoNivaApproachView()
    {
        if (_photoNivaVillageMask is not { } mask) return;
        if (_approachRoad is { } road && IsInstanceValid(road)) road.Visible = false;
        if (_rideCamera is { } camera && IsInstanceValid(camera)) camera.CullMask = mask;
        _photoNivaVillageMask = null;
        if (_photoNivaJoinImage is { } image && IsInstanceValid(image))
        {
            image.Visible = false;
            image.QueueFree();
        }
        _photoNivaJoinImage = null;
        _photoNivaJoinLens = null;
    }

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
        // Same axle samples as PlaceRideAt(0). Ease into the street's grade
        // instead of snapping the passenger's gaze when the route changes.
        var axle = villageForward.Normalized() * 1.225f;
        var front = AgentBAct1HeightField.CollisionGround(villageStart.X + axle.X, villageStart.Z + axle.Z);
        var rear = AgentBAct1HeightField.CollisionGround(villageStart.X - axle.X, villageStart.Z - axle.Z);
        _photoNivaJoinPitch = Mathf.Atan2(front - rear, 2.45f);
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
        // The wrist targets are children of the steering column. Follow the
        // bend a little before the body turns, even during the waking shot.
        if (visual.SteeringWheel is { } wheel)
        {
            var lead = road.GlobalBasis * (PhotoNivaApproachPoint(localZ - 12f) - ahead);
            var turn = Mathf.AngleDifference(yaw, Mathf.Atan2(-lead.X, -lead.Z));
            SetPhotoNivaSteering(wheel, turn);
        }
        // A soft follow: the body leans into the road instead of snapping to it.
        var join = 1f - Mathf.SmoothStep(0f, 6f, localZ - PhotoNivaApproachEndZ);
        pitch = Mathf.Lerp(pitch, _photoNivaJoinPitch, join);
        var smoothing = snap ? 1f : 1f - (1f - join) * MathF.Exp(-4f * (float)GetProcessDeltaTime());
        visual.Root.Rotation = new Vector3(Mathf.LerpAngle(visual.Root.Rotation.X, pitch, smoothing),
            Mathf.LerpAngle(visual.Root.Rotation.Y, yaw, smoothing), 0);
        visual.Root.GlobalPosition = transformedHere;
    }

    private static void SetPhotoNivaSteering(Node3D wheel, float turn, float blend = 1f)
    {
        var target = Mathf.Clamp(Mathf.RadToDeg(turn) * 2f, -14f, 14f);
        wheel.RotationDegrees = new(VehicleVisualFactory.NivaSteeringTiltDegrees, 0f,
            Mathf.Lerp(wheel.RotationDegrees.Z, target, blend));
    }

    private void SteerPhotoNivaInVillage(Node3D wheel, int next, Vector3 position, float yaw, float blend)
    {
        // Look a little beyond the front axle, including across short segments.
        // Compare with the actual cabin heading so the wrists unwind as the car turns.
        var ahead = position;
        var reach = 3.2f;
        for (var index = next; index < _photoNivaVillagePath.Length && reach > 0f; index++)
        {
            var point = _photoNivaVillagePath[index];
            var gap = ahead.DistanceTo(point);
            ahead = ahead.MoveToward(point, reach);
            reach -= gap;
        }
        var lead = ahead - position;
        var turn = lead.LengthSquared() > .01f ? Mathf.AngleDifference(yaw, Mathf.Atan2(-lead.X, -lead.Z)) : 0f;
        SetPhotoNivaSteering(wheel, turn, blend);
    }

    // ---- The gate --------------------------------------------------------------------------
    //
    // The engine stops. It was a dream: the bus, the tiredness, the road. He puts
    // his hand in his pocket. What babai says next is the end of the prologue.

    private void BeginPhotoNivaGate()
    {
        _photoNivaPrimary?.Hide();
        _photoNivaEvidenceCue?.Hide();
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
            if (At(0, .2f)) ShowPrologueCaption("Айдар: «Бабай, ты мой звонок слышал?»", 3.0);
            if (At(1, 3.7f)) ShowPrologueCaption("Мансур бабай: «Нет. У остановки подобрал. Ты уже спал». ", 3.2);
            if (At(2, 6.9f)) ShowPrologueCaption("Айдар (про себя): «Опять этот Суперорганизм…». ", 2.5);
            FrameGateExchange(g, reveal: .2f, answer: 3.7f);
            if (g >= 12.3f) CompletePhotoNivaGate();
            return true;
        }
        if (At(0, 1.2f)) ShowPrologueCaption("Айдар (про себя): «Сон. Автобус, усталость, дорога. Просто сон».", 3.2);
        if (At(1, 4.9f)) ShowPrologueCaption("Айдар: «Бабай, ты мой звонок слышал?»", 3.0);
        if (At(2, 8.3f)) ShowPrologueCaption("Мансур бабай: «Нет. У остановки подобрал. Ты уже спал». ", 3.5);
        if (At(3, 13.0f)) ShowPrologueCaption("Айдар (про себя): «Опять этот Суперорганизм…». ", 2.8);
        if (At(4, 15.6f)) ShowPrologueCaption("Айдар: «Этот лес… Я его на снимке видел». ", 2.8);
        if (At(5, 18.4f)) ShowPrologueCaption("Мансур бабай: «Не здесь, улым. Суперорганизм слышит». ", 3.2);
        if (At(6, 22.2f))
        {
            if (_rideCamera is { } ear) UiFoley.PlayWorld(this, ear.GlobalPosition, "forest/dread_drone", -14f, 6f, 3f);
            ShowPrologueCaption("Мансур бабай: «Спи, улым. Доедем — поговорим». ", 3.2);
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

    private void FrameGateExchange(float time, float reveal, float answer)
    {
        var still = _photoNivaPlayer?.ReducedMotion == true;
        // Keep a restrained road-to-Mansur glance, with no pocket-object reveal.
        var detail = PhotoNivaRoadGaze;
        var down = still ? (time >= reveal ? 1f : 0f) : Mathf.SmoothStep(reveal - .2f, reveal + 1.05f, time);
        var up = still ? (time >= answer ? 1f : 0f) : Mathf.SmoothStep(answer - .35f, answer + 1.45f, time);
        var start = _rideGateFrom;
        if (!still && !_photoNivaParkedGate)
            start = start.Lerp(PhotoNivaRoadGaze, Mathf.SmoothStep(.35f, 4.25f, time));
        var speaker = still ? new Vector2(51f, -4f) : PassengerSpeakerLook();
        _rideLook = start.Lerp(detail, down).Lerp(speaker, up);
        ApplyPrologueRideLook();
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
                GD.PushWarning("The prologue finale could not be recorded; it may be shown again after loading.");
        }
        catch (Exception error)
        {
            if (IsCurrentPhotoNivaArrival(session)) GD.PushWarning($"The prologue finale could not be recorded: {error.Message}");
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
        if (_photoNivaDriveVisual?.SteeringWheel is { } wheel) SetPhotoNivaSteering(wheel, 0f);
        SetPassengerNivaDrive(_photoNivaDriveVisual, 0f, running: false);
        ReleasePhotoNivaDrive();
        PresentParkedPhotoNiva();
        _photoNivaFarewellToken = _prologueCaptionToken;
    }

    private void ReleasePhotoNivaDrive()
    {
        if (!_photoNivaDriving) return;
        _photoNivaRearLens = null;
        if (_photoNivaCharm is { } charm && IsInstanceValid(charm)) charm.Rotation = Vector3.Zero;
        _photoNivaCharm = null;
        EndPhotoNivaApproachView();
        _photoNivaDriving = false;
        if (_rideActionElapsed >= 0f) _rideLook = _rideFramedLook;
        _rideActionElapsed = -1f;
        _photoNivaJourneyCut = -1f;
        _photoNivaParkedGate = _photoNivaGateWritePending = false;
        _photoNivaEvidenceClock = -1f;
        _photoNivaGateClock = -1f;
        _photoNivaGateBlack = 0f;
        ReleasePhotoNivaLapBook();
        _photoNivaDriveVisual = null;
        _photoNivaBarTop = _photoNivaBarBottom = _photoNivaGrade = null;
        _photoNivaTitle = null;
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
