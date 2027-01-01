using Godot;

namespace Urman.Godot;

public partial class Act1DemoRoot
{
    private bool _photoNivaKeepRiding;
    private float PhotoNivaAutomaticCutAt => _photoNivaWokeAt + 16f;
    private bool PhotoNivaRideChoiceDue => !_photoNivaKeepRiding && !_photoNivaArrivalRequested
        && !_photoNivaVillageStarted && !_photoNivaLanguageActive && _rideCaptionRemaining <= 0
        && _photoNivaDriveElapsed >= _photoNivaNextBarkReady && _photoNivaDriveElapsed >= _photoNivaLanguageOfferUntil
        && PhotoNivaAutomaticCutAt - _photoNivaDriveElapsed is > 0f and <= 3.5f;
    private bool PhotoNivaCutDue => _photoNivaJourneyCut < 0f && !_photoNivaKeepRiding && _photoNivaWoke
        && _photoNivaGateClock < 0f && !PhotoNivaDialogueOpen && !_photoNivaLanguageActive
        && (_photoNivaArrivalRequested
            || _photoNivaEvidenceClock < 0f && _photoNivaDriveElapsed >= _photoNivaNextBarkReady
                && (_photoNivaPhotoInspected || _photoNivaDriveElapsed >= _photoNivaDreamReplyUntil)
                && !_photoNivaVillageStarted && !PhotoNivaBookInUse && _photoNivaDriveElapsed >= _photoNivaLanguageOfferUntil
                && _photoNivaDriveElapsed >= PhotoNivaAutomaticCutAt);
    internal bool WaitingForArrival(object session) => ReferenceEquals(session, _photoNivaSession)
        && _photoNivaDriving && _photoNivaStagedArrival && !_photoNivaStagedPlaced
        && !PhotoNivaBookIsClosing && (PhotoNivaCutDue || PhotoNivaWaitingAtVillage);
    private bool _photoNivaArrivalRequested;
    private float _photoNivaLanguageOfferUntil;
    private float _photoNivaJourneyCut = -1f;
    private float _photoNivaJourneyCutDuration;
    private float _photoNivaCutFromBlack, _photoNivaCutFromBars;
    private bool _photoNivaJourneyCutPlaced;
    private bool _photoNivaJourneyShowsTitle;
    private bool _photoNivaRollIn;

    private void ResetPhotoNivaJourney()
    {
        _photoNivaKeepRiding = false;
        _photoNivaArrivalRequested = false;
        _photoNivaLanguageOfferUntil = -1f;
        _photoNivaBookClosedForHome = false;
        _photoNivaJourneyCut = -1f;
        _photoNivaJourneyCutPlaced = false;
        _photoNivaRollIn = false;
    }

    private void BeginPhotoNivaJourneyCut(bool requested = false)
    {
        if (!_photoNivaDriving || _photoNivaGateClock >= 0f
            || _photoNivaLanguageActive || !_photoNivaLanguageWrite.IsCompleted) return;
        if (_photoNivaJourneyCut >= 0f && (!requested || !_photoNivaJourneyShowsTitle)) return;
        // The automatic cut can reach its deadline while the village is still
        // loading. Only a passenger request can override a later look at the book.
        if (requested)
        {
            _photoNivaArrivalRequested = true;
            _photoNivaKeepRiding = false;
        }
        if ((_photoNivaJourneyCut < 0f && PhotoNivaBookIsClosing) || !TryPreparePhotoNivaArrival()) return;
        if (_photoNivaJourneyCut >= 0f) _photoNivaTitleClock = -1f;
        _photoNivaEvidenceClock = -1f;
        _photoNivaJourneyCut = 0f;
        _rideActionElapsed = -1f;
        _photoNivaCutFromBlack = _prologueBlackout?.Color.A ?? 0f;
        _photoNivaCutFromBars = _photoNivaBars;
        _photoNivaJourneyCutPlaced = false;
        _photoNivaJourneyShowsTitle = !_photoNivaArrivalRequested && _photoNivaTitleClock < 0f;
        // The short ride has committed to the cut. Let the cover settle while
        // the road still moves, without counting an inspection or a hand-off.
        if (!_photoNivaArrivalRequested && !_photoNivaPhotoInspected && !_photoNivaBookClosedForHome
            && _photoNivaBookOffer > 0f && !PhotoNivaGatePending && _photoNivaPlayer?.ReducedMotion != true)
            ClosePhotoNivaBookForHome();
        // Only the short ride needs an establishing shot. Never roll back
        // down a street the passenger has already travelled.
        var stop = _photoNivaStopTransform.Origin;
        var end = _photoNivaVillagePath[^1];
        _photoNivaRollIn = _photoNivaJourneyShowsTitle && !_photoNivaVillageStarted && !PhotoNivaGatePending
            && _photoNivaPlayer?.ReducedMotion != true
            && new Vector2(stop.X - end.X, stop.Z - end.Z).LengthSquared() < .04f;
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
        // Both the full drive and the short roll-in traverse this straight.
        // A cut straight to the parked pose never supplies a moving axle.
        if (VillageSeason.Winter && _photoNivaVillageStarted && _parkedNivaForRide is { } parked
            && _rideNiva is { } ride && PhotoNivaOnce(8,
                _photoNivaVillageLength - _photoNivaVillageDistance is > 0f and <= VehicleSnowTracks.ArrivalMetres))
            parked.GetNodeOrNull<VehicleSnowTracks>("VehicleVisual/VehicleSnowTracks")?.FollowArrival(ride);

        // Keep the offer while the passenger is looking at Mansur, including
        // the moment the village finishes loading. Looking away restores the
        // normal cut after a short grace period. Enter always remains available.
        if (CanOfferPhotoNivaLanguage && !_photoNivaBookClosedForHome && _photoNivaEvidenceClock < 0f)
            _photoNivaLanguageOfferUntil = _photoNivaDriveElapsed + 1.5f;
        if (PhotoNivaCutDue) BeginPhotoNivaJourneyCut();
        if (_photoNivaJourneyCut < 0f || (!_photoNivaArrivalRequested && PhotoNivaBookIsClosing)) return false;
        _photoNivaJourneyCut += delta;
        var t = _photoNivaJourneyCut;
        var placing = !_photoNivaJourneyCutPlaced && t >= .4f;
        if (placing)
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
                _rideLook = PhotoNivaGatePending || _photoNivaRollIn ? PhotoNivaRoadGaze : PassengerSpeakerLook();
            ApplyPrologueRideLook();
            if (_photoNivaJourneyShowsTitle) _photoNivaTitleClock = 0f;
        }
        if (_photoNivaRollIn && _photoNivaJourneyCutPlaced)
        {
            // Four metres of the authored final straight, braking from 2 m/s.
            var brake = 1f - Mathf.Clamp((t - .4f) / 4f, 0f, 1f);
            _photoNivaVillageDistance = _photoNivaVillageLength - 4f * brake * brake;
            _photoNivaDriveSpeed = 2f * brake;
            PlacePhotoNivaOnStreet(delta, placing);
            UpdateRideLook(false, delta);
            if (!_rideLookManual)
            {
                _rideLook = PhotoNivaRoadGaze.Lerp(PassengerSpeakerLook(),
                    Mathf.SmoothStep(3.92f, _photoNivaJourneyCutDuration, t));
                ApplyPrologueRideLook();
            }
        }
        // The drive tick supplies running=true every frame. Keep the engine off
        // once parked, even if a skip restarts the cut, so its queued fade can play.
        if (!PhotoNivaGatePending && _photoNivaVillageStarted && _photoNivaDriveSpeed == 0f)
            SetPassengerNivaDrive(_photoNivaDriveVisual, 0f, running: false, audio: _photoNivaDriveAudio);
        var fadeOutAt = _photoNivaRollIn ? .55f : _photoNivaJourneyCutDuration - .45f;
        var close = Mathf.SmoothStep(0f, .4f, t);
        var alpha = t < .4f ? Mathf.Lerp(_photoNivaCutFromBlack, 1f, close)
            : 1f - Mathf.SmoothStep(fadeOutAt, _photoNivaRollIn ? 1.65f : _photoNivaJourneyCutDuration, t);
        if (_prologueBlackout is { } blackout) blackout.Color = Colors.Black with { A = alpha };
        _photoNivaBars = _photoNivaCutFromBars * (1f - (_photoNivaRollIn ? Mathf.SmoothStep(3.85f, 5.3f, t) : close));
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
