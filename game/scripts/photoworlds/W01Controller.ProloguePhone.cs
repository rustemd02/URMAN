using Godot;
using System;

namespace Urman.Godot;

public partial class W01Controller
{
    // One thread survives the cut from Kazan to the bus shelter.
    private CanvasLayer? _phoneLayer;
    private Control? _handset;
    private Label? _phoneNetwork, _phoneDraft;
    private readonly Panel[] _phoneTexts = new Panel[4];
    private Label? _today;
    private Panel? _outgoing;
    private Label? _callState;
    private Panel? _callButton;
    private Label? _answerPrompt;
    private bool _forestCallAnswered;
    private double _forestCallEndedAt = -1;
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
        // Register the live screen to the inner bezel of the gloved hand.
        _handset.AddChild(new TextureRect {
            Texture=PrologueTextureSlot("aidar_handset",null),
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            Position=new(-116,-33), Size=new(1028,1165),
            MouseFilter=Control.MouseFilterEnum.Ignore });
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
        _today=Ink(screen,"СЕГОДНЯ","98aaa9",17,191,148,140,26,true);

        void Bubble(int index, bool mine, string text, int width, int height)
        {
            var bubble=Shape(screen,mine?"285a53":"273842",mine?434-width:20,0,width,height,20);
            _phoneTexts[index]=bubble;
            Ink(bubble,text,mine?"ecffef":"f3f2ea",27,17,0,width-29,height);
        }
        Bubble(0,true,"Летом приеду, бабай.\nОбещаю.",361,88);
        _phoneTexts[0].Modulate=new Color(.79f,.84f,.86f);
        Bubble(1,true,"Бабай, я в автобусе.\nИз Казани выезжаем.",349,88);
        Bubble(2,false,"А я уж и спрашивать\nбоялся, улым.",354,88);
        Bubble(3,false,"Как сойдёшь, набери.\nЯ в сторожке буду.",337,88);
        var input = Shape(screen,"203039",18,703,418,67,30);
        _phoneDraft=Ink(input,"Сообщение","b9cbc9",25,20,0,386,67);
        _outgoing=Shape(screen,"121e24",0,48,454,730,0);
        Shape(_outgoing,"486960",158,115,138,138,69);
        Ink(_outgoing,"Б","f5f6e8",66,158,115,138,138,true).HorizontalAlignment=HorizontalAlignment.Center;
        Ink(_outgoing,"Бабай","f3f6ef",46,0,276,454,72,true).HorizontalAlignment=HorizontalAlignment.Center;
        _callState=Ink(_outgoing,"Вызов…","b9cbc9",27,0,356,454,56);
        _callState.HorizontalAlignment=HorizontalAlignment.Center;
        _answerPrompt = Ink(_outgoing, "", "d4f4e3", 29, 0, 508, 454, 60, true);
        _answerPrompt.HorizontalAlignment = HorizontalAlignment.Center;
        var button = _callButton = Shape(_outgoing,"ba4840",179,586,96,96,48);
        button.PivotOffset = new(48, 48);
        button.AddChild(new Line2D { Width=9, DefaultColor=Colors.White,
            BeginCapMode=Line2D.LineCapMode.Round, EndCapMode=Line2D.LineCapMode.Round,
            Points=new Vector2[] { new(25,55), new(25,48), new(34,43), new(48,41), new(62,43), new(71,48), new(71,55) } });
        Shape(screen,"a2b3b0",157,793,140,5,3);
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
        float cx = onBus ? Mathf.Max(viewport.X*.60f,viewport.X-612*scale) : viewport.X-391*scale;
        float sway = _accessibility.ReducedMotion ? 0 : Mathf.Sin((onBus ? _coachTime : (float)_nightmareElapsed)*1.69f);
        cx += sway*3*scale;
        phone.Position=new(cx-241,viewport.Y*.539f-421+sway*3*scale+(_accessibility.ReducedMotion?0:(1-lift)*viewport.Y));
        phone.RotationDegrees=_accessibility.ReducedMotion ? 0 : (onBus?-3f:2f)+(1-lift)*6+sway*.38f;
        phone.Modulate=new Color(onBus ? 1 : .81f, onBus ? .97f : .9f, 1, _accessibility.ReducedMotion ? lift : 1);
        phone.Visible = lift > 0;
        if (_phoneStage!=last)
        {
            _phoneStage=last;
            var bottom=683f;
            for (int i=_phoneTexts.Length-1;i>=0;i--)
            {
                if (i==0)
                {
                    _today!.Position=new(191,bottom-31);
                    bottom-=42;
                }
                var bubble=_phoneTexts[i];
                bubble.Visible=i<=last && bottom-bubble.Size.Y>=145;
                if (!bubble.Visible) continue;
                bottom-=bubble.Size.Y;
                bubble.Position=new(bubble.Position.X,bottom);
                bottom-=11;
            }
        }
        _phoneNetwork!.Text=onBus?"LTE":"Нет сети";
        _phoneNetwork.Modulate=onBus ? Colors.White : new Color("ffbd94");
        _outgoing!.Visible=!onBus && !_phonePinned;
        _phoneDraft!.Text=draft;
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
        // The reply reaches his pocket before he turns away from the bridge.
        if (previous < 4.4f && time >= 4.4f) PhoneChime();
        if (time<5.3f || time>=13.57f) { HideProloguePhone(); return; }
        if (previous<9.55f && time>=9.55f) PhoneChime();
        ShowThread(time<9.55f ? 2 : 3,"Сообщение",
            Mathf.SmoothStep(5.3f,5.88f,time)*(1-Mathf.SmoothStep(12.97f,13.57f,time)),true);
    }

    private void TickStopPhone(double t, bool gamepad)
    {
        // The very same handset that failed to dial at the stop now rings
        // without service. The answering voice comes from the room behind us.
        var ringing = _loop == Loop.Crossing && _phoneReachedAt >= 0;
        var sinceEnd = t - _forestCallEndedAt;
        if (!_nightmareClimax && (ringing || (_loop == Loop.Receiver && _forestCallEndedAt >= 0 && sinceEnd < 2.45)))
        {
            var liftTime = ringing ? (float)(t - _loopSince - _phoneReachedAt) : 1f;
            var amount = ringing ? Mathf.SmoothStep(0f, .38f, liftTime)
                : 1f - Mathf.SmoothStep(2f, 2.45f, (float)sinceEnd);
            ShowThread(3, "Сообщение", amount, false);
            _outgoing!.Visible = true;
            _callButton!.Visible = _answerPrompt!.Visible = ringing;
            if (ringing)
            {
                if (_callButton.RotationDegrees == 0)
                {
                    _callButton.RotationDegrees = -135;
                    ((StyleBoxFlat)_callButton.GetThemeStylebox("panel")).BgColor = new("32865a");
                }
                _answerPrompt.Text = InputBindingService.ActionHint("interact", gamepad) + "  Ответить";
            }
            _callState!.Text = ringing ? "Входящий вызов" : !_forestCallAnswered ? "Пропущенный вызов"
                : sinceEnd < 1 ? "00:00" : sinceEnd < 1.55 ? "00:01" : "Связь прервалась";
            _callState.Modulate = Colors.White;
            return;
        }
        if (t<1.55 || _nightmareClimax || _loop!=Loop.Door || _prologueHutExtinguished)
        {
            HideProloguePhone();
            return;
        }
        _phoneArrived=true;
        if (Fire(2,t>=3.35)) CallFailedTone();
        if (Fire(3,t>=5.02)) RingInForest(HutTrailPoint(1)+Vector3.Up,72);
        var visible=_phonePinned || (!_phoneDismissed && t<4.52);
        var lift=Mathf.MoveToward(_phoneLift,visible?1:0,(float)GetProcessDeltaTime()*3.8f);
        if (lift<=0) { HideProloguePhone(); return; }
        ShowThread(3,"Сообщение",lift,false);
        _callState!.Text=t<3.35 ? "Вызов…" : "Не удалось дозвониться";
        _callState.Modulate=t<3.35 ? Colors.White : new Color("ffb491");
    }

    private bool HandlePhoneInput(InputEvent e)
    {
        if (_loop == Loop.Crossing && _phoneReachedAt >= 0 && !_forestCallAnswered
            && PhoneVisible && !_nightmareClimax && e is not InputEventKey { Echo: true }
            && !e.IsActionPressed("pause") && e.IsActionPressed("interact")
            && _bridge?.ActiveSceneId == PrologueSceneId && !ProloguePresentationPaused()
            && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController { ModalOpen: false })
        {
            _forestCallAnswered = true;
            GetViewport().SetInputAsHandled();
            return true;
        }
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
        _outgoing=null;
        _today=null;
        _phoneNetwork=_phoneDraft=_callState=_answerPrompt=null;
        _callButton=null;
        _forestCallAnswered=false;
        _forestCallEndedAt=_phoneReachedAt=-1;
        _phoneStage=-1;
        _phoneArrived=_phonePinned=_phoneDismissed=false;
        _phoneLift=0;
    }
}
