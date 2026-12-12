using Godot;

namespace Urman.Godot;

// A game inside the web banner. Physics and scenery live in a 48-pixel high
// strip; no timers keep drawing hidden pages or interfere with the chat input.
public partial class OldPcPostFlight : Control
{
    internal string Title = "";
    internal bool Night;
    internal Func<int> Best = () => 0;
    internal Action<int>? Save;
    private float _y=24, _v, _distance;
    private int _score;
    private bool _flying, _failed;
    private float Unit => Size.Y/48;
    private float Width => Size.X/Unit;
    private float Plane => Math.Min(Width*.22f,90);
    private float Gap(int i) => 24+9*Mathf.Sin(2.42f*i+.5f);
    public override void _Ready()
    {
        ClipContents=true;
        FocusMode=FocusModeEnum.Click;
        MouseDefaultCursorShape=CursorShape.PointingHand;
        CustomMinimumSize=new(0,128);
        TooltipText="Авиапочта   •   Щёлкайте или нажимайте пробел, чтобы держаться между трубами";
        Resized+=QueueRedraw;
        FocusExited+=Stop;
        VisibilityChanged+=()=>{ if(!IsVisibleInTree()) Stop(); };
        SetProcess(false);
    }
    private void Stop()
    {
        if(!_flying) return;
        _flying=false; _failed=true;
        SetProcess(false);
        QueueRedraw();
    }
    public override void _GuiInput(InputEvent e)
    {
        if(e is not InputEventMouseButton { Pressed:true,ButtonIndex:MouseButton.Left }
            && e is not InputEventKey { Pressed:true,Echo:false,Keycode:Key.Space }) return;
        GrabFocus();
        if(!_flying)
        {
            _distance=_score=0; _y=25;
            _flying=true; _failed=false;
            SetProcess(true);
        }
        _v=-29;
        AcceptEvent();
    }
    public override void _Process(double delta)
    {
        if(!_flying) return;
        if(!HasFocus()) { Stop(); return; }
        float dt=Math.Min(.035f,(float)delta);
        _v+=87*dt; _y+=_v*dt;
        _distance+=dt*Math.Min(87,48+_score*1.1f);
        float obstacle=95+70*_score-_distance;
        if(_y<3 || _y>44 || (Math.Abs(obstacle)<9 && Math.Abs(_y-Gap(_score))>9)) Stop();
        else if(obstacle< -9)
        {
            _score++;
            if(_score>Best()) Save?.Invoke(_score);
        }
        QueueRedraw();
    }
    public override void _Draw()
    {
        if(Size.Y<1 || Size.X<1) return;
        float w=Width;
        DrawSetTransform(Vector2.Zero,0,Vector2.One*Unit);
        void R(float x,float y,float a,float b,string color) =>
            DrawRect(new Rect2(Mathf.Floor(x),Mathf.Floor(y),a,b),new Color(color));
        string sky=Night?"27204e":"1577ae", far=Night?"503376":"4fb3c1", field=Night?"282448":"237377";
        R(0,0,w,48,sky);
        for(int i=0;i<5;i++) R(0,20+i*4,w,4,Night?new[]{"40316e","663879","99477f","ce667a","ff986b"}[i]:new[]{"218cc2","33a1cd","50b4d2","7dccdb","a5dee1"}[i]);
        if(Night) for(int i=0;i<43;i++) R((i*137)%w,2+i*19%21,1,1,"fff5ca");
        float sun=w*.78f;
        for(int i=-8;i<=8;i++)
        {
            int radius=(int)Math.Sqrt(71-i*i);
            R(sun-radius,16+i,radius*2,1,Night?"ffd691":"fff1af");
        }
        for(int i=0;i<w/23+3;i++)
        {
            float x=i*23-_distance*.19f%23;
            R(x,32-i%3*3,24,16,far);
            R(x+6,30-i%3*3,13,4,far);
        }
        for(int i=0;i<w/38+3;i++)
        {
            float x=i*38-_distance*.38f%38;
            R(x,39,39,9,field);
            R(x+4,30,3,12,field);
            for(int j=0;j<6;j++) R(x-j+5,23+j*2,j*2+1,3,field);
            R(x+14,34,17,9,Night?"3d2952":"985946");
            R(x+25,27,3,6,field);
            for(int j=0;j<6;j++) R(x+20-j*1.55f,28+j,5+j*3,1,Night?"261c42":"793d41");
            for(int j=0;j<3;j++) R(x+16+5*j,36,3,4,"ffe898");
        }
        R(0,45,w,3,Night?"141a38":"13475a");
        if(_flying)
        {
            for(int i=_score;i<_score+1+(int)(w/70);i++)
            {
                float x=Plane+95+i*70-_distance, y=Gap(i);
                R(x-4,0,8,y-12,"122942"); R(x-4,y+12,8,36-y,"122942");
                R(x-5,y-14,10,2,"ffb43c"); R(x-5,y+12,10,2,"ffb43c");
            }
        }
        float px=_flying ? Plane : w*.65f, py=_flying?_y:16;
        R(px-6,py-2,12,5,"fff3bc");R(px-8,py-5,3,6,"fb674a");
        R(px-2,py-4,5,2,"aef2ff"); R(px-3,py+1,4,4,"fb674a");
        R(px+6,py-4,1,8,"f7f8ff");R(px-16,py,6,1,"fff2da");
        DrawSetTransform(Vector2.Zero);
        void Type(string text,float x,float y,int size,Color color)
        {
            DrawString(ThemeDB.FallbackFont,new(x+2,y+2),text,HorizontalAlignment.Left,Size.X-x-6,size,new Color("13223c"));
            DrawString(ThemeDB.FallbackFont,new(x,y),text,HorizontalAlignment.Left,Size.X-x-6,size,color);
        }
        if(_flying) Type(_score.ToString("00"),12,29,24,Colors.White);
        else
        {
            Type(Title,20,47,34,Colors.White);
            Type(_failed ? $"Доставлено {_score}   •   Рекорд {Best()}   •   Ещё полёт?" :
                $"Авиапочта    /    Нажимай для взлёта    /    Рекорд {Best()}",20,80,18,new Color("fff3b1"));
        }
    }
}

public partial class OldPcUi
{
    private OldPcPostFlight WebSign(Control parent,string title,bool night)
    {
        var sign = new OldPcPostFlight
        {
            Name = "Flight", Title = title, Night = night,
            Best = () => _desktop.FlightHigh,
            Save = score => { _desktop.FlightHigh = score; MarkDesktopChanged(); }
        };
        parent.AddChild(sign);
        return sign;
    }
}
