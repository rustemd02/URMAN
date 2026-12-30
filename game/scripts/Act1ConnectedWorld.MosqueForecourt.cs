using System.Collections.Generic;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private void BuildMosqueForecourt(Node3D hall)
    {
        // This is the first grade, before the Babai terrain reset. Keep whole
        // contact triangles in their original order, including a cell beyond
        // the planting beds and gate so shared edges resolve exactly as before.
        var contact = CentralMosqueTerrainFaces();
        var garden = new Rect2(-11f, -6f, 9f, 11f);
        var bounds = garden.Grow(AgentBAct1HeightField.Step);
        var nearby = new List<Vector3>();
        for (var i = 0; i < contact.Length; i += 3)
        {
            var a = contact[i]; var b = contact[i + 1]; var c = contact[i + 2];
            var face = new Rect2(new(a.X, a.Z), Vector2.Zero).Expand(new(b.X, b.Z)).Expand(new(c.X, c.Z));
            if (!bounds.Intersects(face, true)) continue;
            nearby.Add(a); nearby.Add(b); nearby.Add(c);
        }
        var terrain = nearby.ToArray();
        using var pickets = new RoofWork();
        using var cap = new RoofWork();
        using var rails = new RoofWork();
        using var stems = new RoofWork();
        using var flowers = new RoofWork();
        using var light = new RoofWork();
        var rng = new Random(2317);
        float R() => (float)rng.NextDouble();
        Vector3 Foot(float x,float z) => new(x,MosqueTerrainHeight(garden.HasPoint(new(x,z)) ? terrain : contact,x,z),z);
        var up=Vector3.Up;
        void Fence(Vector3 a,Vector3 b,int bays)
        {
            var tangent=(b-a) with {Y=0};
            var along=tangent.Normalized();
            var n=along.Cross(up);
            for (int i=0;i<bays;i++)
            {
                Vector3 Ground(float t)
                {
                    var p=a.Lerp(b,(i+t)/bays);
                    return Foot(p.X,p.Z);
                }
                var p=Ground(0); var q=Ground(1);
                var angle=Mathf.Atan2(-along.Z,along.X);
                for (int k=0;k<2;k++)
                {
                    if (k==1 && i<bays-1) continue;
                    var post=k==0?p:q;
                    var h=(i==0 && k==0)?1.21f:.93f;
                    FacilitySolid(hall,$"GatePost{a.Z}_{i}_{k}",new(.155f,h+.18f,.155f),post+up*(h/2-.09f),
                        MosqueRecessPaint,"wood_painted_trim");
                    cap.Turn(post,8,(h-.105f,.122f),(h-.04f,.123f),(h-.025f,.14f),(h,.14f),(h+.083f,.028f),(h+.088f,0));
                }
                foreach(float h in new[]{.22f,.62f})
                    rails.Beam(p+up*h,q+up*h,up*.052f,n*.035f);
                var d=q-p;
                var rot = new Basis(Vector3.Up,angle) * new Basis(Vector3.Back,Mathf.Atan2(d.Y,tangent.Length()/bays));
                FacilitySolid(hall,$"GardenRail{a.Z}_{i}",new(d.Length()-.15f,.118f,.089f),(p+q)/2+up*.62f,
                    MosqueRecessPaint,"wood_painted_trim",rot.GetEuler());
                for(int j=0;j<10;j++)
                {
                    float t=(j+1)/11f;
                    var o=p.Lerp(q,t)+n*.06f;
                    float h=.85f-.13f*Mathf.Sin(t*Mathf.Pi);
                    pickets.Run(o-n*.019f,o+n*.019f,along,up,(-.043f,.075f),(.043f,.075f),(.043f,h-.051f),(0,h),(-.043f,h-.051f));
                }
            }
        }
        Fence(Foot(-10.82f,-3.49f),Foot(-10.82f,-5.65f),1);
        Fence(Foot(-10.82f,-.11f),Foot(-10.82f,4.37f),2);
        // Plant against the inside of the open gate and below the first window.
        foreach (var (x,z,dx,dz,count) in new[] {(-10.29f,-4.58f,.33f,.92f,35),(-10.24f,2.1f,.26f,2.06f,58),
            (-8.07f,-4.61f,.52f,.49f,27),(-4.77f,-5.54f,1.9f,.27f,51)})
        {
            for (int i=0;i<count;i++)
            {
                var p=Foot(x+dx*(2*R()-1),z+dz*(2*R()-1))-up*.016f;
                var t=RoofRadial(R()*Mathf.Tau);
                var across=t.Cross(up);
                var q=p+up*(.225f+.38f*R())+t*.13f;
                stems.Beam(p,q,t*.005f,across*.005f);
                if(VillageSeason.Winter)
                {
                    var tip=q+up*.018f;
                    light.Turn(tip,5,(-.021f,.005f),(0,.03f),(.024f,0));
                    continue;
                }
                for(int j=0;j<5;j++)
                {
                    var root=p.Lerp(q,.11f+j*.124f);
                    var dir=RoofRadial(j*2.39f+i);
                    var w=dir.Cross(up)*.037f;
                    var mid=root+dir*.089f+up*.073f;
                    var tip=root+dir*.18f+up*.067f;
                    stems.Face(root,mid-w,tip,mid+w,up);
                    stems.Face(root,mid-w,tip,mid+w,-up);
                }
                if(i%3==0) continue;
                var head=i%5==1?light:flowers;
                head.Turn(q,6,(-.02f,.01f),(.025f,.051f),(.054f,.033f),(.065f,0));
            }
        }
        pickets.Install(hall,"GardenPales","56867a");
        rails.Install(hall,"GardenStringers",MosqueRecessPaint);
        cap.Install(hall,"PostCaps",MosqueCornicePaint);
        stems.Install(hall,"Wayside",VillageSeason.Winter?"927156":VillageSeason.Autumn?"886536":"51733b","foliage");
        if (!VillageSeason.Winter) flowers.Install(hall,"FlowerClusters",VillageSeason.Autumn?"cf7632":"b28baa","foliage");
        light.Install(hall,"PaleTips",VillageSeason.Winter?"eff1f0":"fff0ca",VillageSeason.Winter?"snow_ground":"foliage");
    }
}
