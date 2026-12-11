using System;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Settlement north is +Z (NorthContinuousWinterRoads), east is +X.
    // Fictional Kara-Urman uses Kazan as a regional proxy, not a claimed real village location.
    // Initial great-circle bearing: atan2(sin Δλ cos φ2,
    // cos φ1 sin φ2 − sin φ1 cos φ2 cos Δλ), Kazan 55.79/49.12 → Kaaba 21.4225/39.8262.
    // MosqueOrientation.cs yaws the whole complex onto this bearing before the
    // interior is built, so this world vector resolves to room-local (0, 0, -1):
    // the mihrab, the minbar, the imam and the carpet rows all share one clean axis.
    internal const float MosqueQiblaBearingDegrees = 195.1725f;
    private Vector3 MosqueLocalQibla => _mosqueRoom!.GlobalBasis.Inverse() *
        new Vector3(Mathf.Sin(Mathf.DegToRad(MosqueQiblaBearingDegrees)), 0,
            Mathf.Cos(Mathf.DegToRad(MosqueQiblaBearingDegrees)));
    private Node3D? _mosqueAdhanAnchor;

    private void BuildMosqueDecoratedCeiling()
    {
        var room = _mosqueRoom!;
        var pale = MosqueFinish("paper", "e5e3d3", 1.8f);
        var oak = MosqueFinish("walnut", "eed2aa", 1.32f);
        var green = HallPaint("385e58");
        var ivory = HallPaint("e6dfc9");
        var gold = HallPaint("d0ab71", .39f);
        var trim = new HallTrim();

        // The hole follows the octagonal shaft, centred over the spiral.
        // Leave the actual 3.74 m soffit and the entire flight intact.
        const float radius = 1.407f;
        float west = MinaretCentre.X - radius;
        float north = MinaretCentre.Z - radius;
        float south = MinaretCentre.Z + radius;
        void Ceiling(string name, float a, float b, float c, float d)
        {
            var field = AddVisualBox(room, name, new(c-a, .12f, d-b),
                new((a+c)*.5f, 3.80f, (b+d)*.5f), "eee9dc", "wood_painted_trim");
            field.MaterialOverride = pale;
        }
        Ceiling("MosqueCeiling", -6.625f, -4.575f, west, 4.575f);
        Ceiling("MosqueVestibuleSouthCeiling", west, south, 5.225f, 4.575f);
        Ceiling("MosqueVestibuleNorthCeiling", west, -4.575f, 5.225f, north);
        var corners = new MosqueBookSurface();
        foreach (float x in new[] { -1f, 1f })
        foreach (float z in new[] { -1f, 1f })
        {
            Vector3 P(float dx, float dz) => MinaretCentre + new Vector3(x*dx, 3.74f, z*dz);
            float diagonal = radius / Mathf.Sqrt(2);
            var corner = P(radius, radius);
            var middle = P(diagonal, diagonal);
            corners.Triangle(corner, P(radius, 0), middle, Vector3.Down);
            corners.Triangle(corner, middle, P(0, radius), Vector3.Down);
        }
        var junction = new ArrayMesh();
        corners.Commit(junction, "ShaftSoffit", pale);
        room.AddChild(new MeshInstance3D { Name = "MosqueCeilingShaftJoint", Mesh = junction });

        // Long, pale boards between timber ribs. Each bay has an inset
        // painted reveal and a narrow bead along the inside edge.
        void Bay(float a, float b, float c, float d)
        {
            var x = (a+c)*.5f; var z = (b+d)*.5f;
            var w = c-a; var length = d-b;
            int boards = Mathf.CeilToInt(w / .19f);
            for (int i = 1; i < boards; i++)
                trim.Add(ivory, new(a + w*i/boards, 3.732f, z), new(.018f,.016f,length));
            void Frame(Material mat, float inset, float depth, float wide)
            {
                foreach (var side in new[] { -1f, 1f })
                {
                    trim.Add(mat, new(x+side*(w*.5f-inset),3.74f-depth*.5f,z),
                        new(wide,depth,length-2*inset+wide));
                    trim.Add(mat, new(x,3.74f-depth*.5f,z+side*(length*.5f-inset)),
                        new(w-2*inset-wide,depth,wide));
                }
            }
            Frame(green,.045f,.055f,.090f);
            Frame(ivory,.111f,.041f,.042f);
            Frame(gold,.143f,.026f,.017f);
        }
        float[] ribs = [-6.49f,-4.47f,-2.23f,-.53f,1.48f,west-.05f];
        float[] joists = [-4.44f,-1.34f,1.30f,4.44f];
        for (int i = 0; i < ribs.Length; i++)
        {
            float x = ribs[i];
            trim.Add(oak,new(x,3.642f,0),new(.115f,.196f,8.98f));
            trim.Add(green,new(x,3.539f,0),new(.139f,.024f,8.98f));
            if (i == 0) continue;
            for (int j = 1; j < joists.Length; j++)
                Bay(ribs[i-1]+.0575f, joists[j-1]+.04f, x-.0575f, joists[j]-.04f);
            foreach (float z in joists)
                trim.Add(oak, new((ribs[i-1]+x)*.5f,3.679f,z), new(x-ribs[i-1]-.115f,.122f,.08f));
        }
        Bay(west+.01f, south+.015f, 5.12f,4.40f);
        Bay(west+.01f, -4.40f, 5.12f,north-.015f);
        trim.Mount(room, "MosqueCeilingJoinery");
        HangHallLights(room);
    }

    private void BuildMosqueWashCorner()
    {
        BuildMosqueWashroom();
    }

    private MeshInstance3D BuildMosquePrayerAndLibrary()
    {
        var room = _mosqueRoom!;
        var qiblaLocal = MosqueLocalQibla.Normalized();
        room.SetMeta("worldTrueNorth", new Vector3(0, 0, 1));
        room.SetMeta("worldEast", Vector3.Right);
        room.SetMeta("qiblaRegionalProxy", "Kazan 55.79N 49.12E; fictional village has no surveyed coordinate");
        room.SetMeta("qiblaBearingDegrees", MosqueQiblaBearingDegrees);
        room.SetMeta("qiblaWorldDirection", (room.GlobalBasis * qiblaLocal).Normalized());
        room.SetMeta("qiblaLocalDirection", qiblaLocal);
        room.SetMeta("carpetRowAxisLocal", qiblaLocal);
        var carpet = BuildMosquePrayerMatField(room);
        var prayer = new Node3D { Name = "MosqueQiblaWall", Position = new(-.7f, 0, -4.14f),
            Rotation = new(0, Mathf.Atan2(-qiblaLocal.X, -qiblaLocal.Z), 0) };
        room.AddChild(prayer);
        prayer.SetMeta("qiblaBearingDegrees", MosqueQiblaBearingDegrees);
        BuildHallNiche(prayer);
        BuildMosqueMinbar(prayer);
        MosquePrintedSign(room, "MosqueQiblaNotice", "Кыйбла", new(1.30f, 2.43f, -4.55f), 0, .48f, "signs-main", 2);
        MosquePrintedSign(room, "MosqueLibrarySign", "Китапханә\nБиблиотека", new(-5.40f, 2.08f, 4.54f), 180, .75f, "signs-main", 3);
        BuildMosqueLibraryCase(room, "Mosque", new(-5.40f, 0, 4.23f), 1.60f);
        FacilityBench(room, "MosqueReadingBench", new(-5.40f, 0, 3.58f), 1.35f, 0);
        FacilityLamp(room, "MosqueLibraryLamp", new(-5.1f, 3.24f, 2.5f), "ffdfad", .72f, 3.8f);
        BuildMosqueDonationBox();
        room.SetMeta("libraryClearSizeMetres", new Vector2(3.14f, 3.70f));
        room.SetMeta("hallClearHeightMetres", 3.74f);
        return carpet;
    }

    private void BuildMosqueMinbar(Node3D prayer)
    {
        // Keep a gap beside the wider moulded pilaster. The three treads
        // and the lectern stay to the same side of the prayer axis.
        var minbar = new Node3D { Name = "MosqueMinbar", Position = new(1.30f, 0, .10f) };
        prayer.AddChild(minbar);
        for (var i = 0; i < 3; i++)
        {
            var top = .16f * (i + 1);
            MosqueWood(minbar, "MinbarTread" + i, new(.76f, top, .29f), new(0, top * .5f, .88f - i * .29f), true);
            MosqueWood(minbar, "MinbarNosing" + i, new(.77f, .027f, .026f), new(0, top - .014f, 1.034f - i * .29f));
            AddVisualBox(minbar,"MinbarRise"+i,new(.62f,.099f,.012f),new(0,top-.090f,1.028f-i*.29f),
                "39635a","wood_painted_trim");
        }
        MosqueWood(minbar, "MinbarPlatform", new(.80f, .48f, .53f), new(0, .24f, -.11f), true);
        var turned = new MosqueBookSurface();
        var gilding = new MosqueBookSurface();
        foreach (var x in new[] { -.43f, .43f })
        {
            MosqueWood(minbar, "MinbarPost" + x, new(.07f, 1.12f, .07f), new(x, 1.02f, -.28f), true);
            HallTurning(gilding,new(x,1.58f,-.28f),16,(.05f,0),(.05f,.018f),(.032f,.037f),
                (.042f,.057f),(.032f,.081f),(0,.095f));
            HallStrut(turned,new(x,1.54f,-.28f),new(x,.98f,1.00f),.034f);
            MosqueWood(minbar,"MinbarNewel"+x,new(.078f,.99f,.078f),new(x,.495f,1f));
            HallTurning(gilding,new(x,.99f,1),16,(.05f,0),(.05f,.018f),(.034f,.037f),(0,.061f));
            HallStrut(turned,new(x,.48f,.19f),new(x,.16f,1.0f),.046f);
            for (var i = 0; i < 5; i++)
            {
                var z = .05f + i * .19f;
                var top = Mathf.Lerp(1.54f, .98f, (z + .28f) / 1.28f);
                var bottom = .48f - Math.Max(0, z - .19f) * (.32f/.81f);
                var h = top-bottom;
                HallTurning(turned,new(x,bottom,z),12,(.035f,0),(.035f,.09f),(.021f,.11f),
                    (.017f,h*.39f),(.034f,h*.48f),(.034f,h*.53f),(.016f,h*.61f),(.028f,h-.10f),(.028f,h));
                HallTurning(gilding,new(x,bottom,z),12,(.035f,h*.48f),(.037f,h*.5f),(.035f,h*.53f));
            }
            MosqueWood(minbar, "MinbarSidePanel" + x, new(.07f, .48f, .55f), new(x, .24f, -.09f));
        }
        var rails = new ArrayMesh();
        turned.Commit(rails,"Balusters",MosqueFinish("walnut"));
        gilding.Commit(rails,"BrassCaps",HallPaint("d2a761",.58f));
        minbar.AddChild(new MeshInstance3D { Name="MinbarRail", Mesh=rails });
        // A lectern rail, not a chair or throne.
        MosqueWood(minbar, "MinbarReadingRail", new(.79f, .07f, .10f), new(0, 1.53f, -.28f));
    }

    private void BuildMosqueLibraryCase(Node3D parent, string prefix, Vector3 at, float width)
    {
        MosqueWood(parent, prefix + "BookcaseLeft", new(.07f, 1.72f, .39f), at + new Vector3(-width*.5f+.035f,.86f,0), true);
        MosqueWood(parent, prefix + "BookcaseRight", new(.07f, 1.72f, .39f), at + new Vector3(width*.5f-.035f,.86f,0), true);
        MosqueWood(parent, prefix + "BookcaseBack", new(width-.14f,1.60f,.025f), at + new Vector3(0,.85f,.18f));
        for (var shelf = 0; shelf < 4; shelf++)
        {
            var y = .10f + shelf * .49f;
            MosqueWood(parent, prefix + "BookShelf" + shelf, new(width-.12f,.045f,.39f), at + new Vector3(0,y,0), true);
            if (shelf == 3) continue;
            bool hall = prefix == "Mosque";
            var count = hall ? 17 : Mathf.FloorToInt((width - .25f) / .14f);
            string[] cloth = ["d3ae86","9ec1b8","f1d8b8","b48468","e2c697","9cad9d"];
            for (var book = 0; book < count; book++)
            {
                float x = hall ? -.667f + book*.081f + (book>=8 ? .044f : 0f)
                    : -width*.5f+.17f+book*.14f;
                var height = hall ? .254f+((book+2*shelf)%5)*.032f : .28f+book%3*.025f;
                var binding = AddMosqueShelfBook(parent, $"{prefix}Book{book}_{shelf}",
                    new(.058f+(book%2)*.012f,height,.22f),at + new Vector3(x,y+.0225f,-.025f), "405d57");
                MosqueBookFinish(binding, hall ? cloth[(book+3*shelf)%cloth.Length] : book%3==0?"d1bb9d":"ffffff");
            }
        }
        MosqueWood(parent, prefix + "BookcaseCornice", new(width+.06f,.075f,.43f), at+new Vector3(0,1.72f,0));
        if (prefix != "Mosque") return;
        var frames = new HallTrim();
        var wood = MosqueFinish("walnut","f3d9b6",.88f);
        var brass = HallPaint("d2ac70",.62f);
        var glass = MosqueGlazing();
        foreach (float side in new[] { -1f, 1f })
        {
            float x = side*width*.25f;
            var pane = AddVisualBox(parent,"MosqueLibraryGlass"+side,new(width*.5f-.098f,1.423f,.006f),
                at+new Vector3(x,.844f,-.209f),"aac3bb","glass");
            pane.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            pane.MaterialOverride = glass;
            foreach (float edge in new[] {-1f, 1f})
                frames.Add(wood,at+new Vector3(x+edge*(width*.25f-.029f),.845f,-.216f),new(.051f,1.49f,.043f));
            for (int i=0; i<4; i++)
                frames.Add(wood,at+new Vector3(x,.116f+i*.485f,-.216f),new(width*.5f-.10f,.048f,.043f));
            frames.Add(brass,at+new Vector3(side*.031f,.82f,-.252f),new(.018f,.108f,.036f));
            foreach(float y in new[] { .27f,1.40f })
                frames.Add(brass,at+new Vector3(side*(width*.5f-.022f),y,-.239f),new(.032f,.070f,.012f));
        }
        frames.Add(wood,at+new Vector3(0,.046f,-.025f),new(width,.085f,.439f));
        frames.Add(brass,at+new Vector3(0,1.68f,-.217f),new(width+.04f,.011f,.023f));
        frames.Mount(parent,"MosqueBookcaseFrame");
    }

    private void BuildMosqueDonationBox()
    {
        var box = new Node3D { Name = "MosqueDonationBox", Position = new(4.98f,0,1.95f), RotationDegrees = new(0,-90,0) };
        _mosqueRoom!.AddChild(box);
        box.SetMeta("presentationRole", "locked donation box; no theft interaction");
        MosqueWood(box, "DonationPedestal", new(.44f,.74f,.35f), new(0,.37f,0), true);
        MosqueWood(box, "DonationFoot", new(.48f,.06f,.39f), new(0,.03f,0));
        MosqueWood(box, "DonationInsetPanel", new(.32f,.48f,.018f), new(0,.42f,.178f), tint:"dfd0b8");
        MosqueWood(box, "DonationBack", new(.46f,.42f,.04f), new(0,.95f,-.16f), true);
        foreach(var x in new[]{-.22f,.22f})
            MosqueWood(box,"DonationSide"+x,new(.04f,.42f,.32f),new(x,.95f,0),true);
        // Two lid leaves leave a real slot, rather than a painted black stripe.
        foreach(var z in new[]{-.095f,.095f})
            MosqueWood(box,"DonationLid"+z,new(.49f,.04f,.16f),new(0,1.18f,z),true);
        foreach(var x in new[]{-.175f,.175f})
            MosqueWood(box,"DonationSlotEnd"+x,new(.14f,.04f,.03f),new(x,1.18f,0));
        var glass=FacilitySolid(box,"DonationGlass",new(.40f,.36f,.016f),new(0,.96f,.169f),"b5c8c2","glass");
        glass.MaterialOverride=new StandardMaterial3D {Transparency=BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor=new Color(.70f,.81f,.77f,.13f),Roughness=.18f,CullMode=BaseMaterial3D.CullModeEnum.Disabled};
        for(var i=0;i<5;i++) MosquePaper(box,"DonationNote"+i,new(-.075f+i%3*.065f,.746f+i*.004f,-.025f+i%2*.06f),new(.13f,.06f),new(0,i*23,0));
        AddVisualBox(box,"DonationLock",new(.035f,.048f,.025f),new(.18f,1.08f,.19f),"a89970","metal");
        MosquePrintedSign(box,"DonationLabel","Сәдака",new(0,.52f,.199f),0,.28f,"signs-details",0);
    }

    // Later prayer-time owner can resolve this anchored place after any relocation.
    // No invented timetable, synthesized recording or ambient loop is presented as azan.
    internal bool TryGetMosqueAdhanPoint(out Transform3D point)
    {
        point = _mosqueAdhanAnchor?.GlobalTransform ?? Transform3D.Identity;
        return _mosqueAdhanAnchor is not null && IsInstanceValid(_mosqueAdhanAnchor);
    }
}
