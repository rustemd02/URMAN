using Godot;
using System.Text.Json.Nodes;
using Urman.Core.Persistence;

namespace Urman.Godot;

public partial class Act1DemoRoot
{
    internal const string MansurForestClue = "prologue/mansur-forest-print";
    private Node3D? _photoNivaLapBook, _photoNivaFrontHinge;
    private PhotoBookHands.PassengerSleeves? _photoNivaSleeves;
    private AnimationPlayer? _photoNivaBookClosePose, _photoNivaHandsClosedPose;
    private AnimationPlayer? _photoNivaClosingBook;
    private bool _photoNivaBookClosedForHome;
    private bool _photoNivaPhotoInspected, _photoNivaPhotoShown;
    private float _photoNivaBookOffer, _photoNivaBookInspection, _photoNivaBookShowing;
    private float _photoNivaPrintFocus, _photoNivaSeatFov;
    private Vector2 _photoNivaPrintAim;
    private float _photoNivaEvidenceClock = -1f;
    private Vector3 _photoNivaDriverGazeRest;
    private ulong _photoNivaFarewellToken;
    private HBoxContainer? _photoNivaControls;
    private ActionPromptUi? _photoNivaPrimary;
    private Label? _photoNivaEvidenceCue;
    private AccessibilitySettingsSnapshot? _photoNivaCueSettings;
    private static readonly Vector3 PhotoNivaBookRest = new(.52f, 1.01f, -.055f);
    private static readonly Vector3 PhotoNivaBookReading = new(.515f, 1.26f, .04f);
    private static readonly Vector3 PhotoNivaPrintLean = new(.062f, -.028f, -.046f);
    private const float PhotoNivaPrintTilt = 34f;
    // Let the passenger's gaze reach the windscreen before labelling the print.
    private double PhotoNivaPrintInviteAt => Math.Max(
        _photoNivaWokeAt + PhotoNivaGazeDelay + PhotoNivaGazeSeconds, _photoNivaWakeVoiceEnds);
    private bool LookingAtPhotoNivaPrint => _rideLookManual && _rideLook.Y < -20f && Mathf.Abs(_rideLook.X) < 33f;
    private bool PhotoNivaPrintReady => _photoNivaPhotoInspected || _photoNivaDriveElapsed >= PhotoNivaPrintInviteAt
        || LookingAtPhotoNivaPrint;
    // Bring the print back during the last question, before the next action is offered.
    private const float PhotoNivaReturnPrintAt = 12.65f;
    private bool ShowingPrintToMansur => _photoNivaEvidenceClock is >= 0f and < PhotoNivaReturnPrintAt;

    private void BuildPhotoNivaLapBook()
    {
        ReleasePhotoNivaLapBook();
        const string bookPath = "res://assets/models/photoworlds/family-book-v1.glb";
        const string printPath = "res://assets/textures/photobook/p-forest-front-v2.png";
        if (_rideNiva is null || ResourceLoader.Load<PackedScene>(bookPath) is not { } bookScene
            || ResourceLoader.Load<Texture2D>(printPath) is not { } print) return;

        var book = bookScene.Instantiate<Node3D>();
        PainterlyMaterialLibrary.DressFamilyBookCover(book);
        var insert = book.FindChildren("AlbumInsert", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().FirstOrDefault();
        var animations = book.FindChildren("*", nameof(AnimationPlayer), true, false)
            .OfType<AnimationPlayer>().ToArray();
        if (insert is null || !animations.Any(player => player.HasAnimation("open")))
        {
            book.Free();
            return;
        }

        // The hands and spread stay in the seat frame even when the passenger
        // looks away. This instance grants no book or photo progress.
        var lap = new Node3D
        {
            Name = "NivaOpenFamilyBook",
            Position = PhotoNivaBookRest
        };
        lap.SetMeta("presentationOnly", true);
        lap.AddChild(book);
        _rideNiva.AddChild(lap);
        _photoNivaLapBook = lap;
        _photoNivaFrontHinge = book.FindChild("FrontCoverHinge", recursive: true, owned: false) as Node3D;
        _photoNivaBookClosePose = animations.FirstOrDefault(player => player.HasAnimation("close"));
        SetPhotoNivaBookPose(book, _photoNivaBookClosedForHome ? "close" : "open");

        // The forked birch is on the left of the print on the right page.
        // Aim a little to that side, keeping the opposite edge in the frame.
        var printPoint = lap.ToLocal(insert.ToGlobal(new Vector3(-.014f, .0004f, 0f)));
        _photoNivaPrintAim = PassengerAim(PhotoNivaBookReading
            + printPoint.Rotated(Vector3.Right, Mathf.DegToRad(PhotoNivaPrintTilt)) - PhotoNivaPrintLean);
        _photoNivaSeatFov = _rideCamera?.Fov ?? 62f;

        // Keep the insert's authored paper material; the flat override hid its
        // fibers and made the open page read like a blank plastic plate.
        insert.AddChild(new MeshInstance3D
        {
            Name = "NivaForestPrint",
            Position = new(0, .00045f, 0),
            RotationDegrees = new(-90f, 0, 0),
            Mesh = new QuadMesh { Size = new(.143f, .093f) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = print,
                Roughness = 1f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
            }
        });

        _photoNivaSleeves = new PhotoBookHands.PassengerSleeves();
        var hands = PhotoBookHands.Create(_photoNivaSleeves);
        lap.AddChild(hands);
        _photoNivaSleeves.Fit(lap.Transform, RideCameraRest);
        _photoNivaHandsClosedPose = hands.FindChildren("*", nameof(AnimationPlayer), true, false)
            .OfType<AnimationPlayer>().FirstOrDefault(player => player.HasAnimation("hold_closed"));
        SetPhotoNivaBookPose(hands, _photoNivaBookClosedForHome ? "hold_closed" : "hold_open");
        foreach (var mesh in lap.FindChildren("*", nameof(GeometryInstance3D), true, false)
                     .OfType<GeometryInstance3D>())
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        if (_prologueOverlay is { } overlay)
        {
            _photoNivaControls = new HBoxContainer
            {
                Name = "NivaPassengerControls", AnchorLeft = .04f, AnchorRight = .96f,
                AnchorTop = 1f, AnchorBottom = 1f, OffsetTop = -94f, OffsetBottom = -10f,
                GrowVertical = Control.GrowDirection.Begin,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _photoNivaControls.AddThemeConstantOverride("separation", UrmanUiTheme.Space.M);
            _photoNivaPrimary = new ActionPromptUi
            {
                Name = "NivaPassengerAction", AnchorTop = 0, AnchorBottom = 0, AnchorRight = 0,
                OffsetTop = 0, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            };
            _photoNivaEvidenceCue = new Label
            {
                Name = "NivaEvidenceAction", Visible = false,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _photoNivaControls.AddChild(_photoNivaPrimary);
            _photoNivaControls.AddChild(_photoNivaEvidenceCue);
            overlay.AddChild(_photoNivaControls);
            LayoutPhotoNivaControls();
        }
    }

    private static void SetPhotoNivaBookPose(Node3D model, string clip)
    {
        foreach (var animation in model.FindChildren("*", nameof(AnimationPlayer), true, false)
                     .OfType<AnimationPlayer>())
        {
            animation.Stop();
            if (!animation.HasAnimation(clip)) continue;
            animation.Play(clip);
            animation.Seek(animation.GetAnimation(clip).Length, update: true);
            animation.Pause();
        }
    }

    private void RefreshPhotoNivaLapBook(float delta)
    {
        if (_photoNivaLapBook is not { } book || !IsInstanceValid(book)) return;
        book.Visible = !MainMenuVisible && _pauseMenu?.IsOpen != true && !_menuBusy
            && _photoNivaPlayer?.UiModalOpen == false
            && GetTree().GetFirstNodeInGroup("settings_ui") is not SettingsUi { IsOpen: true };
        // The pause menu leaves the tree running. Freeze only the moving
        // cover, leaving the manually sampled hand poses stopped.
        var paused = !book.Visible || PhotoNivaDrivePaused;
        if (_photoNivaClosingBook is { } close && IsInstanceValid(close))
        {
            if (close.IsPlaying()) close.SpeedScale = paused ? 0f : 1f;
            else if (!paused)
            {
                close.MixerApplied -= FitPhotoNivaSleeves;
                _photoNivaClosingBook = null;
                UiFoley.PlayWorld(book, book.GlobalPosition, "book_close", -11f, 4f, 1f);
            }
        }
        if (paused) return;
        var showing = ShowingPrintToMansur;
        // Keep the reading pose beneath the hand-off so the spread travels
        // straight back to the hands without dipping towards the knees first.
        var reading = !_photoNivaBookClosedForHome && _photoNivaPhotoInspected && (showing || _rideLook.Y < -20f);
        var still = _photoNivaPlayer?.ReducedMotion == true;
        // Lift the real right-hand page into the lower windscreen view before
        // the prompt. With reduced motion it is already there under the blink.
        // Only the explicit interaction below can advance to an inspection.
        var offering = _photoNivaDriving && !_photoNivaParkedGate && _photoNivaGateClock < 0f
            && !_photoNivaPhotoInspected && !_photoNivaBookClosedForHome && !_photoNivaVillageStarted
            && _photoNivaArrivalFailure is null && !_photoNivaArrivalRequested
            && (!_photoNivaKeepRiding || _photoNivaDriveElapsed < PhotoNivaPrintInviteAt + 5.5)
            && (still || _photoNivaWoke && _photoNivaVoiceStarted && _photoNivaDriveElapsed >= PhotoNivaPrintInviteAt - 1.15);
        if (_photoNivaJourneyCut >= 0f && !_photoNivaPhotoInspected && !_photoNivaArrivalRequested
            && PhotoNivaBookIsClosing && _photoNivaClosingBook is { CurrentAnimationLength: > 0 } cover)
            _photoNivaBookOffer = Mathf.Min(_photoNivaBookOffer, 1f - Mathf.SmoothStep(.48f, 1f,
                (float)(cover.CurrentAnimationPosition / cover.CurrentAnimationLength)));
        else
            _photoNivaBookOffer = Mathf.MoveToward(_photoNivaBookOffer, offering ? 1f : 0f, still ? 1f : delta);
        var lift = Mathf.SmoothStep(0f, 1f, _photoNivaBookOffer);
        var step = still ? 1f : delta * 2.8f;
        _photoNivaBookInspection = Mathf.MoveToward(_photoNivaBookInspection, reading ? 1f : 0f, step);
        _photoNivaBookShowing = Mathf.MoveToward(_photoNivaBookShowing, showing ? 1f : 0f, step);
        // Follow the actual turn, not the requested angle. Looking away with
        // the mouse or stick immediately gives the road its normal framing.
        var gazeAngle = _rideActionElapsed >= 0f ? _rideFramedLook : _rideLook;
        var focus = reading && _photoNivaPhotoShown && !showing && (!still || _rideLookManual)
            && _photoNivaDriving && !_photoNivaArrivalRequested
            && _photoNivaJourneyCut < 0f && _photoNivaGateClock < 0f
            ? 1f - Mathf.SmoothStep(4f, 32f, gazeAngle.DistanceTo(_photoNivaPrintAim)) : 0f;
        // A continuous ride can reach the gate while the print is still up.
        // Return to the seat over the last part of the stop, before the handoff.
        if (_photoNivaVillageStarted)
            focus *= Mathf.SmoothStep(0f, .65f, _photoNivaVillageLength - _photoNivaVillageDistance);
        var wasFocused = _photoNivaPrintFocus > 0f;
        _photoNivaPrintFocus = Mathf.MoveToward(_photoNivaPrintFocus, focus, step);
        var detail = Mathf.SmoothStep(0f, 1f, _photoNivaPrintFocus);
        if ((wasFocused || detail > 0f) && _rideCamera is { } camera && IsInstanceValid(camera))
        {
            camera.Fov = Mathf.Lerp(_photoNivaSeatFov, Mathf.Min(_photoNivaSeatFov, 35f), detail);
            camera.Position = RideCameraRest + PhotoNivaPrintLean * detail;
        }
        // Centre the whole spread at reading distance, keeping both hands
        // beside the print. The hand-off towards Mansur keeps its own reach.
        book.Position = PhotoNivaBookRest.Lerp(new(.52f, 1.278f, -.076f), lift)
            .Lerp(PhotoNivaBookReading, _photoNivaBookInspection)
            .Lerp(new(.29f, 1.20f, .01f), _photoNivaBookShowing);
        var tilt = Mathf.Lerp(26f * lift, Mathf.Lerp(28f, PhotoNivaPrintTilt, detail), _photoNivaBookInspection);
        book.RotationDegrees = new(tilt * (1f - _photoNivaBookShowing),
            -14f * _photoNivaBookShowing, 0);
        FitPhotoNivaSleeves();
        if (_driverGazeTarget is { } gaze && IsInstanceValid(gaze))
        {
            // Mansur checks the passenger at the sound of his breath, then
            // turns back to the road before Aidar follows his line of sight.
            var since = _photoNivaDriveElapsed - _photoNivaWokeAt;
            var glance = !still && _photoNivaDriving && _photoNivaWoke
                ? Mathf.SmoothStep(.18f, .72f, since) - Mathf.SmoothStep(1.55f, 2.3f, since) : 0f;
            // Only the spoken arrival gets this turn, never an exit retry or a settings message.
            if (!still && !_photoNivaDriving && _photoNivaFarewellToken == _prologueCaptionToken)
            {
                var farewell = 4f - (float)_rideCaptionRemaining;
                glance = .88f * (Mathf.SmoothStep(0f, .85f, farewell) - Mathf.SmoothStep(3.1f, 4f, farewell));
            }
            // The print stays up for the conversation. Check it as it is offered
            // and again when Aidar asks about the birch, watching the road between.
            var time = _photoNivaEvidenceClock;
            var print = !still && showing && _photoNivaDriving
                ? Mathf.SmoothStep(.35f, .85f, time) - Mathf.SmoothStep(1.15f, 1.65f, time)
                    + Mathf.SmoothStep(9.2f, 9.7f, time) - Mathf.SmoothStep(10.1f, 10.6f, time)
                : 0f;
            var road = new Vector3(DriverHip.X, 1.42f, -.8f);
            gaze.Position = road.Lerp(_photoNivaDriverGazeRest, glance)
                .Lerp(book.Position + Vector3.Up * .08f, .72f * print);
        }
    }

    // Sample the applied hinge, including the easing baked into the GLB.
    // The animation and the lap can move in either order within a frame.
    private void FitPhotoNivaSleeves()
    {
        if (_photoNivaLapBook is not { } book || !IsInstanceValid(book) || _photoNivaSleeves is not { } sleeves) return;
        var closure = 1f;
        if (_photoNivaClosingBook is { } close && IsInstanceValid(close) && close.IsPlaying())
        {
            closure = _photoNivaFrontHinge is { } hinge && IsInstanceValid(hinge)
                ? Mathf.Acos(Mathf.Clamp(-hinge.Basis.X.X, -1f, 1f)) / Mathf.Pi
                : (float)Math.Clamp(close.CurrentAnimationPosition / Math.Max(.001, close.CurrentAnimationLength), 0d, 1d);
        }
        sleeves.Fit(book.Transform, RideCameraRest, closure);
    }

    private bool _photoNivaRideChoiceShown;
    private double _photoNivaDreamReplyUntil = -1;
    private bool CanAnswerPhotoNivaDream => !_photoNivaPhotoInspected && !LookingAtPhotoNivaPrint
        && _photoNivaDriveElapsed < _photoNivaDreamReplyUntil;

    private string? PhotoNivaEvidenceAction
    {
        get
        {
            if (!_photoNivaWoke || !_photoNivaVoiceStarted || !PhotoNivaPrintReady
                || _photoNivaArrivalRequested || _photoNivaExitPending || _photoNivaGateClock >= 0f || PhotoNivaDialogueOpen || _photoNivaLanguageActive
                || _photoNivaJourneyCut >= 0f
                || _photoNivaArrivalFailure is not null
                || _photoNivaEvidenceClock >= 0f || _photoNivaLapBook is not { } book
                || !IsInstanceValid(book) || !book.Visible) return null;
            var canSpeak = _photoNivaDriveElapsed >= _photoNivaNextBarkReady;
            // The passenger can bring the print into view from any angle.
            if (_photoNivaBookClosedForHome) return null;
            if (CanAnswerPhotoNivaDream) return canSpeak ? "Рассказать про лес" : null;
            if (CanOfferPhotoNivaLanguage) return "Поговорить с бабаем";
            if (!_photoNivaPhotoInspected) return "Рассмотреть снимок";
            if (!_photoNivaPhotoShown) return canSpeak ? "Спросить о звонке" : null;
            if (!canSpeak) return null;
            return CanClosePhotoNivaBook ? "Закрыть книгу" : null;
        }
    }

    private bool CanOfferPhotoNivaLanguage => _rideLook.X > 25f && _rideLook.Y > -18f
        && _photoNivaDriveElapsed >= _photoNivaNextBarkReady
        && (_photoNivaPhotoShown || !_photoNivaPhotoInspected && _rideLookManual)
        && !_photoNivaVillageStarted && !_photoNivaLanguageActive && _bridge is { HasNivaLanguageResponse: false };

    private bool HandlePhotoNivaEvidenceInput(InputEvent inputEvent)
    {
        if (!_photoNivaDriving || _photoNivaSession is not { } session || !IsCurrentPhotoNivaArrival(session)
            || PhotoNivaDrivePaused || inputEvent is InputEventKey { Echo: true }
            || !inputEvent.IsActionPressed("interact") || PhotoNivaEvidenceAction is null) return false;
        _photoNivaGazeTaken = true;
        var replying = CanAnswerPhotoNivaDream;
        if (!replying && CanOfferPhotoNivaLanguage)
        {
            _photoNivaLanguageActive = true;
            _photoNivaLanguageOpenedAt = _photoNivaDriveElapsed;
            _bridge!.OpenDialogueUi(PrologueRideDialogue);
        }
        else if (!_photoNivaPhotoInspected && !replying)
        {
            _photoNivaPhotoInspected = true;
            FramePassengerAction(PhotoNivaLapGaze);
            _photoNivaNextBarkReady = Math.Max(_photoNivaBeat[1] || _photoNivaBeat[4]
                ? _photoNivaNextBarkReady : _photoNivaWakeVoiceEnds + .25, _photoNivaDriveElapsed + .6);
        }
        else if (!_photoNivaPhotoShown)
        {
            _photoNivaPhotoInspected = _photoNivaPhotoShown = true;
            _photoNivaEvidenceClock = 0f;
            if (_photoNivaPlayer?.ReducedMotion != true) FramePassengerAction(new Vector2(32f, -8f));
            StopRideRadio(.4);
            PrologueVoice.Stop();
            var answered = _bridge is { } bridge && YardMechanism.Flag(bridge.SelectWorldProps(), "prologue/coach", "answered");
            var call = answered ? "Бабай, это ты мне перезванивал?" : "Бабай, я до тебя дозвонился?";
            ShowPrologueCaption(replying ? $"Айдар: «Лес. Там в снегу телефон звонил… {call}»" : $"Айдар: «{call}»", 3.6);
            _photoNivaNextBarkReady = _photoNivaDriveElapsed + 14.6f;
        }
        else ClosePhotoNivaBookForHome();
        GetViewport().SetInputAsHandled();
        return true;
    }

    private bool CanClosePhotoNivaBook => _photoNivaBookClosePose is { } book && IsInstanceValid(book)
        && _photoNivaHandsClosedPose is { } hands && IsInstanceValid(hands);

    private bool PhotoNivaBookInUse => !_photoNivaBookClosedForHome && _photoNivaPhotoInspected && _rideLook.Y < -20f;

    private bool PhotoNivaBookIsClosing => _photoNivaClosingBook is { } animation
        && IsInstanceValid(animation) && animation.IsPlaying();

    private void ClosePhotoNivaBookForHome()
    {
        if (!CanClosePhotoNivaBook) return;
        var close = _photoNivaBookClosePose!;
        var hands = _photoNivaHandsClosedPose!;
        close.Stop(); close.Play("close");
        hands.Stop(); hands.Play("hold_closed");
        hands.Seek(hands.GetAnimation("hold_closed").Length, update: true); hands.Pause();
        _photoNivaClosingBook = close;
        close.MixerApplied += FitPhotoNivaSleeves;
        if (_photoNivaPlayer?.ReducedMotion == true)
        {
            close.Seek(close.GetAnimation("close").Length, update: true);
            close.Pause();
        }
        else close.Seek(0, update: true);
        FitPhotoNivaSleeves();
        _photoNivaBookClosedForHome = true;
        if (_photoNivaJourneyCut < 0f && !_rideLookManual) FramePassengerAction(PhotoNivaRoadGaze);
    }

    private void UpdatePhotoNivaEvidence(float delta)
    {
        if (_photoNivaEvidenceClock >= 0f)
        {
            var before = _photoNivaEvidenceClock;
            _photoNivaEvidenceClock += delta;
            if (before < 4f && _photoNivaEvidenceClock >= 4f)
                ShowPrologueCaption("Мансур бабай: «Нет, улым. Ты во сне всё „Суперорганизм“ твердил».", 3.2);
            if (before < 7.2f && _photoNivaEvidenceClock >= 7.2f)
                ShowPrologueCaption(_photoNivaBeat[1]
                    ? "Айдар: «А я вот у этой берёзы стоял. Глянь»."
                    : "Айдар: «Я?.. Мне лес снился. Вот эта самая берёза».", 3.2);
            if (before < 10.6f && _photoNivaEvidenceClock >= 10.6f)
            {
                ShowPrologueCaption("Мансур бабай: «Под ней жердь лежала. С дороги только кончик видать. А тут?»", 4.0);
                if (_bridge is { } bridge && _photoNivaSession is { } session && IsCurrentPhotoNivaArrival(session))
                    _ = RememberMansurForestClue(bridge);
            }
            if (before < PhotoNivaReturnPrintAt && _photoNivaEvidenceClock >= PhotoNivaReturnPrintAt
                && !_rideLookManual && _photoNivaPlayer?.ReducedMotion != true && !_photoNivaArrivalRequested)
                FramePassengerAction(_photoNivaPrintAim);
            if (_photoNivaEvidenceClock >= 14f) _photoNivaEvidenceClock = -1f;
        }
        if (_photoNivaEvidenceCue is not { } cue || !IsInstanceValid(cue) || _photoNivaPrimary is not { } primary) return;
        _photoNivaRideChoiceShown = false;
        var waiting = PhotoNivaWaitingAtVillage
            || _photoNivaArrivalRequested && _photoNivaStagedArrival && !_photoNivaStagedPlaced;
        var speaking = _photoNivaEvidenceClock >= 0f || _photoNivaPhotoInspected && _photoNivaDriveElapsed < _photoNivaNextBarkReady;
        var visible = _photoNivaWoke && _photoNivaVoiceStarted && !PhotoNivaDrivePaused && !PhotoNivaDialogueOpen && !_photoNivaLanguageActive
            && _photoNivaGateClock < 0f && _photoNivaJourneyCut < 0f
            && (waiting || !_photoNivaArrivalRequested && !speaking && PhotoNivaPrintReady);
        if (!visible)
        {
            primary.Hide();
            cue.Hide();
            return;
        }
        cue.Visible = waiting;
        if (waiting)
        {
            primary.Hide();
            cue.Text = "Загрузка деревни…";
            return;
        }
        var action = PhotoNivaEvidenceAction;
        var gamepad = _photoNivaPlayer?.CurrentInputDevice == "gamepad";
        // The road gets a single brief prompt. Looking down brings back the
        // photograph, and a conversation or an open inspection always wins.
        var talkingToDriver = CanAnswerPhotoNivaDream || CanOfferPhotoNivaLanguage;
        var onRoad = !_photoNivaPhotoInspected && !LookingAtPhotoNivaPrint && !talkingToDriver;
        if ((onRoad || action is null) && PhotoNivaRideChoiceDue)
        {
            _photoNivaRideChoiceShown = true;
            primary.Present(InputBindingService.ActionHint("move_forward", gamepad),
                "Проехать весь путь", ActionPromptUi.Symbol.None);
        }
        else if (action is not null && !(onRoad && _photoNivaKeepRiding))
        {
            var symbol = talkingToDriver ? ActionPromptUi.Symbol.Talk
                : !_photoNivaPhotoInspected ? ActionPromptUi.Symbol.Photo
                : !_photoNivaPhotoShown ? ActionPromptUi.Symbol.Talk : ActionPromptUi.Symbol.Album;
            primary.Present(InputBindingService.ActionHint("interact", gamepad), action, symbol);
        }
        // Remind once after opting in, then leave the windscreen clear.
        // The skip binding itself stays live for the entire ride.
        else if (_rideCaptionRemaining <= 0 && (!_photoNivaKeepRiding || _photoNivaDriveElapsed < PhotoNivaAutomaticCutAt + 2.5f))
            primary.Present(InputBindingService.ActionHint("skip_prologue", gamepad),
                "Пропустить поездку", ActionPromptUi.Symbol.None);
        else primary.Hide();
    }

    private static async Task RememberMansurForestClue(RuntimeBridge bridge)
    {
        try
        {
            if (!YardMechanism.Flag(bridge.SelectWorldProps(), MansurForestClue, "heard"))
                await bridge.DispatchWorldPropsAsync(new JsonArray(new JsonObject { ["propId"] = MansurForestClue, ["heard"] = true }));
        }
        catch (Exception e) { GD.PushWarning($"Could not keep Mansur's recollection: {e.Message}"); }
    }

    private void ReleasePhotoNivaLapBook()
    {
        if (_photoNivaPrintFocus > 0f && _rideCamera is { } camera && IsInstanceValid(camera))
        {
            camera.Fov = _photoNivaSeatFov;
            camera.Position = RideCameraRest;
        }
        _photoNivaPrintFocus = 0f;
        if (_photoNivaClosingBook is { } close && IsInstanceValid(close))
            close.MixerApplied -= FitPhotoNivaSleeves;
        if (_driverGazeTarget is { } gaze && IsInstanceValid(gaze)) gaze.Position = _photoNivaDriverGazeRest;
        if (_photoNivaLapBook is { } book && IsInstanceValid(book))
        {
            book.Visible = false;
            book.QueueFree();
        }
        _photoNivaLapBook = null;
        _photoNivaFrontHinge = null;
        _photoNivaSleeves = null;
        _photoNivaBookClosePose = _photoNivaHandsClosedPose = null;
        _photoNivaClosingBook = null;
        _photoNivaBookOffer = 0f;
        if (_photoNivaControls is { } controls && IsInstanceValid(controls)) controls.Hide();
        _photoNivaControls = null;
        _photoNivaPrimary = null;
        _photoNivaEvidenceCue = null;
        _photoNivaCueSettings = null;
        _photoNivaRideChoiceShown = false;
    }
}
