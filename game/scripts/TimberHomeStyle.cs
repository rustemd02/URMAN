using Godot;

namespace Urman.Godot;

/// <summary>Metre-scale exterior carpentry from research H01–H05. Decoration is
/// physical timber with light between its members, not an image of a facade.</summary>
public static class TimberHomeStyle
{
    public static uint StableHash(string text)
    {
        uint hash = 2166136261;
        foreach (var c in text) hash = unchecked((hash ^ c) * 16777619);
        return hash;
    }

    // Baked boxes keep metric UV after scaling; AppendFrom(BoxMesh) otherwise
    // stretches one normalized texture over an entire fence bay.
    public static void AppendMetricBox(SurfaceTool s, Transform3D t)
    {
        var half = Vector3.One * .5f;
        foreach (var (n,u,v) in new[] {
            (Vector3.Right,Vector3.Back,Vector3.Up),(Vector3.Left,Vector3.Forward,Vector3.Up),
            (Vector3.Up,Vector3.Right,Vector3.Back),(Vector3.Down,Vector3.Right,Vector3.Forward),
            (Vector3.Back,Vector3.Left,Vector3.Up),(Vector3.Forward,Vector3.Right,Vector3.Up) })
        {
            void V(float x,float y)
            {
                s.SetNormal((t.Basis.Inverse().Transposed()*n).Normalized());
                s.SetUV(new Vector2(x*(t.Basis*u).Length(),y*(t.Basis*v).Length()));
                s.AddVertex(t*(n*.5f+u*x+v*y));
            }
            V(-.5f,-.5f);V(.5f,-.5f);V(.5f,.5f);
            V(-.5f,-.5f);V(.5f,.5f);V(-.5f,.5f);
        }
    }

    // VIS-018/VIS-086/VIS-087 — metric bedding for the runtime joinery, in metres.
    // A board is pressed TrimBedMeters into the plane it stands on, so a light
    // slit can never open behind it, and it then clears that plane by its own
    // thickness minus the bed (the mounting gap stays far below the 3 mm the card
    // allows). TrimEdgeChamfer is the arris on the edges that catch the low winter
    // sun; it is applied to the emitted carpentry members, never to hidden
    // geometry.
    public const float TrimBedMeters = .005f;
    public const float TrimEdgeChamfer = .004f;
    // The added storey's glazing sits 12 cm inside its real wall opening;
    // external casing is planted on the wall face rather than on the glass.
    private const float AddedStoreyBedPlane = .12f;

    /// <summary>One measured window opening: its plane, its size in world metres
    /// and the plane its surround must be planted on. Nothing here is assumed
    /// about the imported kit's axis convention (VIS-018).</summary>
    private readonly record struct WindowFace(Vector3 Centre, Vector3 Outward, Vector3 Right,
        float Width, float Height, float Plant, bool Casing);

    private static readonly string[] WallFaceParts = ["_Wall_", "_Log", "GableLog"];
    private static readonly string[] WallFaceReject = ["Glass", "Recess", "Jamb", "Rail", "Mullion",
        "Sill", "Kokoshnik", "Towel", "Roof", "Snow", "Gutter", "Rafter", "Downpipe", "Door",
        "Podzor", "Prichelina"];
    private static readonly string[] CasingJamb = ["_Jamb"];
    private static readonly string[] CasingRail = ["_Rail"];

    /// <summary>Chamfered solid member: the four edges running along the member's
    /// longest metric axis are bevelled. The transform's basis lengths own the
    /// dimensions; its normalized axes supply orientation only, so scaling is not
    /// applied a second time while baking vertices. UVs remain in metric units.</summary>
    public static void AppendChamferedBox(SurfaceTool s, Transform3D t, float chamfer)
    {
        var axis = new[] { t.Basis.X, t.Basis.Y, t.Basis.Z };
        var length = new[] { axis[0].Length(), axis[1].Length(), axis[2].Length() };
        var orientation = new Basis(axis[0] / length[0], axis[1] / length[1], axis[2] / length[2]);
        // Normalizing each authored axis preserves a reflected basis. Keep that
        // reflection in the vertices and normals, and compensate only the winding.
        var reflected = orientation.Determinant() < 0f;
        var long_ = 0;
        if (length[1] > length[long_]) long_ = 1;
        if (length[2] > length[long_]) long_ = 2;
        var u = (long_ + 1) % 3; var v = (long_ + 2) % 3;
        var hu = length[u] * .5f; var hv = length[v] * .5f; var hl = length[long_] * .5f;
        var c = Math.Min(chamfer, Math.Min(hu, hv) * .9f);
        Vector3 Local(float a, float b, float l)
        {
            var p = Vector3.Zero; p[long_] = l; p[u] = a; p[v] = b; return p;
        }
        var ring = new[]
        {
            new Vector2(-hu + c, -hv), new Vector2(hu - c, -hv), new Vector2(hu, -hv + c), new Vector2(hu, hv - c),
            new Vector2(hu - c, hv), new Vector2(-hu + c, hv), new Vector2(-hu, hv - c), new Vector2(-hu, -hv + c)
        };
        void Face(Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector3 normal,
            Func<Vector3, Vector2> uv)
        {
            var n = (orientation.Inverse().Transposed() * normal).Normalized();
            void Emit(Vector3 p)
            {
                s.SetNormal(n); s.SetUV(uv(p)); s.AddVertex(t.Origin + orientation * p);
            }
            // Godot front faces are clockwise seen from the normal side; the two
            // triangles of the quad are wound together, never one flipped alone.
            // A reflected transform reverses both triangles as a pair.
            if (((b - a).Cross(cc - a).Dot(normal) > 0) != reflected)
            { Emit(a); Emit(cc); Emit(b); Emit(a); Emit(d); Emit(cc); }
            else
            { Emit(a); Emit(b); Emit(cc); Emit(a); Emit(cc); Emit(d); }
        }
        for (var i = 0; i < 8; i++)
        {
            var p0 = ring[i]; var p1 = ring[(i + 1) % 8];
            var edge = p1 - p0;
            var normal = new Vector3(0f, 0f, 0f); normal[u] = edge.Y; normal[v] = -edge.X;
            if (normal.LengthSquared() < 1e-12f) continue;
            normal = normal.Normalized();
            // Local maps section coordinates onto u/v. Reading their expanded
            // XYZ components again collapsed X-long and vertical members: the
            // added Variant A storey lost its side faces while its roof stayed up.
            // Pass the original section pair for every possible longest axis.
            Face(Local(p0.X, p0.Y, -hl), Local(p1.X, p1.Y, -hl),
                Local(p1.X, p1.Y, hl), Local(p0.X, p0.Y, hl), normal,
                p => new Vector2(p[long_], p[u]));
        }
        foreach (var sign in new[] { -1f, 1f })
        {
            var normal = new Vector3(0f, 0f, 0f); normal[long_] = sign;
            Face(Local(-hu, -hv, sign * hl), Local(hu, -hv, sign * hl), Local(hu, hv, sign * hl),
                Local(-hu, hv, sign * hl), normal, p => new Vector2(p[u], p[v]));
        }
    }

    // The full-height kit is restored after the parcel has been fitted to its
    // lot. On a narrow lot that used to put the bath through the house wall.
    // In the parcel's metric frame fit the two *complete* roof envelopes as
    // neighbours. Keep depth, wall height, door headroom and the street line.
    // This precedes both the contact bake and the PBR graft on these parents.
    private static void FitPrivateYard(Node3D visual, Node3D dwelling, MeshInstance3D[] source,
        float parcelWidth, uint seed)
    {
        if (parcelWidth <= 0f || dwelling.GetParent().GetChildren().OfType<Node3D>()
            .FirstOrDefault(n => n.Name.ToString().EndsWith("_Outbuilding", StringComparison.Ordinal))
            is not { } shed || !shed.IsVisibleInTree()) return;
        var frame = visual.GetParent<Node3D>().GlobalTransform;
        var inv = frame.AffineInverse();
        Aabb Envelope(IEnumerable<MeshInstance3D> meshes) => meshes
            .Select(m => inv * m.GlobalTransform * m.GetAabb()).Aggregate((a,b) => a.Merge(b));
        var members = shed.GetChildren().OfType<MeshInstance3D>()
            .Where(m => m.Mesh is not null && m.IsVisibleInTree()).ToArray();
        if (members.Length == 0) return;
        var home = Envelope(source);
        var utility = Envelope(members);
        if (home.Size.X < 1f || utility.Size.X < 1f) return;
        // Leave the original full-depth separation alone on custom parcels.
        if (home.Position.Z >= utility.End.Z || home.End.Z <= utility.Position.Z) return;
        var left = utility.GetCenter().X < home.GetCenter().X;
        var existing = left ? home.Position.X - utility.End.X : utility.Position.X - home.End.X;
        // The narrow shed and open bay can face the yard instead of the road.
        // Rotate around the building, preserving its rear line. Its new front
        // needs a person-wide approach before the nearest eave. Baths with
        // projecting entry stairs stay parallel to the street.
        var turn = utility.Size.X - utility.Size.Z > .65f &&
            (existing < .1f || (seed >> 20) % 3 == 0);
        if (turn)
        {
            var local = inv * shed.GlobalTransform;
            local.Basis = new Basis(Vector3.Up, left ? Mathf.Pi*.5f : -Mathf.Pi*.5f) * local.Basis;
            shed.GlobalTransform = frame * local;
            var rotated = Envelope(members);
            shed.GlobalPosition += frame.Basis * new Vector3(0,0,utility.Position.Z - rotated.Position.Z);
            utility = Envelope(members);
        }
        // On the narrow plots the final outer casing and roofing can
        // consume up to 24 cm of the source envelope allowance.
        const float gap = .98f;
        if (turn || existing < gap)
        {
            var usable = parcelWidth - gap - .06f;
            if (usable <= 0f) return;
            // Prefer a shallower turned shed over narrowing either entrance.
            var equalFit = Math.Min(1f, usable / (home.Size.X + utility.Size.X));
            var shedWidth = turn
                ? Math.Max(utility.Size.X * .72f, Math.Min(utility.Size.X, usable - home.Size.X))
                : utility.Size.X * equalFit;
            var houseWidth = Math.Min(home.Size.X, usable - shedWidth);
            if (houseWidth <= 0f || shedWidth <= 0f)
                throw new InvalidOperationException($"Parcel {visual.GetPath()} cannot fit both buildings.");
            var houseStart = left ? houseWidth * -.5f + (shedWidth + gap) * .5f
                                  : houseWidth * -.5f - (shedWidth + gap) * .5f;
            var shedStart = left ? houseStart - gap - shedWidth : houseStart + houseWidth + gap;
            void Fit(Node3D node, Aabb old, float start, float width)
            {
                var local = inv * node.GlobalTransform;
                var factor = width / old.Size.X;
                local.Origin.X = start + (local.Origin.X - old.Position.X) * factor;
                local.Basis = local.Basis.Scaled(new(factor, 1f, 1f));
                node.GlobalTransform = frame * local;
            }
            Fit(dwelling, home, houseStart, houseWidth);
            Fit(shed, utility, shedStart, shedWidth);
        }
        visual.SetMeta("yardEaveClearance", turn ? gap : Math.Max(existing,gap));

    }

    // Keep the stove on the long slope. The short rear hip stops before
    // the existing flashing, while the street hip can run much further in.
    // Reuse the two original mesh nodes so seasonal visibility, roof lift
    // and parcel contact baking all see the same roof.
    private static void FitHippedRoof(MeshInstance3D[] source, MeshInstance3D roof, uint seed)
    {
        var b=roof.GetAabb();
        var rear=b.Position.Z+1.32f;
        var front=b.End.Z-(1.85f+.31f*((seed>>11)%5));
        foreach(var part in source)
        {
            var name=part.Name.ToString();
            if(name.Contains("_BoardedGable") || name.Contains("_Verge") || name.Contains("_RidgeBeam"))
                part.Visible=false;
        }

        void Cover(MeshInstance3D part,bool winter)
        {
            var ext=b.Grow(winter ? .052f : 0);
            float y=b.Position.Y+(winter ? .084f : 0);
            float z0=ext.Position.Z,z1=ext.End.Z,x0=ext.Position.X,x1=ext.End.X;
            var a=new Vector3(x0,y,z0);
            var c=new Vector3(x1,y,z0);
            var d=new Vector3(x1,y,z1);
            var e=new Vector3(x0,y,z1);
            var r=new Vector3(b.GetCenter().X,b.End.Y+(winter ? .142f : 0),rear);
            var f=new Vector3(r.X,r.Y,front);
            using var tool=new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            void Triangle(Vector3 u,Vector3 v,Vector3 w,Vector3 outside)
            {
                var n=(w-u).Cross(v-u).Normalized();
                if (n.Dot(outside)<0) { (w,v)=(v,w); n=-n; }
                var axis=n.Abs().X>.95f?Vector3.Back:Vector3.Right;
                var along=n.Cross(axis).Normalized();
                var across=along.Cross(n);
                foreach(var p in new[]{u,v,w})
                {
                    tool.SetNormal(n);
                    tool.SetUV(new(p.Dot(across),p.Dot(along)));
                    tool.AddVertex(p);
                }
            }
            Triangle(a,c,r,Vector3.Up);
            Triangle(d,e,f,Vector3.Up);
            Triangle(c,d,f,Vector3.Up);
            Triangle(c,f,r,Vector3.Up);
            Triangle(e,a,r,Vector3.Up);
            Triangle(e,r,f,Vector3.Up);
            var drop=Vector3.Down*(winter ? .092f : .105f);
            foreach(var (p,q) in new[]{(a,c),(c,d),(d,e),(e,a)})
            {
                var outside=(p+q)*.5f-b.GetCenter();
                Triangle(p,q,q+drop,outside);
                Triangle(q+drop,p+drop,p,outside);
            }
            if (!winter)
            {
                Triangle(a+drop,c+drop,d+drop,Vector3.Down);
                Triangle(d+drop,e+drop,a+drop,Vector3.Down);
            }
            tool.GenerateTangents();
            tool.Index();
            var mesh=tool.Commit();
            mesh.SurfaceSetMaterial(0,part.Mesh.SurfaceGetMaterial(0));
            part.Mesh=mesh;
        }
        Cover(roof,false);
        if(source.FirstOrDefault(m=>m.Name.ToString().EndsWith("_Dwelling_RoofSnow_LOD0")) is { } snow)
            Cover(snow,true);
    }

    private static void FitPrivateRoof(Node3D root, MeshInstance3D[] source, uint seed,
        string paint, string siding, Action<string,Vector3,Transform3D> box)
    {
        var inv = root.GlobalTransform.AffineInverse();
        Aabb Extent(MeshInstance3D m) => inv * m.GlobalTransform * m.GetAabb();
        MeshInstance3D? Member(string suffix) => source.FirstOrDefault(m =>
            m.Name.ToString().EndsWith(suffix, StringComparison.Ordinal));
        var street = Member("_Street_Wall_LOD0");
        var roof = Member("_Dwelling_Roof_LOD0");
        if (street is null || roof is null) return;
        var hip = (seed>>2)%3==0 && seed%17!=0 && !roof.Name.ToString().StartsWith("VariantA");
        if (hip)
        {
            FitHippedRoof(source,roof,seed);
            root.SetMeta("hipRoof",true);
        }
        var bearing = Extent(street).End.Y;
        var span = Extent(roof);
        var factor = ((seed >> 12) % 5) switch
        {
            0 => .80f, 1 => .97f, 2 => 1.12f, 3 => 1.28f, _ => 1.43f
        };
        var pitched = new Transform3D(Basis.Identity.Scaled(new(1,factor,1)), Vector3.Up*(bearing*(1-factor)));
        root.SetMeta("roofPitchScale",factor);
        string[] roofParts = ["_Roof","_BoardedGable","_Verge","_Eave","_Gutter","_Chimney","_StoveFlueFlashing","_Ridge","_RafterTail"];
        foreach (var m in source)
        {
            var name = m.Name.ToString();
            if (name.EndsWith("_Wall_LOD0",StringComparison.Ordinal)
                && m.Mesh!.SurfaceGetMaterial(0)?.ResourceName == "URMAN_Plaster_Ochre")
            {
                var lime = ((seed >> 22) % 5) switch
                {
                    0 => "81988c", 1 => "a06955", 2 => "7895a3", 3 => "9a966e", _ => "a5ada2"
                };
                m.MaterialOverride = PainterlyMaterialLibrary.ForColor(lime, "plaster");
            }
            if (name.Contains("Seni",StringComparison.Ordinal) || !roofParts.Any(name.Contains)) continue;
            var t = inv * m.GlobalTransform;
            if (name.Contains("_Eave_",StringComparison.Ordinal) || name.Contains("_Gutter_",StringComparison.Ordinal)
                || name.Contains("_RidgeBeam_",StringComparison.Ordinal))
            {
                var member = Extent(m);
                if (member.Size.Z > .1f && member.Size.Z < span.Size.Z*.65f)
                {
                    var stretch = (span.Size.Z-.08f)/member.Size.Z;
                    t = new Transform3D(Basis.Identity.Scaled(new(1,1,stretch)),
                        Vector3.Back*(span.GetCenter().Z - stretch*member.GetCenter().Z)) * t;
                }
            }
            m.GlobalTransform = root.GlobalTransform * pitched * t;
        }

        // Extend the *existing* sloping entrance roof, trough and fascia.
        // Its front edge follows the fall across X. No plate under the eave.
        var entry = Member("_SeniEntry_Wall_LOD0");
        var sheet = Member("_SeniRoof_LOD0");
        if (entry is null || sheet is null) return;
        var wall = Extent(entry);
        var top = Extent(sheet);
        var reach = .55f + ((seed >> 21) % 5) * .125f;
        var advance = wall.End.Z + reach - top.End.Z;
        foreach (var part in new[] {sheet,Member("_SeniTrough_LOD0")})
        {
            if (part is null) continue;
            var bounds = Extent(part);
            var stretch = 1f + advance / bounds.Size.Z;
            part.GlobalTransform = root.GlobalTransform * new Transform3D(Basis.Identity.Scaled(new(1,1,stretch)),
                Vector3.Back*(bounds.Position.Z*(1f-stretch))) * inv * part.GlobalTransform;
        }
        foreach (var suffix in new[] {"_SeniSpout_LOD0","_SeniSplashStone_LOD0"})
            if (Member(suffix) is { } member) member.GlobalPosition += root.GlobalBasis.Z*advance;
        var trim = paint+"|wood_painted_trim";
        var timber = siding+"|wood_facade";
        var drop = top.Size.Y - .08f*entry.GlobalBasis.Y.Length();
        var angle = -Mathf.Atan2(drop,top.Size.X);
        var nose = wall.End.Z+reach;
        var centre = top.GetCenter();
        void Beam(string mat, Vector3 size, Vector3 p, Basis basis) =>
            box(mat,size,root.GlobalTransform * new Transform3D(basis,p));
        Beam(trim,new(Mathf.Sqrt(top.Size.X*top.Size.X+drop*drop),.121f,.052f),
            new(centre.X,centre.Y-.024f,nose+.022f),new Basis(Vector3.Back,angle));
        foreach (var sign in new[] {-1f,1f})
        {
            var x = wall.GetCenter().X+sign*(wall.Size.X*.5f-.06f);
            var y = centre.Y+(x-centre.X)*Mathf.Tan(angle)-.075f;
            Beam(timber,new(.084f,.09f,reach),new(x,y,nose-reach*.5f),Basis.Identity);
            Beam(trim,new(.085f,.36f,.076f),new(x,y-.185f,wall.End.Z+.034f),Basis.Identity);
            var run = reach*.72f;
            Beam(timber,new(.068f,.065f,Mathf.Sqrt(.31f*.31f+run*run)),
                new(x,y-.177f,wall.End.Z+run*.5f+.027f),new Basis(Vector3.Right,-Mathf.Atan2(.31f,run)));
        }
    }

    private static void PrivateWindow(WindowFace f, uint seed, string siding, string paint,
        Action<string,Vector3,Transform3D> box)
    {
        var basis = new Basis(f.Right,Vector3.Up,f.Outward);
        var trim = paint+"|wood_painted_trim";
        var dark = siding+"|wood_facade";
        const string light = "dfdcc5|wood_painted_trim";
        void Part(string mat, Vector3 size, float x, float y, float z, float roll = 0f) =>
            box(mat, size, new Transform3D(basis*new Basis(Vector3.Back,roll),
                f.Centre + basis*new Vector3(x,y,z)));
        var half = f.Width*.5f;
        var top = f.Height*.5f;
        // Deep, two-colour jambs. Keep the sill drip and the glazing clear.
        foreach (var sign in new[] {-1f,1f})
        {
            var x = sign*(half+.071f);
            Part(dark,new(.13f,f.Height+.235f,.057f),x,0,f.Plant+.023f);
            Part(light,new(.024f,f.Height+.218f,.026f),x-sign*.043f,0,f.Plant+.06f);
            Part(trim,new(.074f,.13f,.038f),x,-top-.052f,f.Plant+.061f);
        }
        Part(dark,new(f.Width+.28f,.112f,.07f),0,top+.087f,f.Plant+.025f);
        Part(trim,new(f.Width+.34f,.045f,.135f),0,top+.155f,f.Plant+.06f);
        Part(light,new(f.Width,.033f,.045f),0,top*.49f,.026f);
        if ((seed >> 16)%3 == 0)
        {
            foreach (var sign in new[] {-1f,1f})
                Part(light,new(.027f,top*.51f,.043f),f.Width*.25f*sign,top*.745f,.027f);
        }
        else
        {
            var length = (f.Width+.22f)*.5f;
            foreach (var sign in new[] {-1f,1f})
                Part(trim,new(length+.012f,.04f,.04f),sign*length*.5f,top+.088f,f.Plant+.077f,sign*.074f);
        }
    }

    // Keep the paid B/C replacements' exact child counts and transforms.
    // These visible, collidable repairs are siblings of their substrates,
    // built in the final (possibly quarter-turned) shed frame.
    private static void FitOutbuilding(Node3D dwelling, uint seed, string siding, string paint)
    {
        if (dwelling.GetParent().GetChildren().OfType<Node3D>().FirstOrDefault(n =>
            n.Name.ToString().EndsWith("_Outbuilding",StringComparison.Ordinal)) is not { } shed
            || !shed.IsVisibleInTree()) return;
        var source = shed.GetChildren().OfType<MeshInstance3D>().Where(m => m.Mesh is not null).ToArray();
        MeshInstance3D? Find(string suffix) => source.FirstOrDefault(m =>
            m.Name.ToString().EndsWith(suffix,StringComparison.Ordinal));
        var wall = Find("_Wall_LOD0");
        var door = Find("_Door_LOD0") ?? Find("_Door_Panel_LOD0");
        if (wall is null || door is null) return;
        var annex = new Node3D { Name="YardJoinery" };
        shed.GetParent().AddChild(annex);
        annex.Transform = shed.Transform;
        var inv = annex.GlobalTransform.AffineInverse();
        Aabb Extent(MeshInstance3D m) => inv*m.GlobalTransform*m.GetAabb();
        var body = Extent(wall);
        var leaf = Extent(door);
        var bath = Find("_EntryRoof_LOD0") is not null;
        var bay = Find("_OpenBay_LOD0");
        var frame = paint + "|wood_painted_trim";
        var wood = ((seed >> 17)%3 == 0 ? siding : bath ? "77573f" : "685341")+"|wood_shed_dark";
        var steel = "45423d|iron";
        var members = new Dictionary<string,List<Transform3D>>();
        void Part(string key, Vector3 size, float x, float y, float z, float roll = 0f)
        {
            if (!members.TryGetValue(key,out var list)) members.Add(key,list=[]);
            list.Add(new Transform3D(new Basis(Vector3.Back,roll)*Basis.Identity.Scaled(size),new(x,y,z)));
        }
        // Corner binding, a raised skirting course and independent cladding on
        // the exposed sides. Leave the west shed light and bath repair open.
        foreach (var sign in new[] {-1f,1f})
        {
            var x = body.GetCenter().X+sign*body.Size.X*.5f;
            foreach (var z in new[] {body.Position.Z,body.End.Z})
                Part(wood,new(.132f,body.Size.Y,.128f),x,body.GetCenter().Y,z);
            Part(wood,new(.075f,.15f,body.Size.Z),x,body.Position.Y+.09f,body.GetCenter().Z);
            if (bath)
            {
                var a = body.Position.Z;
                var b = body.End.Z;
                // Keep the existing patched boarding on the east wall.
                for (var i=0;i<9;i++)
                {
                    var y = body.Position.Y+.26f+i*.197f;
                    if (sign > 0)
                    {
                        Part(wood,new(.088f,.182f,.55f),x,y,a+.275f);
                        Part(wood,new(.088f,.182f,.87f),x,y,b-.435f);
                    }
                    else Part(wood,new(.088f,.182f,b-a),x,y,body.GetCenter().Z);
                }
            }
            else
            {
                var westLight = Find("_SideWindow_Inset_LOD0");
                for (var z = body.Position.Z+.22f; z < body.End.Z-.12f; z+=.31f)
                {
                    if (westLight is not null && sign < 0 && z > -.84f && z < .16f) continue;
                    Part(wood,new(.072f,body.Size.Y-.19f,.065f),x,body.GetCenter().Y+.07f,z);
                }
            }
        }
        // A battened gate with real diagonal compression brace and strap iron.
        var centre = leaf.GetCenter();
        var face = leaf.End.Z+(bath || bay is not null ? 0f : .039f);
        var run = leaf.Size.X-.095f;
        var rise = leaf.Size.Y-.41f;
        foreach (var sign in new[] {-1f,1f})
        {
            var x = centre.X + sign*(leaf.Size.X*.5f+.045f);
            Part(wood,new(.105f,leaf.Size.Y+.08f,face-body.End.Z+.036f),
                x,centre.Y,(face+body.End.Z)*.5f);
            var y = centre.Y+sign*rise*.5f;
            Part(wood,new(leaf.Size.X,.11f,.05f),centre.X,y,face+.021f);
            Part(steel,new(run*.54f,.057f,.014f),centre.X-run*.25f,y,face+.05f);
            Part(steel,new(.068f,.145f,.069f),leaf.Position.X,y,face+.027f);
        }
        Part(wood,new(Mathf.Sqrt(run*run+rise*rise),.068f,.044f),centre.X,centre.Y,
            face+.02f,Mathf.Atan2(rise,run));
        if (bath)
        {
            var canopy = Extent(Find("_EntryRoof_LOD0")!);
            var baseStep = Find("_EntryStep_LOD0");
            if (baseStep is not null)
            {
                var landing = Extent(baseStep);
                var height = canopy.Position.Y - landing.End.Y;
                foreach(var sign in new[] {-1f,1f})
                    Part(wood,new(.092f,height+.04f,.092f),landing.GetCenter().X+sign*(landing.Size.X*.5f-.06f),
                        landing.End.Y+height*.5f,canopy.End.Z-.084f);
                Part(frame,new(canopy.Size.X,.134f,.06f),canopy.GetCenter().X,canopy.Position.Y+.025f,canopy.End.Z-.01f);
            }
            var rear = Find("_RearWindow_LOD0");
            if(rear is not null)
            {
                var glass = Extent(rear);
                foreach(var sign in new[] {-1f,1f})
                {
                    Part(frame,new(.083f,glass.Size.Y+.08f,.127f),glass.GetCenter().X+sign*glass.Size.X*.5f,
                        glass.GetCenter().Y,body.Position.Z-.055f);
                    Part(frame,new(glass.Size.X+.14f,.07f,.136f),glass.GetCenter().X,
                        glass.GetCenter().Y+sign*glass.Size.Y*.5f,body.Position.Z-.06f);
                }
            }
        }
        else
        {
            // Seal the utility building's daylight slot under the metal sheet.
            // Keep the dark work bay readable between the existing posts.
            if (bay is not null)
            {
                var opening = Extent(bay);
                // The kit roof drops from 2.34 to 2.06 across its 2.62 m
                // depth. Fit side boards to that underside, not a level cap
                // that leaves the rear of the shed hanging in the air.
                if (Find("_Roof_LOD0") is { } roof)
                {
                    var r = Extent(roof);
                    float Height(float z) => r.Position.Y + (r.End.Z-z)/r.Size.Z*(r.Size.Y-.14f) - body.End.Y;
                    const int bays = 14;
                    var pitch = body.Size.Z / bays;
                    foreach (var sign in new[] {-1f,1f})
                    {
                        var z = body.GetCenter().Z + sign*(body.Size.Z*.5f-.06f);
                        var h = Height(z)+.014f;
                        Part(wood,new(body.Size.X,h,.12f),body.GetCenter().X,body.End.Y+h*.5f-.004f,z);
                        var x = body.GetCenter().X + sign*(body.Size.X*.5f-.05f);
                        for (var i=0; i<bays; i++)
                        {
                            z = body.Position.Z+pitch*(i+.5f);
                            h = Height(z)+.017f;
                            Part(wood,new(.105f,h,pitch),x,body.End.Y+h*.5f-.005f,z);
                        }
                    }
                }
                Part(wood,new(.13f,opening.Size.Y+.10f,.16f),opening.Position.X-.046f,
                    opening.GetCenter().Y,opening.End.Z-.074f);
                Part(frame,new(body.Size.X+.08f,.105f,.125f),body.GetCenter().X,body.End.Y-.07f,body.End.Z+.11f);
            }
            else
            {
                var gable = Find("_GableFront_LOD0");
                if(gable is not null)
                {
                    var end = Extent(gable);
                    Part(frame,new(end.Size.X,.127f,.098f),end.GetCenter().X,end.Position.Y,end.End.Z+.036f);
                    for(var i=-5;i<=5;i++)
                    {
                        var h = end.Size.Y*(1f-(Math.Abs(i)+.33f)/6f);
                        Part(wood,new(.081f,h,.07f),end.GetCenter().X+i*end.Size.X/12f,end.Position.Y+h*.5f,end.End.Z+.029f);
                    }
                }
            }
        }
        foreach(var (mat,pieces) in members)
        {
            using var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            foreach (var pose in pieces) AppendMetricBox(tool,pose);
            tool.Index();
            var fields = mat.Split('|');
            annex.AddChild(new MeshInstance3D {Name="YardMember_"+fields[1],Mesh=tool.Commit(),
                MaterialOverride=PainterlyMaterialLibrary.ForColor(fields[0],fields[1])});
        }
    }

    // The exported boarded ends are a single flat triangle. Fit a new overcladding
    // and a framed, rain-shedding attic grille to each *lifted* gable in metres.
    // These parts intentionally live under TatarCarpentry: the later PBR swap
    // replaces the bare substrate without replacing the private joinery.
    private static void DressGables(Node3D root, MeshInstance3D[] source, uint seed,
        string paint, string siding, Action<string, Vector3, Transform3D> box)
    {
        var inv = root.GlobalTransform.AffineInverse();
        var trim = paint + "|wood_painted_trim";
        var board = siding + "|wood_facade";
        var pale = "dfdcc5|wood_painted_trim";
        var hue = (seed >> 17) % 3 == 0 ? trim : board;
        var vertical = (seed & 32) == 0;
        var paired = (seed >> 5) % 4 == 0;
        foreach (var mesh in source)
        {
            var name = mesh.Name.ToString();
            if (!name.EndsWith("_BoardedGable_LOD0", StringComparison.Ordinal)) continue;
            var bounds = inv * mesh.GlobalTransform * mesh.GetAabb();
            var span = bounds.Size.X;
            var rise = bounds.Size.Y;
            if (span < 3f || rise < 1f) continue;
            var front = name.Contains("_Front_", StringComparison.Ordinal);
            var outward = front ? Vector3.Back : Vector3.Forward;
            var face = root.GlobalTransform * new Transform3D(
                new Basis(Vector3.Up.Cross(outward), Vector3.Up, outward),
                new(bounds.GetCenter().X, bounds.Position.Y, front ? bounds.End.Z : bounds.Position.Z));
            void Part(string material, Vector3 size, float x, float y, float z, float tilt = 0f)
            {
                var axes = tilt == 0f ? Basis.Identity : new Basis(Vector3.Right, tilt);
                box(material, size, face * new Transform3D(axes, new(x,y,z)));
            }

            // Alternate an upright weatherboard repair and horizontal laps.
            // End cuts stay behind the two rake boards and clear the roof skin.
            var count = vertical ? (int)MathF.Ceiling(span / .185f) : (int)MathF.Ceiling(rise / .135f);
            var pitch = (vertical ? span : rise) / count;
            for (var i = 0; i < count; i++)
            {
                var along = (i + .5f) * pitch;
                if (vertical)
                {
                    var x = along - span * .5f;
                    var height = rise * (1f - (2f*Math.Abs(x)+pitch)/span);
                    if (height > .035f) Part(hue, new(pitch-.003f,height,.034f),x,height*.5f,.014f);
                }
                else
                {
                    var width = span * (1f - (along+pitch*.5f)/rise);
                    if (width > .035f) Part(hue, new(width,pitch+.004f,.024f),0,along,.021f,-.15f);
                }
            }
            Part(trim, new(span+.045f,.105f,.09f),0,.05f,.042f);
            Part(pale, new(span+.08f,.036f,.115f),0,.118f,.053f);
            var grilleWidth = paired ? .35f : .45f + ((seed >> 3) % 4) * .075f;
            var grilleHeight = rise * (.245f + ((seed >> 21) % 5) * .026f);
            var mid = rise * .425f;
            for (var i = 0; i < (paired ? 2 : 1); i++)
            {
                var x = paired ? (i == 0 ? -.265f : .265f) : 0f;
                Part("493e34|wood",new(grilleWidth,grilleHeight,.065f),x,mid,.05f);
                foreach(var sign in new[] {-1f,1f})
                {
                    Part(trim,new(.055f,grilleHeight+.11f,.104f),x+sign*(grilleWidth+.055f)*.5f,mid,.082f);
                    Part(pale,new(grilleWidth+.14f,.055f,.14f),x,mid+sign*(grilleHeight+.055f)*.5f,.10f);
                }
                for(var slat=0;slat<5;slat++)
                    Part(pale,new(grilleWidth,.022f,.075f),x,mid+(slat-2)*grilleHeight*.174f,.112f,.49f);
            }
        }
    }

    // A continuous folded rain hood on houses with a later street-side refit.
    // Read the actual jamb spacing after lot fitting, never a nominal kit width.
    private static void StreetWindowHood(List<WindowFace> windows, uint seed, string paint,
        string siding, Action<string, Vector3, Transform3D> box)
    {
        var f = windows[0];
        var basis = new Basis(f.Right, Vector3.Up, f.Outward);
        float Offset(WindowFace w) => (w.Centre-f.Centre).Dot(f.Right);
        float left = windows.Min(w => Offset(w) - w.Width*.5f) - .18f;
        float right = windows.Max(w => Offset(w) + w.Width*.5f) + .18f;
        var depth = .34f + ((seed >> 18) % 4) * .046f;
        var top = windows.Max(w => w.Centre.Y + w.Height*.5f) + .32f;
        var origin = new Vector3(f.Centre.X,top,f.Centre.Z) + f.Outward*f.Plant;
        var mid = (right+left)*.5f;
        void Part(string mat, Vector3 size, float x, float y, float z, float pitch=0) =>
            box(mat, size, new Transform3D(basis * new Basis(Vector3.Right,pitch),
                origin + basis * new Vector3(x,y,z)));
        var lining = paint+"|wood_painted_trim";
        var sheet = siding+"|roof_metal";
        Part(sheet,new(right-left,.042f,depth+.065f),mid,-depth*.11f,depth*.5f,.22f);
        Part(lining,new(right-left+.04f,.068f,.048f),mid,-depth*.22f-.022f,depth+.022f);
        for (var x=left+.15f;x<right-.05f;x+=.52f)
            Part(sheet,new(.017f,.032f,depth),x,.028f-depth*.11f,depth*.5f,.22f);
        foreach (var w in windows)
            foreach (var sign in new[]{-1f,1f})
            {
                var x=Offset(w)+sign*(w.Width*.5f+.09f);
                Part(lining,new(.053f,.26f,.061f),x,-.15f,.03f);
                Part(lining,new(.053f,.058f,depth),x,-.056f-depth*.11f,depth*.5f,.22f);
                Part(lining,new(.05f,.046f,Mathf.Sqrt(.14f*.14f+.49f*depth*depth)),
                    x,-.182f,.35f*depth,-Mathf.Atan2(.14f,.7f*depth));
            }
    }

    private static void UpperStorey(Node3D root, Aabb bounds, float added, string paint,
        string siding, int style, Action<string, Vector3, Transform3D> box)
    {
        const float thickness = .18f, height = 1.15f, windowY = 1.15f;
        const float sill = windowY - height * .5f, head = windowY + height * .5f;
        var w = bounds.Size.X;
        var d = bounds.Size.Z;
        var centre = bounds.GetCenter();
        centre.Y = bounds.End.Y;
        var facade = siding + "|wood_facade";
        var trim = paint + "|wood_painted_trim";
        var world = root.GlobalTransform;
        void Slab(string material, Vector3 size, float y) =>
            box(material, size, world * new Transform3D(Basis.Identity, centre + Vector3.Up * y));
        Slab("675440|wood", new(w,.10f,d), .05f);
        Slab("675440|wood", new(w,.10f,d), added - .05f);
        Slab("dfdcc5|wood_painted_trim", new(w+.05f,.12f,d+.05f), .08f);

        // Local +Z points outdoors for every elevation. Front and rear own
        // the corners. The side walls butt into them without duplicate faces.
        void Elevation(Vector3 outward, float span, float depth, int count)
        {
            var right = Vector3.Up.Cross(outward);
            var frame = world * new Transform3D(new Basis(right, Vector3.Up, outward), centre + outward * depth);
            void Part(string material, Vector3 size, float x, float y, float z) =>
                box(material, size, frame * new Transform3D(Basis.Identity, new(x,y,z)));
            void Wall(float from, float to, float low, float high)
            {
                if (to - from <= .001f) return;
                Part(facade, new(to-from, high-low, thickness), (to+from)*.5f, (low+high)*.5f, -thickness*.5f);
            }
            var half = span * .5f;
            Wall(-half, half, 0, sill);
            Wall(-half, half, head, added);
            var width = Math.Min(.86f, .86f * span / count - .49f);
            var cursor = -half;
            for (var i = 0; i < count; i++)
            {
                var x = span * ((i + .5f) / count - .5f) * .86f;
                Wall(cursor, x-width*.5f, sill, head);
                cursor = x + width*.5f;
                Part("536f74|glass", new(width,height,.012f), x,windowY,-AddedStoreyBedPlane);
                Part(trim, new(.045f,height,.045f), x,windowY,-.096f);
                Part(trim, new(width,.04f,.045f), x,windowY+.24f,-.096f);
                foreach (var sign in new[] {-1f,1f})
                {
                    Part(trim, new(.05f,height,.13f), x + sign * (width-.05f)*.5f,windowY,-.055f);
                    Part(trim, new(width,.05f,.13f), x,windowY + sign * (height-.05f)*.5f,-.055f);
                }
                Surround(new WindowFace(frame * new Vector3(x,windowY,-AddedStoreyBedPlane),
                    frame.Basis.Z, frame.Basis.X, width, height, AddedStoreyBedPlane, false), style, paint, box);
            }
            Wall(cursor,half,sill,head);
        }
        Elevation(Vector3.Back, w,d*.5f,3);
        Elevation(Vector3.Forward,w,d*.5f,2);
        Elevation(Vector3.Left,d-2*thickness,w*.5f,2);
        Elevation(Vector3.Right,d-2*thickness,w*.5f,2);
        root.SetMeta("addedStoreyMetres", added);
        root.SetMeta("upperWindowCount", 9);
    }

    private readonly record struct HouseFinish(string Trim, string Fascia, string Iron, string Wall,
        bool Fretwork, bool Repaired, bool Plaster);

    private static HouseFinish FinishFor(string? street, string dwelling, uint seed)
    {
        var river = street == "yar";
        var uphill = street is "tau" or "kyr" or "urman";
        var plaster = dwelling.Contains("PlasterAnnex", StringComparison.Ordinal);
        var repaired = (seed >> 11) % 4 == 0;
        var trim = (seed % 4) switch
        {
            0 => "e4dec6", 1 => river ? "799d91" : "83abb8",
            2 => uphill ? "9baf9c" : "5b9084", _ => repaired ? "eee5ce" : "bbbda9"
        };
        var roof = ((seed >> 5) % 4) switch
        {
            0 => "855040", 1 => river ? "485f5c" : "667375",
            2 => uphill ? "655349" : "7f5946", _ => repaired ? "536967" : "705749"
        };
        var wall = plaster
            ? ((seed >> 8) % 3) switch { 0 => "ac9677", 1 => "aaa996", _ => "959d86" }
            : (uphill ? "77634e" : river ? "786856" : "896e51");
        return new(trim, repaired ? "e2dfd0" : trim, roof, wall, !plaster && !repaired && (seed & 2) != 0, repaired, plaster);
    }

    public static void DressParcel(Node3D visual, string stableId, bool allowAddedStorey = true, float parcelWidth = 0f, string? street = null)
    {
        var seed=StableHash(stableId); var variant=(int)(seed%5);
        // Casing paint after the 09.10 photo references T1-T3: white, faded sky
        // blue, shop green, warm white, village blue.
        string[] paints=["ffefc8","82bbd5","539f8c","f5dbad","5c9cb7"];
        var paint=paints[variant];
        var privateLot = parcelWidth > 0;
        var siding = ((seed >> 8) % 7) switch
        {
            0 => "557c74", 1 => "86594b", 2 => "718997", 3 => "647452",
            4 => "8f785f", 5 => "515f6c", _ => "754f3e"
        };
        if (privateLot && (seed & 64) != 0)
            paint = variant switch { 0 => "b7d1be", 1 => "dbdbcf", 2 => "c2d7db", 3 => "b8bd9b", _ => "d9c8b1" };
        foreach(var dwelling in visual.FindChildren("*","Node3D",true,false).OfType<Node3D>()
            .Where(n=>n.Name.ToString().EndsWith("_Dwelling",StringComparison.Ordinal)).ToArray())
        {
            if(dwelling.GetNodeOrNull<Node3D>("TatarCarpentry")?.HasMeta("householdStyle") == true)continue;
            var source=dwelling.FindChildren("*",nameof(MeshInstance3D),true,false).OfType<MeshInstance3D>()
                .Where(m=>m.Mesh is not null&&m.IsVisibleInTree()).ToArray();
            if(source.Length==0)continue;
            var finish = FinishFor(street,dwelling.Name.ToString(),seed);
            if (privateLot && (seed & 64) == 0) paint = finish.Trim;
            FitPrivateYard(visual, dwelling, source, parcelWidth, seed);
            var root=new Node3D {Name="TatarCarpentry"};dwelling.AddChild(root);
            // Work in world metres, so narrowly scaled parcels keep full-size joinery.
            root.GlobalBasis=dwelling.GlobalBasis.Orthonormalized();
            var batches=new Dictionary<string,List<Transform3D>>();
            var toRoot = root.GlobalTransform.AffineInverse();
            void Box(string material,Vector3 size,Transform3D global)
            {
                if(!batches.TryGetValue(material,out var pieces))batches[material]=pieces=[];
                // The declared metric size is applied here exactly once. Callers pass
                // orientation and position only; the baker consumes these basis lengths.
                pieces.Add(toRoot*global*new Transform3D(Basis.Identity.Scaled(size),Vector3.Zero));
            }
            if (privateLot)
            {
                FitPrivateRoof(root,source,seed,paint,siding,Box);
                FitOutbuilding(dwelling,seed,siding,paint);
            }
            var windows=source.Where(m=>m.Name.ToString().Contains("_Window",StringComparison.Ordinal)
                &&m.Name.ToString().Contains("_Glass",StringComparison.Ordinal)).ToArray();
            foreach(var frame in source.Where(m=>new[]{"_Jamb","_Rail","_Verge","_Mullion"}.Any(m.Name.ToString().Contains)))
                frame.MaterialOverride=PainterlyMaterialLibrary.ForColor(paint,"wood_painted_trim");
            // VIS-018: the facade plane is measured per dwelling from the wall and
            // hewn-course members, never guessed from the glass plane. Every pane
            // then knows how far in front of the glass the visible wall face is.
            var envelope=EnvelopeCentre(source);
            var frontWindows = new List<WindowFace>();
            var measured=0; var duplicated=0;
            foreach(var pane in windows)
            {
                if(!TryMeasureWindowFace(pane,source,envelope,out var face))continue;
                if(face.Casing)duplicated++;
                if (privateLot && face.Casing)
                    PrivateWindow(face,seed,siding,paint,Box);
                else
                    Surround(face,variant,paint,Box);
                if (privateLot && pane.Name.ToString().Contains("_Street_Window",StringComparison.Ordinal))
                    frontWindows.Add(face);
                measured++;
            }
            if (frontWindows.Count >= 2 && (seed >> 10) % 3 == 0)
                StreetWindowHood(frontWindows, seed, paint, siding, Box);
            LightOccupiedWindows(dwelling, stableId);
            // Only callers that rebuild source-mesh collision after styling may
            // opt into the rare added storey; connected-core parcels opt out
            // because their collision volume has a separate owner.
            var twoStorey=allowAddedStorey&&seed%17==0;
            if(twoStorey)
            {
                var walls=source.Where(m=>m.Name.ToString().Contains("_Wall",StringComparison.Ordinal)
                    &&!m.Name.ToString().Contains("Seni",StringComparison.Ordinal)).ToArray();
                if(walls.Length>0)
                {
                    var inv=root.GlobalTransform.AffineInverse();
                    var bounds=inv*walls[0].GlobalTransform*walls[0].GetAabb();
                    foreach(var m in walls.Skip(1))bounds=bounds.Merge(inv*m.GlobalTransform*m.GetAabb());
                    const float added=2.40f;
                    // Match part tokens, never the variant tag: every VariantA mesh is
                    // named "..._TimberGable_Dwelling_...", so a bare "Gable" substring
                    // lifted the foundation, walls and windows of the whole main volume
                    // 2.4 m and left the house standing with no ground floor (Tukay 4).
                    // "Eave" (not "Eaves") is the part name; RafterTail belongs to
                    // the same lifted roof group.
                    foreach(var roof in source.Where(m=>!m.Name.ToString().Contains("Seni",StringComparison.Ordinal)
                        &&new[]{"Roof","BoardedGable","Verge","Eave","Gutter","Chimney","StoveFlueFlashing","Ridge","RafterTail"}.Any(m.Name.ToString().Contains)))
                        roof.GlobalPosition+=Vector3.Up*added;
                    UpperStorey(root, bounds, added, paint, siding, variant, Box);
                }
            }
            if (!root.HasMeta("hipRoof") && (privateLot || (stableId != "babai-wide-house" && !stableId.EndsWith("@east-street-horizon-facade", StringComparison.Ordinal))))
                DressGables(root, source, seed, paint, siding, Box);
            // Pierced carving after the 09.10 photo T1: barge boards, gable frieze,
            // eave valance and apex finials in the casing paint, measured from this
            // dwelling's own verge and eave members (after any added-storey lift).
            var laceSkipped = 0;
            var carved = !privateLot || (!root.HasMeta("hipRoof") && (seed >> 9) % 3 == 0)
                ? CarveEdgeLace(root,source,envelope,paint+"|wood_painted_trim",Box,out laceSkipped)
                : 0;
            root.SetMeta("edgeLacePieces",carved);root.SetMeta("edgeLaceSkipped",laceSkipped);
            foreach(var (material,pieces) in batches)
            {
                using var s=new SurfaceTool();s.Begin(Mesh.PrimitiveType.Triangles);
                foreach(var t in pieces)AppendChamferedBox(s,t,TrimEdgeChamfer);
                s.Index();var bits=material.Split('|');
                var mesh = new MeshInstance3D {Name="CarvedTimber_"+bits[0]+"_"+bits[1],Mesh=s.Commit(),
                    MaterialOverride=bits[1]=="glass" ? VillageWindowMaterials.For(stableId) : PainterlyMaterialLibrary.ForColor(bits[0],bits[1])};
                if(bits[1]=="glass") mesh.SetMeta("occupiedWindow",true);
                root.AddChild(mesh);
            }
            root.SetMeta("householdStyle",variant);root.SetMeta("twoStorey",twoStorey);
            // VIS-018 audit trail: how many panes were measured, and how many of
            // them already carry the kit's own four-member casing (those get only
            // the crown layer, never a second frame inside the same reveal).
            root.SetMeta("surroundMeasuredPanes",measured);
            root.SetMeta("surroundAuthoredCasingPanes",duplicated);
        }
    }

    /// <summary>One raking verge measured in the dwelling root frame: gable
    /// normal axis, span axis, centreline end points (span, height) and the
    /// section half-width. Axis convention comes from the mesh, never assumed.</summary>
    private sealed class VergeLine
    {
        public string Stem = ""; public int Normal; public int Span;
        public float N, Thick, MeanS, Hw;
        public Vector2 EndA, EndB; // centreline ends as (span, height), EndA has the lower span
    }

    private static VergeLine? MeasureVerge(MeshInstance3D m, Transform3D inv)
    {
        var faces=m.Mesh!.GetFaces();
        if(faces.Length<6)return null;
        var to=inv*m.GlobalTransform;
        var min=new Vector3(float.MaxValue,float.MaxValue,float.MaxValue);
        var max=new Vector3(float.MinValue,float.MinValue,float.MinValue);
        var unique=new HashSet<(int,int,int)>();var pts=new List<Vector3>();
        foreach(var f in faces)
        {
            var p=to*f;
            if(!unique.Add(((int)MathF.Round(p.X*1000f),(int)MathF.Round(p.Y*1000f),(int)MathF.Round(p.Z*1000f))))continue;
            pts.Add(p);
            min=new(MathF.Min(min.X,p.X),MathF.Min(min.Y,p.Y),MathF.Min(min.Z,p.Z));
            max=new(MathF.Max(max.X,p.X),MathF.Max(max.Y,p.Y),MathF.Max(max.Z,p.Z));
        }
        var ext=max-min;
        var normal=ext.X<ext.Z?0:2;var span=2-normal;
        if(ext[span]<1f||ext.Y<.2f)return null;
        float sc=0,zc=0;foreach(var p in pts){sc+=p[span];zc+=p.Y;}
        sc/=pts.Count;zc/=pts.Count;
        float vs=0,vz=0,cv=0;
        foreach(var p in pts){var a=p[span]-sc;var b=p.Y-zc;vs+=a*a;vz+=b*b;cv+=a*b;}
        // Principal axis of the section outline in the gable plane = the beam axis.
        var theta=.5f*MathF.Atan2(2f*cv,vs-vz);
        var d=new Vector2(MathF.Cos(theta),MathF.Sin(theta));
        if(d.X<0)d=-d;
        var perp=new Vector2(-d.Y,d.X);
        float half=0,hw=0;
        foreach(var p in pts)
        {
            var r=new Vector2(p[span]-sc,p.Y-zc);
            half=MathF.Max(half,MathF.Abs(r.Dot(d)));hw=MathF.Max(hw,MathF.Abs(r.Dot(perp)));
        }
        if(!float.IsFinite(half)||half<.5f||MathF.Abs(d.Y)<.05f||MathF.Abs(d.Y)>.95f)return null;
        var c=new Vector2(sc,zc);
        var name=m.Name.ToString();
        var cut=name.IndexOf("_Verge",StringComparison.Ordinal);
        return new VergeLine {Stem=cut>0?name[..cut]:name,Normal=normal,Span=span,
            N=(min[normal]+max[normal])*.5f,Thick=ext[normal],MeanS=sc,Hw=hw,EndA=c-d*half,EndB=c+d*half};
    }

    /// <summary>Photo T1 carving: причелины with a tooth row on both slopes of each
    /// gable, a toothed frieze across the gable at eave height, a подзор under both
    /// long eaves and a finial at every apex. Everything is painted in the casing
    /// material key so it joins the existing batch (no new mesh when windows exist).</summary>
    private static int CarveEdgeLace(Node3D root,MeshInstance3D[] source,Vector3 envelopeWorld,string mat,
        Action<string,Vector3,Transform3D> box,out int skipped)
    {
        var pieces=0;skipped=0;
        var inv=root.GlobalTransform.AffineInverse();
        var env=inv*envelopeWorld;
        void Put(Vector3 size,Basis basis,Vector3 at){box(mat,size,root.GlobalTransform*new Transform3D(basis,at));pieces++;}
        const float boardW=.18f,boardT=.03f,toothT=.034f,toothW=.05f,pitch=.12f;
        // Gables: group the two raking verges of one gable by their stem.
        var verges=new List<VergeLine>();
        foreach(var m in source)
        {
            var n=m.Name.ToString();
            if(!n.Contains("_VergeLeft",StringComparison.Ordinal)&&!n.Contains("_VergeRight",StringComparison.Ordinal))continue;
            var line=MeasureVerge(m,inv);
            if(line is null)skipped++;else verges.Add(line);
        }
        foreach(var gable in verges.GroupBy(v=>v.Stem+"|"+v.Normal))
        {
            var pair=gable.OrderBy(v=>v.MeanS).ToArray();
            if(pair.Length!=2){skipped+=pair.Length;continue;}
            var lo=pair[0];var hi=pair[1];
            var sign=lo.N-env[lo.Normal];
            if(MathF.Abs(sign)<.05f||lo.Span!=hi.Span){skipped+=2;continue;}
            var outward=sign>0?1f:-1f;
            var spanAxis=lo.Span==0?Vector3.Right:Vector3.Back;
            var normAxis=lo.Normal==0?Vector3.Right:Vector3.Back;
            var plane=(lo.N+hi.N)*.5f+outward*(MathF.Max(lo.Thick,hi.Thick)*.5f+.012f);
            Vector3 At(float s,float z,float nOff=0f)=>spanAxis*s+Vector3.Up*z+normAxis*(plane+outward*nOff);
            // The lower-span verge rises toward larger span, the other toward smaller.
            var lowA=lo.EndA;var lowB=hi.EndB;
            var apex=(lo.EndB+hi.EndA)*.5f;
            var plumb=new Basis(spanAxis,Vector3.Up,spanAxis.Cross(Vector3.Up));
            var diamond=new Basis(spanAxis.Cross(Vector3.Up),Mathf.Pi/4f)*plumb;
            foreach(var (verge,low) in new[]{(lo,lowA),(hi,lowB)})
            {
                var dir=apex-low;var len=dir.Length();
                if(len<.5f){skipped++;continue;}
                dir/=len;
                var below=new Vector2(dir.Y,-dir.X);
                if(below.Y>0)below=-below;
                var off=verge.Hw+boardW*.5f-.01f;
                var xAxis=spanAxis*dir.X+Vector3.Up*dir.Y;
                var yAxis=spanAxis*below.X+Vector3.Up*below.Y;
                var board=new Basis(xAxis,yAxis,xAxis.Cross(yAxis));
                Vector2 Line(float u,float perp)=>low+dir*u+below*perp;
                var mid=Line(len*.5f,off);
                Put(new(len,boardW,boardT),board,At(mid.X,mid.Y));
                for(var i=0;;i++)
                {
                    var u=.12f+i*pitch;
                    if(u>len-.35f)break;
                    var h=i%2==0?.09f:.05f;
                    var c=Line(u,off+boardW*.5f-.01f+h*.5f);
                    Put(new(toothW,h,toothT),board,At(c.X,c.Y));
                }
                // Short pendant at the eave end: plumb post with a diamond tip.
                var foot=Line(.05f,off+boardW*.5f);
                Put(new(.07f,.22f,toothT),plumb,At(foot.X,foot.Y+.07f-.11f));
                Put(new(.065f,.065f,toothT),diamond,At(foot.X,foot.Y+.07f-.22f));
            }
            // Horizontal frieze under the roof edge between the two eave ends, set
            // 2 cm behind the barge plane so the two never share a face.
            var zLow=MathF.Min(lowA.Y,lowB.Y);
            var friezeLen=lowB.X-lowA.X;
            if(friezeLen>1f)
            {
                var top=zLow-.03f;const float friezeH=.14f;
                Put(new(friezeLen,friezeH,boardT),plumb,At((lowA.X+lowB.X)*.5f,top-friezeH*.5f,-.02f));
                for(var i=0;;i++)
                {
                    var x=lowA.X+.12f+i*pitch;
                    if(x>lowB.X-.12f)break;
                    var h=i%2==0?.09f:.05f;
                    Put(new(toothW,h,toothT),plumb,At(x,top-friezeH+.01f-h*.5f,-.02f));
                }
            }
            // Finial: 0.08 m post with a diamond on top, on the barge plane.
            Put(new(.08f,.24f,.06f),plumb,At(apex.X,apex.Y+.12f));
            Put(new(.10f,.10f,.05f),diamond,At(apex.X,apex.Y+.28f));
        }
        // Подзор: board on the underside of each long eave, corner to corner.
        foreach(var m in source)
        {
            if(!m.Name.ToString().Contains("_Eave_",StringComparison.Ordinal))continue;
            var to=inv*m.GlobalTransform;var bb=to*m.Mesh!.GetAabb();
            var ridgeAxisIndex=bb.Size.X>bb.Size.Z?0:2;
            var across=2-ridgeAxisIndex;
            var length=bb.Size[ridgeAxisIndex];
            if(length<2f||bb.Size[across]>.5f||!bb.Position.IsFinite()){skipped++;continue;}
            var ridge=ridgeAxisIndex==0?Vector3.Right:Vector3.Back;
            var basis=new Basis(ridge,Vector3.Up,ridge.Cross(Vector3.Up));
            var centre=bb.GetCenter();
            const float valH=.12f;
            var bottom=bb.Position.Y-valH+.01f;
            Vector3 P(float along,float y){var p=centre;p[ridgeAxisIndex]=centre[ridgeAxisIndex]+along;p.Y=y;return p;}
            Put(new(length,valH,boardT),basis,P(0f,bottom+valH*.5f));
            for(var i=0;;i++)
            {
                var a=-length*.5f+.10f+i*pitch;
                if(a>length*.5f-.10f)break;
                var h=i%2==0?.09f:.05f;
                Put(new(toothW,h,toothT),basis,P(a,bottom+.01f-h*.5f));
            }
        }
        return pieces;
    }

    /// <summary>World centre of the dwelling's own visible envelope. Used only to
    /// decide which side of a pane the street is on.</summary>
    private static Vector3 EnvelopeCentre(MeshInstance3D[] source)
    {
        Aabb? box = null;
        foreach (var m in source)
        {
            var name = m.Name.ToString();
            if (name.Contains("Glass", StringComparison.Ordinal) || name.Contains("Snow", StringComparison.Ordinal))
                continue;
            var b = m.GlobalTransform * m.GetAabb();
            box = box is { } merged ? merged.Merge(b) : b;
        }
        return box is { } measured ? measured.GetCenter() : Vector3.Zero;
    }

    private static (float Min, float Max) Span(MeshInstance3D member, Vector3 axis)
    {
        var min = float.MaxValue; var max = float.MinValue;
        var b = member.GetAabb();
        var pose = member.GlobalTransform;
        for (var i = 0; i < 8; i++)
        {
            var d = axis.Dot(pose * b.GetEndpoint(i));
            if (d < min) min = d;
            if (d > max) max = d;
        }
        return (min, max);
    }

    /// <summary>Measures one authored pane. The thin axis of the pane's own box is
    /// its normal; the outward sign comes from the dwelling envelope, so an
    /// imported axis convention can never bury the joinery inside the wall (the
    /// defect this card exists for).</summary>
    private static bool TryMeasureWindowFace(MeshInstance3D pane, MeshInstance3D[] source, Vector3 envelope,
        out WindowFace face)
    {
        face = default;
        var box = pane.Mesh!.GetAabb();
        var centre = pane.GlobalTransform * box.GetCenter();
        var scale = pane.GlobalBasis.Scale;
        var size = new[]
        {
            Math.Abs(box.Size.X * scale.X), Math.Abs(box.Size.Y * scale.Y), Math.Abs(box.Size.Z * scale.Z)
        };
        var thin = 0;
        if (size[1] < size[thin]) thin = 1;
        if (size[2] < size[thin]) thin = 2;
        var other = new[] { 0, 1, 2 }.Where(i => i != thin).ToArray();
        var width = Math.Min(size[other[0]], size[other[1]]);
        var height = Math.Max(size[other[0]], size[other[1]]);
        if (width < .1f || height < .1f || !centre.IsFinite()) return false;
        var local = new[] { pane.GlobalBasis.X, pane.GlobalBasis.Y, pane.GlobalBasis.Z };
        if (local[thin].LengthSquared() < 1e-12f) return false;
        var normal = local[thin].Normalized();
        var outward = normal.Dot(centre - envelope) >= 0 ? normal : -normal;
        var right = Vector3.Up.Cross(outward);
        if (right.LengthSquared() < 1e-8f) return false;
        right = right.Normalized();
        // The visible facade plane: the frontmost wall or hewn-course member that
        // actually stands behind this opening, measured from the glass centre.
        var plant = float.MinValue; var found = false;
        foreach (var m in source)
        {
            if (ReferenceEquals(m, pane)) continue;
            var name = m.Name.ToString();
            if (!WallFaceParts.Any(part => name.Contains(part, StringComparison.Ordinal))) continue;
            if (WallFaceReject.Any(part => name.Contains(part, StringComparison.Ordinal))) continue;
            var (rMin, rMax) = Span(m, right); var (yMin, yMax) = Span(m, Vector3.Up);
            if (rMin > centre.Dot(right) - width * .5f || rMax < centre.Dot(right) + width * .5f) continue;
            if (yMin > centre.Y - height * .5f || yMax < centre.Y + height * .5f) continue;
            var d = Span(m, outward).Max - outward.Dot(centre);
            if (d <= .001f || d > .6f) continue;
            if (d > plant) { plant = d; found = true; }
        }
        if (!found) plant = 0f;
        // Does the kit already carry a casing on this opening? Then the runtime
        // paints it and adds only the crown layer, planted on the casing's own
        // front face (VIS-018: no second frame inside one reveal).
        var stem = pane.Name.ToString();
        var cut = stem.IndexOf("_Glass", StringComparison.Ordinal);
        if (cut > 0) stem = stem[..cut];
        var jamb = false; var rail = false; var frame = float.MinValue;
        foreach (var m in source)
        {
            var name = m.Name.ToString();
            if (!name.StartsWith(stem + "_", StringComparison.Ordinal)) continue;
            if (CasingJamb.Any(part => name.Contains(part, StringComparison.Ordinal))) jamb = true;
            else if (CasingRail.Any(part => name.Contains(part, StringComparison.Ordinal))) rail = true;
            else continue;
            var d = Span(m, outward).Max - outward.Dot(centre);
            if (d > frame) frame = d;
        }
        var casing = jamb && rail && frame > plant;
        if (casing) plant = frame;
        face = new WindowFace(centre, outward, right, width, height, plant, casing);
        return true;
    }

    /// <summary>The household's own crown and, where the kit has no casing, the
    /// full frame. Every member is bedded TrimBedMeters into the plane it stands
    /// on, so it is nailed to the facade instead of hovering in front of it.</summary>
    private static void Surround(WindowFace face, int style, string paint,
        Action<string, Vector3, Transform3D> box)
    {
        var mat = paint + "|wood_painted_trim"; var ivory = "dfdcc5|wood_painted_trim";
        var width = face.Width; var height = face.Height;
        var frame = new Basis(face.Right, Vector3.Up, face.Outward);
        void Part(string material, Vector3 size, float alongRight, float up, float layer, float roll = 0f)
        {
            var basis = roll == 0f ? frame : new Basis(face.Outward, roll) * frame;
            var origin = face.Centre + face.Right * alongRight + Vector3.Up * up
                + face.Outward * (face.Plant + layer + size.Z * .5f - TrimBedMeters);
            // Box owns dimensions; pass this member's orientation without pre-scaling it.
            box(material, size, new Transform3D(basis, origin));
        }
        if (!face.Casing)
        {
            foreach (var sign in new[] { -1f, 1f })
            {
                Part(mat, new(.105f, height + .28f, .06f), sign * (width * .5f + .075f), 0f, 0f);
                Part(ivory, new(.032f, height + .22f, .032f), sign * (width * .5f + .025f), 0f, .06f);
            }
            Part(mat, new(width + .36f, .10f, .06f), 0f, height * .5f + .09f, 0f);
            Part(ivory, new(width + .28f, .08f, .17f), 0f, -height * .5f - .09f, 0f);
        }
        // Crown board (карниз) and its fretwork: on an authored casing this is the
        // only layer added, and it stands on the casing's own front face.
        var crownBase = face.Casing ? 0f : .06f;
        Part(ivory, new(width + .46f, .05f, .105f), 0f, height * .5f + .18f, crownBase);
        var count = style == 3 ? 3 : 5;
        for (var k = 0; k < count; k++)
        {
            var x = (k - (count - 1) * .5f) * .145f;
            Part(ivory, new(.065f, .065f, .026f), x, height * .5f + .27f, crownBase + .105f, Mathf.Pi / 4);
            if (style == 0 || style == 4)
                foreach (var sign in new[] { -1f, 1f })
                    Part(mat, new(.025f, .105f, .025f), x + sign * .034f, height * .5f + .33f,
                        crownBase + .105f, sign * .40f);
        }
    }

    // All residential panes, including side/rear windows; never one material per house.
    internal static void FitOutbuilding(Node3D owner, string id)
    {
        if (owner.HasNode("WorkingJoinery")) return;
        for(var node=owner.GetParent();node!=null;node=node.GetParent())
        {
            if(node.HasNode("YardJoinery")) return;
            if(node.Name=="Visual") break;
        }
        var panels = owner.GetChildren().OfType<MeshInstance3D>().Where(m => m.Visible && m.Mesh != null)
            .ToDictionary(m => m.Name.ToString(), m => m.Transform * m.GetAabb(), StringComparer.Ordinal);
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        void Board(Vector3 centre, Vector3 size)
        {
            var basis = Basis.FromScale(size);
            AppendChamferedBox(tool, new Transform3D(basis, centre), TrimEdgeChamfer);
        }
        void Brace(Vector3 a, Vector3 b, float thickness)
        {
            var d = b - a;
            var direction = d.Normalized();
            var across = Mathf.Abs(direction.Z) > .01f ? Vector3.Right : Vector3.Back;
            var basis = new Basis(direction * d.Length(), across.Cross(direction) * thickness, across * .054f);
            AppendChamferedBox(tool, new Transform3D(basis, (a + b) * .5f), TrimEdgeChamfer);
        }
        if (panels.TryGetValue("VariantB_Banya_EntryRoof_LOD0", out var hood)
            && panels.TryGetValue("VariantB_Banya_Wall_LOD0", out var banya))
        {
            // Two triangular wall brackets appear where the overhanging
            // canopy bears. Its low edge alone cannot support itself.
            var back = banya.End.Z - .015f;
            var front = hood.End.Z - .07f;
            var height = hood.Position.Y - .012f;
            Board(new(hood.GetCenter().X, height, front), new(hood.Size.X - .05f, .069f, .072f));
            foreach (var x in new[] { hood.Position.X + .095f, hood.End.X - .095f })
            {
                Board(new(x, height - .065f, back + .035f), new(.08f, .57f, .085f));
                Brace(new(x, height - .285f, back + .045f), new(x, height, front), .064f);
                Brace(new(x, hood.End.Y - .065f, back), new(x, height, front), .067f);
            }
        }
        else
        {
            var shed = panels.TryGetValue("VariantA_Shed_Door_Panel_LOD0", out var door);
            if (!shed && !panels.TryGetValue("VariantC_Utility_Door_LOD0", out door)) return;
            var z = door.End.Z;
            if (shed && panels.TryGetValue("VariantA_Shed_Door_Plank_01_LOD0", out var batten)) z = batten.End.Z;
            var left = door.Position.X + .075f;
            var right = door.End.X - .075f;
            var low = door.Position.Y + .27f;
            var high = door.End.Y - .27f;
            foreach (var y in new[] { low, high })
                Board(new(door.GetCenter().X, y, z + .018f), new(door.Size.X - .085f, .11f, .046f));
            Brace(new(left, low + .037f, z + .022f), new(right, high - .037f, z + .022f), .084f);
            if (!shed && panels.TryGetValue("VariantC_Utility_Post_00_LOD0", out var first)
                && panels.TryGetValue("VariantC_Utility_Post_01_LOD0", out var last)
                && panels.TryGetValue("VariantC_Utility_Roof_LOD0", out var roof))
            {
                var baseY = Math.Min(first.End.Y, last.End.Y) - .012f;
                var h = Math.Max(.10f, roof.Position.Y - baseY + .012f);
                Board(new((first.Position.X + last.End.X) * .5f, baseY + h * .5f, first.GetCenter().Z),
                    new(last.End.X - first.Position.X + .15f, h, first.Size.Z));
            }
        }
        tool.Index();
        var paint = (StableHash(id) % 3) switch { 0 => "80674b", 1 => "776754", _ => "88785c" };
        var joinery = new MeshInstance3D
        {
            Name = "WorkingJoinery", Mesh = tool.Commit(),
            MaterialOverride = PainterlyMaterialLibrary.ForColor(paint, "wood_facade"),
            VisibilityRangeEnd = 48f, VisibilityRangeEndMargin = 4f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        joinery.SetMeta("presentationOnly", true);
        owner.AddChild(joinery);
    }

    // All residential panes, including side/rear windows; never one material per house.
    public static void LightOccupiedWindows(Node3D dwelling, string stableId)
    {
        var panes = dwelling.FindChildren("*Window*_Glass*", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().Where(pane => pane.Mesh is not null);
        LightPanes(panes, stableId);
    }

    private static void LightPanes(IEnumerable<MeshInstance3D> panes, string stableId)
    {
        var glass = VillageWindowMaterials.For(stableId);
        foreach (var pane in panes)
        {
            pane.MaterialOverride = glass;
            pane.SetMeta("occupiedWindow", true);
            pane.SetMeta("lightingRole", "occupied residential window; surface glow without added lights");
        }
    }
}
