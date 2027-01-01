using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    internal const float CouncilBlotterTop = .768f;

    private void FurnishCouncilOffice(PublicBuildingRoom building)
    {
        var room = building.Room;
        var h = building.HalfSize;
        var oak = Mat("653a28","wood_furniture");
        var walnut = Mat("422920","wood_furniture");
        var brass = Mat("c79953","metal");
        var hide = Mat("214340","fabric");
        var j = new CivicJoinery(room);
        // Panelling on the blind partition only. Keep the two outside walls,
        // door sweep, photo source and stamp clear.
        var length = h.Y-.67f;
        var middle = -.66f-length/2;
        j.Part(walnut,new(.044f,.98f,length),new(-.139f,.49f,middle));
        j.Part(oak,new(.09f,.056f,length),new(-.158f,.98f,middle));
        j.Part(brass,new(.015f,.012f,length),new(-.19f,.936f,middle));
        for (var i=0;i<4;i++)
            j.Part(oak,new(.024f,.75f,length/4-.045f),new(-.17f,.49f,-.66f-length*(i+.5f)/4));

        // Front of the pedestal desk. Its top is the original interactive surface.
        var desk = room.GetNode<Node3D>("CouncilDesk");
        desk.GetNode<MeshInstance3D>("Top").MaterialOverride=oak;
        j.Part(hide,new(.99f,.006f,.49f),new(-1.24f,CouncilBlotterTop - .003f,-1.56f));
        j.Part(walnut,new(1.37f,.09f,.59f),new(-1.24f,.68f,-1.56f));
        j.Part(brass,new(1.375f,.009f,.595f),new(-1.24f,.698f,-1.56f));
        FacilitySolid(desk,"DeskFront",new(1.22f,.51f,.065f),new(0,.43f,.208f),"502f24","wood_furniture");
        j.Part(oak,new(.69f,.35f,.036f),new(-1.24f,.41f,-1.306f));
        foreach(var side in new[]{-1f,1f})
        {
            var x = -1.24f+side*.533f;
            FacilitySolid(desk,"Pedestal"+side,new(.244f,.66f,.436f),new(side*.533f,.33f,0),"48291f","wood_furniture");
            j.Part(oak,new(.236f,.55f,.042f),new(x,.33f,-1.296f));
            j.Part(walnut,new(.288f,.092f,.5f),new(x,.05f,-1.56f));
            for(var i=0;i<4;i++) j.Part(brass,new(.014f,.485f,.012f),new(x-.072f+i*.048f,.33f,-1.273f));
        }
        // Brass pivots and a rounded green glass reading lamp.
        var baseAt = new Vector3(-1.795f,.763f,-1.68f);
        RuralPropGeometry.Part(room,"LampFoot",new CylinderMesh{BottomRadius=.092f,TopRadius=.064f,Height=.033f},
            baseAt+Vector3.Up*.016f,brass);
        j.Part(brass,new(.019f,.288f,.019f),baseAt+Vector3.Up*.168f);
        j.Part(brass,new(.243f,.015f,.019f),baseAt+Vector3.Up*.302f);
        foreach(var side in new[]{-1,1})
            j.Part(brass,new(.013f,.088f,.016f),baseAt+new Vector3(side*.115f,.341f,0));
        RuralPropGeometry.Block(room,"ReadingLampShade",new(.222f,.098f,.14f),baseAt+Vector3.Up*.383f,OfficeGlow("1a704e",.38f),.042f);
        j.Part(OfficeGlow("ffe8ae",1.3f),new(.201f,.012f,.114f),baseAt+Vector3.Up*.331f);
        SquareLook(room,"CouncilReadingLamp","Осмотреть лампу",baseAt+Vector3.Up*.335f,new(.23f,.23f,.19f),
            "Бабай за этим столом работал. Даже лампа та же.");
        var back = .085f-h.Y;
        if (back < -2.26f)
        {
            var chair = new Node3D{Name="LeatherChair",Position=new(-1.23f,0,back)};
            room.AddChild(chair);
            RuralPropGeometry.Block(chair,"Back",new(.568f,.775f,.133f),new(0,.829f,0),hide,.061f);
            RuralPropGeometry.Block(chair,"Seat",new(.57f,.112f,.407f),new(0,.478f,.19f),hide,.039f);
            FacilitySolid(chair,"ChairBase",new(.46f,.43f,.348f),new(0,.216f,.16f),"39261c","wood_furniture");
            for(int i=-2;i<=2;i++)
            for(int r=0;r<4;r++)
                j.Part(brass,new(.016f,.016f,.011f),new(-1.23f+i*.103f,.637f+r*.147f+(i%2)*.03f,back+.068f));
            foreach(var side in new[]{-1,1})
            {
                j.Part(walnut,new(.059f,.26f,.054f),new(-1.23f+side*.272f,.565f,back+.327f));
                j.Part(oak,new(.078f,.044f,.414f),new(-1.23f+side*.272f,.681f,back+.19f));
            }
        }
        // Reception counter against the former stage wall, beyond the radiator.
        var at=new Vector3(.38f,0,h.Y-.37f);
        FacilityTable(room,"CouncilReception",at,new(1.86f,.86f,.59f));
        PublicSolid(room,"ReceptionFiles",new(1.66f,.758f,.40f),at+Vector3.Up*.414f,"533326","wood_furniture");
        for(int i=-2;i<=2;i++)
        for(int r=0;r<4;r++)
        {
            var drawer=at+new Vector3(.323f*i,.155f+r*.18f,-.217f);
            j.Part(oak,new(.307f,.163f,.043f),drawer);
            j.Part(brass,new(.118f,.049f,.018f),drawer+new Vector3(0,.017f,-.026f));
            j.Part(Mat("e0d1a5","paper"),new(.095f,.028f,.006f),drawer+new Vector3(0,.017f,-.037f));
            j.Part(brass,new(.077f,.018f,.043f),drawer+new Vector3(0,-.029f,-.037f));
        }
        for(int i=0;i<4;i++)
            j.Part(i%2==0?hide:walnut,new(.264f,.048f,.35f),at+new Vector3(.546f+i*.009f,.906f+.049f*i,.035f));
        j.Flush();
    }
}
