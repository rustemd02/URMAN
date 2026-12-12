using Godot;

namespace Urman.Godot;

public partial class OldPcUi
{
    private OldPcAvyl _race = null!;
    private void BuildRace(Control parent)
    {
        _race = new OldPcAvyl { Name = "Avyl", SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            FocusMode = Control.FocusModeEnum.All, ClipContents = true, CustomMinimumSize = new(420, 230) };
        _race.RecordChanged = MarkDesktopChanged;
        parent.AddChild(_race);
    }
}

// Godot adaptation of the owner's Avyl-Niva. Distances in metres, records in milliseconds.
public partial class OldPcAvyl : Control
{
    private enum Phase { Grid, Run, Pause, Finish }
    private Phase _phase;
    internal static readonly string[] Routes = ["Кара-Урман", "После дождя", "Белая ночь"];
    private static readonly string[] Paint = ["e34626", "168fd1", "ffc038", "f1e4ce"];
    private readonly float[] _distance = [0,7,12,19], _lane = [0,-3,2.5f,0];
    private int[] _records = new int[3];
    private int _route;
    private float _time, _speed, _slide, _hit;
    private const float Finish = 3600;
    internal Action? RecordChanged;
    private int Place => 1 + _distance.Skip(1).Count(d => d > _distance[0]);
    private readonly AudioStreamPlayer _motor = new() { Name = "Motor", VolumeDb = -20 };
    private static AudioStreamWav EngineLoop()
    {
        const int rate = 22050;
        var bytes = new byte[rate*2];
        var random = new Random(2121);
        for (int i=0;i<rate;i++)
        {
            double t = i*Math.Tau/rate;
            double pulse = 57*t+.15*Math.Sin(6*t);
            var tone = .37*Math.Sin(pulse)+.29*Math.Sin(2*pulse)+.13*Math.Sin(4*pulse)+.09*Math.Sin(171*t);
            short value = (short)(30000*(tone+.08*(random.NextDouble()-.5)));
            bytes[i*2]=(byte)value;
            bytes[i*2+1]=(byte)(value>>8);
        }
        return new AudioStreamWav { MixRate=rate, Format=AudioStreamWav.FormatEnum.Format16Bits,
            Data=bytes, LoopEnd=rate, LoopMode=AudioStreamWav.LoopModeEnum.Forward };
    }

    public override void _Ready()
    {
        _motor.Bus = AudioSettingsService.SfxBus;
        AddChild(_motor);
        FocusExited += Pause;
        VisibilityChanged += () => { if (!IsVisibleInTree()) Pause(); };
        GetWindow().FocusExited += Pause;
        Resized += QueueRedraw;
    }
    public override void _ExitTree() => GetWindow().FocusExited -= Pause;
    private void Pause() { if (_phase == Phase.Run) { _phase = Phase.Pause; QueueRedraw(); } }
    internal void ResetSession(int[] records)
    {
        _records = records;
        _time = _speed = _slide = _hit = _distance[0] = _lane[0] = 0;
        _distance[1]=7; _distance[2]=12; _distance[3]=19;
        _lane[1]=-3; _lane[2]=2.5f; _lane[3]=0;
        _phase = Phase.Grid;
        QueueRedraw();
    }
    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) GrabFocus();
        if (e is not InputEventKey { Pressed:true } key) return;
        var k = key.Keycode;
        if (k is not (Key.Space or Key.Enter or Key.R or Key.Up or Key.Down or Key.Left or Key.Right)) return;
        AcceptEvent();
        if (key.Echo) return;
        if (k == Key.R) ResetSession(_records);
        else if (k is Key.Space or Key.Enter)
        {
            if (_phase == Phase.Run) Pause();
            else { if (_phase == Phase.Finish) ResetSession(_records); _phase = Phase.Run; }
        }
        else if (_phase == Phase.Grid && k is Key.Left or Key.Right)
            _route = (_route + (k == Key.Left ? 2 : 1)) % 3;
        QueueRedraw();
    }
    private float Road(float d)
    {
        var a = d * Mathf.Pi / 600;
        return (34*Mathf.Sin(3*a)-17*Mathf.Sin(5*a)+8*Mathf.Sin(8*a)) * (1 + .14f*_route);
    }
    private float Slope(float d) => (Road(d+1)-Road(d-1))*.5f;
    public override void _Process(double delta)
    {
        if (_phase != Phase.Run || !HasFocus() || !IsVisibleInTree())
        {
            if (_motor.Playing) _motor.Stop();
            return;
        }
        _motor.Stream ??= EngineLoop();
        _motor.PitchScale = .78f+_speed*.014f+(_speed%11)*.065f;
        if (!_motor.Playing) _motor.Play();
        var dt = Math.Min(.05f, (float)delta);
        _time += dt; _hit -= dt;
        bool Held(Key arrow, Key letter) => Input.IsKeyPressed(arrow) || Input.IsPhysicalKeyPressed(letter);
        var steer = (Held(Key.Right,Key.D)?1:0) - (Held(Key.Left,Key.A)?1:0);
        var grass = Math.Abs(_lane[0]) > 5.65f;
        var target = Held(Key.Down,Key.S) ? 0 : grass ? 12 : Held(Key.Up,Key.W) ? 40 : 17;
        _speed = Mathf.MoveToward(_speed,target,dt*(_speed > target ? 14 : 7));
        var d = _distance[0];
        var curve = (Slope(d+2)-Slope(d-2))*.25f;
        _slide += dt*((steer*Math.Min(12,_speed*.7f)-_slide)*(_route == 1 ? 2.5f : 5f) - .72f*curve*_speed*_speed);
        _lane[0] += dt*_slide;
        if (Math.Abs(_lane[0]) > 8) { _lane[0] = Math.Sign(_lane[0])*8; _slide *= -.45f; _speed *= .8f; }
        _distance[0] += dt*_speed;
        for (int i=1;i<4;i++)
        {
            _distance[i] += dt*Math.Min(_time*6, 26+2*i+_route+1.4f*Mathf.Sin(_time*.66f+i));
            _lane[i] = (i==1 ? -3.4f : i==2 ? 3.4f : 0) + Mathf.Sin(_distance[i]*.029f+i*2);
            if (_hit <= 0 && Math.Abs(_distance[i]-_distance[0])<3.6f && Math.Abs(_lane[i]-_lane[0])<1.85f)
            {
                _hit=.55f; _speed*=.72f; _slide = _lane[0] < _lane[i] ? -9 : 9;
            }
        }
        if (_distance[0]>=Finish)
        {
            _phase = Phase.Finish;
            var ms = (int)(_time*1000);
            if (_records[_route]==0 || ms<_records[_route]) { _records[_route]=ms; RecordChanged?.Invoke(); }
        }
        QueueRedraw();
    }
    public override void _Draw()
    {
        float w=Size.X, h=Size.Y, d=_distance[0], baseX=Road(d), slope=Slope(d);
        if (h<1 || w<1) return;
        float Scale(float z) => h*.95f/(z+12);
        Vector2 At(float z,float x=0) => new(w/2+(Road(d+z)-baseX-z*slope+x-_lane[0])*Scale(z), h*.29f+7*Scale(z));
        void Box(float x,float y,float a,float b,string color) => DrawRect(new(x,y,a,b),new Color(color));
        void Text(string s,float x,float y,int size) => DrawString(ThemeDB.FallbackFont,new(x,y),s,HorizontalAlignment.Left,-1,size,Colors.White);
        Box(0,0,w,h,_route switch {1=>"829fad",2=>"37446c",_=>"67bfdc"});
        DrawCircle(new(w*.78f,h*.14f),h*.071f,new Color("fff7ce"));
        for(int i=0;i<31;i++) DrawCircle(new(w*i/30,h*.32f),h*(.06f+.07f*Math.Abs(Mathf.Sin(i*2.7f+slope))),new Color("368277"));
        Box(0,h*.32f,w,h,"639849");
        for (int n=(int)d+155;n>=(int)d-3;n--)
        {
            float z=n-d;
            void Strip(float l,float r,string col) => DrawColoredPolygon([At(z,l),At(z,r),At(z+1,r),At(z+1,l)],new Color(col));
            Strip(-6,6,(n+600)%6<3?"f2e7ce":"bc6445");
            Strip(-5.65f,5.65f,_route==1?"455666":"676969");
            if (n%10<4) Strip(-.09f,.09f,"ffe4ac");
            if (n%1200==0) for(int j=-10;j<10;j++) Strip(j*.55f,(j+1)*.55f,j%2==0?"ffffff":"212632");
            if (n%9==0)
            {
                float f=Scale(z); var p=At(z,n%18==0?10:-10);
                if (n%45==0)
                {
                    Box(p.X-3*f,p.Y-3*f,6*f,3*f,n%90==0?"c07b4e":"269487");
                    DrawColoredPolygon([p+new Vector2(-3.6f,-3)*f,p+new Vector2(0,-5)*f,p+new Vector2(3.6f,-3)*f],new Color("784536"));
                    for(int j=-1;j<2;j++) Box(p.X+(j*1.65f-.45f)*f,p.Y-2.3f*f,.9f*f,1.35f*f,"ffe5ad");
                }
                else
                {
                    Box(p.X-f*.2f,p.Y-4*f,.4f*f,4*f,"6e4937");
                    DrawCircle(p+Vector2.Up*4*f,2*f,new Color(n%27==0?"28654b":"3d793d"));
                }
            }
            for(int i=3;i>=0;i--)
            {
                if ((int)_distance[i]!=n) continue;
                float f=Scale(_distance[i]-d);
                var p=At(_distance[i]-d,_lane[i]);
                void Part(float x,float y,float width,float height,string c) => Box(p.X+x*f,p.Y-y*f,f*width,f*height,c);
                Part(-1,.11f,2,.15f,"252932");
                foreach(var x in new[]{-.92f,.59f}) Part(x,.48f,.33f,.49f,"151a22");
                var paint = i==0 && _hit>.4f ? "ffffff":Paint[i];
                Part(-.97f,1.15f,1.94f,.94f,paint); Part(-.83f,1.81f,1.66f,.84f,paint);
                Part(-.74f,1.7f,1.48f,.62f,"183748"); Part(-.7f,1.65f,1.4f,.12f,"92babb");
                Part(-.99f,.41f,1.98f,.15f,"252d34"); Part(-.37f,.78f,.74f,.22f,"f2eacc");
                foreach(var x in new[]{-.91f,.66f}) { Part(x,.94f,.25f,.42f,"ac2220"); Part(x,.94f,.25f,.14f,"ffc033"); }
            }
        }
        int font=(int)Math.Clamp(h*.037f,14,30);
        Box(0,0,w,font*2,"102136c9");
        Text($"{Place}/4     Круг {Math.Min(3,1+(int)d/1200)}/3     {_time:0.00} с",14,font*1.36f,font);
        Text($"{_speed*3.6f:0} км/ч",w-font*6,font*1.36f,font);
        if (_phase != Phase.Run)
        {
            Box(0,h*.24f,w,h*.48f,"0b2032dc");
            Text(_phase switch { Phase.Finish=>$"{Place} место   •   {_time:0.00} с", Phase.Pause=>"Пауза", _=>"АВЫЛ   4×4" },w*.055f,h*.39f,font*2);
            var record=_records[_route]>0?$"Рекорд  {_records[_route]/1000f:0.00} с":"Без рекорда";
            Text($"‹   {Routes[_route]}   ›      {record}",w*.055f,h*.51f,font);
            Text("Пробел — ехать / пауза     R — заново",w*.055f,h*.64f,font);
        }
        Box(0,h-font*1.8f,w,font*1.8f,"102136ce");
        Text("Стрелки / WASD — руль, газ и тормоз",14,h-font*.52f,font);
    }
}
