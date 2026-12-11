using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private void BuildMosqueLowerRooms(Node3D floor)
    {
        var home = new Node3D { Name = "MosqueLivingQuarters" };
        floor.AddChild(home);
        var floorboards = FacilitySolid(home, "Floorboards", new(5.89f, .004f, 7.04f),
            new(2.195f, .002f, -1.01f), "aa8b64", "wood_furniture");
        floorboards.MaterialOverride = MosqueFinish("walnut", "e8cda3", 1.65f);
        var seams = new List<Transform3D>();
        for (int i = 1; i < 32; i++)
            seams.Add(MosqueBoxTransform(new(-.75f + i * 5.89f / 32, .0044f, -1.01f), new(.004f, .0007f, 7.04f), 0));
        MosqueBatch(home, "BoardSeams", seams, PainterlyMaterialLibrary.ForColor("69492d", "wood"));
        // Split the tea nook off from the bed. The cased opening has 1.86 m
        // clear width and lies beyond the quarter-circle swept by the door.
        foreach (var (a,b) in new[] { (-.75f,.49f), (2.43f,5.14f) })
            FacilitySolid(home, "NookWall", new(b-a, 2.64f, .14f), new((a+b)*.5f,1.32f,-.34f), "d8cdad", "plaster");
        FacilitySolid(home, "NookHeader", new(1.94f,.38f,.14f), new(1.46f,2.45f,-.34f), "d8cdad", "plaster");
        foreach (var x in new[] { .49f, 2.43f })
            MosqueWood(home, "NookJamb", new(.08f,2.26f,.19f), new(x,1.13f,-.34f), true);
        MosqueWood(home, "NookCasing", new(2.16f,.09f,.19f), new(1.46f,2.27f,-.34f), true);

        var paper = MosqueFinish("wallpaper", "e4d8ba", .84f);
        foreach (var z in new[] { -4.524f, 2.504f })
            AddVisualBox(home, "Paper", new(5.87f,2.64f,.012f), new(2.195f,1.32f,z), "d6cbb0","paper").MaterialOverride = paper;
        AddVisualBox(home, "PaperEast", new(.012f,2.64f,7.016f), new(5.134f,1.32f,-1.01f),"d6cbb0","paper").MaterialOverride = paper;
        var casing = new List<Transform3D>();
        foreach (var y in new[] { .064f, 2.552f })
        {
            foreach (var z in new[] { -4.50f, 2.48f })
                casing.Add(MosqueBoxTransform(new(2.195f,y,z),new(5.89f,.12f,.038f),0));
            casing.Add(MosqueBoxTransform(new(5.11f,y,-1.01f),new(.038f,.12f,7.01f),0));
            casing.Add(MosqueBoxTransform(new(-.734f,y,-1.85f),new(.032f,.12f,5.32f),0));
        }
        MosqueBatch(home, "RoomMouldings", casing, MosqueFinish("walnut", "f1d8b8"));
        InteriorReflectionProbes.Add(home, "LowerCabinetReflection", new(2.195f,1.32f,-2.47f),
            new(5.89f,2.64f,4.12f), .89f);
        LowerLight(home, "BedroomLamp", new(1.92f,2.32f,-2.25f), "ffe2b7", 1.28f, 4.65f);
        LowerLight(home, "TeaPendant", new(3.21f,2.27f,1.22f), "ffdfad", 1.12f, 4.28f);
        BuildLowerCupboard(home);
        BuildLowerBed(home);
        BuildLowerTea(home);
        FacilityRadiator(home, "RoomRadiator", new(-.60f,.46f,-2.02f), 90);
        var rug = FacilitySolid(home, "WovenRug", new(2.28f,.009f,2.46f), new(1.90f,.0085f,-2.04f),"a56c4f","cloth_towel");
        rug.MaterialOverride = MosqueFinish("carpet", "daa791", .96f);
        var stripes = new List<Transform3D>();
        foreach (var side in new[] { -1, 1 })
        {
            foreach (var inset in new[] { .065f, .116f })
                stripes.Add(MosqueBoxTransform(new(1.9f,.0136f,-2.04f+side*(1.23f-inset)), new(2.28f,.001f,.021f),0));
            for (int i=0;i<50;i++)
                stripes.Add(MosqueBoxTransform(new(.785f+i*.045f,.007f,-2.04f+side*1.251f),new(.018f,.004f,.055f),0));
        }
        MosqueBatch(home, "RugBorders", stripes, MosqueFinish("bookcloth","efd4a7",.34f));
    }

    private void BuildLowerCupboard(Node3D home)
    {
        var cupboard = new Node3D { Name = "GlassFrontCabinet", Position = new(1.15f,0,-4.18f) };
        home.AddChild(cupboard);
        MosqueWood(cupboard, "Chest", new(1.78f,.62f,.55f), new(0,.314f,0), true);
        MosqueWood(cupboard, "Back", new(1.66f,1.38f,.035f), new(0,1.314f,-.25f), true);
        foreach (var x in new[] { -.86f,.86f })
            MosqueWood(cupboard, "Stile", new(.06f,1.38f,.55f), new(x,1.314f,0), true);
        MosqueWood(cupboard,"Crown",new(1.86f,.072f,.61f),new(0,2.04f,0),true);
        var joinery = new List<Transform3D>();
        foreach (var y in new[] { .65f, .987f, 1.324f, 1.661f })
            joinery.Add(MosqueBoxTransform(new(0,y,-.002f),new(1.66f,.033f,.46f),0));
        foreach (var side in new[] { -1, 1 })
        {
            var pane = FacilitySolid(cupboard,"GlazedDoor"+side,new(.83f,1.38f,.016f),
                new(side*.415f,1.314f,.254f),"90afb3","glass");
            pane.MaterialOverride = MosqueGlazing();
            pane.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            foreach (var x in new[] { .027f,.805f })
                joinery.Add(MosqueBoxTransform(new(side*x,1.314f,.269f),new(.052f,1.38f,.036f),0));
            foreach (var y in new[] { .655f,1.971f })
                joinery.Add(MosqueBoxTransform(new(side*.415f,y,.269f),new(.73f,.06f,.036f),0));
            foreach (var y in new[] { .17f,.465f })
            {
                MosqueWood(cupboard, "Drawer", new(.823f,.26f,.03f), new(side*.42f,y,.283f));
                FacilityRod(cupboard, "DrawerPull", new(side*.42f,y,.296f),new(side*.42f,y,.335f),.027f,"bda171");
            }
            FacilityRod(cupboard, "GlassKnob", new(side*.034f,1.19f,.28f),new(side*.034f,1.19f,.324f),.022f,"c7a364");
        }
        MosqueBatch(cupboard,"CaseRails",joinery,MosqueFinish("walnut","f1d7b6"));
        // Closed, plain bindings and folded household linen behind real panes.
        var colours = new[] { "6b8273", "945540", "c4a878", "435e63" };
        for (int i=0;i<9;i++)
        {
            var h = .217f + (i*7%5)*.017f;
            var volume = AddMosqueShelfBook(cupboard,"Volume"+i,new(.067f,h,.196f),
                new(-.737f+.074f*i,1.0035f,.037f),colours[i%4]);
            volume.RotationDegrees = new(0,180,0);
        }
        for (int stack=0;stack<3;stack++)
        for (int n=0;n<3;n++)
        {
            var y = new[] { .6665f,1.0035f,1.6775f }[stack];
            RuralPropGeometry.Block(cupboard,"Linen",new(.56f,.079f,.31f),
                new(stack==2 ? -.43f : .413f, y+.0395f+n*.079f, .014f),
                MosqueFinish("bookcloth", n==1 ? "889b8b" : "e4d9b8",.5f),.028f);
        }
        var pottery = RuralPropMaterials.Surface("ceramic","c7d4cb");
        for (int i=0;i<4;i++)
            RuralPropGeometry.Part(cupboard,"Bowl",RuralPropGeometry.Lathe("lower-china",
                [new(0,0),new(.052f,0),new(.071f,.021f),new(.10f,.089f),new(.094f,.09f),new(.065f,.025f),new(0,.01f)],18),
                new(-.54f+i*.36f,1.3405f,.077f),pottery);
    }

    private void BuildLowerBed(Node3D home)
    {
        var bed = new Node3D { Name = "SingleBed", Position = new(4.28f,0,-3.288f) };
        home.AddChild(bed);
        foreach (var side in new[] { -1,1 })
        {
            foreach (var z in new[] { -1.02f,1.02f })
                MosqueWood(bed, "Foot", new(.072f,.38f,.072f), new(side*.495f,.194f,z),true);
            MosqueWood(bed, "SideRail",new(.064f,.17f,2.10f),new(side*.51f,.31f,0),true);
        }
        MosqueWood(bed,"Headboard",new(1.13f,.885f,.085f),new(0,.4465f,-1.10f),true);
        MosqueWood(bed,"Footboard",new(1.13f,.53f,.07f),new(0,.269f,1.09f),true);
        var pad = FacilitySolid(bed,"Mattress",new(.985f,.19f,2.06f),new(0,.433f,0),"e5d6b8","cloth_towel");
        pad.Mesh = MosqueJoineryBox(new(.985f,.19f,2.06f),.058f);
        pad.MaterialOverride = MosqueFinish("bookcloth","fbe7c7",.64f);
        var cover = FacilitySolid(bed,"Quilt",new(1.102f,.109f,1.438f),new(0,.57f,.325f),"667f79","cloth_towel");
        cover.Mesh = MosqueJoineryBox(new(1.102f,.109f,1.438f),.048f);
        cover.MaterialOverride = MosqueFinish("bookcloth","70978f",.52f);
        foreach (var side in new[] {-1,1})
            RuralPropGeometry.Block(bed,"QuiltOverhang",new(.051f,.265f,1.39f),new(.535f*side,.455f,.325f),
                cover.MaterialOverride,.022f);
        RuralPropGeometry.Block(bed,"TurnedEdge",new(1.07f,.05f,.212f),new(0,.633f,-.242f),
            MosqueFinish("bookcloth","e1c49d",.38f),.021f);
        var pillow = RuralPropGeometry.Part(bed,"Pillow",MosqueJoineryBox(new(.78f,.175f,.457f),.085f),
            new(0,.625f,-.715f),MosqueFinish("bookcloth","fff0d6",.43f));
        pillow.RotationDegrees = new(8,5,0);
        LowerContact(pillow);
        var folds = new List<Transform3D>();
        for (int i=0;i<6;i++) folds.Add(MosqueBoxTransform(new(-.383f+i*.153f,.626f,.417f),new(.011f,.006f,1.115f),0));
        MosqueBatch(bed,"QuiltStitching",folds,MosqueFinish("bookcloth","b5c3a9"));
        MosqueWood(home,"Nightstand",new(.62f,.58f,.57f),new(3.19f,.294f,-4.133f),true);
        MosqueWood(home,"NightstandDrawer",new(.56f,.175f,.025f),new(3.19f,.442f,-3.841f));
        FacilityRod(home,"SmallPull",new(3.19f,.442f,-3.832f),new(3.19f,.442f,-3.787f),.026f,"bd9865");
        DiscoveryCylinder(home,"LampBase",.087f,.105f,.034f,new(3.19f,.601f,-4.12f),"97683d");
        FacilityRod(home,"LampNeck",new(3.19f,.618f,-4.12f),new(3.19f,.958f,-4.12f),.013f,"a78951");
        var shade = DiscoveryCylinder(home,"TableShade",.096f,.165f,.204f,new(3.19f,.941f,-4.12f),"e1b06d");
        shade.MaterialOverride = new StandardMaterial3D { AlbedoColor=new("f5c27b"),EmissionEnabled=true,
            Emission=new("ffae4d"),EmissionEnergyMultiplier=1.5f };
        shade.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        var glow = new OmniLight3D { Name="BedsideLight",Position=shade.Position,OmniRange=1.38f,
            LightColor=new("ffad51"),LightEnergy=.41f,ShadowEnabled=false,DistanceFadeEnabled=true,
            DistanceFadeBegin=7,DistanceFadeLength=2 };
        home.AddChild(glow);
        _facilityLights.Add(glow);
    }

    private void BuildLowerTea(Node3D home)
    {
        FacilityTable(home,"TeaTable",new(3.23f,.004f,1.20f),new(1.22f,.7435f,.76f));
        var settings = new Node3D { Name = "TeaSource" };
        home.AddChild(settings);
        RuralPropGeometry.Part(settings,"Cloth",RuralPropGeometry.DrapedCloth(1.22f,.76f,.145f),
            Vector3.Zero, MosqueFinish("bookcloth","d4c593",.39f));
        RuralPropModels.Teapot(settings,"Teapot",new(.143f,.002f,-.134f)).RotationDegrees=new(0,33f,0);
        foreach (float side in new[] {-1f,1f})
        {
            var c = new Vector3(.372f*side,.003f,.075f*side);
            RuralPropModels.Cup(settings,"Teacup",c).RotationDegrees = new(0,side<0 ? 180 : 0,0);
            DiscoveryCylinder(settings,"Tea",.036f,.036f,.003f,c+Vector3.Up*.061f,"884715");
        }
        home.AddChild(new MeshInstance3D { Name="TeaSetting", Mesh=BakeTeaModel(settings), Position=new(3.23f,.772f,1.2f) });
        foreach (int side in new[] {-1,1})
        {
            var stool=RuralPropModels.Stool(home,"TeaStool",new(3.23f+side*.866f,.004f,1.23f+side*.10f));
            var body = new StaticBody3D { Name="SeatContact",CollisionLayer=2,CollisionMask=0 };
            stool.AddChild(body);
            RuralPropGeometry.AttachMemberContacts(stool,body);
            _facilityBodies.Add(body);
        }
        MosqueWood(home,"KitchenShelf",new(1.54f,.055f,.29f),new(3.38f,1.53f,2.34f),true);
        foreach (var x in new[] {2.74f,4.02f})
            MosqueWood(home,"ShelfSupport",new(.065f,.28f,.20f),new(x,1.363f,2.38f));
        for (int i=0;i<3;i++)
        {
            var x=2.89f+i*.255f;
            DiscoveryCylinder(home,"StorageTin",.082f,.082f,.202f,new(x,1.6585f,2.34f),
                i==0 ? "7b917d" : i==1 ? "ad6840" : "dfcfad");
            DiscoveryCylinder(home,"TinLid",.085f,.085f,.028f,new(x,1.773f,2.34f),"695443");
        }
        FacilityRadiator(home,"TeaRoomRadiator",new(4.96f,.45f,1.18f),-90);
    }
}
