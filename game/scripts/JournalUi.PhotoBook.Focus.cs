using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class JournalUi
{
    private bool _focusedPhotoInspection, _focusedPhotoBack;
    private Button? _focusedPhotoFlip;
    private Button? _focusedPhotoAlbum;
    private Button? _focusedPhotoEntry;
    private Label? _focusedPhotoFeedback;
    private readonly Dictionary<Control, bool> _focusedPhotoChrome = new();

    private void BuildFocusedPhotoActions(HFlowContainer actions)
    {
        _focusedPhotoFlip = new Button
        {
            Name = "TurnPhysicalPhoto", Text = "Перевернуть", Visible = false,
            FocusMode = Control.FocusModeEnum.All, CustomMinimumSize = new Vector2(0, 44)
        };
        actions.AddChild(_focusedPhotoFlip);
        _focusedPhotoFlip.Pressed += async () =>
        {
            if (!_focusedPhotoInspection || _bridge is not { } bridge || bridge.SessionIdentity is not { } session)
                return;
            if (_focusedPhotoBack)
            {
                OpenSelectedPhotoBookFrontReader();
                if (!_focusedPhotoBack) UiFoley.Play(_foley, "prints");
                _focusedPhotoFlip?.GrabFocus();
                return;
            }
            var photo = bridge.PhotoBookPhotos().FirstOrDefault(item => item.PhotoId == _photoBookSelectedId);
            if (photo is null) return;
            var generation = _photoBookVisibilityGeneration;
            if (_focusedPhotoFeedback is { } feedback) { feedback.Text = string.Empty; feedback.Visible = false; }
            // This is the existing authored reading command, not a second flag
            // or an automatic reward for merely opening the photograph.
            if (!photo.BackRead) await PerformPhotoBookActionAsync(readBack: true);
            if (!_focusedPhotoInspection || !ReferenceEquals(bridge.SessionIdentity, session)
                || !ReferenceEquals(_photoBookSession, session) || !_screen.Visible
                || generation != _photoBookVisibilityGeneration) return;
            var readPhoto = bridge.PhotoBookPhotos().FirstOrDefault(item => item.PhotoId == _photoBookSelectedId);
            if (readPhoto?.BackRead != true)
            {
                if (_focusedPhotoFeedback is { } failure)
                {
                    failure.Text = _photoBookActionStatus.Text;
                    failure.Visible = !string.IsNullOrWhiteSpace(failure.Text);
                }
                _focusedPhotoFlip?.GrabFocus();
                return;
            }
            OpenSelectedPhotoBookBackReader();
            if (!_focusedPhotoBack && _photoBookImageReaderBody is { } body)
            {
                // The existing text reader remains usable if a reverse-face
                // image is absent. It shows only the canonically read caption.
                body.Text = _photoBookBackText.Text;
                _photoBookImageReader?.ShowPicture(false);
                _focusedPhotoBack = true;
                RefreshFocusedPhotoInspection();
            }
            if (_focusedPhotoBack) UiFoley.Play(_foley, "prints");
            if (ShowingFamilyPrintBack && _photoBookImageReaderReturnButton is { Disabled: false, Visible: true } close)
                close.GrabFocus();
            else if (_focusedPhotoEntry is { Disabled: false, Visible: true } entry) entry.GrabFocus();
            else _focusedPhotoFlip?.GrabFocus();
        };
        _focusedPhotoEntry = new Button
        {
            Name = "EnterPhysicalPhoto", Text = "Войти в снимок", Visible = false,
            FocusMode = Control.FocusModeEnum.All, CustomMinimumSize = new Vector2(0, 44)
        };
        actions.AddChild(_focusedPhotoEntry);
        // The same guarded entry transaction owns loading, cancellation, the
        // return ticket and checkpoint. This reader only exposes its action.
        _focusedPhotoEntry.Pressed += () => _ = EnterSelectedPhotoBookAsync();
        _focusedPhotoAlbum = new Button
        {
            Name = "BrowseAlbum", Text = "К альбому", Visible = false,
            FocusMode = Control.FocusModeEnum.All, CustomMinimumSize = new Vector2(0, 44)
        };
        actions.AddChild(_focusedPhotoAlbum);
        _focusedPhotoAlbum.Pressed += () => ClosePhotoBookImageReader(returnFocus: true);
        _focusedPhotoFeedback = new Label
        {
            Name = "PhotoReadingStatus", Visible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, FocusMode = Control.FocusModeEnum.All
        };
        _photoBookImageReaderHeader!.AddChild(_focusedPhotoFeedback);
    }

    private void BeginFocusedPhotoInspection()
    {
        if (_photoBookImageReaderHeader?.Visible != true || _photoBookImageReader?.Visible != true) return;
        _focusedPhotoInspection = true;
        _fieldPrintCompare.Visible = false;
        RefreshCloseHint();
        _photoBookImageReader.ShowCanvasTooltip(false);
        RefreshFocusedPhotoInspection();
        RefitToViewport();
        if (HoldingFieldPrint) _focusedPhotoAlbum?.GrabFocus();
        else if (_photoBookSelectedId == "P-FOREST" && !CanAskAboutFirstPrint()
            && _focusedPhotoEntry is { Disabled: false, Visible: true } entry)
            entry.GrabFocus();
        else if (_focusedPhotoFlip is { Disabled: false, Visible: true } flip) flip.GrabFocus();
        else _photoBookImageReaderReturnButton?.GrabFocus();
    }

    private bool HoldingFieldPrint => _photoBookSelectedId == "P-FOREST"
        && _photoBookImageReader?.ComparingImages == true
        && _bridge is { CurrentPhotoBookVisitPhotoId: "P-FOREST", HasForestFieldPrint: true };

    private bool CanAskAboutFirstPrint() =>
        _photoBookSelectedId == "P-FOREST"
        && _bridge is { ActiveSceneId: "urman.fullgame:scene/pw-home", IsPhotoBookProjectionDeferred: false } bridge
        && bridge.IsInteractionAvailable(InitialPhotoTalkId) && InitialHomePhotoTaskPending(bridge);

    private InteractionTarget? FamilyPrintListener(RuntimeBridge bridge, string? photoId)
    {
        if (bridge.CurrentZoneId != "house_old_pc" || FindPlayer() is not { } player
            || GetTree().GetFirstNodeInGroup("act1_connected_world") is not Act1ConnectedWorld world
            || world.GetZoneInstance("house_old_pc") is not { } room
            || !Act1ConnectedWorld.InFamilyHall(room.ToLocal(player.GlobalPosition))
            || room.GetNodeOrNull<InteractionTarget>("GulsinaNpc") is not
                { IsLiveAvailable: true } target) return null;
        if (photoId == "P-FOREST")
        {
            if (target.InteractionId != InitialPhotoTalkId || !InitialHomePhotoTaskPending(bridge)) return null;
        }
        else if (photoId != "S-PHOTOGRAPHER" || target.InteractionId != WaterChainHomePresence.PhotographerAuthorId)
            return null;
        return player.WithinInteractionReach(target.GlobalPosition + Vector3.Up * .4f, .30f) ? target : null;
    }

    private bool ShowingFamilyPrintBack => _focusedPhotoBack
        && (CanAskAboutFirstPrint() || _photoBookSelectedId == "S-PHOTOGRAPHER")
        && _photoBookProjection.Any(photo => photo.PhotoId == _photoBookSelectedId && photo.BackRead);

    private void RefreshFocusedPhotoInspection()
    {
        if (!_focusedPhotoInspection) return;
        void Hide(Control control)
        {
            if (!_focusedPhotoChrome.ContainsKey(control)) _focusedPhotoChrome.Add(control, control.Visible);
            control.Visible = false;
        }
        Hide(_tabs);
        if (_book.GetNodeOrNull<Control>("Layout/Header") is { } journalHeader) Hide(journalHeader);
        foreach (var child in _photoBookPage.GetChildren())
            if (child is Control control && !ReferenceEquals(control, _photoBookImageReaderHeader)
                && !ReferenceEquals(control, _photoBookImageReaderBody)
                && !ReferenceEquals(control, _photoBookImageReader)) Hide(control);
        // The same reader still owns zoom, pan, description and focus. Its
        // document Text/Image tabs add no choice while holding this one photo.
        if (_photoBookImageReader?.GetNodeOrNull<Control>("Tabs") is { } readerTabs) Hide(readerTabs);
        var selected = _photoBookProjection.FirstOrDefault(photo => photo.PhotoId == _photoBookSelectedId);
        var askAtTable = ShowingFamilyPrintBack && _bridge is { } listenerBridge
            && FamilyPrintListener(listenerBridge, _photoBookSelectedId) is not null;
        if (_photoBookImageReaderReturnButton is { } close)
            close.Text = HoldingFieldPrint ? "Вернуться в лес"
                : !askAtTable ? "К столу" : _photoBookSelectedId == "S-PHOTOGRAPHER" ? "А стул для кого?" : "Показать әби";
        if (_photoBookImageReaderTitle is { } title && selected is not null)
            title.Text = HoldingFieldPrint ? "По обе стороны снимка"
                : selected.Title + (_focusedPhotoBack ? " · оборот" : string.Empty);
        if (_focusedPhotoFlip is { } flip)
        {
            flip.Visible = !HoldingFieldPrint && (_focusedPhotoBack || selected is { BackRead: true } or { CanReadBack: true });
            flip.Text = _focusedPhotoBack ? "Лицевая сторона" : "Перевернуть";
            flip.Disabled = _photoBookActionBusy || _notesLoadInProgress || !flip.Visible;
        }
        if (_focusedPhotoEntry is { } entry)
        {
            entry.Visible = !HoldingFieldPrint && _photoBookEnterButton.Visible;
            entry.Text = _photoBookEnterButton.Text;
            entry.Disabled = _photoBookEnterButton.Disabled || _notesLoadInProgress;
        }
        if (_focusedPhotoAlbum is { } album) album.Visible = true;
        if (_focusedPhotoFeedback is { } status)
        {
            // This view hides the album's objective. Keep the location hint
            // when the entry action is unavailable away from its anchor.
            status.Text = selected is { PhotoId: "S-PHOTOGRAPHER", BackRead: false, CanReadBack: true }
                && !_photoBookActionBusy && string.IsNullOrEmpty(_photoBookActionStatus.Text)
                ? "«Бери, улым. Там сзади посмотри, кто снимал»"
                : !askAtTable && !_photoBookActionBusy && _photoBookEnterButton.Disabled
                && !string.IsNullOrWhiteSpace(_photoBookEntryHint.Text)
                && selected is not { BackRead: false, CanReadBack: true }
                ? _photoBookEntryHint.Text : _photoBookActionStatus.Text;
            status.Visible = !string.IsNullOrWhiteSpace(status.Text);
        }
    }

    private void EndFocusedPhotoInspection()
    {
        if (!_focusedPhotoInspection) return;
        _focusedPhotoInspection = _focusedPhotoBack = false;
        ApplyJournalBacking();
        _photoBookImageReader?.ShowCanvasTooltip(true);
        foreach (var (control, visible) in _focusedPhotoChrome)
            if (GodotObject.IsInstanceValid(control)) control.Visible = visible;
        _focusedPhotoChrome.Clear();
        if (_focusedPhotoFlip is { } flip) flip.Visible = false;
        if (_focusedPhotoAlbum is { } album) album.Visible = false;
        if (_focusedPhotoEntry is { } entry) entry.Visible = false;
        if (_focusedPhotoFeedback is { } status) { status.Visible = false; status.Text = string.Empty; }
        if (_photoBookImageReaderReturnButton is { } close) close.Text = "К альбому";
        RefitToViewport();
    }

    private bool RefitFocusedPhotoInspection(Vector2 viewport)
    {
        if (!_focusedPhotoInspection) return false;
        // A warm, borderless backing while holding the print. Restore the
        // ordinary notebook sheet on exit and retain its high contrast theme.
        if (_accessibility.HighContrast) _book.RemoveThemeStyleboxOverride("panel");
        else _book.AddThemeStyleboxOverride("panel",
            UrmanUiTheme.PlateBox(UrmanUiTheme.NotebookCover.Darkened(.62f) with { A = .96f },
                marginX: UrmanUiTheme.Space.Xl, marginY: UrmanUiTheme.Space.M));
        var size = new Vector2(Mathf.Max(1, viewport.X - 32), Mathf.Max(1, viewport.Y - 24));
        _book.SetAnchorsPreset(Control.LayoutPreset.Center);
        _book.OffsetLeft = -size.X * .5f;
        _book.OffsetRight = size.X * .5f;
        _book.OffsetTop = -size.Y * .5f;
        _book.OffsetBottom = size.Y * .5f;
        _book.PivotOffset = size * .5f;
        return true;
    }
}
