using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // A sealed basement is below the exterior fall-recovery datum. Keep the
    // house guard, and retire only this registration with the owning room.
    private void RegisterMosqueLowerFloor()
    {
        var room = _mosqueRoom!;
        var previous = FirstPersonController.SealedInteriorVolume;
        bool Contains(Vector3 position)
        {
            if (previous?.Invoke(position) == true) return true;
            if (!IsInstanceValid(room) || !room.IsInsideTree() || !FacilityExteriorActive) return false;
            var point = room.ToLocal(position);
            return point.X is > -6.60f and < 5.20f && Mathf.Abs(point.Z)<4.57f
                && point.Y is > -3.015f and < .02f;
        }
        FirstPersonController.SealedInteriorVolume = Contains;
        room.TreeExiting += () =>
        {
            if (FirstPersonController.SealedInteriorVolume == Contains)
                FirstPersonController.SealedInteriorVolume = previous;
        };
    }

    private void BuildMosqueStairwell(Node3D hall)
    {
        void Deck(string suffix, float west, float east, float north, float south)
        {
            FacilitySolid(hall, "MosqueTimberFloor" + suffix, new(east-west, .24f, south-north),
                new((west+east)/2, -.12f, (north+south)/2), "c1aa89", "wood_furniture")
                .MaterialOverride = MosqueFinish("walnut", "efdbc6", 1.65f);
            AddVisualBox(hall, "BasementSoffit" + suffix, new(east-west, .012f, south-north),
                new((west+east)/2, -.239f, (north+south)/2), "e1d8bd", "plaster");
        }
        Deck("", -6.625f, 5.225f, -4.575f, 3f);
        Deck("Library", -6.625f, -3.76f, 3f, 4.575f);
        Deck("East", 3.26f, 5.225f, 3f, 4.575f);

        // A continuous stone skirt replaces the former solid foundation across
        // the cut. The four edges meet behind the timber corner boards.
        var terrain = MosqueTerrainBounds(CentralMosqueTerrainFaces(), new(-7.18f,0,-5.15f), new(5.78f,0,5.15f));
        float depth = Mathf.Max(3.12f, .14f - terrain.Minimum);
        foreach (var side in new[] {-1, 1})
        {
            FacilitySolid(hall, "MosqueSkirtLong" + side, new(12.96f,depth-.08f,.50f),
                new(-.7f,-(depth+.08f)/2,side*4.90f), "827969", "stone");
            FacilitySolid(hall, "MosqueSkirtShort" + side, new(.53f,depth-.08f,9.30f),
                new(-.7f+side*6.215f,-(depth+.08f)/2,0), "827969", "stone");
        }

        var stair = new Node3D { Name = "MosqueLowerStair" };
        hall.AddChild(stair);
        const float high = 3.26f, run = .274f, rise = .16f, low = high - 17 * run;
        var oak = MosqueFinish("walnut","e3bc94",.83f,.52f);
        var cream = new StandardMaterial3D { AlbedoColor = new("e5cfad"), Roughness=.55f };
        var bars = new List<Transform3D>();
        var lips = new List<Transform3D>();
        var brass = new List<Transform3D>();
        for (int i = 0; i < 17; i++)
        {
            float x = high-(i+.5f)*run, y = -(i+1)*rise;
            FacilitySolid(stair, "Step"+i, new(run,2.88f+y,1.54f),new(x,(y-2.88f)/2,3.77f),
                "976744","wood_furniture").MaterialOverride = oak;
            lips.Add(MosqueBoxTransform(new(x-run/2,y-.022f,3.77f),new(.036f,.044f,1.535f),0));
            brass.Add(MosqueBoxTransform(new(x-.108f,y+.001f,3.77f),new(.011f,.002f,1.49f),0));
        }
        FacilitySolid(stair, "NorthLining", new(high-low,2.64f,.12f), new((low+high)/2,-1.56f,2.94f),
            "d4c7a6","plaster");
        FacilitySolid(stair, "Return", new(.14f,2.64f,1.54f), new(high+.07f,-1.56f,3.77f),
            "d4c7a6","plaster");

        // Balustrade on two sides of the void, open to the east landing.
        void Guard(Vector3 a, Vector3 b, int bays)
        {
            var v = b-a;
            var len = v.Length();
            var yaw = Mathf.Atan2(-v.Z, v.X);
            foreach (var (h,y,w) in new[] {(.08f,.055f,.095f),(.065f,.97f,.11f),(.042f,.79f,.06f)})
                FacilitySolid(stair,"Guard"+b.X+"_"+y,new(len,h,w),(a+b)/2+Vector3.Up*y,
                    "866447","wood_furniture",new(0,yaw,0)).MaterialOverride=oak;
            for (int i=0;i<bays*8;i++)
            {
                var p = a.Lerp(b,i/(bays*8f));
                if (i%8 == 0)
                {
                    MosqueWood(stair,"Newel"+b.X+"_"+i,new(.135f,1.075f,.135f),p+Vector3.Up*.55f,true);
                    brass.Add(MosqueBoxTransform(p+Vector3.Up*1.065f,new(.14f,.02f,.14f),0));
                    continue;
                }
                bars.Add(MosqueBoxTransform(p+Vector3.Up*.511f,new(.032f,.845f,.032f),0));
                bars.Add(MosqueBoxTransform(p+Vector3.Up*.38f,new(.05f,.26f,.05f),0));
                bars.Add(MosqueBoxTransform(p+Vector3.Up*.53f,new(.058f,.044f,.058f),0));
            }
        }
        Guard(new(3.215f,0,2.946f), new(-3.82f,0,2.946f), 6);
        Guard(new(-3.82f,0,2.946f),new(-3.82f,0,4.52f), 1);
        for (var s=0; s<2; s++)
        {
            float z = s==0 ? 3.105f : 4.426f;
            var start = new Vector3(low,-1.91f,z);
            var end = new Vector3(high,.81f,z);
            var delta = end-start;
            FacilitySolid(stair, "Grip"+s,new(delta.Length(),.066f,.071f),(start+end)/2,
                "93673f","wood_furniture", new(0,0,Mathf.Atan2(delta.Y,delta.X))).MaterialOverride = oak;
            for (int i=0;i<5;i++)
            {
                var p = start.Lerp(end,(i+.38f)/5);
                brass.Add(MosqueBoxTransform(p+new Vector3(0,-.045f,s==0?-.062f:.062f),new(.027f,.068f,.174f),0));
            }
        }
        MosqueBatch(stair,"Spindles",bars,cream);
        MosqueBatch(stair,"Nosing",lips,oak);
        MosqueBatch(stair,"Inlay",brass,new StandardMaterial3D{AlbedoColor=new("ce9a57"),Metallic=.66f,Roughness=.31f});
        var light=new OmniLight3D {Name="StairPool",Position=new(-.82f,-.5f,3.83f),OmniRange=3.6f,
            LightColor=new("ffcf8a"),LightEnergy=.64f,ShadowEnabled=false};
        stair.AddChild(light);
        _facilityLights.Add(light);
    }
}
