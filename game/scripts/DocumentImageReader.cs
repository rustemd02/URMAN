using Godot;

namespace Urman.Godot;

/// <summary>
/// Shared presentation for paper, archive and saved journal images. It does not
/// own input capture, document effects or a second modal: the enclosing reader
/// keeps those contracts, including closing back to the unchanged world view.
/// </summary>
public partial class DocumentImageReader : VBoxContainer
{
    private const string ImageNavigationHint = "Колесо — масштаб; перетаскивание или стрелки — сдвиг изображения";
    internal void ShowCanvasTooltip(bool visible) => _canvas.TooltipText = visible ? ImageNavigationHint : string.Empty;
    private RichTextLabel _body = null!;
    private HBoxContainer _tabs = null!;
    private VBoxContainer _picturePage = null!;
    private Control _canvas = null!;
    private TextureRect _picture = null!;
    private Control _referenceCanvas = null!;
    private Control _currentCanvas = null!;
    private TextureRect _referencePicture = null!;
    private HBoxContainer _comparisonCaptions = null!;
    private Label _referenceCaption = null!;
    private Label _currentCaption = null!;
    private bool _comparing;
    private bool _familyPhotoLayout;
    private const int PrintBorder = 8;
    private const int PrintGap = 2 * PrintBorder + UrmanUiTheme.Space.Xl;
    private const int CanvasMinimumHeight = 80;
    private Button _textTab = null!;
    private Button _imageTab = null!;
    private Button _previous = null!;
    private Button _next = null!;
    private Button _descriptionToggle = null!;
    private string _descriptionLabel = "Описание изображения";
    private Texture2D? _reversePaper;
    private Texture2D? _fieldPrintPaper;
    private bool _reverseHighContrast;
    private RichTextLabel _description = null!;
    private Label _counter = null!;
    private IReadOnlyList<DocumentImageContent> _images = [];
    private int _index;
    private float _zoom = 1;
    private Vector2 _pan;
    private bool _dragging;

    public int ImageCount => _images.Count;
    public bool ShowingImage => Visible && _picturePage.Visible;
    public bool ComparingImages => _comparing;
    public string? ActiveAssetId => _images.Count == 0 ? null : _images[_index].AssetId;
    public float ZoomFactor => _zoom;
    public Texture2D? DisplayedTexture => _picture.Texture;

    public static DocumentImageReader Attach(RichTextLabel body)
    {
        // Returning from the image is also a keyboard reading action. Some
        // enclosing scenes leave the body with accessibility-only focus.
        body.FocusMode = FocusModeEnum.All;
        var parent = body.GetParent();
        var reader = new DocumentImageReader
        {
            Name = "DocumentImages", _body = body, Visible = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkBegin
        };
        parent.AddChild(reader);
        parent.MoveChild(reader, body.GetIndex());
        return reader;
    }

    public override void _Ready()
    {
        _tabs = new HBoxContainer { Name = "Tabs" };
        AddChild(_tabs);
        _textTab = ButtonIn(_tabs, "Text", "Текст", () => ShowPicture(false));
        _imageTab = ButtonIn(_tabs, "Image", "Изображение", () => ShowPicture(true));
        _picturePage = new VBoxContainer { Name = "PicturePage", Visible = false,
            SizeFlagsVertical = SizeFlags.ExpandFill };
        AddChild(_picturePage);
        var tools = new HBoxContainer { Name = "Tools" };
        _picturePage.AddChild(tools);
        _previous = ButtonIn(tools, "Previous", "‹", () => SelectImage(_index - 1));
        _counter = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Center };
        tools.AddChild(_counter);
        _next = ButtonIn(tools, "Next", "›", () => SelectImage(_index + 1));
        ButtonIn(tools, "ZoomOut", "−", () => Zoom(1 / 1.4f));
        ButtonIn(tools, "Fit", "Уместить", ResetView);
        ButtonIn(tools, "ZoomIn", "+", () => Zoom(1.4f));
        _comparisonCaptions = new HBoxContainer { Name = "ComparisonCaptions", Visible = false,
            MouseFilter = MouseFilterEnum.Ignore };
        _comparisonCaptions.AddThemeConstantOverride("separation", 12);
        _referenceCaption = new Label { Name = "ReferenceCaption", AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        _currentCaption = new Label { Name = "CurrentCaption", AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        _comparisonCaptions.AddChild(_referenceCaption);
        _comparisonCaptions.AddChild(_currentCaption);
        _picturePage.AddChild(_comparisonCaptions);
        _canvas = new Control { Name = "ImageCanvas", ClipContents = true,
            SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, CanvasMinimumHeight), MouseFilter = MouseFilterEnum.Stop,
            FocusMode = FocusModeEnum.All,
            TooltipText = ImageNavigationHint };
        _picturePage.AddChild(_canvas);
        _picture = new TextureRect { Name = "Image", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore,
            TextureFilter = TextureFilterEnum.LinearWithMipmaps };
        _referenceCanvas = new Control { Name = "ReferenceCanvas", ClipContents = true, Visible = false,
            MouseFilter = MouseFilterEnum.Ignore };
        _currentCanvas = new Control { Name = "CurrentCanvas", ClipContents = true,
            MouseFilter = MouseFilterEnum.Ignore };
        _canvas.AddChild(_referenceCanvas);
        _canvas.AddChild(_currentCanvas);
        _referencePicture = new TextureRect { Name = "ReferenceImage", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore,
            TextureFilter = TextureFilterEnum.LinearWithMipmaps };
        _referenceCanvas.AddChild(_referencePicture);
        _currentCanvas.AddChild(_picture);
        _canvas.Resized += LayoutPicture;
        _canvas.GuiInput += CanvasInput;
        _descriptionToggle = ButtonIn(_picturePage, "Describe", _descriptionLabel, () =>
        {
            _description.Visible = !_description.Visible;
            _descriptionToggle.Text = _description.Visible ? "Скрыть описание" : _descriptionLabel;
        });
        _description = new RichTextLabel { Name = "Description", Visible = false, ScrollActive = true,
            CustomMinimumSize = new Vector2(0, 100), FocusMode = FocusModeEnum.All };
        _picturePage.AddChild(_description);
    }

    // Only the family album opts in. Documents keep the original controls,
    // paths, tab order and caption below the image.
    internal void UseFamilyPhotoLayout()
    {
        _familyPhotoLayout = true;
        _tabs.Hide();
        _descriptionLabel = "Описание снимка";
        _descriptionToggle.Text = _descriptionLabel;
        var tools = _picturePage.GetNode<HBoxContainer>("Tools");
        _picturePage.MoveChild(tools, _canvas.GetIndex());
        _descriptionToggle.Reparent(tools, false);
        tools.MoveChild(_descriptionToggle, 0);
        tools.AddThemeConstantOverride("separation", UrmanUiTheme.Space.S);
        _picturePage.AddThemeConstantOverride("separation", 12);
        var fit = tools.GetNode<Button>("Fit");
        fit.Text = "Целиком";
        fit.TooltipText = fit.AccessibilityName = "Показать снимок целиком";
        var smaller = tools.GetNode<Button>("ZoomOut");
        smaller.TooltipText = smaller.AccessibilityName = "Отдалить";
        var bigger = tools.GetNode<Button>("ZoomIn");
        bigger.TooltipText = bigger.AccessibilityName = "Приблизить";
        foreach (var button in new[] { _descriptionToggle, smaller, fit, bigger })
        {
            button.ThemeTypeVariation = UrmanUiTheme.ChoiceButton;
            button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
            button.AddThemeFontSizeOverride("font_size", button == smaller || button == bigger ? 26 : 22);
        }
        _description.AddThemeFontSizeOverride("normal_font_size", 22);

        // The labels belong to the pair, not to the header. Let the HBox
        // wrap either caption at the width of its half of the spread.
        _comparisonCaptions.Reparent(_canvas, false);
        _comparisonCaptions.AddThemeConstantOverride("separation", PrintGap);
        foreach (var caption in new[] { _referenceCaption, _currentCaption })
        {
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            caption.AddThemeFontOverride("font", UrmanUiTheme.BodyBoldFont);
            caption.AddThemeFontSizeOverride("font_size", UrmanUiTheme.Size.WorldPrompt);
        }
        _comparisonCaptions.MinimumSizeChanged += LayoutPicture;

        // Draw outside the fitted rectangles so neither the photograph nor a
        // handwritten edge loses a pixel. At magnification the mount is offscreen.
        var edge = UrmanUiTheme.PaperBox(0, 0);
        _picturePage.Draw += () =>
        {
            if (_picture.Texture is null) return;
            Rect2 Bounds(Control pane, TextureRect print) =>
                new(_canvas.Position + pane.Position + print.Position, print.Size);
            var current = Bounds(_currentCanvas, _picture);
            if (_comparing && _fieldPrintPaper is { } stock)
            {
                DrawFieldPrintSpread(stock, Bounds(_referenceCanvas, _referencePicture), current);
                return;
            }
            if (_zoom > 1f) return;
            if (_comparing)
                _picturePage.DrawStyleBox(edge, Bounds(_referenceCanvas, _referencePicture).Grow(PrintBorder));
            _picturePage.DrawStyleBox(edge, current.Grow(PrintBorder));
        };
        _canvas.ItemRectChanged += _picturePage.QueueRedraw;
        _comparisonCaptions.ItemRectChanged += _picturePage.QueueRedraw;
        _picture.ItemRectChanged += _picturePage.QueueRedraw;
        _picture.Draw += DrawPrintReverse;
        _referencePicture.ItemRectChanged += _picturePage.QueueRedraw;
    }

    internal void PresentFieldPrintSpread(Texture2D paper, bool highContrast, float textScale)
    {
        if (!_familyPhotoLayout || !_comparing) return;
        _fieldPrintPaper = paper;
        StyleFieldPrintCaptions(highContrast, textScale);
        _picturePage.QueueRedraw();
    }

    internal void StyleFieldPrintCaptions(bool highContrast, float textScale)
    {
        if (_fieldPrintPaper is null) return;
        _referenceCaption.LabelSettings = _currentCaption.LabelSettings = new LabelSettings
        {
            Font = highContrast ? UrmanUiTheme.BodyBoldFont : UrmanUiTheme.HandFont,
            FontColor = highContrast ? Colors.Black : UrmanUiTheme.NotebookInk,
            FontSize = Mathf.RoundToInt((highContrast ? 27 : 36) * Mathf.Clamp(textScale, .8f, 1.6f))
        };
    }

    private void DrawFieldPrintSpread(Texture2D stock, Rect2 reference, Rect2 current)
    {
        // Wrap the fitted prints and their live captions, not the full screen.
        // The gutter is already reserved by LayoutComparisonPictures.
        var top = Mathf.Max(-PrintBorder,
            Mathf.Min(reference.Position.Y, current.Position.Y) - _canvas.Position.Y - UrmanUiTheme.Space.L);
        var bottom = Mathf.Min(_canvas.Size.Y, _comparisonCaptions.GetRect().End.Y + UrmanUiTheme.Space.M);
        if (bottom <= top || _canvas.Size.X < PrintGap) return;
        var half = _canvas.Size.X * .5f + UrmanUiTheme.Space.L;
        var page = new Rect2(_canvas.Position + new Vector2(-UrmanUiTheme.Space.L, top), new Vector2(half, bottom - top));
        _picturePage.DrawRect(new Rect2(page.Position + new Vector2(2, 4), new Vector2(half * 2, page.Size.Y)),
            new Color("806849"));
        JournalUi.DrawAlbumLeaf(_picturePage, page, stock);
        JournalUi.DrawAlbumLeaf(_picturePage, new Rect2(page.Position + Vector2.Right * half, page.Size), stock, right: true);
        if (_zoom > 1f) return;
        JournalUi.DrawAlbumMount(_picturePage, reference, PrintBorder, loose: true);
        // Keep the entire diagonal of each corner in the white rim behind the image.
        JournalUi.DrawAlbumMount(_picturePage, current, PrintBorder, loose: false, cornerWidth: 2 * (PrintBorder + 3));
    }

    // Use the same authored caption and zoomable print bounds as the SVG.
    // The album checks ownership, BackRead and the exact caption before calling.
    internal void PresentPrintReverse(Texture2D paper, bool highContrast)
    {
        if (!_familyPhotoLayout || _images.Count != 1 || _picture.Texture is null) return;
        _reversePaper = paper;
        _reverseHighContrast = highContrast;
        _descriptionToggle.Text = _descriptionLabel = "Печатный текст";
        _picture.QueueRedraw();
    }

    private void DrawPrintReverse()
    {
        if (_reversePaper is null || _images.Count != 1 || _picture.Texture is null) return;
        var inscription = _images[0].Description;
        var size = _picture.Size;
        if (size.X < 12 || size.Y < 8 || string.IsNullOrWhiteSpace(inscription)) return;
        var rect = new Rect2(Vector2.Zero, size);
        _picture.DrawRect(rect, new Color("f5eddb"));
        _picture.DrawTextureRect(_reversePaper, rect, false, new Color(1f, .97f, .91f, .46f));
        var font = _reverseHighContrast ? UrmanUiTheme.BodyBoldFont : UrmanUiTheme.HandFont;
        var px = Mathf.Max(1, Mathf.RoundToInt(size.Y * (_reverseHighContrast ? .102f : .141f)));
        var width = font.GetStringSize(inscription, fontSize: px).X;
        if (width > .84f * size.X) px = Mathf.Max(1, Mathf.FloorToInt(px * .84f * size.X / width));
        // A short note rests just above the middle of the card. The enlarged
        // text option remains a selectable, scalable transcription.
        _picture.DrawSetTransform(size * new Vector2(.5f, .47f), _reverseHighContrast ? 0f : -.035f);
        _picture.DrawString(font, new Vector2(-size.X * .5f, font.GetAscent(px) * .32f),
            inscription, HorizontalAlignment.Center, size.X, px, new Color(_reverseHighContrast ? "211c16" : "444656"));
        _picture.DrawSetTransform(Vector2.Zero);
    }

    public void SetImages(IReadOnlyList<DocumentImageContent>? images)
    {
        _reversePaper = null;
        if (_familyPhotoLayout) _descriptionLabel = "Описание снимка";
        _images = images ?? [];
        _dragging = false;
        ClearComparison();
        _picture.Texture = null;
        _picture.Material = null;
        _description.Text = string.Empty;
        _description.Visible = false;
        _descriptionToggle.Text = _descriptionLabel;
        _picturePage.Visible = false;
        _body.Visible = true;
        SizeFlagsVertical = SizeFlags.ShrinkBegin;
        Visible = _images.Count > 0;
        _textTab.Disabled = true;
        _imageTab.Disabled = false;
        if (_images.Count > 0) SelectImage(0);
    }

    public void CompareWith(DocumentImageContent reference, string currentCaption)
    {
        if (_images.Count != 1 || _picture.Texture is null) return;
        ClearComparison();
        if (!ResourceLoader.Exists(reference.ResourcePath)
            || ResourceLoader.Load<Texture2D>(reference.ResourcePath) is not { } texture)
        {
            GD.PushWarning($"Comparison image is missing from the game: {reference.AssetId} ({reference.ResourcePath})");
            LayoutPicture();
            return;
        }
        CompareWith(texture, reference.Description, currentCaption);
    }

    // An enclosing acquired-photo reader may supply pixels stored in its save.
    // SetImages and SelectImage replace the texture for the next document/page.
    internal void OverrideImageTexture(Texture2D texture, Material? material = null)
    {
        if (_images.Count != 1) return;
        ClearComparison();
        _picture.Texture = texture;
        _picture.Material = material;
        ResetView();
    }

    public void CompareWith(Texture2D texture, string referenceCaption, string currentCaption)
    {
        if (_images.Count != 1 || _picture.Texture is null) return;
        _referencePicture.FlipH = false;
        _referencePicture.Texture = texture;
        _referenceCaption.Text = referenceCaption;
        _currentCaption.Text = currentCaption;
        _comparing = true;
        _referenceCanvas.Visible = _comparisonCaptions.Visible = true;
        ResetView();
    }

    private void ClearComparison()
    {
        if (_fieldPrintPaper is not null)
        {
            _fieldPrintPaper = null;
            _referenceCaption.LabelSettings = _currentCaption.LabelSettings = null;
            _picturePage.QueueRedraw();
        }
        _comparing = false;
        _referencePicture.FlipH = false;
        _referencePicture.Texture = null;
        _referenceCanvas.Visible = false;
        _comparisonCaptions.Visible = false;
        if (_familyPhotoLayout) _canvas.CustomMinimumSize = new Vector2(0, CanvasMinimumHeight);
        _referenceCaption.Text = _currentCaption.Text = string.Empty;
    }

    public void ShowPicture(bool visible)
    {
        if (_images.Count == 0) return;
        _body.Visible = !visible;
        _picturePage.Visible = visible;
        SizeFlagsVertical = visible ? SizeFlags.ExpandFill : SizeFlags.ShrinkBegin;
        _textTab.Disabled = !visible;
        _imageTab.Disabled = visible;
        if (visible) _canvas.GrabFocus();
        else _body.GrabFocus();
        LayoutPicture();
    }

    private void SelectImage(int index)
    {
        if (_images.Count == 0) return;
        _index = Mathf.Clamp(index, 0, _images.Count - 1);
        var image = _images[_index];
        _picture.Material = null;
        _description.Text = image.Description;
        _counter.Text = _images.Count > 1 ? $"{_index + 1} / {_images.Count}" : string.Empty;
        _previous.Visible = _next.Visible = _images.Count > 1;
        _previous.Disabled = _index == 0;
        _next.Disabled = _index == _images.Count - 1;
        // Only enlarge the face of the council copy. The sketch's own inset
        // has extra pile marks, so pair the river view with the surveyed plan.
        const string riverView = "res://assets/textures/photobook/s-bank-front-v2.png";
        _picture.Texture = ResourceLoader.Load<Texture2D>(image.ResourcePath);
        if (_images.Count == 1 && !_comparing && image.AssetId == "S-BANK"
            && image.ResourcePath == JournalUi.SBankFrontImagePath && _picture.Texture is not null
            && ResourceLoader.Exists(riverView) && ResourceLoader.Load<Texture2D>(riverView) is { } sketch)
        {
            // From BankEntry the row recedes to the right. Mirror only the
            // painted view inside the sheet, clear of its lettering and edges.
            CompareWith(new AtlasTexture { Atlas = sketch, Region = new Rect2(36, 118, 1052, 856), FilterClip = true },
                "Вид с берега", "Схема мостков");
            _referencePicture.FlipH = true;
            return;
        }
        if (_picture.Texture is null)
        {
            GD.PushError($"Document image is missing from the game: {image.AssetId} ({image.ResourcePath})");
            _description.Text = "Изображение недоступно.\n\n" + image.Description;
            _description.Visible = true;
        }
        ResetView();
    }

    private void ResetView()
    {
        _zoom = 1;
        _pan = Vector2.Zero;
        LayoutPicture();
    }

    public void Zoom(float multiplier)
    {
        var previous = _zoom;
        _zoom = Mathf.Clamp(_zoom * multiplier, 1, 5);
        _pan *= _zoom / previous;
        LayoutPicture();
    }

    private void LayoutPicture()
    {
        if (_picture.Texture is not { } texture || _canvas.Size.X <= 0 || _canvas.Size.Y <= 0) return;
        if (_comparing && _referencePicture.Texture is { } reference)
        {
            LayoutComparisonPictures(texture, reference);
            return;
        }
        _currentCanvas.Position = Vector2.Zero;
        _currentCanvas.Size = _canvas.Size;
        var natural = texture.GetSize();
        var fit = Mathf.Min(_canvas.Size.X / natural.X, _canvas.Size.Y / natural.Y);
        var size = natural * fit * _zoom;
        var limit = new Vector2(Mathf.Max(0, (size.X - _canvas.Size.X) * .5f),
            Mathf.Max(0, (size.Y - _canvas.Size.Y) * .5f));
        _pan = new Vector2(Mathf.Clamp(_pan.X, -limit.X, limit.X), Mathf.Clamp(_pan.Y, -limit.Y, limit.Y));
        _picture.Size = size;
        _picture.Position = (_canvas.Size - size) * .5f + _pan;
    }

    private void LayoutComparisonPictures(Texture2D current, Texture2D reference)
    {
        var gap = _familyPhotoLayout ? PrintGap : 12;
        var viewport = new Vector2(Mathf.Max(1, (_canvas.Size.X - gap) * .5f), _canvas.Size.Y);
        const int captionOffset = PrintBorder + UrmanUiTheme.Space.S;
        if (_familyPhotoLayout)
        {
            // Reserve the actual scaled line height(s) even with the description open.
            _comparisonCaptions.Size = new Vector2(_canvas.Size.X, _comparisonCaptions.GetCombinedMinimumSize().Y);
            var reserved = _comparisonCaptions.Size.Y + captionOffset;
            _canvas.CustomMinimumSize = new Vector2(0, CanvasMinimumHeight + reserved);
            viewport.Y = Mathf.Max(1, viewport.Y - reserved);
        }
        _referenceCanvas.Size = _currentCanvas.Size = viewport;
        _referenceCanvas.Position = Vector2.Zero;
        _currentCanvas.Position = new Vector2(viewport.X + gap, 0);
        var currentNatural = current.GetSize();
        var referenceNatural = reference.GetSize();
        var currentSize = currentNatural * Mathf.Min(viewport.X / currentNatural.X, viewport.Y / currentNatural.Y) * _zoom;
        var referenceSize = referenceNatural * Mathf.Min(viewport.X / referenceNatural.X, viewport.Y / referenceNatural.Y) * _zoom;
        var currentLimit = new Vector2(Mathf.Max(0, (currentSize.X - viewport.X) * .5f),
            Mathf.Max(0, (currentSize.Y - viewport.Y) * .5f));
        var referenceLimit = new Vector2(Mathf.Max(0, (referenceSize.X - viewport.X) * .5f),
            Mathf.Max(0, (referenceSize.Y - viewport.Y) * .5f));
        var limit = new Vector2(Mathf.Max(currentLimit.X, referenceLimit.X), Mathf.Max(currentLimit.Y, referenceLimit.Y));
        _pan = new Vector2(Mathf.Clamp(_pan.X, -limit.X, limit.X), Mathf.Clamp(_pan.Y, -limit.Y, limit.Y));
        // Shared fractional pan keeps both edges reachable even when the two prints have different proportions.
        var fraction = new Vector2(limit.X > 0 ? _pan.X / limit.X : 0, limit.Y > 0 ? _pan.Y / limit.Y : 0);
        _picture.Size = currentSize;
        _picture.Position = (viewport - currentSize) * .5f + fraction * currentLimit;
        _referencePicture.Size = referenceSize;
        _referencePicture.Position = (viewport - referenceSize) * .5f + fraction * referenceLimit;
        if (_familyPhotoLayout)
        {
            // Align visible lower edges without cropping the wider print.
            // Once a photo fills its pane, only the shared pan moves its pixels.
            var height = Mathf.Min(viewport.Y, Mathf.Max(currentSize.Y, referenceSize.Y));
            _picture.Position += Vector2.Down * (height - Mathf.Min(viewport.Y, currentSize.Y)) * .5f;
            _referencePicture.Position += Vector2.Down * (height - Mathf.Min(viewport.Y, referenceSize.Y)) * .5f;
            _comparisonCaptions.Position = new Vector2(0, (viewport.Y + height) * .5f + captionOffset);
        }
    }

    private void CanvasInput(InputEvent input)
    {
        if (input is InputEventMouseButton mouse)
        {
            if (mouse.ButtonIndex == MouseButton.Left) { _dragging = mouse.Pressed; _canvas.GrabFocus(); }
            else if (mouse.Pressed && mouse.ButtonIndex == MouseButton.WheelUp) Zoom(1.25f);
            else if (mouse.Pressed && mouse.ButtonIndex == MouseButton.WheelDown) Zoom(.8f);
            else return;
        }
        else if (input is InputEventMouseMotion motion && _dragging)
        {
            _pan += motion.Relative;
            LayoutPicture();
        }
        else if (_zoom > 1 && input.IsPressed())
        {
            var previousPan = _pan;
            if (input.IsAction("ui_left")) _pan.X += 48;
            else if (input.IsAction("ui_right")) _pan.X -= 48;
            else if (input.IsAction("ui_up")) _pan.Y += 48;
            else if (input.IsAction("ui_down")) _pan.Y -= 48;
            else return;
            LayoutPicture();
            // At the edge, let ordinary directional focus reach the reader buttons.
            if (_pan == previousPan) return;
        }
        else return;
        _canvas.AcceptEvent();
    }

    private static Button ButtonIn(Node parent, string name, string label, Action pressed)
    {
        var button = new Button { Name = name, Text = label, CustomMinimumSize = new Vector2(44, 44),
            FocusMode = FocusModeEnum.All };
        parent.AddChild(button);
        button.Pressed += pressed;
        return button;
    }
}
