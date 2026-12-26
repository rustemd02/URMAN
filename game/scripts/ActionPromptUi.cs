using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

// One key and its immediate effect. The parent owns focus, timing and input.
internal partial class ActionPromptUi : CenterContainer
{
    internal enum Symbol { None, Walk, Look, Door, Talk, Album, Phone, Photo, Ignition, ParkingBrake, Brake, Steering, Bag, Camera }

    private readonly PanelContainer _plate = new();
    private readonly HBoxContainer _row = new();
    private readonly PanelContainer _keycap = new() { SizeFlagsVertical = SizeFlags.ShrinkCenter };
    private readonly Label _key = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Control _icon = new() { SizeFlagsVertical = SizeFlags.ShrinkCenter };
    private readonly Label _caption = new();
    private Symbol _symbol;
    private Color _tint;
    private float _scale;
    private string? _binding;
    private string? _action;

    public ActionPromptUi()
    {
        AnchorLeft = 0;
        AnchorRight = 1;
        AnchorTop = AnchorBottom = 1f;
        OffsetLeft = OffsetRight = OffsetBottom = 0;
        OffsetTop = -56;
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Begin;
        Visible = false;
        AddChild(_plate);
        _plate.AddChild(_row);
        _row.AddChild(_keycap);
        _keycap.AddChild(_key);
        _row.AddChild(_icon);
        _row.AddChild(_caption);
        foreach (var item in new Control[] { this, _plate, _row, _keycap, _key, _icon, _caption })
            item.MouseFilter = MouseFilterEnum.Ignore;
        _icon.Draw += DrawSymbol;
    }

    internal static Symbol ForTarget(string id, string? prompt = null)
    {
        // The camera reuses both the strap and conversation interaction IDs.
        if (prompt == W01Controller.ForestFieldPrintPrompt
            || id == "urman.fullgame:interaction/pw-take-now-photo") return Symbol.Camera;
        if (id.EndsWith("-permission", StringComparison.Ordinal)) return Symbol.Talk;
        if (id is "urman.fullgame:interaction/pw-enter-house" or "urman.fullgame:interaction/pw-enter-river"
            or "urman.fullgame:interaction/pw-enter-cellar" or "urman.fullgame:interaction/pw-enter-common")
            return Symbol.Album;
        if (id is "urman.fullgame:interaction/pw-cellar-response" or "urman.fullgame:interaction/pw-cellar-order"
            or "urman.fullgame:interaction/pw-cellar-niche") return Symbol.Look;
        if (id.EndsWith("-talk", StringComparison.Ordinal) || id.EndsWith("-shurale", StringComparison.Ordinal)) return Symbol.Talk;
        if (id.EndsWith("-forest-bag-release", StringComparison.Ordinal)) return Symbol.Bag;
        if (id.EndsWith("-forest-group", StringComparison.Ordinal)) return Symbol.Photo;
        if (id.EndsWith("-forest-photographer", StringComparison.Ordinal)) return Symbol.Walk;
        if (id.EndsWith("-prologue-f03-end", StringComparison.Ordinal)) return Symbol.Look;
        if (id.EndsWith("read-keypad", StringComparison.Ordinal)) return Symbol.Phone;
        if (id.EndsWith("-door", StringComparison.Ordinal) || id.EndsWith("-house", StringComparison.Ordinal)
            || id.EndsWith("-return", StringComparison.Ordinal) || id.EndsWith("-exit", StringComparison.Ordinal)) return Symbol.Door;
        if (id.Contains("-book", StringComparison.Ordinal) || id.EndsWith("-enter-forest", StringComparison.Ordinal)) return Symbol.Album;
        if (id.Contains("-sign-", StringComparison.Ordinal) || id.Contains("-well-", StringComparison.Ordinal))
            return Symbol.Look;
        if (id.Contains("-photo", StringComparison.Ordinal) || id.Contains("-print", StringComparison.Ordinal)) return Symbol.Photo;
        if (id.EndsWith("-frame", StringComparison.Ordinal) || id.Contains("-inspect", StringComparison.Ordinal)
            || id.Contains("-read", StringComparison.Ordinal) || id.Contains("-note", StringComparison.Ordinal)) return Symbol.Look;
        return Symbol.None;
    }

    internal void ApplySettings(AccessibilitySettingsSnapshot settings)
    {
        var colours = UrmanUiTheme.Colours(settings);
        _scale = Mathf.Clamp((float)settings.TextScale, .8f, 1.6f);
        int Px(float size) => Mathf.RoundToInt(size * _scale);
        _tint = colours.Focus;
        var plate = UrmanUiTheme.PlateBox(colours.Ink, colours.Line, settings.HighContrast ? 2 : 1,
            marginX: Px(14), marginY: Px(8));
        plate.SetCornerRadiusAll(Px(5));
        _plate.AddThemeStyleboxOverride("panel", plate);
        _row.AddThemeConstantOverride("separation", Px(10));
        _keycap.CustomMinimumSize = Vector2.One * Px(34);
        var key = UrmanUiTheme.PlateBox(colours.Focus, marginX: Px(7), marginY: Px(2));
        key.SetCornerRadiusAll(Px(4));
        _keycap.AddThemeStyleboxOverride("panel", key);
        _key.AddThemeFontOverride("font", UrmanUiTheme.BodyBoldFont);
        _key.AddThemeFontSizeOverride("font_size", Px(UrmanUiTheme.Size.Button));
        _key.AddThemeColorOverride("font_color", colours.InkRaised);
        _caption.AddThemeFontOverride("font", UrmanUiTheme.BodyBoldFont);
        _caption.AddThemeFontSizeOverride("font_size", Px(UrmanUiTheme.Size.WorldPrompt));
        _caption.AddThemeColorOverride("font_color", colours.Text);
        _icon.CustomMinimumSize = Vector2.One * Px(28);
        _icon.QueueRedraw();
        if (IsInsideTree() && _action is not null) Fit();
    }

    internal void Present(string binding, string action, Symbol symbol)
    {
        Visible = true;
        if (_binding == binding && _action == action && _symbol == symbol) return;
        _binding = binding;
        _action = action;
        _symbol = symbol;
        _key.Text = binding.Trim('[', ']');
        _keycap.Visible = _key.Text.Length > 0;
        _icon.Visible = symbol != Symbol.None;
        _icon.QueueRedraw();
        Fit();
    }

    public override void _Ready() => GetViewport().SizeChanged += Fit;

    public override void _ExitTree() => GetViewport().SizeChanged -= Fit;

    private void Fit()
    {
        if (_action is null) return;
        // A wrapping label measured at width zero starts one glyph per line.
        // Set the line width before supplying text, and keep the centring
        // container anchored to the full strip when the binding changes.
        var cap = _keycap.Visible ? _keycap.GetCombinedMinimumSize().X : 0f;
        var available = Mathf.Max(1f, Mathf.Min(700 * _scale, GetViewportRect().Size.X - cap - 110 * _scale - 36));
        var width = UrmanUiTheme.BodyBoldFont.GetStringSize(_action, fontSize: _caption.GetThemeFontSize("font_size")).X;
        var wrap = width > available;
        _caption.CustomMinimumSize = new Vector2(wrap ? available : 0, 0);
        _caption.AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
        _caption.Text = _action;
    }

    // Strokes are in a 24-unit square. Draw at the actual HUD scale so the
    // embossed symbols stay sharp without a texture atlas.
    private void DrawSymbol()
    {
        _icon.DrawSetTransform(_icon.Size / 2, 0, Vector2.One * _scale);
        void Stroke(params Vector2[] points) => _icon.DrawPolyline(points, _tint, 1.9f, true);
        void Dot(float x, float y) => _icon.DrawCircle(new(x, y), 1.15f, _tint, true, -1, true);
        switch (_symbol)
        {
            case Symbol.Walk:
                foreach (var side in new[] { -1, 1 })
                {
                    var p = new Vector2(side * 4.5f, side * -4);
                    _icon.DrawLine(p + new Vector2(side, -4), p + new Vector2(0, 2), _tint, 5, true);
                    _icon.DrawCircle(p + new Vector2(side, -4), 2.5f, _tint, true, -1, true);
                    _icon.DrawLine(p + new Vector2(0, 3.5f), p + new Vector2(0, 6), _tint, 4.5f, true);
                }
                break;
            case Symbol.Look:
                _icon.DrawCircle(new(-2, -2), 6.7f, _tint, false, 1.9f, true);
                Stroke(new(3, 3), new(10, 10));
                break;
            case Symbol.Door:
                Stroke(new(-9, 9), new(-9, -9), new(4, -9), new(4, -5));
                Stroke(new(-9, -9), new(-2, -6), new(-2, 10), new(-9, 8));
                Stroke(new(1, 1), new(11, 1)); Stroke(new(7, -3), new(11, 1), new(7, 5));
                break;
            case Symbol.Talk:
                Stroke(new(-10, -8), new(10, -8), new(10, 5), new(-1, 5), new(-7, 10), new(-7, 5), new(-10, 5), new(-10, -8));
                Dot(-5, -1); Dot(0, -1); Dot(5, -1);
                break;
            case Symbol.Album:
                Stroke(new(0, -6), new(-10, -8), new(-10, 7), new(0, 9), new(10, 7), new(10, -8), new(0, -6), new(0, 9));
                break;
            case Symbol.Phone:
                Stroke(new(-6, -10), new(6, -10), new(6, 10), new(-6, 10), new(-6, -10));
                Stroke(new(-6, 4), new(6, 4)); Dot(0, 7);
                break;
            case Symbol.Photo:
                Stroke(new(-10, -8), new(10, -8), new(10, 8), new(-10, 8), new(-10, -8));
                Stroke(new(-10, 4), new(-3, -2), new(0, 1), new(4, -1), new(10, 4));
                Dot(5, -4);
                break;
            case Symbol.Bag:
                Stroke(new(-4, -5), new(-4, -8), new(-2, -10), new(2, -10), new(4, -8), new(4, -5));
                Stroke(new(-9, -5), new(9, -5), new(9, 9), new(-9, 9), new(-9, -5));
                Stroke(new(-9, -1), new(-3, 2), new(3, 2), new(9, -1));
                Stroke(new(0, 1), new(0, 5));
                break;
            case Symbol.Camera:
                Stroke(new(-10, -5), new(-5, -5), new(-3, -8), new(3, -8), new(5, -5),
                    new(10, -5), new(10, 8), new(-10, 8), new(-10, -5));
                _icon.DrawCircle(new(0, 1), 4, _tint, false, 1.9f, true);
                Dot(7, -2);
                break;
            case Symbol.Ignition:
                _icon.DrawCircle(new(-5, -5), 5, _tint, false, 1.9f, true);
                Stroke(new(-1.5f, -1.5f), new(9, 9));
                Stroke(new(8, 8), new(10, 6)); Stroke(new(5, 5), new(7, 3));
                break;
            case Symbol.ParkingBrake:
            case Symbol.Brake:
                _icon.DrawCircle(Vector2.Zero, 7.5f, _tint, false, 1.7f, true);
                Stroke(new(-8, -7), new(-10, -3), new(-10, 3), new(-8, 7));
                Stroke(new(8, -7), new(10, -3), new(10, 3), new(8, 7));
                if (_symbol == Symbol.ParkingBrake)
                    Stroke(new(-2, 4), new(-2, -4), new(1, -4), new(3, -3), new(3, 0), new(1, 1), new(-2, 1));
                else { Stroke(new(0, -4), new(0, 1)); Dot(0, 4); }
                break;
            case Symbol.Steering:
                _icon.DrawCircle(Vector2.Zero, 9.5f, _tint, false, 1.9f, true);
                _icon.DrawCircle(Vector2.Zero, 2.5f, _tint, false, 1.9f, true);
                Stroke(new(-9, -2), new(-2, 0)); Stroke(new(9, -2), new(2, 0));
                Stroke(new(0, 2), new(0, 9));
                break;
        }
    }
}
