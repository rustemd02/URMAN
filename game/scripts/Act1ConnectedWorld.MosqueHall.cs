using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private void BuildMosqueHallFinishes()
    {
        var room = _mosqueRoom!;
        room.SetMeta("interiorRevision", "restored-timber-hall-2026-12");
        room.SetMeta("vestibulePartition", "open hall; clear entrance mat and shoe bench");
        var trim = new HallTrim();
        var plaster = MosqueFinish("wallpaper", "e6e5d0", 1.48f);
        var oak = MosqueFinish("walnut","f1d4b0",1.14f);
        var dark = MosqueFinish("walnut","aa9278",.86f);
        var pale = HallPaint("ece5cf");
        var enamel = HallPaint("416c63");
        var brass = HallPaint("c3a368",.42f);

        // A bay has its own inward normal. Depth is measured from the masonry
        // face, so trim stops at the reveals even on the opposite wall.
        void Bay(Vector3 origin, float yaw, float width, float opening = 0, bool window = false)
        {
            var basis = new Basis(Vector3.Up,yaw);
            void Part(Material mat,float x,float y,float depth,float w,float h,float thickness)
                => trim.Add(mat, origin + basis * new Vector3(x,y,depth*.001f), new(w,h,thickness*.001f),yaw);

            float head = window ? 3.19f : opening;
            float bottom = Mathf.Max(head, .88f);
            Part(plaster,0,(3.74f+bottom)*.5f,6,width,3.74f-bottom,12);
            Part(enamel,0,3.382f,19,width,.098f,14);
            Part(brass,0,3.337f,29,width,.013f,6);
            Part(pale,0,3.457f,26,width,.048f,28);
            Part(oak,0,3.642f,54,width,.13f,108);
            Part(enamel,0,3.566f,41,width,.027f,82);
            Part(pale,0,3.713f,65,width,.039f,130);
            if (opening > 0 && !window) return;

            // The dark recessed panels are separated by solid walnut stiles.
            // Keep the entire lining behind the lip of the basement stair.
            int panels = Mathf.Max(1,Mathf.RoundToInt(width/.55f));
            var step = width / panels;
            Part(dark,0,.443f,8,width,.87f,16);
            Part(oak,0,.059f,21,width,.105f,36);
            Part(enamel,0,.121f,24,width,.022f,32);
            Part(oak,0,.809f,21,width,.091f,33);
            Part(enamel,0,.863f,22,width,.025f,40);
            Part(brass,0,.844f,39,width,.009f,5);
            Part(oak,0,.889f,22,width,.032f,42);
            for (int i=0; i<panels; i++)
            {
                var x = (i+.5f)*step-width*.5f;
                Part(oak,x,.446f,19,step-.093f,.553f,10);
                foreach (float side in new[] { -1f, 1f })
                    Part(oak,x+side*(step-.022f)*.5f,.446f,24,.022f,.638f,20);
            }
            if (!window) return;
            Part(plaster,0,.939f,6,width,.082f,12);
            Part(oak,0,.961f,77,width+.31f,.058f,220);
            Part(enamel,0,.919f,34,width+.20f,.031f,62);
            Part(oak,0,3.243f,33,width+.27f,.098f,66);
            Part(pale,0,3.220f,73,width+.23f,.025f,16);
            Part(enamel,0,3.308f,53,width+.35f,.036f,106);
            foreach (float s in new[] { -1f, 1f })
            {
                var x = s*(width*.5f+.051f);
                Part(oak,x,2.088f,32,.106f,2.211f,64);
                Part(pale,x,2.088f,71,.042f,2.211f,16);
                Part(enamel,x+s*.044f,2.088f,69,.020f,2.211f,11);
                foreach (float y in new[] { 1.053f,3.129f })
                    Part(enamel,x,y,83,.127f,.124f,20);
            }
        }

        foreach (int side in new[] { -1, 1 })
        {
            float yaw = side < 0 ? 0 : Mathf.Pi;
            float start = -6.625f;
            foreach (float x in MosqueBays(side))
            {
                Bay(new((start+x-.7f)*.5f,0,side*4.575f),yaw,x-.7f-start);
                Bay(new(x,0,side*4.575f),yaw,1.4f,window:true);
                start = x+.7f;
            }
            Bay(new((start+5.225f)*.5f,0,side*4.575f),yaw,5.225f-start);
        }
        foreach (var (a,b,opening) in new[] { (-4.575f,-2.65f,0f),(-2.65f,-.95f,2.22f),
                     (-.95f,.90f,0f),(.90f,2.20f,2.36f),(2.20f,4.575f,0f) })
            Bay(new(-6.625f,0,(a+b)*.5f),Mathf.Pi*.5f,b-a,opening);
        Bay(new(5.225f,0,0),-Mathf.Pi*.5f,9.15f);
        foreach (var (z,w,h) in new[] { (-1.80f,1.70f,2.22f),(1.55f,1.30f,2.36f) })
        {
            foreach (float side in new[] { -1f,1f })
                trim.Add(oak,new(-6.592f,h*.5f,z+side*(w*.5f+.037f)),new(.066f,h,.074f));
            trim.Add(oak,new(-6.583f,h+.065f,z),new(.084f,.13f,w+.177f));
            trim.Add(pale,new(-6.565f,h+.153f,z),new(.11f,.046f,w+.245f));
        }
        trim.Mount(room,"MosqueHallPanelling");
    }

    private void BuildMosqueEntranceFurniture()
    {
        var room=_mosqueRoom!;
        // The seat and shoe rack flank the street doorway; the inward door
        // arc at Z=-2.52 is clear of both. Their interaction rays follow them.
        var bench=new Node3D{Name="MosqueShoeBench",Position=new(-6.10f,0,0),RotationDegrees=new(0,-90,0)};room.AddChild(bench);
        MosqueWood(bench,"Seat",new(1.90f,.075f,.425f),new(0,.445f,0),true);
        foreach(var x in new[]{-.78f,.78f})
        {
            MosqueWood(bench,"Trestle"+x,new(.07f,.4075f,.34f),new(x,.20375f,0),true);
            MosqueWood(bench,"Foot"+x,new(.16f,.035f,.43f),new(x,.0175f,0));
        }
        MosqueWood(bench,"Stretcher",new(1.56f,.06f,.05f),new(0,.20f,0));
        for(var level=0;level<3;level++)
            MosqueWood(room,"MosqueShoeShelf"+level,new(.34f,.05f,1.53f),new(-6.34f,.13f+level*.24f,-3.55f),true);
        foreach(var z in new[]{-4.34f,-2.76f})
            MosqueWood(room,"MosqueShoeRackUpright"+z,new(.40f,.78f,.06f),new(-6.35f,.39f,z),true);
        MosqueWood(room,"MosqueShoeRackBack",new(.025f,.70f,1.64f),new(-6.51f,.39f,-3.55f));
        MosqueWood(room,"MosqueShoeRackTop",new(.42f,.039f,1.69f),new(-6.35f,.7995f,-3.55f));
        MosqueWood(room,"MosqueCoatPegBoard",new(.05f,.142f,1.62f),new(-6.584f,1.59f,-3.55f));
        var pegs = new MosqueBookSurface();
        for (int i=0; i<5; i++)
        {
            var peg = new Vector3(-6.565f,1.59f,-4.21f+i*.33f);
            HallStrut(pegs,peg,peg+new Vector3(.078f,.044f,0),.014f);
            HallTurning(pegs,peg+new Vector3(.078f,.044f,0),10,(0,-.021f),(.021f,-.004f),(.02f,.01f),(0,.021f));
        }
        var hooks = new ArrayMesh();
        pegs.Commit(hooks,"BrassHooks",HallPaint("d6aa67",.58f));
        room.AddChild(new MeshInstance3D { Name="MosqueCoatHooks",Mesh=hooks });
        var mat=AddVisualBox(room,"MosqueEntranceMat",new(1.80f,.008f,1.35f),new(-5.63f,.006f,-1.80f),"5c635a","fabric");
        mat.MaterialOverride=MosqueFinish("bookcloth","d3c7ad",.45f);
        MosqueWood(room,"MosqueEntranceCourtesyBacking",new(.018f,.32f,.90f),new(-6.57f,1.60f,0));
        var notice=AddVisualBox(room,"MosqueEntranceCourtesyPaper",new(.002f,.26f,.84f),new(-6.559f,1.60f,0),"e8dfc7","paper");
        notice.MaterialOverride=MosqueFinish("paper");
        MosquePrintedSign(room,"MosqueEntranceCourtesy","Пожалуйста,\nснимите обувь",new(-6.545f,1.60f,0),90,.63f,"signs-details",1);
        FacilitySolid(room,"MosqueHeatingCabinet",new(.52f,.76f,.30f),new(4.72f,1.74f,4.42f),"d2d2c5","metal");
        for(var i=0;i<5;i++)AddVisualBox(room,"MosqueHeatingVent"+i,new(.34f,.012f,.014f),new(4.72f,1.53f+i*.046f,4.268f),"626c63","metal");
        FacilityRod(room,"MosqueHeatSupply",new(4.65f,1.36f,4.51f),new(4.65f,.27f,4.51f),.018f,"a3aaa8");
        FacilityRod(room,"MosqueHeatReturn",new(4.83f,1.36f,4.51f),new(4.83f,.12f,4.51f),.018f,"a3aaa8");
    }

    private void DressMosqueEntrance(FacilityDoor entrance)
    {
        var leaf=entrance.Hinge.GetNode<MeshInstance3D>("MosqueEntranceLeaf");
        leaf.MaterialOverride=MosqueFinish("walnut","d1c5ac",.85f);
        foreach(var joint in entrance.Hinge.GetChildren().OfType<MeshInstance3D>().Where(n=>n.Name.ToString().StartsWith("MosqueEntrancePlankJoint",StringComparison.Ordinal)))joint.Visible=false;
        var joinery = new HallTrim();
        var bead = MosqueFinish("walnut","f4d7a1",.62f,.34f);
        var inset = MosqueFinish("walnut","aa987e",1.14f,.52f);
        var rim = HallPaint("4e3124");
        var brass = HallPaint("d2a35a",.66f);
        foreach (float face in new[]{-1f,1f})
        {
            foreach (float z in new[]{.435f,1.005f})
            foreach (var (y,h) in new[]{(.5f,.56f),(1.485f,1.04f)})
            {
                joinery.Add(inset,new(face*.037f,y,z),new(.011f,h+.053f,.462f));
                joinery.Add(bead,new(face*.046f,y,z),new(.017f,h-.09f,.33f));
                foreach (float side in new[]{-1f,1f})
                {
                    joinery.Add(rim,new(face*.048f,y,z+side*.237f),new(.025f,h+.07f,.033f));
                    joinery.Add(bead,new(face*.061f,y,z+side*.213f),new(.022f,h+.02f,.034f));
                    joinery.Add(rim,new(face*.048f,y+side*(h*.5f+.026f),z),new(.025f,.033f,.461f));
                    joinery.Add(bead,new(face*.061f,y+side*h*.5f,z),new(.022f,.034f,.426f));
                }
            }
            joinery.Add(brass,new(face*.038f,.091f,.72f),new(.012f,.106f,1.348f));
            joinery.Add(brass,new(face*.060f,.978f,1.285f),new(.013f,.278f,.071f));
            joinery.Add(rim,new(face*.068f,.888f,1.285f),new(.006f,.029f,.014f));
            foreach (float y in new[]{.936f,1.044f})
                joinery.Add(brass,new(face*.082f,y,1.285f),new(.044f,.026f,.024f));
        }
        joinery.Mount(entrance.Hinge,"EntranceJoinery");
        // Author authorised lettering on 12.11. The supplied proper name is
        // retained; the possessive form is source-checked against Tatarica:
        // https://tatarica.org/tat/razdely/religiya/islam/mechet
        // This source check does not replace a native-language art acceptance.
        var sign=MosquePrintedSign(_mosqueRoom!,"MosqueNameSign","Кара-Урман мәчете",new(-9.805f,3.105f,-1.80f),-90,1.25f,"signs-main",0);
        sign.SetMeta("languageReview","author wording; мәчете source-checked; native visual review pending");
    }
}
