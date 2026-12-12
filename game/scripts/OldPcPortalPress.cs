using Godot;

namespace Urman.Godot;

// Each switch toggles itself and the four adjacent lamps. A press is its own
// inverse. Keeping the outstanding switch mask makes every edition recoverable.
public partial class OldPcPortalPress : Control
{
    internal static readonly (string Name, string Message, int[] Rows)[] Editions =
    [
        ("Письмо","Угол конверта откушен. Бабай раньше так отмечал письма, на которые успел ответить.",[31,17,27,21,31]),
        ("Дом","Над трубой карандашом выведено «снимал из окна поезда». В деревне нет путей.",[4,14,31,21,31]),
        ("Ключ","Подпись на бирке выцвела. На зубцах ещё осталась зелёная краска.",[14,10,14,4,7]),
        ("Часы","Малая стрелка шла назад. Снял батарейку, догнала большую.",[14,21,23,17,14]),
        ("Телевизор","Поймал клубную студию. На экране Ринат поправляет антенну на нашей крыше.",[10,4,31,17,31]),
        ("Чайник","Увидел его опять в рекламе. Давно хотел спросить, кто отнёс наш чайник на телевидение.",[6,14,15,31,14]),
        ("Пластинка","Поставил на 33. Голос у меня незнакомый, а кашель точно мой.",[14,17,21,17,14]),
        ("Сапог","На обороте номер гардероба. Второй, сказали, уже забрали.",[12,12,12,15,15]),
        ("Груша","Срезал одну с ветки у окна. На фотографии классного выпуска стало видно ещё одно лицо.",[2,4,14,31,14]),
        ("Фонарь","Свет на крыльце включил до сумерек. За оградой отозвались сразу три таких же фонаря.",[4,14,10,14,4]),
        ("Велосипед","Багажник снял, седло опустил. Для мальчишки всё равно велик. Подожду до лета.",[0,19,14,21,10]),
        ("Негатив","Контрольный отпечаток. Мужчина за камерой тянется к кнопке. У него на руках ты, Айдар.",[10,31,21,31,10])
    ];

    internal int Edition { get; private set; }
    internal int Steps { get; private set; }
    internal bool Complete => Lamps == Goal;
    internal Action? Changed;
    internal bool HighContrast;
    private uint _pending;
    private int _cursor = 12;
    private int _hint = -1;
    private readonly Stack<int> _undo = new();
    private uint Goal
    {
        get
        {
            uint result = 0;
            var rows = Editions[Edition].Rows;
            for (int i=0;i<rows.Length;i++) result |= (uint)rows[i] << (5*i);
            return result;
        }
    }
    private uint Lamps => Goal ^ _pending ^ ((_pending<<5) & 0x1ffffff)
        ^ (_pending>>5) ^ ((_pending & 0x0f7bdef)<<1) ^ ((_pending & 0x1ef7bde)>>1);
    internal string Snapshot => $"press:{Edition}:{_pending}:{Steps}";

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        Resized += QueueRedraw;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
    }
    internal void Restore(string? stamp)
    {
        if (stamp?.Split(':') is [ "press", var a, var b, var c ] && int.TryParse(a,out var ed)
            && ed>=0 && ed<Editions.Length && uint.TryParse(b,out var bits) && bits < (1u<<25)
            && int.TryParse(c,out var moves) && moves >= 0 && moves<int.MaxValue)
        {
            Edition = ed; _pending = bits; Steps = moves; _undo.Clear(); _hint = -1; QueueRedraw();
        }
        else Start(0,false);
    }

    internal void Start(int index, bool notify=true, bool random=false)
    {
        Edition = index;
        var rng = random ? Random.Shared : new Random(917+index);
        var cells = Enumerable.Range(0,25).ToArray();
        do
        {
            rng.Shuffle(cells);
            _pending = 0;
            foreach (var cell in cells.Take(3+index)) _pending |= 1u<<cell;
        } while (Complete);
        Steps=0; _hint=-1; _undo.Clear(); QueueRedraw();
        if (notify) Changed?.Invoke();
    }

    internal void Undo()
    {
        if (!_undo.TryPop(out int cell)) return;
        _pending ^= 1u<<cell; Steps--; _hint=-1;
        QueueRedraw(); Changed?.Invoke();
    }
    internal void Hint()
    {
        if (Complete) return;
        _cursor = _hint = Enumerable.Range(0,25).First(i=>(_pending & (1u<<i)) != 0);
        GrabFocus();
        QueueRedraw();
    }
    private void Press(int cell)
    {
        if (Complete) return;
        _cursor = cell;
        if (_undo.Count >= 256) _undo.Clear();
        _undo.Push(cell);
        _pending ^= 1u<<cell;
        _hint=-1;
        Steps++;
        QueueRedraw(); Changed?.Invoke();
    }

    private float Unit => Math.Min(Size.X/9.3f,Size.Y/5.8f);
    private Vector2 Origin => (Size - new Vector2(8.7f,5)*Unit)*.5f;
    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed:true, ButtonIndex: MouseButton.Left } mouse && Unit>0)
        {
            var p = (mouse.Position-Origin)/Unit;
            if (p.X>=0 && p.Y>=0 && p.X<5 && p.Y<5)
            {
                GrabFocus(); Press((int)p.X+5*(int)p.Y); AcceptEvent();
            }
        }
        else if (e is InputEventKey { Pressed:true, Echo:false } key)
        {
            switch(key.Keycode)
            {
                case Key.Left: if (_cursor%5>0) _cursor--; break;
                case Key.Right: if (_cursor%5<4) _cursor++; break;
                case Key.Up: _cursor=Math.Max(_cursor-5,_cursor%5); break;
                case Key.Down: if (_cursor<20) _cursor+=5; break;
                case Key.Space: case Key.Enter: Press(_cursor); break;
                default: return;
            }
            AcceptEvent(); QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (Unit<1) return;
        DrawRect(new Rect2(Vector2.Zero,Size),new Color("081928"));
        var bright = new Color(HighContrast ? "ffffff" : Complete ? "afff54":"36edf3");
        var cell = Unit;
        var lamps = Lamps;
        var goal = Goal;
        var target = Origin + new Vector2(5.6f,1.05f)*cell;
        DrawString(ThemeDB.FallbackFont,target+Vector2.Up*(cell*.15f),"ОБРАЗЕЦ",HorizontalAlignment.Center,
            cell*3,Math.Clamp((int)(cell*.3f),10,25),new Color("ffffff"));
        for(int i=0;i<25;i++)
        {
            var xy=new Vector2(i%5,i/5);
            uint mask=1u<<i;
            var rect=new Rect2(Origin+xy*cell,Vector2.One*cell);
            bool on = (lamps & mask)!=0;
            DrawRect(rect.Grow(-2), on ? bright : new Color("234361"));
            DrawRect(rect.Grow(-cell*.14f), on ? new Color("ffffff55") : new Color("08192855"));
            if (i==_hint || (HasFocus() && i==_cursor))
                DrawRect(rect.Grow(-2), new Color(i==_hint?"ff9840":"fff194"),false,5);
            var refRect = new Rect2(target+xy*cell*.6f,Vector2.One*cell*.6f);
            DrawRect(refRect.Grow(-1), (goal & mask)!=0 ? bright : new Color("234361"));
        }
    }
}
