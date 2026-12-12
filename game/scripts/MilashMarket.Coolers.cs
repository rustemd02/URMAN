using Godot;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Urman.Godot;

public partial class MilashMarket
{
    private sealed class ColdLeaf
    {
        internal required AnimatableBody3D Pivot;
        internal required MeshInstance3D Glass;
        internal required InteractionTarget Grip;
        internal required InteractionTarget Face;
        internal Node3D? Fragments;
        internal bool Open, Broken;
        internal float Travel;
    }
    private readonly List<ColdLeaf> _coldDoors = [];
    private const float ColdFront = -3.77f, GlassPlane = ColdFront+.11f, LeafSpan=.824f;
    private static readonly Vector2 DoorHalf = new(.375f,.833f);
    private AudioStream? _breakingSound;

    private void BuildColdAisle()
    {
        var dark=TillFinish("202728",.35f,.2f);
        var black=TillFinish("15191b",.73f);
        var ice=ShellGlow("d5faff",1.82f);
        var glass=TillFinish("b2dfef",.29f,.015f);
        glass.MetallicSpecular=.09f;
        glass.Transparency=BaseMaterial3D.TransparencyEnum.Alpha;
        glass.AlbedoColor=new Color(.66f,.84f,.90f,.078f);
        glass.CullMode=BaseMaterial3D.CullModeEnum.Disabled;
        var trim=TillFinish("818a8d",.21f,.85f);
        var headers=new[]{"ЭЧЕМЛЕКЛӘР", "СӨТ", "ТУҢДЫРМА"};
        for (int c=0;c<3;c++)
        {
            float x=(c-1)*2.70f;
            var rack=Rack("Chiller"+c,x,-4.115f,0,2.60f,2.30f,.69f);
            var batch=new ShellBatch();
            var ambient = c==0 ? _crate : c==1 ? _pine : TillFinish("246182",.39f);
            batch.Box(dark,new(0,1.14f,-.323f),new(2.6f,2.28f,.044f));
            batch.Box(black,new(0,.122f,0),new(2.60f,.244f,.718f));
            for (int i=0;i<8;i++)
                batch.Box(trim,new(-.07f,.05f+i*.021f,.36f),new(2.28f,.004f,.012f));
            batch.Box(dark,new(1.11f,.141f,.372f),new(.25f,.095f,.027f));
            Caption(rack,new(1.11f,.142f,.389f), c==2?"−18 °C":"+4 °C", .171f, new Color("80ff9e"));
            foreach (var s in new[]{-1,1})
                batch.Box(dark,new(s*1.268f,1.17f,.035f),new(.064f,2.29f,.776f));
            batch.Box(ambient,new(0,2.16f,.028f),new(2.6f,.306f,.80f));
            batch.Box(_rail,new(0,2.304f,.433f),new(2.59f,.015f,.018f));
            Caption(rack,new(0,2.156f,.437f),headers[c],headers[c].Length*.105f,Colors.White);
            for (int j=0;j<=3;j++)
            {
                float dx=(j-1.5f)*LeafSpan;
                batch.Box(black,new(dx,1.123f,.365f),new(.033f,1.778f,.095f));
                batch.Box(ice,new(dx,1.123f,.38f),new(.016f,1.686f,.079f));
                if(j<3) BuildColdLeaf(x+dx,dark,trim,glass);
            }
            for(int k=0;k<4;k++)
            {
                float y=.297f+k*.422f;
                batch.Box(black,new(0,y-.019f,.015f),new(2.51f,.036f,.656f));
                batch.Box(trim,new(0,y-.03f,.346f),new(2.51f,.061f,.016f));
                batch.Box(ice,new(0,y-.052f,.257f),new(2.46f,.006f,.015f));
                batch.Rod(_rail,new(-1.22f,y+.028f,.34f),new(1.22f,y+.028f,.34f),.004f);
                for(int d=-9;d<=9;d++)
                    batch.Rod(_rail,new(d*.13f,y+.026f,.34f),new(d*.13f,y-.013f,.34f),.0025f);
                int[] ids = c==0 ? k switch {
                    0=>[4,5,6,7], 1=>[1,2,3], 2=>[0,88,90], _=>[89,91,88]
                } : [8*c+2*k,8*c+2*k+1];
                var slot=2.432f/ids.Length;
                for(int i=0;i<ids.Length;i++)
                {
                    var dx=(i-(ids.Length-1)*.5f)*slot;
                    Display(rack,batch,ids[i],dx,y,.345f,slot-.014f,4);
                }
            }
            batch.Mount(rack,"ChillerTrim");
            var lamp = new OmniLight3D { Name="CaseLighting", Position=new(0,1.37f,.231f),
                LightColor=new Color("def4ff"), LightEnergy=.55f, LightSpecular=.08f, OmniRange=2.13f, OmniAttenuation=.86f,
                ShadowEnabled=false, DistanceFadeEnabled=true, DistanceFadeBegin=9, DistanceFadeLength=4 };
            rack.AddChild(lamp);
        }
    }

    private void BuildColdLeaf(float x, Material dark, Material trim, Material glass)
    {
        int i=_coldDoors.Count;
        var hinge=new AnimatableBody3D { Name="RefrigeratorDoor"+i, CollisionLayer=2,CollisionMask=0,
            Position=new(x,1.126f,GlassPlane),SyncToPhysics=false };
        AddChild(hinge);
        var frame=new ShellBatch();
        foreach (var sign in new[]{-1,1})
        {
            frame.Box(dark,new(LeafSpan*.5f+sign*.393f,0,0),new(.034f,1.754f,.051f));
            frame.Box(dark,new(LeafSpan*.5f,sign*.855f,0),new(.81f,.043f,.051f));
            frame.Box(trim,new(LeafSpan*.5f+sign*.379f,0,.026f),new(.006f,1.709f,.006f));
            frame.Rod(trim,new(.78f,sign*.28f,.018f),new(.78f,sign*.28f,.094f),.016f);
            frame.Rod(trim,new(.018f,sign*.77f-.047f,.024f),new(.018f,sign*.77f+.047f,.024f),.022f);
        }
        frame.Rod(trim,new(.78f,-.296f,.092f),new(.78f,.296f,.092f),.018f);
        frame.Rod(dark,new(.78f,-.204f,.092f),new(.78f,.204f,.092f),.021f);
        frame.Mount(hinge,"Gasket");
        var at=new Vector3(LeafSpan*.5f,0,0);
        var pane=new MeshInstance3D { Name="InsulatedGlass", Position=at,
            Mesh=new BoxMesh { Size=new(.754f,1.67f,.013f) }, MaterialOverride=glass,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off };
        hinge.AddChild(pane);
        hinge.AddChild(new CollisionShape3D { Position=at, Shape=new BoxShape3D { Size=new(.812f,1.755f,.05f) } });
        var grip=Target(hinge,"pull-"+i,"Открыть холодильник",new(.784f,0,.081f),new(.105f,.76f,.154f),()=>ToggleCold(i));
        var face=Target(hinge,"cool-"+i,"Открыть холодильник",at+new Vector3(0,0,.046f),new(.78f,1.66f,.028f),()=>ToggleCold(i));
        _coldDoors.Add(new ColdLeaf { Pivot=hinge, Glass=pane, Grip=grip, Face=face });
    }

    private void ToggleCold(int index)
    {
        var door=_coldDoors[index];
        door.Open=!door.Open;
        door.Grip.Prompt=door.Open ? "Закрыть холодильник" : "Открыть холодильник";
        UiFoley.PlayWorld(this,door.Grip.GlobalPosition,"metal_rattle",-23,4,.85f);
        if(door.Open) Hint("Выберите товар. Удерживайте Alt, чтобы рассмотреть этикетку.");
    }

    private void TickColdAisle(float dt, Vector3 p)
    {
        foreach(var d in _coldDoors)
        {
            if (d.Travel==0 && !d.Open) continue;
            if (p.DistanceSquaredTo(d.Pivot.Position)>10) d.Open=false;
            var next=Mathf.MoveToward(d.Travel,d.Open?1:0,dt*1.6f);
            if(next==d.Travel) continue;
            float angle=-1.52f*Mathf.SmoothStep(0,1,next);
            var basis=new Basis(Vector3.Up,angle);
            float Gap(Vector3 at, Basis b)
            {
                var off=b.Transposed()*(at-d.Pivot.Position);
                return new Vector2(off.X-Mathf.Clamp(off.X,0,LeafSpan),off.Z).Length();
            }
            bool Obstructed(Vector3 at,float radius) => Gap(at,basis)<Math.Min(radius,Gap(at,d.Pivot.Basis)-.0001f);
            if (Obstructed(p,.325f) || _trolleys.Any(t=>Obstructed(t.Body.Position,.409f))) continue;
            d.Travel=next;
            d.Pivot.Basis=basis;
            d.Face.SetPresentationEnabled(!d.Broken && next<.38f);
            if(next==0)
            {
                d.Grip.Prompt="Открыть холодильник";
                UiFoley.PlayWorld(this,d.Grip.GlobalPosition,"metal_rattle",-27,3,.68f);
            }
        }
    }

    private void ResetColdAisle()
    {
        var props=_bridge!.SelectWorldProps();
        for(int i=0;i<_coldDoors.Count;i++)
        {
            var d=_coldDoors[i];
            if(IsInstanceValid(d.Fragments)) d.Fragments!.QueueFree();
            d.Fragments=null;
            d.Travel=0;
            d.Pivot.Basis=Basis.Identity;
            d.Open=false;
            d.Broken=_session!=null && props.TryGetProperty("milash/cooler/"+i,out _);
            d.Glass.Visible=!d.Broken;
            d.Face.SetPresentationEnabled(!d.Broken);
            d.Grip.Prompt="Открыть холодильник";
        }
    }

    private void GlassAudio(Node3D owner, Vector3 at, float pitch)
    {
        if (DisplayServer.GetName()=="headless") return;
        const string file="res://assets/audio/act1/milash/window.wav";
        _breakingSound ??= ResourceLoader.Exists(file) ? ResourceLoader.Load<AudioStream>(file)
            : AudioStreamWav.LoadFromFile(ProjectSettings.GlobalizePath(file));
        var sound=new AudioStreamPlayer3D { Position=at, Stream=_breakingSound ?? PaneSound(),
            UnitSize=2, MaxDistance=18, Bus=AudioSettingsService.SfxBus, VolumeDb=-4,PitchScale=pitch };
        owner.AddChild(sound);
        sound.Play();
    }

    private void TryCartImpact(Transform3D before, Vector3 move, Transform3D step, Vector3 speed)
    {
        // Count only a blocked sweep against the glass plane. Tangential motion,
        // starting a turn against a shelf and brushing a handle are harmless.
        if(_bridge?.SessionIdentity==null || move.LengthSquared()<.00001f) return;
        var stopped=move-(step.Origin-before.Origin);
        bool Contact(Transform3D pane,Vector2 half,out Vector3 hit)
        {
            hit=default;
            var normal=pane.Basis.Z;
            var offset=normal.Dot(before.Origin-pane.Origin);
            var sign=Mathf.Sign(offset);
            if (-speed.Dot(normal)*sign<2.35f || -stopped.Dot(normal)*sign<.0004f) return false;
            var x=step.Basis.X;
            var z=step.Basis.Z;
            var corner=step.Origin-(x*(Mathf.Sign(normal.Dot(x))*TrolleyVolume.X*.5f)
                +z*(Mathf.Sign(normal.Dot(z))*TrolleyVolume.Z*.5f))*sign;
            var relative=pane.AffineInverse()*corner;
            if (Mathf.Abs(relative.Z)>.14f || Mathf.Abs(relative.X)>half.X+.05f) return false;
            hit=new(Mathf.Clamp(relative.X,-half.X+.04f,half.X-.04f),
                Mathf.Clamp(.782f-pane.Origin.Y,-half.Y+.055f,half.Y-.055f),0);
            return true;
        }
        if(!_paneOpen && _paneFx==null && Contact(_pane.Transform,_paneHalf,out var impact))
        {
            var fx=new Node3D { Name="CartWindowImpact" };
            _pane.AddChild(fx);
            _paneFx=fx;
            _paneUse.SetPresentationEnabled(false);
            BreakFromCart(fx,impact,_paneHalf,1,()=>{ ProjectPane(true); MarkGlassBroken(); });
            return;
        }
        for(int i=0;i<_coldDoors.Count;i++)
        {
            var d=_coldDoors[i];
            if(d.Broken || d.Fragments!=null) continue;
            var plane=d.Pivot.Transform*d.Glass.Transform;
            if(!Contact(plane,DoorHalf,out var hit)) continue;
            var fx=new Node3D { Name="ChillerImpact", Transform=plane };
            AddChild(fx);
            d.Fragments=fx;
            int leaf=i;
            BreakFromCart(fx,hit,DoorHalf,-1,()=>
            {
                d.Broken=true;
                d.Glass.Visible=false;
                d.Face.SetPresentationEnabled(false);
                if(_bridge?.SessionIdentity!=null)
                    _=_bridge.DispatchWorldPropsAsync(new JsonArray(new JsonObject
                        { ["propId"]="milash/cooler/"+leaf, ["broken"]=true }));
            });
            return;
        }
    }

    private void BreakFromCart(Node3D fx,Vector3 hit,Vector2 half,int direction,Action broken)
    {
        var session=_session;
        var web=new Node3D();
        var edges=new Node3D { Visible=false };
        fx.AddChild(web);
        fx.AddChild(edges);
        var parts=PaneFracture(web,edges,hit,half);
        GlassAudio(fx,hit,direction==1?.95f:1.12f);
        var beat=fx.CreateTween();
        beat.TweenInterval(.029);
        beat.TweenCallback(Callable.From(()=>edges.Visible=true));
        beat.TweenInterval(.049);
        beat.TweenCallback(Callable.From(()=>
        {
            if(!ReferenceEquals(_session,session)) return;
            web.QueueFree();
            edges.QueueFree();
            broken();
            PaneScatter(fx,parts,hit,direction);
        }));
        beat.TweenInterval(3.2);
        beat.TweenCallback(Callable.From(fx.QueueFree));
    }
}
