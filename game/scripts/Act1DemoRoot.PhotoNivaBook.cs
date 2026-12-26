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
    private bool _photoNivaBookRechecked, _photoNivaBookClosedForHome;
    private bool _photoNivaPhotoInspected, _photoNivaPhotoShown;
    private float _photoNivaBookInspection, _photoNivaBookShowing;
    private float _photoNivaEvidenceClock = -1f;
    private Vector3 _photoNivaDriverGazeRest;
    private Label? _photoNivaEvidenceCue;
    private static readonly Vector3 PhotoNivaBookRest = new(.52f, 1.01f, -.055f);

    private void BuildPhotoNivaLapBook()
    {
        ReleasePhotoNivaLapBook();
        const string bookPath = "res://assets/models/photoworlds/family-book-v1.glb";
        const string printPath = "res://assets/textures/photobook/p-forest-front-v2.png";
        if (_rideNiva is null || ResourceLoader.Load<PackedScene>(bookPath) is not { } bookScene
            || ResourceLoader.Load<Texture2D>(printPath) is not { } print) return;

        var book = bookScene.Instantiate<Node3D>();
        var insert = book.FindChildren("AlbumInsert", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().FirstOrDefault();
        var animations = book.FindChildren("*", nameof(AnimationPlayer), true, false)
            .OfType<AnimationPlayer>().ToArray();
        if (insert is null || !animations.Any(player => player.HasAnimation("open")))
        {
            book.Free();
            return;
        }

        // Car space, not camera space: the open volume stays on the passenger's
        // lap when he looks up. This instance grants no book or photo progress.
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

        // Match the existing 150 x 100 mm AlbumInsert. Its top is local
        // Y=0.000325; the print stays below the four physical corner pockets.
        insert.AddChild(new MeshInstance3D
        {
            Name = "NivaForestPrint",
            Position = new(0, .00040f, 0),
            RotationDegrees = new(-90f, 0, 0),
            Mesh = new QuadMesh { Size = new(.1494f, .0994f) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = print,
                Roughness = 1f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps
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
            _photoNivaEvidenceCue = new Label
            {
                Name = "NivaEvidenceAction", Visible = false,
                Theme = UrmanUiTheme.For(_photoNivaPlayer?.Accessibility ?? AccessibilitySettingsSnapshot.Default),
                AnchorLeft = .5f, AnchorRight = .5f, AnchorTop = 1f, AnchorBottom = 1f,
                OffsetLeft = -420, OffsetRight = 420, OffsetTop = -202, OffsetBottom = -160,
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _photoNivaEvidenceCue.AddThemeFontSizeOverride("font_size", (int)(24 * (_photoNivaPlayer?.Accessibility.TextScale ?? 1f)));
            _photoNivaEvidenceCue.AddThemeColorOverride("font_outline_color", Colors.Black);
            _photoNivaEvidenceCue.AddThemeConstantOverride("outline_size", 6);
            overlay.AddChild(_photoNivaEvidenceCue);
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
        if (_photoNivaClosingBook is { } close && IsInstanceValid(close) && close.IsPlaying())
            close.SpeedScale = paused ? 0f : 1f;
        if (paused) return;
        var showing = _photoNivaEvidenceClock >= 0f;
        var reading = !showing && !_photoNivaBookClosedForHome && _photoNivaPhotoInspected && _rideLook.Y < -20f;
        var step = delta * (_photoNivaPlayer?.ReducedMotion == true ? 8f : 2.8f);
        _photoNivaBookInspection = Mathf.MoveToward(_photoNivaBookInspection, reading ? 1f : 0f, step);
        _photoNivaBookShowing = Mathf.MoveToward(_photoNivaBookShowing, showing ? 1f : 0f, step);
        // Centre the whole spread at reading distance, keeping both hands
        // beside the print. The hand-off towards Mansur keeps its own reach.
        book.Position = PhotoNivaBookRest.Lerp(new(.515f, 1.26f, .04f), _photoNivaBookInspection)
            .Lerp(new(.29f, 1.20f, .01f), _photoNivaBookShowing);
        book.RotationDegrees = new(0, -14f * _photoNivaBookShowing, 0);
        FitPhotoNivaSleeves();
        if (_driverGazeTarget is { } gaze && IsInstanceValid(gaze))
        {
            // Mansur checks the passenger at the sound of his breath, then
            // turns back to the road before Aidar follows his line of sight.
            var since = _photoNivaDriveElapsed - _photoNivaWokeAt;
            var glance = _photoNivaDriving && _photoNivaWoke
                ? Mathf.SmoothStep(.18f, .72f, since) - Mathf.SmoothStep(1.55f, 2.3f, since) : 0f;
            var road = new Vector3(DriverHip.X, 1.42f, -.8f);
            gaze.Position = road.Lerp(_photoNivaDriverGazeRest, glance)
                .Lerp(book.Position + Vector3.Up * .08f, _photoNivaBookShowing);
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

    private (string? Action, string Use, string Stay, string Skip, bool Waiting, bool Offer)? _photoNivaCueState;

    private string? PhotoNivaEvidenceAction
    {
        get
        {
            if (!_photoNivaWoke || !_photoNivaVoiceStarted || _photoNivaGateClock >= 0f || PhotoNivaDialogueOpen
                || _photoNivaJourneyCut >= 0f
                || _photoNivaArrivalFailure is not null
                || _photoNivaEvidenceClock >= 0f || _photoNivaLapBook is not { } book
                || !IsInstanceValid(book) || !book.Visible) return null;
            var canSpeak = _photoNivaDriveElapsed >= _photoNivaNextBarkReady;
            // The passenger can bring the print into view from any angle.
            if (_photoNivaBookClosedForHome) return null;
            if (!_photoNivaPhotoInspected) return "Рассмотреть снимок";
            if (!_photoNivaPhotoShown) return canSpeak ? "Спросить бабая о звонке" : null;
            if (!canSpeak) return null;
            if (!_photoNivaBookRechecked) return "Снова рассмотреть край снимка";
            if (CanOfferPhotoNivaLanguage) return "Выбрать язык разговора с бабаем";
            return CanClosePhotoNivaBook ? "Закрыть книгу и спросить әби дома" : null;
        }
    }

    private bool CanOfferPhotoNivaLanguage => _rideLook.X > 25f && _rideLook.Y > -18f
        && !_photoNivaVillageStarted && !_photoNivaLanguageActive && _bridge is { HasNivaLanguageResponse: false };

    private bool HandlePhotoNivaEvidenceInput(InputEvent inputEvent)
    {
        if (!_photoNivaDriving || _photoNivaSession is not { } session || !IsCurrentPhotoNivaArrival(session)
            || PhotoNivaDrivePaused || inputEvent is InputEventKey { Echo: true }
            || !inputEvent.IsActionPressed("interact") || PhotoNivaEvidenceAction is null) return false;
        _photoNivaGazeTaken = true;
        if (!_photoNivaPhotoInspected)
        {
            _photoNivaPhotoInspected = true;
            FramePassengerAction(PhotoNivaLapGaze);
            _photoNivaNextBarkReady = Math.Max(_photoNivaWakeVoiceEnds + .25, _photoNivaDriveElapsed + .6);
        }
        else if (!_photoNivaPhotoShown)
        {
            _photoNivaPhotoShown = true;
            _photoNivaEvidenceClock = 0f;
            FramePassengerAction(new Vector2(32f, -8f));
            StopRideRadio(.4);
            PrologueVoice.Stop();
            var answered = _bridge is { } bridge && YardMechanism.Flag(bridge.SelectWorldProps(), "prologue/coach", "answered");
            ShowPrologueCaption(answered
                ? "Айдар: «Бабай, это ты мне перезвонил? Там же сети нет»."
                : "Айдар: «Бабай, ты мой звонок слышал?»", 3.2);
            _photoNivaNextBarkReady = _photoNivaDriveElapsed + 14.2f;
        }
        else if (!_photoNivaBookRechecked)
        {
            // Babai's question leaves the actual print in Aidar's hands. No
            // answer or knowledge is granted for simply pressing this button.
            _photoNivaBookRechecked = true;
            FramePassengerAction(PhotoNivaLapGaze);
            _photoNivaNextBarkReady = _photoNivaDriveElapsed + .6f;
        }
        else if (CanOfferPhotoNivaLanguage)
        {
            _photoNivaLanguageActive = true;
            _photoNivaLanguageOpenedAt = _photoNivaDriveElapsed;
            _bridge!.OpenDialogueUi(PrologueRideDialogue);
        }
        else ClosePhotoNivaBookForHome();
        GetViewport().SetInputAsHandled();
        return true;
    }

    private bool CanClosePhotoNivaBook => _photoNivaBookClosePose is { } book && IsInstanceValid(book)
        && _photoNivaHandsClosedPose is { } hands && IsInstanceValid(hands);

    private bool PhotoNivaBookInUse => !_photoNivaBookClosedForHome && _photoNivaPhotoInspected
        && (_photoNivaPhotoShown && !_photoNivaBookRechecked || _rideLook.Y < -20f);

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
        _photoNivaKeepRiding = false;
        _photoNivaArrivalRequested = true;
    }

    private void UpdatePhotoNivaEvidence(float delta)
    {
        if (_photoNivaEvidenceClock >= 0f)
        {
            var before = _photoNivaEvidenceClock;
            _photoNivaEvidenceClock += delta;
            if (before < 4f && _photoNivaEvidenceClock >= 4f)
                ShowPrologueCaption("Мансур бабай: «Нет, улым. Суперорганизм твоим голосом звонил».", 3.2);
            if (before < 7.2f && _photoNivaEvidenceClock >= 7.2f)
                ShowPrologueCaption("Айдар: «Я эту берёзу во сне видел. Помнишь её?»", 3.2);
            if (before < 10.6f && _photoNivaEvidenceClock >= 10.6f)
            {
                ShowPrologueCaption("Мансур бабай: «Под ней жердь лежала. С дороги только конец видно. А на снимке?»", 4.0);
                if (_bridge is { } bridge && _photoNivaSession is { } session && IsCurrentPhotoNivaArrival(session))
                    _ = RememberMansurForestClue(bridge);
            }
            if (_photoNivaEvidenceClock >= 14f) _photoNivaEvidenceClock = -1f;
        }
        if (_photoNivaEvidenceCue is not { } cue || !IsInstanceValid(cue)) return;
        // After the waking line, let the passenger discover the choices while
        // still looking at the road. Staying on the road clears the invitation.
        var lookingAtBook = _rideLook.Y < -20f && Mathf.Abs(_rideLook.X) < 33f;
        var invite = !_photoNivaKeepRiding && !_photoNivaArrivalRequested
            && _photoNivaDriveElapsed >= _photoNivaWokeAt + PhotoNivaGazeDelay
            && _photoNivaDriveElapsed >= _photoNivaWakeVoiceEnds;
        cue.Visible = _photoNivaWoke && _photoNivaVoiceStarted && !PhotoNivaDrivePaused && !PhotoNivaDialogueOpen
            && _photoNivaGateClock < 0f && _photoNivaJourneyCut < 0f
            && (invite || _photoNivaPhotoInspected || lookingAtBook || PhotoNivaWaitingAtVillage);
        if (!cue.Visible) return;
        var action = PhotoNivaEvidenceAction;
        var gamepad = _photoNivaPlayer?.CurrentInputDevice == "gamepad";
        var use = InputBindingService.ActionHint("interact", gamepad);
        var stay = _photoNivaKeepRiding ? string.Empty : InputBindingService.ActionHint("move_forward", gamepad);
        var skip = InputBindingService.ActionHint("skip_prologue", gamepad);
        var waiting = PhotoNivaWaitingAtVillage;
        var offer = _photoNivaBookRechecked && !_photoNivaBookClosedForHome && !_photoNivaVillageStarted
            && !CanOfferPhotoNivaLanguage && !_photoNivaLanguageActive && _bridge is { HasNivaLanguageResponse: false };
        var state = (action, use, stay, skip, waiting, offer);
        if (_photoNivaCueState == state) return;
        _photoNivaCueState = state;
        cue.Text = (waiting ? "Деревня ещё загружается.\n" : string.Empty)
            + (offer ? "Посмотрите на бабая, чтобы выбрать язык разговора.\n" : string.Empty)
            + (action is null ? string.Empty : use + " — " + action + "\n")
            + (stay.Length == 0 ? string.Empty : stay + " — Остаться в поездке · ")
            + skip + " — Доехать до дома";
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
        _photoNivaCueState = null;
    }
}
