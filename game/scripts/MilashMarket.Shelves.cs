using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Urman.Godot;

public partial class MilashMarket
{
    private readonly Dictionary<int, Mesh> _models = new();
    private sealed record Facing(int Product, MultiMesh Display, InteractionTarget Ray);
    private readonly List<Facing> _facings = [];
    private readonly List<Facing> _taken = [];
    private readonly Dictionary<string, int> _inspectable = new();
    private MeshInstance3D? _sample;
    private readonly StandardMaterial3D _enamel = TillFinish("efe9d4", .44f);
    private readonly StandardMaterial3D _pine = TillFinish("1b5745", .36f);
    private readonly StandardMaterial3D _rail = TillFinish("a3acaa", .28f, .62f);
    private readonly StandardMaterial3D _crate = TillFinish("ac2628", .42f);
    private readonly StandardMaterial3D _basketWood = TillFinish("be8653", .87f);
    private readonly StandardMaterial3D _pricePaper = TillFinish("fffbea", .79f);
    private readonly StandardMaterial3D _localPaper = TillFinish("ffdf62", .79f);
    private readonly StandardMaterial3D _barcode = TillFinish("25312c",.62f);
    private readonly StandardMaterial3D _wood = TillFinish("ad713e", .79f);

    private Mesh ProductMesh(int id)
    {
        if (_models.TryGetValue(id, out var cached)) return cached;
        var path = "res://assets/generated/milash/" + MilashStock.Get(id).Model + ".glb";
        Node? instance = null;
        if (ResourceLoader.Exists(path))
            instance = ResourceLoader.Load<PackedScene>(path)?.Instantiate();
        else
        {
            using var doc = new GltfDocument();
            using var state = new GltfState();
            if (doc.AppendFromFile(ProjectSettings.GlobalizePath(path), state) == Error.Ok)
                instance = doc.GenerateScene(state);
        }
        var obj = instance as MeshInstance3D ?? instance?.FindChild("Pack", true, false) as MeshInstance3D;
        obj ??= instance?.FindChildren("*","MeshInstance3D",true,false).OfType<MeshInstance3D>().FirstOrDefault();
        var mesh = obj?.Mesh;
        instance?.Free();
        if (mesh == null) throw new InvalidOperationException("Milash product mesh unavailable: " + path);
        return _models[id] = mesh;
    }

    private Node3D Product(int id) => new MeshInstance3D { Name = "Product-" + id, Mesh = ProductMesh(id) };

    private static void Caption(Node3D owner, Vector3 at, string text, float width, Color ink, int font = 48)
    {
        var label = new Label3D
        {
            Name = "Print", Text = text, Position = at, FontSize = font, OutlineSize = 0, DoubleSided = false,
            PixelSize = width / (font * Mathf.Max(3, text.Length * .62f)), Modulate = ink,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = width < .33f ? 5.2f : 16,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        owner.AddChild(label);
    }

    private StaticBody3D Rack(string name, float x, float z, float yaw, float width, float height, float depth)
    {
        var rack = new StaticBody3D { Name = name, CollisionLayer = 2, CollisionMask = 0,
            Position = new(x,0,z), RotationDegrees = new(0,yaw,0) };
        rack.AddChild(new CollisionShape3D { Position = Vector3.Up * height * .5f,
            Shape = new BoxShape3D { Size = new(width, height, depth) } });
        AddChild(rack);
        return rack;
    }

    private void BuildShelves()
    {
        BuildColdAisle();
        BuildRack(24, "ИПИ", -3.90f, -2.16f, 90);
        BuildRack(32, "ТӘМ-ТОМ", -3.90f, .18f, 90);
        BuildRack(40, "КОРАЛЛАР", 3.90f, -2.16f, -90);
        BuildRack(48, "МӘКТӘП", 3.90f, .18f, -90);
        BuildRack(56, "ЯРМАЛАР", -1.625f, -.31f, -90);
        BuildRack(64, "КОНСЕРВЛАР", -1.275f, -.31f, 90);
        BuildRack(80, "ЧӘЙ", 1.275f, -.31f, -90);
        BuildRack(72, "КӨНКҮРЕШ", 1.625f, -.31f, 90);
        var end = Rack("Idel", -1.45f, 1.43f, 0, .71f, 1.19f, .36f);
        var bins = new ShellBatch();
        for (int j=0; j<3; j++)
        {
            float baseY=.075f+j*.41f;
            foreach (float side in new[]{-1f,1f})
            {
                bins.Box(_crate,new(side*.348f,baseY+.175f,.154f),new(.025f,.355f,.03f));
                bins.Box(_crate,new(side*.348f,baseY+.175f,-.163f),new(.025f,.355f,.03f));
                for (int slat=0;slat<3;slat++)
                    bins.Box(_crate,new(side*.348f,baseY+.109f+slat*.044f,0),new(.024f,.018f,.341f));
            }
        }
        bins.Box(_crate,new(0,1.278f,-.048f),new(.716f,.106f,.247f));
        Caption(end,new(0,1.278f,.08f),"ИДЕЛ   •   КОЛА",.57f,Colors.White);
        foreach (var side in new[] { -.334f, .334f })
            bins.Box(_crate, new(side,.585f,-.15f), new(.032f,1.17f,.04f));
        for (int k = 0; k < 3; k++)
        {
            var y = .075f + k * .41f;
            bins.Box(_crate, new(0,y-.0375f,0), new(.71f,.075f,.36f));
            foreach (var side in new[] { -1, 1 })
            {
                bins.Box(_crate, new(.343f*side,y+.052f,0), new(.023f,.104f,.36f));
                bins.Box(_crate, new(0,y+.045f,.17f*side), new(.70f,.09f,.016f));
            }
            for (int i = -7; i <= 7; i++)
                bins.Box(_crate, new(i*.043f,y+.005f,.178f), new(.006f,.135f,.008f));
            int sku = k switch { 0=>90, 1=>88, _=>91 };
            Caption(end,new(0,y+.042f,.185f),"ИДЕЛ   "+ItemPrice(sku)+" ₽",.40f,Colors.White);
            Display(end,bins,sku,0,y,.18f,.638f,3,crate:true);
        }
        bins.Mount(end,"RedCrate",true);
    }

    private void BuildRack(int first, string name, float x, float z, float angle)
    {
        bool wall = Mathf.Abs(x) > 2, bread = first == 24;
        float width = wall ? 2.29f : 3.10f, depth = wall ? .51f : .35f, front = depth / 2;
        var rack = Rack("Rack"+first,x,z,angle,width,1.75f,depth);
        var batch = new ShellBatch();
        var body = bread ? _wood : _enamel;
        batch.Box(body,new(0,.855f,.016f-front),new(width,1.71f,.032f));
        batch.Box(_pine,new(0,.078f,0),new(width,.156f,depth));
        for (int i = -1; i <= 1; i++)
        {
            var edge = i*(width/2-.022f);
            batch.Box(_rail,new(edge,.012f,front-.056f),new(.045f,.024f,.079f));
            for(int k=0;k<4;k++)
            {
                float sy=.21f+k*.353f;
                batch.Box(body,new(edge,sy-.043f,0),new(.027f,.051f,depth-.04f));
                batch.Box(_rail,new(edge,sy-.080f,-front*.22f),new(.018f,.021f,depth*.69f),0,-.265f);
            }
            batch.Box(body,new(edge,.889f,-front+.045f),new(.044f,1.72f,.06f));
            for (int j=0;j<20;j++)
                batch.Box(_rail,new(edge,.22f+j*.07f,-front+.076f),new(.011f,.023f,.003f));
            batch.Box(_pine,new(edge,1.646f,0),new(.035f,.14f,depth));
        }
        if (!bread)
        {
            var vents=TillFinish("686f67",.66f);
            for (int col=0;col<45;col++)
            for (int row=0;row<20;row++)
                batch.Box(vents,new((col-22)*(width-.102f)/44,.24f+row*.069f,-front+.033f),new(.008f,.016f,.002f));
        }
        batch.Box(_rail,new(0,.068f,front+.009f),new(width,.022f,.027f));
        batch.Box(_pine,new(0,1.68f,0),new(width,.144f,depth));
        Caption(rack,new(0,1.682f,front+.004f),name,Mathf.Min(.99f,name.Length*.063f),new Color("ffecc4"));
        for (int k = 0; k < 4; k++)
        {
            var y = .21f + k*.353f;
            batch.Box(body,new(0,y-.016f,0),new(width,.032f,depth));
            batch.Box(_pine,new(0,y-.03f,front),new(width,.051f,.016f));
            batch.Box(_rail,new(0,y-.006f,front+.006f),new(width,.005f,.016f));
            batch.Box(_rail,new(0,y-.056f,front+.006f),new(width,.005f,.016f));
            if (bread)
            {
                for (int slat=0;slat<10;slat++)
                    batch.Box(_basketWood,new(0,y-.002f,-front+.035f+slat*.049f),new(width-.036f,.005f,.043f));
                for (int i=-1;i<=1;i++) batch.Box(body,new(i*(width/2-.019f),y+.041f,0),new(.034f,.082f,depth));
                batch.Rod(_rail,new(-width/2,y+.04f,front),new(width/2,y+.04f,front),.008f);
            }
            for (int j = 0; j < 2; j++)
                Display(rack,batch,first+2*k+j,(j-.5f)*width/2,y,front,width/2-.09f,wall?3:2);
        }
        batch.Mount(rack,"Upright",true);
    }

    // The local pivot is on the bottom seam, facing +Z. Cakes, trays and
    // folded packets rest on their backs. Small hardware hangs from steel hooks.
    private void Display(Node3D rack, ShellBatch batch, int id, float x, float y, float front, float width, int rows, bool crate=false)
    {
        var item = MilashStock.Get(id);
        var mesh = ProductMesh(id);
        var size = mesh.GetAabb().Size;
        bool flat = id is 19 or 22 or 24 or 26 or 48 or 28 or 29 or 30 or 31 or 32 or 33 or 36 or 37 or 38 or 39 or 49 or 50 or 73 or 76;
        bool hook = id is 40 or 41 or 42 or 44 or 45 or 47 or 51 or 52 or 54;
        float pitch = flat ? -Mathf.Pi*.5f : hook ? -.025f : 0f;
        float length = flat ? size.Y + .23f*size.Z : size.Z;
        float gap = item.Shape == "r" ? .012f : .021f;
        int n = Math.Clamp((int)(width/(size.X+gap)),1,crate?6:14);
        var rng = new Random(id+103);
        var copies = new List<Transform3D>();
        float step = Mathf.Min(width/n, size.X+gap+.022f);
        int stack = flat ? Math.Clamp((int)(.19f/(size.Z+.012f)),1,4) : 1;
        if (flat) rows = 1;
        for (int i=0;i<n;i++)
        {
            float lane = x + (i-(n-1)*.5f)*step;
            if (hook)
            {
                batch.Rod(_rail,new(lane,y+.293f,-front+.035f),new(lane,y+.293f,front-.027f),.004f);
                batch.Rod(_rail,new(lane,y+.293f,front-.027f),new(lane,y+.308f,front-.024f),.004f);
            }
            var layers = stack > 1 && (i+id)%3==0 ? stack-1 : stack;
            for (int k=0;k<layers;k++)
            for (int j=0;j<rows;j++)
            {
                if (j==0 && !crate && n>=5 && i == (id*7+1)%n && id%3==1) continue;
                float yaw = (rng.NextSingle()-.5f)*(item.Shape=="r"?.35f:.091f);
                float bottom = hook ? .301f-size.Y : flat ? size.Z*.5f+.001f+k*(size.Z+.005f) : 0;
                float z = front - (flat ? .05f : .024f+.5f*length) - j*(length+.01f) - rng.NextSingle()*.007f;
                if (id == 18)
                {
                    // Wire collar at the wide part of each ice cream cone.
                    float height = size.Y*.67f, radius = .354f*size.X;
                    Vector3 OnRing(int segment) {
                        float a = Mathf.Tau * segment / 10;
                        return new(lane+radius*Mathf.Cos(a), y+height, z+radius*Mathf.Sin(a));
                    }
                    for (int q=0;q<10;q++) batch.Rod(_rail,OnRing(q),OnRing(q+1),.002f);
                    foreach(var q in new[]{0,5})
                        batch.Rod(_rail,OnRing(q),OnRing(q)-Vector3.Up*height,.0025f);
                }
                copies.Add(new(new Basis(Vector3.Up,yaw)*new Basis(Vector3.Right,pitch),new(lane,y+bottom,z)));
            }
        }
        // Remove the nearest visible pack first, then the one behind it.
        copies.Sort((a,b) => (a.Origin.Z+a.Origin.Y).CompareTo(b.Origin.Z+b.Origin.Y));
        var display = new MultiMesh { TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
            Mesh=mesh, InstanceCount=copies.Count, VisibleInstanceCount=copies.Count };
        for (int i=0;i<copies.Count;i++) display.SetInstanceTransform(i,copies[i]);
        rack.AddChild(new MultiMeshInstance3D { Name=item.Model, Multimesh=display,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd=21 });
        if (!crate)
        {
            float tagWidth = Mathf.Min(width-.008f, .32f);
            var paper = item.Origin=="Село" ? _localPaper : _pricePaper;
            batch.Box(paper,new(x,y-.026f,front+.011f),new(tagWidth,.063f,.005f));
            var ink=new Color("192520");
            Caption(rack,new(x-.048f,y-.015f,front+.015f),item.Name,Mathf.Min(.185f,item.Name.Length*.012f+.03f),ink);
            Caption(rack,new(x+.096f,y-.026f,front+.015f),item.Price+" ₽",.097f,ink);
            Caption(rack,new(x-.071f,y-.043f,front+.015f),item.Unit,.054f,ink);
            for (int line=0;line<15;line++)
                batch.Box(_barcode,new(x-.03f+line*.004f,y-.043f,front+.014f),
                    new(line%3==0?.0027f:.0013f,.013f,.001f));
        }
        int index = _facings.Count;
        var target = Target(rack,"slot-"+index,$"{item.Name} · {item.Unit} · {item.Price} ₽  —  в тележку",
            new(x,y+.126f,front+.034f),new(width,.341f,.058f),() => TakeFacing(index));
        _inspectable[target.InteractionId] = id;
        _facings.Add(new(id,display,target));
    }

    private void TakeFacing(int index)
    {
        var slot = _facings[index];
        _taken.Add(slot);
        if (!Pick(slot.Product)) _taken.RemoveAt(_taken.Count-1);
    }

    private void RefreshStock(int[] ids)
    {
        while (_taken.Count>ids.Length) _taken.RemoveAt(_taken.Count-1);
        for (int k=_taken.Count;k<ids.Length;k++)
        {
            var facing=_facings.FirstOrDefault(f=>f.Product==ids[k] && _taken.Count(x=>x==f) < f.Display.InstanceCount);
            if(facing!=null) _taken.Add(facing);
        }
        foreach (var f in _facings)
        {
            f.Display.VisibleInstanceCount = f.Display.InstanceCount - _taken.Count(t=>t==f);
            f.Ray.SetPresentationEnabled(f.Display.VisibleInstanceCount>0);
        }
    }

    private void TickShelves(double delta, Vector3 p)
    {
        TickColdAisle((float)delta,p);
        if (_player is { ModalOpen:false } && Input.IsKeyPressed(Key.Alt)
            && _inspectable.TryGetValue(_player.FocusedInteractionId,out var id)
            && GetViewport().GetCamera3D() is { } camera)
        {
            if (!IsInstanceValid(_sample)) _sample = new MeshInstance3D { Name="ReadLabel",
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off };
            if (_sample!.GetParent()==null) AddChild(_sample);
            var mesh = ProductMesh(id);
            if (!_sample.Visible || _sample.Mesh!=mesh)
            {
                _sample.Mesh=mesh;
                var item=MilashStock.Get(id);
                Hint($"{item.Name} · {item.Title} · {item.Unit} · {item.Origin} · {item.Price} ₽");
            }
            var bounds = mesh.GetAabb();
            var scale=.162f/bounds.Size[(int)bounds.Size.MaxAxisIndex()];
            _sample.GlobalTransform=camera.GlobalTransform*new Transform3D(Basis.FromScale(Vector3.One*scale),
                new Vector3(.075f,0,-.265f)-bounds.GetCenter()*scale);
            _sample.Visible=true;
        }
        else if (IsInstanceValid(_sample)) _sample!.Visible=false;
    }
}
