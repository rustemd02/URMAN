using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // The earlier merchant residence is a story premise. The later institutional
    // portico stands on its own podium outside the existing two-storey hall.
    private const float ManorLanding = 7.12f;

    private static void BuildManorPortico(Node3D house)
    {
        var lime = Mat("eddfbc", "plaster");
        var wash = Mat("739486", "plaster");
        var shadow = Mat("446259", "plaster");
        var bronze = Mat("735137","metal");
        var slate = Mat("414d50","roof_metal");
        var stone = Mat("776d64","stone_foundation");
        var snow = PainterlyMaterialLibrary.ForColor("e6ebef","snow_roof");
        var j = new CivicJoinery(house);
        var body = house.GetNode<StaticBody3D>("SquareBuildingBody");
        var wings = new[] {-1f, 1f};
        foreach (var mesh in FindDescendants<MeshInstance3D>(house))
        {
            var name = mesh.Name.ToString();
            if (name.StartsWith("Belt") || name.StartsWith("Cornice")) mesh.MaterialOverride = lime;
            if (name.StartsWith("Gable")) mesh.MaterialOverride = wash;
            if (mesh.GetParent().Name.ToString() is not ("FrontWall" or "BackWall" or "WestWall" or "EastWall")) continue;
            if (name.EndsWith("Skin")) mesh.MaterialOverride = wash;
            if (!name.StartsWith("Glass")) continue;
            var frame = (Node3D)mesh.GetParent();
            var along = frame.Basis.X;
            var normal = frame.Basis.Z;
            var at = frame.Transform * mesh.Position + normal * .218f;
            var pane = mesh.Mesh.GetAabb().Size;
            void Reveal(Material mat,float w,float h,float depth,float x,float y,float proud=0)
                => j.Part(mat,along.Abs()*w+Vector3.Up*h+normal.Abs()*depth,at+along*x+Vector3.Up*y+normal*proud);
            foreach (var s in wings)
                Reveal(lime,.107f,pane.Y+.18f,.092f,s*(pane.X/2+.065f),0);
            Reveal(lime,pane.X+.32f,.15f,.12f,0,pane.Y/2+.083f);
            Reveal(shadow,pane.X+.36f,.044f,.15f,0,pane.Y/2+.18f);
            Reveal(lime,pane.X+.46f,.07f,.205f,0,pane.Y/2+.226f);
            Reveal(lime,pane.X+.28f,.135f,.14f,0,-pane.Y/2-.098f);
            Reveal(lime,.19f,.205f,.13f,0,pane.Y/2+.107f,.035f);
        }
        foreach (var s in wings)
        {
            foreach (var end in wings)
            {
                for (int k=0;k<19;k++)
                {
                    float w = k%2==0 ? .64f : .45f;
                    j.Part(lime,new(w,.305f,.14f),new(s*(7.07f-w/2),.2f+.333f*k,end*4.51f));
                    j.Part(lime,new(.126f,.305f,1.05f-w),new(s*7.008f,.2f+.333f*k,end*(4.44f-(1.05f-w)/2)));
                }
                j.Part(bronze,new(.087f,6.42f,.09f),new(s*6.28f,3.21f,end*4.565f));
            }
            j.Part(lime,new(14.86f,.18f,.31f),new(0,6.59f,s*4.795f));
            j.Part(shadow,new(14.63f,.083f,.28f),new(0,6.345f,s*4.608f));
            for(int i=-24;i<=24;i++) j.Part(lime,new(.137f,.15f,.28f),new(.29f*i,6.44f,s*4.71f));
            for(int k=0;k<8;k++)
                j.Part(lime,new(.13f,.043f,1.15f),new(s*7.16f,7.23f+.068f*k,0));
            j.Part(shadow,new(.052f,.62f,1.29f),new(s*7.12f,7.46f,0));
        }

        // The entire landing and the treads share one datum. Keep the middle
        // clear for both entrance leaves and the measured address route.
        const float width=7.36f, depth=ManorLanding-4.5f;
        var podium = new Vector3(width,house.GetMeta("plinthDrop").AsSingle()+.55f,depth);
        var middle = new Vector3(0,-podium.Y/2,4.5f+depth/2);
        Box(house,"ManorPodium",podium,middle,stone);
        body.AddChild(new CollisionShape3D { Name="ManorPodiumContact", Position=middle,Shape=new BoxShape3D{Size=podium} });
        SquareSteps(house,ManorLanding,width);
        j.Part(lime,new(width+.04f,.094f,.073f),new(0,-.071f,ManorLanding));
        var column = RuralPropGeometry.Lathe("ManorOrder",[
            new(0,0),new(.346f,0),new(.346f,.22f),new(.328f,.25f),new(.304f,.258f),
            new(.32f,.285f),new(.321f,.32f),new(.28f,.354f),new(.259f,.374f),
            new(.257f,.492f),new(.242f,.515f),new(.247f,1.86f),new(.211f,5.51f),
            new(.233f,5.54f),new(.233f,5.61f),new(.217f,5.625f),new(.217f,5.77f),
            new(.252f,5.79f),new(.285f,5.82f),new(.326f,5.9f),new(.345f,5.93f),
            new(.345f,6.01f),new(0,6.01f)],36);
        foreach (float x in new[]{-3.1f,-1.23f,1.23f,3.1f})
        {
            const float z=6.57f;
            RuralPropGeometry.Part(house,"PorticoColumn"+x,column,new(x,0,z),lime);
            body.AddChild(new CollisionShape3D { Position=new(x,3,z),Shape=new CylinderShape3D{Radius=.246f,Height=6} });
            body.AddChild(new CollisionShape3D { Position=new(x,.186f,z),Shape=new CylinderShape3D{Radius=.347f,Height=.372f} });
            j.Part(lime,new(.745f,.16f,.745f),new(x,6.06f,z));
            j.Part(lime,new(.446f,6.06f,.176f),new(x,3.03f,4.563f));
            j.Part(lime,new(.61f,.23f,.25f),new(x,5.985f,4.58f));
            j.Part(shadow,new(.19f,.16f,2.14f),new(x,6.10f,5.58f));
        }
        j.Part(lime,new(7.5f,.5f,2.56f),new(0,6.37f,5.74f));
        j.Part(shadow,new(7.59f,.23f,.08f),new(0,6.41f,7.025f));
        j.Part(lime,new(7.87f,.14f,2.76f),new(0,6.705f,5.78f));
        for(int i=-15;i<=15;i++) j.Part(lime,new(.103f,.133f,.133f),new(i*.242f,6.574f,7.067f));
        house.AddChild(new MeshInstance3D{Name="PorticoPediment", Mesh=new PrismMesh{Size=new(7.65f,1.55f,2.61f)},
            Position=new(0,7.535f,5.78f),MaterialOverride=wash});
        foreach (var s in wings)
        {
            var angle = new Vector3(0,0,-s*22.05f);
            Box(house,"PedimentRake"+s,new(4.39f,.17f,2.99f),new(s*1.98f,7.526f,5.78f),lime,angle);
            Box(house,"PorticoFlashing"+s,new(4.49f,.07f,3.08f),new(s*2.013f,7.625f,5.78f),slate,angle);
            Box(house,"PorticoSnow"+s,new(4.47f,.089f,3.044f),new(s*2.042f,7.698f,5.78f),snow,angle);
        }
        // Round attic light in a turned reveal. No invented heraldry or lettering.
        var ring=RuralPropGeometry.Lathe("Oculus",[new(.276f,0),new(.40f,0),new(.412f,.04f),new(.393f,.11f),new(.295f,.11f),new(.276f,0)],40);
        RuralPropGeometry.Part(house,"AtticLightReveal",ring,new(0,7.37f,7.065f),lime,new(90,0,0));
        RuralPropGeometry.Part(house,"AtticGlass",new CylinderMesh{Height=.055f,TopRadius=.293f,BottomRadius=.293f},
            new(0,7.37f,7.109f),slate,new(90,0,0));
        j.Part(lime,new(.035f,.57f,.041f),new(0,7.37f,7.15f));
        j.Part(lime,new(.57f,.035f,.041f),new(0,7.37f,7.15f));
        foreach(float x in new[]{-2.15f,0,2.15f})
        {
            j.Part(bronze,new(.038f,.65f,.038f),new(x,5.81f,5.61f));
            j.Part(bronze,new(.34f,.07f,.34f),new(x,5.5f,5.61f));
            RuralPropGeometry.Part(house,"PorchOpal",new SphereMesh{Radius=.152f,Height=.304f,RadialSegments=20,Rings=10},
                new(x,5.35f,5.61f),OfficeGlow("ffdb9a",.64f));
        }
        j.Flush();
    }
}
