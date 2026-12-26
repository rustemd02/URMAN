using Godot;

namespace Urman.Godot;

public partial class Act1DemoRoot
{
    private bool _photoNivaKeepRiding;
    private bool _photoNivaArrivalRequested;
    private float _photoNivaLanguageOfferUntil;
    private float _photoNivaJourneyCut = -1f;
    private float _photoNivaJourneyCutDuration;
    private float _photoNivaCutFromBlack, _photoNivaCutFromBars;
    private bool _photoNivaJourneyCutPlaced;
    private bool _photoNivaJourneyShowsTitle;

    private void ResetPhotoNivaJourney()
    {
        _photoNivaKeepRiding = false;
        _photoNivaArrivalRequested = false;
        _photoNivaLanguageOfferUntil = -1f;
        _photoNivaBookRechecked = _photoNivaBookClosedForHome = false;
        _photoNivaJourneyCut = -1f;
        _photoNivaJourneyCutPlaced = false;
    }

    private void BeginPhotoNivaJourneyCut(bool requested = false)
    {
        if (!_photoNivaDriving || _photoNivaJourneyCut >= 0f || _photoNivaGateClock >= 0f
            || _photoNivaLanguageActive || !_photoNivaLanguageWrite.IsCompleted || PhotoNivaBookIsClosing) return;
        // The automatic cut can reach its deadline while the village is still
        // loading. Only a passenger request can override a later look at the book.
        if (requested)
        {
            _photoNivaArrivalRequested = true;
            _photoNivaKeepRiding = false;
        }
        if (!TryPreparePhotoNivaArrival()) return;
        _photoNivaEvidenceClock = -1f;
        _photoNivaJourneyCut = 0f;
        _rideActionElapsed = -1f;
        _photoNivaCutFromBlack = _prologueBlackout?.Color.A ?? 0f;
        _photoNivaCutFromBars = _photoNivaBars;
        _photoNivaJourneyCutPlaced = false;
        _photoNivaJourneyShowsTitle = _photoNivaTitleClock < 0f;
        _photoNivaJourneyCutDuration = _photoNivaJourneyShowsTitle ? PhotoNivaTitleSeconds + .8f : 1.3f;
        _photoNivaPrimary?.Hide();
        if (_photoNivaEvidenceCue is { } cue) cue.Visible = false;
        ShowPrologueCaption(string.Empty, .01);
        StopRideRadio(.35);
        PrologueDreamCut.Cancel();
        PrologueVoice.Stop();
    }

    private bool UpdatePhotoNivaJourney(float delta)
    {
        // Keep the offer while the passenger is looking at Mansur, including
        // the moment the village finishes loading. Looking away restores the
        // normal cut after a short grace period. Enter always remains available.
        if (_photoNivaBookRechecked && (_photoNivaLanguageOfferUntil < 0f || CanOfferPhotoNivaLanguage)
            && !_photoNivaBookClosedForHome && _photoNivaDriveElapsed >= _photoNivaNextBarkReady
            && !PhotoNivaBookInUse && _bridge is { HasNivaLanguageResponse: false })
            _photoNivaLanguageOfferUntil = _photoNivaDriveElapsed + 7f;
        if (_photoNivaJourneyCut < 0f && !_photoNivaKeepRiding && _photoNivaWoke
            && _photoNivaGateClock < 0f && !PhotoNivaDialogueOpen && !_photoNivaLanguageActive
            && _photoNivaEvidenceClock < 0f && _photoNivaDriveElapsed >= _photoNivaNextBarkReady
            && (_photoNivaArrivalRequested
                || !PhotoNivaBookInUse && _photoNivaDriveElapsed >= _photoNivaLanguageOfferUntil
                    && _photoNivaDriveElapsed >= _photoNivaWokeAt + 16f))
            BeginPhotoNivaJourneyCut();
        if (_photoNivaJourneyCut < 0f) return false;
        _photoNivaJourneyCut += delta;
        var t = _photoNivaJourneyCut;
        if (!_photoNivaJourneyCutPlaced && t >= .4f)
        {
            _photoNivaJourneyCutPlaced = true;
            // Relocate only under opaque black, to the real parked Niva's validated pose.
            if (_rideNiva is { } niva) niva.GlobalTransform = _photoNivaStopTransform;
            if (_rideCamera is { } camera) camera.Position = RideCameraRest;
            _photoNivaVillageStarted = true;
            _photoNivaApproachDistance = PhotoNivaApproachLength;
            _photoNivaVillageDistance = _photoNivaVillageLength;
            _photoNivaDriveSpeed = 0f;
            // The new sightline is established only on the fully covered
            // frame. Keep a deliberate look when arriving without a gate scene.
            if (!_rideLookManual || PhotoNivaGatePending)
                _rideLook = PhotoNivaGatePending ? PhotoNivaRoadGaze : PassengerSpeakerLook();
            ApplyPrologueRideLook();
            if (_photoNivaJourneyShowsTitle) _photoNivaTitleClock = 0f;
        }
        var fadeOutAt = _photoNivaJourneyCutDuration - .45f;
        var close = Mathf.SmoothStep(0f, .4f, t);
        var alpha = t < .4f ? Mathf.Lerp(_photoNivaCutFromBlack, 1f, close)
            : 1f - Mathf.SmoothStep(fadeOutAt, _photoNivaJourneyCutDuration, t);
        if (_prologueBlackout is { } blackout) blackout.Color = Colors.Black with { A = alpha };
        _photoNivaBars = _photoNivaCutFromBars * (1f - close);
        LayoutPhotoNivaFrame();
        if (t < _photoNivaJourneyCutDuration) return true;
        _photoNivaJourneyCut = -1f;
        if (PhotoNivaGatePending && _photoNivaDriveVisual is { } visual) BeginPhotoNivaParkedGate(visual);
        else FinishPhotoNivaDrive();
        return true;
    }

    private void PresentParkedPhotoNiva(bool speak = true)
    {
        ReleasePrologueOverlay();
        BuildPrologueOverlay(skipText: string.Empty);
        BuildPhotoNivaLapBook();
        if (speak)
            ShowPrologueCaption(_bridge is { } bridge && YardMechanism.Flag(bridge.SelectWorldProps(), MansurForestClue, "heard")
                ? "Мансур бабай: «Приехали. Покажи әби эту берёзу. Может, вспомнит»."
                : "Мансур бабай: «Книгу не забудь, улым. Әби тебя заждалась».", 4.0);
        UpdateParkedPhotoNivaCue(0f);
        UpdateRouteCue();
    }

    private void UpdateParkedPhotoNivaCue(float delta)
    {
        RefreshPhotoNivaLapBook(delta);
        var visible = !MainMenuVisible && !_menuBusy && _pauseMenu?.IsOpen != true
            && !PhotoNivaDialogueOpen && _photoNivaPlayer?.UiModalOpen == false
            && GetTree().GetFirstNodeInGroup("settings_ui") is not SettingsUi { IsOpen: true };
        if (visible && !PhotoNivaDrivePaused) TickPassengerCaption(Mathf.Clamp(delta, 0f, .1f));
        if (_prologueOverlay is { } overlay) overlay.Visible = visible;
        if (_photoNivaPrimary is { } primary && IsInstanceValid(primary))
        {
            if (!visible || _photoNivaExitPending) primary.Hide();
            else primary.Present(InputBindingService.ActionHint("interact", _photoNivaPlayer?.CurrentInputDevice == "gamepad"),
                "Выйти из Нивы", ActionPromptUi.Symbol.Door);
        }
    }
}
