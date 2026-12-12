using Godot;
using Urman.Core.Capabilities.OldPc;

namespace Urman.Godot;

// Each exchange is a deterministic spanning tree. The shuffled board is
// reversible. A connected graph with these same stubs cannot have a loose end.
public partial class OldPcSwitchboard : Control
{
    internal const int Count = 120;
    private static readonly int[] Dx = [0,1,0,-1], Dy = [-1,0,1,0];
    private readonly bool[] _live = new bool[100];
    private readonly int[] _reference = new int[100];
    private int _cursor, _connected, _par, _source, _n;
    private bool _showHint;
    private OldPcDesktopSnapshot _state = null!;
    private int[] Board => _state.LineTiles;
    private bool Solved => _connected==Board.Length;
    internal Action? Changed;
    internal Action<string,string>? Report;
    internal Action? Click;
    private static int Rotate(int piece) => ((piece<<1)&15)|(piece>>3);
    private int Next(int index,int d)
    {
        int x=index%_n+Dx[d],y=index/_n+Dy[d];
        return x<0 || y<0 || x>=_n || y>=_n ? -1 : y*_n+x;
    }

    public override void _Ready() => Resized += QueueRedraw;
    internal void Restore(OldPcDesktopSnapshot state)
    {
        _state=state;
        Start(state.LineLevel,true);
    }
    internal void Start(int level,bool resume=false)
    {
        level=Math.Clamp(level,0,Count-1);
        _n=3+level/15;
        _source=_cursor=(_n/2)*_n+_n/2;
        _showHint=false;
        var rng=new Random(5117+7919*level);
        Array.Clear(_reference);
        var visited=new HashSet<int>{_source};
        var frontier=new List<int>{_source};
        while(frontier.Count>0)
        {
            int k=rng.Next(frontier.Count),cell=frontier[k];
            int d=rng.Next(4),neighbor=-1;
            for(int j=0;j<4;j++,d=(d+1)%4)
            {
                neighbor=Next(cell,d);
                if(neighbor>=0 && !visited.Contains(neighbor)) break;
                neighbor=-1;
            }
            if(neighbor<0) { frontier.RemoveAt(k); continue; }
            _reference[cell]|=1<<d;
            _reference[neighbor]|=1<<((d+2)%4);
            visited.Add(neighbor);
            frontier.Add(neighbor);
        }
        var pieces=new int[_n*_n];
        _par=0;
        bool valid=resume && Board.Length==pieces.Length;
        for(int i=0;i<pieces.Length;i++)
        {
            int tile=_reference[i],turns=rng.Next(4);
            for(int j=0;j<turns;j++) tile=Rotate(tile);
            if(i==0) tile=Rotate(_reference[0]); // always at least one move
            pieces[i]=tile;
            if(tile!=_reference[i]) _par+=Rotate(Rotate(tile))==_reference[i]?2:1;
            if(valid && Board[i]!=tile && Board[i]!=Rotate(tile) && Board[i]!=Rotate(Rotate(tile))
                && Board[i]!=Rotate(Rotate(Rotate(tile)))) valid=false;
        }
        if(!valid)
        {
            _state.LineTiles=pieces;
            _state.LineMoves=0;
            _state.LineLevel=level;
            Changed?.Invoke();
        }
        UpdateNetwork();
    }
    internal void Hint()
    {
        if(Solved) return;
        _showHint=true;
        for(int i=0;i<Board.Length;i++) if(Board[i]!=_reference[i]) { _cursor=i; break; }
        QueueRedraw();
    }
    private void UpdateNetwork()
    {
        Array.Clear(_live);
        var queue=new Queue<int>();
        _live[_source]=true;
        queue.Enqueue(_source);
        _connected=1;
        while(queue.TryDequeue(out var i))
        {
            for(int d=0;d<4;d++)
            {
                int j=Next(i,d);
                if(j<0 || _live[j] || (Board[i]&(1<<d))==0 || (Board[j]&(1<<((d+2)%4)))==0) continue;
                _live[j]=true;
                _connected++;
                queue.Enqueue(j);
            }
        }
        int level=_state.LineLevel;
        if(Solved)
        {
            int stars=_state.LineMoves<=_par ? 3 : _state.LineMoves<=_par*2 ? 2 : 1;
            _state.LineStars[level]=Math.Max(stars,_state.LineStars[level]);
        }
        var names=new[]{"У клуба","Садовая","У школы","Старая мельница","Переулки","У моста","Дальний берег","За лесом"};
        var status=Solved ? $"Почта доставлена!   {new string('★',_state.LineStars[level])}    •    {Dispatch[level%Dispatch.Length]}"
            : "Поверните провода от жёлтой станции ко всем домам. Левая кнопка — по часовой, правая — обратно.";
        Report?.Invoke($"{names[level/15]}    {level+1}/120     •     Связь  {_connected}/{Board.Length}     •     Ходы  {_state.LineMoves} / {_par}     •     ★ {_state.LineStars.Sum()}/360",status);
        QueueRedraw();
    }
    private static readonly string[] Dispatch=[
        "«Мансур, уже слышно. Положи трубку на место, мы с кухни слышим».",
        "«У кого во дворе синий велосипед? На нём наша коза привязана».",
        "«Молоко взяла. Банку вернула. Записку в банке прочитала только дома».",
        "«Четвёртый дом просит добавить в список пятый. Мы его не видим».",
        "«Алсу, пришли ещё фотографию. Я на этой моргнул».",
        "«В клубе свет есть. У кого ключи от клуба?»",
        "«Письмо пришло в пятницу. У нас пока утро среды».",
        "«Ринат, приезжай на маленькой. Большую весной откопаем».",
        "«На мосту не стой, я тебе из окна машу».",
        "«У нас звонок не работает. Позвони, когда будешь у калитки».",
        "«У кого на линии играет гармонь? Не кладите пока».",
        "«Проверь, пожалуйста, чердак. Телефон там сняли в восемьдесят втором».",
        "«Все дома. А кто тогда у вас?»",
        "«Папа, у тебя опять вместо подписи весь текст письма».",
        "«Трубку можно вешать. Дальше я пешком»."];

    private void Turn(int i,bool reverse)
    {
        if(Solved || Board[i]==15) return;
        _showHint=false; _cursor=i;
        Board[i]=reverse?Rotate(Rotate(Rotate(Board[i]))):Rotate(Board[i]);
        _state.LineMoves++;
        UpdateNetwork();
        Click?.Invoke();
        Changed?.Invoke();
    }
    private float Pitch => Math.Min(Size.X,Size.Y)/_n;
    private Vector2 Origin => (Size-Vector2.One*(Pitch*_n))*.5f;
    public override void _GuiInput(InputEvent e)
    {
        if(_state==null) return;
        if(e is InputEventMouseButton { Pressed:true, ButtonIndex: MouseButton.Left or MouseButton.Right } mouse)
        {
            var p=(mouse.Position-Origin)/Pitch;
            if(p.X<0 || p.Y<0 || p.X>=_n || p.Y>=_n) return;
            GrabFocus(); Turn((int)p.Y*_n+(int)p.X, mouse.ButtonIndex==MouseButton.Right);
            AcceptEvent();
        }
        if(e is not InputEventKey { Pressed:true } key) return;
        int direction=key.Keycode switch { Key.Up=>0, Key.Right=>1, Key.Down=>2, Key.Left=>3, _=>-1 };
        if(direction>=0)
        {
            int next=Next(_cursor,direction);
            if(next>=0) _cursor=next;
            _showHint=false; QueueRedraw();
        }
        else if(key.Keycode is Key.Enter or Key.Space) { if(!key.Echo) Turn(_cursor,key.ShiftPressed); }
        else return;
        AcceptEvent();
    }
    public override void _Draw()
    {
        if(_state==null || Pitch<1) return;
        var bg=new Color("111d35");
        DrawRect(new Rect2(Vector2.Zero,Size),bg);
        float s=Pitch;
        for(int i=0;i<Board.Length;i++)
        {
            var rect=new Rect2(Origin+new Vector2(i%_n,i/_n)*s,Vector2.One*s);
            var p=rect.GetCenter();
            var color=_live[i]?new Color("83ffb6"):new Color("7a99cb");
            DrawRect(rect.Grow(-1),_live[i]?new Color("135458"):new Color("20365a"));
            for(int d=0;d<4;d++)
            {
                var end=p+new Vector2(Dx[d],Dy[d])*s*.5f;
                if((Board[i]&(1<<d))!=0)
                {
                    DrawLine(p,end,bg,s*.155f);
                    DrawLine(p,end,color,s*.084f);
                }
                if(_showHint && i==_cursor && (_reference[i]&(1<<d))!=0)
                    DrawLine(p,end,new Color("ffcb51"),s*.046f);
            }
            if(i==_source)
            {
                DrawCircle(p,s*.19f,bg);
                DrawCircle(p,s*.135f,new Color("ffcc49"));
                DrawCircle(p,s*.055f,Colors.White);
            }
            else if(Board[i] is 1 or 2 or 4 or 8)
            {
                DrawRect(new Rect2(p-new Vector2(.145f,.06f)*s,new Vector2(.29f,.22f)*s),color);
                DrawColoredPolygon([p+new Vector2(-.2f,-.05f)*s,p+Vector2.Up*.23f*s,p+new Vector2(.2f,-.05f)*s],
                    new Color(_live[i]?"ffc866":"ba6680"));
                DrawRect(new Rect2(p+new Vector2(-.04f,.035f)*s,new Vector2(.08f,.13f)*s),bg);
            }
            else DrawCircle(p,s*.066f,color);
            if(i==_cursor && (_showHint || HasFocus())) DrawRect(rect.Grow(-3),new Color("ffcc49"),false,3);
        }
    }
}

public partial class OldPcUi
{
    private OldPcSwitchboard _lines = null!;
    private void BuildLines(Control parent)
    {
        var tools=new HFlowContainer();
        var status=new Label { AutowrapMode=TextServer.AutowrapMode.WordSmart };
        var note=new Label { AutowrapMode=TextServer.AutowrapMode.WordSmart };
        parent.AddChild(tools);
        parent.AddChild(status);
        _lines=new OldPcSwitchboard { Name="Exchange", FocusMode=Control.FocusModeEnum.All,
            SizeFlagsVertical=Control.SizeFlags.ExpandFill,CustomMinimumSize=new(230,220) };
        parent.AddChild(_lines);
        parent.AddChild(note);
        _lines.Click=()=>PlayFoley("ui_click");
        _lines.Changed=MarkDesktopChanged;
        _lines.Report=(title,desc)=>{status.Text=title;note.Text=desc;};
        DesktopButton(tools,"Previous","←",()=>_lines.Start(_desktop.LineLevel-1));
        DesktopButton(tools,"Next","Следующая →",()=>_lines.Start(_desktop.LineLevel+1));
        DesktopButton(tools,"Restart","Заново",()=>_lines.Start(_desktop.LineLevel));
        DesktopButton(tools,"Hint","Подсветить поворот",_lines.Hint);
        DesktopButton(tools,"Unfinished","К непройденной",()=>
        {
            int i=Array.IndexOf(_desktop.LineStars,0);
            _lines.Start(i<0?Array.IndexOf(_desktop.LineStars,_desktop.LineStars.Min()):i);
        });
    }
}
