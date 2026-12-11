using Godot;
using System;
using System.Collections.Generic;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private const float HallWestEave = -7.81f, HallEastEave = 6.41f, HallEaveDepth = 5.75f;
    private const float HallRidgeY = 6.96f, HallPitch = (HallRidgeY - 4.62f) / HallEaveDepth;
    private const string MosqueCornicePaint = "f2e7cb", MosqueRecessPaint = "295956";
    private const string MosqueIronColour = "254f49";
    private static readonly float OctagonCos = Mathf.Cos(Mathf.Pi / 8);

    // One surface per finish. All coordinates, including the sheet courses,
    // are in the hall (or tower) frame. This also keeps UVs continuous at cuts.
    private sealed class RoofWork : IDisposable
    {
        private readonly SurfaceTool _surface = new();
        public RoofWork() => _surface.Begin(Mesh.PrimitiveType.Triangles);
        public void Dispose() => _surface.Dispose();

        private void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 outside)
        {
            var n = (c-a).Cross(b-a);
            if (n.LengthSquared() < 1e-14f) return;
            if (n.Dot(outside) < 0) { (b,c) = (c,b); n = -n; }
            n = n.Normalized();
            _surface.SetNormal(n);
            void Emit(Vector3 p)
            {
                _surface.SetUV(Mathf.Abs(n.Y) > .66f ? new Vector2(p.X,p.Z)
                    : new Vector2(p.X*n.Z-p.Z*n.X,p.Y));
                _surface.AddVertex(p);
            }
            Emit(a); Emit(b); Emit(c);
        }

        public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outside)
        {
            Triangle(a,b,c,outside);
            Triangle(a,c,d,outside);
        }

        // A closed section swept between two ends. Using the local outside
        // for each face makes the same section work on both mirrored slopes.
        public void Run(Vector3 a, Vector3 b, Vector3 u, Vector3 v, params (float X, float Y)[] section)
        {
            var centre = Vector3.Zero;
            foreach (var p in section) centre += u*p.X + v*p.Y;
            centre /= section.Length;
            for (int i=0; i<section.Length; i++)
            {
                var s = section[i];
                var t = section[(i+1)%section.Length];
                var p = u*s.X+v*s.Y;
                var q = u*t.X+v*t.Y;
                Face(a+p,b+p,b+q,a+q,(p+q)*.5f-centre);
                Triangle(a+centre,a+p,a+q,a-b);
                Triangle(b+centre,b+p,b+q,b-a);
            }
        }

        public void Beam(Vector3 a, Vector3 b, Vector3 halfWidth, Vector3 halfDepth) =>
            Run(a,b,halfWidth,halfDepth,(-1,-1),(1,-1),(1,1),(-1,1));

        // Turn a section (height, corner radius) from the underside upwards.
        // Successive rings share the exact same eight arrises on every level.
        public void Turn(Vector3 origin, int sides, params (float H, float R)[] rings)
        {
            for (var i=0; i<sides; i++)
            {
                var a = RoofRadial(i*Mathf.Tau/sides);
                var b = RoofRadial((i+1)%sides*Mathf.Tau/sides);
                var radial = (a+b).Normalized();
                for (var j=1; j<rings.Length; j++)
                {
                    var (h,r) = rings[j-1]; var (y,s) = rings[j];
                    var p = origin + Vector3.Up*h; var q = origin + Vector3.Up*y;
                    Face(p+a*r,p+b*r,q+b*s,q+a*s,radial*(y-h)+Vector3.Up*(r-s));
                }
            }
        }

        public MeshInstance3D Install(Node3D owner, string name, string colour, string surface="wood_painted_trim")
        {
            _surface.Index();
            var mesh = new MeshInstance3D { Name=name, Mesh=_surface.Commit(),
                MaterialOverride=PainterlyMaterialLibrary.ForColor(colour,surface) };
            mesh.SetMeta("visualOnly",true);
            owner.AddChild(mesh);
            return mesh;
        }
    }

    private static Vector3 RoofRadial(float angle) => new(Mathf.Cos(angle),0,Mathf.Sin(angle));
    private static Vector3 HallSheet(float x, float z, float lift=0) =>
        new(x, HallRidgeY-HallPitch*Mathf.Abs(z)+lift,z);

    // Half-section through the octagon at a given X. The shaft's actual
    // inside/outside wall planes are 1.25/1.35 m from its axis.
    private static float ShaftReach(float x, float radius)
    {
        var offset = Mathf.Abs(x-MinaretCentre.X);
        var corner = radius*.70710678f;
        return Mathf.Max(0,offset<=corner ? radius-offset*(Mathf.Sqrt(2)-1)
            : (radius-offset)*(Mathf.Sqrt(2)+1));
    }

    private static void PitchedSkin(RoofWork work, float radius, bool snow, RoofWork? soffit=null)
    {
        // Break every strip exactly at the octagon vertices. The same cut
        // applies to the boards underneath, avoiding any corner overhangs.
        var breaks = new SortedSet<float> { HallWestEave,HallEastEave };
        foreach (var k in new[]{-1f,-.70710678f,0f,.70710678f,1f})
            breaks.Add(MinaretCentre.X+k*radius);
        if (snow)
            for (int i=1;i<76;i++) breaks.Add(Mathf.Lerp(HallWestEave,HallEastEave,i/76f));

        float Edge(float x, float side) => side*(snow
            ? 4.36f+.31f*Mathf.Sin(2.2f*x+side)+.18f*Mathf.Cos(4.5f*x)+.07f*Mathf.Cos(8*x)
            : HallEaveDepth);
        Vector3 Top(float x, float z) => HallSheet(x,z,snow
            ? .117f+.024f*Mathf.Sin(1.7f*x+.75f*z)+.011f*Mathf.Cos(4.1f*x-z) : 0);

        void Panel(float x0, float x1, float near0, float near1, float far0, float far1)
        {
            var a=Top(x0,near0); var b=Top(x1,near1); var c=Top(x1,far1); var d=Top(x0,far0);
            work.Face(a,b,c,d,Vector3.Up);
            if (!snow)
            {
                var drop=Vector3.Down*.15f;
                soffit!.Face(a+drop,b+drop,c+drop,d+drop,Vector3.Down);
                return;
            }
            // Snow tapers through a rounded return into the exposed iron.
            if (Mathf.Abs(far0)>3.62f && Mathf.Abs(far1)>3.62f)
            {
                var p=HallSheet(x0,far0+Mathf.Sign(far0)*.05f,.06f);
                var q=HallSheet(x1,far1+Mathf.Sign(far1)*.05f,.06f);
                var normal=Vector3.Back*Mathf.Sign(far0);
                work.Face(d,c,q,p,normal);
                work.Face(p,q,q-Vector3.Up*.066f,p-Vector3.Up*.066f,normal);
                if (x0==HallWestEave) work.Face(d,p,p-Vector3.Up*.066f,d-Vector3.Up*.16f,Vector3.Left);
                if (x1==HallEastEave) work.Face(c,q,q-Vector3.Up*.066f,c-Vector3.Up*.16f,Vector3.Right);
            }
            if (x0==HallWestEave) work.Face(a,d,d-Vector3.Up*.16f,a-Vector3.Up*.16f,Vector3.Left);
            if (x1==HallEastEave) work.Face(b,c,c-Vector3.Up*.16f,b-Vector3.Up*.16f,Vector3.Right);
        }

        float last = breaks.Min;
        foreach (var x in breaks)
        {
            if (x<=last) continue;
            Panel(last,x,0,0,Edge(last,1),Edge(x,1));
            if (Mathf.Abs((last+x)*.5f-MinaretCentre.X)<radius)
            {
                var a=ShaftReach(last,radius); var b=ShaftReach(x,radius);
                Panel(last,x,0,0,MinaretCentre.Z+a,MinaretCentre.Z+b);
                Panel(last,x,MinaretCentre.Z-a,MinaretCentre.Z-b,Edge(last,-1),Edge(x,-1));
            }
            else
            {
                // Continue the split through both wings so the snow's
                // varying thickness can't leave a slit at the two tips.
                Panel(last,x,0,0,MinaretCentre.Z,MinaretCentre.Z);
                Panel(last,x,MinaretCentre.Z,MinaretCentre.Z,Edge(last,-1),Edge(x,-1));
            }
            last=x;
        }
    }

    private void BuildMosqueRoofWithStairOpening()
    {
        var room = _mosqueRoom!;
        using var iron = new RoofWork();
        using var seams = new RoofWork();
        using var flashing = new RoofWork();
        using var boards = new RoofWork();
        using var moulding = new RoofWork();
        using var paint = new RoofWork();
        using var shadow = new RoofWork();
        float cut=1.30f/OctagonCos;
        PitchedSkin(iron,cut,false,boards);
        // Every standing seam ends at the folded skirt, not beyond it.
        const int sheets=28;
        for (int i=1;i<sheets;i++)
        {
            float x=Mathf.Lerp(HallWestEave,HallEastEave,(float)i/sheets);
            void Seam(float near, float far)
            {
                if (Mathf.Abs(far-near)<.02f) return;
                seams.Run(HallSheet(x,near),HallSheet(x,far),Vector3.Right,Vector3.Up,
                    (-.014f,-.004f),(-.012f,.032f),(-.007f,.045f),(.012f,.045f),(.013f,-.004f));
            }
            Seam(.06f,HallEaveDepth-.025f);
            var extent=ShaftReach(x,1.64f);
            if (extent<=0) Seam(-.06f,-HallEaveDepth+.025f);
            else
            {
                Seam(-.06f,MinaretCentre.Z+extent);
                Seam(MinaretCentre.Z-extent,-HallEaveDepth+.025f);
            }
        }

        // Flared folded apron, upstand and counterflashing, all sloped
        // directly on the roof plane. The snow edge abuts this upstand.
        for (int i=0;i<8;i++)
        {
            var r=RoofRadial(i*Mathf.Pi/4); var s=RoofRadial((i+1)*Mathf.Pi/4);
            Vector3 Fold(Vector3 dir, float apothem,float lift)
            {
                var p=MinaretCentre+dir*(apothem/OctagonCos);
                return HallSheet(p.X,p.Z,lift);
            }
            var lap=new (float A,float H)[] { (1.56f,-.004f),(1.55f,.054f),(1.425f,.062f),
                (1.412f,.096f),(1.412f,.245f),(1.438f,.256f),(1.438f,.29f),(1.325f,.30f) };
            for (int j=1;j<lap.Length;j++)
            {
                var (a,h)=lap[j-1]; var (b,k)=lap[j];
                flashing.Face(Fold(r,a,h),Fold(s,a,h),Fold(s,b,k),Fold(r,b,k),
                    (r+s)*(k-h)+Vector3.Up*(a-b));
            }
        }

        var ridgeWest=HallSheet(HallWestEave,0); var ridgeEast=HallSheet(HallEastEave,0);
        seams.Run(ridgeWest,ridgeEast,Vector3.Back,Vector3.Up,
            (-.195f,-.085f),(-.195f,-.039f),(-.055f,.036f),(-.032f,.070f),
            (.032f,.070f),(.055f,.036f),(.195f,-.039f),(.195f,-.085f));
        foreach (var sign in new[]{-1f,1f})
        {
            var z=sign*HallEaveDepth;
            var a=HallSheet(HallWestEave,z); var b=HallSheet(HallEastEave,z);
            var outwards=Vector3.Back*sign;
            // Wrapped drip edge, a recessed shadow line and the cornice
            // below it. The soffit climbs back from the edge to the wall.
            iron.Run(a,b,outwards,Vector3.Up,(-.075f,.024f),(.012f,.006f),(.015f,-.065f),(-.075f,-.055f));
            moulding.Run(a,b,outwards,Vector3.Up,(-.134f,-.026f),(-.012f,-.026f),
                (-.012f,-.158f),(-.036f,-.181f),(-.134f,-.181f));
            shadow.Run(a,b,outwards,Vector3.Up,(-.128f,-.17f),(-.045f,-.17f),
                (-.045f,-.213f),(-.128f,-.226f));
            // Return from the siding to the sloping soffit. The concealed
            // back edge sits on the old upper wall, including the corners.
            var west=new Vector3(-7.215f,4.49f,sign*5.15f);
            var east=new Vector3(5.815f,4.49f,sign*5.15f);
            moulding.Run(west,east,outwards,Vector3.Up,(-.08f,0),(.055f,0),
                (.055f,.076f),(.127f,.133f),(.127f,.202f),(-.08f,.291f));
            shadow.Run(west,east,outwards,Vector3.Up,(.04f,.072f),(.078f,.072f),
                (.098f,.104f),(.04f,.104f));
            BuildEaveLace(moulding,a,b,outwards);
            BuildHallPediment(sign,iron,moulding,shadow,paint);
        }
        var roof=iron.Install(room,"MosqueGableRoofV4",MosqueIronColour,"roof_metal");
        roof.SetMeta("stairOpeningMin",new Vector2(MinaretCentre.X-cut,MinaretCentre.Z-cut));
        roof.SetMeta("stairOpeningMax",new Vector2(MinaretCentre.X+cut,MinaretCentre.Z+cut));
        seams.Install(room,"MosqueRoofSheetProfiles","34645b","roof_metal");
        flashing.Install(room,"MosqueShaftRoofFlashing","365e54","roof_metal");
        boards.Install(room,"MosqueRoofSoffit","d5c7aa");
        moulding.Install(room,"MosqueRoofFascia",MosqueCornicePaint);
        shadow.Install(room,"MosqueRoofReturns",MosqueRecessPaint);
        paint.Install(room,"MosqueTriangleGables",MosqueHallPaint);
        if (VillageSeason.Winter)
        {
            using var snow=new RoofWork();
            PitchedSkin(snow,1.406f/OctagonCos,true);
            snow.Install(room,"MosqueRoofSnowCover","e6ebef","snow_roof").CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        }
    }

    // Pierced edge: mirror a sawn ogee between the rafter ends. The pendant
    // and both reveals run through the board, visible in the entrance view.
    private static void BuildEaveLace(RoofWork trim, Vector3 a, Vector3 b, Vector3 radial)
    {
        const int repeats=32;
        var edge=new (float T,float H)[] { (0,.375f),(.075f,.375f),(.12f,.315f),
            (.24f,.30f),(.34f,.255f),(.5f,.246f),(.66f,.255f),(.76f,.30f),
            (.88f,.315f),(.925f,.375f),(1,.375f) };
        Vector3 Point(int i,float t,float h) => a.Lerp(b,(i+t)/repeats)-radial*.07f-Vector3.Up*h;
        var inset=radial*.034f;
        for (int i=0;i<repeats;i++)
        {
            for (int j=1;j<edge.Length;j++)
            {
                var (t,h)=edge[j-1]; var (s,k)=edge[j];
                var p=Point(i,t,h); var q=Point(i,s,k);
                var u=Point(i,t,.19f); var v=Point(i,s,.19f);
                trim.Face(p,q,v,u,radial);
                trim.Face(p-inset,q-inset,v-inset,u-inset,-radial);
                trim.Face(p,q,q-inset,p-inset,Vector3.Down);
            }
        }
        foreach (var end in new[]{0,1})
        {
            var p=Point(repeats*end,0,.375f); var q=p+Vector3.Up*.185f;
            trim.Face(p,q,q-inset,p-inset,Vector3.Right*(end*2-1));
        }
    }

    private static void BuildHallPediment(float side, RoofWork iron, RoofWork trim, RoofWork deep, RoofWork clad)
    {
        float x=side<0?-7.20f:5.80f;
        float rake=side<0?HallWestEave:HallEastEave;
        var normal=Vector3.Right*side;
        Vector3 P(float z,float y,float depth=0) => new(x+side*depth,y,z);
        // Lap siding cut to the underside of the boards. The rough opening
        // for the attic louvres is interrupted in each affected course.
        const float baseY=4.49f, pitch=.145f;
        float Reach(float y) => Mathf.Clamp((HallRidgeY-.13f-y)/HallPitch,0,5.17f);
        for (var i=0;i<17;i++)
        {
            float y=baseY+i*pitch;
            if (Reach(y)<=0) break;
            float top=Mathf.Min(y+pitch,HallRidgeY-.13f);
            void Course(float l0,float r0,float l1,float r1)
            {
                var a=P(l0,y,.024f); var b=P(r0,y,.024f);
                clad.Face(a,b,P(r1,top),P(l1,top),normal);
                deep.Face(a,b,P(r0,y,-.014f),P(l0,y,-.014f),Vector3.Down);
            }
            if (i>=4 && i<11)
            {
                Course(-Reach(y),-.39f,-Reach(top),-.39f);
                Course(.39f,Reach(y),.39f,Reach(top));
            }
            else Course(-Reach(y),Reach(y),-Reach(top),Reach(top));
        }
        const float sill=baseY+4*pitch, head=baseY+11*pitch;
        deep.Face(P(-.42f,sill-.02f,-.08f),P(.42f,sill-.02f,-.08f),
            P(.42f,head+.02f,-.08f),P(-.42f,head+.02f,-.08f),normal);
        for (int i=0;i<10;i++)
        {
            float y=sill+i*(head-sill)/10;
            clad.Run(P(-.39f,y),P(.39f,y),normal,Vector3.Up,(-.058f,.102f),(-.044f,.122f),(.032f,.024f),(.024f,.003f));
        }
        trim.Beam(P(-.525f,sill,.046f),P(.525f,sill,.046f),normal*.127f,Vector3.Up*.042f);
        trim.Beam(P(-.50f,head,.02f),P(.50f,head,.02f),normal*.109f,Vector3.Up*.06f);
        trim.Beam(P(0,sill,.04f),P(0,head,.04f),normal*.056f,Vector3.Back*.027f);
        foreach (var zSign in new[]{-1f,1f})
        {
            var across=Vector3.Back*zSign;
            trim.Beam(P(.407f*zSign,sill),P(.407f*zSign,head),normal*.096f,across*.052f);
            deep.Beam(P(.468f*zSign,sill),P(.468f*zSign,head),normal*.068f,across*.016f);
            trim.Beam(P(.5f*zSign,head+.06f,.045f),P(0,head+.262f,.045f),normal*.095f,Vector3.Up*.041f);
            iron.Beam(P(.552f*zSign,head+.09f,.07f),P(0,head+.311f,.07f),normal*.117f,Vector3.Up*.014f);

            var e=HallSheet(rake,zSign*HallEaveDepth); var r=HallSheet(rake,0);
            iron.Run(e,r,normal,Vector3.Up,(-.11f,-.024f),(-.11f,.016f),(.025f,.016f),(.025f,-.065f),(-.02f,-.065f));
            trim.Run(e,r,normal,Vector3.Up,(-.099f,-.023f),(.002f,-.023f),(.002f,-.218f),
                (-.024f,-.247f),(-.099f,-.247f));
            deep.Beam(e-Vector3.Up*.134f,r-Vector3.Up*.134f,normal*.012f,Vector3.Up*.018f);
            trim.Beam(HallSheet(x,zSign*5.19f,-.2f),HallSheet(x,0,-.2f),normal*.064f,Vector3.Up*.075f);
        }
        // Horizontal bed mould and its narrow weathering cap.
        trim.Run(P(-5.21f,4.55f),P(5.21f,4.55f),normal,Vector3.Up,
            (-.08f,.055f),(.14f,.055f),(.14f,-.014f),(.085f,-.08f),(-.08f,-.08f));
        iron.Run(P(-5.24f,4.55f),P(5.24f,4.55f),normal,Vector3.Up,
            (-.02f,.086f),(.16f,.069f),(.16f,.031f),(-.02f,.05f));
    }
}
