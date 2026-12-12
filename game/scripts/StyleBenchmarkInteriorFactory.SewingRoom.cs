using Godot;

namespace Urman.Godot;

public static partial class StyleBenchmarkInteriorFactory
{
    private static void BuildBabaiSewingRoom(Node3D interior)
    {
        var room = new StaticBody3D
        {
            Name = "UpperWorkroom", Position = Vector3.Up * BabaiHousePlan.Storey,
            CollisionLayer = 1, CollisionMask = 0
        };
        room.SetMeta("collisionOwner", "house-interior-floor-furniture");
        interior.AddChild(room);

        // Leave the rear windows' inward sweep free and allow an approach
        // to the handles around either end of the cutting table.
        const float width = 2.04f, depth = .84f, height = RuralPropModels.TableCrownMetres;
        var table = new Vector3(2.42f, 0, -5.84f);
        Furnish(RuralPropModels.Desk(room,"CuttingTable",table,0,width,depth,height));
        Furnish(RuralPropModels.Chair(room,"MachinistChair",new(2.65f,0,-5.05f),180));
        Furnish(RuralPropModels.Stool(room,"MendingStool",new(1.81f,0,-5.02f)));
        RuralPropGeometry.Part(room,"WorkroomRug",RuralPropGeometry.Box(new(2.56f,.011f,2.01f)),
            new(2.42f,.0055f,-5.31f),PainterlyMaterialLibrary.ForHeroCarpet("886456"));
        RuralPropGeometry.Part(room,"MendingCloth",RuralPropGeometry.DrapedCloth(width,depth,.16f),
            table + Vector3.Up * (height+.004f),RuralPropMaterials.Surface("cloth","ddcaa3"));

        var cloth = RuralPropMaterials.Surface("cloth","8c4940");
        var blue = RuralPropMaterials.Surface("cloth","456c6a");
        var linen = RuralPropMaterials.Surface("cloth","e1d7bc");
        BuildSewingMachine(room,table + new Vector3(.392f,height+.005f,.18f),cloth);
        BuildMaterialShelves(room,cloth,blue,linen);
        BuildIroningBoard(room,blue);

        // One piece is under the presser foot, the other is pinned for hand
        // hemming at the stool. Leave the space between them for cutting.
        var mending = new Node3D { Name = "HandSewing", Position = table + new Vector3(-.57f,height+.005f,.163f),
            RotationDegrees = new(0,-9,0) };
        room.AddChild(mending);
        RuralPropGeometry.Block(mending,"FoldedCotton",new(.356f,.026f,.258f),new(0,.013f,0),blue,.012f);
        RuralPropGeometry.Block(mending,"TurnedHem",new(.356f,.009f,.048f),new(0,.0305f,.101f),blue,.004f);
        var pins = RuralPropGeometry.Lathe("WorkroomPinHead",[new(0,0),new(.004f,.003f),new(.004f,.006f),new(0,.008f)],8);
        for (int i=0; i<3; i++)
        {
            var head = new Vector3(-.116f+i*.111f,.035f,.111f);
            RuralPropGeometry.Part(mending,"PinHead",pins,head,linen);
            RuralPropGeometry.Tube(mending,"Pin",head,head+new Vector3(.007f,-.001f,-.028f),.001f,
                RuralPropMaterials.Surface("metal"),6);
        }
        BatchFixedFittings(mending);

        void Furnish(Node3D item)
        {
            RuralPropGeometry.AttachMemberContacts(item,room);
            BatchFixedFittings(item);
        }
    }

    private static void BuildSewingMachine(StaticBody3D room, Vector3 at, Material cloth)
    {
        var machine = new Node3D { Name = "HandSewingMachine", Position = at };
        room.AddChild(machine);
        var black = PainterlyMaterialLibrary.ForColor("302e2a","enamel",sheltered:true);
        var walnut = PainterlyMaterialLibrary.ForColor("684632","wood_furniture_interior",sheltered:true);
        var brass = RuralPropMaterials.Surface("brass");
        var metal = RuralPropMaterials.Surface("metal");
        RuralPropGeometry.Block(machine,"WalnutBase",new(.56f,.054f,.27f),new(0,.027f,0),walnut,.014f);
        RuralPropGeometry.Block(machine,"CastBed",new(.474f,.018f,.205f),new(0,.063f,0),black,.008f);
        // The arm narrows between two cast bells. Keep the throat open right
        // through to the window, including the individual contact shapes.
        RuralPropGeometry.Part(machine,"Pillar",RuralPropGeometry.Lathe("BabaiMachinePillar",
            [new(0,0),new(.073f,0),new(.076f,.012f),new(.066f,.024f),new(.053f,.047f),
             new(.046f,.123f),new(.052f,.183f),new(.05f,.223f),new(.038f,.245f),new(0,.256f)],20),
            new(.147f,.072f,0),black);
        RuralPropGeometry.Part(machine,"Arm",RuralPropGeometry.Lathe("BabaiMachineArm",
            [new(0,0),new(.046f,0),new(.051f,.042f),new(.041f,.097f),new(.036f,.203f),
             new(.041f,.26f),new(.049f,.302f),new(.048f,.325f),new(0,.325f)],18),
            new(.155f,.280f,0),black,new(0,0,90));
        RuralPropGeometry.Part(machine,"Head",RuralPropGeometry.Lathe("BabaiMachineHead",
            [new(0,0),new(.034f,0),new(.038f,.023f),new(.041f,.094f),new(.049f,.116f),
             new(.047f,.155f),new(.035f,.174f),new(0,.18f)],18),new(-.162f,.151f,0),black);
        RuralPropGeometry.AttachMemberContacts(machine,room);

        var hub = new Vector3(.226f,.28f,0);
        RuralPropGeometry.Part(machine,"Flywheel",RuralPropGeometry.Lathe("BabaiFlywheel",
            [new(.079f,-.011f),new(.091f,-.011f),new(.094f,-.008f),new(.094f,.008f),
             new(.091f,.011f),new(.079f,.011f),new(.079f,-.011f)],28),hub,black,new(0,0,-90));
        for (int i=0; i<6; i++)
        {
            var spoke = Vector3.Up.Rotated(Vector3.Right,i*Mathf.Tau/6f);
            RuralPropGeometry.Tube(machine,"Spoke",hub,hub+spoke*.084f,.0055f,black,8);
        }
        RuralPropGeometry.Tube(machine,"WheelAxle",hub-Vector3.Right*.06f,hub+Vector3.Right*.023f,.015f,brass,12);
        var crank = hub+Vector3.Up*.084f;
        RuralPropGeometry.Tube(machine,"Crank",crank,crank+Vector3.Right*.061f,.010f,walnut,12);
        RuralPropGeometry.Block(machine,"CottonPatch",new(.153f,.005f,.177f),new(-.149f,.0745f,0),cloth,.002f);
        RuralPropGeometry.Tube(machine,"NeedleBar",new(-.162f,.151f,0),new(-.162f,.094f,0),.005f,metal,8);
        RuralPropGeometry.Tube(machine,"Needle",new(-.162f,.094f,0),new(-.162f,.077f,0),.001f,metal,6);
        RuralPropGeometry.Tube(machine,"Presser",new(-.162f,.16f,-.021f),new(-.162f,.08f,-.021f),.004f,metal,8);
        RuralPropGeometry.Block(machine,"PresserFoot",new(.021f,.005f,.044f),new(-.162f,.0795f,-.003f),metal,.002f);
        RuralPropGeometry.Tube(machine,"SpoolPin",new(.117f,.308f,0),new(.117f,.405f,0),.004f,metal,8);
        RuralPropGeometry.Tube(machine,"Thread",new(.117f,.341f,0),new(.117f,.389f,0),.022f,cloth,14);
        foreach (float y in new[] { .338f,.392f })
            RuralPropGeometry.Tube(machine,"ReelLip",new(.117f,y-.003f,0),new(.117f,y+.003f,0),.026f,walnut,14);
        RuralPropGeometry.Tube(machine,"TensionDisc",new(-.103f,.282f,.026f),new(-.103f,.282f,.056f),.014f,brass,12);
        RuralPropGeometry.Tube(machine,"ThreadGuide",new(.105f,.364f,.017f),new(-.103f,.294f,.046f),.001f,cloth,6);
        RuralPropGeometry.Tube(machine,"ThreadEnd",new(-.103f,.294f,.046f),new(-.162f,.091f,.002f),.001f,cloth,6);
        BatchFixedFittings(machine);
    }

    private static void BuildMaterialShelves(StaticBody3D room, Material madder, Material blue, Material linen)
    {
        var rack = new Node3D { Name = "LinenPress", Position = new(.19f,0,-4.48f) };
        room.AddChild(rack);
        var timber = PainterlyMaterialLibrary.ForColor("755039","wood_furniture_interior",sheltered:true);
        RuralPropGeometry.Block(rack,"Back",new(.024f,1.715f,1.44f),new(.012f,.8575f,0),timber,.004f);
        foreach (var side in new[] { -1, 1 })
            RuralPropGeometry.Block(rack,"Side",new(.332f,1.715f,.033f),new(.19f,.8575f,side*.7035f),timber,.005f);
        foreach (var top in new[] { .11f,.501f,.891f,1.293f,1.715f })
            RuralPropGeometry.Block(rack,"Shelf",new(.332f,.031f,1.374f),new(.19f,top-.0155f,0),timber,.005f);
        RuralPropGeometry.AttachMemberContacts(rack,room);
        var colours = new[] { madder, linen, blue };
        var bolt = RuralPropGeometry.Lathe("WorkroomClothRoll",[new(.02f,0),new(.092f,0),new(.097f,.007f),
            new(.097f,.289f),new(.092f,.296f),new(.02f,.296f),new(.02f,0)],18);
        var core = RuralPropGeometry.Lathe("WorkroomRollCore",[new(.016f,0),new(.02f,0),
            new(.02f,.303f),new(.016f,.303f),new(.016f,0)],12);
        var kraft = PainterlyMaterialLibrary.ForColor("b19872","paper",sheltered:true);
        for (int i=0; i<6; i++)
        {
            var at = new Vector3(.038f,.598f,-.556f+i*.207f);
            RuralPropGeometry.Part(rack,"CottonRoll",bolt,at,colours[i%3],new(0,0,-90));
            RuralPropGeometry.Part(rack,"RollCore",core,at,kraft,new(0,0,-90));
        }
        foreach (var (z,y,count) in new[] { (-.35f,.11f,4),(.28f,.11f,3),(-.32f,.891f,3),(.297f,.891f,5),(.25f,1.293f,2) })
        for (int i=0; i<count; i++)
        {
            float dz = z + .014f*(i%3);
            RuralPropGeometry.Block(rack,"FoldedCut",new(.285f,.057f,.522f),new(.202f,y+.0285f+i*.057f,dz),
                colours[(i+count)%3],.019f);
        }
        BatchFixedFittings(rack);
    }

    private static ArrayMesh? _ironingBoardTop;

    private static void BuildIroningBoard(StaticBody3D room, Material cover)
    {
        // Both long rails cross on the pivot, with the board's narrow end
        // facing the hall. The complete stand is west of the east sash arc.
        var board = new Node3D { Name = "IroningBoard", Position = new(4.88f,0,-5.55f),
            RotationDegrees = new(0,-90,0) };
        room.AddChild(board);
        var metal = RuralPropMaterials.Surface("metal");
        var black = RuralPropMaterials.Surface("rubber");
        RuralPropGeometry.Part(board,"PaddedTop",_ironingBoardTop ??= PressProfile(1.38f,.402f,.047f,.53f),
            new(0,.8645f,0),cover,new(-90,0,0));
        foreach (var side in new[] { -1,1 })
        {
            float x = side*.478f, z = side*.021f;
            RuralPropGeometry.Tube(board,"FoldingLeg",new(x,.023f,z),new(-x,.841f,z),.018f,metal,12);
            RuralPropGeometry.Tube(board,"FootRail",new(x,.023f,-.154f),new(x,.023f,.154f),.018f,metal,12);
            float support = side > 0 ? .102f : .154f;
            RuralPropGeometry.Tube(board,"TopRail",new(x,.832f,-support),new(x,.832f,support),.018f,metal,12);
            foreach (var end in new[] { -1,1 })
                RuralPropGeometry.Tube(board,"Shoe",new(x,.023f,end*.136f),new(x,.023f,end*.193f),.023f,black,10);
        }
        RuralPropGeometry.Tube(board,"Hinge",new(0,.432f,-.056f),new(0,.432f,.056f),.013f,black,10);
        RuralPropGeometry.AttachMemberContacts(board,room);

        var enamel = PainterlyMaterialLibrary.ForColor("d9d3c2","enamel",sheltered:true);
        RuralPropGeometry.Part(board,"Soleplate",PressProfile(.241f,.121f,.013f,.84f),
            new(-.381f,.8945f,0),metal,new(-90,0,0));
        RuralPropGeometry.Part(board,"Iron",PressProfile(.231f,.113f,.058f,.89f),
            new(-.383f,.93f,0),enamel,new(-90,0,0));
        RuralPropGeometry.Tube(board,"Dial",new(-.402f,.959f,0),new(-.402f,.975f,0),.024f,black,12);
        RuralPropGeometry.Tube(board,"FrontGrip",new(-.31f,.955f,0),new(-.345f,1.023f,0),.018f,enamel,12);
        RuralPropGeometry.Tube(board,"BackGrip",new(-.47f,.955f,0),new(-.47f,1.023f,0),.017f,enamel,12);
        RuralPropGeometry.Tube(board,"Handle",new(-.485f,1.023f,0),new(-.333f,1.023f,0),.017f,black,12);
        BatchFixedFittings(board);

        static ArrayMesh PressProfile(float length, float width, float thickness, float taper)
        {
            var blank = RuralPropGeometry.BowedPanel(length,width,thickness,width*.35f,0);
            using var arrays = blank.SurfaceGetArrays(0);
            var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            for (int i = 0; i < points.Length; i++)
                points[i].Y *= 1f - taper * Mathf.SmoothStep(0, .5f, points[i].X/length);
            arrays[(int)Mesh.ArrayType.Vertex] = points;
            var panel = new ArrayMesh();
            panel.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
            return panel;
        }
    }
}
