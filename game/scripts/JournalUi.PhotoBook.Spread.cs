using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

public partial class JournalUi
{
    private string? _albumInscription;
    private const float LoosePrintTilt = -.052f;
    private bool _loosePrint;
    internal const string LeafStock = "res://assets/textures/painterly/book_paper_fibers_v1_albedo.png";

    private VBoxContainer BuildAlbumLeaf()
    {
        var leaf = _photoBookFrontCard;
        var stock = ResourceLoader.Exists(LeafStock) ? ResourceLoader.Load<Texture2D>(LeafStock) : null;
        var padding = UrmanUiTheme.PlateBox(Colors.Transparent, marginX: 54, marginY: 52);
        padding.ContentMarginBottom = 100;
        leaf.AddThemeStyleboxOverride("panel", padding);
        leaf.Draw += () =>
        {
            var size = leaf.Size;
            if (size.X < 64 || size.Y < 64) return;
            var page = new Rect2(0, 0, size.X - 5, size.Y - 6);
            leaf.DrawRect(new Rect2(5, 6, page.Size), new Color("806849"));
            leaf.DrawRect(new Rect2(2, 3, page.Size), new Color("b19c77"));
            DrawAlbumLeaf(leaf, page, stock);
        };
        var body = new VBoxContainer { Name = "Prints" };
        body.AddThemeConstantOverride("separation", 20);
        leaf.AddChild(body);
        return body;
    }

    internal static void DrawAlbumLeaf(CanvasItem leaf, Rect2 page, Texture2D? stock, bool right = false)
    {
        leaf.DrawRect(page, new Color(right ? "e2d4b8" : "dbc9a6"));
        if (stock is not null)
            leaf.DrawTextureRect(stock, page, false, right
                ? new Color(1f, .99f, .96f, .73f) : new Color(1f, .97f, .92f, .77f));
        // The outer edges are loose sheets. The inner edge is gathered under the binding.
        for (var i = 0; i < 28; i++)
        {
            var shade = .33f * Mathf.Pow(1f - i / 28f, 3f);
            var x = right ? page.Position.X + i : page.End.X - i - 1f;
            leaf.DrawRect(new Rect2(x, page.Position.Y, 1, page.Size.Y), new Color(.17f, .11f, .06f, shade));
        }
        var crease = right ? page.Position.X + 21 : page.End.X - 21;
        leaf.DrawLine(new Vector2(crease, page.Position.Y), new Vector2(crease, page.End.Y),
            new Color(.31f, .23f, .14f, .28f), 1.4f);
    }

    internal static void DrawAlbumMount(CanvasItem print, Rect2 bounds, float border, bool loose,
        float cornerWidth = 40f)
    {
        var edge = bounds.Grow(border);
        print.DrawRect(edge.Grow(2f), new Color(.23f, .14f, .08f, .25f), false, 4f);
        print.DrawRect(bounds.Grow(border * .5f), new Color("fff7e6"), false, border);
        if (loose)
        {
            print.DrawLine(edge.Position + new Vector2(4, edge.Size.Y + 4), edge.End + new Vector2(5, 4),
                new Color(.15f, .08f, .03f, .26f), 7f);
            return;
        }
        foreach (var corner in new[] { new Vector2(-1, -1), new Vector2(1, -1),
            new Vector2(1, 1), new Vector2(-1, 1) })
        {
            var o = edge.GetCenter() + (edge.Size * .5f + new Vector2(3, 3)) * corner;
            var w = Mathf.Min(cornerWidth, bounds.Size.X * .11f);
            var a = o - new Vector2(corner.X * w, 0);
            var b = o - new Vector2(0, corner.Y * w);
            print.DrawColoredPolygon(new[] { o, a, b }, new Color("543b2c"));
            print.DrawLine(a, b, new Color("a1815d"), 2, true);
        }
    }

    private void FrameAlbumPrint(TextureRect print)
    {
        // KeepAspectCentered can leave margins on either axis. Attach the
        // mounts and inscription to the actual print, not the texture control.
        print.Draw += () =>
        {
            if (print.Texture is not { } photo) return;
            var size = photo.GetSize();
            if (size.X <= 0 || size.Y <= 0) return;
            size *= Mathf.Min(print.Size.X / size.X, print.Size.Y / size.Y);
            if (size.X < 40 || size.Y < 40) return;
            var bounds = new Rect2((print.Size - size) * .5f, size);
            var border = _photoBookComparisonPhotoColumn.Visible ? 7f : 14f;
            var loose = print == _photoBookFrontImage && (_loosePrint || _photoBookPlacementTween is not null);
            DrawAlbumMount(print, bounds, border, loose);
            if ((loose && _photoBookSelectedId != "P-COMMON") || print != _photoBookFrontImage
                || _photoBookComparisonPhotoColumn.Visible || string.IsNullOrWhiteSpace(_albumInscription)) return;
            var font = _accessibility.HighContrast ? UrmanUiTheme.BodyBoldFont : UrmanUiTheme.HandFont;
            var px = Mathf.RoundToInt((_accessibility.HighContrast ? 29 : 43)
                * Mathf.Clamp((float)_accessibility.TextScale, .8f, 1.6f));
            var width = font.GetStringSize(_albumInscription, fontSize: px).X;
            if (width > print.Size.X) px = Mathf.FloorToInt(px * print.Size.X / width);
            print.DrawString(font, new Vector2(0, bounds.End.Y + border + 19 + font.GetAscent(px)),
                _albumInscription, HorizontalAlignment.Center, print.Size.X, px, new Color("35281e"));
        };
    }

    private void FinishAlbumLayout(VBoxContainer actions)
    {
        _photoBookList.AddThemeStyleboxOverride("panel", UrmanUiTheme.PlateBox(
            new Color(0, 0, 0, .13f), marginX: 6, marginY: 8));
        _photoBookList.AddThemeConstantOverride("v_separation", 16);
        _photoBookList.AddThemeConstantOverride("h_separation", 0);
        _photoBookTitle.AddThemeFontOverride("font", UrmanUiTheme.TitleFont);
        _photoBookTitle.AddThemeConstantOverride("line_spacing", 2);
        foreach (var label in new[] { _photoBookSelectedPhotoLabel, _photoBookComparisonPhotoLabel,
            _photoBookComparisonHeading })
        {
            label.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            label.AddThemeColorOverride("font_color", UrmanUiTheme.NotebookInk);
            label.AddThemeFontOverride("font", UrmanUiTheme.BodyBoldFont);
            label.AddThemeFontSizeOverride("font_size", 23);
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        }
        foreach (var label in new[] { _photoBookPlacement, _photoBookFrontBrief, _photoBookSharedLandmark,
            _photoBookBackText, _photoBookPreparation, _photoBookForestDiscovery, _photoBookCommonNote,
            _photoBookEntryHint, _photoBookReturnConfirmation, _photoBookActionStatus, _photoBookEmpty })
        {
            label.AddThemeFontOverride("font", UrmanUiTheme.BodyFont);
            label.AddThemeFontSizeOverride("font_size", 25);
            label.AddThemeConstantOverride("line_spacing", 5);
        }
        foreach (var child in actions.GetChildren().OfType<Button>())
        {
            child.Alignment = HorizontalAlignment.Left;
            child.FocusNeighborLeft = child.GetPathTo(_photoBookList);
            child.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            child.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
            child.CustomMinimumSize = new Vector2(0, 60);
            child.AddThemeFontOverride("font", UrmanUiTheme.BodyBoldFont);
            child.AddThemeFontSizeOverride("font_size", 25);
            child.SetMeta("urmanFocusBound", true);
            child.Draw += () => DrawAlbumAction(child);
        }
    }

    private void ApplyPhotoBookPresentation(AccessibilitySettingsSnapshot settings)
    {
        if (!GodotObject.IsInstanceValid(_photoBookFrontCard)) return;
        _photoBookImageReader?.StyleFieldPrintCaptions(settings.HighContrast, (float)settings.TextScale);
        var strong = settings.HighContrast;
        var accent = new Color(strong ? "ffdc94" : "dfbc80");
        var text = new Color(strong ? "fffaf0" : "f2e7d3");
        _photoBookTitle.AddThemeFontOverride("font", strong ? UrmanUiTheme.BodyBoldFont : UrmanUiTheme.TitleFont);
        _photoBookTitle.AddThemeFontSizeOverride("font_size",
            Mathf.RoundToInt((strong ? 40 : 52) * (float)settings.TextScale));
        _photoBookTitle.AddThemeColorOverride("font_color", text);
        _photoBookForestDiscovery.AddThemeColorOverride("font_color", text);
        if (_photoBookPlacementTween is null)
            _photoBookFrontImage.Rotation = _loosePrint && !settings.ReducedMotion ? LoosePrintTilt : 0f;
        _photoBookFrontImage.QueueRedraw();
        _photoBookComparisonImage.QueueRedraw();
        var index = UrmanUiTheme.PlateBox(Colors.Transparent, accent, strong ? 4 : 3, marginX: 6, marginY: 6);
        _photoBookList.AddThemeStyleboxOverride("selected", index);
        _photoBookList.AddThemeStyleboxOverride("selected_focus", index);
        foreach (var action in _photoBookEnterButton.GetParent().GetChildren().OfType<Button>())
        {
            StyleBoxFlat Line(Color fill, int edge)
            {
                var plate = UrmanUiTheme.PlateBox(fill, accent, marginY: 11);
                plate.ContentMarginLeft = 64;
                plate.BorderWidthLeft = edge;
                return plate;
            }
            action.AddThemeStyleboxOverride("normal", Line(Colors.Transparent, 0));
            action.AddThemeStyleboxOverride("hover", Line(new Color(1, .83f, .53f, .10f), 3));
            action.AddThemeStyleboxOverride("pressed", Line(new Color(1, .83f, .53f, .18f), 4));
            action.AddThemeStyleboxOverride("focus", Line(new Color(1, .83f, .53f, .10f), strong ? 6 : 4));
            action.AddThemeStyleboxOverride("disabled", Line(Colors.Transparent, 0));
            action.AddThemeColorOverride("font_color", text);
            foreach (var mode in new[] { "font_focus_color", "font_hover_color", "font_pressed_color" })
                action.AddThemeColorOverride(mode, accent);
        }
    }

    private void DrawAlbumAction(Button action)
    {
        var tint = new Color(_accessibility.HighContrast ? "ffdc94" : "dfbc80");
        var centre = new Vector2(33, action.Size.Y / 2);
        Vector2 At(float x, float y) => centre + new Vector2(x, y);
        void Stroke(params Vector2[] points) => action.DrawPolyline(points, tint, 2.3f, true);
        if (action == _photoBookInspectFrontButton)
        {
            action.DrawArc(At(-3, -3), 9, 0, Mathf.Tau, 28, tint, 2.3f, true);
            Stroke(At(4, 4), At(12, 12));
        }
        else if (action == _photoBookReadBackButton || action == _photoBookInspectBackButton)
        {
            Stroke(At(-11, 0), At(-11, -9), At(11, -9), At(11, 0));
            action.DrawArc(At(0, 0), 11, 0, Mathf.Pi, 20, tint, 2.3f, true);
            Stroke(At(-15, 5), At(-11, 0), At(-5, 4));
        }
        else if (action == _bookInspectionToggle || action == _bookInspectionGripToggle)
        {
            Stroke(At(-12, -9), At(-5, -9), At(0, -6), At(5, -9), At(12, -9),
                At(12, 8), At(5, 8), At(0, 11), At(-5, 8), At(-12, 8), At(-12, -9));
            Stroke(At(0, -6), At(0, 11));
        }
        else if (action == _photoBookEnterButton || action == _photoBookReturnCancel)
        {
            var d = action == _photoBookReturnCancel ? -1 : 1;
            Stroke(At(-10 * d, 0), At(11 * d, 0));
            Stroke(At(2 * d, -9), At(11 * d, 0), At(2 * d, 9));
        }
        else
        {
            action.DrawRect(new Rect2(At(-12, -9), new Vector2(24, 18)), tint, false, 2.3f);
            if (action == _photoBookMountButton)
            {
                Stroke(At(0, -5), At(0, 5));
                Stroke(At(-5, 0), At(5, 0));
            }
            else Stroke(At(-8, 5), At(-2, -2), At(4, 4), At(9, -1));
        }
    }
}
