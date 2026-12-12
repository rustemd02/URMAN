using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

internal partial class BabaiDominoes
{
    // One table coordinate system for drawing and hit testing, including
    // letterboxed windows. Tiles and pips never own separate input nodes.
    private enum Area { None, Hand, First, Last, Confirm, Help, Exit }
    private readonly record struct Hit(Area Area, int Index = -1);
    private Hit _hover;
    private static readonly Vector2 DesignSize = new(1440, 810);
    private float BoardScale => Mathf.Max(.001f, Mathf.Min(Size.X / DesignSize.X, Size.Y / DesignSize.Y));
    private Vector2 BoardOrigin => (Size - DesignSize * BoardScale) * .5f;
    private static readonly Rect2 Felt = new(48, 119, 1344, 426);
    private static readonly Rect2 ExitBox = new(1096, 28, 295, 59);
    private static readonly Rect2 HelpBox = new(1149, 137, 213, 49);
    private static readonly Rect2 StockBox = new(76, 137, 225, 53);
    private static readonly Rect2 LeftBox = new(386, 462, 317, 59);
    private static readonly Rect2 RightBox = new(737, 462, 317, 59);
    private static readonly Rect2 GotIt = new(546, 580, 348, 60);
    private Rect2 PlayBox => _finished ? new(794, 462, 433, 59) : new(499, 462, 442, 59);
    private static readonly Color Ivory = new("f2e7ca"), Ink = new("292624"), Brass = new("b18a4d");
    private static readonly Color Reverse = new("23463f"), Shade = new("0c0b0977");
    private Color FocusInk => _settings.HighContrast ? UrmanUiTheme.HighContrast.Focus : new Color("ffd889");
    private UrmanUiTheme.Palette Palette => UrmanUiTheme.Colours(_settings);
    private readonly Dictionary<(Color, Color, int, int), StyleBoxFlat> _styles = [];
    private readonly Texture2D? _wood = ResourceLoader.Load<Texture2D>("res://assets/textures/painterly/urman_w08_v01_basecolor.png");
    private readonly Texture2D? _weave = ResourceLoader.Load<Texture2D>("res://assets/textures/painterly/urman_t01_v02_basecolor.png");

    private Rect2 HandBox(int i)
    {
        float step = Mathf.Min(80, 1268f / _mine.Count);
        float side = Mathf.Min(62f, step - 8);
        float centre = i == _selected ? 657 : 669;
        return new(720 + (i - (_mine.Count-1)*.5f)*step - side*.5f, centre - side, side, side*2);
    }

    private Hit HitTest(Vector2 p)
    {
        if (_rules) return GotIt.HasPoint(p) ? new(Area.Help) : default;
        if (ExitBox.HasPoint(p)) return new(Area.Exit);
        if (HelpBox.HasPoint(p)) return new(Area.Help);
        if (_finished) return PlayBox.HasPoint(p) ? new(Area.Confirm) : default;
        if (!MyTurn) return default;
        if (_choosing)
        {
            if (LeftBox.HasPoint(p)) return new(Area.First);
            if (RightBox.HasPoint(p)) return new(Area.Last);
        }
        else if (PlayBox.HasPoint(p) || (NeedDrawOrPass && _stock.Count > 0 && StockBox.HasPoint(p)))
            return new(Area.Confirm);
        for (int i = 0; i < _mine.Count; i++)
        {
            var hit = HandBox(i);
            if (hit.HasPoint(p) && Fits(_mine[i]) != Ends.None) return new(Area.Hand, i);
        }
        return default;
    }

    public override void _Draw()
    {
        if (_close is null) return;
        var screen = new Rect2(Vector2.Zero, Size);
        DrawRect(screen, new Color("37281e"));
        if (_wood is not null) DrawTextureRect(_wood, screen, false, new Color("8c6b51"));
        DrawRect(screen, new Color("190f0a8c"));
        DrawSetTransform(BoardOrigin, 0, Vector2.One * BoardScale);
        Header();
        Plate(Felt.Grow(5), new("241a12"), 18, Brass, 1);
        Plate(Felt, _settings.HighContrast ? Colors.Black : new("173e36"), 15);
        if (_weave is not null && !_settings.HighContrast)
            DrawTextureRect(_weave, Felt.Grow(-4), false, new Color("ffffff11"));
        Plate(Felt.Grow(-10), Colors.Transparent, 10, new("e3cb8b66"), 1);
        Stock();
        Text(_message, new(310, 132, 820, 56), 28, Palette.Text, UrmanUiTheme.ItalicFont);
        Button(HelpBox, "Правила   F1", Area.Help, false);
        Chain();
        Actions();
        Rack();
        if (_rules) Rules();
    }

    private void Header()
    {
        Text("Домино", new(49, 5, 176, 65), 54, Ivory, UrmanUiTheme.TitleFont);
        Text($"Партия {_round}  ·  до {TargetScore}", new(42, 69, 190, 33), 21, Palette.Text);
        var sheet = new Rect2(246, 13, 184, 88);
        Plate(sheet, UrmanUiTheme.Paper, 3);
        DrawLine(new(337, 21), new(337, 94), new Color("957e60"), 1);
        DrawLine(new(255, 48), new(421, 48), new Color("957e60"), 1);
        Text("Вы", new(250, 15, 85, 32), 21, Ink, UrmanUiTheme.BodyBoldFont);
        Text("Бабай", new(340, 15, 85, 32), 21, Ink, UrmanUiTheme.BodyBoldFont);
        Text(_myScore.ToString(), new(250, 47, 85, 50), 37, Ink, UrmanUiTheme.HandBoldFont);
        Text(_hisScore.ToString(), new(340, 47, 85, 50), 37, Ink, UrmanUiTheme.HandBoldFont);
        Text($"Бабай   ·   {_his.Count}", new(480, 1, 480, 41), 25, Palette.Text, UrmanUiTheme.BodyBoldFont);
        float pitch = Mathf.Min(34, 533f / Math.Max(1, _his.Count));
        for (int i = 0; i < _his.Count; i++)
        {
            float side = pitch-5;
            var rect = new Rect2(720 + (i-(_his.Count-1)*.5f)*pitch - side*.5f, 71-side, side, side*2);
            if (_finished) Face(rect, _his[i]);
            else Back(rect);
        }
        Button(ExitBox, "Встать из-за стола   Esc", Area.Exit, false);
        Text("Можно продолжить позже", new(1096, 88, 295, 25), 19, Palette.Text);
    }

    private void Stock()
    {
        bool available = NeedDrawOrPass && _stock.Count > 0;
        if (available) Plate(StockBox, new("17342c"), 6, FocusInk, 2);
        for (int i = 0; i < Math.Min(3, _stock.Count); i++)
            Back(new(91 + i*11, 144 - i*2, 22, 42));
        if (_stock.Count == 0) Plate(new(91,144,42,38), Colors.Transparent, 4, new("f2e7ca55"), 1);
        Text($"Базар   {_stock.Count}", new(141, 139, 151, 48), 25,
            available ? FocusInk : Palette.Text, UrmanUiTheme.BodyBoldFont);
    }

    private void Chain()
    {
        if (_line.Count == 0)
        {
            Text(_babai ? "Бабай начинает" : "Первый ход за вами", new(230,239,980,88), 58, Ivory, UrmanUiTheme.TitleFont);
            Text(_babai ? "— Ну, Айдар, сыграем?" : "— Давай, Айдар, тебе ходить.", new(230,333,980,59), 36,
                Palette.Text, UrmanUiTheme.HandFont);
            return;
        }
        // At most 14 across, one vertical turn and 13 returning. The halves
        // next to the bend still touch their actual matching neighbours.
        const int across = 14;
        const float gap = 4;
        int count = Math.Min(across, _line.Count);
        float side = Mathf.Min(61, (1236f-gap*(count-1))/(count*2));
        float pitch = 2*side + gap, x0 = 720 - (count-1)*pitch*.5f;
        float offset = _line.Count > across ? 1.5f*side + gap : 0;
        Vector2 start = default, end = default;
        for (int i = 0; i < _line.Count; i++)
        {
            bool turn = i == across, reverse = i > across;
            float x = x0 + (turn ? (across-1)*pitch+side*.5f : (reverse ? 2*across-i : i)*pitch);
            float y = 325 + (turn ? 0 : reverse ? offset : -offset);
            if (i == 0) start = new(x-side*.5f,y);
            if (i == _line.Count-1) end = turn ? new(x,y+side*.5f) : new(x+(reverse ? -1 : 1)*side*.5f,y);
            var extent = turn ? new Vector2(side, 2*side) : new Vector2(2*side,side);
            float lift = i == _landing ? _settle/.17f : 0;
            // Settle inside this tile's footprint, even at the tight elbow.
            var box = new Rect2(new Vector2(x, y) - extent * .5f, extent);
            if (lift > 0)
            {
                Plate(box.Grow(2), FocusInk, 9);
                box = box.Grow(-lift * lift * 4);
            }
            Face(box, reverse ? _line[i].Reversed : _line[i]);
        }
        if (_finished) return;
        bool same = _line[0].A == _line[^1].B;
        if (!same || _line.Count > 1) MarkEnd(start, -1, _line[0].A, _choosing && _first);
        if (same && _line.Count == 1) end.X = 720;
        MarkEnd(end, _line.Count > across ? 1 : -1, _line[^1].B, _choosing && !_first);

        void MarkEnd(Vector2 half, int dir, int number, bool chosen)
        {
            Color rim = chosen ? FocusInk : new("b8d5c7");
            var point = half + Vector2.Down*dir*(side*.5f + 27);
            DrawLine(half + Vector2.Down*dir*(side*.5f+2), point, rim, 2);
            DrawCircle(point, 19, rim, true, -1, true);
            Text(number.ToString(), new(point.X-17,point.Y-18,34,36), 25, Ink, UrmanUiTheme.BodyBoldFont);
        }
    }

    private void Actions()
    {
        if (_finished)
        {
            Text(_result, new(155,451,603,81), 43, FocusInk, UrmanUiTheme.TitleFont);
            Button(PlayBox, MatchOver ? "Новая серия     Enter" : "Ещё партию     Enter", Area.Confirm, true);
        }
        else if (_babai) Text("Бабай обдумывает ход…", new(230,460,980,62), 31, Ivory, UrmanUiTheme.HandFont);
        else if (_choosing)
        {
            Button(LeftBox, $"←   {JoinLabel(_line[0].A)}", Area.First, _first);
            Button(RightBox, $"{JoinLabel(_line[^1].B)}   →", Area.Last, !_first);
        }
        else
        {
            var text = NeedDrawOrPass ? (_stock.Count == 0 ? "Пас" : "Взять из базара") : $"Положить  {_mine[_selected]}";
            Button(PlayBox, text + "     Enter", Area.Confirm, true);
        }
    }

    private static string JoinLabel(int number) => number switch
    {
        0 => "К нулю", 1 => "К единице", 2 => "К двойке", 3 => "К тройке",
        4 => "К четвёрке", 5 => "К пятёрке", _ => "К шестёрке"
    };

    private void Rack()
    {
        string prompt = _finished ? "Кости открыты" : _choosing ? "К какому концу приставить кость?"
            : NeedDrawOrPass ? (_stock.Count == 0 ? "Ходов нет, базар пуст" : "Подходящей кости нет")
            : _babai ? $"Ваши кости   ·   {_mine.Count}" : "Ваш ход. Выберите светлую кость";
        Text(prompt, new(180,548,1080,47), 27, Ivory, UrmanUiTheme.BodyBoldFont);
        Plate(new(68,724,1304,16), new("3b241a"), 5, new("99714f"), 2);
        for (int i = 0; i < _mine.Count; i++)
        {
            bool playable = MyTurn && Fits(_mine[i]) != Ends.None;
            var box = HandBox(i);
            if (i == _selected) Plate(box.Grow(5), FocusInk, 11);
            Face(box, _mine[i], MyTurn && !playable);
            if (playable)
                DrawLine(new(box.Position.X+8, 735), new(box.End.X-8,735), FocusInk, 4);
        }
        string hints = _choosing ? "←  →   Выбрать конец      Enter   Положить      ↓   Выбрать другую кость"
            : _finished ? "Enter   Играть ещё      Esc   Встать из-за стола"
            : "←  →   Выбрать кость      Enter   Сделать ход      F1   Правила";
        Text(hints, new(100,748,1240,50), 23, Palette.Text);
    }

    private void Rules()
    {
        DrawRect(new Rect2(-BoardOrigin/BoardScale, Size/BoardScale), Palette.Shade);
        Plate(new(202,132,1036,541), UrmanUiTheme.Paper, 8, Brass, 2);
        Text("Как мы играем", new(240,150,960,79), 54, Ink, UrmanUiTheme.TitleFont);
        string[] lines =
        [
            "У каждого по семь костей. Остальные лежат в базаре.",
            "Первым идёт старший дубль. Если дублей нет — кость с самой большой суммой.",
            "Приставляйте одинаковые числа друг к другу. Подходят оба конца? Выберите один.",
            "Нет хода — берите по одной кости до подходящей. Базар пуст — пасуйте.",
            "Кто выложит всё, тот выиграл. Два паса подряд — рыба. Выиграет тот, у кого меньше точек.",
            $"Победителю идёт разница очков на руках. Играем до {TargetScore}."
        ];
        for (int i = 0; i < lines.Length; i++)
            Text(lines[i], new(250,238+i*54,940,48), 26, Ink);
        Button(GotIt, "За стол     Enter", Area.Help, true);
    }

    private void Face(Rect2 box, Bone bone, bool dim = false)
    {
        float s = Mathf.Min(box.Size.X, box.Size.Y);
        bool tall = box.Size.Y > box.Size.X;
        var axis = tall ? Vector2.Down : Vector2.Right;
        var across = tall ? Vector2.Right : Vector2.Down;
        var centre = box.GetCenter();
        int radius = Mathf.RoundToInt(s*.12f);
        Plate(new(box.Position+new Vector2(2,5),box.Size), Shade, radius);
        Plate(new(box.Position+Vector2.Down*3,box.Size), new("987451"), radius);
        Plate(box, dim ? new("b7aa90") : Ivory, radius, dim ? new("c7baa3") : new("fffae7"), 1);
        DrawLine(centre-across*(s*.42f), centre+across*(s*.42f), new("887a64"), s*.034f);
        DrawCircle(centre, s*.071f, Brass, true,-1,true);
        DrawCircle(centre-new Vector2(1,1), s*.031f, new Color("fff0bc"), true,-1,true);
        Pips(centre-axis*(s*.5f), bone.A);
        Pips(centre+axis*(s*.5f), bone.B);

        void Pips(Vector2 at, int n)
        {
            void Dot(int x, int y)
            {
                var point = at + new Vector2(x,y)*(s*.245f);
                DrawCircle(point+Vector2.Down*(s*.019f), s*.09f, new Color("fff8df"), true,-1,true);
                DrawCircle(point, s*.085f, Ink, true,-1,true);
            }
            if (n % 2 == 1) Dot(0,0);
            if (n >= 2) { Dot(-1,-1); Dot(1,1); }
            if (n >= 4) { Dot(1,-1); Dot(-1,1); }
            if (n == 6) { Dot(-1,0); Dot(1,0); }
        }
    }

    private void Back(Rect2 box)
    {
        Plate(new(box.Position+Vector2.Down*3,box.Size), Shade, 5);
        Plate(box, Reverse, 4, Brass, 1);
        Plate(box.Grow(-4), Colors.Transparent, 2, new("95ad91"), 1);
        DrawCircle(box.GetCenter(), 2.4f, Brass, true,-1,true);
    }

    private void Button(Rect2 box, string label, Area area, bool primary)
    {
        bool hot = _hover.Area == area;
        Plate(box, primary ? hot ? FocusInk : Ivory : new("192620e6"), 6, hot ? FocusInk : new("c2b190a6"), hot ? 3 : 1);
        Text(label, box.Grow(-7), primary ? 27 : 23, primary ? Ink : Palette.Text, UrmanUiTheme.BodyBoldFont);
    }

    private void Text(string text, Rect2 box, int size, Color ink, Font? font = null)
    {
        font ??= UrmanUiTheme.BodyFont;
        int pixels = Mathf.RoundToInt(size * Mathf.Clamp((float)_settings.TextScale, .8f, 1.6f));
        float width = font.GetStringSize(text, fontSize:pixels).X;
        float fit = Mathf.Min(box.Size.X / Mathf.Max(1,width), box.Size.Y / font.GetHeight(pixels));
        if (fit < 1f) pixels = Mathf.Max(1, Mathf.FloorToInt(pixels*fit));
        float baseline = box.GetCenter().Y - font.GetHeight(pixels)*.5f + font.GetAscent(pixels);
        DrawString(font, new(box.Position.X,baseline), text, HorizontalAlignment.Center, box.Size.X, pixels, ink);
    }

    private void Plate(Rect2 box, Color color, int radius, Color border = default, int line = 0)
    {
        var key = (color,border,line,radius);
        if (!_styles.TryGetValue(key, out var style))
        {
            style = UrmanUiTheme.PlateBox(color, border, line);
            style.SetCornerRadiusAll(radius);
            _styles.Add(key, style);
        }
        DrawStyleBox(style, box);
    }
}
