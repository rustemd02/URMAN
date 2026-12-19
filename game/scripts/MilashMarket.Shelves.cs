using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Urman.Godot;

public partial class MilashMarket
{
    private readonly Dictionary<int, Mesh> _models = new();
    private sealed record Facing(int Product, Transform3D[] Copies, InteractionTarget Ray,
        MultiMeshInstance3D Visual, float ShelfY, float Front, bool Cold);
    private readonly List<Facing> _facings = [];
    private readonly List<Facing> _taken = [];
    private readonly Dictionary<string, int> _inspectable = new();
    private MeshInstance3D? _sample;
    private float _inspectYaw;
    private readonly StandardMaterial3D _enamel = TillFinish("a7987c", .39f);
    private readonly StandardMaterial3D _pine = TillFinish("1b5745", .36f);
    private readonly StandardMaterial3D _rail = TillFinish("a3acaa", .28f, .62f);
    private readonly StandardMaterial3D _crate = TillFinish("ac2628", .42f);
    private readonly StandardMaterial3D _basketWood = TillFinish("be8653", .87f);
    private readonly StandardMaterial3D _wood = TillFinish("ad713e", .79f);

    private static string ProductPath(int id) =>
        "res://assets/generated/milash/" + MilashStock.Get(id).Model + ".glb";

    private Mesh ProductMesh(int id, PackedScene? prepared = null)
    {
        if (_models.TryGetValue(id, out var cached)) return cached;
        var path = ProductPath(id);
        Node? instance = null;
        if (prepared is not null)
            instance = prepared.Instantiate();
        else if (ResourceLoader.Exists(path))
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
        if (MilashStock.Get(id).Sku == "03-bakery-4" && mesh.SurfaceGetMaterial(0) is StandardMaterial3D original)
        {
            mesh = (Mesh)mesh.Duplicate();
            var wrap = (StandardMaterial3D)original.Duplicate();
            wrap.AlbedoTexture = GD.Load<Texture2D>("res://assets/babai_evening/pack.png");
            mesh.SurfaceSetMaterial(0, wrap);
        }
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

    // Preserve product and print order while the staged arrival budget can
    // yield between racks. The synchronous world builder drains the same jobs.
    private IEnumerable<Action> BuildShelfJobs()
    {
        yield return BuildColdAisle;
        yield return () => BuildRack(24, -3.90f, -2.16f, 90);
        yield return () => BuildRack(32, -3.90f, .18f, 90);
        yield return () => BuildRack(40, 3.90f, -2.16f, -90);
        yield return () => BuildRack(48, 3.90f, .18f, -90);
        yield return () => BuildRack(56, -1.625f, -.31f, -90);
        yield return () => BuildRack(64, -1.275f, -.31f, 90);
        yield return () => BuildRack(80, 1.275f, -.31f, -90);
        yield return () => BuildRack(72, 1.625f, -.31f, 90);
        yield return FinishShelves;
    }

    private void FinishShelves()
    {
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
            Display(end,bins,sku,0,y,.18f,.638f,3,crate:true);
        }
        bins.Mount(end,"RedCrate",true);
        BuildTeaEnd();
        // Only the artwork travels. The rack, every transform, ray, cold
        // door and stock count exist before a save can restore the cart.
        foreach (var header in new[] { true, false })
            _shelfArt.Add((PrintPath(header), resource => _shelfSigns.Add(MountPrint(header, resource as Texture2D))));
        foreach (var group in _facings.GroupBy(slot => slot.Product))
            _shelfArt.Add((ProductPath(group.Key), resource =>
            {
                var mesh = ProductMesh(group.Key, resource as PackedScene);
                foreach (var slot in group)
                {
                    // Godot recalculates bounds as soon as the instance buffer
                    // changes, including while detached. Never allocate an
                    // unbacked MultiMesh or clear its mesh on a live buffer.
                    var display = new MultiMesh
                    {
                        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                        Mesh = mesh, InstanceCount = slot.Copies.Length,
                        VisibleInstanceCount = RemainingStock(slot)
                    };
                    for (int i = 0; i < slot.Copies.Length; i++)
                        display.SetInstanceTransform(i, slot.Copies[i]);
                    slot.Visual.MaterialOverride = StockFinish(slot.Visual.GetParent<Node3D>(), mesh,
                        slot.ShelfY, slot.Front, slot.Cold);
                    slot.Visual.Multimesh = display;
                    slot.Ray.SetPresentationEnabled(display.VisibleInstanceCount > 0);
                }
            }));
    }

    private readonly List<(string Path, Action<Resource?> Bind)> _shelfArt = [];
    private readonly List<MeshInstance3D> _shelfSigns = [];
    private readonly Queue<Task<Resource?>> _shelfRequests = new();
    private int _shelfGeneration, _boundArt;
    private ulong _shelfFrame;

    private void CancelShelfRequests()
    {
        _shelfGeneration++;
        _shelfRequests.Clear();
    }

    // Continue can start looking straight at a shelf. Complete the same
    // bounded queue under the load screen before returning control.
    internal async Task PrepareSavedShelvesAsync(Vector3 feet, Func<bool> current)
    {
        var distance = feet.DistanceSquaredTo(GlobalPosition);
        if (distance > 25f * 25f) return;
        var tree = GetTree();
        while (_boundArt < _shelfArt.Count)
        {
            if (!current() || !IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion())
            {
                CancelShelfRequests();
                throw new InvalidOperationException("The saved shop is no longer active.");
            }
            UpdateShelfArt(distance);
            if (_boundArt < _shelfArt.Count) await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }
    }

    private void UpdateShelfArt(float distanceSquared)
    {
        // Signs draw out to 24 m, packages to 14 m. Warm outside that
        // range and keep a wider exit radius to avoid churn on Tukaya.
        if (distanceSquared > 36f * 36f)
        {
            if (_boundArt == 0 && _shelfRequests.Count == 0) return;
            CancelShelfRequests();
            foreach (var slot in _facings)
            {
                slot.Ray.SetPresentationEnabled(false);
                var display = slot.Visual.Multimesh;
                slot.Visual.Multimesh = null;
                display?.Dispose();
                var finish = slot.Visual.MaterialOverride;
                slot.Visual.MaterialOverride = null;
                finish?.Dispose();
            }
            foreach (var sign in _shelfSigns) sign.QueueFree();
            _shelfSigns.Clear();
            if (IsInstanceValid(_sample))
            {
                _loose?.Remove();
                _loose = null;
                _sample!.MaterialOverride = null;
                _sample.Mesh = null;
            }
            _models.Clear();
            _boundArt = 0;
            return;
        }
        if (_boundArt == _shelfArt.Count || (distanceSquared > 29f * 29f
            && _boundArt == 0 && _shelfRequests.Count == 0)) return;

        // Cap work per rendered frame, even on physics catch-up.
        var frame = Engine.GetProcessFrames();
        if (_shelfFrame == frame) return;
        _shelfFrame = frame;

        var start = Time.GetTicksUsec();
        while (_shelfRequests.TryPeek(out var task) && task.IsCompleted)
        {
            _shelfRequests.Dequeue();
            _shelfArt[_boundArt].Bind(task.GetAwaiter().GetResult());
            _boundArt++;
            if (Time.GetTicksUsec() - start >= 2500) break;
        }
        var generation = _shelfGeneration;
        bool Current() => generation == _shelfGeneration && IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion();
        while (_shelfRequests.Count < 6 && _boundArt + _shelfRequests.Count < _shelfArt.Count)
        {
            var path = _shelfArt[_boundArt + _shelfRequests.Count].Path;
            _shelfRequests.Enqueue(ResourceLoader.Exists(path)
                ? Main.PreloadVillageResourceAsync(path, GetTree(), Current)
                : Task.FromResult<Resource?>(null));
        }
    }

    private void BuildTeaEnd()
    {
        var end = Rack("TeaTable",1.45f,1.43f,0,.70f,1.685f,.36f);
        var parts = new ShellBatch();
        parts.Box(_wood,new(0,.847f,-.163f),new(.698f,1.676f,.034f));
        parts.Box(_pine,new(0,.085f,0),new(.696f,.17f,.356f));
        parts.Box(_pine,new(0,1.625f,0),new(.70f,.122f,.36f));
        PrintCard(end,parts,new(0,1.625f,.19f),11,true,.661f);
        foreach (var side in new[]{-1f,1f})
        {
            parts.Box(_basketWood,new(side*.339f,.867f,.156f),new(.023f,1.41f,.029f));
            parts.Box(_rail,new(side*.339f,.871f,.174f),new(.009f,1.39f,.007f));
        }
        // Two pairs of tea and two pairs of honey sweets, with a matching
        // price for each row and a separate interaction for each product.
        int[] offer = [94,98,95,99];
        for (int k=0;k<offer.Length;k++)
        {
            var y=.21f+k*.353f;
            parts.Box(_basketWood,new(0,y-.017f,0),new(.696f,.034f,.36f));
            parts.Box(_pine,new(0,y-.032f,.181f),new(.696f,.068f,.011f));
            parts.Box(_rail,new(0,y-.003f,.187f),new(.696f,.007f,.01f));
            foreach(var side in new[]{-1f,1f})
                for(int l=0;l<2;l++)
                    parts.Box(_wood,new(side*.337f,y+.048f+.051f*l,0),new(.017f,.034f,.344f));
            Display(end,parts,offer[k],0,y,.18f,.64f,3);
        }
        parts.Mount(end,"TeaStand",true);
    }

    private void BuildRack(int first, float x, float z, float angle)
    {
        bool wall = Mathf.Abs(x) > 2, bread = first == 24;
        float width = wall ? 2.29f : 3.10f, depth = wall ? .51f : .35f, front = depth / 2;
        var rack = Rack("Rack"+first,x,z,angle,width,1.815f,depth);
        var batch = new ShellBatch();
        var body = bread ? _wood : _enamel;
        Material backing = bread ? body : PerforatedBacking(width);
        batch.Box(backing,new(0,.855f,.016f-front),new(width,1.71f,.032f));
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
        batch.Box(_rail,new(0,.068f,front+.009f),new(width,.022f,.027f));
        batch.Box(_pine,new(0,1.701f,0),new(width,.224f,depth));
        batch.Box(_rail,new(0,1.813f,.004f),new(width+.008f,.009f,depth+.019f));
        batch.Box(_rail,new(0,1.595f,front),new(width,.011f,.023f));
        PrintCard(rack,batch,new(0,1.701f,front+.011f),first/8,true,wall ? 1.59f : 1.71f);
        var light = ShellGlow(bread ? "ffdda0" : "fff3d4", .96f);
        var endColour = bread ? _basketWood : _pine;
        foreach(float side in new[]{-1f,1f})
        {
            float edge = side*(width*.5f-.015f);
            batch.Box(endColour,new(edge,.889f,-front+.03f),new(.042f,1.483f,.078f));
            batch.Box(_rail,new(edge,.873f,-front+.073f),new(.021f,1.441f,.014f));
            batch.Box(_rail,new(edge,.08f,front-.027f),new(.061f,.126f,.057f));
            for(int cut=0;cut<3;cut++)
                batch.Box(_slotRubber,new(side*(width*.5f-.083f-.035f*cut),1.702f,front+.003f),
                    new(.015f,.074f,.007f),-.22f);
        }
        for (int k = 0; k < 4; k++)
        {
            var y = .21f + k*.353f;
            batch.Box(body,new(0,y-.016f,0),new(width,.032f,depth));
            batch.Box(endColour,new(0,y-.031f,front),new(width,.06f,.016f));
            batch.Box(_slotRubber,new(0,y-.032f,front+.008f),new(width,.031f,.005f));
            batch.Box(light,new(0,y-.036f,front-.048f),new(width-.09f,.008f,.021f));
            if (!bread)
                for(int i=-1;i<=1;i++)
                {
                    float edge=i*(width*.5f-.012f);
                    batch.Box(_rail,new(edge,y+.011f,.007f),new(.008f,.02f,depth-.072f));
                    batch.Rod(_rail,new(edge,y+.034f,front-.009f),new(edge,y+.034f,-front+.06f),.003f);
                    batch.Rod(_rail,new(edge,y+.034f,front-.009f),new(edge,y,front-.009f),.003f);
                }
            batch.Box(_rail,new(0,y-.006f,front+.006f),new(width,.005f,.016f));
            batch.Box(_rail,new(0,y-.056f,front+.006f),new(width,.005f,.016f));
            if (bread)
            {
                for (int slat=0;slat<10;slat++)
                    batch.Box(_basketWood,new(0,y-.002f,-front+.035f+slat*.049f),new(width-.036f,.005f,.043f));
                for (int i=-1;i<=1;i++) batch.Box(body,new(i*(width/2-.019f),y+.041f,0),new(.034f,.082f,depth));
                batch.Rod(_rail,new(-width/2,y+.04f,front),new(width/2,y+.04f,front),.008f);
            }
            int[] row = first==56 && k==0 ? [96,56,97,57] : [first+2*k,first+2*k+1];
            float slot=width/row.Length;
            for (int j=0;j<row.Length;j++)
                Display(rack,batch,row[j],(j-(row.Length-1)*.5f)*slot,y,front,slot-.048f,wall?4:3);
        }
        batch.Mount(rack,"Upright",true);
    }

    // The old pattern used 45 x 20 raised boxes on each backing. Filter
    // the same pitch on its face without adding geometry or shadow casters.
    private static ShaderMaterial PerforatedBacking(float width)
    {
        var panel = new ShaderMaterial {
            Shader = GD.Load<Shader>("res://assets/materials/act1/milash_backing.gdshader")
        };
        panel.SetShaderParameter("width_m",width);
        return panel;
    }

    // The shelf lip shades the base of each product. Project in rack space
    // so the light stays put when stock is taken and the copies are reordered.
    // Loose packs and the inspection view retain their original GLB material.
    private static Material? StockFinish(Node3D rack, Mesh mesh, float y, float front, bool cold)
    {
        if (mesh.GetSurfaceCount() != 1 ||
            mesh.SurfaceGetMaterial(0) is not BaseMaterial3D { AlbedoTexture: { } label } source) return null;
        var face = new ShaderMaterial {
            Shader = GD.Load<Shader>("res://assets/materials/act1/milash_stock.gdshader")
        };
        face.SetShaderParameter("world_to_rack", rack.GlobalTransform.AffineInverse());
        face.SetShaderParameter("lip", new Vector2(y,front));
        face.SetShaderParameter("label_map", label);
        face.SetShaderParameter("finish", source.Roughness);
        face.SetShaderParameter("chilled", cold);
        return face;
    }

    // The local pivot lies on the bottom seam, facing +Z. Position by
    // rotated bounds, so every style has a supporting shelf, tray or peg.
    private void Display(Node3D rack, ShellBatch batch, int id, float x, float y, float front,
        float width, int rows, bool crate=false, bool cold=false)
    {
        var item = MilashStock.Get(id);
        var bounds = MilashStock.Bounds(id);
        var size = bounds.Size;
        bool hook = id is 40 or 41 or 42 or 44 or 45 or 47 or 51 or 52 or 54;
        bool tilted = id is 22 or 26 or 28 or 29 or 30 or 31 or 32 or 33 or 48 or 49 or 50 or 55 or 98 or 99 or 101 or 103;
        bool soft = item.Shape=="p" && !hook && !tilted;
        bool flat = !tilted && (id is 19 or 24 or 36 or 37 or 38 or 39 or 73 or 76 || (soft && y<1.14f));
        float pitch = tilted ? (id==103 ? -.86f : -.584f) : flat ? -Mathf.Pi*.5f : 0f;
        var basis = new Basis(Vector3.Right,pitch);
        var extent = (new Transform3D(basis,Vector3.Zero)*bounds).Size;
        float usableDepth = front*2-(cold ? .105f : crate ? .053f : .103f);
        float clearance = cold ? .343f : crate ? .318f : .278f;
        float padding = item.Shape=="r" ? .008f : .013f;
        int n = Math.Clamp((int)(width/(size.X+padding)),1,crate?8:16);
        float step = width/n;
        var copies = new List<Transform3D>();
        float stepZ = extent.Z + (hook ? .019f : .011f);
        rows = Math.Clamp((int)((usableDepth+.01f)/stepZ),1,rows);
        bool cans = id is >=64 and <=71 or 91;
        bool stacks = !hook && !tilted && (flat || cans || item.Shape=="b" || id is 11 or 15 or 78 or 80 or 94);
        int stack = stacks ? Math.Clamp((int)(clearance/(extent.Y+.001f)),1,4) : 1;
        // The extra depth is useful for large, single-height bottles. Avoid
        // four full layers of hidden back stock behind dense can towers.
        if (!crate && (n >= 9 || stack>1 || hook)) rows=Math.Min(2,rows);
        else if (!crate) rows=Math.Min(3,rows);
        var rng = new Random(id+103);
        float face = front-(crate ? .022f : .027f);
        // Raked shelves have a timber or steel back rest and an upturned foot.
        // Set the foot on the deck; every next row is individually supported.
        if (tilted)
        {
            rows = Math.Min(2,rows);
            for (int j=0;j<rows;j++)
            {
                float bottomZ = face - j*stepZ - basis.Z.Z*size.Z;
                var lip = new Vector3(x,y+.008f,bottomZ);
                var board = cold ? _rail : _basketWood;
                var centre = lip + basis.Y*(size.Y*.5f) - basis.Z*.004f;
                batch.Box(board,centre,new(width,.008f,size.Y),0,pitch+Mathf.Pi*.5f);
                batch.Box(board,lip+basis.Z*(size.Z*.49f),new(width,.015f,size.Z+.01f),0,pitch);
                float rise = size.Y*.78f*basis.Y.Y;
                foreach(float side in new[]{-1f,1f})
                    batch.Box(board,new(x+side*(width*.5f-.019f),y+rise*.5f,bottomZ+basis.Y.Z*size.Y*.78f),
                        new(.021f,rise,.017f));
            }
        }
        else if (soft || flat || id==18)
        {
            // Low wire bins keep the sealed ends of the packs out of the aisle.
            float h = soft ? .064f : .032f;
            batch.Rod(_rail,new(x-width*.5f,y+h,front-.011f),new(x+width*.5f,y+h,front-.011f),.003f);
            for(int i=0;i<=n;i++)
            {
                float u=x-width*.5f+i*step;
                batch.Rod(_rail,new(u,y+.002f,front-.011f),new(u,y+h,front-.011f),.0025f);
                batch.Rod(_rail,new(u,y+h,front-.011f),new(u,y+h,front-.011f-usableDepth),.0025f);
            }
        }
        for (int i=0;i<n;i++)
        {
            float lane = x + (i-(n-1)*.5f)*step;
            if (hook)
            {
                float top = y+Mathf.Max(.257f,size.Y-.012f);
                batch.Rod(_rail,new(lane,top,-front+.03f),new(lane,top,face+.007f),.003f);
                batch.Rod(_rail,new(lane,top,face+.007f),new(lane,top+.011f,face+.010f),.003f);
            }
            int layers = stack>2 && (i+id)%5==0 ? stack-1 : stack;
            for (int j=0;j<rows;j++)
            for (int k=0;k<layers;k++)
            {
                float lift = hook ? Mathf.Max(.257f,size.Y-.012f)+.012f-size.Y : tilted ? .016f : .001f;
                float z = face - j*stepZ - .5f*extent.Z;
                float yaw = tilted || hook ? 0 : (rng.NextSingle()-.5f)*(item.Shape=="r" ? .29f : .06f);
                if (!hook && !tilted) z-=rng.NextSingle()*.004f;
                if (id==18)
                {
                    float height=size.Y*.67f, radius=.354f*size.X;
                    Vector3 OnRing(int segment)
                    {
                        float a=Mathf.Tau*segment/10;
                        return new(lane+radius*Mathf.Cos(a),y+height,z+radius*Mathf.Sin(a));
                    }
                    for(int q=0;q<10;q++) batch.Rod(_rail,OnRing(q),OnRing(q+1),.002f);
                    foreach(var q in new[]{0,5})
                        batch.Rod(_rail,OnRing(q),OnRing(q)-Vector3.Up*height,.0025f);
                }
                var rotation = new Basis(Vector3.Up,yaw)*basis;
                var centre = new Vector3(lane,y+lift+extent.Y*.5f+k*(extent.Y+.0005f),z);
                copies.Add(new(rotation,centre-rotation*bounds.GetCenter()));
            }
        }
        // Rear stock first. At equal depth remove from the top of a stack.
        copies.Sort((a,b) => (a.Origin.Z+a.Origin.Y).CompareTo(b.Origin.Z+b.Origin.Y));
        var visual = new MultiMeshInstance3D { Name=item.Model,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd=14 };
        rack.AddChild(visual);
        PrintCard(rack,batch,new(x,y+(crate ? .04f : -.029f),front+.017f),id);
        int index = _facings.Count;
        var target = Target(rack,"slot-"+index,$"{item.Name} · {item.Unit} · {item.Price} сум  —  в тележку",
            new(x,y+(cold ? .143f : .107f),front+.036f),new(width,cold ? .417f : .347f,.056f),() => TakeFacing(index));
        _inspectable[target.InteractionId] = id;
        target.SetPresentationEnabled(false);
        _facings.Add(new(id,copies.ToArray(),target,visual,y,front,cold));
    }

    private void TakeFacing(int index)
    {
        var slot = _facings[index];
        if (slot.Visual.Multimesh is not { } display) return;
        int last = display.VisibleInstanceCount - 1;
        if (last < 0 || !slot.Ray.PresentationEnabled) return;
        var rack = slot.Ray.GetParent<Node3D>();
        float x = slot.Ray.Position.X;
        if (GetViewport().GetCamera3D() is { } camera)
        {
            var origin = rack.ToLocal(camera.GlobalPosition);
            var view = rack.GlobalBasis.Inverse() * -camera.GlobalBasis.Z;
            if (view.Z < -.01f) x = origin.X + (slot.Ray.Position.Z-origin.Z)*view.X/view.Z;
        }
        // The click selects a lane, not an arbitrary matching SKU. Swap the
        // top/front item with the hidden tail so returning it restores its pose.
        int selected = last;
        float best = float.MaxValue;
        var pivot = MilashStock.Bounds(slot.Product).GetCenter();
        for (int i=0;i<=last;i++)
        {
            var at = slot.Copies[i]*pivot;
            float score = Mathf.Abs(x-at.X) - (at.Z+at.Y)*.0005f;
            if (score >= best) continue;
            best = score;
            selected = i;
        }
        var from = slot.Copies[selected];
        _taken.Add(slot);
        if (!Pick(slot.Product))
        {
            _taken.RemoveAt(_taken.Count-1);
            return;
        }
        if (selected != last)
        {
            slot.Copies[selected] = slot.Copies[last];
            slot.Copies[last] = from;
            display.SetInstanceTransform(selected, slot.Copies[selected]);
            display.SetInstanceTransform(last, from);
        }
        if (_player?.ReducedMotion == true) return;
        var purchase = _basket[^1];
        var cargo = purchase.Cargo;
        cargo.PickupStart = rack.Transform*from;
        cargo.ShelfNormal = rack.Basis.Z;
        cargo.Clearance = Mathf.Max(.12f,slot.Ray.Position.Z-(from*pivot).Z+Mathf.Abs(from.Basis.Z.Z)*cargo.Size.Z*.5f
            + Mathf.Abs(from.Basis.Y.Z)*cargo.Size.Y*.5f);
        cargo.Flight = .32f + Mathf.Min(.17f,MilashStock.Get(slot.Product).Grams*.000065f);
        cargo.Body.Freeze = true;
        purchase.Pack.GlobalTransform = rack.GlobalTransform*from;
        UiFoley.PlayWorld(this, purchase.Pack.GlobalPosition, cargo.Sound, -28, 4f, .97f);
    }

    private int RemainingStock(Facing slot) => slot.Copies.Length - _taken.Count(t => t == slot);

    private void RefreshStock(int[] ids)
    {
        while (_taken.Count>ids.Length) _taken.RemoveAt(_taken.Count-1);
        for (int k=_taken.Count;k<ids.Length;k++)
        {
            var facing=_facings.FirstOrDefault(f=>f.Product==ids[k] && RemainingStock(f) > 0);
            if(facing!=null) _taken.Add(facing);
        }
        foreach (var f in _facings)
        {
            var remaining = RemainingStock(f);
            if (f.Visual.Multimesh is { } display) display.VisibleInstanceCount = remaining;
            f.Ray.SetPresentationEnabled(remaining > 0 && f.Visual.Multimesh is not null);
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
                _inspectYaw=_inspectRoll=0;
                _loose?.Remove();
                _loose=null;
                _sample.MaterialOverride=null;
                _sample.Mesh=mesh;
                var item=MilashStock.Get(id);
                if(item.Model is "06-tools-6" or "20-range-5")
                    _loose=new LoosePreview(_sample,item.Model=="06-tools-6");
                string tilt=_loose==null ? "" : " · ↑ ↓ наклонить";
                Hint($"{item.Name} · {item.Title} · {item.Unit} · {item.Origin} · {item.Price} сум · ← → повернуть{tilt}");
            }
            var bounds = mesh.GetAabb();
            int spin = (Input.IsKeyPressed(Key.Right) ? 1 : 0) - (Input.IsKeyPressed(Key.Left) ? 1 : 0);
            _inspectYaw += spin*(float)delta*2.7f;
            float scale = .195f/bounds.Size[(int)bounds.Size.MaxAxisIndex()];
            if(_loose!=null)
            {
                int tilt=(Input.IsKeyPressed(Key.Up)?1:0)-(Input.IsKeyPressed(Key.Down)?1:0);
                _inspectRoll+=tilt*(float)delta*2.9f;
                _loose.Tick((float)delta,_inspectRoll);
            }
            var orientation = new Basis(Vector3.Up,_inspectYaw)*new Basis(Vector3.Back,_inspectRoll)
                *Basis.FromScale(Vector3.One*scale);
            _sample.GlobalTransform=camera.GlobalTransform*new Transform3D(orientation,
                new Vector3(0,0,-.243f)-orientation*bounds.GetCenter());
            _sample.Visible=true;
        }
        else if (IsInstanceValid(_sample)) _sample!.Visible=false;
    }
}
