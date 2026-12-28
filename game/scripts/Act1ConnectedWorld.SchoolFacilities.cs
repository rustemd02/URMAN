using Godot;
using static Urman.Godot.RuralPropGeometry;
using static Urman.Godot.RuralPropMaterials;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private void BuildSchoolFacilities(Node3D school, StaticBody3D body)
    {
        BuildSchoolDirector(school, body);
        BuildSchoolWashroom(school, body);
        BuildSchoolGym(school, body);
    }

    private void BuildSchoolDirector(Node3D school, StaticBody3D body)
    {
        var walnut = DistrictWalnut();
        var dark = DistrictWalnut(true);
        var brass = Surface("brass");
        var rod = new Vector3(-4.55f, 3.15f, -4.98f);
        Tube(school, "CurtainPole", rod - Vector3.Right * 1.24f, rod + Vector3.Right * 1.24f, .021f, brass);
        foreach (var side in new[] { -1, 1 })
        {
            var end = rod + Vector3.Right * (side * 1.12f);
            Tube(school, "CurtainBracket", end, end + Vector3.Forward * .17f, .017f, brass);
            SCurtain(school, "OfficeDrape", new(-4.55f + side * .934f, 1.96f, -4.97f),
                .44f, 2.40f, Surface("curtain", "f7dea6"));
        }

        // A 98 cm aisle to the right of the desk runs all the way to the window.
        var desk = new Node3D { Name = "HeadTeachersDesk", Position = new(-4.89f, 0, -2.72f) };
        school.AddChild(desk);
        Block(desk, "BullnoseTop", new(2f, .052f, .89f), new(0, DistrictTop - .026f, 0), walnut, .018f);
        SBox(school, body, "OfficeTopContact", new(2, .052f, .89f),
            desk.Position + new Vector3(0, DistrictTop - .026f, 0), walnut).Visible = false;
        foreach (var sign in new[] { -1, 1 })
        {
            var x = sign * .696f;
            SBox(school, body, "DrawerPedestal", new(.48f, DistrictTop - .052f, .786f),
                desk.Position + new Vector3(x, (DistrictTop - .052f) / 2, 0), dark);
            Block(desk, "Panel", new(.425f, .634f, .019f), new(x, .39f, .398f), walnut);
            for (var i = 0; i < 3; i++)
            {
                var y = .2f + i * .218f;
                Block(desk, "Drawer", new(.44f, .212f, .035f), new(x, y, -.395f), walnut);
                Block(desk, "DrawerPull", new(.125f, .022f, .045f), new(x, y, -.43f), brass);
            }
        }
        Block(desk, "FrontApron", new(.934f, .495f, .038f), new(0, .51f, .368f), walnut);
        Block(desk, "Blotter", new(.914f, .006f, .57f), new(0, DistrictTop + .003f, -.092f), DistrictDeskLeather());
        BuildDistrictDeskAccessories(desk, brass, Surface("enamel", "245847"));
        var facing = new Node3D { Name = "DirectorSeat", Position = desk.Position + Vector3.Forward * .84f,
            RotationDegrees = new(0, 174, 0) };
        school.AddChild(facing);
        DistrictArmchair(facing, "Armchair", Vector3.Zero);
        var visitor = RuralPropModels.Chair(school, "VisitorChair", new(-5.27f, 0, -1.73f), 158);
        AttachMemberContacts(visitor,body);
        BatchSquareFurniture(visitor,"chair");

        // A drawing of the walk to school, kept with the paperwork and weighted down by a key.
        var paper = new StandardMaterial3D { AlbedoColor = new("f8eccf"), Roughness = .91f };
        Block(desk, "Papers", new(.32f,.019f,.23f), new(-.046f,.8335f,-.062f), paper, .002f);
        CivicSurfaceLibrary.Paper(desk, "SmallForest", new(.31f,.222f), new(-.046f,.844f,-.062f),
            CivicSurfaceLibrary.Face("children_drawings_v1_atlas.png",2,2,1)).RotationDegrees = new(-90, -4, 0);
        Part(desk, "KeyBow", new TorusMesh { InnerRadius = .012f, OuterRadius = .016f, Rings = 20, RingSegments = 8 },
            new(.076f, .848f, .023f), brass);
        Tube(desk, "KeyStem", new(.076f,.848f,.011f), new(.076f,.848f,-.045f), .0035f, brass);
        Block(desk, "KeyBit", new(.014f,.005f,.011f), new(.082f,.848f,-.037f), brass,.001f);
        SquareLook(desk, "DirectorDrawing", "Посмотреть рисунок", new(-.046f,.86f,-.062f), new(.34f,.055f,.25f),
            "Директор просил нарисовать дорогу в школу. Я нарисовал лес. Он только спросил, где я сворачиваю.", "page");
        foreach (var i in new[] { 0, 1, 2 })
        {
            var p = new Vector3(.66f, DistrictTop + .021f + .042f*i, .08f-i*.013f);
            var tilt = new Vector3(0, 8*i-6, 0);
            Block(desk, "BoundRegister", new(.27f,.042f,.343f), p, Surface("cloth", i == 1 ? "813732" : "30534d"), .004f, tilt);
            Block(desk, "Leaves", new(.267f,.033f,.341f), p + Vector3.Right*.004f, paper, .002f, tilt);
        }
        BatchSquareFurniture(desk, "headteacher-desk");
        SchoolButtonWalk(school);

        PublicShelf(school, "OfficeFiles", new(-5.91f,0,-.18f), 1.74f,1.56f,.38f,-90);
        SBox(school, body, "OfficeSafe", new(.48f, .94f, .58f), new(-3.15f,.47f,.83f), Surface("steel", "415150"));
        Block(school, "IronDoor", new(.036f,.84f,.52f), new(-3.4f,.48f,.83f), Surface("steel", "536666"));
        Tube(school, "SafeDial", new(-3.41f,.59f,.78f), new(-3.46f,.59f,.78f), .052f, brass);
        Tube(school, "SafeGrip", new(-3.436f,.45f,.68f), new(-3.436f,.45f,.841f), .019f, brass);
        Tube(school, "HandlePivot", new(-3.41f,.45f,.68f), new(-3.447f,.45f,.68f), .031f, brass);
        for (var i = -1; i <= 1; i++)
        {
            var at = new Vector3(-5.91f,1.5425f,-.18f + i*.54f);
            var award = new Node3D { Name = "Cup", Position = at, Scale = Vector3.One * (i == 0 ? 1f : .76f) };
            school.AddChild(award);
            Block(award, "Plinth", new(.19f,.069f,.19f), new(0,.0345f,0), dark);
            Part(award, "Chalice", Lathe("SchoolPrize",
                [new(0,.069f), new(.079f,.069f), new(.072f,.084f), new(.025f,.11f), new(.016f,.19f),
                 new(.075f,.224f),new(.114f,.309f),new(.12f,.365f), new(.114f,.365f), new(.107f,.314f),
                 new(.071f,.23f), new(0,.205f)], 32), Vector3.Zero, brass);
            var loop = CeramicSweep("SchoolPrizeHandle", [new(.058f,.218f,.007f), new(.148f,.29f,.007f),
                new(.155f,.346f,.008f), new(.112f,.34f,.007f)]);
            foreach (var sign in new[] { -90, 90 })
                Part(award, "Scroll", loop, Vector3.Zero, brass, new(0,sign,0));
            BatchSquareFurniture(award, "school-prize");
        }
    }

    private void SchoolButtonWalk(Node3D school)
    {
        var felt = SchoolPrint("needlework", .98f);
        felt.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        // The frame sits on the office side of the partition, clear of the safe.
        var frame = CivicSurfaceLibrary.FramedFace(school, "SewnWalk",
            new(-2.8f - SchoolPlan.Partition/2 - .026f, 1.69f, -1.38f), -90,
            new(1.728f,1.152f), felt, paper:false);
        BatchSquareFurniture(frame, "school-embroidery");

        // Trace the actual path in the 1536 x 1024 embroidery. Distances along
        // the cord drive both the sliding button and the three places to aim.
        Vector2[] path =
        [
            new(209,663), new(207,697), new(225,724), new(261,754), new(312,780),
            new(390,807), new(493,836), new(591,851), new(675,843), new(757,818),
            new(858,780), new(965,754), new(1050,738), new(1146,731), new(1214,728),
            new(1276,715), new(1334,692), new(1372,661), new(1379,642), new(1370,612)
        ];
        var cord = new Curve3D { BakeInterval=.004f };
        var yarn = Surface("cloth","a36d43");
        var seam = LessonGroup(frame, "RunningStitch", Vector3.Zero);
        for (var i=0; i<path.Length; i++)
        {
            var p = path[i];
            var point = new Vector3(p.X-768,512-p.Y,0)*.001125f + Vector3.Back*.008f;
            cord.AddPoint(point);
            if (i>0) Tube(seam,"Cord",cord.GetPointPosition(i-1),point,.0021f,yarn,8);
        }
        BatchSquareFurniture(seam,"school-button-cord");
        var button = LessonGroup(frame,"CoatButton",Vector3.Zero);
        var red = Surface("enamel","ac2019");
        var thread = Surface("cloth","ffe3a3");
        var hole = Surface("cloth","391913");
        Part(button,"RaisedRim",Lathe("SchoolCoatButton",
            [new(0,0),new(.036f,0),new(.041f,.005f),new(.041f,.014f),new(.038f,.018f),
             new(.032f,.018f),new(.028f,.011f),new(0,.011f)],32),Vector3.Zero,red,new(90,0,0));
        foreach (var side in new[]{-1,1})
        {
            foreach (var x in new[]{-.011f,.011f})
                Tube(button,"ButtonHole",new(x,side*.011f,.010f),new(x,side*.011f,.012f),.005f,hole,12);
            var z = .014f+side*.0016f;
            Tube(button,"Cross",new(-.011f,side*.011f,z),new(.011f,-side*.011f,z),.002f,thread,10);
        }
        BatchSquareFurniture(button,"school-coat-button");
        var length = cord.GetBakedLength();
        float[] stops = [0,cord.GetClosestOffset(cord.GetPointPosition(7)),length];
        string[] labels = ["К калитке", "Остановиться у ели", "К школьному крыльцу"];
        var targets = new InteractionTarget[stops.Length];
        int at=0, destination=2;
        float progress=0;
        Tween? slide=null;
        void SetDistance(float distance)
        {
            progress=distance;
            button.Position=cord.SampleBaked(distance)+Vector3.Back*.002f;
            button.Rotation=new(0,0,.24f-.83f*distance/length);
        }
        void Prompts()
        {
            for (var i=0;i<targets.Length;i++)
                targets[i].Prompt = i!=at ? labels[i] : destination==2 ?
                    "Проводить пуговицу в школу" : "Проводить пуговицу домой";
        }
        void MoveTo(int stop)
        {
            if (LifePlayer() is not {ModalOpen:false} player) return;
            if (stop==at) stop=destination;
            if (slide is not null && slide.IsValid()) slide.Kill();
            // Stopping under the fir mid-slide should resume in the same
            // direction, even if the player clicked the far end first.
            destination=stop==1 ? (progress<stops[1] ? 2 : 0) : 2-stop;
            at=stop;
            Prompts();
            UiFoley.PlayWorld(button,button.GlobalPosition,"strap",-17,3.8f,1.35f);
            if (player.ReducedMotion) SetDistance(stops[at]);
            else
            {
                slide=button.CreateTween();
                slide.TweenMethod(Callable.From<float>(SetDistance),progress,stops[at],
                    Mathf.Max(.12f,Mathf.Abs(stops[at]-progress)*1.12f))
                    .SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Sine);
            }
        }
        for (int i=0; i<stops.Length; i++)
        {
            int stop=i;
            targets[i]=ClassGamePiece(frame,"SewnWalk"+i,labels[i],
                new Vector3((i-1)*.576f,0,.029f),new(.575f,1.15f,.044f));
            targets[i].PresentationRepeat=()=>MoveTo(stop);
        }
        SetDistance(0);
        Prompts();
    }

    private void BuildSchoolWashroom(Node3D school, StaticBody3D body)
    {
        var room = new Node3D { Name = "SchoolWashroom", Position = new(3.85f, 0, -.92f) };
        school.AddChild(room);
        var china = Surface("ceramic");
        var metal = Surface("metal");
        var green = new StandardMaterial3D { AlbedoColor = new("78a59c"), Roughness = .35f };
        var grout = new StandardMaterial3D { AlbedoColor = new("ecdfc8"), Roughness = .89f };
        using var joints = new SurfaceTool();
        joints.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var (centre, width, yaw, cols) in new[] {
            (new Vector3(0,0,0), 1.94f, 0f, 8), (new Vector3(-.97f,0,1.87f), 3.74f, 90f, 15),
            (new Vector3(.97f,0,1.87f), 3.74f, -90f, 15) })
        {
            var pose = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(yaw)), centre);
            SBox(room, null, "TileWall", new(width,1.5f,.016f), pose * new Vector3(0,.75f,.008f), green, new(0,yaw,0));
            for (var i = 1; i < cols; i++)
                WorkshopMember(joints, pose * new Vector3(width*(i/(float)cols-.5f),.75f,.0166f),new(.004f,1.5f,.001f),pose.Basis);
            for (var j = 1; j <= 6; j++)
                WorkshopMember(joints, pose * new Vector3(0,.25f*j,.0174f),new(width,j == 6 ? .03f : .004f,.001f),pose.Basis);
        }
        SBox(room, null, "TileFloor", new(1.94f,.005f,3.74f), new(0,.004f,1.87f),
            new StandardMaterial3D { AlbedoColor = new("416059"), Roughness = .52f });
        for (var i = 1; i < 8; i++)
            WorkshopMember(joints, new(-.97f + i*.2425f,.007f,1.87f), new(.004f,.0008f,3.74f));
        for (var j = 1; j < 16; j++)
            WorkshopMember(joints, new(0,.008f,j*3.74f/16), new(1.94f,.0008f,.004f));
        Part(room, "Grout", joints.Commit(), Vector3.Zero, grout).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        BuildLowerBasin(room, "SchoolBasin", new(.952f,.007f,1.81f), -90);
        var bowl = Part(room, "Bowl", Lathe("SchoolBowl", [new(0,0),new(.138f,0),new(.137f,.035f),
            new(.09f,.156f),new(.099f,.194f),new(.167f,.24f),new(.192f,.32f),new(.188f,.39f),
            new(.146f,.39f),new(.139f,.334f),new(.091f,.246f),new(0,.233f)],32), new(0,.007f,.484f),china);
        bowl.Scale = new(1,1,1.34f);
        LowerContact(bowl);
        var seat = Part(room, "Seat", Lathe("SchoolSeat", [new(.143f,0),new(.185f,0),new(.192f,.009f),
            new(.188f,.021f),new(.145f,.023f),new(.139f,.014f),new(.143f,0)],32),
            new(0,.397f,.484f),Surface("plastic","e6d5bd"));
        seat.Scale = bowl.Scale;
        LowerContact(seat);
        SBox(school, body, "SchoolTank", new(.407f,.39f,.21f), new(3.85f,.585f,-.783f), china);
        Block(room, "TankCover", new(.429f,.035f,.235f), new(0,.7975f,.137f), china,.015f);
        Tube(room, "DrainButton", new(0,.815f,.131f),new(0,.826f,.131f),.034f,metal);
        Tube(room, "DownPipe", new(0,.18f,.123f),new(0,.39f,.123f),.036f,china);
        Tube(room, "Trap", new(0,.18f,.014f),new(0,.18f,.49f),.055f,china);
        Tube(room, "Supply", new(.324f,.363f,.01f),new(.324f,.363f,.118f),.014f,metal);
        Tube(room, "Valve", new(.324f,.363f,.117f),new(.324f,.363f,.154f),.031f,metal);
        Part(room,"BraidedHose",CeramicSweep("SchoolCisternSupply",
            [new(0,0,.009f),new(-.032f,-.059f,.009f),new(-.109f,-.025f,.009f),new(-.129f,.115f,.009f)]),
            new(.324f,.363f,.106f),metal);
        Tube(room, "RollPin", new(-.96f,.762f,.64f),new(-.78f,.762f,.64f),.012f,metal);
        Tube(room, "Roll",new(-.936f,.762f,.64f),new(-.821f,.762f,.64f),.064f,grout);
        SBox(room,null,"Paper",new(.114f,.143f,.002f),new(-.879f,.691f,.704f),grout);
        Tube(room, "TowelRod",new(-.86f,1.44f,1.58f),new(-.86f,1.44f,2.14f),.012f,metal);
        foreach(var z in new[] {1.58f,2.14f})
            Tube(room,"Hook",new(-.96f,1.44f,z),new(-.86f,1.44f,z),.015f,metal);
        CivicSurfaceLibrary.HangingTextile(room,"Towel",new(.34f,.537f),new(-.848f,1.17f,1.85f),
            Surface("cloth","dfbe84")).RotationDegrees = new(0,90,0);
        BatchSquareFurniture(room,"school-wash");
        FacilityLamp(room,"SchoolWashLight",new(0,3.46f,1.8f),"ffe6c3",.57f,4.2f);
    }

    private void BuildSchoolGym(Node3D school, StaticBody3D body)
    {
        const float x = 9.765f;
        var gym = new Node3D { Name = "SchoolGym", Position = new(x,0,0) };
        school.AddChild(gym);
        var paint = (StandardMaterial3D)CivicSurfaceLibrary.Parquet().Duplicate();
        paint.AlbedoColor = new("5adcbc");
        paint.Roughness = .36f;
        CivicSurfaceLibrary.Floor(gym,"PaintedGymFloor",new(3.77f,7.97f),new(0,.01f,-1.165f)).MaterialOverride = paint;
        var white = new StandardMaterial3D { AlbedoColor = new("f7efdb"), Roughness = .51f };
        var red = new StandardMaterial3D { AlbedoColor = new("cd4d36"), Roughness = .48f };
        var steel = Surface("steel","607474");
        var birch = Surface("wood","ffda90");
        void Stripe(float cx, float z, float w, float d, Material ink) =>
            SBox(gym,null,"CourtLine",new(w,.001f,d),new(cx,.011f,z),ink,shadow:false);
        Stripe(0,-4.88f,3.32f,.048f,white);
        Stripe(0,.55f,2.1f,.048f,white);
        Stripe(0,1.03f,.52f,.24f,red);
        foreach (var side in new[] {-1f, 1f})
        {
            Stripe(1.635f*side,-1.18f,.05f,7.35f,white);
            Stripe(1.022f*side,-2.16f,.046f,5.36f,white);
            for (var i = 0; i < 4; i++)
                Stripe(1.109f*side,-3.85f+.85f*i,.12f,.044f,red);
        }
        using var arc = new SurfaceTool();
        arc.Begin(Mesh.PrimitiveType.Triangles);
        void Point(int i,float r)
        {
            var a = Mathf.Pi*i/48f;
            arc.SetNormal(Vector3.Up);
            arc.AddVertex(new(r*Mathf.Cos(a),.012f,r*Mathf.Sin(a)+.575f));
        }
        for (var i = 0; i < 48; i++)
        {
            Point(i,1); Point(i,1.045f); Point(i+1,1.045f);
            Point(i,1); Point(i+1,1.045f); Point(i+1,1);
        }
        Part(gym,"PenaltyArc",arc.Commit(),Vector3.Zero,white).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;

        // Wall bars, including the offset upper rung. A pair of folded blue mats sits underneath.
        foreach (var z in new[] {-3.29f,-2.39f,-1.49f})
        {
            SBox(school,body,"LadderUpright",new(.122f,2.65f,.059f),new(8.06f,1.335f,z),birch);
            foreach (var y in new[] {.21f,2.49f})
                Block(gym,"Anchor",new(.144f,.068f,.063f),new(-1.814f,y,z),steel);
            Block(gym,"Offset",new(.441f,.095f,.061f),new(-1.51f,2.59f,z),birch);
            Tube(gym,"Brace",new(-1.71f,2.23f,z),new(-1.32f,2.56f,z),.023f,steel);
        }
        for (var i = 0; i < 12; i++)
        {
            var p = new Vector3(i == 11 ? -1.34f : -1.682f,i == 11 ? 2.59f : .223f+.205f*i,-2.39f);
            Tube(gym,"AshRung",p-Vector3.Back*.926f,p+Vector3.Back*.926f,.021f,birch,14);
        }
        for (var i = 0; i < 2; i++)
        {
            var p = new Vector3(-1.31f+.039f*i,.067f+.113f*i,-2.39f+.045f*i);
            var canvas = Surface("cloth",i == 0 ? "335777" : "4b7894");
            Block(gym,"CrashMat",new(.611f,.113f,1.898f),p,canvas,.04f);
            Block(gym,"Welt",new(.616f,.012f,1.876f),p,Surface("cloth","9ab6be"),.005f);
            foreach (var side in new[] {-1,1})
                Block(gym,"Strap",new(.037f,.043f,.17f),p+new Vector3(.311f,0,side*.627f),Surface("rubber","292b31"));
        }
        var bench = RuralPropModels.Bench(school,"GymBench",new(11.29f,.01f,-1.2f),-90,1.95f,false);
        AttachMemberContacts(bench,body);
        BatchSquareFurniture(bench,"school-side-bench");
        foreach (var z in new[] {-3f,.62f})
        {
            Tube(gym,"Pendant",new(0,5.93f,z),new(0,7.5f,z),.014f,steel);
            FacilityLamp(gym,"GymPendant",new(0,5.8f,z),"ffedc8",1.3f,7.4f);
        }

        // Brackets carry the backboard clear of the masonry. Regulation rim height.
        var board = Surface("plywood","f6ebce");
        var orange = new StandardMaterial3D { AlbedoColor = new("e45223"), Roughness=.36f };
        foreach (var sign in new[] { -1, 1 })
        {
            var bx = sign*.64f;
            Tube(gym,"Standoff",new(bx,3.73f,-5.15f),new(bx,3.73f,-4.77f),.032f,steel);
            Tube(gym,"Standoff",new(bx,3.08f,-5.15f),new(bx,3.08f,-4.77f),.032f,steel);
            Tube(gym,"Strut",new(bx,2.66f,-5.15f),new(bx,3.08f,-4.77f),.026f,steel);
            Block(gym,"Perimeter",new(.042f,1.045f,.004f),new(sign*.875f,3.418f,-4.725f),steel,.001f);
            Block(gym,"Perimeter",new(1.704f,.042f,.004f),new(0,3.418f+sign*.501f,-4.725f),steel,.001f);
            Block(gym,"Target",new(.04f,.445f,.004f),new(sign*.274f,3.27f,-4.725f),red,.001f);
            Block(gym,"Target",new(.508f,.04f,.004f),new(0,3.27f+sign*.202f,-4.725f),red,.001f);
            Tube(gym,"RimBrace",new(0,2.958f,-4.701f),new(sign*.14f,3.047f,-4.52f),.009f,orange);
        }
        Block(gym,"Backboard",new(1.8f,1.054f,.066f),new(0,3.418f,-4.76f),board,.012f);
        Block(gym,"Flange",new(.183f,.159f,.03f),new(0,3.013f,-4.711f),orange);
        Block(gym,"Bracket",new(.145f,.022f,.145f),new(0,3.049f,-4.626f),orange);
        var rim = new Vector3(0,3.05f,-4.33f);
        Part(gym,"Rim",new TorusMesh {InnerRadius=.225f,OuterRadius=.246f,Rings=48,RingSegments=10},rim,orange);
        BatchSquareFurniture(gym,"school-gym");
        var net = Part(gym,"KnottedNet",SchoolBasketNet(),rim,Surface("cloth","fffbec"));
        SchoolFreeThrow(gym,rim,net);
    }

    private static ArrayMesh SchoolBasketNet()
    {
        using var s = new SurfaceTool();
        s.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 Knot(int i,int level)
        {
            var phase = (i+.5f*(level%2))*Mathf.Tau/12f;
            var r = .235f-.018f*level;
            return new(r*Mathf.Cos(phase),-.082f*level,r*Mathf.Sin(phase));
        }
        for (var j = 0; j < 5; j++)
        for (var i = 0; i < 12; i++)
        for (var k = 0; k < 2; k++)
        {
            var a = Knot(i,j);
            var b = Knot(i + (j%2 == 0 ? -k : k),j+1);
            var y = (b-a).Normalized();
            var x = y.Cross(Vector3.Up).Normalized();
            WorkshopMember(s,(a+b)*.5f,new(.006f,a.DistanceTo(b)+.003f,.006f),new Basis(x,y,x.Cross(y)));
        }
        return s.Commit();
    }

    private void SchoolFreeThrow(Node3D gym, Vector3 rim, MeshInstance3D net)
    {
        var rest = new Vector3(0,.13f,-.11f);
        var ball = new Node3D { Name = "Basketball", Position = rest };
        gym.AddChild(ball);
        var leather = SchoolPrint("basketball", .74f);
        leather.Uv1Scale = new(3.8f,1.9f,1);
        Part(ball,"Leather",new SphereMesh {Radius=.119f,Height=.238f,RadialSegments=40,Rings=22},Vector3.Zero,leather);
        var rubber = new StandardMaterial3D { AlbedoColor = new("351f1a"), Roughness=.85f };
        void Channel(float radius, float offset, Vector3 rotation) =>
            Part(ball,"Groove",new TorusMesh {InnerRadius=radius-.002f,OuterRadius=radius+.002f,Rings=48,RingSegments=6},
                new(offset,0,0),rubber,rotation);
        Channel(.119f,0,new(90,0,0));
        Channel(.119f,0,new(0,0,90));
        Channel(.1f,.064f,new(0,0,90));
        Channel(.1f,-.064f,new(0,0,90));
        ball.RotationDegrees = new(0,21,17);
        var target = FacilityTarget("SchoolBasketball","urman.chapter1:local/square/school-basketball",
            "Подобрать мяч", gym,rest,new(.35f,.31f,.35f));
        var ray=(BoxShape3D)target.GetNode<CollisionShape3D>("SurfaceRay").Shape;
        var tracking=new Act1FacilityPresentation {Name="FreeThrow"};
        gym.AddChild(tracking);
        tracking.SetPhysicsProcess(false);
        var busy=false;
        var held=false;
        var streak=0;

        void ReturnBall()
        {
            held=false;
            tracking.SetPhysicsProcess(false);
            ball.Position=rest;
            ray.Size=new(.35f,.31f,.35f);
            target.GlobalPosition=gym.ToGlobal(rest);
            target.Prompt="Подобрать мяч";
        }

        // Aiming uses a small plane between the shooter and the backboard.
        // The rim itself is beyond the usual 2.7 m reach of a world action.
        static bool Marked(Vector3 feet) => Mathf.Abs(feet.X)<.31f && feet.Z>.36f && feet.Z<1.65f;
        static bool OnTarget(Vector3 feet, Vector3 aim)
        {
            var tolerance=Marked(feet) ? .36f : .21f;
            return Mathf.Abs(aim.X)<tolerance && Mathf.Abs(aim.Y-3.05f)<tolerance+.05f;
        }
        bool Aim(FirstPersonController player, out Vector3 feet, out Vector3 aim)
        {
            feet=gym.ToLocal(player.GlobalPosition);
            aim=Vector3.Zero;
            if(!FacilityExteriorActive || !gym.IsVisibleInTree() || player.ModalOpen || player.HasPhotoBookGrip
                || player.VehicleControlled || _carryCoordinator is { HeldItem:not null }
                || Mathf.Abs(feet.X)>1.43f || feet.Z is < -1.65f or > 2.34f || Mathf.Abs(feet.Y)>.72f
                || GetViewport().GetCamera3D() is not { } camera || !player.IsAncestorOf(camera))
                return false;
            var eye=gym.ToLocal(camera.GlobalPosition);
            var view=gym.GlobalBasis.Inverse()*camera.GlobalBasis;
            var forward=-view.Z;
            var towardHoop=(rim-eye).Normalized();
            var hand=eye+forward*.55f+view.X*.17f-view.Y*.20f;
            hand.Y=Mathf.Max(.17f,hand.Y);
            ball.Position=hand;
            target.GlobalPosition=gym.ToGlobal(eye+towardHoop*1.24f);
            if(forward.Z<-.1f)
                aim=eye+forward*((rim.Z-eye.Z)/forward.Z);
            target.Prompt=OnTarget(feet,aim)?"Бросить в кольцо":"Бросить в щит";
            return true;
        }

        tracking.Tick=delta=>
        {
            if(LifePlayer() is not { } player || !Aim(player,out _,out _)) ReturnBall();
        };
        target.PresentationRepeatAvailable=()=>FacilityExteriorActive && !busy;
        target.PresentationRepeat=()=>
        {
            if(busy || LifePlayer() is not { } player) return;
            if(!Aim(player,out var feet,out var aim)) { ReturnBall(); return; }
            if(!held)
            {
                held=true;
                ray.Size=new(.78f,.81f,.07f);
                tracking.SetPhysicsProcess(true);
                UiFoley.PlayWorld(ball,ball.GlobalPosition,"basket_floor",-13,11f,2f);
                player.NotifyTraversal("Целься в кольцо. С красной отметки легче.");
                return;
            }
            if(aim.Z>rim.Z+.1f || Mathf.Abs(aim.X)>2.6f || Mathf.Abs(aim.Y-rim.Y)>2.6f) return;
            var marked=Marked(feet);
            var hit=OnTarget(feet,aim);
            tracking.SetPhysicsProcess(false);
            held=false;
            busy = true;
            target.SetPresentationEnabled(false);
            var shot = ball.CreateTween();
            void Sound(string clip, float db)
            {
                if (FacilityExteriorActive)
                    UiFoley.PlayWorld(ball,ball.GlobalPosition,clip,db,11f,2f);
            }
            void Hint(string text)
            {
                if (FacilityExteriorActive && GodotObject.IsInstanceValid(player) && player.IsInsideTree()
                    && gym.ToLocal(player.GlobalPosition).Length() < 7f) player.NotifyTraversal(text);
            }

            // Each free-flight segment uses gravity. The rim, board and floor redirect the ball.
            var start = ball.Position;
            var spin = ball.Rotation.X;
            void Flight(Vector3 end, float seconds, float turns)
            {
                var a = start;
                var angle = spin;
                shot.TweenMethod(Callable.From<float>(u =>
                {
                    ball.Position = a.Lerp(end,u) + Vector3.Up*(4.905f*seconds*seconds*u*(1-u));
                    ball.Rotation = new(angle + turns*Mathf.Tau*u,.367f,.297f);
                }),0f,1f,seconds);
                start = end;
                spin += turns*Mathf.Tau;
            }

            var flight=Mathf.Clamp((start-rim).Length()*.17f+.28f,.91f,1.22f);
            if (hit)
            {
                Flight(rim,flight,1.6f);
                shot.TweenCallback(Callable.From(() =>
                {
                    Sound("basket_net",-6);
                    streak++;
                    Hint(streak==1?"Чисто в кольцо!":$"Подряд — {streak}!");
                    var swish = net.CreateTween();
                    swish.TweenProperty(net,"scale",new Vector3(1.09f,1.17f,1.09f),.10f);
                    swish.TweenProperty(net,"scale",Vector3.One,.42f).SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
                }));
                Flight(rim+Vector3.Down*.49f,.096f,.11f);
                Flight(new(0,rest.Y,-4.51f),.35f,.39f);
            }
            else
            {
                var dx = aim.X < 0 ? -.57f : .57f;
                Flight(new(dx,Mathf.Clamp(aim.Y,3.24f,3.78f),-4.607f),flight,1.58f);
                shot.TweenCallback(Callable.From(() =>
                {
                    Sound("hollow_board",-6);
                    streak=0;
                    Hint(marked?"Мимо. Целься в центр кольца.":"Мимо. Попробую с красной отметки.");
                }));
                Flight(new(dx,rest.Y,-3.96f),.52f,.54f);
            }
            foreach (var bounce in new[] { (z:-2.76f,time:.9f,db:-8f), (z:-1.55f,time:.64f,db:-12f),
                (z:-.73f,time:.43f,db:-16f), (z:-.31f,time:.27f,db:-20f) })
            {
                shot.TweenCallback(Callable.From(() => Sound("basket_floor",bounce.db)));
                Flight(new(start.X*.55f,rest.Y,bounce.z),bounce.time,bounce.time*1.7f);
            }
            shot.TweenProperty(ball,"position",rest,.31f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            shot.Parallel().TweenProperty(ball,"rotation:x",spin+1.68f,.31f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            shot.TweenCallback(Callable.From(() =>
            {
                ReturnBall();
                busy = false;
                target.SetPresentationEnabled(true);
            }));
        };
        target.SetPresentationEnabled(true);
    }
}
