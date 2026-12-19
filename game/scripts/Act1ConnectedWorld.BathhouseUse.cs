using Godot;
using System.Text.Json.Nodes;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private const string BathRoutines="bathhouse/routines";
    private InteractionTarget? _bathLadleTarget, _bathWetSwitch, _bathDrySwitch, _bathTeaTarget;
    private Node3D? _munchaLadle;
    private MeshInstance3D? _ladleSurface, _teaSurface;
    private bool _wetOff, _dryOff, _projectedBath;
    private object? _munchaSession;
    private Tween? _ladleTween;

    private bool BathFlag(string key) => YardMechanism.Flag(_facilityProps,BathRoutines,key);
    private static JsonObject BathChange(string key,bool value) => new() { ["propId"]=BathRoutines,[key]=value };
    private Task<bool> SetBathFlag(string key,bool value,string line,Vector3 at,string sound="") =>
        CommitFacilityProps(new JsonArray(BathChange(key,value)),line,_bathhouse!.ToGlobal(at),sound);

    private void BathHint(string text) =>
        (GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)?.NotifyTraversal(text);

    private void FitMunchaActions(Node3D bath)
    {
        _munchaLadle=bath.GetNode<Node3D>("BathTubLadle");
        _ladleSurface=new MeshInstance3D { Name="WaterInScoop",Position=new(0,.026f,0),
            Mesh=new CylinderMesh { TopRadius=.075f,BottomRadius=.074f,Height=.003f,RadialSegments=24 },
            MaterialOverride=bath.GetNode<MeshInstance3D>("BathOakTub/Water").MaterialOverride,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off };
        _munchaLadle.AddChild(_ladleSurface);
        _teaSurface=bath.GetNode<MeshInstance3D>("BathAnteroom/BathTea");
        _munchaRadio=new AudioStreamPlayer3D { Name="BathReceiver",Position=new(-1.68f,.88f,.68f),
            Bus=AudioSettingsService.SfxBus,VolumeDb=-19,UnitSize=1.5f,MaxDistance=5.5f,
            Stream=ResourceLoader.Load<AudioStream>("res://assets/audio/act1/sound_mood/tv_static.wav") };
        bath.AddChild(_munchaRadio);

        InteractionTarget Action(string id,string label,Vector3 centre,Vector3 box,Func<Task> run,bool exterior=false)
        {
            return BathLocalTarget("BathUse"+id,id,label,centre,box,() =>
            {
                if(_facilityBusy || _bathIgnitionPending || !FacilityExteriorActive ||
                    _runtimeBridge?.CapturePlayTimeBlocks()!=RuntimeBridge.PlayTimeBlock.None ||
                    GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player ||
                    player.VehicleControlled || player.ModalOpen || player.GlobalPosition.DistanceSquaredTo(bath.ToGlobal(centre))>12 ||
                    (!exterior && !BathPlayerInside())) return Task.CompletedTask;
                return run();
            });
        }
        InteractionTarget Switch(bool wet)
        {
            var key=wet?"wetOff":"dryOff";
            var at=wet?new Vector3(1.364f,1.36f,.225f):new Vector3(1.837f,1.38f,.712f);
            var toward=wet?Vector3.Forward:Vector3.Left;
            var size=wet?new Vector3(.105f,.14f,.041f):new Vector3(.041f,.14f,.105f);
            AddVisualBox(bath,key+"Plate",size,at,"c1af8f","wood_painted_trim");
            AddVisualBox(bath,key+"Key",size*.72f,at+toward*.022f,"554339","metal");
            return Action(key,"Погасить свет",at+toward*.044f,size*1.95f,async ()=>{
                bool off=!BathFlag(key);
                if(await SetBathFlag(key,off,off?"Свет погас.":"Лампа зажглась.",at,"keyboard_key") && off)
                    _bathSpirit?.Disturb(wet?"dark":"mirror");
            });
        }
        _bathWetSwitch=Switch(true);
        _bathDrySwitch=Switch(false);
        _bathTapTarget=Action("tap","Долить воды из бачка",new(-.4f,.842f,1.975f),new(.215f,.182f,.174f),RefillBathWater);
        Action("rinse","Ополоснуть полок",new(1.13f,.486f,-1.69f),new(.37f,.09f,.64f),
            ()=>WashInMuncha(false));
        Action("basin","Умыться",new(1.59f,1.025f,-.98f),new(.456f,.18f,.45f),
            ()=>WashInMuncha(true));
        Action("soap","Намылить руки",new(1.74f,1.485f,-.49f),new(.19f,.15f,.23f),async ()=>{
            if(BathFlag("soap")) { BathHint("Теперь смыть пену над тазом.");return; }
            await SetBathFlag("soap",true,"Руки в пене. Надо смыть.",new(1.74f,1.46f,-.49f));
        });
        Action("towel","Вытереться",new(1.38f,1.5f,2.22f),new(.32f,.65f,.2f),async ()=>{
            if(!BathFlag("wet")) { BathHint("Полотенце сухое.");return; }
            await SetBathFlag("wet",false,"От полотенца пахнет дымом.",new(1.38f,1.5f,2.22f));
        });
        Action("whisk","Запарить веник",new(1.17f,.51f,-.936f),new(.35f,.13f,.52f),async ()=>{
            if(BathFlag("whisk")){BathHint("Веник уже размяк.");return;}
            if(FacilityNumber(_facilityProps,BathStoveKey,"heatUntil")<=_runtimeBridge!.PlayTimeSeconds)
            { BathHint("Надо протопить баню.");return; }
            if(await SetBathFlag("whisk",true,"От мокрых листьев пахнет берёзой.",new(1.17f,.5f,-.94f)))
                _bathSteamAtmosphere?.PlayWaterScoop();
        });
        Action("mirror","Вглядеться в зеркало",new(-.53f,1.53f,.53f),new(.53f,.78f,.06f),()=>{
            _bathSpirit?.Disturb("mirror");return Task.CompletedTask;
        });
        Action("coat","Проверить карманы",new(.82f,1.44f,2.18f),new(.43f,.65f,.25f),()=>{
            BathHint("В подкладке застрял сухой лист.");_bathSpirit?.Disturb("coat");return Task.CompletedTask;
        });
        Action("radio","Повернуть ручку приёмника",new(-1.65f,.88f,.68f),new(.18f,.235f,.35f),()=>{
            UiFoley.PlayWorld(this,_munchaRadio.GlobalPosition,"keyboard_key");
            if(_munchaRadio.Playing) {_munchaRadio.Stop();_radioTime=0;}
            else {_radioTime=3.1f;_munchaRadio.Play();_bathSpirit?.Disturb("radio");}
            return Task.CompletedTask;
        });
        _bathTeaTarget=Action("tea","Выпить чаю",new(-1.4f,.84f,1.13f),new(.32f,.21f,.31f),async ()=>{
            bool empty=!BathFlag("teaEmpty");
            if(await SetBathFlag("teaEmpty",empty,empty?"Чай ещё горячий.":"Налил из термоса.",new(-1.4f,.84f,1.13f)))
                _bathSteamAtmosphere?.PlayWaterScoop();
        });
        Action("cask",VillageSeason.Winter?"Постучать по льду":"Коснуться воды",new(-1.735f,_bathCaskTop,-3.03f),
            new(.54f,.24f,.54f),()=>{
                UiFoley.PlayWorld(this,bath.ToGlobal(new(-1.735f,_bathCaskTop,-3.03f)),VillageSeason.Winter?"wood_tap":"metal_rattle");
                _bathSpirit?.Disturb("cask");return Task.CompletedTask;
            },true);
        Action("pane","Заглянуть в окно",new(.65f,1.725f,-2.613f),new(.48f,.33f,.055f),()=>{
            _bathSpirit?.Disturb("outside");return Task.CompletedTask;
        },true);
    }

    private InteractionTarget? _bathTapTarget;
    private bool BathTankHasWater => FacilityNumber(_facilityProps,"bathhouse/water","tankLadles",40)>=1;
    private string BathWaterHint => BathTankHasWater
        ? "Кадка пуста. Долей воды из бачка в предбаннике."
        : "Воды не осталось ни в кадке, ни в бачке.";

    private async Task WashInMuncha(bool face)
    {
        var amount=FacilityNumber(_facilityProps,"bathhouse/water","ladles",8);
        if(amount<1){BathHint(BathWaterHint);return;}
        if(!BathFlag("ladle")){BathHint("Набери воды ковшом из кадки.");return;}
        var change=BathChange("ladle",false);
        if(face) {change["wet"]=true;change["soap"]=false;}
        else change["rinsed"]=true;
        var line=face?(BathFlag("soap")?"Вода смыла пену.":"Холодная вода обожгла лицо."):"Вода ушла в щели между досками.";
        if(!await CommitFacilityProps(new JsonArray(change,new JsonObject {["propId"]="bathhouse/water",["ladles"]=amount-1}),
            line,_bathhouse!.ToGlobal(face?new(1.59f,.99f,-.98f):new(1.12f,.46f,-1.66f))))return;
        _bathSteamAtmosphere?.PlayWaterScoop();
        _bathSpirit?.Disturb("water");
    }

    private void ProjectMunchaDetails()
    {
        if(_bathhouse is not {} bath || _munchaLadle is null) return;
        bool fresh=!_projectedBath || !ReferenceEquals(_munchaSession,_facilitySession);
        if(fresh)
        {
            _projectedBath=true;
            _munchaSession=_facilitySession;
            _munchaRadio?.Stop();_fillTime=_radioTime=_printTime=_mirrorTime=_powerDip=0;
            _bathSpirit?.ResetVisit();
        }
        _wetOff=BathFlag("wetOff");_dryOff=BathFlag("dryOff");
        _bathWetSwitch!.Prompt=_wetOff?"Включить свет":"Погасить свет";
        _bathDrySwitch!.Prompt=_dryOff?"Включить свет":"Погасить свет";
        if(_bathSpirit!=null)_bathSpirit.LampOff=_wetOff;
        _munchaRinse!.Visible=BathFlag("rinsed");
        _teaSurface!.Visible=!BathFlag("teaEmpty");
        _bathTeaTarget!.Prompt=_teaSurface.Visible?"Выпить чаю":"Налить из термоса";
        var whisk=_munchaWhisk!;
        if(whisk.MaterialOverride is StandardMaterial3D leaves)
        {
            leaves.AlbedoColor=BathFlag("whisk")?new Color("799060"):Colors.White;
            leaves.Roughness=BathFlag("whisk")?.37f:.84f;
        }
        float level=Mathf.Clamp((float)FacilityNumber(_facilityProps,"bathhouse/water","ladles",8)/8,0,1);
        var sheet=bath.GetNode<MeshInstance3D>("BathOakTub/Water");
        sheet.Visible=level>0;
        sheet.Position=Vector3.Down*((1-level)*.20f);
        if(_bathWater!=null)
        {
            _bathWater.Position=Vector3.Up*Mathf.Lerp(-.155f,.113f,level);
            _bathWater.Scale=new(.85f+.15f*level,1,.85f+.15f*level);
        }
        bool full=BathFlag("ladle")&&level>0;
        if (_bathTapTarget is not null)
            _bathTapTarget.Prompt=level>=1?"Кадка полна":BathTankHasWater?"Долить воды из бачка":"Бачок пуст";
        _bathLadleTarget!.Prompt=full?"Вылить воду обратно":level>0?"Зачерпнуть воды":"Проверить запас воды";
        if(!fresh&&_ladleSurface!.Visible==full)return;
        _ladleSurface!.Visible=full;
        var angles=full?new Vector3(0,-12,0):new Vector3(-13,-12,9);
        var at=full?new Vector3(1.504f,1.179f,-1.817f):new Vector3(1.53f,1.157f,-1.817f);
        if (IsInstanceValid(_ladleTween) && _ladleTween!.IsValid()) _ladleTween.Kill();
        if(fresh){_munchaLadle.Position=at;_munchaLadle.RotationDegrees=angles;return;}
        _ladleTween=_munchaLadle.CreateTween().SetTrans(Tween.TransitionType.Sine);
        if(full)_ladleTween.TweenProperty(_munchaLadle,"position",new Vector3(1.604f,1.102f-(1-level)*.2f,-1.85f),.22);
        _ladleTween.TweenProperty(_munchaLadle,"position",at,.31);
        _ladleTween.Parallel().TweenProperty(_munchaLadle,"rotation_degrees",angles,.31);
    }
}
