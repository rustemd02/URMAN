using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private Vector3[] BuildMosqueGardenEntrance(Node3D complex)
    {
        var room = _mosqueRoom!;
        var porch = new Node3D { Name="MosqueCarvedGardenEntrance", Position=new(-7.175f,0,-1.8f) };
        room.AddChild(porch);
        using var iron = new RoofWork();
        using var cream = new RoofWork();
        using var paint = new RoofWork();
        using var deep = new RoofWork();
        using var gold = new RoofWork();
        using var milk = new RoofWork();
        using var snow = new RoofWork();
        var stone = new List<Transform3D>();
        var brick = new List<Transform3D>();
        FacilitySolid(porch,"MosqueGardenWalkContact",new(4.375f,.16f,2.85f),
            new(-1.6375f,-.08f,0),"656357","stone");
        for (int i=0;i<12;i++)
        for(int j=0;j<6;j++)
            ((i+j*3)%7==0 || j==0 || j==5 ? brick : stone).Add(MosqueBoxTransform(
                new(-3.825f+(i+.5f)*.319f,.003f,(j-2.5f)*.471f),
                new(.312f,.008f,.462f),0));
        MosqueBatch(porch,"LimestonePaving",stone,PainterlyMaterialLibrary.ForColor("b1a897","stone"));
        MosqueBatch(porch,"GraniteBorder",brick,PainterlyMaterialLibrary.ForColor("847c6a","stone"));
        const float span=1.81f, peak=3.92f, spring=2.76f, front=-2.59f;
        Vector3 height = Vector3.Up;
        var posts = new[] {-2.39f, -.34f};
        foreach(int s in new[]{-1,1})
        {
            var outwards=Vector3.Back*s;
            float z=s*1.41f;
            foreach (float x in posts)
            {
                var foot=new Vector3(x,0,z);
                FacilitySolid(porch,$"GraniteFoot{x}_{s}",new(.38f,.37f,.38f),foot+height*.065f,"938676","stone");
                FacilitySolid(porch,$"Post{x}_{s}",new(.205f,2.48f,.205f),foot+height*1.49f,MosqueRecessPaint,"wood_painted_trim");
                cream.Turn(foot,8,(.25f,.193f),(.33f,.193f),(.355f,.16f),(.68f,.155f),
                    (.70f,.18f),(.76f,.183f),(.81f,.153f),(2.18f,.153f),(2.22f,.18f),
                    (2.27f,.16f),(2.31f,.16f),(2.39f,.203f),(2.46f,.203f),(2.49f,.234f));
                gold.Turn(foot,8,(.72f,.187f),(.744f,.187f),( .745f,.182f));
                for (int k=0;k<8;k++)
                {
                    var r=RoofRadial((k+.5f)*Mathf.Pi/4);
                    var p=foot+r*.143f;
                    paint.Beam(p+height*.86f,p+height*2.15f,r*.006f,height.Cross(r)*.031f);
                }
                // Quadrant brackets with real open space beneath the curved knees.
                void Knee(Vector3 dir)
                {
                    Vector3 OnArc(int i)
                    {
                        float a=i*Mathf.Pi/20;
                        return foot+dir*(.78f-.66f*Mathf.Cos(a))+height*(1.9f+.66f*Mathf.Sin(a));
                    }
                    for(int i=0;i<10;i++)
                    {
                        var a=OnArc(i); var b=OnArc(i+1);
                        var width=dir.Cross(height);
                        cream.Beam(a,b,width*.066f,width.Cross(b-a).Normalized()*.045f);
                        deep.Face(a,b,b with {Y=2.595f},a with {Y=2.595f},width);
                        deep.Face(a,b,b with {Y=2.595f},a with {Y=2.595f},-width);
                    }
                }
                Knee(x<-1?Vector3.Right:Vector3.Left);
                if (x<-1) Knee(-outwards);
            }
            paint.Beam(new(-2.70f,2.61f,z),new(0,2.61f,z),height*.14f,outwards*.138f);
            cream.Beam(new(-2.71f,2.485f,z),new(0,2.485f,z),height*.055f,outwards*.162f);
            var ridge=new Vector3(0,peak,0);
            var end=new Vector3(0,spring,s*span);
            var slope=(end-ridge).Normalized();
            var up=(height*span+outwards*(peak-spring)).Normalized();
            var left=Vector3.Left;
            paint.Beam(end*.996f+left*1.36f,ridge+left*1.36f,up*.052f,left*1.36f);
            iron.Beam(end+left*1.36f+up*.069f,ridge+left*1.36f+up*.069f,up*.02f,left*1.39f);
            for (int i=0;i<8;i++)
            {
                var shift=left*(.10f+i*.36f)+up*.104f;
                iron.Beam(end+shift,ridge+shift,up*.024f,left*.015f);
            }
            if(VillageSeason.Winter) snow.Beam(end+left*1.36f+up*.153f,ridge+left*1.36f+up*.153f,up*.061f,left*1.40f);
            var offset=left*2.704f-up*.065f;
            cream.Beam(end+offset,ridge+offset,up*.098f,left*.055f);
            cream.Beam(end+left*1.35f,end+left*1.35f-height*.163f,outwards*.045f,left*1.363f);
            for(int j=0;j<10;j++)
            {
                var at=offset+ridge.Lerp(end,(j+.5f)/10);
                cream.Beam(at-up*.06f,at-up*.177f,left*.044f,slope*.035f);
            }
            cream.Beam(new(-.094f,0,s*.866f),new(-.094f,2.306f,s*.866f),Vector3.Right*.08f,outwards*.089f);
            deep.Beam(new(-.087f,.006f,s*.782f),new(-.087f,2.21f,s*.782f),Vector3.Right*.174f,outwards*.057f);
            var lamp=new Vector3(-2.645f,1.67f,z);
            gold.Beam(lamp+height*.325f,lamp+height*.325f+Vector3.Right*.226f,Vector3.Back*.025f,height*.021f);
            gold.Turn(lamp,8,(-.17f,.01f),(-.12f,.067f),(-.10f,.128f),(-.074f,.112f));
            gold.Turn(lamp,8,(.145f,.142f),(.18f,.147f),(.237f,.056f),(.25f,.024f),(.34f,.018f));
            milk.Turn(lamp,8,(-.086f,.10f),(.15f,.119f));
            for(int j=0;j<8;j++)
            {
                var radial=RoofRadial(j*Mathf.Pi/4);
                gold.Beam(lamp-height*.096f+radial*.10f,lamp+height*.15f+radial*.12f,radial*.009f,height.Cross(radial)*.008f);
            }
        }
        deep.Beam(new(front,2.644f,-1.65f),new(front,2.644f,1.65f),height*.136f,Vector3.Right*.10f);
        cream.Beam(new(front,2.535f,-1.73f),new(front,2.535f,1.73f),height*.036f,Vector3.Right*.131f);
        for(int j=-12;j<=12;j++)
        {
            float z=j*.134f;
            var top=peak-.054f-(peak-spring)*(Mathf.Abs(z)+.055f)/span;
            paint.Beam(new(front,2.736f,z),new(front,top,z),Vector3.Right*.032f,Vector3.Back*.066f);
            cream.Beam(new(front-.10f,2.687f,z),new(front-.10f,2.769f,z),Vector3.Right*.018f,Vector3.Back*.025f);
        }
        cream.Beam(new(-.102f,2.289f,-1.01f),new(-.102f,2.289f,1.01f),Vector3.Right*.087f,height*.082f);
        iron.Install(porch,"CanopySeams",MosqueIronColour,"roof_metal");
        cream.Install(porch,"CutworkArcade",MosqueCornicePaint);
        deep.Install(porch,"Spandrels",MosqueRecessPaint);
        paint.Install(porch,"PorchPanels",MosqueHallPaint);
        if (VillageSeason.Winter) snow.Install(porch,"PorchSnow","ecf1f0","snow_roof");
        gold.Install(porch,"CarriageLanterns","997347","metal").MaterialOverride =
            new StandardMaterial3D { AlbedoColor=new("be8b49"),Metallic=.69f,Roughness=.29f };
        milk.Install(porch,"Opaline","ffe2a4").MaterialOverride = new StandardMaterial3D {
            AlbedoColor=new("fff0d6"),EmissionEnabled=true,Emission=new("ffb958"),EmissionEnergyMultiplier=2.4f };
        var pool=new OmniLight3D {Name="PorchBounce",Position=new(-1.82f,1.94f,0),
            LightColor=new("ffca80"),LightEnergy=1.55f,OmniRange=3.55f,ShadowEnabled=false};
        porch.AddChild(pool); _facilityLights.Add(pool);
        BuildMosqueForecourt(room);
        var path = new[] {-10.98f,-9.62f,-8.25f,-7.26f}.Select(x=>room.ToGlobal(new Vector3(x,.035f,-1.80f))).ToArray();
        room.SetMeta("entryApproach",path[0]);
        room.SetMeta("entryApproachPath",path);
        room.SetMeta("entryAccessPoint",path[^1]);
        return path;
    }
}
