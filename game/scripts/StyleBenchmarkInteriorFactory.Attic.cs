using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public static partial class StyleBenchmarkInteriorFactory
{
    private static void LayGuestRunner(Node3D root, float floor)
    {
        // Lay the long edge beside the bed, clear of its feet and the shaft.
        // The middle stays flat for the walk from the lamp to the gable windows.
        var rug = Prop(root,"AtticRug",new(3.92f,.012f,1.22f),new(2.55f,floor+.006f,1.22f),"884936","cloth");
        using var linen = new SurfaceTool();
        using var blue = new SurfaceTool();
        linen.Begin(Mesh.PrimitiveType.Triangles);
        blue.Begin(Mesh.PrimitiveType.Triangles);
        // Flat woven bands need only a top face. Let the fringe fall from
        // the bound ends to the floor without hundreds of bevelled boxes.
        static void Strip(SurfaceTool batch, float x0, float x1, float z0, float z1)
        {
            void Corner(float x, float z)
            {
                batch.SetNormal(Vector3.Up);
                batch.SetUV(new(x,z));
                batch.AddVertex(new(x,Mathf.Abs(x)>2f ? -.004f : .0075f,z));
            }
            Corner(x0,z0); Corner(x1,z0); Corner(x1,z1);
            Corner(x0,z0); Corner(x1,z1); Corner(x0,z1);
        }
        foreach (var side in new[] { -1, 1 })
        {
            foreach (float x in new[] { .18f,.50f,.82f,1.14f,1.46f,1.78f })
            {
                Strip(blue,side*x-.037f,side*x+.037f,-.602f,.602f);
                foreach (var edge in new[] { -1,1 })
                    Strip(linen,side*x+edge*.056f-.006f,side*x+edge*.056f+.006f,-.602f,.602f);
            }
            Strip(blue,side*1.912f-.02f,side*1.912f+.02f,-.602f,.602f);
            for (var i=0; i<30; i++)
            {
                var z = (i-14.5f)*.04f;
                Strip(linen,side*1.99f-.03f,side*1.99f+.03f,z-.0075f,z+.0075f);
            }
        }
        RuralPropGeometry.Part(rug,"IndigoWeft",blue.Commit(),Vector3.Zero,
            PainterlyMaterialLibrary.ForColor("465e61","cloth",sheltered:true)).VisibilityRangeEnd = 24;
        RuralPropGeometry.Part(rug,"UndyedThreads",linen.Commit(),Vector3.Zero,
            PainterlyMaterialLibrary.ForColor("c7af84","cloth",sheltered:true)).VisibilityRangeEnd = 24;
    }

    private static Vector3 FitAtticFurniture(Node3D root, float floor)
    {
        // Batch by finish across the loft, with separate physical owners for
        // restoration. The open shelves support objects on the actual boards.
        var wood = new List<(Vector3 Size, Vector3 Centre)>();
        var painted = new List<(Vector3 Size, Vector3 Centre)>();
        var hardware = new List<(Vector3 Size, Vector3 Centre)>();
        var paper = new List<(Vector3 Size, Vector3 Centre)>();
        var lids = new List<(Vector3 Size, Vector3 Centre)>();
        var linen = new List<(Vector3 Size, Vector3 Centre)>();
        var wool = new List<(Vector3 Size, Vector3 Centre)>();

        StaticBody3D Furniture(string name, float x, float z)
        {
            var body = new StaticBody3D { Name=name, Position=new(x,floor,z), CollisionLayer=1, CollisionMask=0 };
            body.SetMeta("collisionOwner","house-interior-floor-furniture");
            root.AddChild(body);
            return body;
        }
        void Member(StaticBody3D body, List<(Vector3 Size, Vector3 Centre)> finish, Vector3 size, Vector3 centre)
        {
            finish.Add((size,body.Position+centre));
            body.AddChild(new CollisionShape3D { Name="Member"+body.GetChildCount(), Position=centre,
                Shape=new BoxShape3D { Size=size } });
        }

        // Four bays along the low western slope. The last posts stand inside
        // the gap between the packed cartons at -2.45 and the trunk at +2.40.
        var rack = Furniture("AtticEavesRack",BabaiHousePlan.West+.45f,0);
        for (int i=-2; i<=2; i++)
        {
            float z = i*1.05f;
            foreach (var side in new[] { -1,1 })
                Member(rack,wood,new(.054f,1.29f,.062f),new(side*.297f,.645f,z));
            foreach (float y in new[] { .12f,.65f,1.18f })
                wood.Add((new(.54f,.048f,.061f),rack.Position+new Vector3(0,y-.06f,z)));
        }
        foreach (float y in new[] { .12f,.65f,1.18f })
        {
            Member(rack,wood,new(.54f,.036f,4.27f),new(0,y-.018f,0));
            painted.Add((new(.021f,.086f,4.26f),rack.Position+new Vector3(-.3345f,y+.043f,0)));
        }
        void Carton(float z, float bottom, float width, float height, float depth)
        {
            var centre = new Vector3(.234f-depth*.5f,bottom+height*.5f,z);
            Member(rack,paper,new(depth,height-.032f,width),centre-Vector3.Up*.016f);
            Member(rack,lids,new(depth+.014f,.032f,width+.014f),centre+Vector3.Up*(height*.5f-.016f));
            var face = rack.Position + new Vector3(.234f,bottom+height,z);
            hardware.Add((new(.004f,.024f,.112f),face+new Vector3(.002f,-.083f,0)));
            lids.Add((new(.003f,height-.032f,.037f),face+new Vector3(.0015f,-height*.5f-.016f,width*.30f)));
        }
        Carton(-1.62f,.12f,.80f,.40f,.48f);
        Carton(-.765f,.12f,.388f,.32f,.415f);
        Carton(-.295f,.12f,.45f,.39f,.456f);
        Carton(1.47f,.12f,.667f,.344f,.49f);
        Carton(-1.77f,.65f,.47f,.287f,.39f);
        Carton(.63f,.65f,.71f,.38f,.46f);
        Carton(-.43f,1.18f,.54f,.264f,.382f);
        // A short stack of sheets leaves room to put another bundle away.
        for (int i=0; i<4; i++)
            Member(rack,linen,new(.431f,.056f,.66f-i*.009f),new(.012f+i%2*.013f,.678f+i*.056f,1.58f));

        // A low linen press fits against the solid eastern pier.
        // Keep the full window swing and the return behind the stair guard.
        var chest = Furniture("AtticLinenChest",4.30f,BabaiHousePlan.Front-BabaiHousePlan.Attic.Z-.42f);
        Member(chest,wood,new(1.63f,.09f,.50f),new(0,.045f,0));
        Member(chest,wood,new(1.76f,.48f,.528f),new(0,.33f,.017f));
        Member(chest,wood,new(1.82f,.043f,.628f),new(0,.5915f,0));
        foreach (var side in new[] { -1,1 })
        {
            float x = side*.438f;
            Member(chest,painted,new(.868f,.46f,.025f),new(x,.33f,-.2595f));
            foreach (var edge in new[] { -1,1 })
            {
                wood.Add((new(.042f,.455f,.018f),chest.Position+new Vector3(x+edge*.409f,.33f,-.281f)));
                wood.Add((new(.776f,.041f,.018f),chest.Position+new Vector3(x,.33f+edge*.207f,-.281f)));
            }
            hardware.Add((new(.032f,.102f,.035f),chest.Position+new Vector3(side*.113f,.355f,-.2895f)));
        }
        for (int i=0; i<3; i++)
            Member(chest,i == 1 ? linen : wool,new(.77f-i*.015f,.088f,.545f),
                new(.39f+i%2*.011f,.657f+i*.088f,0));
        var pillow = new Vector3(.64f,.164f,.415f);
        RuralPropGeometry.Part(chest,"SparePillow",Pillow(pillow),new(.37f,.959f,.023f),
            PainterlyMaterialLibrary.ForColor("ddd3b9","fabric_upholstery",sheltered:true));
        chest.AddChild(new CollisionShape3D { Name="PillowContact", Position=new(.37f,.959f,.023f),
            Shape=new BoxShape3D { Size=pillow } });

        // A salvaged short stand keeps the unplugged set beside the trunk.
        // Its open shelf and the space between the runners remain usable.
        var stand = Furniture("AtticTvStand",-1.9f,2.7f);
        const float deck = .54f;
        Member(stand,wood,new(.848f,.038f,.514f),new(0,deck-.019f,0));
        foreach (var side in new[] { -1,1 })
            Member(stand,painted,new(.036f,deck-.038f,.452f),new(side*.376f,(deck-.038f)*.5f,0));
        Member(stand,wood,new(.716f,.031f,.452f),new(0,.1215f,0));
        Member(stand,painted,new(.716f,.134f,.022f),new(0,.435f,.215f));

        BatchedRoomDetail(root,"AtticPineJoinery",wood,.004f,"866044","wood_furniture_interior",range:0);
        BatchedRoomDetail(root,"AtticPaintedPanels",painted,.004f,"58726b","wood_painted_trim",range:0);
        BatchedRoomDetail(root,"AtticBoxGripsAndPulls",hardware,.001f,"493e33","iron");
        BatchedRoomDetail(root,"AtticCartons",paper,.004f,"a58864","paper");
        BatchedRoomDetail(root,"AtticCartonLids",lids,.001f,"bea77e","paper");
        BatchedRoomDetail(root,"AtticFoldedLinen",linen,.022f,"d5c9ab","cloth_towel");
        BatchedRoomDetail(root,"AtticWinterBlanket",wool,.038f,"8b5445","fabric_upholstery");
        return stand.Position+Vector3.Up*deck;
    }
}
