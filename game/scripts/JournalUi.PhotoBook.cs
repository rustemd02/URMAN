using Godot;
using Urman.Core.Persistence;
using System.Threading.Tasks;

namespace Urman.Godot;

public partial class JournalUi
{
    private const int PhotoBookTabIndex = 7;
    private const string SGardenPhotoId = "S-GARDEN";
    private const string SGardenPageId = "PAGE-GARDEN";
    private const string SGardenFrontImagePath = "res://assets/textures/photobook/s-garden-front-v1.png";
    internal const string SBankFrontImagePath = "res://assets/textures/photobook/s-bank-plan-v1.svg";
    private const string PForestFrontImagePath = "res://assets/textures/photobook/p-forest-front-v2.png";
    private const string PForestThumbnailPath = "res://assets/textures/photobook/p-forest-front-v2-thumbnail.png";
    private const string PWaterFrontImagePath = "res://assets/textures/photobook/p-water-front-v1.png";
    private const string PWaterThumbnailPath = "res://assets/textures/photobook/p-water-front-v1-thumbnail.png";
    private const string PHouseFrontImagePath = "res://assets/textures/photobook/p-house-front-v1.png";
    private const string PHouseThumbnailPath = "res://assets/textures/photobook/p-house-front-v1-thumbnail.png";
    private const string PCommonFrontImagePath = "res://assets/textures/photobook/p-common-front-v1.png";
    private const string PCommonThumbnailPath = "res://assets/textures/photobook/p-common-front-v1-thumbnail.png";
    private const string PCellarFrontImagePath = "res://assets/textures/photobook/p-cellar-front-v1.png";
    private const string PCellarThumbnailPath = "res://assets/textures/photobook/p-cellar-front-v1-thumbnail.png";
    internal const string SHandFrontImagePath = "res://assets/textures/photobook/s-hand-front-v1.png";
    private const string SHandThumbnailPath = "res://assets/textures/photobook/s-hand-front-v1-thumbnail.png";
    internal const string SPhotographerFrontImagePath = "res://assets/textures/photobook/s-photographer-front-v2.png";
    private const string SPhotographerThumbnailPath = "res://assets/textures/photobook/s-photographer-front-v2-thumbnail.png";
    private const string SSchoolFrontImagePath = "res://assets/textures/photobook/s-school-front-v2.png";
    private const string SSchoolThumbnailPath = "res://assets/textures/photobook/s-school-front-v2-thumbnail.png";
    private const string SPrintFrontImagePath = "res://assets/textures/photobook/s-print-front-v1.png";
    private const string SPrintThumbnailPath = "res://assets/textures/photobook/s-print-front-v1-thumbnail.png";
    internal const string SNowFrontImagePath = "res://assets/textures/photobook/s-now-front-v1.png";
    private const string SNowThumbnailPath = "res://assets/textures/photobook/s-now-front-v1-thumbnail.png";
    private const string ForestDiscoveryKnowledgeId = "urman.fullgame:knowledge/pw-forest-inside";
    private const string CommonRelationsSourceId = "urman.fullgame:interaction/pw-common-three-places";
    private const string CommonRelationsStudyAssetId = "urman.fullgame:asset/w04-common-relations-study";
    private static readonly IReadOnlyDictionary<string, (string Path, string Caption)> PhotoBookBackImages =
        new Dictionary<string, (string Path, string Caption)>(StringComparer.Ordinal)
        {
            ["P-FOREST"] = ("res://assets/textures/photobook/backs-v1/p-forest-back.svg", "У леса. Перед отъездом."),
            ["P-WATER"] = ("res://assets/textures/photobook/backs-v1/p-water-back.svg", "У старых мостков."),
            ["P-HOUSE"] = ("res://assets/textures/photobook/backs-v1/p-house-back.svg", "Во дворе. Ставня опять заедала."),
            ["P-COMMON"] = ("res://assets/textures/photobook/backs-v1/p-common-back.svg", "Черновик. Подпись не закончена."),
            ["P-CELLAR"] = ("res://assets/textures/photobook/backs-v1/p-cellar-back.svg", "Перед уборкой."),
            ["S-SCHOOL"] = ("res://assets/textures/photobook/backs-v1/s-school-back.svg", "Копия из школьного альбома."),
            ["S-BANK"] = ("res://assets/textures/photobook/backs-v1/s-bank-back.svg", "Старый подход к мосткам."),
            ["S-PHOTOGRAPHER"] = ("res://assets/textures/photobook/backs-v1/s-photographer-back.svg", "Снимала Гөлсинә."),
            ["S-GARDEN"] = ("res://assets/textures/photobook/backs-v1/s-garden-back.svg", "Сад после работы."),
            ["S-PRINT"] = ("res://assets/textures/photobook/backs-v1/s-print-back.svg", "Семейная папка. Копия."),
            ["S-MARAT"] = ("res://assets/textures/photobook/backs-v1/s-marat-back.svg", "Обычный день."),
            ["S-HAND"] = ("res://assets/textures/photobook/backs-v1/s-hand-back.svg", "На столе всё должно помещаться."),
            ["S-NOW"] = ("res://assets/textures/photobook/backs-v1/s-now-back.svg", "Сегодня. Снимал Айдар.")
        };
    private VBoxContainer _photoBookPage = null!;
    private HBoxContainer _photoBookAlbumSplit = null!;
    private ItemList _photoBookList = null!;
    private VBoxContainer _photoBookRightPane = null!;
    private ScrollContainer _photoBookScroll = null!;
    private VBoxContainer _photoBookSpread = null!;
    private Label _photoBookEmpty = null!;
    private Label _photoBookPreparation = null!;
    private Label _photoBookTitle = null!;
    private Label _photoBookPlacement = null!;
    private PanelContainer _photoBookFrontCard = null!;
    private TextureRect _photoBookFrontImage = null!;
    private Label _photoBookComparisonHeading = null!;
    private Button _photoBookCompareSchoolButton = null!;
    private HBoxContainer _photoBookComparisonRow = null!;
    private Label _photoBookSelectedPhotoLabel = null!;
    private VBoxContainer _photoBookComparisonPhotoColumn = null!;
    private Label _photoBookComparisonPhotoLabel = null!;
    private TextureRect _photoBookComparisonImage = null!;
    private Label _photoBookSharedLandmark = null!;
    private Label _photoBookFrontBrief = null!;
    private HSeparator _photoBookSeparator = null!;
    private Label _photoBookBackText = null!;
    private Label _photoBookForestDiscovery = null!;
    private Label _photoBookCommonNote = null!;
    private TextureRect _photoBookCommonRelationsStudy = null!;
    private Button _photoBookCommonRelationsInspectButton = null!;
    private Button _photoBookReadBackButton = null!;
    private Button _photoBookInspectBackButton = null!;
    private Button _photoBookMountButton = null!;
    private Button _photoBookEnterButton = null!;
    private Label _photoBookEntryHint = null!;
    private Label _photoBookReturnConfirmation = null!;
    private Button _photoBookReturnCancel = null!;
    private RuntimeBridge? _photoBookReturnBridge;
    private object? _photoBookReturnSession;
    private string? _photoBookReturnSourceScene;
    private Label _photoBookActionStatus = null!;
    private IReadOnlyList<RuntimeBridge.PhotoBookPhoto> _photoBookProjection = [];
    private string? _photoBookSelectedId;
    private object? _photoBookSession;
    private bool _photoBookRefreshing;
    private bool _photoBookActionBusy;
    private LoadingScreenUi? _photoTransition;
    private Tween? _photoBookPlacementTween;
    private long _photoBookPlacementGeneration;
    private long _photoBookVisibilityGeneration;

    private void BuildPhotoBookUi()
    {
        var layout = GetNode<VBoxContainer>("Screen/Book/Layout");
        _tabs.AddTab("Фотоальбом");
        _photoBookAlbumSplit = new HBoxContainer
        {
            Name = "PhotoBook",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _photoBookPage = new VBoxContainer { Name = "PhotoBookPage", Visible = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _photoBookPreparation = new Label
        {
            Name = "PreparationObjective",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Visible = false
        };
        _photoBookAlbumSplit.AddThemeConstantOverride("separation", 36);
        _photoBookPage.AddChild(_photoBookAlbumSplit);
        layout.AddChild(_photoBookPage);

        _photoBookList = new ItemList
        {
            Name = "AcquiredPhotos",
            CustomMinimumSize = new Vector2(156, 0),
            IconMode = ItemList.IconModeEnum.Top,
            FixedColumnWidth = 128,
            MaxTextLines = 2,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            FocusMode = Control.FocusModeEnum.All,
            AllowReselect = true,
            MaxColumns = 1,
            FixedIconSize = new Vector2I(116, 78)
        };
        _photoBookAlbumSplit.AddChild(_photoBookList);
        _photoBookList.ItemSelected += SelectPhotoBookPhoto;
        _photoBookList.ItemActivated += index =>
        {
            if (_photoBookActionBusy || _notesLoadInProgress || _photoBookRefreshing || _photoBookReturnSession is not null
                || index < 0 || index >= _photoBookProjection.Count
                || _photoBookProjection[(int)index].PhotoId != _photoBookSelectedId) return;
            // Enter or a double click on a thumbnail only opens the photograph.
            if (_photoBookInspectFrontButton.IsVisibleInTree() && !_photoBookInspectFrontButton.Disabled)
                OpenSelectedPhotoBookFrontReader();
            else if (_photoBookInspectBackButton.IsVisibleInTree() && !_photoBookInspectBackButton.Disabled)
                OpenSelectedPhotoBookBackReader();
            else if (_photoBookReadBackButton.IsVisibleInTree() && !_photoBookReadBackButton.Disabled)
                _photoBookReadBackButton.GrabFocus();
            // Return to the list so the next arrow key browses another print.
            if (IsReadingAlbumImage) _photoBookImageReaderLaunchButton = null;
        };

        _photoBookRightPane = new VBoxContainer
        {
            Name = "PhotoBookRightPane",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _photoBookRightPane.SizeFlagsStretchRatio = .42f;
        _photoBookRightPane.AddThemeConstantOverride("separation", 16);
        _photoBookScroll = new ScrollContainer
        {
            Name = "PhotoSpreadScroll",
            FollowFocus = true,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _photoBookRightPane.AddChild(_photoBookScroll);
        _photoBookSpread = new VBoxContainer
        {
            Name = "PhotoSpread",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _photoBookSpread.AddThemeConstantOverride("separation", 18);
        _photoBookScroll.AddChild(_photoBookSpread);
        _photoBookEmpty = new Label
        {
            Name = "Empty",
            Text = "Найденные фотографии появятся здесь.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            FocusMode = Control.FocusModeEnum.All
        };
        _photoBookSpread.AddChild(_photoBookEmpty);
        _photoBookTitle = new Label { Name = "Title", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _photoBookTitle.AddThemeFontSizeOverride("font_size", 50);
        _photoBookSpread.AddChild(_photoBookTitle);
        _photoBookPlacement = new Label { Name = "Placement", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _photoBookSpread.AddChild(_photoBookPlacement);
        _photoBookSpread.AddChild(_photoBookPreparation);
        _photoBookEnterButton = new Button
        {
            Name = "EnterPhoto",
            Text = "Войти в снимок",
            Visible = false,
            Disabled = true,
            FocusMode = Control.FocusModeEnum.All
        };
        _photoBookEnterButton.Pressed += () => _ = EnterSelectedPhotoBookAsync();
        _photoBookEntryHint = new Label
        {
            Name = "EntryHint",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Visible = false
        };
        // Match the pause shell's two-step confirmation inside the existing
        // book modal; a second modal would contend for the player input gate.
        _photoBookReturnConfirmation = new Label
        {
            Name = "ReturnConfirmation",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Visible = false
        };
        _photoBookReturnCancel = new Button
        {
            Name = "CancelReturn",
            Text = "Остаться",
            Visible = false,
            FocusMode = Control.FocusModeEnum.All
        };
        _photoBookReturnCancel.Pressed += CancelPhotoBookReturn;

        _photoBookFrontCard = new PanelContainer
        {
            Name = "AlbumLeaf",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = .58f
        };
        _photoBookAlbumSplit.AddChild(_photoBookFrontCard);
        _photoBookAlbumSplit.AddChild(_photoBookRightPane);
        var frontCardContent = BuildAlbumLeaf();
        _photoBookFrontImage = new TextureRect
        {
            Name = "GardenFrontIllustration",
            CustomMinimumSize = new Vector2(0f, 140f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        _photoBookComparisonHeading = new Label
        {
            Name = "PhotoComparisonHeading",
            Text = "Два снимка у леса",
            ThemeTypeVariation = UrmanUiTheme.Heading,
            Visible = false
        };
        frontCardContent.AddChild(_photoBookComparisonHeading);
        _photoBookCompareSchoolButton = new Button
        {
            Name = "CompareSchoolPrint",
            Text = "Сравнить со школьной копией",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(0, 44),
            FocusMode = Control.FocusModeEnum.All,
            Visible = false
        };

        _photoBookCompareSchoolButton.Pressed += OpenSchoolPrintComparison;
        _photoBookComparisonRow = new HBoxContainer
        {
            Name = "PhotoComparisonRow",
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Visible = false
        };
        _photoBookComparisonRow.AddThemeConstantOverride("separation", 12);
        frontCardContent.AddChild(_photoBookComparisonRow);
        var selectedPhotoColumn = new VBoxContainer
        {
            Name = "SelectedPhotoColumn",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        selectedPhotoColumn.AddThemeConstantOverride("separation", 4);
        _photoBookComparisonRow.AddChild(selectedPhotoColumn);
        _photoBookSelectedPhotoLabel = new Label
        {
            Name = "SelectedPhotoLabel",
            ThemeTypeVariation = UrmanUiTheme.Tag,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        selectedPhotoColumn.AddChild(_photoBookSelectedPhotoLabel);
        // The layout owns the slot. Only the loose print tilts and settles;
        // rotating the whole leaf also moved the binding and both pages.
        var slot = new Control
        {
            Name = "PrintSlot", MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 140)
        };
        selectedPhotoColumn.AddChild(slot);
        slot.AddChild(_photoBookFrontImage);
        _photoBookFrontImage.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _photoBookFrontImage.Resized += () => _photoBookFrontImage.PivotOffset = _photoBookFrontImage.Size * .5f;
        _photoBookComparisonPhotoColumn = new VBoxContainer
        {
            Name = "ComparisonPhotoColumn",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Visible = false
        };
        _photoBookComparisonPhotoColumn.AddThemeConstantOverride("separation", 4);
        _photoBookComparisonRow.AddChild(_photoBookComparisonPhotoColumn);
        _photoBookComparisonPhotoLabel = new Label
        {
            Name = "ComparisonPhotoLabel",
            ThemeTypeVariation = UrmanUiTheme.Tag,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _photoBookComparisonPhotoColumn.AddChild(_photoBookComparisonPhotoLabel);
        _photoBookComparisonImage = new TextureRect
        {
            Name = "ComparisonPhotoImage",
            CustomMinimumSize = new Vector2(0f, 140f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        _photoBookComparisonPhotoColumn.AddChild(_photoBookComparisonImage);
        FrameAlbumPrint(_photoBookFrontImage);
        FrameAlbumPrint(_photoBookComparisonImage);
        _photoBookSharedLandmark = new Label
        {
            Name = "SharedPhotoLandmark",
            Text = "Сравните, где стоит мужчина в синем.",
            ThemeTypeVariation = UrmanUiTheme.Heading,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Visible = false
        };
        _photoBookSpread.AddChild(_photoBookSharedLandmark);
        _photoBookFrontBrief = new Label { Name = "FrontDescription",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _photoBookSpread.AddChild(_photoBookFrontBrief);
        _photoBookInspectFrontButton = new Button
        {
            Name = "InspectPhotoFront",
            Text = "Рассмотреть снимок",
            Visible = false,
            FocusMode = Control.FocusModeEnum.All
        };
        _photoBookInspectFrontButton.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _photoBookInspectFrontButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _photoBookInspectFrontButton.CustomMinimumSize = new Vector2(0, 44);
        BindPhotoBookPreview(_photoBookFrontImage, _photoBookInspectFrontButton, InspectAlbumPrint);
        _photoBookForestDiscovery = new Label
        {
            Name = "ForestInsideDiscovery", Visible = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.All
        };
        _photoBookSpread.AddChild(_photoBookForestDiscovery);
        _photoBookSeparator = new HSeparator();
        _photoBookSpread.AddChild(_photoBookSeparator);
        _photoBookBackText = new Label { Name = "BackText",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _photoBookSpread.AddChild(_photoBookBackText);
        _photoBookCommonNote = new Label { Name = "CommonFrameAuthorNote", Visible = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.All };
        _photoBookSpread.AddChild(_photoBookCommonNote);
        _photoBookCommonRelationsStudy = new TextureRect
        {
            Name = "CommonRelationsStudy",
            CustomMinimumSize = new Vector2(0f, 140f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        _photoBookSpread.AddChild(_photoBookCommonRelationsStudy);
        _photoBookCommonRelationsInspectButton = new Button
        {
            Name = "InspectCommonRelationsStudy", Text = "Рассмотреть наброски",
            Visible = false, Disabled = true, FocusMode = Control.FocusModeEnum.All,
            CustomMinimumSize = new Vector2(0f, 44f)
        };
        _photoBookSpread.AddChild(_photoBookCommonRelationsInspectButton);
        _photoBookCommonRelationsInspectButton.Pressed += OpenSelectedPhotoBookCommonRelationsReader;
        var photoBookFooter = new VBoxContainer
        {
            Name = "PhotoBookActionFooter",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkEnd
        };
        photoBookFooter.AddThemeConstantOverride("separation", 4);
        _photoBookRightPane.AddChild(photoBookFooter);
        var photoActions = new VBoxContainer
        {
            Name = "PhotoActions",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        photoActions.AddThemeConstantOverride("separation", 2);
        photoBookFooter.AddChild(_photoBookReturnConfirmation);
        photoBookFooter.AddChild(photoActions);
        photoActions.AddChild(_photoBookEnterButton);
        photoActions.AddChild(_photoBookReturnCancel);
        _photoBookReadBackButton = new Button
        {
            Name = "ReadBack",
            Text = "Перевернуть",
            Disabled = true
        };
        photoActions.AddChild(_photoBookReadBackButton);
        _photoBookReadBackButton.Pressed += () => _ = PerformPhotoBookActionAsync(readBack: true);
        _photoBookMountButton = new Button
        {
            Name = "MountPhoto",
            Text = "Вклеить снимок",
            Disabled = true
        };
        photoActions.AddChild(_photoBookMountButton);
        _photoBookMountButton.Pressed += () => _ = PerformPhotoBookActionAsync(readBack: false);

        _photoBookInspectBackButton = new Button
        {
            Name = "InspectPhotoBack",
            Text = "Перевернуть",
            Visible = false,
            Disabled = true,
            FocusMode = Control.FocusModeEnum.All
        };
        photoActions.AddChild(_photoBookInspectFrontButton);
        photoActions.AddChild(_photoBookInspectBackButton);
        photoActions.AddChild(_photoBookCompareSchoolButton);
        _photoBookInspectBackButton.Pressed += OpenSelectedPhotoBookBackReader;
        _photoBookActionStatus = new Label { Name = "ActionStatus",
            AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _photoBookSpread.AddChild(_photoBookEntryHint);
        photoBookFooter.AddChild(_photoBookActionStatus);

        BuildBookInspection(photoActions);
        FinishAlbumLayout(photoActions);
        BuildPhotoBookImageReader();

        _tabs.TabChanged += index =>
        {
            _photoBookPage.Visible = index == PhotoBookTabIndex;
            if (index != PhotoBookTabIndex)
            {
                ClearPhotoBookReturnConfirmation();
                CancelPhotoBookPlacementAnimation();
                ClosePhotoBookImageReader();
                CloseBookInspection();
                return;
            }
            RefreshPhotoBookPage();
            if (_screen.Visible) FocusPhotoBookPage();
        };
        _screen.VisibilityChanged += () =>
        {
            if (!_screen.Visible)
            {
                _photoBookVisibilityGeneration++;
                ClearPhotoBookReturnConfirmation();
                CancelPhotoBookPlacementAnimation();
                ClosePhotoBookImageReader();
                CloseBookInspection();
            }
            else
            {
                // A previous look at the reverse may have left the newly
                // signed title above the visible part of the spread.
                if (_photoBookForestDiscovery.Visible) _photoBookScroll.ScrollVertical = 0;
                RefreshBookInspection();
            }
        };
        _screen.TreeExiting += () =>
        {
            _photoBookVisibilityGeneration++;
            ClearPhotoBookReturnConfirmation();
            CancelPhotoBookPlacementAnimation();
            ClosePhotoBookImageReader();
        };
    }

    internal static bool HasConfirmedBankEvidence(RuntimeBridge bridge) =>
        bridge.IsPhotoWorldsCampaign && bridge.SessionIdentity is { } session
        && MissionEvidenceConfirmed(session.SelectState(), "E-BANK-OUTSIDE");

    internal void OpenBankEvidenceResult(RuntimeBridge bridge)
    {
        if (!HasConfirmedBankEvidence(bridge) || bridge.IsPhotoBookProjectionDeferred || _notesLoadInProgress) return;
        OpenPhotoBook(bridge, "S-BANK");
        if (_photoBookSelectedId == "S-BANK" && ReferenceEquals(_photoBookSession, bridge.SessionIdentity))
            _photoBookScroll.ScrollVertical = 0;
    }

    internal void OpenPhotoBook(RuntimeBridge bridge, string? photoId = null, bool focusEntry = false, bool physicalOpen = false)
    {
        if (!IsInsideTree() || bridge.SessionIdentity is null || !bridge.IsPhotoWorldsCampaign) return;
        Open(bridge, selectedPhotoId: photoId);
        if (bridge.SessionIdentity is null || !bridge.IsPhotoWorldsCampaign) return;
        if (!_photoBookActionBusy) _photoBookActionStatus.Text = string.Empty;
        _tabs.CurrentTab = PhotoBookTabIndex;
        FocusCurrentPage();
        if (physicalOpen && photoId is not null && _photoBookSelectedId == photoId)
        {
            OpenSelectedPhotoBookFrontReader();
            if (!_focusedPhotoInspection) BeginFocusedPhotoInspection();
            return;
        }
        // After the hill note the thumbnail would consume Enter and enlarge
        // the print. Keep the comparison optional, even on a restored visit.
        if (photoId == "P-COMMON" && bridge.CurrentPhotoBookVisitPhotoId == photoId
            && bridge.PhotoWorldFactObserved("common_note_finished"))
            focusEntry = true;
        if (focusEntry && photoId is not null && _photoBookSelectedId == photoId)
        {
            if (!_photoBookEnterButton.Disabled && _photoBookEnterButton.IsVisibleInTree())
                _photoBookEnterButton.GrabFocus();
            return;
        }
        // The first journal press after the shutter should offer the print the
        // player just took. Later openings return to the ordinary exit action.
        if (photoId == "P-FOREST" && _photoBookSelectedId == photoId
            && bridge.CurrentPhotoBookVisitPhotoId == photoId
            && !_photoBookInspectFrontButton.Disabled && _photoBookInspectFrontButton.IsVisibleInTree()
            && bridge.TakeNewForestPrintPreview())
        {
            _photoBookScroll.ScrollVertical = 0;
            OpenSelectedPhotoBookFrontReader();
            if (_photoBookImageReaderHeader?.Visible == true) return;
        }
        // The table book and tab switching still let the player browse freely.
        FocusPhotoBookMission(bridge, photoId);
    }

    private void FocusPhotoBookMission(RuntimeBridge bridge, string? photoId)
    {
        if (photoId is null || _photoBookSelectedId != photoId) return;
        var button = photoId == "S-BANK" ? _photoBookInspectFrontButton
            : CurrentPlayerMission(bridge) is { } mission && mission.BookPhotoId == photoId
                ? PhotoBookActionButton(mission.BookAction) : _photoBookMountButton;
        if (button is { Disabled: false } && button.IsVisibleInTree()) button.GrabFocus();
    }

    private Button? PhotoBookActionButton(PlayerBookAction action) => action switch
    {
        PlayerBookAction.Mount => _photoBookMountButton,
        PlayerBookAction.ReadBack => _photoBookReadBackButton,
        PlayerBookAction.Compare when _photoBookSelectedId == "S-BANK" => _photoBookInspectFrontButton,
        PlayerBookAction.Compare => _photoSceneReferenceButton,
        PlayerBookAction.Enter or PlayerBookAction.Return => _photoBookEnterButton,
        _ => null
    };

    private void RefreshPhotoBookPage()
    {
        if (_notesLoadInProgress)
        {
            ClearPhotoBookPage(resetSession: false);
            return;
        }
        if (_bridge is not { } bridge)
        {
            ClearPhotoBookPage(resetSession: true);
            return;
        }
        if (bridge.SessionIdentity is not { } session)
        {
            ClearPhotoBookPage(resetSession: false);
            return;
        }

        if (!ReferenceEquals(_photoBookSession, session))
        {
            CancelPhotoBookPlacementAnimation();
            ClosePhotoBookImageReader();
            ClearPhotoBookImages();
            _photoBookSession = session;
            _photoBookSelectedId = null;
            _photoBookActionStatus.Text = string.Empty;
        }

        _photoBookProjection = bridge.PhotoBookPhotos();
        var mission = CurrentPlayerMission(bridge);
        var missionPhotoId = bridge.CurrentPhotoBookVisitPhotoId ?? mission?.BookPhotoId;
        var previousSelectedId = _photoBookSelectedId;
        var selectedIndex = _photoBookProjection.ToList()
            .FindIndex(photo => photo.PhotoId == (previousSelectedId ?? missionPhotoId));
        if (selectedIndex < 0 && _photoBookProjection.Count > 0) selectedIndex = 0;
        var selected = selectedIndex < 0 ? null : _photoBookProjection[selectedIndex];
        var nextSelectedId = selected?.PhotoId;
        if (!StringComparer.Ordinal.Equals(previousSelectedId, nextSelectedId))
        {
            _photoBookScroll.ScrollVertical = 0;
            CancelPhotoBookPlacementAnimation();
            ClosePhotoBookImageReader();
            _photoBookActionStatus.Text = string.Empty;
        }

        _photoBookRefreshing = true;
        _photoBookList.Clear();
        for (var index = 0; index < _photoBookProjection.Count; index++)
        {
            var photo = _photoBookProjection[index];
            // A strip of front prints. Labels are only necessary for unillustrated items.
            var thumbnail = PhotoBookFrontTexture(bridge, photo.PhotoId, thumbnail: true);
            var current = photo.PhotoId == missionPhotoId;
            var displayTitle = PhotoBookDisplayTitle(photo);
            _photoBookList.AddItem(thumbnail is null ? displayTitle : string.Empty, thumbnail);
            _photoBookList.SetItemTooltip(index, current ? $"Сейчас · {displayTitle}" : displayTitle);
        }

        var hasPhotos = selectedIndex >= 0;
        _photoBookList.Visible = _photoBookProjection.Count > 1;
        _photoBookEmpty.Visible = !hasPhotos;
        _photoBookTitle.Visible = hasPhotos;
        _photoBookPlacement.Visible = hasPhotos;
        _photoBookFrontCard.Visible = hasPhotos;
        _photoBookSeparator.Visible = _photoBookBackText.Visible = false;
        if (selected is not null)
        {
            _photoBookList.Select(selectedIndex);
            _photoBookSelectedId = selected.PhotoId;
            ShowPhotoBookPhoto(selected);
        }
        else
        {
            _photoBookSelectedId = null;
            ClearPhotoBookImages();
            _photoBookTitle.Text = string.Empty;
            _photoBookPlacement.Text = string.Empty;
            _photoBookFrontBrief.Text = string.Empty;
            _photoBookBackText.Text = string.Empty;
            _photoBookCommonNote.Text = string.Empty;
            _photoBookCommonNote.Visible = false;
        }

        _photoBookRefreshing = false;
        RefreshPhotoBookPreparation(bridge, mission, selected);
        RefreshPhotoBookActionButtons();
        RefreshBookInspection();
        RefreshFocusedPhotoInspection();
    }

    private void ClearPhotoBookPage(bool resetSession)
    {
        ClosePhotoBookImageReader();
        CloseBookInspection();
        _bookInspectionToggle.Visible = false;
        CancelPhotoBookPlacementAnimation();
        ClearPhotoBookImages();
        if (resetSession)
        {
            _photoBookSession = null;
            _photoBookSelectedId = null;
        }
        _photoBookProjection = [];
        _photoBookRefreshing = true;
        _photoBookList.Clear();
        _photoBookList.Visible = false;
        _photoBookPreparation.Text = string.Empty;
        _photoBookPreparation.Visible = false;
        _photoBookInspectFrontButton.Visible = false;
        _photoBookInspectBackButton.Visible = false;
        _photoBookInspectBackButton.Disabled = true;
        _photoBookEmpty.Visible = true;
        _photoBookTitle.Visible = false;
        _photoBookPlacement.Visible = false;
        _photoBookFrontCard.Visible = false;
        _photoBookSeparator.Visible = false;
        _photoBookBackText.Visible = false;
        _photoBookTitle.Text = string.Empty;
        _photoBookPlacement.Text = string.Empty;
        _photoBookFrontBrief.Text = string.Empty;
        _photoBookBackText.Text = string.Empty;
        _photoBookCommonNote.Text = string.Empty;
        _photoBookCommonNote.Visible = false;
        _photoBookActionStatus.Text = string.Empty;
        _photoBookRefreshing = false;
        RefreshPhotoBookActionButtons();
    }

    private void RefreshPhotoBookPreparation(RuntimeBridge? bridge, PlayerMission? mission,
        RuntimeBridge.PhotoBookPhoto? selected)
    {
        var applies = selected is not null && mission?.BookPhotoId == selected.PhotoId;
        // Put the next real action first. Browsing a finished photo starts with
        // the print, never an unsolicited return to a completed scene.
        var primary = selected?.PhotoId == "S-BANK" ? _photoBookInspectFrontButton
            : applies ? PhotoBookActionButton(mission!.BookAction) : null;
        _photoBookPreparation.Text = applies && primary is null ? mission!.Action : string.Empty;
        // Keep both sides of the print together, ahead of optional revisits.
        var row = _photoBookInspectFrontButton.GetParent();
        row.MoveChild(_photoBookInspectFrontButton, 0);
        row.MoveChild(_photoBookInspectBackButton, 1);
        row.MoveChild(_photoBookReadBackButton, 2);
        primary ??= bridge?.IsPhotoBookReturnScene == true ? _photoBookEnterButton
            : selected is { Mounted: false, CanMount: true } ? _photoBookMountButton : _photoBookInspectFrontButton;
        if (primary.GetIndex() != 0) primary.GetParent().MoveChild(primary, 0);
    }

    private void SelectPhotoBookPhoto(long index)
    {
        if (_photoBookRefreshing || index < 0 || index >= _photoBookProjection.Count) return;
        var selected = _photoBookProjection[(int)index];
        if (!StringComparer.Ordinal.Equals(_photoBookSelectedId, selected.PhotoId))
        {
            ClearPhotoBookReturnConfirmation();
            _photoBookScroll.ScrollVertical = 0;
            CancelPhotoBookPlacementAnimation();
            ClosePhotoBookImageReader();
            _photoBookActionStatus.Text = string.Empty;
        }
        _photoBookSelectedId = selected.PhotoId;
        ShowPhotoBookPhoto(selected);
        RefreshPhotoBookPreparation(_bridge, _bridge is { } bridge ? CurrentPlayerMission(bridge) : null, selected);
        RefreshPhotoBookActionButtons();
        RefreshBookInspection();
    }

    // Front-only resource lookup: callers use the acquired projection. Never use
    // back images as list icons, since their captions require the ReadBack action.
    private static string? PhotoBookFrontImageResourcePath(string photoId, bool thumbnail = false)
    {
        // The school print shows the same fictional group from a neighboring camera.
        return photoId switch
        {
            SGardenPhotoId => SGardenFrontImagePath,
            "S-BANK" => SBankFrontImagePath,
            "P-FOREST" => thumbnail ? PForestThumbnailPath : PForestFrontImagePath,
            "P-WATER" => thumbnail ? PWaterThumbnailPath : PWaterFrontImagePath,
            "P-HOUSE" => thumbnail ? PHouseThumbnailPath : PHouseFrontImagePath,
            "P-COMMON" => thumbnail ? PCommonThumbnailPath : PCommonFrontImagePath,
            "P-CELLAR" => thumbnail ? PCellarThumbnailPath : PCellarFrontImagePath,
            "S-HAND" => thumbnail ? SHandThumbnailPath : SHandFrontImagePath,
            "S-PHOTOGRAPHER" => thumbnail ? SPhotographerThumbnailPath : SPhotographerFrontImagePath,
            "S-SCHOOL" => thumbnail ? SSchoolThumbnailPath : SSchoolFrontImagePath,
            "S-PRINT" => thumbnail ? SPrintThumbnailPath : SPrintFrontImagePath,
            "S-NOW" => thumbnail ? SNowThumbnailPath : SNowFrontImagePath,
            _ => null
        };
    }

    private static string PhotoBookDisplayTitle(RuntimeBridge.PhotoBookPhoto photo) =>
        photo.PhotoId switch
        {
            "S-BANK" => "Схема старых мостков",
            "S-NOW" => "Бабай и әби за чаем",
            _ => photo.Title
        };

    internal static Texture2D? PhotoBookFrontTexture(string photoId, bool thumbnail = false)
    {
        var path = PhotoBookFrontImageResourcePath(photoId, thumbnail);
        return path is not null && ResourceLoader.Exists(path)
            ? ResourceLoader.Load<Texture2D>(path) : null;
    }

    internal static Texture2D? PhotoBookFrontTexture(RuntimeBridge? bridge, string photoId, bool thumbnail = false) =>
        photoId == "S-NOW" && bridge is not null && GodotObject.IsInstanceValid(bridge)
            && bridge.DevelopFamilyNowPhoto(thumbnail) is { } ownPhoto
                ? ownPhoto : PhotoBookFrontTexture(photoId, thumbnail);

    private void ShowPhotoBookPhoto(RuntimeBridge.PhotoBookPhoto photo)
    {
        ClearPhotoBookImages();
        if (PhotoBookFrontTexture(_bridge, photo.PhotoId) is { } frontImage)
        {
            _photoBookFrontImage.Texture = frontImage;
            if (photo.HasTideMark) _photoBookFrontImage.Material = WaterPrint.CloseUpMaterial(dried: true);
            _photoBookFrontImage.Visible = true;
            _photoBookComparisonRow.Visible = true;
        }
        var forestDiscovery = CurrentForestDiscovery();
        _photoBookTitle.Text = PhotoBookDisplayTitle(photo);
        _albumInscription = photo.PhotoId == "S-NOW" ? "Снимал Айдар" : forestDiscovery?.Title;
        var printedCaption = photo.PhotoId == "P-COMMON" && _bridge is { HasPrintedCommonPhoto: true } printer
            ? printer.PreparedCommonCaptionText().Trim() : string.Empty;
        // A signature belongs to the print it was written on, even after the last talk.
        var showCaption = printedCaption.Length > 0 && (_bridge is null
            || !PhotoWorldEpiloguePresence.HasRecordedBookResult(_bridge));
        if (printedCaption.Length > 0 && _photoBookFrontImage.Visible)
            _albumInscription = RuntimeBridge.CommonFrameCredit;
        else if (printedCaption.Length == 0 && _albumInscription is null
            && photo is { Mounted: true, BackRead: true, BackTextRu.Length: > 0 and <= 36 })
            _albumInscription = photo.BackTextRu;
        _loosePrint = photo is { Mounted: false, CanMount: true };
        if (_photoBookPlacementTween is null)
            _photoBookFrontImage.Rotation = _loosePrint && !_accessibility.ReducedMotion ? LoosePrintTilt : 0f;
        _photoBookFrontCard.Visible = _photoBookFrontImage.Visible;
        _photoBookFrontCard.QueueRedraw();
        _photoBookFrontImage.QueueRedraw();
        var placement = photo.Mounted ? "В альбоме" : "Ещё не вклеен";
        if (photo.WorldCompleted && forestDiscovery is null)
            placement = photo.PhotoId switch
            {
                "P-FOREST" when _bridge?.AskedShuraleAboutPhotographer == true =>
                    "Никто из троих не смотрит в объектив. Шурале говорит, что стоял за спиной у фотографа.",
                "P-FOREST" => "Узнал берёзу и жердь. За поворотом встретил Шурале.",
                "P-WATER" when _bridge?.MentionedRiverWoman == true && !WaterHomeResultPending(_bridge) =>
                    "Сказал әби про женщину у мостков. Она первым делом спросила, не полез ли я за ней в воду.",
                "P-WATER" => "Спуск за камышом, по ту сторону мостков. Отсюда его не разглядеть.",
                "P-HOUSE" => _bridge?.PhotoWorldFactObserved("golsina_author_conversation") == true
                    ? "Марат вынес стул для әби. А она забрала у него фотоаппарат."
                    : "В объективе — пустой стул под яблоней.",
                "P-COMMON" => string.Empty, // The page carries the player's actual note below.
                "P-CELLAR" => "Я убрал за әби шкатулку, а он — чашку.",
                _ => placement
            };
        var confirmedBank = photo.PhotoId is "P-WATER" or "S-BANK"
            && _bridge is { } bridge && HasConfirmedBankEvidence(bridge);
        if (confirmedBank)
            placement = photo.PhotoId == "S-BANK"
                ? "Вот и четыре доски у первой сваи. Спуск с той стороны, как ты и говорила, әби."
                : "Схема подтверждает спуск к старым мосткам.";
        // Source and full description are available on the enlarged print.
        // On the page keep only the consequence of a visit, not a catalogue entry.
        _photoBookPlacement.Text = photo is { PhotoId: "P-CELLAR", Mounted: false, CanMount: true }
            ? "Гөлсинә: «Бери оба. Шкатулку я всегда на полку ставила. А чашку вечно на столе забывала. Вон и круг остался.»"
            : !photo.Mounted && !photo.CanMount
            ? photo.OriginLabel ?? string.Empty
            : (photo.WorldCompleted && forestDiscovery is null || confirmedBank) ? placement : string.Empty;
        _photoBookPlacement.Visible = !string.IsNullOrWhiteSpace(_photoBookPlacement.Text);
        _photoBookFrontBrief.Text = photo.FrontBrief ?? string.Empty;
        if (photo.PhotoId == "P-WATER" && !photo.WorldCompleted && _bridge?.PhotoWorldFactObserved("home_water_place_told") == true)
            _photoBookFrontBrief.Text = "Әби попросила найти тропинку, по которой она спускалась к воде.";
        var mansurClue = photo.PhotoId == "P-FOREST" && _bridge is { } witness
            && YardMechanism.Flag(witness.SelectWorldProps(), Act1DemoRoot.MansurForestClue, "heard")
            ? "Бабай говорил, что с дороги у раздвоенной берёзы виден только конец жерди." : null;
        if (mansurClue is not null) _photoBookFrontBrief.Text += "\n\n" + mansurClue;
        _photoBookFrontBrief.Visible = (!_photoBookFrontImage.Visible
            || photo.PhotoId == "P-WATER" && !photo.WorldCompleted && !photo.BackRead && _bridge?.PhotoWorldFactObserved("home_water_place_told") == true)
            && !string.IsNullOrWhiteSpace(_photoBookFrontBrief.Text);
        RefreshPhotoBookComparison(photo);
        // Keep text-only backs in the spread. An authored reverse has its own
        // full-size reader, opened by the flip action even on the first read.
        _photoBookSeparator.Visible = _photoBookBackText.Visible =
            photo.BackRead && PhotoBookBackTexture(photo) is null;
        _photoBookBackText.Text = !photo.BackRead
            ? string.Empty
            : string.IsNullOrWhiteSpace(photo.BackTextRu)
                ? "На обороте пока нет записи."
                : photo.BackTextRu;
        if (forestDiscovery is not null)
        {
            // The complete account remains in the notebook. The album carries
            // the part of the conversation that changed the family caption.
            _photoBookForestDiscovery.Text = "Әби сразу узнала корень. А ведь она думала, что Марат снимал с дороги.";
            _photoBookForestDiscovery.Visible = true;
        }
        var commonNote = photo.PhotoId == "P-COMMON" ? _bridge?.CommonFrameNoteText(requireHillPrint: false) : null;
        var lines = showCaption && printedCaption != _albumInscription ? printedCaption : string.Empty;
        if (!string.IsNullOrEmpty(commonNote) && commonNote != printedCaption)
            lines += (lines.Length == 0 ? "" : "\n\n") + commonNote;
        _photoBookCommonNote.Text = lines;
        _photoBookCommonNote.Visible = lines.Length > 0;
        RefreshPhotoBookEpilogueResult(photo);
        RefreshPhotoBookCommonRelationsStudy();
        RefreshPhotoBookImageReaderAction(photo);
    }

    private void ClearPhotoBookImages()
    {
        ClearPhotoBookComparison();
        if (GodotObject.IsInstanceValid(_photoBookForestDiscovery))
        {
            _photoBookForestDiscovery.Text = string.Empty;
            _photoBookForestDiscovery.Visible = false;
        }
        if (GodotObject.IsInstanceValid(_photoBookCommonRelationsStudy))
        {
            _photoBookCommonRelationsStudy.Texture = null;
            _photoBookCommonRelationsStudy.Visible = false;
            _photoBookCommonRelationsInspectButton.Visible = false;
            _photoBookCommonRelationsInspectButton.Disabled = true;
        }
        if (GodotObject.IsInstanceValid(_photoBookInspectBackButton))
        {
            _photoBookInspectBackButton.Visible = false;
            _photoBookInspectBackButton.Disabled = true;
        }
        if (GodotObject.IsInstanceValid(_photoBookFrontImage))
        {
            _photoBookFrontImage.Texture = null;
            _photoBookFrontImage.Material = null;
            _photoBookFrontImage.Visible = false;
        }
    }

    private void RefreshPhotoBookComparison(RuntimeBridge.PhotoBookPhoto selected)
    {
        if (_photoBookSession is null || _bridge is not { } bridge
            || !ReferenceEquals(_photoBookSession, bridge.SessionIdentity)
            || selected.PhotoId is not ("P-FOREST" or "S-SCHOOL"))
        {
            return;
        }

        if (!HasSchoolPrintPair(_photoBookProjection) || _photoBookFrontImage.Texture is null)
        {
            if (ReferenceEquals(_photoBookImageReaderLaunchButton, _photoBookCompareSchoolButton))
                ClosePhotoBookImageReader();
            return;
        }

        var comparisonPhotoId = selected.PhotoId == "P-FOREST" ? "S-SCHOOL" : "P-FOREST";
        var comparisonImage = PhotoBookFrontTexture(comparisonPhotoId);
        if (comparisonImage is null)
            return;

        _photoBookSelectedPhotoLabel.Text = selected.PhotoId == "P-FOREST"
            ? "Семейный снимок"
            : "Школьная копия";
        _photoBookComparisonPhotoLabel.Text = comparisonPhotoId == "P-FOREST"
            ? "Семейный снимок"
            : "Школьная копия";
        _photoBookComparisonPhotoLabel.Visible = true;
        _photoBookComparisonImage.Texture = comparisonImage;
        _photoBookComparisonImage.Visible = true;
        _photoBookComparisonPhotoColumn.Visible = true;
        _photoBookComparisonHeading.Visible = true;
        _photoBookCompareSchoolButton.Visible = true;
        _photoBookSelectedPhotoLabel.Visible = true;
        _photoBookSharedLandmark.Visible = true;
    }

    private static bool HasSchoolPrintPair(IReadOnlyList<RuntimeBridge.PhotoBookPhoto> photos) =>
        photos.Any(photo => photo.PhotoId == "P-FOREST") && photos.Any(photo => photo.PhotoId == "S-SCHOOL");

    private void OpenSchoolPrintComparison()
    {
        if (_notesLoadInProgress || _photoBookActionBusy || !_photoBookCompareSchoolButton.IsVisibleInTree()
            || _photoBookSelectedId is not ("P-FOREST" or "S-SCHOOL")
            || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.IsQueuedForDeletion() || !bridge.CanInspectReceivedPhotoBook
            || bridge.SessionIdentity is not { } session || !ReferenceEquals(_photoBookSession, session)
            || !HasSchoolPrintPair(bridge.PhotoBookPhotos())
            || _photoBookFrontImage.Texture is not { } left)
            return;

        // Keep the spread's left-to-right order, even when opened from the school copy.
        var rightId = _photoBookSelectedId == "P-FOREST" ? "S-SCHOOL" : "P-FOREST";
        if (PhotoBookFrontImageResourcePath(rightId) is not { } path) return;
        OpenPhotoBookStudy(_photoBookCompareSchoolButton, "Семейный снимок и школьная копия",
            new DocumentImageContent(rightId, path, _photoBookSharedLandmark.Text),
            (left, _photoBookSelectedPhotoLabel.Text, _photoBookComparisonPhotoLabel.Text));
    }

    private void ClearPhotoBookComparison()
    {
        if (GodotObject.IsInstanceValid(_photoBookComparisonHeading))
            _photoBookComparisonHeading.Visible = false;
        if (GodotObject.IsInstanceValid(_photoBookCompareSchoolButton))
            _photoBookCompareSchoolButton.Visible = false;
        if (GodotObject.IsInstanceValid(_photoBookComparisonRow))
            _photoBookComparisonRow.Visible = false;
        if (GodotObject.IsInstanceValid(_photoBookSelectedPhotoLabel))
        {
            _photoBookSelectedPhotoLabel.Text = string.Empty;
            _photoBookSelectedPhotoLabel.Visible = false;
        }
        if (GodotObject.IsInstanceValid(_photoBookComparisonPhotoColumn))
            _photoBookComparisonPhotoColumn.Visible = false;
        if (GodotObject.IsInstanceValid(_photoBookComparisonPhotoLabel))
        {
            _photoBookComparisonPhotoLabel.Text = string.Empty;
            _photoBookComparisonPhotoLabel.Visible = false;
        }
        if (GodotObject.IsInstanceValid(_photoBookComparisonImage))
        {
            _photoBookComparisonImage.Texture = null;
            _photoBookComparisonImage.Visible = false;
        }
        if (GodotObject.IsInstanceValid(_photoBookSharedLandmark))
            _photoBookSharedLandmark.Visible = false;
    }

    private ResolvedJournalEntry? CurrentForestDiscovery()
    {
        if (_notesLoadInProgress || _photoBookSelectedId != "P-FOREST"
            || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.IsQueuedForDeletion() || !bridge.CanInspectReceivedPhotoBook
            || bridge.SessionIdentity is not { } session
            || !ReferenceEquals(_photoBookSession, session))
            return null;

        return bridge.JournalEntries().FirstOrDefault(entry =>
            StringComparer.Ordinal.Equals(entry.EntryId, ForestDiscoveryKnowledgeId)
            && entry.Status == "confirmed");
    }

    private DocumentImageContent? CurrentCommonRelationsStudy()
    {
        if (_notesLoadInProgress || _photoBookSelectedId != "P-COMMON"
            || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.IsQueuedForDeletion() || !bridge.IsPhotoWorldsCampaign
            || bridge.IsPhotoBookProjectionDeferred
            || bridge.SessionIdentity is not { } session
            || !ReferenceEquals(_photoBookSession, session)
            || !bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "P-COMMON"))
            return null;

        return bridge.PhotoWorldKnowledgeEntries()
            .FirstOrDefault(entry => StringComparer.Ordinal.Equals(entry.SourceId, CommonRelationsSourceId))
            ?.Images?.FirstOrDefault(image => StringComparer.Ordinal.Equals(image.AssetId, CommonRelationsStudyAssetId));
    }

    private void RefreshPhotoBookCommonRelationsStudy()
    {
        var study = CurrentCommonRelationsStudy();
        if (study is null || !ResourceLoader.Exists(study.ResourcePath)
            || ResourceLoader.Load<Texture2D>(study.ResourcePath) is not { } texture)
        {
            if (ReferenceEquals(_photoBookImageReaderLaunchButton, _photoBookCommonRelationsInspectButton))
                ClosePhotoBookImageReader();
            return;
        }
        _photoBookCommonRelationsStudy.Texture = texture;
        _photoBookCommonRelationsStudy.Visible = true;
        _photoBookCommonRelationsInspectButton.Visible = true;
        _photoBookCommonRelationsInspectButton.Disabled = false;
    }

    private void OpenSelectedPhotoBookCommonRelationsReader()
    {
        if (CurrentCommonRelationsStudy() is { } study)
            OpenPhotoBookStudy(_photoBookCommonRelationsInspectButton, "Мои наброски к общему кадру", study);
    }

    private void OpenPhotoBookStudy(Button source, string title, DocumentImageContent study,
        (Texture2D Image, string LeftCaption, string RightCaption)? comparison = null)
    {
        if (!_screen.Visible || !_photoBookPage.Visible || _tabs.CurrentTab != PhotoBookTabIndex
            || !ResourceLoader.Exists(study.ResourcePath)
            || ResourceLoader.Load<Texture2D>(study.ResourcePath) is null
            || _photoBookImageReader is not { } reader
            || _photoBookImageReaderBody is not { } body
            || _photoBookImageReaderHeader is not { } header)
            return;

        if (IsPhotoBookReturnConfirmationCurrent()) CancelPhotoBookReturn();
        CloseBookInspection();
        _fieldPrintCompare.Visible = false;
        body.Text = title + "\n\n" + study.Description;
        if (_photoBookImageReaderTitle is { } titleLabel) titleLabel.Text = title;
        reader.SetImages(new[] { study });
        if (comparison is { } pair) reader.CompareWith(pair.Image, pair.LeftCaption, pair.RightCaption);
        _photoBookImageReaderLaunchButton = source;
        _photoBookRightPane.Visible = false;
        if (_photoBookAlbumSplit is { } albumSplit && GodotObject.IsInstanceValid(albumSplit))
            albumSplit.Visible = false;
        header.Visible = true;
        RefreshCloseHint();
        reader.ShowPicture(true);
    }

    private void FocusPhotoBookPage()
    {
        if (_bookInspectionView is not null && _bookInspectionPanel.IsVisibleInTree())
        {
            _inspectionPoseButton?.GrabFocus();
            return;
        }
        if (_photoBookList.IsVisibleInTree())
        {
            _photoBookList.GrabFocus();
            _photoBookList.EnsureCurrentIsVisible();
            return;
        }
        if (_photoBookProjection.Count == 0)
        {
            if (_photoBookEmpty.IsVisibleInTree()) _photoBookEmpty.GrabFocus();
            return;
        }
        // With only one print there is no thumbnail column. Keep the requested
        // action reachable directly, without activating it on opening the page.
        var primary = _photoBookSelectedId == "S-BANK" ? _photoBookInspectFrontButton
            : _bridge is { } bridge && CurrentPlayerMission(bridge) is { } mission
                && mission.BookPhotoId == _photoBookSelectedId ? PhotoBookActionButton(mission.BookAction) : null;
        foreach (var button in new[] { primary, _photoBookMountButton, _photoBookInspectFrontButton,
                     _photoBookReadBackButton, _photoBookInspectBackButton, _photoBookEnterButton })
            if (button is { Disabled: false } && button.IsVisibleInTree())
            {
                button.GrabFocus();
                return;
            }
    }

    private static bool CanReadAndMount(RuntimeBridge.PhotoBookPhoto? photo) => photo is
        { PhotoId: "P-WATER" or "P-HOUSE", Mounted: false, CanMount: true, BackRead: false,
          CanReadBack: true, BackTextRu.Length: > 0 and <= 36 };

    private void RefreshPhotoBookActionButtons()
    {
        var currentProjection = !_notesLoadInProgress
            && _bridge is { } bridge
            && GodotObject.IsInstanceValid(bridge)
            && !bridge.IsQueuedForDeletion()
            && bridge.IsPhotoWorldsCampaign
            && bridge.SessionIdentity is { } session
            && ReferenceEquals(_photoBookSession, session);
        var selected = currentProjection
            ? _photoBookProjection.FirstOrDefault(photo => photo.PhotoId == _photoBookSelectedId)
            : null;
        var showReturn = currentProjection && _bridge?.IsPhotoBookReturnScene == true;
        if (!showReturn || !IsPhotoBookReturnConfirmationCurrent()) ClearPhotoBookReturnConfirmation();
        var confirming = _photoBookReturnSession is not null;
        _photoBookReadBackButton.Visible = !confirming && selected is { BackRead: false, CanReadBack: true };
        _photoBookMountButton.Visible = !confirming && selected is { Mounted: false, CanMount: true };
        _photoBookMountButton.Text = selected?.PhotoId == "S-BANK" ? "Вклеить схему"
            : CanReadAndMount(selected) ? "Прочесть и вклеить" : "Вклеить снимок";
        _photoBookInspectFrontButton.Visible = !confirming && selected is not null && !_photoBookInspectFrontButton.Disabled;
        _photoBookInspectBackButton.Visible = !confirming && selected is not null && !_photoBookInspectBackButton.Disabled;
        _photoBookReadBackButton.Disabled = _photoBookActionBusy || selected?.CanReadBack != true;
        _photoBookMountButton.Disabled = _photoBookActionBusy || selected?.CanMount != true;
        _photoBookCompareSchoolButton.Disabled = _photoBookActionBusy || !currentProjection;
        var showEntry = !showReturn && _bridge?.ActiveSceneId != PhotoWorldEpiloguePresence.EpilogueSceneId
            && selected is { Mounted: true }
            && (selected.PhotoId is "P-FOREST" or "P-WATER" or "P-HOUSE" or "P-COMMON" or "P-CELLAR" || selected.WorldCompleted);
        _photoBookEnterButton.Text = showReturn && _bridge is { } returnBridge
            ? _photoBookReturnSession is not null ? "Вернуться"
                : returnBridge.ResolveText("urman.fullgame:text/pw-label-forest-book-return")
            : selected?.WorldCompleted == true ? selected.PhotoId switch
            {
                "P-FOREST" => "Вернуться в лес",
                "P-WATER" => "Вернуться к мосткам",
                "P-HOUSE" => "Вернуться во двор",
                _ => "Вернуться в снимок"
            }
                : selected?.HasResumePoint == true ? "Продолжить снимок" : "Войти в снимок";
        _photoBookEnterButton.Visible = showEntry || showReturn;
        _photoBookEnterButton.Disabled = true;
        _photoBookEntryHint.Visible = false;
        _photoBookEntryHint.Text = string.Empty;
        if ((showEntry || showReturn) && _bridge is { } entryBridge)
        {
            string reason;
            var canEnter = showReturn
                ? entryBridge.CanReturnFromPhotoBook(out reason)
                : entryBridge.CanEnterPhotoBookPhoto(selected!.PhotoId, out reason);
            // A world action may finish while the reader stays open; retry
            // rechecks its live guards without polling narrative rules per frame.
            _photoBookEnterButton.Disabled = _photoBookActionBusy || (!showReturn && !canEnter);
            var needsCaption = !showReturn && !canEnter
                && selected is { PhotoId: "P-FOREST" or "P-WATER" or "P-HOUSE", BackRead: false, CanReadBack: true };
            if (!showReturn && !canEnter)
                _photoBookEnterButton.Visible = false;
            _photoBookEntryHint.Text = canEnter ? string.Empty : reason;
            // Before the book is on the table, the arrival objective already
            // knows whether to go home, greet Гөлсинә or put the book down.
            if (!canEnter && !showReturn && !_photoBookActionBusy && !entryBridge.NeedsPhysicalRecovery
                && selected?.PhotoId == "P-FOREST" && ArrivalMission(entryBridge) is { } arrival)
                _photoBookEntryHint.Text = arrival.Action;
            else if (!canEnter && selected?.PhotoId == "P-FOREST" && entryBridge.SchoolCopyRouteTracked
                && SchoolCopyMission(entryBridge) is { } school)
                _photoBookEntryHint.Text = school.Action;
            _photoBookEntryHint.Visible = _photoBookEntryHint.Text.Length > 0
                && (_photoBookPreparation.Text.Length == 0 || entryBridge.NeedsPhysicalRecovery || showReturn)
                && !needsCaption;
        }
        foreach (var action in new[] { _photoBookReadBackButton, _photoBookMountButton, _photoBookEnterButton })
            action.FocusMode = action.Disabled ? Control.FocusModeEnum.None : Control.FocusModeEnum.All;
        _photoBookPreparation.Visible = !confirming && !_photoBookEntryHint.Visible
            && _photoBookPreparation.Text.Length > 0 && !_photoBookEnterButton.Visible;
        _photoBookCompareSchoolButton.Visible = !confirming && _photoBookComparisonPhotoColumn.Visible
            && selected?.PhotoId is "P-FOREST" or "S-SCHOOL";
        // The tab strip is closer to the thumbnails than the action column.
        // Recompute the right-hand neighbour when the selected print changes.
        var firstAction = _photoBookEnterButton.GetParent().GetChildren().OfType<Button>()
            .FirstOrDefault(button => button.Visible && !button.Disabled);
        _photoBookList.FocusNeighborRight = firstAction is null ? new NodePath("") : _photoBookList.GetPathTo(firstAction);
        RefreshFocusedPhotoInspection();
    }

    internal bool HoldPhotoUntilClosed(RuntimeBridge bridge, object session, LoadingScreenUi transition)
    {
        if (!_photoBookActionBusy || !IsCurrentPhotoBookOperation(bridge, session)
            || !_screen.Visible || _photoTransition is not null) return false;
        _photoTransition = transition;
        return true;
    }

    private async Task EnterSelectedPhotoBookAsync()
    {
        if (_photoBookActionBusy || _notesLoadInProgress
            || _bridge is not { } bridge || bridge.SessionIdentity is not { } session
            || !IsCurrentPhotoBookOperation(bridge, session)
            || !_screen.Visible || _tabs.CurrentTab != PhotoBookTabIndex || !_photoBookPage.Visible) return;
        var returning = bridge.IsPhotoBookReturnScene;
        var entryPhotoId = _photoBookSelectedId;
        var matchedPrint = false;
        if (!returning && (entryPhotoId is null || !IsCurrentMountedPhotoCard(bridge, session, entryPhotoId))) return;
        var firstWaterEntry = !returning && entryPhotoId == "P-WATER"
            && _photoBookProjection.Any(photo => photo is { PhotoId: "P-WATER", WorldCompleted: false, HasResumePoint: false });
        var firstCourtyardEntry = !returning && entryPhotoId == "P-HOUSE"
            && _photoBookProjection.Any(photo => photo is { PhotoId: "P-HOUSE", WorldCompleted: false, HasResumePoint: false });
        var firstHillEntry = !returning && entryPhotoId == "P-COMMON"
            && _photoBookProjection.Any(photo => photo is { PhotoId: "P-COMMON", WorldCompleted: false, HasResumePoint: false });
        string reason;
        var canAct = returning
            ? bridge.CanReturnFromPhotoBook(out reason)
            : bridge.CanEnterPhotoBookPhoto(entryPhotoId!, out reason);
        if (!canAct)
        {
            RefreshPhotoBookActionButtons();
            _photoBookActionStatus.Text = reason;
            return;
        }

        if (returning && !IsPhotoBookReturnConfirmationCurrent())
        {
            _photoBookReturnBridge = bridge;
            _photoBookReturnSession = session;
            _photoBookReturnSourceScene = bridge.ActiveSceneId;
            var destination = bridge.PhotoBookReturnDestination();
            _photoBookReturnConfirmation.Text = destination is null
                ? "Выйти из снимка? Найденное сохранится."
                : $"Вернуться {destination}? Найденное сохранится.";
            _photoBookReturnConfirmation.Visible = true;
            _photoBookReturnCancel.Visible = true;
            RefreshCloseHint();
            _photoBookActionStatus.Text = string.Empty;
            RefreshPhotoBookActionButtons();
            RefreshBookInspection();
            return;
        }

        ClearPhotoBookReturnConfirmation();
        var visibilityGeneration = _photoBookVisibilityGeneration;
        bool CurrentUi() => visibilityGeneration == _photoBookVisibilityGeneration
            && IsCurrentPhotoBookOperation(bridge, session);
        _photoBookActionBusy = true;
        var closed = false;
        var transitionStatus = returning ? "Выхожу из снимка…" : "Вхожу в снимок…";
        _photoBookActionStatus.Text = transitionStatus;
        RefreshPhotoBookActionButtons();
        try
        {
            var returnOutcome = returning
                ? await bridge.ReturnFromPhotoBookAsync()
                : RuntimeBridge.PhotoBookReturnOutcome.Failed;
            var entered = returning
                ? returnOutcome == RuntimeBridge.PhotoBookReturnOutcome.ReturnedAndSaved
                : await bridge.EnterPhotoBookPhotoAsync(entryPhotoId!);
            if (!CurrentUi() || bridge.IsPhotoBookProjectionDeferred) return;
            if (returning && returnOutcome == RuntimeBridge.PhotoBookReturnOutcome.ReturnedSaveFailed)
            {
                RefreshPhotoBookPage();
                var gamepad = FindPlayer()?.CurrentInputDevice == "gamepad";
                var closeHint = InputBindingService.ActionHint("ui_cancel", gamepad);
                var pauseHint = InputBindingService.ActionHint("pause", gamepad);
                _photoBookActionStatus.Text = $"Вы вышли из снимка, но автосохранение не удалось. Закройте альбом {closeHint}, откройте меню {pauseHint} и выберите «Сохранить».";
                return;
            }
            if (entered)
            {
                closed = await CloseAsync(session, visibilityGeneration);
                if (closed && !returning && GetTree().GetFirstNodeInGroup("zone_manager") is Main main)
                {
                    if (entryPhotoId == "P-FOREST" && main.GetNodeOrNull<W01Controller>("ZoneHost/W01") is { } forest)
                        matchedPrint = forest.TryRevealForestPrint();
                    else if (firstWaterEntry && main.GetNodeOrNull<W02Controller>("ZoneHost/W02") is { } river)
                        matchedPrint = river.TryRevealWaterPrint();
                    else if (firstCourtyardEntry && main.GetNodeOrNull<W03Controller>("ZoneHost/W03") is { } courtyard)
                        matchedPrint = courtyard.TryRevealCourtyardPrint();
                    else if (firstHillEntry && FindPlayer() is { ReducedMotion: false } player
                        && main.GetNodeOrNull<Node3D>("ZoneHost/W04/Anchors/C00") is { } entry
                        && player.GlobalPosition.DistanceSquaredTo(entry.GlobalPosition) <= .25f)
                    {
                        player.MatchPrintLens(38f, pitch: -3f);
                        matchedPrint = true;
                    }
                }
                return;
            }
            RefreshPhotoBookPage();
            if (returning && bridge.ActiveSceneId == "urman.fullgame:scene/pw-home")
            {
                _photoBookActionStatus.Text = "Не удалось подготовить место возвращения. Сохранение не обновлено.";
                return;
            }
            if (!returning && bridge.PhotoVisitPreparationCancelled)
            {
                _photoBookActionStatus.Text = "Переход отменён. Можно продолжить рассматривать книгу.";
                return;
            }
            canAct = returning
                ? bridge.CanReturnFromPhotoBook(out reason)
                : bridge.CanEnterPhotoBookPhoto(entryPhotoId!, out reason);
            _photoBookActionStatus.Text = canAct
                ? returning ? "Не удалось выйти из снимка. Попробуйте ещё раз."
                    : "Не удалось войти в снимок. Попробуйте ещё раз."
                : reason;
        }
        catch (Exception exception)
        {
            GD.PushWarning($"Photo book entry failed: {exception.GetType().Name}");
            if (!CurrentUi()) return;
            RefreshPhotoBookPage();
            _photoBookActionStatus.Text = returning
                ? "Не удалось выйти из снимка. Попробуйте ещё раз."
                : "Не удалось войти в снимок. Попробуйте ещё раз.";
        }
        finally
        {
            _photoBookActionBusy = false;
            if (_photoTransition is { } print && IsInstanceValid(print))
            {
                if (closed) print.RevealWorld(matchedPrint);
                else print.Hide();
            }
            _photoTransition = null;
            if (GodotObject.IsInstanceValid(this) && IsInsideTree())
            {
                // A scene change can hide the journal before the await returns.
                // Clear only the progress line, preserving errors and save warnings.
                if (_photoBookActionStatus.Text == transitionStatus)
                    _photoBookActionStatus.Text = string.Empty;
                RefreshPhotoBookActionButtons();
                var focus = _focusedPhotoInspection && _focusedPhotoEntry is { } entry
                    ? entry : _photoBookEnterButton;
                if (CurrentUi() && _screen.Visible && focus.IsVisibleInTree() && !focus.Disabled)
                    focus.GrabFocus();
            }
        }
    }

    private bool IsPhotoBookReturnConfirmationCurrent() =>
        _photoBookReturnBridge is { } bridge
        && _photoBookReturnSession is { } session
        && IsCurrentPhotoBookOperation(bridge, session)
        && _screen.Visible && _tabs.CurrentTab == PhotoBookTabIndex && _photoBookPage.Visible
        && bridge.IsPhotoBookReturnScene
        && StringComparer.Ordinal.Equals(_photoBookReturnSourceScene, bridge.ActiveSceneId);

    private void CancelPhotoBookReturn()
    {
        ClearPhotoBookReturnConfirmation();
        RefreshPhotoBookActionButtons();
        RefreshBookInspection();
        _photoBookEnterButton.GrabFocus();
    }

    private void ClearPhotoBookReturnConfirmation()
    {
        var wasOpen = _photoBookReturnSession is not null;
        _photoBookReturnBridge = null;
        _photoBookReturnSession = null;
        _photoBookReturnSourceScene = null;
        if (GodotObject.IsInstanceValid(_photoBookReturnConfirmation)) _photoBookReturnConfirmation.Visible = false;
        if (GodotObject.IsInstanceValid(_photoBookReturnCancel)) _photoBookReturnCancel.Visible = false;
        if (wasOpen && IsInsideTree()) RefreshCloseHint();
    }

    private bool IsCurrentPhotoBookOperation(RuntimeBridge bridge, object session) =>
        GodotObject.IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion()
        && GodotObject.IsInstanceValid(bridge) && !bridge.IsQueuedForDeletion()
        && !_notesLoadInProgress
        && ReferenceEquals(_bridge, bridge)
        && ReferenceEquals(bridge.SessionIdentity, session)
        && ReferenceEquals(_photoBookSession, session);

    private bool IsCurrentMountedPhotoCard(RuntimeBridge bridge, object session, string photoId) =>
        IsCurrentPhotoBookOperation(bridge, session)
        && _screen.Visible
        && _tabs.CurrentTab == PhotoBookTabIndex
        && _photoBookPage.Visible
        && StringComparer.Ordinal.Equals(_photoBookSelectedId, photoId)
        && _photoBookProjection.Any(photo => photo.PhotoId == photoId && photo.Mounted);

    private void CancelPhotoBookPlacementAnimation()
    {
        _photoBookPlacementGeneration++;
        if (_photoBookPlacementTween is { } tween && GodotObject.IsInstanceValid(tween)) tween.Kill();
        _photoBookPlacementTween = null;
        if (!GodotObject.IsInstanceValid(_photoBookFrontImage)) return;
        _photoBookFrontImage.Scale = Vector2.One;
        _photoBookFrontImage.Rotation = _loosePrint && !_accessibility.ReducedMotion ? LoosePrintTilt : 0f;
        _photoBookFrontImage.QueueRedraw();
    }

    private void StartPhotoBookPlacementAnimation(RuntimeBridge bridge, object session, string photoId)
    {
        if (!IsCurrentMountedPhotoCard(bridge, session, photoId)) return;
        CancelPhotoBookPlacementAnimation();
        if (_accessibility.ReducedMotion || !_photoBookFrontImage.Visible) return;
        var generation = _photoBookPlacementGeneration;
        var print = _photoBookFrontImage;
        print.Rotation = LoosePrintTilt;
        print.Scale = new Vector2(1.035f, 1.035f);
        var tween = CreateTween().SetParallel();
        _photoBookPlacementTween = tween;
        tween.TweenProperty(print, "rotation", 0f, .32)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(print, "scale", Vector2.One, .38)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tween.Finished += () =>
        {
            if (generation == _photoBookPlacementGeneration) CancelPhotoBookPlacementAnimation();
        };
    }

    private async Task PerformPhotoBookActionAsync(bool readBack)
    {
        if (_photoBookActionBusy || _notesLoadInProgress
            || _bridge is not { } bridge || !bridge.IsPhotoWorldsCampaign
            || bridge.SessionIdentity is not { } session
            || !ReferenceEquals(_photoBookSession, session))
            return;

        var photo = _photoBookProjection.FirstOrDefault(item => item.PhotoId == _photoBookSelectedId);
        if (photo is null || (readBack ? !photo.CanReadBack : !photo.CanMount)) return;

        var photoId = photo.PhotoId;
        var physicalFlip = _focusedPhotoInspection;
        var visibilityGeneration = _photoBookVisibilityGeneration;
        _photoBookActionBusy = true;
        _photoBookActionStatus.Text = readBack ? "Читаю оборот…" : "Вклеиваю снимок…";
        RefreshPhotoBookActionButtons();
        var completed = false;
        try
        {
            completed = readBack
                ? await bridge.ReadPhotoBookBackAsync(photoId)
                : await bridge.MountPhotoBookPhotoAsync(photoId, readBack: CanReadAndMount(photo));
            if (!IsCurrentPhotoBookOperation(bridge, session)) return;

            RefreshPhotoBookPage();
            if (_photoBookSelectedId == photoId)
                _photoBookActionStatus.Text = completed
                    ? string.Empty
                    : readBack ? "Не удалось прочитать оборот. Попробуйте ещё раз."
                    : "Не удалось вклеить снимок. Попробуйте ещё раз.";
        }
        catch (Exception exception)
        {
            GD.PushWarning($"Photo book action failed: {exception.GetType().Name}");
            if (!IsCurrentPhotoBookOperation(bridge, session)) return;

            RefreshPhotoBookPage();
            if (_photoBookSelectedId == photoId)
                _photoBookActionStatus.Text = readBack
                    ? "Не удалось прочитать оборот. Попробуйте ещё раз."
                    : "Не удалось вклеить снимок. Попробуйте ещё раз.";
            return;
        }
        finally
        {
            _photoBookActionBusy = false;
            if (GodotObject.IsInstanceValid(this) && IsInsideTree()) RefreshPhotoBookActionButtons();
        }
        if (!completed || visibilityGeneration != _photoBookVisibilityGeneration
            || !IsCurrentPhotoBookOperation(bridge, session) || !_screen.Visible
            || _tabs.CurrentTab != PhotoBookTabIndex || _photoBookSelectedId != photoId
            || _focusedPhotoInspection || _photoBookImageReaderHeader?.Visible == true) return;

        if (!readBack)
        {
            if (!photo.Mounted && IsCurrentMountedPhotoCard(bridge, session, photoId))
            {
                StartPhotoBookPlacementAnimation(bridge, session, photoId);
                FocusPhotoBookPage();
                if (_photoBookProjection.Count > 1) FocusPhotoBookMission(bridge, photoId);
            }
            return;
        }

        // The physical reader handles its own flip. In the album show the
        // inscription immediately, even when the reverse is below the fold.
        OpenSelectedPhotoBookBackReader();
        if (_photoBookImageReaderHeader?.Visible == true)
        {
            if (!physicalFlip) UiFoley.Play(_foley, "prints");
            if (_photoBookMountButton is { Visible: true, Disabled: false }
                && CurrentPlayerMission(bridge) is { BookAction: PlayerBookAction.Mount } next
                && next.BookPhotoId == photoId)
                _photoBookImageReaderLaunchButton = _photoBookMountButton;
            _photoBookImageReaderReturnButton?.GrabFocus();
        }
        else
            Callable.From(() =>
            {
                if (visibilityGeneration == _photoBookVisibilityGeneration
                    && IsCurrentPhotoBookOperation(bridge, session) && _photoBookSelectedId == photoId
                    && _photoBookBackText.IsVisibleInTree())
                {
                    _photoBookScroll.EnsureControlVisible(_photoBookBackText);
                    if (!physicalFlip) UiFoley.Play(_foley, "prints");
                }
            }).CallDeferred();
    }
}
