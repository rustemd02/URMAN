using Godot;

namespace Urman.Godot;

/// <summary>Finish the three resident service buildings in the exported kit's
/// local coordinates. The closed original shells remain the PBR graft targets.
/// Never insert children in them or change the authored doorway positions.</summary>
internal sealed class ResidentOutbuilding
{
    private readonly Dictionary<string, List<(Transform3D Pose, float Bevel)>> _parts = new();
    private readonly int _style;
    private readonly List<(Vector3 Centre, int Pattern)> _logs = new();
    private readonly string _boards, _patch, _trim, _sheet;
    private const string Iron = "393c39|iron", End = "b18556|wood_cut", Beam = "5a4030|wood_shed_dark";

    private ResidentOutbuilding(uint seed, string siding, string paint)
    {
        _style = (int)((seed >> 17) % 3);
        _boards = (_style switch { 0 => "876143", 1 => "706353", _ => siding }) + "|wood_shed_dark";
        _patch = (_style switch { 0 => "976f4d", 1 => "88735a", _ => "806047" }) + "|wood_shed_dark";
        _trim = paint + "|wood_painted_trim";
        _sheet = (((seed >> 8) % 4) switch
        {
            0 => "64797c", 1 => "72493e", 2 => "526b61", _ => "777875"
        }) + "|roof_metal";
    }

    internal static void Fit(Node3D dwelling, uint seed, string siding, string paint)
    {
        var parcel = dwelling.GetParent();
        var shed = parcel.GetChildren().OfType<Node3D>().FirstOrDefault(n =>
            n.Name.ToString().EndsWith("_Outbuilding", StringComparison.Ordinal));
        if (shed is null || !shed.IsVisibleInTree() || parcel.HasNode("YardJoinery")) return;
        var source = shed.GetChildren().OfType<MeshInstance3D>()
            .Where(m => m.Mesh is not null && m.IsVisibleInTree()).ToArray();
        MeshInstance3D? Find(string suffix) => source.FirstOrDefault(m =>
            m.Name.ToString().EndsWith(suffix, StringComparison.Ordinal));
        var leaf = Find("_Door_LOD0") ?? Find("_Door_Panel_LOD0");
        if (leaf is null || Find("_Wall_LOD0") is not { } wall || Find("_Roof_LOD0") is null) return;
        var bath = Find("_EntryRoof_LOD0") is not null;
        var bay = Find("_OpenBay_LOD0") is not null;
        // The vertices of the asymmetric gables belong to these three exports.
        // Leave custom replacement models with their own joinery.
        var family = bath ? "VariantB_Banya" : bay ? "VariantC_Utility" : "VariantA_Shed";
        if (wall.Name.ToString() != family + "_Wall_LOD0") return;
        var builder = new ResidentOutbuilding(seed, siding, paint);
        if (bath) builder.Bath();
        else builder.Store(wall.Transform * wall.GetAabb(), bay);
        builder.Door(leaf.Transform * leaf.GetAabb(), bath, bay);
        if (!bay) builder.Gables(bath);
        var root = new Node3D { Name = "YardJoinery", Transform = shed.Transform };
        root.SetMeta("finish", builder._style);
        parcel.AddChild(root);
        builder.Install(root,wall.Mesh!,wall.Transform * wall.GetAabb(),leaf.Transform * leaf.GetAabb());
    }

    private void Part(string key, Vector3 size, Vector3 at, float bevel = 0, Basis? orientation = null)
    {
        if (!_parts.TryGetValue(key, out var batch)) _parts.Add(key, batch = []);
        batch.Add((new Transform3D((orientation ?? Basis.Identity) * Basis.FromScale(size), at), bevel));
    }

    private void Rail(string key, Vector3 start, Vector3 end, float height, float depth, float bevel = 0)
    {
        var x = (end - start).Normalized();
        var z = (Math.Abs(x.Z) > .95f ? x.Cross(Vector3.Up) : Vector3.Back).Normalized();
        var y = z.Cross(x).Normalized();
        Part(key, new(start.DistanceTo(end), height, depth), (start + end) * .5f,
            bevel, new Basis(x, y, x.Cross(y)));
    }

    // Each kit has only three cuts. Reuse its indexed geometry across
    // addresses, while the paint and roof colour remain instance-specific.
    private readonly record struct Cut(Aabb Body, Aabb Door, int Style, string Slot);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Mesh,
        Dictionary<Cut,ArrayMesh>> Shared = new();

    private void Install(Node3D root, Mesh source, Aabb body, Aabb door)
    {
        var library = Shared.GetOrCreateValue(source);
        void Mount(string slot, string key, Action<SurfaceTool> emit)
        {
            var cut = new Cut(body,door,_style,slot);
            if (!library.TryGetValue(cut,out var mesh))
            {
                using var tool = new SurfaceTool();
                tool.Begin(Mesh.PrimitiveType.Triangles);
                emit(tool);
                tool.Index();
                library.Add(cut,mesh=tool.Commit());
            }
            var fields = key.Split('|');
            root.AddChild(new MeshInstance3D { Name = "YardMember_" + slot,
                Mesh = mesh, MaterialOverride = PainterlyMaterialLibrary.ForColor(fields[0], fields[1]) });
        }
        foreach (var (key, batch) in _parts)
        {
            var slot = key==_boards ? "Boards" : key==_sheet ? "Metal" : key==_trim ? "Trim" : key.Split('|')[0];
            Mount(slot,key,tool =>
            {
                foreach (var (pose, bevel) in batch)
                    if (bevel > 0) TimberHomeStyle.AppendChamferedBox(tool, pose, bevel);
                    else TimberHomeStyle.AppendMetricBox(tool, pose);
            });
        }
        if (_logs.Count == 0) return;
        Mount("Bark",Beam,tool => Woodpile(tool,false));
        Mount("Cuts",End,tool => Woodpile(tool,true));
    }

    private void Woodpile(SurfaceTool tool, bool ends)
    {
        // The flat split faces bear on the course below. Vary the shoulders
        // and exposed length, with a thin bark rim around each saw cut.
        void Triangle(Vector3 a,Vector3 b,Vector3 c)
        {
            var normal=(c-a).Cross(b-a).Normalized();
            tool.SetNormal(normal);
            foreach (var v in new[]{a,b,c})
            {
                tool.SetUV(new(v.X+v.Z,v.Y));
                tool.AddVertex(v);
            }
        }
        foreach (var (centre, pattern) in _logs)
        {
            var offset=(pattern-5)*.003f;
            Vector2[] outline = [new(-.039f,-.071f),new(.038f,-.071f),new(.069f,-.036f+offset),
                new(.068f,.026f+offset),new(.024f+offset,.071f),new(-.025f+offset,.071f),
                new(-.069f,.023f-offset),new(-.068f,-.038f-offset)];
            for (var i=0;i<outline.Length;i++)
            {
                var a=new Vector3(outline[i].X,outline[i].Y,0);
                var b=new Vector3(outline[(i+1)%outline.Length].X,outline[(i+1)%outline.Length].Y,0);
                var p=centre+a;
                var q=centre+b;
                var u=centre+a*.88f;
                var v=centre+b*.88f;
                if (ends)
                {
                    if (i==pattern%8)
                    {
                        var tip=centre+(a+b)*.17f;
                        Triangle(centre,tip,u);
                        Triangle(centre,v,tip);
                        Triangle(u,tip,u.Lerp(v,.45f));
                        Triangle(v,u.Lerp(v,.55f),tip);
                    }
                    else Triangle(centre,v,u);
                    continue;
                }
                var back = new Vector3(0,0,1.243f-centre.Z);
                Triangle(p,q,p+back);
                Triangle(q,q+back,p+back);
                Triangle(p,u,q);
                Triangle(q,u,v);
                if (i==pattern%8) Triangle(centre+(a+b)*.17f,u.Lerp(v,.55f),u.Lerp(v,.45f));
            }
        }
    }

    private void Door(Aabb door, bool bath, bool bay)
    {
        var c = door.GetCenter();
        var z = door.End.Z + (bath ? .014f : bay ? .025f : .048f);
        var width = door.Size.X;
        var n = bath ? 6 : 8;
        var wall = bath ? 1.38f : bay ? 1.08f : 1.18f;
        var frame = bath || _style == 2 ? _trim : Beam;
        for (var i = 0; i < n; i++)
            Part(_style == 1 && i == 2 ? _patch : _boards, new(width/n-.004f,door.Size.Y,.036f),
                new(door.Position.X+(i+.5f)*width/n,c.Y,z),.004f);
        foreach (var sign in new[] {-1,1})
        {
            var x = c.X + sign*(width*.5f+.051f);
            Part(frame, new(.098f,door.Size.Y+.034f,z-wall+.028f),new(x,c.Y,(z+wall)*.5f),.007f);
            var y = c.Y+sign*(door.Size.Y*.5f-.21f);
            Part(_patch,new(width,.105f,.042f),new(c.X,y,z+.037f),.005f);
            Part(Iron,new(width*.44f,.045f,.017f),new(door.Position.X+width*.19f,y,z+.065f));
            Part(Iron,new(.045f,.14f,.047f),new(door.Position.X-.02f,y,z+.057f),.012f);
            for (var i=0;i<3;i++)
                Part(Iron,new(.025f,.025f,.01f),new(door.Position.X+.045f+i*.14f,y,z+.077f),.007f);
        }
        var rise = door.Size.Y*.5f-.259f;
        if (!bath || _style == 0)
            Rail(_patch,new(door.Position.X+.07f,c.Y-rise,z+.038f),
                new(door.End.X-.07f,c.Y+rise,z+.038f),.078f,.04f,.004f);
        Part(frame,new(width+.26f,.088f,.14f),new(c.X,door.End.Y+.05f,z-.033f),.006f);
        // Seat the pull on the latch stile beyond the existing handle boss.
        var pull = door.End.X - (bath ? .12f : .186f);
        foreach (var sign in new[] {-1,1})
            Part(Iron,new(.045f,.036f,.069f),new(pull,c.Y+sign*.085f,z+.051f));
        Part(Iron,new(.029f,.2f,.032f),new(pull,c.Y,z+.086f),.01f);
    }

    private void Bath()
    {
        // Eleven courses of hewn siding. Stop at the actual front and rear
        // lights, the door jambs and the wide repair on the east wall.
        const float pitch = .18f;
        for (var i=0;i<11;i++)
        {
            var y = .35f+i*pitch;
            var key = i == 0 ? Beam : i == 2+_style*2 ? _patch : _boards;
            void Course(float from, float to, float z) =>
                Part(key,new(to-from,pitch,.104f),new((from+to)*.5f,y,z),.022f);
            var extent = i%2 == 0 ? 1.705f : 1.595f;
            Course(-extent,-1.067f,1.411f);
            if (i is >= 4 and <= 9)
            {
                Course(-.174f,.27f,1.411f);
                Course(1.25f,extent,1.411f);
            }
            else Course(-.174f,extent,1.411f);
            if (i is >= 4 and <= 8)
            {
                Course(-extent,-.88f,-1.44f);
                Course(-.2f,extent,-1.44f);
            }
            else Course(-extent,extent,-1.44f);
            var rear = i%2 == 0 ? -1.392f : -1.57f;
            var front = i%2 == 0 ? 1.365f : 1.535f;
            void Side(float start,float end,float x) =>
                Part(key,new(.114f,pitch,end-start),new(x,y,(start+end)*.5f),.022f);
            Side(rear,front,-1.571f);
            if (i is >= 1 and <= 8)
            {
                Side(rear,-.864f,1.571f);
                Side(.506f,front,1.571f);
            }
            else Side(rear,front,1.571f);
        }
        for (var i=0;i<8;i++)
            Part(i == _style+1 ? _boards : _patch,new(.052f,1.468f,.168f),
                new(1.626f,1.10f,-.864f+.172f*(i+.5f)),.005f);
        foreach (var y in new[]{.495f,1.72f})
            Part(Beam,new(.049f,.073f,1.41f),new(1.668f,y,-.177f));

        // Front casement, deeper drip ledge and a small four-light rear sash.
        foreach (var sign in new[] {-1,1})
        {
            Part(_trim,new(.086f,.86f,.128f),new(.76f+sign*.465f,1.5f,1.557f),.008f);
            Part(_trim,new(1.04f,.084f,.14f),new(.76f,1.5f+sign*.409f,1.564f),.006f);
            Part(_trim,new(.078f,.69f,.12f),new(-.54f+sign*.341f,1.42f,-1.496f),.006f);
            Part(_trim,new(.84f,.086f,.132f),new(-.54f,1.42f+sign*.309f,-1.50f),.005f);
        }
        Part(_trim,new(.036f,.55f,.038f),new(-.54f,1.42f,-1.502f));
        Part(_trim,new(.64f,.038f,.04f),new(-.54f,1.42f,-1.504f));
        Part(_sheet,new(1.125f,.042f,.22f),new(.76f,1.978f,1.568f),.006f);
        Part(Beam,new(1.06f,.096f,.16f),new(.76f,.989f,1.545f),.007f);

        // Bridge from the isolated bottom step to the door on two stringers.
        foreach (var sign in new[] {-1,1})
        {
            var x = -.58f+sign*.545f;
            Part(Beam,new(.117f,.242f,.642f),new(x,.121f,1.704f));
            var post = -.58f+sign*.551f;
            Part(_style == 2 ? _trim : _boards,new(.095f,1.746f,.095f),new(post,1.113f,2.095f),.009f);
            Part(Beam,new(.135f,.108f,.136f),new(post,.294f,2.095f),.008f);
            Rail(Beam,new(post,1.69f,2.094f),new(post,2.06f,1.564f),.067f,.067f,.005f);
        }
        for (var i=0;i<5;i++)
            Part(_patch,new(1.23f,.053f,.12f),new(-.58f,.268f,1.453f+i*.126f),.005f);
        Part(_trim,new(1.52f,.098f,.109f),new(-.58f,1.988f,2.185f),.007f);
        for (var i=0;i<5;i++)
        {
            var x=-1.31f+i*.365f;
            Rail(_sheet,new(x,2.28f,1.407f),new(x,2.10f,2.223f),.026f,.024f);
        }
        // Chimney courses stop below the original cap. Flashing follows
        // the steep, short slope on the right of the offset ridge.
        const string render = "b5a090|plaster", clay = "9b5942|brick";
        // Recessed mortar shows through the six-millimetre joints. Alternate
        // the long faces by a quarter turn so the corners interlock.
        if (_style == 0) Part(render, new(.476f,.48f,.476f), new(.72f,3.479f,-.62f));
        for (var row=0; row<5; row++)
        {
            var centre = new Vector3(.72f,3.284f+row*.096f,-.62f);
            if (_style != 0)
            {
                Part(render, new(.486f,.096f,.486f), centre, .005f);
                continue;
            }
            var turn = row % 2 == 0 ? Basis.Identity : new Basis(Vector3.Up, Mathf.Pi * .5f);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int half = -1; half <= 1; half += 2)
                    Part(clay, new(.24f,.09f,.117f),
                        centre + turn * new Vector3(.123f * half,0,.1845f * side), .002f, turn);
                Part(clay, new(.117f,.09f,.24f),
                    centre + turn * new Vector3(.1845f * side,0,0), .002f, turn);
            }
        }
        Part(_style == 0 ? clay : render, new(.555f,.09f,.555f),new(.72f,3.764f,-.62f),.005f);
        for (int x = -1; x <= 1; x += 2)
        for (int z = -1; z <= 1; z += 2)
            Part(Iron, new(.024f,.127f,.024f), new(.72f+x*.225f,3.8705f,-.62f+z*.225f));
        Part(_sheet,new(.678f,.048f,.598f),new(.72f,3.084f,-.62f),.004f,new Basis(Vector3.Back,-.66f));
        Part(Iron,new(.624f,.048f,.604f),new(.72f,3.956f,-.62f),.006f);
    }

    private void Store(Aabb body, bool bay)
    {
        var rear = body.Position.Z;
        var front = body.End.Z;
        var bottom = body.Position.Y;
        var top = body.End.Y;
        float Cap(float z) => bay ? 2.06f + (1.34f-z)*(.28f/2.62f) : top;
        // Board and batten sides. Keep the west light clear on Variant A.
        foreach (var x in new[] {body.Position.X,body.End.X})
        {
            foreach (var z in new[] {rear,front})
                Part(Beam,new(.139f,Cap(z)-bottom,.134f),new(x,(Cap(z)+bottom)*.5f,z),.006f);
            var pitch = body.Size.Z / 13;
            for (var i=0;i<13;i++)
            {
                var z=rear+pitch*(i+.5f);
                var h=Cap(z)-bottom;
                if (!bay && x<0 && z>-.88f && z<.21f)
                {
                    Part(_boards,new(.07f,.594f,pitch-.006f),new(x,bottom+.297f,z));
                    Part(_boards,new(.07f,.39f,pitch-.006f),new(x,top-.195f,z));
                    continue;
                }
                Part(i%6 == _style ? _patch : _boards,new(.085f,h,pitch-.005f),new(x,bottom+h*.5f,z),.005f);
                if (i%2==_style%2)
                    Part(Beam,new(.128f,h,.039f),new(x,bottom+h*.5f,z+pitch*.5f));
            }
            Part(Beam,new(.145f,.108f,body.Size.Z),new(x,bottom+.055f,body.GetCenter().Z));
        }
        void Boards(float start,float end,float z)
        {
            var n = (int)Math.Ceiling((end-start)/.177f);
            var pitch = (end-start)/n;
            var height = Cap(z)-bottom;
            for (var i=0;i<n;i++)
                Part((i+_style*2)%7 == 0 ? _patch : _boards,new(pitch-.006f,height,.09f),
                    new(start+(i+.5f)*pitch,bottom+height*.5f,z),.005f);
            Part(Beam,new(end-start,.107f,.118f),new((start+end)*.5f,bottom+.058f,z));
        }
        Boards(body.Position.X,body.End.X,rear);
        Boards(body.Position.X,bay ? -1.32f : -.25f,front);
        Boards(bay ? -.12f : 1.09f,bay ? .28f : body.End.X,front);
        // A dropped rail and two knee braces under the back eaves.
        Part(Beam,new(body.Size.X,.116f,.135f),new(.0f,Cap(rear)-.069f,rear-.035f),.005f);
        foreach (var sign in new[] {-1f,1f})
        {
            var x = body.GetCenter().X+sign*(body.Size.X*.5f-.06f);
            Rail(Beam,new(x,top-.74f,rear-.074f),new(x-sign*.67f,Cap(rear)-.113f,rear-.074f),.085f,.059f);
        }
        if (!bay)
        {
            // A pair of sliding shutters on some stores, a rack of spare
            // lengths against the blank half of the front on others.
            if (_style == 1)
            {
                foreach (var z in new[]{-.974f,.294f})
                {
                    for(var i=-1;i<=1;i++)
                        Part(_boards,new(.056f,.766f,.105f),new(-1.85f,1.3f,z+i*.109f),.005f);
                    foreach(var sign in new[]{-1,1})
                        Part(Beam,new(.04f,.068f,.316f),new(-1.894f,1.3f+sign*.262f,z));
                }
            }
            else
            {
                foreach (var x in new[]{-1.482f,-.574f})
                    Part(Beam,new(.074f,.572f,.112f),new(x,.634f,1.294f));
                for (var i=0;i<5;i++)
                    Part(i%2==0 ? _patch : _boards,new(.806f-i*.024f,.11f,.134f),
                        new(-1.02f,.415f+i*.11f,1.294f),.009f);
                Part(_sheet,new(1.055f,.036f,.219f),new(-1.02f,.932f,1.286f),.004f);
            }
            return;
        }

        // Lean-to, with real side closures, fascia and raised sheet folds.
        Part(Beam,new(4.41f,.177f,.138f),new(0,1.995f,1.137f));
        Part(_trim,new(4.69f,.112f,.07f),new(.01f,2.117f,1.337f),.005f);
        for (var i=0;i<=10;i++)
        {
            var x = -2.302f+i*.462f;
            Rail(_sheet,new(x,2.484f,-1.28f),new(x,2.203f,1.34f),.029f,.034f);
        }
        foreach(var x in new[]{-2.31f,2.33f})
            Rail(_sheet,new(x,2.393f,-1.28f),new(x,2.112f,1.34f),.135f,.093f);
        foreach (var x in new[]{.302f,1.888f})
            Part(Beam,new(.125f,1.72f,.151f),new(x,1.077f,1.264f),.006f);
        foreach (var x in new[]{.30f,1.89f})
            Rail(_patch,new(x,1.549f,1.313f),new(x+(x<1 ? .35f : -.35f),1.898f,1.313f),.071f,.058f);
        Part(Beam,new(1.481f,1.571f,.03f),new(1.096f,1.022f,1.238f));
        var rows = _style==0 ? 8 : _style==1 ? 5 : 3;
        for(var row=0; row<rows; row++)
        {
            var count = row==rows-1 ? 6+_style : 10;
            for (var i=0;i<count;i++)
            {
                var x=.47f+i*.14f+row%2*.039f;
                var y=.297f+row*.141f;
                var frontEnd=1.493f-(i*7+row*5)%9*.009f;
                _logs.Add((new(x,y,frontEnd),(i*7+row*3)%11));
            }
        }
        if (_style!=0)
        {
            var y=_style==1 ? 1.034f : .755f;
            foreach (var x in new[]{.407f,1.781f})
                Part(Beam,new(.081f,.094f,.224f),new(x,y-.05f,1.351f));
            Part(_patch,new(1.482f,.054f,.256f),new(1.096f,y+.022f,1.368f),.006f);
            for (var i=0;i<(_style==1 ? 3 : 6);i++)
                Part(i%3==0 ? _boards : _patch,new(1.358f-i*.047f,.086f,.186f),
                    new(1.078f,y+.092f+i*.086f,1.352f+.018f*(i%3)),.005f);
        }
    }

    private void Gables(bool bath)
    {
        // The kit ridge is skewed in plan and drops 6 cm towards the back.
        // Each rake and course is fitted to its own end of the roof.
        float overhang = bath ? 1.85f : 2.07f;
        Vector3 peakFront = bath ? new(.42f,3.30f,1.60f) : new(-.12f,3.12f,1.38f);
        Vector3 peakRear = peakFront + new Vector3(.10f,-.06f,bath ? -3.24f : -2.78f);
        Rail(_sheet,peakFront,peakRear,.073f,.158f,.012f);
        foreach (var front in new[]{true,false})
        {
            var sign = front ? 1 : -1;
            var peak = front ? peakFront : peakRear;
            var sill = bath ? 2.24f : 2.10f;
            var face = sign*(bath ? 1.454f : 1.233f);
            var width = bath ? 3.16f : 3.57f;
            Part(_style==0 ? Beam : _trim,new(width+.12f,.102f,.136f),new(0,sill-.022f,face),.006f);
            const int count=19;
            var pitch=width/count;
            for (var i=0;i<count;i++)
            {
                var x=(i-9)*pitch;
                var fraction=(Math.Abs(x-peak.X)+pitch*.41f)/(overhang-Math.Sign(x-peak.X)*peak.X);
                var h=(peak.Y-sill)*(1-fraction)-.072f;
                if (h>.018f)
                    Part(i%5==_style ? _patch : _boards,new(pitch-.006f,h,.073f),
                        new(x,sill+h*.5f,face),.004f);
            }
            foreach (var side in new[]{-1f,1f})
            {
                var edge = new Vector3(side*overhang,sill+(front ? 0 : side<0 ? .02f : .01f),peak.Z);
                var drop = Vector3.Down*.075f + Vector3.Back*(sign*.011f);
                Rail(_style == 1 ? _trim : Beam,peak+drop,edge+drop,.138f,.057f,.007f);
                Rail(_sheet,peak,edge,.045f,.084f,.006f);
                if (front)
                {
                    var rear = new Vector3(edge.X,sill+(side<0 ? .02f : .01f),peakRear.Z);
                    Rail(_sheet,edge+Vector3.Down*.063f,rear+Vector3.Down*.063f,.132f,.052f,.004f);
                }
            }
            var vent = peak.X*.81f;
            var y = sill+.339f;
            var z = face+sign*.055f;
            var wide = _style==1 ? .57f : .394f;
            Part(Iron,new(wide,.316f,.056f),new(vent,y,z));
            foreach (var side in new[]{-1f,1f})
            {
                Part(_trim,new(.047f,.355f,.067f),new(vent+side*wide*.5f,y,z+sign*.011f));
                Part(_trim,new(wide+.083f,.043f,.098f),new(vent,y+side*.155f,z+sign*.018f));
            }
            for (var i=-1;i<=1;i++)
                Part(_style == 2 ? _trim : _patch,new(wide-.045f,.039f,.079f),
                    new(vent,y+i*.076f,z+sign*.037f),.004f,new Basis(Vector3.Right,sign*.43f));
        }
    }
}
