using Godot;

namespace Urman.Godot;

public partial class JournalUi
{
    private static readonly Color JournalPaperBase = new("211d19");
    private static readonly Color JournalGold = new("dfbc80");
    private Button _journalTasksButton = null!;
    private Button[] _journalNavigation = [];
    private readonly Dictionary<int, Button> _journalPages = new();
    private Button ActiveJournalSection => _journalPages.GetValueOrDefault(_tabs.CurrentTab, _journalTasksButton);

    private void FocusJournalNavigation()
    {
        if (ActiveJournalSection is { } section && section.IsVisibleInTree()) section.GrabFocus();
    }

    private void BuildJournalNavigation()
    {
        var header = _book.GetNode<HBoxContainer>("Layout/Header");
        header.GetNode<Label>("Heading").Hide();
        header.AddThemeConstantOverride("separation", UrmanUiTheme.Space.M);
        // Keep all usable sections in view. Allow the last ones to wrap
        // instead of shrinking the labels or cutting off custom bindings.
        var sections = new HFlowContainer { Name = "Sections", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        sections.AddThemeConstantOverride("h_separation", UrmanUiTheme.Space.S);
        sections.AddThemeConstantOverride("v_separation", UrmanUiTheme.Space.Xs);
        header.AddChild(sections);
        header.MoveChild(_close, -1);
        foreach (var page in new[] { 0, 1, 2, 3, 4, 5, 6, PhotoBookTabIndex })
        {
            var button = new Button { Name = $"Section{page}", Text = _tabs.GetTabTitle(page) };
            sections.AddChild(button);
            _journalPages.Add(page, button);
            button.Pressed += () =>
            {
                if (_tabs.CurrentTab == page) FocusCurrentPage();
                else _tabs.CurrentTab = page;
            };
        }
        _journalTasksButton = _journalPages[2];
        _journalNavigation = [.. _journalPages.Values, _close];
        foreach (var button in _journalNavigation)
        {
            // A separate focus mark must not replace the section underline
            // or reset the neutral style when moving to the page below.
            button.SetMeta("urmanFocusBound", true);
            button.FocusMode = Control.FocusModeEnum.All;
            button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
            button.CustomMinimumSize = new Vector2(0, 52);
            if (button == _close) continue;
            button.ThemeTypeVariation = UrmanUiTheme.ChoiceButton;
            button.AddThemeFontOverride("font", UrmanUiTheme.BodyBoldFont);
            button.AddThemeFontSizeOverride("font_size", 26);
            button.Draw += () =>
            {
                if (button != ActiveJournalSection) return;
                var y = button.Size.Y - 2;
                button.DrawLine(new Vector2(8, y), new Vector2(button.Size.X - 8, y),
                    _accessibility.HighContrast ? UrmanUiTheme.HighContrast.Focus : JournalGold,
                    _accessibility.HighContrast ? 4 : 3);
            };
        }

        // Register last, after every page has updated its visibility.
        _tabs.TabChanged += _ =>
        {
            RefreshJournalNavigation();
            if (_screen.Visible) FocusCurrentPage();
        };
        PrepareJournalSections();
    }

    private void PrepareJournalSections()
    {
        _journalPages[1].Visible = _bridge is not { IsPhotoWorldsCampaign: true };
        RefreshJournalNavigation();
    }

    private void RefreshJournalNavigation()
    {
        foreach (var (index, button) in _journalPages)
        {
            button.Text = _tabs.GetTabTitle(index);
            button.TooltipText = _tabs.GetTabTooltip(index);
            button.AccessibilityDescription = button == ActiveJournalSection ? "Текущий раздел" : "";
            button.QueueRedraw();
        }
    }

    private void ApplyJournalBacking()
    {
        if (_focusedPhotoInspection) return;
        var high = _accessibility.HighContrast;
        var panel = UrmanUiTheme.PlateBox(high ? UrmanUiTheme.HighContrast.Ink : JournalPaperBase,
            high ? UrmanUiTheme.HighContrast.Line : default, high ? 2 : 0,
            marginX: UrmanUiTheme.Space.Xl, marginY: UrmanUiTheme.Space.L);
        panel.SetCornerRadiusAll(6);
        _book.AddThemeStyleboxOverride("panel", panel);
    }

    private void ApplyJournalNavigation()
    {
        ApplyJournalBacking();
        var high = _accessibility.HighContrast;
        var colours = UrmanUiTheme.Colours(_accessibility);
        var ink = high ? colours.Focus : JournalGold;
        var normal = UrmanUiTheme.PlateBox(Colors.Transparent, marginX: 12);
        var hover = UrmanUiTheme.PlateBox(ink with { A = high ? .20f : .10f }, marginX: 12);
        var focus = UrmanUiTheme.PlateBox(ink with { A = .08f }, ink, high ? 3 : 0, marginX: 12);
        if (!high) focus.BorderWidthLeft = 3;
        focus.SetCornerRadiusAll(5);
        hover.SetCornerRadiusAll(5);
        foreach (var button in _journalNavigation)
        {
            button.AddThemeStyleboxOverride("normal", normal);
            button.AddThemeStyleboxOverride("hover", hover);
            button.AddThemeStyleboxOverride("pressed", hover);
            button.AddThemeStyleboxOverride("hover_pressed", hover);
            button.AddThemeStyleboxOverride("focus", focus);
            button.AddThemeColorOverride("font_color", button == _close && !high ? UrmanUiTheme.Paper : colours.Text);
            button.AddThemeColorOverride("font_focus_color", colours.Text);
            button.AddThemeColorOverride("font_hover_color", colours.Text);
            button.AddThemeColorOverride("font_pressed_color", colours.Text);
            button.AddThemeColorOverride("font_hover_pressed_color", colours.Text);
        }
    }

    private bool _photoTaskPage;
    private MarginContainer _taskMargins = null!;
    private HBoxContainer _taskSpread = null!;
    private Control _taskPicture = null!;
    private Texture2D? _taskPrint;
    private Texture2D? _taskPaperStock;
    private string? _taskPhotoId;
    private Color? _taskEnvelope;
    private readonly StyleBoxFlat _taskPrintPaper = new()
    {
        BgColor = new Color("f0e8d8"), ShadowColor = new Color(0, 0, 0, .56f),
        ShadowSize = 18, ShadowOffset = new Vector2(3, 10)
    };

    private void BuildTaskSpread()
    {
        // Keep the scene's TaskList and the original focus-following scroll.
        // Both the hint and the school route remain in the text column.
        var page = _tasks;
        page.GetParent<Control>().SizeFlagsVertical = page.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _taskMargins = new MarginContainer { Name = "Page", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        page.AddChild(_taskMargins);
        _taskSpread = new HBoxContainer { Name = "Spread" };
        _taskMargins.AddChild(_taskSpread);
        _tasks = new VBoxContainer { Name = "Instructions", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _taskSpread.AddChild(_tasks);
        _taskPicture = new Control
        {
            Name = "Illustration", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 320)
        };
        _taskSpread.AddChild(_taskPicture);
        _taskPicture.VisibilityChanged += RefreshTaskPrint;
        _taskPicture.Resized += _taskPicture.QueueRedraw;
        _taskPicture.Draw += DrawTaskPrint;
    }

    private void FitTaskSpread()
    {
        var large = _accessibility.TextScale > 1.25;
        _taskMargins.AddThemeConstantOverride("margin_left", _photoTaskPage ? (large ? 40 : 72) : 0);
        _taskMargins.AddThemeConstantOverride("margin_right", _photoTaskPage ? 40 : 0);
        _taskMargins.AddThemeConstantOverride("margin_top", _photoTaskPage ? 24 : 0);
        _taskMargins.AddThemeConstantOverride("margin_bottom", _photoTaskPage ? 76 : 0);
        _taskSpread.AddThemeConstantOverride("separation", large ? 36 : 64);
        _tasks.SizeFlagsStretchRatio = large ? 1.35f : 1.05f;
        _tasks.SizeFlagsVertical = _photoTaskPage ? Control.SizeFlags.ShrinkCenter : Control.SizeFlags.Fill;
        _tasks.AddThemeConstantOverride("separation", _photoTaskPage ? 22 : 8);
    }

    private void PrepareTaskSpread(PlayerMission? mission)
    {
        _photoTaskPage = _bridge is { IsPhotoWorldsCampaign: true };
        FitTaskSpread();
        if (!_photoTaskPage)
        {
            _taskPicture.Hide();
            return;
        }
        _taskEnvelope = mission?.Id switch
        {
            "water-source" => new Color("dfc8a0"),
            "house-source" => new Color("94bccf"),
            _ => null
        };
        var wanted = _bridge?.CurrentPhotoBookVisitPhotoId ?? mission?.BookPhotoId ?? (mission?.Id switch
        {
            "forest-family-caption" or "school-source" or "school-permission" => "P-FOREST",
            "first-return-talk" => _photoBookProjection.Any(item => item is { PhotoId: "P-FOREST", WorldCompleted: true })
                ? "P-FOREST" : "P-WATER",
            "water-return-talk" or "bank-visit" or "bank-source" or "bank-copy" => "P-WATER",
            "bank-piles" or "bank-verify" => "S-BANK",
            "photographer-source" or "photographer-permission" => "P-HOUSE",
            "photographer-talk" or "photographer-verify" => "S-PHOTOGRAPHER",
            "epilogue-talk" or "epilogue-exit" or "campaign-finished" => "S-NOW",
            _ => null
        });
        // Asking for a copy follows inspection of the original in its envelope.
        // Only these two tasks can show a front outside the acquired album.
        _taskPhotoId = _photoBookProjection.FirstOrDefault(item => item.PhotoId == wanted)?.PhotoId
            ?? (mission?.Id switch
            {
                "water-permission" => "P-WATER",
                "house-permission" => "P-HOUSE",
                _ => null
            });
        if (_taskPicture.Visible) RefreshTaskPrint();
        else _taskPicture.Show();
    }

    private void RefreshTaskPrint()
    {
        _taskPicture.Material = null;
        if (!_taskPicture.IsVisibleInTree())
        {
            _taskPrint = _taskPaperStock = null;
            return;
        }
        _taskPrint = null;
        _taskPicture.AccessibilityName = "";
        if (_taskPhotoId is { } id && _bridge is { } bridge
            && _photoBookSession is { } session && IsCurrentPhotoBookOperation(bridge, session))
        {
            var photo = _photoBookProjection.FirstOrDefault(item => item.PhotoId == id);
            var title = photo?.Title ?? (id switch
            {
                "P-WATER" when bridge.PhotoWorldFactObserved("water_photo_found") => "Снимок у мостков",
                "P-HOUSE" when bridge.PhotoWorldFactObserved("house_print_found") => "Снимок семейного двора",
                _ => null
            });
            if (title is not null && PhotoBookFrontTexture(bridge, id) is { } front)
            {
                _taskPrint = front;
                if (photo?.HasTideMark == true) _taskPicture.Material = WaterPrint.CloseUpMaterial(dried: true);
                _taskPicture.AccessibilityName = title;
            }
        }
        _taskPrint ??= ResourceLoader.Load<Texture2D>("res://assets/textures/ui/act1_menu_winter_v1.png");
        _taskPaperStock ??= ResourceLoader.Exists(LeafStock) ? ResourceLoader.Load<Texture2D>(LeafStock) : null;
        _taskPicture.QueueRedraw();
    }

    private void DrawTaskPrint()
    {
        if (_taskPrint is not { } photo) return;
        var canvas = _taskPicture;
        var room = new Vector2(canvas.Size.X, Mathf.Min(canvas.Size.Y, _overview.Size.Y - 100));
        if (room.X < 120 || room.Y < 120) return;
        var size = photo.GetSize();
        if (size.X <= 0 || size.Y <= 0) return;
        var pad = Mathf.Clamp(room.X * .034f, 10, 24);
        size *= Mathf.Min((room.X * .91f - 2 * pad) / size.X, (room.Y * .81f - 3 * pad) / size.Y);
        var centre = room * .5f;
        if (_taskEnvelope is not null) centre.Y -= size.Y * .085f;
        canvas.DrawSetTransform(centre, Mathf.DegToRad(3.5f));
        var print = new Rect2(-size * .5f, size);
        var paper = print.Grow(pad).GrowIndividual(0, 0, 0, pad * .9f);
        canvas.DrawStyleBox(_taskPrintPaper, paper);
        if (_taskPaperStock is { } grain)
            canvas.DrawTextureRect(grain, paper, false, new Color(1f, .97f, .92f, .4f));
        canvas.DrawTextureRect(photo, print, false);

        // The unopened envelope is the actual landmark on the table.
        // Show its colour without revealing the print inside it.
        if (_taskEnvelope is { } colour)
        {
            var width = Mathf.Min(size.X * .54f, size.Y * .9f);
            var half = new Vector2(width * .5f, width * .275f);
            canvas.DrawSetTransform(centre + new Vector2(-size.X * .21f, size.Y * .47f), Mathf.DegToRad(-8));
            var envelope = new Rect2(-half, half * 2);
            canvas.DrawStyleBox(_taskPrintPaper, envelope);
            canvas.DrawRect(envelope, colour);
            var fold = new Vector2(0, half.Y * .26f);
            var topRight = new Vector2(half.X, -half.Y);
            canvas.DrawColoredPolygon(new[] { envelope.Position, topRight, fold }, colour.Lightened(.17f));
            canvas.DrawPolyline(new[] { envelope.Position, fold, topRight }, colour.Darkened(.26f), 2f, true);
            canvas.DrawLine(-topRight, fold, colour.Darkened(.18f), 1.5f, true);
            canvas.DrawLine(half, fold, colour.Darkened(.18f), 1.5f, true);
            if (_taskPaperStock is { } fibre)
                canvas.DrawTextureRect(fibre, envelope, false, new Color(1, 1, 1, .2f));
        }
        canvas.DrawSetTransform(Vector2.Zero);
    }
}
