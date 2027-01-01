using Godot;

namespace Urman.Godot;

public partial class JournalUi
{
    private Button _photoBookInspectFrontButton = null!;
    private VBoxContainer? _photoBookImageReaderHeader;
    private Label? _photoBookImageReaderTitle;
    private Button? _photoBookImageReaderReturnButton;
    private RichTextLabel? _photoBookImageReaderBody;
    private DocumentImageReader? _photoBookImageReader;
    private Button? _photoBookImageReaderLaunchButton;
    private Button _fieldPrintCompare = null!;

    private void BindPhotoBookPreview(TextureRect preview, Button inspect, Action open)
    {
        inspect.Pressed += open;
        // Keep the button as the single keyboard/gamepad stop. Wheel and
        // trackpad gestures must still reach the surrounding scroll view.
        preview.MouseFilter = Control.MouseFilterEnum.Pass;
        Vector2? press = null;
        void ClearPointer()
        {
            press = null;
            preview.MouseDefaultCursorShape = Control.CursorShape.Arrow;
        }
        preview.MouseExited += ClearPointer;
        preview.VisibilityChanged += ClearPointer;
        inspect.VisibilityChanged += ClearPointer;
        preview.GuiInput += input =>
        {
            if (input is not InputEventMouse mouse || _photoBookActionBusy || _photoBookRefreshing
                || _notesLoadInProgress || _photoBookReturnSession is not null || _focusedPhotoInspection
                || IsReadingAlbumImage || inspect.Disabled || !inspect.IsVisibleInTree()
                || !preview.IsVisibleInTree() || preview.Texture is not { } texture)
            {
                ClearPointer();
                return;
            }

            // Both previews use KeepAspectCentered. The margins belong to the page.
            var size = texture.GetSize();
            if (size.X <= 0f || size.Y <= 0f) return;
            size *= Mathf.Min(preview.Size.X / size.X, preview.Size.Y / size.Y);
            if (!new Rect2((preview.Size - size) * .5f, size).HasPoint(mouse.Position)
                || !_photoBookFrontCard.GetGlobalRect().HasPoint(preview.GetGlobalTransform() * mouse.Position))
            {
                ClearPointer();
                return;
            }
            preview.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
            if (press is { } start && start.DistanceSquaredTo(mouse.Position) > 64f) press = null;
            if (mouse is not InputEventMouseButton click) return;
            if (click.ButtonIndex != MouseButton.Left)
            {
                press = null;
                return;
            }
            if (click.Pressed) press = click.Position;
            if (press is null) return;
            preview.AcceptEvent();
            if (click.Pressed) return;
            press = null;
            open();
        };
    }

    private void BuildPhotoBookImageReader()
    {
        _photoBookImageReaderHeader = new VBoxContainer
        {
            Name = "PhotoFrontImageReaderHeader",
            Visible = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _photoBookImageReaderTitle = new Label
        {
            Name = "PhotoTitleAndOrigin",
            ThemeTypeVariation = UrmanUiTheme.Heading,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _photoBookImageReaderTitle.AddThemeFontSizeOverride("font_size", 34);
        _photoBookImageReaderHeader.AddChild(_photoBookImageReaderTitle);
        _photoBookImageReaderReturnButton = new Button
        {
            Name = "ReturnToPhotoAlbum",
            Text = "К альбому",
            FocusMode = Control.FocusModeEnum.All
        };
        var actions = new HFlowContainer
        {
            Name = "PhotoReaderActions", Alignment = FlowContainer.AlignmentMode.Center
        };
        actions.AddThemeConstantOverride("h_separation", UrmanUiTheme.Space.L);
        _photoBookImageReaderHeader.AddChild(actions);
        actions.AddChild(_photoBookImageReaderReturnButton);
        _photoBookImageReaderReturnButton.Pressed += async () =>
        {
            if (!_focusedPhotoInspection) { ClosePhotoBookImageReader(returnFocus: true); return; }
            var photoId = _photoBookSelectedId;
            if (!ShowingFamilyPrintBack || _bridge is not { SessionIdentity: { } session } bridge
                || FamilyPrintListener(bridge, photoId) is not { } listener) { Close(); return; }
            if (await CloseAsync(session, _photoBookVisibilityGeneration)
                && ReferenceEquals(session, bridge.SessionIdentity)
                && ReferenceEquals(listener, FamilyPrintListener(bridge, photoId))) listener.Interact();
        };
        _fieldPrintCompare = new Button { Name = "CompareFieldPrint", Visible = false };
        actions.AddChild(_fieldPrintCompare);
        _fieldPrintCompare.Pressed += () =>
        {
            if (_photoBookActionBusy || _notesLoadInProgress || !_fieldPrintCompare.IsVisibleInTree()
                || _photoBookSelectedId is not ("P-FOREST" or "P-COMMON")) return;
            var source = _photoBookImageReaderLaunchButton;
            OpenPhotoFrontReader(_photoBookImageReader?.ComparingImages != true);
            _photoBookImageReaderLaunchButton = source;
            if (_fieldPrintCompare.IsVisibleInTree()) _fieldPrintCompare.GrabFocus();
        };
        BuildFocusedPhotoActions(actions);
        foreach (var action in actions.GetChildren().OfType<Button>())
        {
            action.ThemeTypeVariation = UrmanUiTheme.ChoiceButton;
            action.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
            action.CustomMinimumSize = new Vector2(0, 44);
            action.AddThemeFontOverride("font", UrmanUiTheme.BodyBoldFont);
            action.AddThemeFontSizeOverride("font_size", 25);
            action.AddThemeColorOverride("font_color", new Color("f5e8ce"));
        }
        _photoBookImageReaderHeader.AddChild(new Control
        {
            CustomMinimumSize = new Vector2(0, 4), MouseFilter = Control.MouseFilterEnum.Ignore
        });
        _photoBookPage.AddChild(_photoBookImageReaderHeader);

        _photoBookImageReaderBody = new RichTextLabel
        {
            Name = "PhotoFrontImageReaderText",
            Visible = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            ScrollActive = true,
            FocusMode = Control.FocusModeEnum.All
        };
        _photoBookPage.AddChild(_photoBookImageReaderBody);
        _photoBookImageReader = DocumentImageReader.Attach(_photoBookImageReaderBody);
        _photoBookImageReader.Name = "PhotoFrontImageReader";
        _photoBookImageReader.UseFamilyPhotoLayout();
    }

    private void RefreshPhotoBookImageReaderAction(RuntimeBridge.PhotoBookPhoto photo)
    {
        if (_photoBookInspectFrontButton is { } frontButton
            && GodotObject.IsInstanceValid(frontButton))
        {
            var path = PhotoBookFrontImageResourcePath(photo.PhotoId);
            var available = path is not null && PhotoBookFrontTexture(_bridge, photo.PhotoId) is not null;
            frontButton.Visible = available;
            frontButton.Disabled = !available;
            frontButton.Text = photo.PhotoId switch
            {
                "S-BANK" when _bridge is { } owner && CanCompareBankPlan(owner) => "Сверить со сваями",
                "P-COMMON" when available && _bridge?.DevelopCommonHillPrint() is not null => "Сравнить с моим",
                _ => "Рассмотреть"
            };
        }

        if (_photoBookInspectBackButton is { } backButton
            && GodotObject.IsInstanceValid(backButton))
        {
            var available = false;
            if (!_notesLoadInProgress
                && _bridge is { } bridge && GodotObject.IsInstanceValid(bridge)
                && !bridge.IsQueuedForDeletion() && bridge.IsPhotoWorldsCampaign
                && bridge.SessionIdentity is { } session
                && ReferenceEquals(_photoBookSession, session)
                && StringComparer.Ordinal.Equals(_photoBookSelectedId, photo.PhotoId))
            {
                var currentPhoto = bridge.PhotoBookPhotos()
                    .FirstOrDefault(candidate => candidate.PhotoId == photo.PhotoId);
                available = PhotoBookBackTexture(currentPhoto) is not null;
            }
            backButton.Visible = available;
            backButton.Disabled = !available;
        }
    }

    private static bool CanCompareBankPlan(RuntimeBridge bridge) =>
        bridge.CanInspectReceivedPhotoBook && !HasConfirmedBankEvidence(bridge)
        && bridge.IsInteractionAvailable(PhotoBankApproachPresence.VerifyBankInteractionId)
        && bridge.CanPhysicallyUseInteraction(PhotoBankApproachPresence.VerifyBankInteractionId);

    private async void InspectAlbumPrint()
    {
        if (_photoBookActionBusy || _notesLoadInProgress || !_photoBookInspectFrontButton.IsVisibleInTree()
            || _bridge is not { } bridge || bridge.SessionIdentity is not { } session
            || !IsCurrentPhotoBookOperation(bridge, session)) return;
        if (_photoBookSelectedId != "S-BANK" || !CanCompareBankPlan(bridge))
        {
            OpenSelectedPhotoBookFrontReader();
            return;
        }

        var generation = _photoBookVisibilityGeneration;
        _photoBookActionBusy = true;
        try
        {
            var matched = await bridge.DispatchInteractionAsync(PhotoBankApproachPresence.VerifyBankInteractionId);
            if (!IsCurrentPhotoBookOperation(bridge, session) || generation != _photoBookVisibilityGeneration
                || _photoBookSelectedId != "S-BANK" || !_screen.Visible || _tabs.CurrentTab != PhotoBookTabIndex) return;
            RefreshPhotoBookPage();
            if (matched) OpenSelectedPhotoBookFrontReader();
            else _photoBookActionStatus.Text = "Не удалось сверить схему. Попробуйте ещё раз.";
        }
        catch (Exception error) { GD.PushWarning("Album bank comparison failed: " + error.Message); }
        finally
        {
            _photoBookActionBusy = false;
            if (IsCurrentPhotoBookOperation(bridge, session)) RefreshPhotoBookActionButtons();
        }
    }

    private void OpenSelectedPhotoBookFrontReader() =>
        OpenPhotoFrontReader(_photoBookSelectedId == "P-COMMON" || _bridge?.CurrentPhotoBookVisitPhotoId == "P-FOREST");

    private void OpenPhotoFrontReader(bool compareField)
    {
        if (!_screen.Visible || !_photoBookPage.Visible || _tabs.CurrentTab != PhotoBookTabIndex
            || _photoBookSelectedId is not { } selectedId
            || _bridge is not { } bridge
            || !ReferenceEquals(_photoBookSession, bridge.SessionIdentity)
            || _photoBookImageReader is not { } reader
            || _photoBookImageReaderBody is not { } body
            || _photoBookImageReaderHeader is not { } header)
            return;

        var photo = bridge.PhotoBookPhotos()
            .FirstOrDefault(candidate => candidate.PhotoId == selectedId);
        var path = photo is null ? null : PhotoBookFrontImageResourcePath(photo.PhotoId);
        if (photo is null || path is null || PhotoBookFrontTexture(bridge, photo.PhotoId) is not { } front)
        {
            if (photo is not null) RefreshPhotoBookImageReaderAction(photo);
            return;
        }

        CloseBookInspection();
        var displayTitle = PhotoBookDisplayTitle(photo);
        var description = string.IsNullOrWhiteSpace(photo.FrontBrief) ? displayTitle : _photoBookFrontBrief.Text;
        if (!string.IsNullOrWhiteSpace(photo.OriginLabel)) description += "\n\n" + photo.OriginLabel;
        body.Text = displayTitle + "\n\n" + description;
        if (_photoBookImageReaderTitle is { } titleLabel) titleLabel.Text = displayTitle;
        reader.SetImages(new[]
        {
            new DocumentImageContent(photo.PhotoId, path, description)
        });
        if (photo.PhotoId == "S-NOW") reader.OverrideImageTexture(front);
        else if (photo.HasTideMark) reader.OverrideImageTexture(front, WaterPrint.CloseUpMaterial(dried: true));
        var forestPhoto = photo.PhotoId == "P-FOREST" && bridge.HasForestFieldPrint;
        var hillPrint = photo.PhotoId == "P-COMMON" ? bridge.DevelopCommonHillPrint() : null;
        if (compareField && (forestPhoto ? bridge.DevelopForestFieldPrint() : hillPrint) is { } fieldPrint)
        {
            reader.CompareWith(fieldPrint, "Снимок Айдара", forestPhoto ? "Семейный снимок" : "Снимок Марата");
            if ((HoldingFieldPrint || hillPrint is not null) && ResourceLoader.Exists(LeafStock)
                && ResourceLoader.Load<Texture2D>(LeafStock) is { } paper)
                reader.PresentFieldPrintSpread(paper, _accessibility.HighContrast, (float)_accessibility.TextScale);
        }
        _fieldPrintCompare.Visible = !_focusedPhotoInspection
            && (hillPrint is not null || forestPhoto && bridge.CurrentPhotoBookVisitPhotoId != "P-FOREST");
        _fieldPrintCompare.Text = !reader.ComparingImages ? "Сравнить с моим"
            : forestPhoto ? "Только семейный снимок" : "Только снимок Марата";
        _photoBookImageReaderLaunchButton = _photoBookInspectFrontButton;
        _photoBookRightPane.Visible = false;
        if (_photoBookAlbumSplit is { } albumSplit && GodotObject.IsInstanceValid(albumSplit))
            albumSplit.Visible = false;
        header.Visible = true;
        reader.ShowPicture(true);
        _focusedPhotoBack = false;
        // A restored field print and a fresh exposure share the same W01
        // comparison. Missing or undecodable prints keep the ordinary reader.
        if (!_focusedPhotoInspection && HoldingFieldPrint)
        {
            BeginFocusedPhotoInspection();
            return;
        }
        RefreshCloseHint();
        RefreshFocusedPhotoInspection();
    }

    private void OpenSelectedPhotoBookBackReader()
    {
        if (!_screen.Visible || !_photoBookPage.Visible || _tabs.CurrentTab != PhotoBookTabIndex
            || _photoBookSelectedId is not { } selectedId
            || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.IsQueuedForDeletion() || !bridge.IsPhotoWorldsCampaign
            || bridge.SessionIdentity is not { } session
            || !ReferenceEquals(_photoBookSession, session)
            || _notesLoadInProgress
            || _photoBookImageReader is not { } reader
            || _photoBookImageReaderBody is not { } body
            || _photoBookImageReaderHeader is not { } header)
            return;

        var photo = bridge.PhotoBookPhotos()
            .FirstOrDefault(candidate => candidate.PhotoId == selectedId);
        if (photo is null || PhotoBookBackTexture(photo) is null
            || !PhotoBookBackImages.TryGetValue(photo.PhotoId, out var authoredBack))
        {
            if (photo is not null) RefreshPhotoBookImageReaderAction(photo);
            return;
        }

        CloseBookInspection();
        _fieldPrintCompare.Visible = false;
        body.Text = authoredBack.Caption;
        if (_photoBookImageReaderTitle is { } titleLabel) titleLabel.Text = PhotoBookDisplayTitle(photo) + " · оборот";
        reader.SetImages(new[]
        {
            new DocumentImageContent(photo.PhotoId, authoredBack.Path, authoredBack.Caption)
        });
        if (ResourceLoader.Exists(LeafStock) && ResourceLoader.Load<Texture2D>(LeafStock) is { } paper)
            reader.PresentPrintReverse(paper, _accessibility.HighContrast);
        _photoBookImageReaderLaunchButton = _photoBookInspectBackButton;
        _photoBookRightPane.Visible = false;
        if (_photoBookAlbumSplit is { } albumSplit && GodotObject.IsInstanceValid(albumSplit))
            albumSplit.Visible = false;
        header.Visible = true;
        RefreshCloseHint();
        reader.ShowPicture(true);
        _focusedPhotoBack = true;
        RefreshFocusedPhotoInspection();
    }

    internal static Texture2D? PhotoBookBackTexture(RuntimeBridge.PhotoBookPhoto? photo)
    {
        if (photo is not { BackRead: true }
            || !PhotoBookBackImages.TryGetValue(photo.PhotoId, out var authoredBack)
            || !string.Equals(photo.BackTextRu, authoredBack.Caption, StringComparison.Ordinal)
            || !ResourceLoader.Exists(authoredBack.Path))
            return null;
        return ResourceLoader.Load<Texture2D>(authoredBack.Path);
    }

    private void ClosePhotoBookImageReader(bool returnFocus = false)
    {
        if (GodotObject.IsInstanceValid(_fieldPrintCompare)) _fieldPrintCompare.Visible = false;
        var wasFocused = _focusedPhotoInspection;
        EndFocusedPhotoInspection();
        var readerWasOpen = _photoBookImageReaderHeader?.Visible == true
            || _photoBookImageReaderBody?.Visible == true;
        if (_photoBookImageReader is { } reader && GodotObject.IsInstanceValid(reader))
            reader.SetImages(null);
        if (_photoBookImageReaderBody is { } body && GodotObject.IsInstanceValid(body))
        {
            body.Text = string.Empty;
            body.Visible = false;
        }
        if (_photoBookImageReaderHeader is { } header && GodotObject.IsInstanceValid(header))
            header.Visible = false;
        if (readerWasOpen && IsInsideTree()) RefreshCloseHint();
        if (_photoBookImageReaderTitle is { } titleLabel && GodotObject.IsInstanceValid(titleLabel))
            titleLabel.Text = string.Empty;
        if (_photoBookRightPane is not null && GodotObject.IsInstanceValid(_photoBookRightPane))
            _photoBookRightPane.Visible = true;
        if (_photoBookAlbumSplit is { } albumSplit && GodotObject.IsInstanceValid(albumSplit))
            albumSplit.Visible = true;

        var launchButton = _photoBookImageReaderLaunchButton;
        _photoBookImageReaderLaunchButton = null;
        if (returnFocus && wasFocused && _screen.Visible) RefreshPhotoBookPage();
        if (returnFocus && _screen.Visible && _photoBookPage.Visible
            && _tabs.CurrentTab == PhotoBookTabIndex
            && launchButton is { } button
            && GodotObject.IsInstanceValid(button) && button.IsVisibleInTree())
            button.GrabFocus();
        else if (readerWasOpen && _screen.Visible && _photoBookPage.Visible
            && _tabs.CurrentTab == PhotoBookTabIndex)
            FocusPhotoBookPage();
    }
}
