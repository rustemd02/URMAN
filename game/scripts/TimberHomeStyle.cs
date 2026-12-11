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
        var normals = t.Basis.Inverse().Transposed();
        foreach (var (n,u,v) in new[] {
            (Vector3.Right,Vector3.Back,Vector3.Up),(Vector3.Left,Vector3.Forward,Vector3.Up),
            (Vector3.Up,Vector3.Right,Vector3.Back),(Vector3.Down,Vector3.Right,Vector3.Forward),
            (Vector3.Back,Vector3.Left,Vector3.Up),(Vector3.Forward,Vector3.Right,Vector3.Up) })
        {
            var normal = (normals * n).Normalized();
            var width = (t.Basis*u).Length(); var height = (t.Basis*v).Length();
            void V(float x,float y)
            {
                s.SetNormal(normal);
                s.SetUV(new Vector2(x*width,y*height));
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
        float Width, float Height, float Plant, bool Casing, float RailTop = 0, float RailWidth = 0);

    private static readonly string[] WallFaceParts = ["_Wall_", "_Log", "GableLog"];
    private static readonly string[] WallFaceReject = ["Glass", "Recess", "Jamb", "Rail", "Mullion",
        "Sill", "Kokoshnik", "Towel", "Roof", "Snow", "Gutter", "Rafter", "Downpipe", "Door",
        "Podzor", "Prichelina"];
    private static readonly string[] LiftedRoofParts = ["Roof", "BoardedGable", "Verge", "Eave", "Gutter",
        "Chimney", "Ridge", "RafterTail", "StoveFlueFlashing"];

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

    // Research 04, H01–H05: repair history is legible in the joinery and the
    // building envelope. Palette follows the street, replacement work the owner.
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

    // The exported roof sheets span the full building, but the ridge, gutters
    // and both fasciae are short authoring samples. Fit each to the *actual*
    // roof before the contact pass. The PBR presentation reuses these poses.
    private static void FitRoof(Node3D dwelling, MeshInstance3D[] source, HouseFinish finish)
    {
        var roof = source.FirstOrDefault(m => m.Name.ToString().EndsWith("_Dwelling_Roof_LOD0", StringComparison.Ordinal));
        if (roof is null) return;
        var inv = dwelling.GlobalTransform.AffineInverse();
        var span = inv * roof.GlobalTransform * roof.GetAabb();
        if (span.Size.Z < 2) return;
        foreach (var piece in source)
        {
            var name = piece.Name.ToString();
            if (name.EndsWith("_Dwelling_Roof_LOD0", StringComparison.Ordinal) ||
                name.EndsWith("_SeniRoof_LOD0", StringComparison.Ordinal))
            {
                // Both slopes and the underside are different slots. Tint the
                // exposed metal only, retaining the dark timber soffit.
                for (var slot = 0; slot < piece.Mesh!.GetSurfaceCount(); slot++)
                    if (piece.Mesh.SurfaceGetMaterial(slot)?.ResourceName == "URMAN_Roof_WetSlate")
                    {
                        piece.SetSurfaceOverrideMaterial(slot, PainterlyMaterialLibrary.ForColor(finish.Iron, "roof_metal"));
                        piece.SetMeta("householdRoofFinish", finish.Iron);
                    }
            }
            if (finish.Plaster && name.EndsWith("_Wall_LOD0", StringComparison.Ordinal)
                && piece.Mesh!.SurfaceGetMaterial(0)?.ResourceName == "URMAN_Plaster_Ochre")
                piece.MaterialOverride = PainterlyMaterialLibrary.ForColor(finish.Wall, "plaster");
            if (name.Contains("BoardedGable", StringComparison.Ordinal))
                piece.MaterialOverride = PainterlyMaterialLibrary.ForColor(finish.Wall, "wood_fence_vertical");
            var fascia = name.Contains("_Eave_", StringComparison.Ordinal);
            var ridge = name.Contains("_RidgeBeam_", StringComparison.Ordinal);
            var gutter = name.Contains("_Gutter_", StringComparison.Ordinal);
            if (!fascia && !ridge && !gutter) continue;
            var bounds = inv * piece.GlobalTransform * piece.GetAabb();
            if (bounds.Size.Z < .05f || bounds.Size.Z >= span.Size.Z * .95f) continue;
            var pose = inv * piece.GlobalTransform;
            if (Mathf.Abs(pose.Basis.Z.Normalized().Z) < .999f) continue;
            var length = span.Size.Z - (gutter ? .06f : 0f);
            pose.Basis.Z *= length / bounds.Size.Z;
            pose.Origin.Z += span.GetCenter().Z - (pose * piece.GetAabb()).GetCenter().Z;
            piece.GlobalTransform = dwelling.GlobalTransform * pose;
            piece.MaterialOverride = fascia
                ? PainterlyMaterialLibrary.ForColor(finish.Fascia, "wood_painted_trim")
                : PainterlyMaterialLibrary.ForColor(gutter ? "686961" : finish.Iron, "roof_metal");
        }
    }

    public static void DressParcel(Node3D visual, string stableId, bool allowAddedStorey = true, string? street = null)
    {
        var seed = StableHash(stableId);
        var variant = (int)(seed % 5);
        foreach (var dwelling in visual.FindChildren("*_Dwelling", nameof(Node3D), true, false).OfType<Node3D>())
        {
            if(dwelling.GetNodeOrNull<Node3D>("TatarCarpentry")?.HasMeta("householdStyle") == true)continue;
            var source=dwelling.FindChildren("*",nameof(MeshInstance3D),true,false).OfType<MeshInstance3D>()
                .Where(m=>m.Mesh is not null&&m.IsVisibleInTree()).ToArray();
            if(source.Length==0)continue;
            var finish = FinishFor(street, dwelling.Name.ToString(), seed);
            var paint = finish.Trim;
            dwelling.SetMeta("householdWallFinish", finish.Wall);
            FitRoof(dwelling, source, finish);
            var root=new Node3D {Name="TatarCarpentry"};dwelling.AddChild(root);
            // Work in world metres, so narrowly scaled parcels keep full-size joinery.
            root.GlobalBasis=dwelling.GlobalBasis.Orthonormalized();
            var batches = new Dictionary<(string Material, bool Detail), List<Transform3D>>();
            var toRoot = root.GlobalTransform.AffineInverse();
            var detail = true;
            void Box(string material,Vector3 size,Transform3D global)
            {
                if(!batches.TryGetValue((material,detail),out var pieces))batches[(material,detail)]=pieces=[];
                // The declared metric size is applied here exactly once. Callers pass
                // orientation and position only; the baker consumes these basis lengths.
                pieces.Add(toRoot*global*new Transform3D(Basis.Identity.Scaled(size),Vector3.Zero));
            }
            // Index the authored envelope and frames once. Looking for four
            // members in every mesh of every house for each pane was quadratic.
            var windows = new List<MeshInstance3D>();
            var faces = new List<MeshInstance3D>();
            var casings = new Dictionary<string, List<(MeshInstance3D Member, bool Rail)>>(StringComparer.Ordinal);
            var trim = PainterlyMaterialLibrary.ForColor(paint, "wood_painted_trim");
            foreach (var piece in source)
            {
                var name = piece.Name.ToString();
                if (WallFaceParts.Any(part => name.Contains(part, StringComparison.Ordinal))
                    && !WallFaceReject.Any(part => name.Contains(part, StringComparison.Ordinal))) faces.Add(piece);
                if (name.Contains("_Window", StringComparison.Ordinal) && name.Contains("_Glass", StringComparison.Ordinal))
                    windows.Add(piece);
                var rail = name.IndexOf("_Rail", StringComparison.Ordinal);
                var cut = rail >= 0 ? rail : name.IndexOf("_Jamb", StringComparison.Ordinal);
                if (cut > 0 && name.Contains("_Window", StringComparison.Ordinal))
                {
                    var stem = name[..cut];
                    if (!casings.TryGetValue(stem, out var parts)) casings.Add(stem, parts = []);
                    parts.Add((piece, rail >= 0));
                }
                if (cut > 0 || name.Contains("_Verge", StringComparison.Ordinal) || name.Contains("_Mullion", StringComparison.Ordinal))
                    piece.MaterialOverride = trim;
            }
            // VIS-018: the facade plane is measured per dwelling from the wall and
            // hewn-course members, never guessed from the glass plane. Every pane
            // then knows how far in front of the glass the visible wall face is.
            var envelope=EnvelopeCentre(source);
            var measured=0; var duplicated=0;
            foreach(var pane in windows)
            {
                var name = pane.Name.ToString();
                casings.TryGetValue(name[..name.IndexOf("_Glass", StringComparison.Ordinal)], out var casing);
                if (!TryMeasureWindowFace(pane, faces, casing, envelope, out var face)) continue;
                if (face.Casing) duplicated++;
                var front = name.Contains("_Street_Window", StringComparison.Ordinal);
                detail = face.Casing;
                Surround(face, finish, front, Box);
                measured++;
            }
            detail = false;
            LightPanes(windows, stableId);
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
                        &&LiftedRoofParts.Any(m.Name.ToString().Contains)))
                        roof.GlobalPosition+=Vector3.Up*added;
                    var w=bounds.Size.X;var d=bounds.Size.Z;var y=bounds.End.Y;
                    var centre=bounds.GetCenter();
                    const float wallThickness = .18f, openingWidth = .86f, openingHeight = 1.15f;
                    const float windowY = 1.15f;
                    var front = bounds.End.Z;
                    var facade = paint + "|wood_facade";
                    void UpperBox(string material, Vector3 size, Vector3 at) =>
                        Box(material, size, root.GlobalTransform * new Transform3D(Basis.Identity, at));
                    // A joined shell with actual front openings. The former solid
                    // box put three glass cards on an unbroken wall, so no reveal
                    // or mullion could make a believable shadow in the window.
                    UpperBox(facade, new(w, added, wallThickness), new(centre.X, y + added*.5f, bounds.Position.Z + wallThickness*.5f));
                    foreach (var side in new[] { -1f, 1f })
                        UpperBox(facade, new(wallThickness, added, d - wallThickness*2),
                            new(centre.X + side*(w-wallThickness)*.5f, y+added*.5f, centre.Z));
                    var sill = windowY - openingHeight*.5f;
                    var head = windowY + openingHeight*.5f;
                    UpperBox(facade, new(w,sill,wallThickness),new(centre.X,y+sill*.5f,front-wallThickness*.5f));
                    UpperBox(facade, new(w,added-head,wallThickness),new(centre.X,y+(head+added)*.5f,front-wallThickness*.5f));
                    UpperBox("675440|wood",new(w,.10f,d),new(centre.X,y+.05f,centre.Z));
                    UpperBox("675440|wood",new(w,.10f,d),new(centre.X,y+added-.05f,centre.Z));
                    Box("dfdcc5|wood_painted_trim",new(w+.05f,.12f,d+.05f),root.GlobalTransform*new Transform3D(Basis.Identity,new(centre.X,y+.08f,centre.Z)));
                    var cursor = bounds.Position.X;
                    foreach(var x in new[]{-.28f,0f,.28f})
                    {
                        var windowX = centre.X + x*w;
                        var left = windowX-openingWidth*.5f;
                        UpperBox(facade,new(left-cursor,openingHeight,wallThickness),new((cursor+left)*.5f,y+windowY,front-wallThickness*.5f));
                        cursor=windowX+openingWidth*.5f;
                        var at=root.GlobalTransform*new Transform3D(Basis.Identity,new(windowX,y+windowY,front-AddedStoreyBedPlane));
                        Box("536f74|glass",new(openingWidth,openingHeight,.012f),at);
                        UpperBox(paint+"|wood_painted_trim",new(.04f,openingHeight,.035f),new(windowX,y+windowY,front-.08f));
                        UpperBox(paint+"|wood_painted_trim",new(openingWidth,.035f,.035f),new(windowX,y+windowY+.24f,front-.08f));
                        Surround(new WindowFace(at.Origin, root.GlobalBasis*Vector3.Back, root.GlobalBasis*Vector3.Right,
                            openingWidth, openingHeight, AddedStoreyBedPlane, Casing: false), finish, true, Box);
                    }
                    UpperBox(facade,new(bounds.End.X-cursor,openingHeight,wallThickness),
                        new((cursor+bounds.End.X)*.5f,y+windowY,front-wallThickness*.5f));
                    root.SetMeta("addedStoreyMetres",added);
                }
            }
            detail = true;
            var carved = CarveEdgeLace(root, source, envelope, finish, Box, out var laceSkipped);
            root.SetMeta("edgeLacePieces", carved);
            root.SetMeta("edgeLaceSkipped", laceSkipped);
            foreach (var (key, pieces) in batches)
            {
                using var s = new SurfaceTool();
                s.Begin(Mesh.PrimitiveType.Triangles);
                foreach (var t in pieces)
                {
                    if (key.Detail && t.Basis.Scale.LengthSquared() < .16f * .16f)
                        AppendMetricBox(s, t);
                    else
                        AppendChamferedBox(s, t, TrimEdgeChamfer);
                }
                s.Index();
                var bits = key.Material.Split('|');
                var mesh = new MeshInstance3D
                {
                    Name = (key.Detail ? "CarvedTimber_" : "UpperFloor_") + bits[0] + "_" + bits[1],
                    Mesh = s.Commit(),
                    MaterialOverride = bits[1] == "glass" ? VillageWindowMaterials.For(stableId) :
                        PainterlyMaterialLibrary.ForColor(bits[0], bits[1])
                };
                if (bits[1] == "glass") mesh.SetMeta("occupiedWindow", true);
                if (key.Detail)
                {
                    mesh.SetMeta("exteriorJoineryDetail", true);
                    mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                    mesh.VisibilityRangeEnd = 55f;
                    mesh.VisibilityRangeEndMargin = 4f;
                }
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
        // A verge is an oriented beam in the kit. Its long axis and
        // cross-section already exist in local space, including on mirrored
        // gables. Avoid extracting and fitting the triangle soup per parcel.
        var box = m.GetAabb();
        var pose = inv * m.GlobalTransform;
        var bounds = pose * box;
        var normal = bounds.Size.X < bounds.Size.Z ? 0 : 2;
        var span = 2 - normal;
        if (bounds.Size[span] < 1f || bounds.Size.Y < .2f) return null;
        var axis = pose.Basis.X * box.Size.X;
        var y = pose.Basis.Y * box.Size.Y;
        var z = pose.Basis.Z * box.Size.Z;
        if (y.LengthSquared() > axis.LengthSquared()) axis = y;
        if (z.LengthSquared() > axis.LengthSquared()) axis = z;
        var half = new Vector2(axis[span], axis.Y) * .5f;
        if (half.X < 0f) half = -half;
        if (!half.IsFinite() || half.LengthSquared() < .25f) return null;
        var d = half.Normalized();
        if (Mathf.Abs(d.Y) is < .05f or > .95f) return null;
        var cross = Vector3.Up * d.X;
        cross[span] = -d.Y;
        var hw = ProjectedRadius(box.Size, pose.Basis, cross);
        var centre = pose * box.GetCenter();
        var point = new Vector2(centre[span], centre.Y);
        var name = m.Name.ToString();
        var cut = name.IndexOf("_Verge", StringComparison.Ordinal);
        return new VergeLine { Stem = cut > 0 ? name[..cut] : name, Normal = normal, Span = span,
            N = centre[normal], Thick = bounds.Size[normal], MeanS = point.X, Hw = hw,
            EndA = point - half, EndB = point + half };
    }

    // A fitted drip board belongs to every roof. A few well-kept older timber
    // houses retain a pierced verge on the street face only (research 04, H01).
    private static int CarveEdgeLace(Node3D root, MeshInstance3D[] source, Vector3 envelopeWorld,
        HouseFinish finish, Action<string, Vector3, Transform3D> box, out int skipped)
    {
        var pieces = 0;
        skipped = 0;
        var mat = finish.Fascia + "|wood_painted_trim";
        var inv=root.GlobalTransform.AffineInverse();
        var env=inv*envelopeWorld;
        void Put(Vector3 size,Basis basis,Vector3 at){box(mat,size,root.GlobalTransform*new Transform3D(basis,at));pieces++;}
        var boardW = finish.Repaired ? .105f : .155f;
        const float boardT=.03f,toothT=.034f,toothW=.05f,pitch=.155f;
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
            var carved = finish.Fretwork && lo.Stem.EndsWith("_Front", StringComparison.Ordinal);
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
                if (!carved) continue;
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
                for(var i=0;carved;i++)
                {
                    var x=lowA.X+.12f+i*pitch;
                    if(x>lowB.X-.12f)break;
                    var h=i%2==0?.09f:.05f;
                    Put(new(toothW,h,toothT),plumb,At(x,top-friezeH+.01f-h*.5f,-.02f));
                }
            }
            if (carved)
            {
                Put(new(.08f,.24f,.06f),plumb,At(apex.X,apex.Y+.10f));
                Put(new(.10f,.10f,.05f),diamond,At(apex.X,apex.Y+.25f));
            }
            // Vent belongs to the gable boards, not to the projecting verge.
            // A recessed dark backing sits between real overlapping slats.
            var gableBoard = source.FirstOrDefault(m =>
                m.Name.ToString().StartsWith(lo.Stem + "_BoardedGable_", StringComparison.Ordinal));
            if (gableBoard is null) continue;
            var bounds = inv * gableBoard.GlobalTransform * gableBoard.GetAabb();
            if (bounds.Size.Y < .94f || bounds.Size[lo.Span] < 2f) continue;
            var basePlane = outward > 0 ? bounds.End[lo.Normal] : bounds.Position[lo.Normal];
            var centre = bounds.GetCenter();
            var ventWidth = finish.Plaster ? .68f : .47f;
            Vector3 Vent(float x, float y, float projection)
                => spanAxis * (centre[lo.Span] + x) + Vector3.Up * (centre.Y + y)
                    + normAxis * (basePlane + outward * projection);
            box("423c34|wood", new(ventWidth, .40f, .022f),
                root.GlobalTransform * new Transform3D(plumb, Vent(0, 0, .008f)));
            foreach (var side in new[] { -1, 1 })
            {
                Put(new(.055f, .455f, .066f), plumb, Vent(side * ventWidth * .5f, 0, .029f));
                Put(new(ventWidth + .095f, .052f, .096f), plumb, Vent(0, side * .213f, .041f));
            }
            for (var i = 0; i < 5; i++)
                Put(new(ventWidth - .05f, .026f, .085f),
                    new Basis(spanAxis, .52f * outward * normAxis.Dot(plumb.Z)) * plumb,
                    Vent(0, .152f - i * .075f, .056f));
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
            // The kit only has the first two rafter tails. Continue their
            // bearing line to the other gable, keeping the side annex clear.
            var side = Mathf.Sign(centre[across] - env[across]);
            if (side == 0) continue;
            var tail = source.FirstOrDefault(part =>
                part.Name.ToString().Contains("_RafterTail_", StringComparison.Ordinal)
                && part.Name.ToString().EndsWith("_01_LOD0", StringComparison.Ordinal)
                && ((inv * part.GlobalTransform).Origin[across] - env[across]) * side > 0);
            if (tail is null) continue;
            var pose = inv * tail.GlobalTransform;
            var ext = tail.GetAabb().Size;
            var size = new Vector3(ext.X * pose.Basis.X.Length(), ext.Y * pose.Basis.Y.Length(), ext.Z * pose.Basis.Z.Length());
            var start = pose.Origin[ridgeAxisIndex];
            var left = start - bb.Position[ridgeAxisIndex];
            if (left < .65f) continue;
            var spans = Math.Max(1, Mathf.RoundToInt((left - .08f) / .56f));
            for (var i = 1; i <= spans; i++)
            {
                var point = pose.Origin;
                point[ridgeAxisIndex] = start - (left - .08f) * i / spans;
                // The lean-to occupies the right rear. Stop the visible tails
                // where the lower roof meets the main wall.
                if (side > 0 && point[ridgeAxisIndex] < centre[ridgeAxisIndex]) continue;
                Put(size, pose.Basis.Orthonormalized(), point);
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

    // Project the oriented box directly. A world AABB expands diagonally
    // placed dwellings twice and previously put their casings out in the air.
    private static (float Min, float Max) Span(MeshInstance3D piece, Vector3 axis)
    {
        var box = piece.GetAabb();
        var pose = piece.GlobalTransform;
        var centre = axis.Dot(pose * box.GetCenter());
        var extent = ProjectedRadius(box.Size, pose.Basis, axis);
        return (centre - extent, centre + extent);
    }

    private static float ProjectedRadius(Vector3 size, Basis basis, Vector3 axis) =>
        (Mathf.Abs(axis.Dot(basis.X)) * size.X + Mathf.Abs(axis.Dot(basis.Y)) * size.Y
         + Mathf.Abs(axis.Dot(basis.Z)) * size.Z) * .5f;

    /// <summary>Measures one authored pane. The thin axis of the pane's own box is
    /// its normal; the outward sign comes from the dwelling envelope, so an
    /// imported axis convention can never bury the joinery inside the wall (the
    /// defect this card exists for).</summary>
    private static bool TryMeasureWindowFace(MeshInstance3D pane, List<MeshInstance3D> walls,
        List<(MeshInstance3D Member, bool Rail)>? casingMembers, Vector3 envelope, out WindowFace face)
    {
        face = default;
        var box = pane.Mesh!.GetAabb();
        var centre = pane.GlobalTransform * box.GetCenter();
        var basis = pane.GlobalBasis;
        var size = new Vector3(box.Size.X * basis.X.Length(), box.Size.Y * basis.Y.Length(), box.Size.Z * basis.Z.Length());
        var thin = size.X < size.Y ? 0 : 1;
        if (size.Z < size[thin]) thin = 2;
        var a = size[(thin + 1) % 3];
        var b = size[(thin + 2) % 3];
        var width = Math.Min(a, b);
        var height = Math.Max(a, b);
        if (width < .1f || height < .1f || !centre.IsFinite()) return false;
        var axis = thin == 0 ? basis.X : thin == 1 ? basis.Y : basis.Z;
        if (axis.LengthSquared() < 1e-12f) return false;
        var normal = axis.Normalized();
        var outward = normal.Dot(centre - envelope) >= 0 ? normal : -normal;
        var right = Vector3.Up.Cross(outward);
        if (right.LengthSquared() < 1e-8f) return false;
        right = right.Normalized();
        // The visible facade plane: the frontmost wall or hewn-course member that
        // actually stands behind this opening, measured from the glass centre.
        var plant = 0f;
        foreach (var m in walls)
        {
            var (rMin, rMax) = Span(m, right); var (yMin, yMax) = Span(m, Vector3.Up);
            if (rMin > centre.Dot(right) - width * .5f || rMax < centre.Dot(right) + width * .5f) continue;
            if (yMin > centre.Y - height * .5f || yMax < centre.Y + height * .5f) continue;
            var d = Span(m, outward).Max - outward.Dot(centre);
            if (d <= .001f || d > .6f) continue;
            plant = Math.Max(plant, d);
        }
        // Does the kit already carry a casing on this opening? Then the runtime
        // paints it and adds only the crown layer, planted on the casing's own
        // front face (VIS-018: no second frame inside one reveal).
        var jamb = false; var rail = false; var frame = float.MinValue;
        var top = 0f; var railWidth = 0f;
        if (casingMembers is not null)
        foreach (var (m, isRail) in casingMembers)
        {
            if (!isRail) jamb = true;
            else
            {
                rail = true;
                var ends = Span(m, right);
                railWidth = Math.Max(railWidth, ends.Max - ends.Min);
                top = Math.Max(top, Span(m, Vector3.Up).Max - centre.Y);
            }
            var d = Span(m, outward).Max - outward.Dot(centre);
            if (d > frame) frame = d;
        }
        var casing = jamb && rail && frame > plant;
        if (casing) plant = frame;
        face = new WindowFace(centre, outward, right, width, height, plant, casing, top, railWidth);
        return true;
    }

    /// <summary>The household's own crown and, where the kit has no casing, the
    /// full frame. Every member is bedded TrimBedMeters into the plane it stands
    /// on, so it is nailed to the facade instead of hovering in front of it.</summary>
    private static void Surround(WindowFace face, HouseFinish finish, bool street,
        Action<string, Vector3, Transform3D> box)
    {
        var mat = finish.Trim + "|wood_painted_trim";
        var ivory = "dfdcc5|wood_painted_trim";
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
        // A weather cap overlaps the actual top rail in both axes. The
        // backing strip and the brackets below it give the cap a bearing.
        var top = face.Casing ? face.RailTop : height * .5f + .14f;
        var reach = face.Casing ? face.RailWidth : width + .36f;
        var layer = face.Casing ? 0f : .055f;
        var projection = street ? .13f : .082f;
        Part(finish.Repaired ? ivory : mat, new(reach + .08f, .046f, projection), 0, top + .016f, layer - .03f);
        if (!street) return;
        foreach (var sign in new[] { -1f, 1f })
        {
            var post = sign * (reach * .5f - .062f);
            Part(ivory, new(.065f, .102f, .073f), post, top - .052f, layer);
        }
        if (finish.Fretwork)
        {
            var count = Math.Max(3, Mathf.FloorToInt((reach - .21f) / .12f));
            for (var k = 0; k < count; k++)
            {
                var x = (k - (count - 1) * .5f) * .12f;
                Part(ivory, new(.054f, .054f, .026f), x, top - .04f, layer, Mathf.Pi / 4f);
            }
        }
        if (VillageSeason.Winter)
            Part("e8edf0|snow_roof", new(reach + .052f, .023f, projection * .93f), 0,
                top + .047f, layer - .026f);
    }

    // Added only after the shed/bathhouse source has supplied its contacts.
    // These are fixed members on the existing leaves, hood and lintel; no
    // extra posts or shapes on the path from the yard to the entry step.
    internal static void FitOutbuilding(Node3D owner, string id)
    {
        if (owner.HasNode("WorkingJoinery")) return;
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
