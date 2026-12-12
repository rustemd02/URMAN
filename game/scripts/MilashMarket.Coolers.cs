using Godot;
using System;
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
        internal required CollisionShape3D PaneContact;
        internal required Vector3 Closed;
        internal required float Slide;
        internal required int Index;
        internal bool Open, Broken, Breaking;
        internal float Travel, Speed, Hold;
    }
    private readonly List<ColdLeaf> _coldDoors = [];
    private const float ColdFront = -3.77f, GlassPlane = ColdFront+.11f, LeafSpan=.824f;
    private static readonly Vector2 DoorHalf = new(.375f,.833f);
    private const float ColdOffset = .058f;

    private void BuildColdAisle()
    {
        var dark=TillFinish("202728",.35f,.2f);
        var black=TillFinish("15191b",.73f);
        var ice=ShellGlow("d5faff",1.82f);
        var glass=ShopSurface("glass");
        glass.SetShaderParameter("chilled", true);
        var trim=TillFinish("818a8d",.21f,.85f);
        for (int c=0;c<3;c++)
        {
            float x=(c-1)*2.70f;
            var rack=Rack("Chiller"+c,x,-4.115f,0,2.60f,2.30f,.69f);
            var batch=new ShellBatch();
            var ambient = c==0 ? _crate : c==1 ? _pine : TillFinish("246182",.39f);
            batch.Box(dark,new(0,1.14f,-.323f),new(2.6f,2.28f,.044f));
            // Continuous diffusers recessed under the case and its header.
            batch.Box(ice,new(0,.058f,.352f),new(2.44f,.014f,.012f));
            batch.Box(ice,new(0,1.988f,.403f),new(2.44f,.013f,.018f));
            batch.Box(black,new(0,.122f,0),new(2.60f,.244f,.718f));
            for (int i=0;i<8;i++)
                batch.Box(trim,new(-.07f,.05f+i*.021f,.36f),new(2.28f,.004f,.012f));
            batch.Box(dark,new(1.11f,.141f,.372f),new(.25f,.095f,.027f));
            Caption(rack,new(1.11f,.142f,.389f), c==2?"−18 °C":"+4 °C", .171f, new Color("80ff9e"));
            foreach (var s in new[]{-1,1})
                batch.Box(dark,new(s*1.268f,1.17f,.035f),new(.064f,2.29f,.776f));
            batch.Box(ambient,new(0,2.16f,.028f),new(2.6f,.306f,.80f));
            batch.Box(_rail,new(0,2.304f,.433f),new(2.59f,.015f,.018f));
            PrintCard(rack,batch,new(0,2.159f,.437f),c,true,2.142f);
            // Recessed guides run across each cabinet. Nothing swings into the aisle.
            foreach (float height in new[] { .244f, 2.007f })
            {
                batch.Box(dark, new(0, height, .44f), new(2.56f,.018f,.159f));
                foreach (float z in new[] { GlassPlane, GlassPlane + ColdOffset })
                    batch.Box(trim, new(0,height,z-rack.Position.Z), new(2.48f,.026f,.017f));
            }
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
                // Keep faces within the three door bays. The raw meat tray
                // has its own bottom bay away from desserts, on a drip pan.
                int[] ids = (c,k) switch
                {
                    (0,0)=>[4,5,6], (0,1)=>[1,2,3], (0,2)=>[7,102,90], (0,3)=>[0,88,89,91,88,90],
                    (1,0)=>[8,92,9], (1,1)=>[10,93,11], (1,2)=>[12,13,14], (1,3)=>[11,15,12],
                    (2,0)=>[20,100,103], (2,1)=>[21,22,101], (2,2)=>[16,17,23], _=>[19,18,16]
                };
                if (c==2 && k==0)
                {
                    batch.Box(trim,new(.811f,y+.004f,0),new(.786f,.008f,.644f));
                    foreach(float dx in new[]{.42f,1.202f})
                        batch.Box(trim,new(dx,y+.043f,0),new(.008f,.086f,.644f));
                }
                var slot=2.432f/ids.Length;
                for(int i=0;i<ids.Length;i++)
                {
                    var dx=(i-(ids.Length-1)*.5f)*slot;
                    Display(rack,batch,ids[i],dx,y+(ids[i]==103 ? .008f : 0),.345f,slot-.024f,4,cold:true);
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
        int i = _coldDoors.Count;
        int bay = i % 3;
        float slide = bay == 0 ? .718f : -.718f;
        var closed = new Vector3(x, 1.126f, GlassPlane + (bay == 1 ? ColdOffset : 0));
        var leaf = new AnimatableBody3D { Name = "RefrigeratorDoor" + i, CollisionLayer = 2,
            CollisionMask = 0, Position = closed, SyncToPhysics = false };
        AddChild(leaf);
        var frame = new ShellBatch();
        foreach (var sign in new[] { -1, 1 })
        {
            var post = new Vector3(LeafSpan * .5f + sign * .393f, 0, 0);
            frame.Box(dark, post, new(.034f, 1.736f, .031f));
            frame.Box(dark, new(LeafSpan * .5f, sign * .85f, 0), new(.753f, .036f, .031f));
            frame.Box(trim, post + new Vector3(-sign * .012f, 0, .016f), new(.005f, 1.692f, .002f));
            ShellContact(leaf, "Post" + sign, post, new(.034f, 1.736f, .031f));
        }
        // The narrow pull stays in the opening even when the panes overlap.
        float handle = slide > 0 ? .031f : LeafSpan - .031f;
        frame.Box(trim, new(handle, 0, .023f), new(.044f, .632f, .014f));
        frame.Box(dark, new(handle, 0, .032f), new(.024f, .563f, .006f));
        for (int rib = -12; rib <= 12; rib++)
            frame.Box(trim, new(handle, rib * .021f, .035f), new(.021f, .002f, .002f));
        frame.Mount(leaf, "Gasket");
        var at = new Vector3(LeafSpan * .5f, 0, 0);
        var pane = new MeshInstance3D { Name = "InsulatedGlass", Position = at,
            Mesh = new BoxMesh { Size = new(.754f, 1.67f, .013f) }, MaterialOverride = glass,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        leaf.AddChild(pane);
        var contact = new CollisionShape3D { Position = at, Shape = new BoxShape3D { Size = new(.754f,1.675f,.028f) } };
        leaf.AddChild(contact);
        var grip = Target(leaf,"pull-"+i,"Открыть холодильник", new(handle,0,.027f),
            new(.076f,1.72f,.027f), () => ToggleCold(i));
        var face = Target(leaf,"cool-"+i,"Открыть холодильник", at + new Vector3(0,0,.009f),
            new(.819f,1.733f,.015f), () => ToggleCold(i));
        _coldDoors.Add(new ColdLeaf { Index = i, Pivot = leaf, Glass = pane, Grip = grip, Face = face,
            Closed = closed, Slide = slide, PaneContact = contact });
    }

    private static void RequestCold(ColdLeaf door, bool open)
    {
        door.Open = open;
        door.Hold = 0;
        door.Grip.Prompt = door.Face.Prompt = open ? "Закрыть холодильник" : "Открыть холодильник";
    }

    private void ToggleCold(int index)
    {
        var door = _coldDoors[index];
        if (door.Breaking) return;
        if (!door.Open)
        {
            foreach (var other in _coldDoors)
                if (other.Index / 3 == index / 3 && other.Open) RequestCold(other, false);
        }
        RequestCold(door, !door.Open);
        UiFoley.PlayWorld(this, door.Grip.GlobalPosition, "metal_rattle", -25, 4, .94f);
        if (door.Open) Hint("Выберите товар. Удерживайте Alt, чтобы рассмотреть этикетку.");
    }

    // Only the leading edge can trap something. Sliding parallel to a person
    // already standing against a panel, or away from contact, is always safe.
    private bool ColdBlocked(ColdLeaf door, Vector3 next, Vector3 player)
    {
        var from = door.Pivot.Position;
        float sign = Math.Sign(next.X - from.X);
        var edge = sign > 0 ? next.X + LeafSpan : next.X;
        bool Closer(Vector3 at, float radiusX, float radiusZ)
        {
            var depth = at.Z - next.Z;
            if (Mathf.Abs(depth) >= radiusZ + .016f) return false;
            float dx = sign * (at.X - edge);
            return dx >= -.005f && dx < radiusX;
        }
        var radius = _player?.BodyRadius ?? .35f;
        float dz = Mathf.Max(0, Mathf.Abs(player.Z - next.Z) - .016f);
        if (dz < radius && Closer(player, Mathf.Sqrt(radius * radius - dz * dz), radius)) return true;
        foreach (var cart in _trolleys)
        {
            var b = cart.Body.Basis;
            var extent = (b.X.Abs() * TrolleyVolume.X + b.Z.Abs() * TrolleyVolume.Z) * .5f;
            if (Closer(cart.Body.Position, extent.X, extent.Z)) return true;
        }
        return false;
    }

    private void TickColdAisle(float dt, Vector3 p)
    {
        TickFractures(dt);
        dt = Mathf.Min(dt,.05f);
        foreach (var d in _coldDoors)
        {
            if (d.Breaking || (!d.Open && d.Travel == 0)) continue;
            var offset = p - d.Closed - Vector3.Right * (LeafSpan * .5f);
            if (d.Open && offset.X * offset.X + offset.Z * offset.Z > 5.76f) RequestCold(d, false);
            if (d.Hold > 0) { d.Hold -= dt; continue; }
            // Two outer leaves share the back rail. Wait for the other to park.
            if (d.Open && d.Index % 3 != 1 && _coldDoors[d.Index + (d.Index % 3 == 0 ? 2 : -2)].Travel > 0) continue;
            float goal = d.Open ? 1f : 0f;
            if (d.Travel == goal) continue;
            const float acceleration = 18f;
            float speed = Mathf.Min(2.6f, Mathf.Sqrt(2 * acceleration * Mathf.Abs(goal - d.Travel)));
            float desired = Mathf.Sign(goal - d.Travel) * speed;
            d.Speed = Mathf.MoveToward(d.Speed, desired, acceleration * dt);
            float travel = Mathf.Clamp(d.Travel + d.Speed * dt, 0, 1);
            var position = d.Closed + Vector3.Right * (d.Slide * travel);
            if (ColdBlocked(d, position, p))
            {
                d.Speed = 0;
                d.Hold = .14f;
                continue;
            }
            d.Pivot.Position = position;
            d.Travel = travel;
            if (travel == goal)
            {
                d.Speed = 0;
                UiFoley.PlayWorld(this,d.Grip.GlobalPosition,"metal_rattle",-29,3,d.Open ? .82f : .68f);
            }
        }
    }

    private static void ColdGlassState(ColdLeaf door, bool broken)
    {
        door.Broken = broken;
        door.Glass.Visible = !broken;
        door.PaneContact.Disabled = broken;
        door.Face.SetPresentationEnabled(!broken && !door.Breaking);
        door.Grip.SetPresentationEnabled(!door.Breaking);
    }

    private void ResetColdAisle()
    {
        var props = _bridge!.SelectWorldProps();
        foreach (var d in _coldDoors)
        {
            RequestCold(d,false);
            d.Breaking = false;
            d.Travel = d.Speed = 0;
            d.Pivot.Position = d.Closed;
            ColdGlassState(d, _session != null && props.TryGetProperty("milash/cooler/"+d.Index, out var item)
                && item.TryGetProperty("broken", out var flag) && flag.ValueKind == System.Text.Json.JsonValueKind.True);
        }
    }

    private void SaveColdGlass(ColdLeaf door)
    {
        ColdGlassState(door,true);
        if (_bridge?.SessionIdentity != null)
            _ = _bridge.DispatchWorldPropsAsync(new JsonArray(new JsonObject
                { ["propId"] = "milash/cooler/" + door.Index, ["broken"] = true }));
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
        if (!_paneOpen && !_paneBusy && Contact(_pane.Transform, _paneHalf, out var impact))
        {
            StartFracture(null, impact, 1);
            return;
        }
        ColdLeaf? nearest = null;
        var collision = Vector3.Zero;
        float front = float.MinValue;
        foreach (var d in _coldDoors)
        {
            if (d.Broken || d.Breaking) continue;
            var plane = d.Pivot.Transform * d.Glass.Transform;
            if (plane.Origin.Z <= front || !Contact(plane, DoorHalf, out var hit)) continue;
            nearest = d;
            collision = hit;
            front = plane.Origin.Z;
        }
        if (nearest != null) StartFracture(nearest, collision, -1);
    }
}
