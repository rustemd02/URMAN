using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private const string SchoolPhotoCopySourceInteraction = "urman.fullgame:interaction/pw-school-copy-source";
    private const string SchoolPhotoCopyPermissionInteraction = "urman.fullgame:interaction/pw-school-copy-permission";
    private const string SchoolPhotoCopyFront = "res://assets/textures/photobook/s-school-front-v2.png";
    private const string SchoolFamilyPhotoFront = "res://assets/textures/photobook/p-forest-front-v2.png";

    // The square, shelter, address and interior share this envelope. Door centres
    // are also waypoints for the existing school-copy and return journeys.
    private static class SchoolPlan
    {
        public const float Width = 20f, Depth = 11f, Height = 3.4f, Wall = .35f;
        public const float HalfX = Width * .5f - Wall, HalfZ = Depth * .5f - Wall;
        public const float CorridorZ = 2.9f, Partition = .16f, DoorWidth = 1.10f, DoorHeight = 2.20f;
        public const float EntranceWidth = 1.7f, EntranceHeight = 2.45f;
        public const float StaffWall = -6.2f, ClassWall = -.5f, MuseumWall = 5.2f;
        public const float StaffDoor = -7.8f, JuniorDoor = -2.5f, SeniorDoor = 2.5f, MuseumDoor = 6.4f;
        public const float DeskHeight = .74f;
        public static readonly Vector3 StaffDesk = new(-8f, DeskHeight, -3.9f);
        public static readonly Vector3 Staff = new(-7f, 0, -2.65f);
        public static readonly (float X, string Name, string Id, string Title)[] Doors =
        [
            (StaffDoor, "SquareSchoolStaffDoor", "square/school/staff", "Учительская"),
            (JuniorDoor, "SquareSchoolClassADoor", "square/school/class-1-4", "1–4 класс"),
            (SeniorDoor, "SquareSchoolClassBDoor", "square/school/class-5-9", "5–9 класс"),
            (MuseumDoor, "SquareSchoolMuseumDoor", "square/school/museum", "Мәктәп почмагы\nШкольный уголок")
        ];
    }

    private IEnumerable<Action> BuildSchoolInteriorJobs(Node3D school, Material outer, Material trim)
    {
        const float w = SchoolPlan.Width, d = SchoolPlan.Depth, h = SchoolPlan.Height, t = SchoolPlan.Wall;
        const float corridorZ = SchoolPlan.CorridorZ, partition = SchoolPlan.Partition;
        var firstInteriorChild = school.GetChildCount();
        const float ix = SchoolPlan.HalfX, iz = SchoolPlan.HalfZ;
        // P2: warm cream over Soviet school green; the corridor takes a taller green band.
        var cream = Mat("ebe2c8", "wall_institution");
        var wallDado = PainterlyMaterialLibrary.ForDadoWall("ebe2c8", "759a80", 1.4f);
        var mint = PainterlyMaterialLibrary.ForDadoWall("e3e5c9", "6c8f78", 1.5f);
        var body = SBody(school, "SchoolFurnitureBody");
        school.SetMeta("footstepSurface", "herringbone_parquet");
        school.SetMeta("woodCreak", true);
        school.SetMeta("interiorHalfSize", new Vector2(ix, iz));
        school.SetMeta("interiorCeiling", h);
        school.SetMeta("storeys", 1);
        InteriorReflectionProbes.Add(school, "SchoolReflectionProbe", new(0, h * .5f, 0), new(ix * 2, h, iz * 2));
        AddHallTrim(school, "SchoolHall", ix, iz, h, front: false);
        var front = new List<Opening> { new(0, 0, SchoolPlan.EntranceWidth, SchoolPlan.EntranceHeight, Door: true) };
        var back = new List<Opening>();
        foreach (var x in new[] { -8f, -5f, -2.5f, 2.5f, 5f, 8f })
            front.Add(new(x, .81f, 1.74f, 1.98f, Lit: true));
        // A pair of tall windows per classroom. The back wall is rotated
        // by 180 degrees, so its local X runs in reverse.
        foreach (var (x, width) in new[] { (-8f, 1.48f), (-4.65f, 1.76f), (-2.05f, 1.76f),
                     (.99f, 1.76f), (3.71f, 1.76f), (7.5f, 1.6f) })
            back.Add(new(-x, .88f, width, 1.86f));
        var frontWall = SWall(school, "FrontWall", new(0, 0, d*.5f-t*.5f), 0, w, h, t, outer, wallDado, trim, front);
        SWall(school, "BackWall", new(0, 0, -d*.5f+t*.5f), 180, w, h, t, outer, wallDado, trim, back);
        SWall(school, "EastWall", new(w*.5f-t*.5f, 0, 0), 90, d-t*2, h, t, outer, wallDado, trim,
            new List<Opening> { new(-3.9f, 1.1f, 1.0f, 1.4f), new(3.1f, 1.1f, 1.15f, 1.4f) });
        // MoveNext and the yielded action share a frame budget. Finish the shell
        // before the first parquet, sign and civic prop loads reach that budget.
        yield return () => SWall(school, "WestWall", new(-w*.5f+t*.5f, 0, 0), -90, d-t*2, h, t, outer, wallDado, trim,
            new List<Opening> { new(-1.5f, 1.1f, 1.15f, 1.4f) });
        Superorganism.Paint(school, new(w*.5f+.009f, 1.65f, .32f), 90, -4, 4.12f,
            "КТО СТЁР ДОСКУ?\nСУПЕРОРГАНИЗМ");
        Superorganism.Paint(school, new(-w*.5f-.009f, 1.73f, 2.1f), -90, 4, 3.45f,
            "Я ВЕРЮ В СУПЕРОРГАНИЗМ");
        Superorganism.Note(school, new(-1.22f, 1.48f, d*.5f+.004f), new(0, 0, -4), .48f,
            "Нас в классе 12.\nОн поднял\nтринадцатую руку.", "Кто дежурный?\nСуперорганизм.\nОпять.");
        // Painted red-brown floor boards: the same textured planking, tinted.
        var floorPaint = (StandardMaterial3D)CivicSurfaceLibrary.Parquet().Duplicate();
        floorPaint.AlbedoColor = new Color(1f, .66f, .52f);
        floorPaint.ClearcoatEnabled = false;
        floorPaint.Roughness = .62f;
        floorPaint.MetallicSpecular = .25f;
        CivicSurfaceLibrary.Floor(school, "GroundFloor", new(ix*2, iz*2), new(0,.002f,0)).MaterialOverride = floorPaint;
        yield return () => SBox(school, null, "SchoolCeiling", new(ix*2,.08f,iz*2), new(0,h-.04f,0), cream, shadow:false);
        var corridorWall = SWall(school, "CorridorWall0", new(0,0,corridorZ), 0, ix*2, h, partition, mint, wallDado, trim,
            SchoolPlan.Doors.Select(door => new Opening(door.X, 0, SchoolPlan.DoorWidth, SchoolPlan.DoorHeight, Door: true)).ToArray());
        ToneWallSkins(corridorWall);
        var rail = Mat("efe6cc", "wood_painted_trim");
        void Run(float left, float right)
        {
            SBox(school, null, $"CorridorDadoRail{left}", new(right-left,.052f,.036f),
                new((left+right)*.5f,1.53f,corridorZ + partition*.5f+.018f), rail, shadow:false);
            SBox(school, null, $"CorridorSkirt{left}", new(right-left,.12f,.025f),
                new((left+right)*.5f,.06f,corridorZ + partition*.5f+.0125f), Mat("4b6155","wood_painted_trim"), shadow:false);
        }
        var start = -ix;
        foreach (var door in SchoolPlan.Doors)
        {
            Run(start, door.X - SchoolPlan.DoorWidth * .5f);
            start = door.X + SchoolPlan.DoorWidth * .5f;
            yield return () => CivicSurfaceLibrary.Sign(school, door.Title, new(door.X, 2.46f, corridorZ + partition*.5f + .024f),
                0, door.X == SchoolPlan.MuseumDoor ? new(1.05f,.33f) : new(.82f,.24f));
        }
        Run(start, ix);
        const float roomEnd = corridorZ - partition*.5f;
        foreach (var x in new[] { SchoolPlan.StaffWall, SchoolPlan.ClassWall, SchoolPlan.MuseumWall })
            ToneWallSkins(SWall(school, "RoomWall0_"+x, new(x,0,(roomEnd-iz)*.5f), 90, roomEnd+iz,
                h, partition, wallDado, wallDado, trim, Array.Empty<Opening>()));
        yield return () =>
        {
            foreach (var window in back)
            {
                var radiator = RuralPropModels.Radiator(school, "WindowRadiator0_"+(-window.X),
                    new(-window.X, .13f, -iz+.12f), 1.1f);
                BatchSquareFurniture(radiator, "school-radiator:1.1");
            }
        };
        var lamps = SchoolLights(school);
        yield return () => BuildSchoolCloakroom(school, body);
        yield return () => PublicDocument(school, "school-class-photo", new(-5.6f, 1.55f, corridorZ + .132f),
            Vector3.Zero, new(1.1f, .82f), image: "res://assets/images/school-class-2005.png");
        yield return () => PublicDocument(school, "school-transport-notice", new(.93f, 1.48f, corridorZ + .132f),
            Vector3.Zero, new(.64f, .48f));
        yield return () => BuildSchoolCorridorDisplays(school);
        yield return () => BuildSchoolStaffRoom(school, body);
        yield return () => BuildClassroom(school, body, SchoolPlan.StaffWall+partition*.5f, SchoolPlan.ClassWall-partition*.5f, SchoolPlan.Doors[1].Title, junior:true);
        yield return () => BuildClassroom(school, body, SchoolPlan.ClassWall+partition*.5f, SchoolPlan.MuseumWall-partition*.5f, SchoolPlan.Doors[2].Title, junior:false);
        yield return () => BuildSchoolMuseum(school,body);
        yield return () => BuildSchoolDoorSet(school,frontWall,corridorWall,lamps);
        var rangedInteriorVisuals = 0;
        void ApplyInteriorRange(GeometryInstance3D visual)
        {
            if (visual.VisibilityRangeEnd > 0f || visual.VisibilityRangeBegin > 0f) return;
            visual.VisibilityRangeEnd = 46f;
            visual.VisibilityRangeEndMargin = 4f;
            visual.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
            rangedInteriorVisuals++;
        }

        for (var childIndex = firstInteriorChild; childIndex < school.GetChildCount(); childIndex++)
        {
            var child = school.GetChild(childIndex);
            var name = child.Name.ToString();
            // Keep the wall/opening assembly and room envelope available at every
            // distance. The range applies only to interior detail created below it.
            if (name is "FrontWall" or "BackWall" or "EastWall" or "WestWall"
                or "CorridorWall0" or "GroundFloor" or "SchoolCeiling"
                || name.StartsWith("RoomWall0_", StringComparison.Ordinal))
                continue;

            if (child is GeometryInstance3D ownVisual) ApplyInteriorRange(ownVisual);
            foreach (var visual in child.FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>())
                ApplyInteriorRange(visual);
        }
        school.SetMeta("distanceRangedInteriorVisualCount", rangedInteriorVisuals);
        school.SetMeta("interior", "single-storey school; combined classes, staff tea corner and ground-floor museum");
        AttachSquareShellOccluder(school);
    }

    private static List<VisualInstance3D> SchoolLights(Node3D school)
    {
        var switched = new List<VisualInstance3D>();
        var milkGlass = OfficeGlow(VillageSeason.Autumn || VillageSeason.Cozy ? "ffdda4" : "fff2cd", 1.25f);
        var enamel = RuralPropMaterials.Surface("steel", "e5e3d4");
        const float y = SchoolPlan.Height - .214f;
        void Batten(string name, float x, float z, float spread, bool shadow = false)
        {
            // Light is directed straight down. Its cone fits the room even on
            // presets without shadows. The shade remains when the fuse is off.
            var holder = new Node3D { Name = name, Position = new(x,y,z) };
            school.AddChild(holder);
            SBox(holder, null, "Housing", new(1.16f,.072f,.21f), new(0,.098f,0), enamel, shadow:false);
            SBox(holder, null, "Diffuser", new(1.11f,.05f,.175f), new(0,.037f,0), Mat("cbc8b8","plastic_abs"), shadow:false);
            switched.Add(SBox(holder, null, "LitPanel", new(1.09f,.005f,.162f), new(0,.009f,0), milkGlass, shadow:false));
            var cone = new SpotLight3D
            {
                Name = "Downlight", RotationDegrees = new(-90,0,0),
                LightEnergy = spread > 2f ? 3.8f : 2.45f,
                LightColor = milkGlass.Emission, LightSize = .14f, LightSpecular = .35f,
                SpotRange = 4.65f, SpotAngle = Mathf.RadToDeg(Mathf.Atan(spread/y)),
                SpotAngleAttenuation = .62f, ShadowEnabled = shadow && GraphicsQuality.Preset == "high",
                DistanceFadeEnabled = true, DistanceFadeBegin = 32f, DistanceFadeLength = 8f
            };
            holder.AddChild(cone);
            if (shadow) cone.AddToGroup(GraphicsQuality.SoftShadowLampGroup);
            switched.Add(cone);
        }
        Batten("StaffReadingLamp", -7.98f, -3.4f, 1.58f, shadow:true);
        // The narrow cone lights the album. A small diffuse reflection off
        // the desk reaches the reader without crossing the partition.
        var deskBounce = new OmniLight3D
        {
            Name = "StaffDeskBounce", Position = new(-7.74f, 1.42f, -2.94f),
            LightColor = milkGlass.Emission, LightEnergy = .34f, LightSpecular = 0f,
            OmniRange = 1.42f, ShadowEnabled = false,
            DistanceFadeEnabled = true, DistanceFadeBegin = 10f, DistanceFadeLength = 3f
        };
        school.AddChild(deskBounce);
        switched.Add(deskBounce);
        Batten("JuniorLamp", -3.35f, -1.26f, 2.66f);
        Batten("SeniorLamp", 2.35f, -1.26f, 2.66f);
        Batten("MuseumLamp", 7.46f, -2.96f, 2.06f, shadow:true);
        Batten("PhotographLamp", -5.55f, 4.05f, 1.03f);
        Batten("EntryLamp", 0, 4.05f, 1.03f);
        Batten("MuseumDoorLamp", SchoolPlan.MuseumDoor, 4.05f, 1.03f);
        return switched;
    }

    private void BuildSchoolCloakroom(Node3D school, StaticBody3D body)
    {
        const float corridorZ = SchoolPlan.CorridorZ;
        var rubber = RuralPropMaterials.Surface("rubber");
        var mat = new Node3D { Name = "EntranceBootMat", Position = new(0,.006f,SchoolPlan.HalfZ-.54f) };
        school.AddChild(mat);
        SBox(mat, null, "Backing", new(1.65f,.007f,.93f), Vector3.Zero, rubber, shadow:false);
        for (var i = -7; i <= 7; i++)
            SBox(mat, null, "Scraper", new(1.6f,.005f,.016f), new(0,.006f,i*.06f), rubber, shadow:false);
        BatchSquareFurniture(mat, "school-boot-mat");

        // The bench moves into the bay between the senior classroom and
        // museum. Children can change shoes here without blocking the entrance.
        var rail = new Node3D { Name = "Cloakroom", Position = new(4.44f,0,corridorZ+.115f) };
        school.AddChild(rail);
        var wood = RuralPropMaterials.Surface("wood", "9e7956");
        var hooks = RuralPropMaterials.Surface("zinc", "686866");
        SBox(rail, null, "HookRail", new(2.42f,.17f,.065f), new(0,1.42f,0), wood, shadow:false);
        SBox(rail, null, "HatShelf", new(2.48f,.039f,.28f), new(0,1.69f,.105f), wood, shadow:false);
        foreach (var x in new[] { -1.02f, 0f, 1.02f })
            RuralPropGeometry.Tube(rail, "Bracket", new(x,1.5f,.03f), new(x,1.67f,.21f), .012f, hooks, 8);
        for (var i = 0; i < 8; i++)
        {
            var x = (i-3.5f)*.3f;
            RuralPropGeometry.Tube(rail, "Hook", new(x,1.42f,.028f), new(x,1.405f,.115f), .009f, hooks, 8);
            RuralPropGeometry.Tube(rail, "HookTip", new(x,1.405f,.115f), new(x,1.448f,.13f), .009f, hooks, 8);
        }
        BatchSquareFurniture(rail, "school-cloakroom");
        if (!VillageSeason.Summer)
        {
            var jacket = new Node3D { Name = "CaretakerJacket", Position = new(-.75f,1.42f,.11f) };
            rail.AddChild(jacket);
            var fabric = RuralPropMaterials.Surface("cloth", VillageSeason.Winter ? "364f64" : "886548");
            RuralPropGeometry.Block(jacket, "Back", new(.38f,.71f,.13f), new(0,-.37f,0), fabric,.045f);
            foreach (var side in new[] { -1, 1 })
                RuralPropGeometry.Block(jacket, "Sleeve", new(.13f,.555f,.14f),
                    new(side*.194f,-.322f,.042f), fabric,.04f,new(0,0,side*7f));
            RuralPropGeometry.Block(jacket, "Collar", new(.23f,.112f,.146f), new(0,-.045f,.017f), fabric,.038f);
            RuralPropGeometry.Tube(jacket, "Seam", new(0,-.12f,.067f), new(0,-.7f,.067f), .004f, hooks, 8);
            BatchSquareFurniture(jacket, "school-coat");
        }
        // The blue mitten pair on its string (a reference, not a clue).
        var mitten = new Node3D { Name = "BlueMittenPair", Position = rail.Position + new Vector3(.45f, 1.13f, .13f) };
        school.AddChild(mitten);
        SBox(mitten, null, "MittenA", new(.09f, .19f, .04f), new(-.05f, 0, 0), Mat("2f4f8a", "fabric"), new(0, 0, 6), false);
        SBox(mitten, null, "MittenB", new(.09f, .19f, .04f), new(.05f, -.01f, 0), Mat("2f4f8a", "fabric"), new(0, 0, -6), false);
        SBox(mitten, null, "MittenString", new(.16f, .015f, .015f), new(0, .09f, 0), Mat("d8d2c4", "fabric"), shadow: false);
        foreach (var side in new[] { -1, 1 })
            RuralPropGeometry.Tube(mitten, "Cord", new(side*.045f,.09f,.006f), new(0,.31f,0), .004f, Mat("d8d2c4","fabric"),8);
        SquareLook(school, "SchoolBlueMitten", "Осмотреть варежки", mitten.Position, new(.5f, .5f, .3f),
            "Синие варежки на верёвочке, детские. Крючок низкий — его повесили под чей-то рост. Чьи, никто не подписал.");
        var bench = RuralPropModels.Bench(school, "CloakBench", new(rail.Position.X,0,corridorZ+.45f), 0, 2.16f, backrest:false);
        RuralPropGeometry.AttachMemberContacts(bench, body);
        BatchSquareFurniture(bench, "school-cloak-bench");
    }

    private void BuildSchoolCorridorDisplays(Node3D school)
    {
        const float corridorZ = SchoolPlan.CorridorZ;
        SPicture(school, "HonourBoard", new(8.23f,1.55f,corridorZ+.14f), 0, new(2.12f,.60f), null, "5f7462");
        CivicSurfaceLibrary.Sign(school,"МАКТАУ ТАКТАСЫ\nДОСКА ПОЧЁТА",new(8.23f,2.24f,corridorZ+.105f),0,new(1.37f,.37f));
        CivicSurfaceLibrary.Sign(school,"Часть рамок снята",new(8.23f,1.03f,corridorZ+.105f),0,new(.81f,.15f));
        // Pencil marks are a unique generated wood-face, kept on the actual jamb.
        var marks = new Node3D { Name="HeightMarks",Position=new(SchoolPlan.JuniorDoor-SchoolPlan.DoorWidth*.5f+.045f,0,corridorZ+.10f) };school.AddChild(marks);
        var growthMat=(StandardMaterial3D)CivicSurfaceLibrary.Face("craft_details_v1_atlas.png",2,4,6).Duplicate();
        growthMat.Uv1Scale=new(.28f/2,.976f/4,1);growthMat.Uv1Offset=new(.38f/2,(3+.012f)/4,0);
        CivicSurfaceLibrary.Paper(marks,"PencilGrowthMarks",new(.085f,.70f),new(0,1.04f,.003f),growthMat,0);
        marks.SetMeta("readableText","М. / А.");
        SquareLook(school, "SchoolHeightMarks", "Осмотреть косяк", marks.Position + new Vector3(0, 1.05f, .1f), new(.205f, .88f, .18f),
            "Карандашные отметки роста на косяке: «М.» и «А.». Двое стояли рядом и спорили, кто выше. «М.» — выше на палец.");
        CivicSurfaceLibrary.Sign(school, "УРМАН КАМИЛЛӘРЕ — КАРА-УРМАН МӘКТӘБЕ",
            new(-5.6f, 2.38f, corridorZ+.105f), 0, new(2.32f,.28f));
        // Stable inspection ID remains, but this is now the end of the single-storey corridor.
        SquareLook(school, "SchoolStairWindow", "Выглянуть в окно", new(9.4f, 1.9f, 3.9f), new(.5f, 1.5f, 1.4f),
            "Из окна в конце коридора лес виден вплотную: ели стоят почти у ограды.");
    }

    private void BuildSchoolStaffRoom(Node3D school, StaticBody3D body)
    {
        // The pushed-in chair keeps the sightline to the album clear.
        var table = SchoolPlan.StaffDesk;
        SDesk(school, body, "StaffDesk", new(table.X,0,table.Z), 0, 1.57f, .76f, table.Y);
        SChair(school, "StaffChair", new(-9.01f,0,-3.23f), 143f);
        var register = table + new Vector3(-.04f,0,.026f);
        RuralPropGeometry.Block(school,"Register",new(.32f,.04f,.23f),register+Vector3.Up*.02f,RuralPropMaterials.Surface("cloth"),.004f);
        RuralPropGeometry.Block(school,"JournalCover",new(.32f,.006f,.23f),register+Vector3.Up*.043f,RuralPropMaterials.Surface("upholstery","315442"),.002f);
        var journal = CivicSurfaceLibrary.Paper(school,"HandmadeJournalTitle",new(.28f,.07f),register+Vector3.Up*.047f,
            CivicSurfaceLibrary.Face("craft_details_v1_atlas.png",2,4,2),.001f);
        journal.RotationDegrees = new(-90,0,0);
        PublicDocument(school, "school-staff-note", table + new Vector3(.438f,.013f,0), Vector3.Zero, new(.39f,.28f), flat:true);
        SquareLook(school, "SchoolRegister", "Осмотреть классный журнал", register + Vector3.Up*.052f, new(.335f,.094f,.25f),
            "Классный журнал. На последней странице подряд одиннадцать фамилий. Раньше страницы кончались раньше, чем классы.");
        BuildSchoolPhotoCopyRequest(school);
        PublicShelf(school, "StaffBooks", new(-9.45f,0,.35f), 1.9f, 1.63f, .33f, yaw:-90);
        SPicture(school, "StaffNotice", new(-6.30f, 1.7f, -2.4f), -90, new(.7f,.35f), null, "d9d0b8");
        SPicture(school, "CanteenMenu", new(-6.30f, 1.6f, -.4f), -90, new(.7f,.35f), null, "e8e2d0");
        var tea = new Vector3(-6.68f, SchoolPlan.DeskHeight, .01f);
        SDesk(school, body, "TeaTable", new(tea.X,0,tea.Z), 90, 1.43f, .65f);
        var samovar = RuralPropModels.Samovar(school, "Samovar", tea + new Vector3(.035f,0,-.39f));
        samovar.RotationDegrees = new(0,-90,0);
        BatchSquareFurniture(samovar, "school-samovar");
        BatchSquareFurniture(RuralPropModels.Teapot(school, "Kettle", tea + new Vector3(.02f,0,.18f)), "school-teapot");
        BatchSquareFurniture(RuralPropModels.Cup(school, "TeaCup", tea + new Vector3(-.16f,0,.44f)), "school-cup");
        if (VillageSeason.Cozy)
            BatchSquareFurniture(RuralPropModels.Cup(school, "GuestCup", tea + new Vector3(.09f,0,.43f)), "school-cup");
        // A single plant on the actual 22 cm sill leaves the side window clear.
        BuildSillGeranium(school, new(-SchoolPlan.HalfX+.08f,1.105f,-1.23f));
    }

    private static Node3D BuildSillGeranium(Node3D owner, Vector3 at)
    {
        var pot = new Node3D { Name = "Geranium", Position = at };
        owner.AddChild(pot);
        RuralPropGeometry.Part(pot,"ClayPot",RuralPropGeometry.Lathe("school-geranium",
            [new(0,0),new(.054f,0),new(.074f,.115f),new(.08f,.116f),new(.08f,.14f),new(.069f,.14f),new(.066f,.125f),new(0,.125f)],16),
            Vector3.Zero,Mat("a2573d","stone"));
        var green = Mat(VillageSeason.Autumn ? "72703f" : "446746","foliage");
        for (var i = 0; i < 6; i++)
        {
            var angle = i*137.5f;
            var tip = new Vector3(.087f,.215f+.032f*(i%3),0).Rotated(Vector3.Up, Mathf.DegToRad(angle));
            RuralPropGeometry.Tube(pot,"Stem",new(0,.126f,0),tip,.0035f,green,6);
            RuralPropGeometry.Part(pot,"Leaf",RuralPropGeometry.BowedPanel(.077f,.068f,.002f,.025f,.008f),
                tip,green,new(-64,angle,0));
        }
        return pot;
    }

    private void BuildSchoolPhotoCopyRequest(Node3D school)
    {
        const float width = .315f, depth = .208f, halfDepth = depth * .5f, stackHeight = .029f, lidHeight = .010f;
        const string requestCopy = "Попросить копию школьного снимка";
        var sourceFolder = new Node3D { Name = "SchoolPhotoCopySourceFolder", Position = SchoolPlan.StaffDesk + new Vector3(-.48f,0,-.037f) };
        school.AddChild(sourceFolder);
        sourceFolder.SetMeta("presentationRole", "school album opens on the table before its photograph can be identified");
        sourceFolder.SetMeta("originalPolicy", "copy/request presentation; existing school originals remain in place");
        SetSchoolPhotoCopyMetadata(sourceFolder, SchoolPhotoCopySourceInteraction);
        var binding = RuralPropMaterials.Surface("cloth", "a65335");
        var pages = Mat("eddbb6", "paper");
        var brass = RuralPropMaterials.Surface("brass", "ffda94");
        RuralPropGeometry.Block(sourceFolder, "FolderBack", new(width, .005f, depth), new(0, .0025f, 0), binding, .0015f);
        RuralPropGeometry.Block(sourceFolder, "FolderPageStack", new(.305f, .022f, .194f), new(0, .016f, .003f), pages, .0015f);
        RuralPropGeometry.Block(sourceFolder, "FolderMount", new(.303f, .001f, .192f), new(0, .0275f, .003f),
            Mat("594634", "paper"), .0004f);
        RuralPropGeometry.Block(sourceFolder, "FolderSpine", new(width, .025f, .010f), new(0, .0175f, -.099f),
            RuralPropMaterials.Surface("cloth", "643123"), .002f);
        var coverHinge = new Node3D { Name = "FolderCoverHinge" };
        sourceFolder.AddChild(coverHinge);
        RuralPropGeometry.Block(coverHinge, "FolderCover", new(width, .008f, depth), new(0, 0, halfDepth), binding, .002f);
        RuralPropGeometry.Block(coverHinge, "Endpaper", new(.302f, .001f, .194f), new(0, -.0045f, halfDepth), pages, .0004f);
        // A stamped frame and folded corner guards distinguish the album from the
        // green class register. The closed cover never carries the hidden print.
        void Foil(float x, float z, float w, float d) =>
            RuralPropGeometry.Part(coverHinge, "BrassTrim", RuralPropGeometry.ChamferBox(new(w, .001f, d), .00025f),
                new(x, .0045f, halfDepth + z), brass);
        foreach (var side in new[] { -1f, 1f })
        {
            Foil(0, side * .054f, .164f, .003f);
            Foil(side * .0805f, 0, .003f, .105f);
            foreach (var end in new[] { -1f, 1f })
            {
                Foil(side * .136f, end * .097f, .038f, .009f);
                Foil(side * .1505f, end * .080f, .009f, .025f);
            }
        }
        BatchSquareFurniture(coverHinge, "school-photo-album-cover");
        var texture = ResourceLoader.Load<Texture2D>(SchoolPhotoCopyFront)
            ?? throw new InvalidOperationException("The school album photograph is missing: " + SchoolPhotoCopyFront);
        var front = new MeshInstance3D
        {
            Name = "SchoolOriginalPhotoFront",
            Position = new(0, .0285f, .003f),
            RotationDegrees = new(-90, 0, 0),
            Mesh = new QuadMesh { Size = new(.258f, .172f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = texture, AlbedoColor = Colors.White, Roughness = 1, MetallicSpecular = 0,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            },
            Visible = false,
        };
        sourceFolder.AddChild(front);
        front.SetMeta("assetSource", SchoolPhotoCopyFront);
        front.SetMeta("photoId", "S-SCHOOL");
        var stackSize = new Vector3(width, stackHeight, depth);
        var stackCenter = Vector3.Up * (stackHeight * .5f);
        var contact = AddSchoolCopyContact(sourceFolder, "FolderContact", stackSize);
        // The camera ray sees both solid and interaction layers. Keep the two
        // footprints identical but let it reach the usable face 4 mm first.
        var sourceTarget = FacilityTarget("SchoolPhotoCopySource", SchoolPhotoCopySourceInteraction,
            "Открыть школьный альбом", school, sourceFolder.Position + stackCenter + Vector3.Up * .004f, stackSize);
        var lidShape = new BoxShape3D { Size = new(width, lidHeight, depth) };
        var lidContact = new CollisionShape3D { Name = "CoverContact", Shape = lidShape };
        var lidRay = new CollisionShape3D { Name = "CoverRay", Shape = lidShape };
        contact.AddChild(lidContact);
        sourceTarget.AddChild(lidRay);
        SetSchoolPhotoCopyMetadata(sourceTarget, SchoolPhotoCopySourceInteraction);
        RegisterPublicUse("school", sourceTarget, sourceFolder);
        var permissionTarget = FacilityTarget("SchoolPhotoCopyPermission", SchoolPhotoCopyPermissionInteraction,
            requestCopy, school, SchoolPlan.Staff + Vector3.Up*1.32f, new(.62f, .62f, .62f));

        // Opening the actual source grants no knowledge. The existing image
        // reader makes it legible and owns an explicit inspection confirmation;
        // the committed source fact also owns the restored open pose.
        RuntimeBridge? sourceBridge = null;
        object? sourceSession = null;
        var folderOpen = false;
        Func<bool>? sourceInspection = null;
        void ApplySourcePose()
        {
            // The cloth hinge flattens when opened. The far edge then rests
            // 31 mm inside the back of the desk, with the endpaper facing up.
            coverHinge.Position = new(0, (folderOpen ? 0f : stackHeight) + lidHeight * .5f, -halfDepth);
            coverHinge.Rotation = new(folderOpen ? -Mathf.Pi : 0, 0, 0);
            lidContact.Transform = coverHinge.Transform.TranslatedLocal(new(0, 0, halfDepth));
            lidRay.Transform = lidContact.Transform.Translated(-stackCenter);
            front.Visible = folderOpen;
            sourceTarget.Prompt = folderOpen ? "Рассмотреть снимок" : "Открыть школьный альбом";
        }
        ApplySourcePose();
        void RefreshSourcePose()
        {
            if (sourceBridge is null || !IsInstanceValid(sourceBridge)) return;
            var session = sourceBridge.ProjectionSessionIdentity;
            if (!ReferenceEquals(sourceSession, session))
            {
                sourceSession = session;
                folderOpen = false;
            }
            if (sourceBridge.PhotoWorldFactObserved("school_copy_identified")) folderOpen = true;
            permissionTarget.Prompt = sourceBridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "S-SCHOOL")
                ? "Снова поговорить о снимке" : requestCopy;
            ApplySourcePose();
        }
        permissionTarget.PresentationBeforeDispatch = () =>
        {
            if (sourceBridge?.SessionIdentity is not { } session
                || !permissionTarget.IsPresentationCurrent(sourceBridge, session)
                || sourceBridge.IsPhotoBookProjectionDeferred) return false;
            var photos = sourceBridge.PhotoBookPhotos();
            if (!photos.Any(photo => photo.PhotoId == "S-SCHOOL")) return true;

            // A return visit needs neither another request nor a second handoff.
            if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
                player.ShowRemark(DialogueUi.SpeakerName("school_staff"),
                    photos.Any(photo => photo.PhotoId == "P-FOREST" && photo.WorldCompleted)
                        ? JournalUi.ForestHomeResultPending(sourceBridge)
                            ? "Покажи әби оба снимка рядом. Может, ещё что вспомнит."
                            : "Положи оба снимка рядом. Видишь, где стоит мужчина в синем?"
                        : "По Тукая мимо кладбища, потом по тропе до опушки. Там и увидишь берёзу.");
            return false;
        };
        sourceTarget.PresentationBeforeDispatch = () =>
        {
            RefreshSourcePose();
            if (sourceBridge?.SessionIdentity is not { } session || !ReferenceEquals(sourceSession, session)
                || MainMenuUi.AnyUndismissed(GetTree())
                || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController { ModalOpen: false })
                return false;
            var inspectionBridge = sourceBridge;
            var scene = inspectionBridge.ActiveSceneId;
            bool InspectionCurrent() => sourceTarget.IsPresentationCurrent(inspectionBridge, session)
                && inspectionBridge.ActiveSceneId == scene
                && inspectionBridge.IsInteractionAvailable(SchoolPhotoCopySourceInteraction)
                && inspectionBridge.CanPhysicallyUseInteraction(SchoolPhotoCopySourceInteraction);
            if (!InspectionCurrent()
                || GetTree().GetFirstNodeInGroup("document_ui") is not DocumentUi reader) return false;
            folderOpen = true;
            ApplySourcePose();
            async Task<bool> ConfirmInspection()
            {
                if (!InspectionCurrent()
                    || inspectionBridge.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None) return false;
                return await inspectionBridge.DispatchInteractionAsync(SchoolPhotoCopySourceInteraction);
            }
            var sourceTitle = inspectionBridge.ResolveText("urman.fullgame:text/pw-label-school-copy-source");
            var familyPhoto = inspectionBridge.CanInspectReceivedPhotoBook
                ? inspectionBridge.PhotoBookPhotos().FirstOrDefault(photo => photo.PhotoId == "P-FOREST") : null;
            var comparison = familyPhoto is null ? null
                : new DocumentImageContent("P-FOREST", SchoolFamilyPhotoFront, "Из семейной книги");
            sourceInspection = InspectionCurrent;
            reader.OpenSourcePhotoInspection(inspectionBridge, "S-SCHOOL", SchoolPhotoCopyFront, sourceTitle,
                "Найдите на обоих снимках раздвоенную берёзу и низкую перекладину.",
                sourceInspection, inspectionBridge.PhotoWorldFactObserved("school_copy_identified") ? null : ConfirmInspection,
                comparison, "Школьный оригинал");
            return false;
        };
        sourceFolder.AddChild(new Act1FacilityPresentation
        {
            Name = "SchoolAlbumPresentation",
            Tick = _ =>
            {
                if (sourceBridge is not null && IsInstanceValid(sourceBridge)) return;
                sourceBridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
                if (sourceBridge is null) return;
                sourceBridge.RuntimeStateChanged += RefreshSourcePose;
                RefreshSourcePose();
            },
            Detached = () =>
            {
                if (sourceInspection is not null)
                    (GetTree().GetFirstNodeInGroup("document_ui") as DocumentUi)?.CloseSourcePhotoInspection(sourceInspection);
                if (sourceBridge is not null && IsInstanceValid(sourceBridge))
                    sourceBridge.RuntimeStateChanged -= RefreshSourcePose;
                sourceBridge = null;
            },
        });

        // The approved school role is a real person in the staff room. Reuse the
        // existing female human-kit appearance; role text remains anonymous.
        var staff = GeneratedCharacterKitDressing.Attach(school, "school_staff", "Naila", SchoolPlan.Staff, sheltered: true);
        staff.Name = "Npc_school_staff";
        staff.RotationDegrees = new(0, 180, 0);
        GeneratedCharacterKitDressing.GroundSolesOnAnchor(staff);
        SetSchoolPhotoCopyMetadata(staff, SchoolPhotoCopyPermissionInteraction);
        var staffContact = new StaticBody3D
        {
            Name = "SchoolStaffContact",
            Position = SchoolPlan.Staff + Vector3.Up*.82f,
            CollisionLayer = 2,
            CollisionMask = 0,
        };
        staffContact.AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = .24f, Height = 1.64f },
        });
        school.AddChild(staffContact);
        _facilityBodies.Add(staffContact);
        permissionTarget.DialogueId = "urman.fullgame:dialogue/pw-school-copy";
        SetSchoolPhotoCopyMetadata(permissionTarget, SchoolPhotoCopyPermissionInteraction);
        RegisterPublicUse("school", permissionTarget, staffContact);
    }

    private static StaticBody3D AddSchoolCopyContact(Node3D parent, string name, Vector3 size)
    {
        var contact = new StaticBody3D
        {
            Name = name,
            CollisionLayer = 1,
            CollisionMask = 0,
        };
        contact.AddChild(new CollisionShape3D
        {
            Name = "Shape",
            Position = new(0, size.Y * .5f, 0),
            Shape = new BoxShape3D { Size = size },
        });
        parent.AddChild(contact);
        return contact;
    }

    private static void SetSchoolPhotoCopyMetadata(Node node, string interactionId)
    {
        node.SetMeta("photoId", "S-SCHOOL");
        node.SetMeta("sourceInteractionId", SchoolPhotoCopySourceInteraction);
        node.SetMeta("permissionInteractionId", SchoolPhotoCopyPermissionInteraction);
        node.SetMeta("printPhotoId", "S-SCHOOL");
        node.SetMeta("requestedPrintPhotoId", "S-SCHOOL");
        node.SetMeta("campaignInteractionId", interactionId);
        node.SetMeta("runtimeStateOwner", "RuntimeBridge campaign action; no local state write");
    }

    private void BuildClassroom(Node3D school, StaticBody3D body, float x0, float x1, string title, bool junior)
    {
        // Children face +X, receiving daylight from the left (-Z). The
        // writing surface, its casing and chalk tray share one local frame.
        var board = new Node3D
        {
            Name = "TeachingWall_" + title, Position = new(x1,0,-2.16f), RotationDegrees = new(0,180,0)
        };
        school.AddChild(board);
        const float boardX = .031f;
        RuralPropGeometry.Block(board, "BoardBacking_" + title, new(.06f, 1.25f, 3.3f), new(boardX, 1.55f, -1.0f), RuralPropMaterials.Surface("wood"), .012f);
        RuralPropGeometry.Block(board, "BoardSheet_" + title, new(.018f, 1.1f, 3.1f), new(boardX + .038f, 1.55f, -1.0f), RuralPropMaterials.Surface("steel", "304839"), .004f);
        var boardMaterial = new StandardMaterial3D {
            ResourceName = "SchoolChalkboardUniqueFace", Roughness = .9f, Metallic = 0,
            AlbedoTexture = ResourceLoader.Load<Texture2D>(CivicSurfaceLibrary.Root + "chalkboard_lessons_v1_atlas.png"),
            Uv1Scale = new(1,.5f,1), Uv1Offset = new(0,junior ? 0 : .5f,0) };
        boardMaterial.SetMeta("surfaceUVContract", "one full unique bitmap on actual 3.1 x 1.1 m face; no repeated writing or painted frame");
        RuralPropGeometry.Part(board, "Chalkboard_" + title, new QuadMesh { Size = new(3.1f, 1.1f) }, new(boardX + .048f, 1.55f, -1), boardMaterial, new(0, 90, 0));
        // Varnished casing: top ledge and two side stiles stand proud of the slate so the board has depth.
        var casing = RuralPropMaterials.Surface("wood", "e0b27c");
        RuralPropGeometry.Block(board, "BoardLedge_" + title, new(.10f, .045f, 3.42f), new(boardX + .05f, 2.2f, -1.0f), casing, .008f);
        foreach (var zs in new[] { -1f, 1f })
            RuralPropGeometry.Block(board, $"BoardStile_{title}_{zs}", new(.06f, 1.25f, .11f), new(boardX + .05f, 1.55f, -1.0f + zs * 1.6f), casing, .006f);
        var tray = RuralPropMaterials.Surface("metal");
        RuralPropGeometry.Block(board, "ChalkTrayBase_" + title, new(.14f, .012f, 3f), new(boardX + .075f, .96f, -1), tray, .004f);
        RuralPropGeometry.Block(board, "ChalkTrayLip_" + title, new(.012f, .035f, 3f), new(boardX + .14f, .973f, -1), tray, .004f);
        RuralPropGeometry.Tube(board, "WhiteChalk_" + title, new(boardX + .09f, .972f, -.85f), new(boardX + .09f, .972f, -.76f), .005f, RuralPropMaterials.Surface("concrete", "fffdf5"), 12);

        BatchSquareFurniture(board, "school-chalkboard");
        var teacher = new Vector3(x1-.98f,0,.92f);
        SDesk(school, body, "TeacherDesk_" + title, teacher, 90, 1.18f, .62f);
        SChair(school, "TeacherChair_" + title, teacher + new Vector3(.49f,0,0), -90);
        var height = junior ? .68f : .74f;
        for (var row = 0; row < 3; row++)
        for (var col = 0; col < 2; col++)
        {
            // Three double desks in each bank, 1.88 m between the two
            // banks. Leave a transverse aisle behind the inward door sweep.
            var x = x1 - 2.01f - row * 1.03f;
            var z = col == 0 ? -3.32f : -.24f;
            SDesk(school, body, $"PupilDesk_{title}_{row}{col}", new(x,0,z), -90, 1.2f,.54f,height);
            SChair(school, $"PupilChair_{title}_{row}{col}", new(x-.445f,0,z-.30f), 90);
            SChair(school, $"PupilChair2_{title}_{row}{col}", new(x-.445f,0,z+.30f), 90);
        }
        // The lower edge of the portrait and its caption must both clear the
        // chalkboard. The map legend belongs below its own frame.
        if (junior)
        {
            SPicture(school, "TukayPortrait_" + title, new(x1-.02f,2.77f,-1.16f), -90, new(.44f,.56f), null, "6b5a4a");
            CivicSurfaceLibrary.Sign(school,"Габдулла Тукай",new(x1-.025f,2.35f,-1.16f),-90,new(.65f,.115f));
        }
        SPicture(school, "Map_" + title, new(x0+.022f,1.66f,-1.14f), 90, new(1.48f,1.02f), null, "a8b59a");
        CivicSurfaceLibrary.Sign(school, junior ? "КАРТА · КАРА-УРМАН" : "ТАТАРСТАН",
            new(x0+.022f,.98f,-1.14f), 90, new(.89f,.15f));
        if (junior)
        {
            // The sixth card is the dark figure. Put the reading ray over
            // the actual sheet, beyond the arc of the open classroom door.
            var boardCentre = new Vector3(x0+1.32f, 1.6f, SchoolPlan.CorridorZ-SchoolPlan.Partition*.5f-.031f);
            SBox(school,null,"DrawingMount",new(2.07f,1.05f,.04f),boardCentre,Mat("aa8760","wood_furniture"),shadow:false);
            for (var i = 0; i < 6; i++)
            {
                var point = boardCentre + new Vector3((i%3-1)*.63f, i<3 ? -.225f : .225f, -.041f);
                SPicture(school, $"Drawing{i}", point, 180, new(.44f,.31f), null, "a8c48a");
                if (i == 5)
                    SquareLook(school, "SchoolDrawings", "Осмотреть рисунки", point + Vector3.Forward*.06f, new(.50f,.39f,.16f),
                        "Дети нарисовали лес: ёлки, снег, солнце. На одном листе у самой кромки стоит высокий тёмный человек. Подписи нет.");
            }
            CivicSurfaceLibrary.Sign(school,"УРМАН — балалар рәсемнәре\nЛес — рисунки детей",
                boardCentre + new Vector3(0,.78f,0),180,new(1.58f,.29f));
        }
        // Leave the rear window reveal free and the chair backs clear.
        PublicShelf(school, "ClassShelf_" + title, new(x0+.19f,0,-3.69f), 1.46f,1.6f,.32f,yaw:-90);
    }

    private void BuildSchoolMuseum(Node3D school, StaticBody3D body)
    {
        PublicShelf(school,"MuseumBooks",new(5.48f,0,-2.39f),1.85f,1.75f,.32f,yaw:-90);
        // Keep the visitor on a continuous loop, with a place to turn at the
        // side window. An open-legged worktable replaces the central barrier.
        SDesk(school,body,"MuseumTable",new(9.20f,0,.7f),90,1.48f,.64f);
        SPicture(school,"MuseumEmptyFrame",new(9.625f,1.74f,.7f),-90,new(.90f,.65f),null,"b6ad98");
        CivicSurfaceLibrary.Sign(school, "Снимок забрали для архива", new(9.625f,1.21f,.7f), -90, new(1.02f,.16f));
        var linen = CivicSurfaceLibrary.HangingTextile(school,"MuseumTowel",new(.5f,1.2f),new(5.33f,1.7f,.7f),
            CivicSurfaceLibrary.Face("museum_towel_v1_basecolor.png",roughness:.97f));
        linen.RotationDegrees = new(0,90,0);
        RuralPropGeometry.Tube(school,"TowelDisplayRod",new(5.33f,2.31f,.4f),new(5.33f,2.31f,1f),.012f,RuralPropMaterials.Surface("wood"));
        foreach (var z in new[] {.415f,.985f})
            RuralPropGeometry.Tube(school,"RodEnd",new(5.28f,2.31f,z),new(5.33f,2.31f,z),.01f,RuralPropMaterials.Surface("metal"),10);

        // Leave a maintenance gap between the glass case and the radiator.
        var cabinet = new Node3D { Name = "MuseumCase", Position = new(7.5f,0,-4.25f) };
        school.AddChild(cabinet);
        var glazing = new Node3D { Name = "CaseGlazing" };
        cabinet.AddChild(glazing);
        var frame = RuralPropMaterials.Surface("wood","9a7954");
        var trim = RuralPropMaterials.Surface("brass");
        var lining = RuralPropMaterials.Surface("cloth","394e46");
        SBox(cabinet,null,"Plinth",new(1.88f,.11f,.56f),new(0,.055f,0),frame);
        SBox(cabinet,null,"Archive",new(1.98f,.635f,.63f),new(0,.4275f,0),frame);
        SBox(cabinet,null,"Rim",new(2.05f,.055f,.70f),new(0,.7725f,0),frame);
        SBox(cabinet,null,"Felt",new(1.982f,.013f,.62f),new(0,.8065f,0),lining,shadow:false);
        foreach (var side in new[] { -1f, 1f })
        {
            SBox(cabinet,null,"Door",new(.946f,.565f,.026f),new(side*.483f,.43f,.324f),frame);
            RuralPropGeometry.Tube(cabinet,"Pull",new(side*.08f,.58f,.34f),new(side*.08f,.58f,.363f),.018f,trim,10);
            SBox(glazing,null,"EndGlass",new(.005f,.285f,.614f),new(side*.99f,.955f,0),SquareGlass,shadow:false);
            SBox(glazing,null,"SideGlass",new(1.98f,.285f,.005f),new(0,.955f,side*.307f),SquareGlass,shadow:false);
            SBox(cabinet,null,"LidRail",new(2f,.025f,.025f),new(0,1.1f,side*.315f),frame);
            foreach (var other in new[] { -1f, 1f })
                SBox(cabinet,null,"Stile",new(.022f,.31f,.022f),new(side*.99f,.95f,other*.31f),frame);
        }
        SBox(glazing,null,"MuseumCaseGlass",new(1.98f,.006f,.62f),new(0,1.099f,0),SquareGlass,shadow:false);
        var brass = RuralPropGeometry.Lathe("school-medal", [new(0,0), new(.039f,0), new(.039f,.005f),
            new(.035f,.008f), new(.033f,.006f), new(0,.006f)], 20);
        for (var i = 0; i < 5; i++)
        {
            var x = -.77f + i*.27f;
            var ribbon = RuralPropMaterials.Surface("cloth", i%2 == 0 ? "7b3431" : "284d75");
            foreach (var side in new[] { -1, 1 })
                SBox(cabinet,null,"Ribbon",new(.042f,.002f,.173f),new(x+side*.035f,.8145f,-.062f),ribbon,new(0,-side*21f,0),false);
            RuralPropGeometry.Part(cabinet, "Medal"+i, brass, new(x,.816f,.038f),trim);
        }
        // Badges and a folded pennant occupy the left half, leaving the
        // right end visibly empty as described by the existing inspection.
        var enamel = RuralPropMaterials.Surface("enamel","863b2d");
        var badge = RuralPropGeometry.Lathe("school-badge", [new(0,0),new(.023f,0),new(.022f,.005f),new(0,.007f)], 14);
        for (var i = 0; i < 4; i++)
            RuralPropGeometry.Part(cabinet,"Badge"+i,badge,new(-.34f+i*.091f,.813f,.197f),enamel);
        var cloth = RuralPropMaterials.Surface("cloth","824338");
        SBox(cabinet,null,"FoldedPennant",new(.255f,.004f,.123f),new(-.658f,.815f,.188f),cloth,shadow:false);
        RuralPropGeometry.Tube(cabinet,"PennantRod",new(-.79f,.822f,.102f),new(-.79f,.822f,.274f),.005f,trim,10);
        BatchSquareFurniture(cabinet, "school-museum");
        body.AddChild(new CollisionShape3D { Name = "CaseContact", Position = cabinet.Position+Vector3.Up*.55f,
            Shape = new BoxShape3D { Size = new(2f,1.10f,.68f) } });
        SquareLook(school,"SchoolMuseumCase","Осмотреть витрину",cabinet.Position+new Vector3(0,1f,0),new(2.1f,.8f,.8f),
            "В витрине медали Сабантуя, вымпелы и значки. Дальше в ней пустое место: новые вещи сюда давно не приносили.");
        SquareLook(school,"SchoolUpperWindow","Выглянуть в окно",new(9.4f,1.9f,-3.1f),new(.4f,1.3f,1.4f),
            "За школьной оградой стоит тёмный лес — ровный, до самого неба. Ни одного огня.");
    }

    // Entrance and classroom doors (author 2026-10-04). The entrance is a real
    // double door opening outward under the porch canopy; the school's closure
    // announcement is pinned to the left leaf and swings with it. Classroom
    // doors open into their rooms, where the swing reaches no desk, drawing or
    // shelf; the corridor side keeps its hooks, bench and wall notices clear.
    private void BuildSchoolDoorSet(Node3D school, Node3D frontWall, Node3D corridorWall, List<VisualInstance3D> lamps)
    {
        var entrance = SquareInteriorDoor(frontWall, "SquareSchoolEntranceL", "square/school/entrance-l", 0, SchoolPlan.EntranceWidth, SchoolPlan.EntranceHeight, SchoolPlan.Wall, 1, -1, .75f);
        SquareInteriorDoor(frontWall, "SquareSchoolEntranceR", "square/school/entrance-r", 0, SchoolPlan.EntranceWidth, SchoolPlan.EntranceHeight, SchoolPlan.Wall, 1, 1, .75f);
        // The sheet is physical and moves with its leaf; the single readable copy
        // of this text stays the existing school-transport-notice document, so the
        // paper opens nothing and adds no journal entry.
        var notice = CivicSurfaceLibrary.Paper(entrance.Hinge, "SquareSchoolEntranceNotice", new(.24f, .32f),
            new(-.036f, 1.5f, .40f), CivicSurfaceLibrary.Face("quest_papers_v2_atlas.png", 2, 2, 0), .003f);
        notice.RotationDegrees = new(0, -90, 3.5f);
        notice.SetMeta("readableText", "Для родителей. Занятия в нашей школе прекращены: детей осталось мало. Оставшихся школьников возят учиться в соседнее село.");
        notice.SetMeta("physicalDocumentPolicy", "announcement pinned on the entrance leaf; the single readable document remains urman.chapter1:document/school-transport-notice");
        foreach (var door in SchoolPlan.Doors)
            SquareInteriorDoor(corridorWall, door.Name, door.Id, door.X, SchoolPlan.DoorWidth,
                SchoolPlan.DoorHeight, SchoolPlan.Partition, -1, -1, .90f);
        SquareLightSwitch(school, "SquareSchoolLightSwitch", "school-light", new(1.3f, 1.42f, 5.1375f), lamps);
        InstallMuseumBells(school);
        EnsureFacilityTick();
    }

    // The table was moved to the east wall in the new furniture layout.
    // Work in its own frame, keeping the old and new visitor aisles clear.
    private void InstallMuseumBells(Node3D school)
    {
        var table = school.GetNode<Node3D>("MuseumTable");
        // A reversible pattern reads the same from either long side of the desk.
        // Local play only: no inventory, quest flag or world-prop write.
        int[] tune = [0,1,2,1,0];
        string[] sizes = ["большой","средний","маленький"];
        Material[] paints = [RuralPropMaterials.Surface("enamel","a33628"),
            RuralPropMaterials.Surface("enamel","246886"), RuralPropMaterials.Surface("enamel","da9228")];
        var board = RuralPropGeometry.Block(table,"BellPatternBoard",new(.40f,.012f,.135f),
            new(0,.746f,-.218f),RuralPropMaterials.Surface("plywood"),.003f);
        var counters = new Node3D[tune.Length];
        var token = RuralPropGeometry.Lathe("bell-counter",
            [new(0,0),new(.026f,0),new(.027f,.005f),new(.024f,.009f),new(0,.009f)],20);
        for(var n=0;n<tune.Length;n++)
        {
            var counter=RuralPropGeometry.Part(board,$"Counter{n}",token,
                new((n-2)*.074f,.006f,.031f),paints[tune[n]]);
            counter.Scale=Vector3.One*(1f-.21f*tune[n]);
            counter.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
            counters[n]=counter;
        }
        SquareLook(table,"SchoolBellPattern","Как сыграть мелодию?",new(0,.761f,-.218f),new(.4f,.038f,.134f),
            "От большого к маленькому и обратно. Пять звонков.");
        int played=0;
        void Strike(int note)
        {
            played=played<tune.Length && note==tune[played] ? played+1 : note==tune[0] ? 1 : 0;
            for(var n=0;n<counters.Length;n++)
            {
                var p=counters[n].Position;
                p.Z=n<played ? -.031f : .031f;
                counters[n].Position=p;
            }
            if(GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
                player.NotifyTraversal(played==tune.Length ? "Перемена. Сейчас бы весь коридор загудел."
                    : played==0 ? "Начни с большого колокольчика." : $"{played} из {tune.Length}   ·   Дальше {sizes[tune[played]]}");
        }
        var brass = RuralPropMaterials.Surface("brass");
        var walnut = RuralPropMaterials.Surface("wood", "643a20");
        var bowl = RuralPropGeometry.Lathe("museum-handbell",
            [new(0,.122f),new(.033f,.117f),new(.042f,.08f),new(.051f,.042f),
             new(.072f,.014f),new(.078f,.002f),new(.083f,0),new(.084f,.007f),
             new(.081f,.012f),new(.067f,.026f),new(.057f,.044f),new(.05f,.08f),
             new(.047f,.112f),new(.037f,.129f),new(.019f,.135f),new(0,.135f)], 32);
        var handle = RuralPropGeometry.Lathe("museum-handbell-grip",
            [new(0,0),new(.017f,0),new(.018f,.012f),new(.012f,.026f),
             new(.016f,.085f),new(.022f,.1f),new(.018f,.112f),new(0,.118f)], 20);
        for (int i=0; i<3; ++i)
        {
            float scale = 1.08f - .12f*i;
            var rest = new Vector3((i-1)*.36f,.74f,0);
            var bell = new Node3D { Name = $"SchoolHandbell{i}", Position = rest, Scale = Vector3.One*scale };
            table.AddChild(bell);
            RuralPropGeometry.Part(bell,"Bell",bowl,Vector3.Zero,brass);
            RuralPropGeometry.Part(bell,"Handle",handle,Vector3.Up*.134f,walnut);
            var note=i;
            RuralPropGeometry.Tube(bell,"ColourBand",new(0,.175f,0),new(0,.203f,0),.017f,paints[note],16);
            RuralPropGeometry.Tube(bell,"Clapper",new(0,.017f,0),new(0,.122f,0),.009f,brass,12);
            var target = FacilityTarget($"SchoolBell{i}", $"urman.chapter1:local/square/school-bell-{i}",
                $"Позвонить в {sizes[note]} колокольчик", table, rest + Vector3.Up*(.128f*scale),new(.25f,.28f*scale,.24f));
            var sound = SquareInstrumentVoice(bell, Vector3.Up*.08f, i, true);
            bool lifted = false;
            target.PresentationRepeatAvailable = () => FacilityExteriorActive;
            target.PresentationRepeat = () =>
            {
                if (lifted) return;
                lifted = true;
                var motion = bell.CreateTween().SetTrans(Tween.TransitionType.Sine);
                motion.TweenProperty(bell,"position",rest+Vector3.Up*.126f,.14);
                motion.TweenCallback(Callable.From(() => { sound.Play(); Strike(note); }));
                motion.TweenProperty(bell,"rotation:z",-.38f,.085);
                motion.TweenProperty(bell,"rotation:z",.31f,.14);
                motion.TweenProperty(bell,"rotation:z",0f,.105);
                motion.TweenProperty(bell,"position",rest,.15);
                motion.TweenCallback(Callable.From(() => { lifted = false; }));
            };
        }
    }
}
