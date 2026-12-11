using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Thin profiles belong to the finish, never to the navigation shell.
    // All the rebates, fillets and board seams of a room share these draws.
    private sealed class HallTrim
    {
        private readonly Dictionary<Material, List<Transform3D>> _pieces = new();

        public void Add(Material material, Vector3 centre, Vector3 size, float yaw = 0)
        {
            if (size.X <= 0 || size.Y <= 0 || size.Z <= 0) return;
            if (!_pieces.TryGetValue(material, out var boxes)) _pieces[material] = boxes = new();
            boxes.Add(MosqueBoxTransform(centre, size, yaw));
        }

        public void Mount(Node3D owner, string prefix)
        {
            int layer = 0;
            foreach (var (material, pieces) in _pieces)
                MosqueBatch(owner, prefix + ++layer, pieces, material);
        }
    }

    private static StandardMaterial3D HallPaint(string tint, float metal = 0f) => new()
    {
        AlbedoColor = new Color(tint), Metallic = metal,
        Roughness = metal > 0 ? .31f : .84f, MetallicSpecular = metal > 0 ? .66f : .19f
    };

    // Turn the actual profile, including the underside seen from the floor.
    // Each pair is (radius, height), ordered bottom to top on the outer face.
    private static void HallTurning(MosqueBookSurface part, Vector3 origin, int count,
        params (float R, float Y)[] profile)
    {
        Vector3 Radius(int i) => new(Mathf.Cos(i * Mathf.Tau / count), 0, Mathf.Sin(i * Mathf.Tau / count));
        Vector3 Point(Vector3 dir, (float R, float Y) p) => origin + dir * p.R + Vector3.Up * p.Y;
        for (int i = 0; i < count; i++)
        {
            var a = Radius(i);
            var b = Radius(i + 1);
            for (int j = 1; j < profile.Length; j++)
            {
                var lo = profile[j - 1];
                var hi = profile[j];
                var normal = (a + b) * (.5f * (hi.Y - lo.Y)) + Vector3.Up * (lo.R - hi.R);
                if (lo.R > 0) part.Triangle(Point(a, lo), Point(b, lo), Point(b, hi), normal);
                if (hi.R > 0) part.Triangle(Point(a, lo), Point(b, hi), Point(a, hi), normal);
            }
        }
    }

    private static void HallStrut(MosqueBookSurface surface, Vector3 a, Vector3 b, float radius)
    {
        var axis = (b - a).Normalized();
        var u = axis.Cross(Mathf.Abs(axis.Y) < .96f ? Vector3.Up : Vector3.Right).Normalized();
        var v = axis.Cross(u);
        Vector3 Offset(int i) => (u * Mathf.Cos(i * Mathf.Pi / 4) + v * Mathf.Sin(i * Mathf.Pi / 4)) * radius;
        for (int i = 0; i < 8; i++)
        {
            var l = Offset(i); var r = Offset(i + 1);
            surface.Quad(a + l, b + l, b + r, a + r, l + r);
        }
    }

    // Two sizes from the same workshop. The ring carries ten opal shades.
    // The small pendants over the bench and the library have a single globe.
    private static ArrayMesh BuildHallPendant(bool ring)
    {
        var metal = new MosqueBookSurface();
        var dark = new MosqueBookSurface();
        var milk = new MosqueBookSurface();
        var zero = Vector3.Zero;
        HallTurning(dark, zero, 32, (0,-.076f),(.095f,-.076f),(.14f,-.037f),(.20f,-.025f),(.20f,0),(0,0));
        HallTurning(metal, zero, 32, (.14f,-.044f),(.161f,-.037f),(.161f,-.027f),(.12f,-.026f));
        float drop = ring ? .83f : .28f;
        var centre = Vector3.Down * drop;
        HallTurning(metal, zero, 16, (.055f,-drop),(.048f,-drop+.08f),(.019f,-drop+.11f),
            (.019f,-.124f),(.057f,-.11f),(.057f,-.074f));
        if (ring)
        {
            // Tension rods, bell cups and two raised lips around a recessed band.
            HallTurning(dark, centre, 60, (.704f,-.048f),(.74f,-.048f),(.74f,.042f),(.704f,.042f),(.704f,-.048f));
            foreach (float y in new[] { -.043f, .039f })
                HallTurning(metal, centre + Vector3.Up * y, 60, (.693f,-.012f),(.746f,-.012f),
                    (.754f,0),(.746f,.012f),(.693f,.012f),(.693f,-.012f));
            HallTurning(metal, centre, 24, (.042f,-.11f),(.098f,-.076f),(.138f,-.034f),
                (.138f,-.01f),(.082f,.025f),(.128f,.08f),(.091f,.123f),(.049f,.156f),(.028f,.16f));
            for (int i = 0; i < 10; i++)
            {
                var dir = new Vector3(Mathf.Cos(i * Mathf.Tau / 10), 0, Mathf.Sin(i * Mathf.Tau / 10));
                var socket = centre + dir * .722f;
                if ((i & 1) == 0)
                    HallStrut(metal, socket + Vector3.Up * .049f, Vector3.Down * .103f + dir * .045f, .011f);
                HallStrut(metal, centre + dir * .12f - Vector3.Up * .02f,
                    centre + dir * .714f - Vector3.Up * .02f, .013f);
                HallTurning(metal, socket, 14, (.057f,-.143f),(.078f,-.118f),(.067f,-.10f),
                    (.032f,-.083f),(.031f,.058f),(.046f,.064f),(.036f,.086f),(0,.105f));
                HallTurning(milk, socket, 16, (0,-.356f),(.067f,-.341f),(.105f,-.302f),
                    (.122f,-.253f),(.118f,-.207f),(.091f,-.16f),(.057f,-.134f),(0,-.134f));
                HallTurning(metal, socket, 12, (0,-.389f),(.032f,-.369f),(.039f,-.35f),(.038f,-.34f));
            }
        }
        var bowl = centre - Vector3.Up * (ring ? .074f : 0f);
        HallTurning(dark, bowl, 32, (.176f,-.037f),(.208f,-.016f),(.208f,.009f),(.07f,.068f),(0,.068f));
        HallTurning(metal, bowl, 32, (.171f,-.047f),(.217f,-.031f),(.217f,-.013f),(.208f,-.003f));
        HallTurning(milk, bowl, 32, (0,-.314f),(.091f,-.299f),(.16f,-.255f),(.215f,-.182f),
            (.227f,-.115f),(.214f,-.065f),(.187f,-.032f),(0,-.031f));
        HallTurning(metal, bowl, 24, (0,-.394f),(.027f,-.367f),(.023f,-.345f),(.069f,-.326f),(.084f,-.292f));
        var mesh = new ArrayMesh();
        metal.Commit(mesh, "BrushedBrass", HallPaint("dda954", .66f));
        dark.Commit(mesh, "PatinatedBronze", HallPaint("785732", .54f));
        milk.Commit(mesh, "WarmOpal", new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode unshaded;
            void fragment() {
                float core = smoothstep(.0,.92,abs(dot(normalize(NORMAL),VIEW)));
                ALBEDO = mix(vec3(1.03,.43,.10),vec3(2.06,1.54,.87),core);
            }
            """ } });
        return mesh;
    }

    private static void HangHallLights(Node3D room)
    {
        var chandelier = BuildHallPendant(true);
        var pendant = BuildHallPendant(false);
        void Hang(string name, float x, float z, ArrayMesh lamp)
        {
            var fixture = new MeshInstance3D { Name = name, Position = new(x,3.74f,z), Mesh = lamp,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            room.AddChild(fixture);
        }
        Hang("MosqueChandelier", -3.35f, -.35f, chandelier);
        Hang("MosqueSecondPendant", .35f, -.35f, chandelier);
        Hang("MosqueEntranceOpal", -5.63f, -1.80f, pendant);
        Hang("MosqueLibraryOpal", -5.1f, 2.5f, pendant);
    }

    private void BuildHallNiche(Node3D prayer)
    {
        var walnut = MosqueFinish("walnut","f3d9b3",1.24f);
        var green = HallPaint("24574f");
        var cream = HallPaint("ecd9ae");
        var brass = HallPaint("cf9f56",.57f);
        var backing = FacilitySolid(prayer,"MihrabBacking",new(1.54f,2.95f,.046f),
            new(0,1.475f,-.362f),"a9b4a0","wood_painted_trim");
        backing.MaterialOverride = green;
        var lining = new MosqueBookSurface();
        var arch = new MosqueBookSurface();
        var trim = new MosqueBookSurface();
        var light = new MosqueBookSurface();
        // A real concave lining rolls into a quarter-ellipsoid head. The
        // opening looks into this space from local +Z, on the established axis.
        const float spring = 2.04f;
        const int strips = 32;
        Vector3 Cove(int i, int j)
        {
            var a = Mathf.Pi * (i/(float)strips - .5f);
            var b = Mathf.Pi * j / 24;
            return new(.54f*Mathf.Sin(a)*Mathf.Cos(b),spring+.70f*Mathf.Sin(b),
                -.036f-.288f*Mathf.Cos(a)*Mathf.Cos(b));
        }
        for (int i=0; i<strips; i++)
        {
            var a = Cove(i,0); var b = Cove(i+1,0);
            lining.Quad(a,b,b with { Y=.10f },a with { Y=.10f },Vector3.Back);
            for (int j=0; j<12; j++)
            {
                var p = Cove(i,j); var q = Cove(i+1,j); var r = Cove(i+1,j+1);
                var normal = new Vector3(0,spring,-.036f) - p;
                lining.Triangle(p,q,r,normal);
                if (j<11) lining.Triangle(p,r,Cove(i,j+1),normal);
            }
            if (i%4==0 && i!=0)
            {
                var bead = a + Vector3.Back*.004f;
                HallStrut(trim,bead with { Y=.11f },bead,.006f);
                for (int j=0; j<12; j++)
                    HallStrut(trim,Cove(i,j)+Vector3.Back*.004f,Cove(i,j+1)+Vector3.Back*.004f,.006f);
            }
            Vector3 Curve(int n,float r,float z)
            {
                float t = Mathf.Pi*n/strips;
                return new(-r*Mathf.Cos(t), spring+(r+.16f)*Mathf.Sin(t), z);
            }
            void Band(MosqueBookSurface part, float r0, float r1, float z0, float z1)
            {
                part.Quad(Curve(i,r0,z0),Curve(i+1,r0,z0),Curve(i+1,r1,z1),Curve(i,r1,z1),Vector3.Back);
            }
            Band(trim,.540f,.564f,-.036f,-.003f);
            Band(light,.564f,.601f,-.003f,.012f);
            Band(arch,.601f,.626f,.012f,.026f);
            Band(arch,.626f,.712f,.026f,.026f);
            Band(trim,.712f,.731f,.026f,.012f);
            Band(arch,.731f,.769f,.012f,-.016f);
            var normalOut = Curve(i,.77f,0) - Vector3.Up*spring;
            arch.Quad(Curve(i,.769f,-.016f),Curve(i+1,.769f,-.016f),
                Curve(i+1,.769f,-.344f),Curve(i,.769f,-.344f),normalOut);
        }
        var mesh = new ArrayMesh();
        lining.Commit(mesh,"RecessedLining",MosqueFinish("wallpaper","b0c9b2",1.13f));
        arch.Commit(mesh,"MouldedArch",walnut);
        trim.Commit(mesh,"Bead",brass);
        light.Commit(mesh,"Fillet",cream);
        prayer.AddChild(new MeshInstance3D { Name="MihrabArch",Mesh=mesh });
        var profiles = new HallTrim();
        foreach (float side in new[] { -1f,1f })
        {
            float x = side*.655f;
            MosqueWood(prayer,"MihrabPilaster"+side,new(.228f,spring,.31f),new(x,spring*.5f,-.181f),true);
            profiles.Add(green,new(x,1f,-.020f),new(.182f,1.78f,.012f));
            profiles.Add(cream,new(side*.586f,1f,-.004f),new(.035f,1.78f,.025f));
            profiles.Add(brass,new(side*.72f,1f,.001f),new(.015f,1.78f,.03f));
            foreach (float dx in new[] { -.032f,0f,.032f })
                profiles.Add(walnut,new(x+dx,1f,-.002f),new(.018f,1.78f,.026f));
            foreach (float y in new[]{.08f,1.966f})
            {
                profiles.Add(walnut,new(x,y,-.146f),new(.257f,.148f,.383f));
                profiles.Add(cream,new(x,y+.051f,-.146f),new(.279f,.024f,.404f));
                profiles.Add(brass,new(x,y-.043f,-.146f),new(.27f,.014f,.391f));
            }
        }
        profiles.Add(walnut,new(0,.055f,-.175f),new(1.08f,.106f,.321f));
        profiles.Add(green,new(0,2.994f,-.24f),new(1.62f,.104f,.29f));
        profiles.Add(brass,new(0,3.019f,-.087f),new(1.62f,.013f,.017f));
        profiles.Add(walnut,new(0,3.068f,-.193f),new(1.71f,.044f,.394f));
        profiles.Mount(prayer,"MihrabJoinery");
        var wash = new OmniLight3D { Name="MihrabWarmWash",Position=new(0,2.46f,.19f),
            LightColor=new Color("ffe1ad"),LightEnergy=.54f,OmniRange=1.6f,LightSize=.24f,
            ShadowEnabled=true,ShadowBias=.025f };
        prayer.AddChild(wash);
        _facilityLights.Add(wash);
    }
}
