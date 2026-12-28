using Godot;
using static Urman.Godot.RuralPropGeometry;
using static Urman.Godot.RuralPropMaterials;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Floor-local coordinates. Pupils face east (+X) so daylight falls from
    // the left. Three banks, two desks each, leave two cross aisles to the
    // windows and a clear strip across both classroom entrances.
    private void BuildSchoolClassrooms(Node3D upper, StaticBody3D body)
    {
        FurnishClass(-11.65f, -7.38f, -10.52f, -8.51f, true);
        FurnishClass(-7.22f, -2.88f, -6.12f, -3.98f, false);

        void FurnishClass(float west, float east, float left, float right, bool primary)
        {
            var id = primary ? "Primary" : "Tatar";
            var cx = (west + east) / 2;
            var fittings = new List<VisualInstance3D>();
            foreach (var window in new[] { left, right })
                ClassWindow(upper, window, primary, window == left);
            foreach (var z in new[] { -3.08f, .75f })
                ClassCeilingLight(upper, new(cx, 3.7f, z), fittings);
            SchoolWritingBoard(upper, east, id, primary, fittings);
            fittings.Add(SchoolBounce(upper,new(east-1.42f,2.52f,-1.19f),1.45f,3.62f));
            fittings.Add(SchoolBounce(upper,new(east-1.35f,2.34f,1.3f),1.06f,2.74f));
            SquareLightSwitch(upper, id + "Switch", "school/" + id + "/light",
                new(west + .95f, 1.28f, 2.806f), fittings);

            var teacher = new Vector3(east - .78f, 0, -3.78f);
            var desk = ClassroomDesk(upper, body, "TeacherDesk_" + id, teacher, 90, .74f, true);
            CivicPropLibrary.DressDesk(desk, "TeacherDesk_" + id, .74f);
            SChair(upper, "TeacherChair_" + id, teacher + new Vector3(.48f, 0, 0), -90);
            BatchSquareFurniture(RuralPropModels.Cup(desk, "TeaCup", new(-.46f, .74f, .05f)), "school-cup");

            for (var bank = 0; bank < 3; bank++)
            for (var row = 0; row < 2; row++)
            {
                var place = new Vector3(east - 1.70f - row * 1.15f, 0, -3.64f + bank * 2.12f);
                var height = primary ? .68f : .74f;
                var name = $"PupilDesk_{id}_{bank}{row}";
                var pupil = ClassroomDesk(upper, body, name, place, -90, height, false);
                CivicPropLibrary.DressDesk(pupil, name, height);
                for (var side = -1; side <= 1; side += 2)
                    SChair(upper, name + (side < 0 ? "_Left" : "_Right"),
                        place + new Vector3(-.46f, 0, .30f * side),
                        90 + (bank == 2 && side == 1 && row == 0 ? 8 : 0));
                if (bank != 0 || row == 0)
                    ClassSketchbook(pupil, height, bank * 2 + row, primary);
            }

            // The broad back wall carries the work children can reach from
            // the entrance. The door swings into the middle of the room.
            PublicShelf(upper, "ReadingShelf_" + id, new(west + .19f, 0, -1.6f), 1.32f, 1.48f, .32f, -90);
            SchoolCupboard(upper, body, west, primary);
            if (primary)
            {
                PrimaryDrawings(upper, west);
                WordMagnets(upper, east);
            }
            else
            {
                SPicture(upper, "Map_Tatar", new(west + .03f, 1.64f, .92f), 90, new(1.59f, 1.04f), null, "a8b59a");
                ForestPuzzle(upper, east);
            }
        }
    }

    private static Node3D ClassroomDesk(Node3D upper, StaticBody3D body, string name, Vector3 at, float yaw,
        float height, bool teacher)
    {
        var desk = RuralPropModels.Desk(upper, name, at, yaw, 1.20f, teacher ? .62f : .54f, height);
        AttachMemberContacts(desk, body);
        if (!teacher)
        {
            var metal = Surface("steel", "343c38");
            foreach (var x in new[] { -.566f, .566f })
            {
                var top = new Vector3(x, height - .033f, .043f);
                var bend = top + Vector3.Down * .088f;
                Tube(desk, "BagHook", top, bend, .005f, metal, 8);
                foreach (var side in new[] { -1f, 1f })
                {
                    var elbow = bend + Vector3.Back * .032f * side;
                    Tube(desk, "HookBend", bend, elbow, .005f, metal, 8);
                    Tube(desk, "HookTip", elbow, elbow + Vector3.Up * .024f, .005f, metal, 8);
                }
            }
        }
        BatchSquareFurniture(desk, teacher ? "teacher:120" : height < .7f ? "pupil:68" : "pupil:74");
        return desk;
    }

    private static void ClassSketchbook(Node3D desk, float h, int index, bool primary)
    {
        // Leave the opposite place setting free for the imported notebook
        // or pen set, which has a different footprint for each desk.
        var book = new Node3D { Name = "Sketchbook", Position = new(index == 3 ? -.29f : .29f, h, 0),
            RotationDegrees = new(0, index * 6 - 13, 0) };
        desk.AddChild(book);
        var tint = index % 3 == 0 ? "557477" : primary ? "ab4835" : "324d71";
        Block(book, "Cover", new(.286f, .003f, .198f), new(0, .0015f, 0), Surface("cloth", tint), .001f);
        foreach (var x in new[] { -.069f, .069f })
            Block(book, "Pages", new(.135f, .009f, .187f), new(x, .0075f, 0), Surface("concrete", "fff8e4"), .001f);
        var paper = CivicSurfaceLibrary.Face("children_drawings_v1_atlas.png", 2, 2, (index + (primary ? 0 : 1)) % 3);
        CivicSurfaceLibrary.Paper(book, "ForestStudy", new(.112f, .116f), new(-.068f, .013f, -.017f), paper)
            .RotationDegrees = new(-90, 0, 0);
        for (var n = 0; n < 8; n++)
            Part(book, "Rule", RuralPropGeometry.Box(new(.107f, .0005f, .0006f)), new(.069f, .0123f, n * .017f - .065f),
                Surface("steel", "738b9a"));
        Tube(book, "Pencil", new(.037f, .0165f, .058f), new(.104f, .0165f, -.068f),
            .004f, Surface("wood", "cd7023"), 6);
        BatchSquareFurniture(book, "school:sketch");
    }

    private static void SchoolCupboard(Node3D upper, StaticBody3D body, float west, bool primary)
    {
        var cabinet = new Node3D { Name = primary ? "PrimaryCupboard" : "TatarCupboard",
            Position = new(west + .215f, 0, -3.50f), RotationDegrees = new(0, 90, 0) };
        upper.AddChild(cabinet);
        var oak = Surface("wood", "cb935c");
        var honey = Surface("plywood", "f9ce87");
        var walnut = Surface("wood", "6b4026");
        var bounds = new Vector3(1.86f, 1.94f, .38f);
        Block(cabinet, "Carcass", bounds, new(0, .97f, 0), walnut);
        body.AddChild(new CollisionShape3D { Position = cabinet.Position + Vector3.Up * .97f,
            RotationDegrees = cabinet.RotationDegrees, Shape = new BoxShape3D { Size = bounds } });
        foreach (var centre in new[] { -.46f, .46f })
        {
            foreach (var sign in new[] { -1f, 1f })
            {
                Block(cabinet, "Door", new(.451f, 1.82f, .019f), new(centre + sign * .229f, .99f, .199f), oak, .003f);
                var handle = new Vector3(centre + sign * .04f, .985f, .207f);
                Tube(cabinet, "Knob", handle, handle + Vector3.Back * .03f, .019f, walnut, 12);
            }
            // Flat golden arch mouldings echo the hand-built cupboards in No. 18.
            for (var n = 0; n < 18; n++)
            {
                var angle = (n + .5f) * Mathf.Pi / 18;
                var p = new Vector3(centre + .412f * Mathf.Cos(angle), 1.423f + .412f * Mathf.Sin(angle), .215f);
                Part(cabinet, "Arch", ChamferBox(new(.079f, .062f, .014f), .001f), p, honey,
                    new(0, 0, Mathf.RadToDeg(angle) - 90));
            }
        }
        foreach (var x in new[] { -.883f, 0f, .883f })
            Tube(cabinet, "Post", new(x, .08f, .215f), new(x, 1.434f, .215f), .02f, honey, 12);
        BatchSquareFurniture(cabinet, "school:arch-cupboard");
    }

    private static void ClassWindow(Node3D upper, float x, bool primary, bool flower)
    {
        BatchSquareFurniture(RuralPropModels.Radiator(upper, "ClassRadiator", new(x, .13f, -5.02f)), "school-radiator:1.1");
        var rail = Surface("metal");
        Tube(upper, "ClassRail", new(x - .89f, 3.11f, -4.98f), new(x + .89f, 3.11f, -4.98f), .016f, rail);
        foreach (var offset in new[] { -.73f, .73f })
        {
            Tube(upper, "ClassBracket", new(x + offset, 3.11f, -5.15f), new(x + offset, 3.11f, -4.98f), .015f, rail);
            SCurtain(upper, "SideDrape", new(x + offset, 2f, -4.98f), .32f, 2.22f, Surface("curtain", "f8eddc"));
        }
        SCurtain(upper, "Valance", new(x, 2.991f, -4.825f), 1.79f, .25f,
            Surface("curtain", primary ? "c38350" : "788657"));
        if (!flower) return;
        var pot = new Node3D { Name = "SillGeranium", Position = new(x + .3f, .885f, -5.08f) };
        upper.AddChild(pot);
        Part(pot, "Planter", Lathe("class-pot",
            [new(0,0), new(.051f,0), new(.072f,.104f), new(.078f,.105f), new(.078f,.133f), new(.068f,.133f), new(.067f,.112f), new(0,.112f)], 18),
            Vector3.Zero, Surface("earthenware", "cd7657"));
        var green = Surface("cloth", "548644");
        var petals = Surface("cloth", "cc3f38");
        for (var i = 0; i < 9; i++)
        {
            var angle = i * 137.5f;
            var tip = new Vector3(.10f, .206f + .044f * (i % 3), 0).Rotated(Vector3.Up, Mathf.DegToRad(angle));
            Tube(pot, "Stem", new(0, .112f, 0), tip, .003f, green, 6);
            Part(pot, "Leaf", BowedPanel(.086f,.072f,.002f,.031f,.009f), tip, green, new(-61, angle, 0));
            if (i % 3 != 2) continue;
            var bud = tip + Vector3.Up * .078f;
            Tube(pot, "Stem", tip, bud, .002f, green, 6);
            for (var j = 0; j < 5; j++)
            {
                var petal = bud + Vector3.Right.Rotated(Vector3.Up, j * Mathf.Tau / 5) * .017f;
                Part(pot, "Bloom", BowedPanel(.03f, .032f, .002f, .013f, .005f), petal, petals, new(-42, j * 72, 0));
            }
        }
        BatchSquareFurniture(pot, "school:sill-geranium");
    }

    private static void ClassCeilingLight(Node3D upper, Vector3 centre, List<VisualInstance3D> fittings)
    {
        SBox(upper, null, "SchoolBatten", new(1.22f, .086f, .30f), centre + Vector3.Down * .043f, Surface("steel", "ece4dc"), shadow:false);
        fittings.Add(SBox(upper, null, "FrostedCover", new(1.17f, .024f, .268f),
            centre + Vector3.Down * .098f, OfficeGlow("fff4db", 1.3f), shadow:false));
        var cone = new SpotLight3D
        {
            Name = "FrostedLight", RotationDegrees = new(-90, 0, 0), Position = centre + Vector3.Down * .119f,
            LightColor = new("ffe4ba"), LightEnergy = 2.85f, LightSize = .14f, LightSpecular = .36f,
            SpotRange = 4.65f, SpotAngle = 44f, SpotAngleAttenuation = .60f,
            DistanceFadeEnabled = true, DistanceFadeBegin = 25f, DistanceFadeLength = 6f
        };
        upper.AddChild(cone);
        fittings.Add(cone);
    }

    private void SchoolWritingBoard(Node3D upper, float east, string id, bool primary, List<VisualInstance3D> fittings)
    {
        var board = new Node3D { Name = "TeachingWall_" + id, Position = new(east, 1.55f, -1.32f),
            RotationDegrees = new(0, -90, 0) };
        upper.AddChild(board);
        var ivory = Surface("steel", "f9f1d8");
        var rail = Surface("metal");
        Block(board, "Board", new(3.12f, 1.15f, .046f), new(0, 0, .023f), rail);
        if (primary)
        {
            for (var side = 0; side < 2; side++)
            {
                var art = SchoolPrint("repair");
                art.Uv1Scale = new(.994f,.494f,1);
                art.Uv1Offset = new(.003f,.003f + .5f * side,0);
                Part(board, "ChalkDrawing", new QuadMesh { Size = new(1.54f,1.105f) },
                    new((side-.5f)*1.54f,0,.047f),art);
            }
        }
        else
            Part(board, "Chalk", new QuadMesh { Size = new(3.08f, 1.105f) }, new(0, 0, .047f),
                CivicSurfaceLibrary.Face("chalkboard_lessons_v1_atlas.png", 1, 2, 1));
        foreach (var side in new[] { -1f, 1f })
        {
            // The primary slate has two equal leaves meeting at the centre.
            var seam = primary ? 0 : side * 1.25f;
            if (!primary || side < 0)
                SBox(board, null, "Fold", new(.012f, 1.11f, .006f), new(seam, 0, .051f), rail);
            foreach (var slot in new[] { -.38f, .38f })
                if (!primary || side < 0)
                    Tube(board, "Hinge", new(seam, slot, .054f), new(seam, slot+.085f, .054f), .008f, rail);
            foreach (var offset in new[] { -.47f, .47f })
            {
                var x = .80f * side + offset;
                Tube(board, "LightArm", new(x,.83f,0), new(x,.83f,.37f), .011f, ivory);
                Tube(board, "LightBrace", new(x,.72f,0), new(x,.83f,.23f), .008f, ivory);
            }
            SBox(board, null, "Reflector", new(1.38f,.085f,.133f), new(.8f*side,.803f,.362f), ivory, shadow:false);
            fittings.Add(SBox(board, null, "BoardStrip", new(1.31f,.032f,.070f),
                new(.8f*side,.745f,.362f), OfficeGlow("fff5d8", 1.45f), shadow:false));
        }
        Block(board, "ChalkTray", new(3.07f,.015f,.127f), new(0,-.57f,.107f), ivory, .003f);
        Block(board, "TrayLip", new(3.07f,.029f,.009f), new(0,-.559f,.171f), ivory, .002f);
        Tube(board, "ChalkStub", new(.12f,-.556f,.112f), new(.193f,-.556f,.112f), .0065f, Surface("concrete", "ffffff"), 12);
        Block(board, "FeltEraser", new(.124f,.033f,.067f), new(-.86f,-.546f,.115f), Surface("cloth","96a360"));
        BatchSquareFurniture(board, "school:lesson-board:" + id);
        if (primary)
            SchoolAlphabetRoller(board);
        else
        {
            SPicture(board, "TukayPortrait_Tatar", new(0, 1.32f, .031f), 0, new(.39f, .50f), null, "6b5a4a");
            CivicSurfaceLibrary.Sign(board, "Габдулла Тукай", new(0, .948f, .031f), 0, new(.58f, .10f));
        }
    }

    private void SchoolAlphabetRoller(Node3D board)
    {
        const float top = .568f, drop = 1.043f, depth = .153f, radius = .045f;
        var wood = Surface("wood","bd7843");
        var brass = Surface("brass");
        var cord = Surface("cloth","9e2026");
        var axle = new Node3D { Name = "AlphabetRoll", Position = new(0,top,depth-radius) };
        board.AddChild(axle);
        Tube(axle,"Linen",new(-1.54f,0,0),new(1.54f,0,0),radius,Surface("cloth","315443"),32);
        foreach (var s in new[] { -1,1 })
        {
            Tube(axle,"Spindle",new(s*1.54f,0,0),new(s*1.60f,0,0),.024f,wood);
            Block(board,"Bearing",new(.02f,.092f,.134f),new(s*1.575f,top,.067f),brass,.004f);
        }
        // Keep the shared atlas immutable. The sleeve hides the top of
        // this instance's sheet. The lower edge always keeps its last row.
        var print = (StandardMaterial3D)CivicSurfaceLibrary.Face("chalkboard_lessons_v1_atlas.png",1,2,0).Duplicate();
        var scale = print.Uv1Scale;
        var offset = print.Uv1Offset;
        var cloth = Part(board,"Alphabet",new QuadMesh { Size = new(3.08f,drop) },Vector3.Zero,print);
        var hem = new Node3D { Name = "AlphabetHem" };
        board.AddChild(hem);
        Tube(hem,"Batten",new(-1.553f,0,0),new(1.553f,0,0),.019f,wood);
        foreach (var s in new[] { -1,1 })
            Tube(hem,"Ferrule",new(s*1.518f,0,0),new(s*1.557f,0,0),.021f,brass);
        Tube(hem,"RedCord",new(0,0,.016f),new(0,-.045f,.058f),.006f,cord,10);
        Part(hem,"Pull",new TorusMesh { InnerRadius=.035f,OuterRadius=.042f,Rings=24,RingSegments=8 },
            new(0,-.082f,.058f),brass,new(90,0,0));
        var action = ClassGamePiece(board,"AlphabetCord","Свернуть таблицу",
            new(0,0,depth),new(3.08f,1.16f,.16f));
        void Roll(float raised)
        {
            var visible = 1-raised;
            cloth.Scale = new(1,visible,1);
            cloth.Position = new(0,top-drop*visible*.5f,depth);
            print.Uv1Scale = new(scale.X,scale.Y*visible,1);
            print.Uv1Offset = offset + Vector3.Up*(scale.Y*raised);
            hem.Position = new(0,top-drop*visible,depth);
            axle.Rotation = new(-raised*drop/radius,0,0);
        }
        const float rolled = .954f;
        var open = false;
        Tween? motion = null;
        Roll(0);
        action.PresentationRepeat = () =>
        {
            if (motion is not null && motion.IsValid() && motion.IsRunning()) return;
            open = !open;
            action.Prompt = open ? "Опустить таблицу" : "Свернуть таблицу";
            UiFoley.PlayWorld(hem,hem.GlobalPosition,"paper_open",-10,4f,1.2f);
            if (LifePlayer()?.ReducedMotion == true) Roll(open ? rolled : 0);
            else
            {
                motion = board.CreateTween();
                motion.TweenMethod(Callable.From<float>(Roll),open ? 0 : rolled,open ? rolled : 0,.72)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            }
        };
    }

    private void PrimaryDrawings(Node3D upper, float west)
    {
        var pinboard = new Node3D { Name = "PrimaryDrawings", Position = new(west, 1.54f, 1.02f),
            RotationDegrees = new(0, 90, 0) };
        upper.AddChild(pinboard);
        Block(pinboard, "DrawingMount", new(1.91f, 1.05f, .038f), new(0,0,.019f), Surface("plywood"));
        string[] thoughts =
        [
            "Кот в окне. Даже усы нарисовали.",
            "Снегирь на рябине. И все ягоды на месте.",
            "А кто-то перешёл речку прямо по льду. Вон следы.",
            "Хорошо придумали. Дать снеговику санки.",
            "Кто-то раскрасил дорожку в цвет нашей лестницы.",
            "У самой кромки леса стоит высокий тёмный человек. Подписи нет."
        ];
        var drawings = new InteractionTarget[thoughts.Length];
        var sheets = new AtlasTexture[thoughts.Length];
        var frames = new Node3D[thoughts.Length];
        const string inspect = "Рассмотреть рисунок";
        int looking = -1, favourite = -1;
        var star = FoldedStar(pinboard);
        var closeup = new CanvasLayer { Name="DrawingDetail", Layer=2, Visible=false };
        pinboard.AddChild(closeup);
        var picture = new TextureRect
        {
            Size=new(592,444), ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            MouseFilter=Control.MouseFilterEnum.Ignore
        };
        closeup.AddChild(picture);
        var watch = new Act1FacilityPresentation { Name="LookAtDrawing" };
        pinboard.AddChild(watch);
        watch.SetPhysicsProcess(false);
        void PutBack()
        {
            if (looking >= 0) drawings[looking].Prompt = inspect;
            looking = -1;
            closeup.Visible = false;
            watch.SetPhysicsProcess(false);
        }
        watch.Tick = _ =>
        {
            if (looking < 0 || !pinboard.IsVisibleInTree() || !FacilityExteriorActive ||
                LifePlayer() is not {ModalOpen:false} player || player.PeekRayTarget()!=drawings[looking])
            {
                PutBack();
                return;
            }
            var screen = GetViewport().GetVisibleRect().Size;
            var scale = Mathf.Min(screen.X*.82f/picture.Size.X,screen.Y*.57f/picture.Size.Y);
            closeup.Scale = Vector2.One*scale;
            closeup.Offset = (screen*new Vector2(.5f,.34f)-picture.Size*scale*.5f).Round();
            closeup.Visible = true;
        };
        void Examine(int index)
        {
            if (LifePlayer() is not { ModalOpen:false } player) return;
            UiFoley.PlayWorld(pinboard,frames[index].GlobalPosition,"page",-17,3.2f,1);
            if (looking == index)
            {
                favourite = favourite==index ? -1 : index;
                star.Visible = favourite >= 0;
                if (star.Visible) star.Position = frames[index].Position+new Vector3(.155f,-.176f,.017f);
                PutBack();
                return;
            }
            PutBack();
            looking = index;
            drawings[index].Prompt = favourite==index ? "Снять звёздочку" :
                favourite<0 ? "Оставить звёздочку" : "Перенести звёздочку сюда";
            picture.Texture = sheets[index];
            player.ShowRemark("Айдар",thoughts[index]);
            watch.SetPhysicsProcess(true);
        }
        for (var i = 0; i < drawings.Length; i++)
        {
            // Each frame and its inspection share the same crop, with a
            // small gutter against the neighbouring sheet at distant mips.
            var art = SchoolPrint("fieldpath",.92f);
            // FramedFace uses the same reverse-wound sheet as CivicSurfaceLibrary.Face.
            art.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
            var size = art.AlbedoTexture.GetSize();
            var cell = size/new Vector2(3,2);
            var origin = new Vector2(i%3,i/3)*cell + Vector2.One*4;
            var extent = cell-Vector2.One*8;
            art.Uv1Scale = new(extent.X/size.X,extent.Y/size.Y,1);
            art.Uv1Offset = new(origin.X/size.X,origin.Y/size.Y,0);
            sheets[i] = new AtlasTexture { Atlas=art.AlbedoTexture,Region=new Rect2(origin,extent),FilterClip=true };
            var point = new Vector3((i%3-1)*.59f,i<3 ? .225f : -.225f,.064f);
            frames[i] = CivicSurfaceLibrary.FramedFace(pinboard,$"Drawing{i}",point,0,new(.43f,.322f),art);
            var id = i==5 ? "SchoolDrawings" : $"SchoolDrawing{i}";
            drawings[i] = ClassGamePiece(pinboard,id,inspect,point+Vector3.Back*.026f,new(.5f,.4f,.078f));
            int index = i;
            drawings[i].PresentationRepeat = () => Examine(index);
        }
        CivicSurfaceLibrary.Sign(pinboard, "УРМАН — балалар рәсемнәре\nЛес — рисунки детей",
            new(0,.747f,.031f), 0, new(1.52f,.29f));
    }

    private static MeshInstance3D FoldedStar(Node3D board)
    {
        // A single folded gold paper star pinned to the lower wooden rail.
        using var foil = new SurfaceTool();
        foil.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 Tip(int n)
        {
            var a = n*Mathf.Pi/5+.13f;
            var r = n%2==0 ? .032f : .014f;
            return new(Mathf.Sin(a)*r,Mathf.Cos(a)*r,n%2==0 ? .003f : 0);
        }
        for (int i=0;i<10;i++)
        {
            foil.AddVertex(new(0,0,.009f));
            foil.AddVertex(Tip(i));
            foil.AddVertex(Tip(i+1));
        }
        foil.GenerateNormals();
        var star = Part(board,"PaperStar",foil.Commit(),Vector3.Zero,
            new StandardMaterial3D { AlbedoColor=new("ffbc39"), Metallic=.32f,Roughness=.46f });
        star.Visible = false;
        return star;
    }

    private InteractionTarget ClassGamePiece(Node3D anchor, string name, string prompt, Vector3 at, Vector3 size)
    {
        var target = FacilityTarget(name, "urman.chapter1:local/square/" + name, prompt, anchor, at, size);
        target.PresentationRepeatAvailable = () => FacilityExteriorActive;
        target.SetPresentationEnabled(true);
        return target;
    }

    private void WordMagnets(Node3D upper, float east)
    {
        const string answer = "УРМАН", letters = "МНУАР";
        var board = new Node3D { Name = "WordBoard", Position = new(east,1.52f,1.45f), RotationDegrees = new(0,-90,0) };
        upper.AddChild(board);
        Block(board, "Frame", new(1.69f,.84f,.04f), new(0,0,.02f), Surface("wood"));
        Block(board, "MagnetSheet", new(1.61f,.76f,.009f), new(0,0,.044f), Surface("steel", "e1d9bf"), .003f);
        DiscoveryLabel(board, "Question", "ЛЕС", new(0,.297f,.052f), .0015f);
        var pieces = new Node3D[letters.Length];
        var targets = new InteractionTarget[letters.Length];
        var next = 0;
        var busy = false;
        Vector3 Slot(int i, bool top) => new((i - 2) * .30f, top ? .092f : -.205f, .062f);
        void Refresh()
        {
            for (var i = 0; i < letters.Length; i++)
                targets[i].Prompt = next == answer.Length ? "Разложить буквы заново"
                    : answer.IndexOf(letters[i]) < next ? "Вернуть последнюю букву"
                    : $"Составьте слово «лес» по-татарски · {letters[i]}";
        }
        void Choose(int i)
        {
            if (busy || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player) return;
            var reset = next == answer.Length;
            var undo = answer.IndexOf(letters[i]) < next;
            if (!reset && !undo && letters[i] != answer[next])
            {
                player.NotifyTraversal(next == 0 ? "Первая буква — У. Подсказка рядом с рисунками." : "Ещё раз взгляни на подпись над рисунками.");
                return;
            }
            busy = true;
            if (reset) next = 0;
            else if (undo) { next--; i = letters.IndexOf(answer[next]); }
            else next++;
            var slide = board.CreateTween().SetParallel().SetTrans(Tween.TransitionType.Sine);
            for (var n = 0; n < letters.Length; n++)
            {
                if (!reset && n != i) continue;
                var rest = reset || undo ? Slot(n, false) : Slot(next - 1, true);
                slide.TweenProperty(pieces[n], "position", rest, .23);
                // The shared interaction router owns the hit boxes outside
                // this prop. Translate each with its letter in world space.
                slide.TweenProperty(targets[n], "global_position", board.ToGlobal(rest), .23);
            }
            slide.Chain().TweenCallback(Callable.From(() =>
            {
                busy = false;
                Refresh();
                UiFoley.PlayWorld(this, board.GlobalPosition, "wood_tap");
                if (next == answer.Length && GodotObject.IsInstanceValid(player))
                    player.NotifyTraversal("УРМАН. Лес. А на рисунке у самой кромки кто-то есть.");
            }));
        }
        for (var i = 0; i < letters.Length; i++)
        {
            var slot = Slot(i, true);
            SBox(board, null, "Baseline", new(.211f,.009f,.004f), slot + new Vector3(0,-.119f,-.011f), Surface("steel", "7c6e60"));
            var token = new Node3D { Name = $"Magnet{i}", Position = Slot(i, false) };
            board.AddChild(token);
            pieces[i] = token;
            Block(token, "Card", new(.223f,.207f,.025f), Vector3.Zero, Surface("plastic", i%2 == 0 ? "954f38" : "386566"));
            DiscoveryLabel(token, "Letter", letters[i].ToString(), new(0,0,.014f), .0027f).Modulate = new Color("fff7dc");
            var index = i;
            targets[i] = ClassGamePiece(board, $"SchoolLetter{i}", "Выбрать букву", token.Position, new(.26f,.244f,.079f));
            targets[i].PresentationRepeat = () => Choose(index);
        }
        Refresh();
    }

    private void ForestPuzzle(Node3D upper, float east)
    {
        var frame = new Node3D { Name = "ForestPuzzle", Position = new(east,1.55f,1.41f), RotationDegrees = new(0,-90,0) };
        upper.AddChild(frame);
        Block(frame, "OakFrame", new(1.32f, 1.32f, .048f), new(0,0,.024f), Surface("wood", "9e693a"));
        var texture = ResourceLoader.Load<Texture2D>("res://assets/school18/forest.png");
        var squares = new Node3D[4];
        var targets = new InteractionTarget[4];
        int[] turns = [1, 3, 2, 1];
        var busy = false;
        var solved = false;
        void RotateSquare(int i)
        {
            if (busy) return;
            busy = true;
            var shuffle = solved;
            solved = false;
            var movement = frame.CreateTween().SetTrans(Tween.TransitionType.Sine);
            // Pull a tile out of the frame before turning so its corners
            // clear neighbouring panels, even with oblique viewing angles.
            for (var n = 0; n < 4; n++)
            {
                if (!shuffle && n != i) continue;
                var tile = squares[n];
                turns[n] = (turns[n] + 1) % 4;
                movement.TweenProperty(tile, "position:z", .107f, .065);
                movement.TweenProperty(tile, "rotation:z", tile.Rotation.Z - Mathf.Pi * .5f, .18);
                movement.TweenProperty(tile, "position:z", .062f, .065);
            }
            movement.TweenCallback(Callable.From(() =>
            {
                busy = false;
                solved = turns.All(t => t == 0);
                foreach (var target in targets)
                    target.Prompt = solved ? "Перемешать рисунок" : "Собрать рисунок · повернуть фрагмент";
                UiFoley.PlayWorld(this, frame.GlobalPosition, "wood_tap");
                if (solved && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
                    player.NotifyTraversal("Шүрәле! Вон его пальцы на ветке. А я сперва подумал — шишки.");
            }));
        }
        for (var i = 0; i < 4; i++)
        {
            var rest = new Vector3((i%2 - .5f)*.61f, (.5f - i/2)*.61f, .062f);
            var tile = new Node3D { Name = $"Tile{i}", Position = rest, RotationDegrees = new(0,0,-90*turns[i]) };
            frame.AddChild(tile);
            squares[i] = tile;
            Block(tile, "Plywood", new(.607f,.607f,.028f), Vector3.Zero, Surface("plywood"), .003f);
            var paint = new StandardMaterial3D { AlbedoTexture = texture, Roughness = .89f,
                Uv1Scale = new(.5f,.5f,1), Uv1Offset = new(.5f*(i%2), .5f*(i/2), 0) };
            Part(tile, "ColouredPencil", new QuadMesh { Size = new(.603f,.603f) }, new(0,0,.015f), paint);
            var index = i;
            targets[i] = ClassGamePiece(frame, $"ForestPanel{i}", "Собрать рисунок · повернуть фрагмент", rest, new(.61f,.61f,.077f));
            targets[i].PresentationRepeat = () => RotateSquare(index);
        }
    }
}
