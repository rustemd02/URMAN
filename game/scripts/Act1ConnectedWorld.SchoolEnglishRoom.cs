using Godot;
using static Urman.Godot.RuralPropGeometry;
using static Urman.Godot.RuralPropMaterials;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Floor-local coordinates. The clear end of the room is also the listening
    // area. The lesson dresses the teacher's table and the long wall separately.
    private void BuildEnglishRoom(Node3D upper, StaticBody3D body)
    {
        var lamps = new List<VisualInstance3D>();
        foreach (var z in new[] { -3.08f, .75f })
            ClassCeilingLight(upper, new(5.3f, 3.72f, z), lamps);
        EnglishTeachingWall(upper, lamps);
        lamps.Add(SchoolBounce(upper,new(6.38f,2.41f,-1.54f),1.45f,3.38f));
        lamps.Add(SchoolBounce(upper,new(6.76f,2.38f,1.06f),1.67f,2.73f));
        lamps.Add(SchoolBounce(upper,new(4.29f,2.61f,-1.4f),1.68f,3.85f));
        EnglishWindow(upper, 4.04f, false);
        EnglishWindow(upper, 6.52f, true);
        EnglishWardrobe(upper, body, -3.93f, false);
        EnglishWardrobe(upper, body, 1.91f, true);
        EnglishWritingTable(upper, body);

        // An 82 cm cross aisle between each pair of banks. The splayed
        // chairs at either end stay tucked inside the desk's span.
        for (var bank = 0; bank < 3; bank++)
        for (var row = 0; row < 2; row++)
        {
            var name = $"PupilDesk_English_{bank}{row}";
            var at = new Vector3(4.27f + row, 0, -4.11f + 2.02f * bank);
            ClassroomDesk(upper, body, name, at, -90, .74f, false);
            foreach (var side in new[] { -1, 1 })
            {
                bool pulledOut = (bank == 2 && side == 1 && row == 0) || (bank == 0 && side == -1 && row == 1);
                var seat = at + new Vector3(pulledOut ? -.445f : -.384f, 0, .30f * side);
                SChair(upper, name + (side < 0 ? "_Left" : "_Right"), seat, 90 + (pulledOut ? 9 * side : 0));
            }
        }
        EnglishLightSwitch(upper, lamps);
    }

    private static void EnglishWritingTable(Node3D upper, StaticBody3D body)
    {
        // Desk-local +Z faces the teacher. The near pedestal holds four
        // drawers. The chair fits the open bay between it and the far end.
        var desk = new Node3D { Name = "TeacherDesk_English", Position = new(6.72f, 0, 1.20f),
            RotationDegrees = new(0, 90, 0) };
        upper.AddChild(desk);
        var oak = Surface("plywood", "cd9b72");
        var walnut = Surface("wood", "a77352");
        var dark = Surface("wood", "764934");
        var brass = Surface("brass");
        Block(desk, "BullnoseTop", new(1.48f, .04f, .72f), new(0, .74f, 0), oak, .008f);
        Block(desk, "EdgeBeading", new(1.465f, .011f, .705f), new(0, .7145f, 0), dark, .004f);
        Block(desk, "End", new(.031f, .709f, .631f), new(.673f, .3545f, 0), walnut);
        Block(desk, "PedestalFoot", new(.402f, .065f, .555f), new(-.46f, .0325f, -.012f), dark);
        Block(desk, "Pedestal", new(.45f, .644f, .596f), new(-.46f, .387f, -.018f), walnut);
        Block(desk, "KneePanel", new(.895f, .515f, .028f), new(.211f, .4515f, -.272f), oak);
        AttachMemberContacts(desk, body);
        foreach (var y in new[] { .225f, .676f })
        {
            Block(desk, "PanelRail", new(.895f, .047f, .018f), new(.211f, y, -.295f), walnut, .004f);
            foreach (var x in new[] { -.18f, .61f })
                Tube(desk, "Cap", new(x, y, -.306f), new(x, y, -.304f), .006f, brass, 10);
        }
        for (int i = 0; i < 4; i++)
        {
            float y = .149f + i * .159f;
            Block(desk, "Drawer", new(.428f, .154f, .024f), new(-.46f, y, .292f), oak, .004f);
            foreach (var x in new[] { -.518f, -.402f })
                Tube(desk, "PullFoot", new(x, y, .304f), new(x, y, .336f), .007f, brass, 12);
            Tube(desk, "CurvedPull", new(-.524f, y, .336f), new(-.396f, y, .336f), .008f, brass, 14);
        }
        BatchSquareFurniture(desk, "english:teacher-writing-table");
        SChair(upper, "TeacherChair_English", new(7.384f, 0, .98f), -84);
    }

    // The light centre panel takes marker ink. Each darker enamel wing has
    // its own hinges, chalk rest and a little handwriting left from the lesson.
    private static void EnglishTeachingWall(Node3D upper, List<VisualInstance3D> lamps)
    {
        var board = new Node3D { Name = "TeachingWall_English", Position = new(7.72f, 1.57f, -1.60f),
            RotationDegrees = new(0, -90, 0) };
        upper.AddChild(board);
        var ivory = Surface("steel", "fffaf0");
        var frame = Surface("metal");
        var slate = Surface("concrete", "294543");
        var white = new StandardMaterial3D { AlbedoColor = new("f3efe0"), Roughness = .40f };
        var graphite = Surface("rubber");
        var chalk = Surface("concrete", "ffffef");
        foreach (var side in new[] { -1, 0, 1 })
        {
            float cx = side * 1.455f;
            float w = side == 0 ? 1.93f : .958f;
            Block(board, "Frame", new(w, 1.195f, .047f), new(cx, 0, .0235f), frame, .007f);
            Block(board, "WritingSurface", new(w-.038f, 1.157f, .009f), new(cx, 0, .0515f),
                side == 0 ? white : slate, .003f);
            Block(board, "MarkerTray", new(w-.046f, .012f, .111f), new(cx, -.584f, .102f), ivory, .003f);
            Block(board, "TrayLip", new(w-.046f, .026f, .008f), new(cx, -.575f, .155f), ivory, .002f);
            if (side == 0) continue;
            foreach (var y in new[] { -.435f, .435f })
            {
                var joint = new Vector3(.9705f * side, y, .059f);
                Tube(board, "Pivot", joint - Vector3.Up*.052f, joint + Vector3.Up*.052f, .009f, frame, 12);
                foreach (var sign in new[] { -1, 1 })
                    Block(board, "HingeLeaf", new(.039f, .043f, .005f),
                        joint + new Vector3(.023f*sign, .023f*sign, -.0015f), frame, .001f);
            }
            foreach (var offset in new[] { -.565f, .565f })
            {
                float x = side * .961f + offset;
                Tube(board, "LightArm", new(x,.885f,0), new(x,.885f,.383f), .012f, ivory);
                Tube(board, "LightBrace", new(x,.738f,0), new(x,.885f,.218f), .009f, ivory);
                Block(board, "Mount", new(.057f,.205f,.019f), new(x,.814f,.0095f), ivory, .003f);
            }
            Block(board, "Reflector", new(1.70f,.084f,.15f), new(side*.961f,.852f,.388f), ivory);
            for (int line = 0; line < 2; line++)
            {
                var pos = new Vector3(side*.961f, .802f, .359f + line*.051f);
                lamps.Add(Tube(board, "BoardTube", pos - Vector3.Right*.8f, pos + Vector3.Right*.8f,
                    .017f, OfficeGlow("fff6df", 1.45f), 12));
            }
        }
        Tube(board, "Conduit", new(-1.536f, .99f, .014f), new(1.536f, .99f, .014f), .008f, ivory);
        Tube(board, "Conduit", new(1.526f,.89f,.014f), new(1.526f,2.15f,.014f), .008f, ivory);
        Tube(board, "Conduit", new(-1.526f,.89f,.014f), new(-1.526f,.99f,.014f), .008f, ivory);
        Block(board, "JunctionBox", new(.078f,.078f,.042f), new(1.526f,.99f,.021f), ivory);
        Tube(board, "Marker", new(-.58f,-.57f,.102f), new(-.475f,-.57f,.104f), .008f, ivory, 12);
        Tube(board, "MarkerCap", new(-.476f,-.57f,.104f), new(-.445f,-.57f,.105f), .009f, graphite, 12);
        Tube(board, "Chalk", new(1.23f,-.571f,.119f), new(1.296f,-.571f,.111f), .007f, chalk, 12);
        Block(board, "Felt", new(.125f,.011f,.056f), new(-1.52f,-.5725f,.106f), graphite, .003f);
        Block(board, "GrassGreenEraser", new(.126f,.029f,.058f), new(-1.52f,-.5525f,.106f), Surface("cloth","a9c453"));
        BatchSquareFurniture(board, "english:teaching-wall");

        void Ink(string words, float x, float y, float height, string tint, float roll)
        {
            board.AddChild(new Label3D { Name = "Lesson", Text = words, Font = UrmanUiTheme.HandFont,
                FontSize = 84, PixelSize = height / 84, Position = new(x, y, .058f),
                RotationDegrees = new(0, 0, roll), Shaded = true, DoubleSided = false,
                OutlineSize = 0, Modulate = new(tint) });
        }
        Ink("The Wrong Season", 0, .35f, .153f, "234766", .7f);
        Ink("What did she bring home?", -.035f, .045f, .128f, "234766", -.55f);
        Ink("I think it was … because …", .012f, -.30f, .115f, "895348", 1.3f);
        Ink("October", -1.46f, .35f, .13f, "fff4b8", 2);
        Ink("spring\nsummer\nautumn\nwinter", -1.48f, -.125f, .123f, "f6f7ee", -.8f);
        Ink("bring    brought\nleave     left\nfind     found", 1.45f, .143f, .098f, "f6f7ee", 1);
        Ink("Listen twice.", 1.46f, -.316f, .117f, "fff4b8", -2);
    }

    private static void EnglishWardrobe(Node3D upper, StaticBody3D body, float z, bool byDoor)
    {
        var cabinet = new Node3D { Name = byDoor ? "EnglishCoats" : "EnglishResources",
            Position = new(3.070f, 0, z), RotationDegrees = new(0, 90, 0) };
        upper.AddChild(cabinet);
        var oak = Surface("plywood", "b68758");
        var maple = Surface("plywood", "ffd491");
        var brown = Surface("wood", "a27247");
        var dark = Surface("wood", "6e4733");
        var knob = Surface("steel", "39291e");
        var brass = Surface("brass");
        Block(cabinet, "ToeKick", new(1.46f, .084f, .318f), new(0,.042f,-.01f), dark);
        Block(cabinet, "Carcase", new(1.513f, 1.918f, .345f), new(0,1.043f,-.014f), brown);
        Block(cabinet, "CrownBead", new(1.527f, .021f, .379f), new(0,2.0125f,0), maple, .004f);
        Block(cabinet, "Cornice", new(1.55f, .041f, .397f), new(0,2.0435f,.010f), oak, .008f);
        body.AddChild(new CollisionShape3D { Name = "EnglishCabinetContact", Position = new(3.070f, 1.032f, z),
            Shape = new BoxShape3D { Size = new(.38f, 2.064f, 1.513f) } });
        var turning = Lathe("english-maple-post", [
            new(0,0), new(.021f,0), new(.021f,.031f), new(.015f,.039f), new(.013f,.064f),
            new(.017f,.078f), new(.017f,.088f), new(.012f,.094f), new(.012f,1.402f),
            new(.018f,1.407f), new(.018f,1.418f), new(.012f,1.421f), new(.021f,1.441f),
            new(.022f,1.452f), new(.012f,1.47f), new(.018f,1.479f), new(.018f,1.493f), new(0,1.493f)], 14);
        var pull = Lathe("english-maple-pull", [new(0,0), new(.024f,0), new(.024f,.005f),
            new(.009f,.009f),new(.009f,.02f),new(.018f,.024f),new(.020f,.034f),new(.015f,.04f),new(0,.042f)], 16);
        // A broad golden semicircle split between the leaves. The fillets
        // curl into the veneer, rather than a texture painted across the seam.
        var arch = StairFabric(24,8,(u,v) =>
        {
            float angle = u * (Mathf.Pi*.5f - .008f);
            float radius = .310f + v*.051f;
            float relief = .009f * Mathf.Min(1, Mathf.Min(v,1-v)*8) + .002f * Mathf.Sin(v*Mathf.Pi);
            return new(radius*Mathf.Cos(angle), radius*Mathf.Sin(angle), relief);
        });
        var band = (StandardMaterial3D)maple.Duplicate();
        band.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        foreach (var centre in new[] { -.376f,.376f })
        foreach (var side in new[] { -1, 1 })
        {
            Block(cabinet, "DoorLeaf", new(.371f, 1.887f, .022f), new(centre+side*.188f,1.044f,.1695f), oak, .003f);
            var quadrant = Part(cabinet, "Arch", arch, new(centre,1.619f,.1804f), band);
            quadrant.Scale = new(side,1,1);
            Part(cabinet, "TurnedFillet", turning, new(centre + side*.336f,.126f,.181f), maple);
            var p = new Vector3(centre + side*.032f,1.034f,.1805f);
            Part(cabinet, "Knob", pull, p, knob, new(90,0,0));
            Tube(cabinet, "Escutcheon", p + Vector3.Back*.042f, p + Vector3.Back*.0435f, .006f, brass, 12);
            foreach (var y in new[] { .267f,1.37f,1.866f })
            {
                var joint = new Vector3(centre + side*.374f,y,.179f);
                Tube(cabinet, "Pivot", joint-Vector3.Up*.024f, joint+Vector3.Up*.024f, .004f, brass, 10);
            }
        }
        BatchSquareFurniture(cabinet, "english:paired-arches");
        if (!byDoor) return;
        // A classroom in-joke from the teacher's handout, with fictitious
        // progress marks. No dates, surnames or copies of personal records.
        var sheet = new Node3D { Name = "IfTheTermWereOver", Position = new(-.536f,1.382f,.1815f),
            RotationDegrees = new(0, 0, -3f) };
        cabinet.AddChild(sheet);
        var paper = new StandardMaterial3D { AlbedoColor = new("fff9e8"), Roughness = .91f };
        var grid = Surface("steel","918e9d");
        Block(sheet, "Sheet", new(.292f,.202f,.001f), Vector3.Zero, paper, .0002f);
        for (int row = 0; row <= 5; row++)
            Block(sheet, "Rule", new(.25f,.00065f,.0002f), new(0,.042f-row*.022f,.0006f), grid, .00005f);
        for (int col = 0; col <= 4; col++)
            Block(sheet, "Column", new(.00065f,.11f,.0002f), new(-.125f+col*.0625f,-.013f,.0006f), grid, .00005f);
        foreach (var side in new[] { -1, 1 })
            Tube(sheet, "Pin", new(side*.134f,.091f,0), new(side*.134f,.091f,.004f), .0038f, Surface("enamel","cb6650"), 10);
        void Note(string words, float x, float y, float height, string tint)
        {
            sheet.AddChild(new Label3D { Name = "Form", Font = UrmanUiTheme.HandFont,
                FontSize = 48, PixelSize = height / 48, Position = new(x,y,.00094f),
                Text = words, OutlineSize = 0, DoubleSided = false, Shaded = true, Modulate = new(tint) });
        }
        Note("If the Term Were Over Today…", 0, .068f, .020f, "474276");
        Note("A little more practice!", .014f, -.082f, .015f, "b04443");
        string[] columns = ["Name\nTom\nAnn\nMax\nKate", "Reading\n5\n4\n5\n5",
            "Listening\n4\n5\n5\n4", "Speaking\n5\n5\n4\n5"];
        for (int i = 0; i < columns.Length; i++)
            Note(columns[i], -.09375f+i*.0625f, -.013f, .0167f, "49516c");
        BatchSquareFurniture(sheet, "english:progress");
    }

    private static void EnglishWindow(Node3D upper, float x, bool east)
    {
        BatchSquareFurniture(RuralPropModels.Radiator(upper, "EnglishRadiator", new(x,.13f,-5.02f)), "school-radiator:1.1");
        var curtains = new Node3D { Name = "EnglishDrapes", Position = new(x,0,-4.986f) };
        upper.AddChild(curtains);
        var metal = Surface("brass");
        var fabric = Surface("velvet");
        Tube(curtains, "Pole", new(-.982f,3.126f,0), new(.982f,3.126f,0), .017f, metal);
        foreach (var side in new[] { -1,1 })
        {
            float cx = .80f*side;
            Tube(curtains, "WallBracket", new(cx,3.126f,-.164f), new(cx,3.126f,0), .012f, metal, 12);
            Tube(curtains, "EndCap", new(.959f*side,3.126f,0), new(.995f*side,3.126f,0), .028f, metal);
            SCurtain(curtains, "BurgundyDrape", new(cx,2.015f,0), .347f,2.16f,fabric);
            for (int ring = 0; ring < 6; ring++)
            {
                var centre = new Vector3(cx+(ring-2.5f)*.067f,3.119f,0);
                Part(curtains, "BrassRing", new TorusMesh { InnerRadius = .022f, OuterRadius = .028f,
                    RingSegments = 12, Rings = 8 }, centre, metal, new(0,0,90));
            }
        }
        BatchSquareFurniture(curtains, "english:window");
        EnglishCyclamen(upper, new(x+(east ? -.28f : .33f),.885f,-5.059f), east);
    }

    private static void EnglishCyclamen(Node3D upper, Vector3 at, bool rose)
    {
        var pot = new Node3D { Name = "EnglishCyclamen", Position = at, RotationDegrees = new(0, rose ? 15 : -55, 0) };
        upper.AddChild(pot);
        var ivory = Surface("ceramic");
        var rim = Surface("enamel","356177");
        var green = Surface("cloth","43663e");
        var pale = Surface("cloth","6e8b47");
        var pink = Surface("cloth", rose ? "ce465b" : "ffbcaf");
        Part(pot, "Saucer", Lathe("english-saucer", [new(0,0),new(.064f,0),new(.087f,.019f),
            new(.087f,.024f),new(.083f,.024f),new(.068f,.011f),new(0,.011f)],24), Vector3.Zero, ivory);
        Part(pot, "Bowl", Lathe("english-planter", [new(0,.011f),new(.058f,.011f),new(.08f,.142f),
            new(.087f,.145f),new(.087f,.158f),new(.077f,.158f),new(.074f,.136f),new(0,.136f)],24), Vector3.Zero, ivory);
        Tube(pot,"BlueStripe",new(0,.146f,0),new(0,.151f,0),.0875f,rim,24);
        Tube(pot,"Earth",new(0,.136f,0),new(0,.141f,0),.074f,Surface("concrete","30221c"),20);

        var leaf = StairFabric(8,9,(u,v) =>
        {
            float t = u*2-1;
            float width = .045f * Mathf.Pow(Mathf.Sin(Mathf.Pi * (.006f+.988f*v)), .58f);
            return new(t*width, .013f*t*t+.029f*Mathf.Sin(v*Mathf.Pi)-.035f*v, .103f*v);
        });
        var petal = StairFabric(5,8,(u,v) =>
        {
            float t = u*2-1;
            return new(t*.012f*Mathf.Sin(.12f+v*2.99f), .052f*v, .012f*v+.01f*t*t+.012f*Mathf.Sin(v*Mathf.Pi));
        });
        for (int i=0; i<14; i++)
        {
            float yaw = 137.5f*i;
            var basePoint = new Vector3(0,.139f,0);
            var tip = new Vector3(0,.207f+.023f*(i%3),.071f).Rotated(Vector3.Up,Mathf.DegToRad(yaw));
            Tube(pot,"Stem",basePoint,tip,.0025f,green,6);
            Part(pot,"HeartLeaf",leaf,tip,i%4==0 ? pale : green, new(-10+8*(i%4),yaw,0));
            if (i%2==0) continue;
            var bud = new Vector3(0,.315f+.021f*(i%4),.088f).Rotated(Vector3.Up,Mathf.DegToRad(yaw));
            Tube(pot,"BudStem",basePoint,bud,.002f,green,6);
            for (int j=0; j<5; j++)
                Part(pot,"Petal",petal,bud,pink,new(-8f,yaw+72*j,0));
        }
        BatchSquareFurniture(pot, "english:cyclamen");
    }

    // The closed leaf runs along local +Z, from its hinge at z=0. The
    // corridor sees the -X side. Keep the two paper cut-outs on the hinge.
    private static void EnglishSnowflakes(Node3D hinge)
    {
        var paper = new StandardMaterial3D { AlbedoColor = new("fffef3"), Roughness = .95f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        var pin = Surface("enamel", "be3b34");
        void Flake(Vector3 centre, float radius, float roll, bool forked)
        {
            // Trace a folded 30 degree sector, then unfold it about the six
            // creases. The gap between branches shows the timber through it.
            Vector2[] edge = [new(0,0), new(.093f,.165f), new(.081f,.196f), new(.133f,.294f),
                new(.164f,.294f), new(.235f,.411f), new(.138f,.405f), new(.13f,.365f),
                new(.059f,.303f), new(.046f,.522f), new(.215f,.682f), new(.206f,.763f),
                new(.046f,.641f), new(.039f,.796f), new(forked ? .112f : .059f,.865f), new(0,1)];
            int[] indices = Geometry2D.TriangulatePolygon(edge);
            using var cut = new SurfaceTool();
            cut.Begin(Mesh.PrimitiveType.Triangles);
            for (int i=0; i<6; i++)
            foreach (int side in new[] { -1, 1 })
            {
                for (int k=0; k<indices.Length; k++)
                {
                    int j = side < 0 ? indices.Length-1-k : k;
                    var point = edge[indices[j]];
                    var uv = new Vector2(point.X*side, point.Y).Rotated(Mathf.DegToRad(roll + i*60));
                    cut.SetUV(uv*.5f+Vector2.One*.5f);
                    cut.SetNormal(Vector3.Left);
                    cut.AddVertex(new(-point.X*.009f,uv.Y*radius,uv.X*radius));
                }
            }
            Part(hinge, "FoldedSnowflake", cut.Commit(), centre, paper);
            Tube(hinge, "PaperFastener", centre+Vector3.Right*.004f, centre+Vector3.Left*.004f, .006f, pin, 12);
        }
        Flake(new(-.058f,1.643f,.296f), .152f, 4, true);
        Flake(new(-.058f,1.380f,.575f), .115f, -13, false);
    }

    private void EnglishLightSwitch(Node3D upper, List<VisualInstance3D> lamps)
    {
        var plate = new Vector3(6.256f,1.28f,2.806f);
        var ivory = Surface("ceramic");
        Block(upper,"EnglishSwitchPlate",new(.095f,.122f,.028f),plate,ivory);
        var lever = Block(upper,"EnglishRocker",new(.052f,.068f,.02f),
            plate + Vector3.Forward*.021f,ivory,.004f,new(-12,0,0));
        foreach (var side in new[] { -1,1 })
        {
            var p = plate + Vector3.Up*(.048f*side);
            Tube(upper,"EnglishSwitchScrew",p+Vector3.Forward*.014f,p+Vector3.Forward*.015f,.003f,Surface("brass"),10);
        }
        var target = FacilityTarget("EnglishSwitch", "urman.chapter1:local/square/school/english/light",
            "Turn off the lights", upper, plate + Vector3.Forward*.085f, new(.30f,.32f,.22f));
        bool on = true;
        target.PresentationRepeatAvailable = () => FacilityExteriorActive;
        target.PresentationRepeat = () =>
        {
            on = !on;
            foreach (var lamp in lamps)
                if (GodotObject.IsInstanceValid(lamp)) lamp.Visible = on;
            lever.RotationDegrees = new(on ? -12 : 12,0,0);
            target.Prompt = on ? "Turn off the lights" : "Turn on the lights";
            UiFoley.PlayWorld(this, target.GlobalPosition, "ui_click");
        };
    }
}
