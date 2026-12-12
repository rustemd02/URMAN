using Godot;
using System;

namespace Urman.Godot;

public partial class W01Controller
{
    // One thread survives the cut from the bridge to the bus shelter.
    private CanvasLayer? _phoneLayer;
    private Control? _handset;
    private Label? _phoneNetwork, _phoneDraft, _phoneHint;
    private readonly Panel[] _phoneTexts = new Panel[6];
    private bool _phoneArrived, _phonePinned, _phoneDismissed;
    private float _phoneLift;
    private int _phoneStage = -1;
    private bool PhoneVisible => _phoneLayer is { Visible: true } && _phoneLift > .02f;

    private void BuildPhone()
    {
        if (_phoneLayer != null) return;
        _phoneLayer = new CanvasLayer { Name = "AidarMessages", Layer = 38 };
        AddChild(_phoneLayer);
        Panel Shape(Node parent, string color, float x, float y, float w, float h, int radius)
        {
            var box = new Panel { Position = new(x,y), Size = new(w,h), MouseFilter = Control.MouseFilterEnum.Ignore };
            var style = new StyleBoxFlat { BgColor = new Color(color) };
            style.SetCornerRadiusAll(radius);
            box.AddThemeStyleboxOverride("panel",style);
            parent.AddChild(box);
            return box;
        }
        Label Ink(Node parent, string text, string tint, int font, float x,float y,float w,float h,bool bold=false)
        {
            var label = new Label { Text=text, Position=new(x,y), Size=new(w,h),
                VerticalAlignment=VerticalAlignment.Center, MouseFilter=Control.MouseFilterEnum.Ignore };
            label.AddThemeFontOverride("font",bold ? UrmanUiTheme.BodyBoldFont : UrmanUiTheme.BodyFont);
            label.AddThemeFontSizeOverride("font_size",font);
            label.AddThemeColorOverride("font_color",new Color(tint));
            parent.AddChild(label);
            return label;
        }
        _handset = new Control { Name="Handset", Size=new(482,842), PivotOffset=new(241,421),
            MouseFilter=Control.MouseFilterEnum.Ignore };
        _phoneLayer.AddChild(_handset);
        Shape(_handset,"030a1166",-9,9,500,852,57);
        Shape(_handset,"69675f",0,0,482,842,52);
        Shape(_handset,"0a0c0e",3,3,476,836,50);
        Shape(_handset,"383e40",479,185,6,94,3);
        Shape(_handset,"383e40",-3,131,5,120,2);
        var screen=Shape(_handset,"121e24",14,14,454,814,40);
        Shape(screen,"030708",172,12,110,24,12);
        Shape(screen,"233542",254,18,11,11,6);
        _phoneNetwork=Ink(screen,"LTE","d4e4df",19,34,11,128,26,true);
        Ink(screen,"38%","deebe7",18,350,10,49,26,true);
        Shape(screen,"bbcdca",396,17,27,13,3);
        Shape(screen,"19292d",398,19,23,9,2);
        Shape(screen,"ade3cd",399,20,9,7,1);
        Shape(screen,"678e83",22,59,61,61,31);
        Ink(screen,"Б","f5f6e8",34,43,61,45,54,true);
        Ink(screen,"Бабай","f3f6ef",33,99,51,290,43,true);
        Ink(screen,"Мансур   ·   SMS","90aaa8",21,100,93,260,26);
        Shape(screen,"34454b",0,138,454,1,0);
        Ink(screen,"СЕГОДНЯ","98aaa9",17,191,148,140,26,true);

        void Bubble(int index, bool mine, string text, int width, int height)
        {
            var bubble=Shape(screen,mine?"285a53":"273842",mine?434-width:20,0,width,height,20);
            _phoneTexts[index]=bubble;
            Ink(bubble,text,mine?"ecffef":"f3f2ea",27,17,0,width-29,height);
        }
        Bubble(0,false,"Улым, ты в этот раз точно\nприедешь?",345,88);
        Bubble(1,true,"Бабай, я уже на мосту.",309,58);
        Bubble(2,false,"Тогда ставлю тесто.\nС картошкой будешь?",313,88);
        Bubble(3,true,"А я помогу лепить.\nТы где?",341,88);
        Bubble(4,false,"Еду мимо родника. Встречу\nна остановке. Глянь, там ещё\nвисит листок с синей\nварежкой?",392,152);
        Bubble(5,false,"Буду через 20 минут.\nЖди.",311,90);
        var input = Shape(screen,"203039",18,703,418,67,30);
        _phoneDraft=Ink(input,"Сообщение","b9cbc9",25,20,0,386,67);
        Shape(screen,"a2b3b0",157,793,140,5,3);
        _phoneHint=Ink(_phoneLayer,"","f0f3ed",23,0,0,450,42,true);
        _phoneHint.HorizontalAlignment=HorizontalAlignment.Right;
        _phoneHint.AddThemeConstantOverride("outline_size",6);
        _phoneHint.AddThemeColorOverride("font_outline_color",Colors.Black);
    }

    private void ShowThread(int last, string draft, float lift, bool onBus)
    {
        BuildPhone();
        _phoneLayer!.Visible = true;
        _phoneLift=lift;
        var viewport=GetViewport().GetVisibleRect().Size;
        float scale=Mathf.Min(viewport.Y*.83f/842,viewport.X*(onBus ? .56f : .45f)/482)
            * Mathf.Clamp((float)_accessibility.TextScale,1f,1.10f);
        var phone=_handset!;
        phone.Scale=Vector2.One*scale;
        float cx = onBus ? viewport.X*.58f : viewport.X-278*scale;
        phone.Position=new(cx-241,viewport.Y*.51f-421+(_accessibility.ReducedMotion?0:(1-lift)*viewport.Y));
        phone.RotationDegrees=_accessibility.ReducedMotion ? 0 : (onBus?-3f:2f)+(1-lift)*6;
        phone.Modulate=new Color(1,1,1,lift);
        if (_phoneStage!=last)
        {
            _phoneStage=last;
            var bottom=683f;
            for (int i=_phoneTexts.Length-1;i>=0;i--)
            {
                var bubble=_phoneTexts[i];
                bubble.Visible=i<=last && bottom-bubble.Size.Y>=181;
                if (!bubble.Visible) continue;
                bottom-=bubble.Size.Y;
                bubble.Position=new(bubble.Position.X,bottom);
                bottom-=11;
            }
        }
        _phoneNetwork!.Text=onBus?"LTE":"Нет сети";
        _phoneNetwork.Modulate=onBus ? Colors.White : new Color("ffbd94");
        _phoneDraft!.Text=draft;
        _phoneHint!.Visible=false;
    }

    private void PhoneChime()
    {
        if (DisplayServer.GetName()=="headless") return;
        const int rate=22050;
        var bytes = new byte[rate];
        for(int i=0;i<bytes.Length/2;i++)
        {
            double t=i/(double)rate;
            double Note(double start,double hz)
            {
                var x=t-start;
                return x<0 ? 0 : Math.Sin(Math.Tau*hz*x)*Math.Exp(-12*x)*Math.Min(1,300*x);
            }
            short signal=(short)(11500*(Note(0,830)+Note(.105,1245)+.28*Note(0,125)));
            bytes[2*i]=(byte)signal; bytes[2*i+1]=(byte)(signal>>8);
        }
        AudioSettingsService.EnsureBuses();
        var ping=new AudioStreamPlayer { Bus=AudioSettingsService.SfxBus, VolumeDb=-8,
            Stream=new AudioStreamWav { MixRate=rate, Format=AudioStreamWav.FormatEnum.Format16Bits, Data=bytes } };
        AddChild(ping);
        ping.Finished+=ping.QueueFree;
        ping.Play();
    }

    private void CoachPhone(float time, float previous)
    {
        if (time<4.2f || time>=22.2f) { HideProloguePhone(); return; }
        if (previous<4.2f || (previous<10 && time>=10) || (previous<16 && time>=16)) PhoneChime();
        var last=time switch { <7.8f=>0, <10f=>1, <13.9f=>2, <16f=>3, _=>4 };
        var draft=time switch
        {
            >=5.5f and <6.65f=>"Прости, что так долго…",
            >=6.65f and <7.8f=>"Бабай, я уже на мосту.",
            >=12.4f and <13.9f=>"А я помогу лепить. Ты где?",
            _=>"Сообщение"
        };
        ShowThread(last,draft,Mathf.SmoothStep(4.2f,4.7f,time)*(1-Mathf.SmoothStep(21.75f,22.2f,time)),true);
    }

    private void TickStopPhone(FirstPersonController player, double t)
    {
        if (t<1.65 || _nightmareClimax || _loop!=Loop.Door || _prologueHutExtinguished)
        {
            HideProloguePhone();
            return;
        }
        if (!_phoneArrived)
        {
            _phoneArrived=true;
            PhoneChime();
        }
        var visible=_phonePinned || (!_phoneDismissed && t<8.5);
        var lift=Mathf.MoveToward(_phoneLift,visible?1:0,(float)GetProcessDeltaTime()*3.8f);
        ShowThread(5,"Нет сети",lift,false);
        var pad=player.CurrentInputDevice=="gamepad";
        _phoneHint!.Visible = visible || (t<16 && !_stopLeft);
        _phoneHint.Text=(pad ? "[Крестовина ↑]" : "[P]")+"   "+(visible?"Убрать телефон":"Прочесть SMS");
        _phoneHint.Position=new Vector2(GetViewport().GetVisibleRect().Size.X-490,18);
        _handset!.Visible=lift>0;
    }

    private bool HandlePhoneInput(InputEvent e)
    {
        if (!_phoneArrived || _loop!=Loop.Door || _nightmareClimax || _prologueHutExtinguished
            || _bridge?.ActiveSceneId != PrologueSceneId || ProloguePresentationPaused()
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController { ModalOpen:false }
            || (e is not InputEventKey { Pressed:true, Echo:false, PhysicalKeycode:Key.P }
                && e is not InputEventJoypadButton { Pressed:true, ButtonIndex:JoyButton.DpadUp })) return false;
        _phonePinned=!PhoneVisible;
        _phoneDismissed=true;
        GetViewport().SetInputAsHandled();
        return true;
    }

    private void HideProloguePhone()
    {
        if (_phoneLayer != null) _phoneLayer.Visible=false;
        _phoneLift=0;
    }

    private void ResetPhone()
    {
        if (GodotObject.IsInstanceValid(_phoneLayer)) _phoneLayer!.QueueFree();
        _phoneLayer=null;
        _handset=null;
        _phoneNetwork=_phoneDraft=_phoneHint=null;
        _phoneStage=-1;
        _phoneArrived=_phonePinned=_phoneDismissed=false;
        _phoneLift=0;
    }
}
