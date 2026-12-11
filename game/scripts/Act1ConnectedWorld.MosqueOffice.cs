using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // The west hall wall owns both portals. The study meets its outer face
    // at X=-7.175; only the level threshold continues through the reveal.
    private void BuildMosqueImamOffice(Node3D complex)
    {
        var room = _mosqueRoom!;
        var office = new Node3D { Name = "MosqueImamOffice" };
        room.AddChild(office);
        office.SetMeta("presentationRole","working study; ordinary books, correspondence and household tools; no new story facts");
        office.SetMeta("clearFloorRect",new Rect2(-9.40f,.31f,2.225f,3.82f));
        InteriorReflectionProbes.Add(office,"StudyReflection",new(-8.31f,1.52f,2.22f),new(2.56f,3.10f,4.14f),.65f);
        BuildMosqueOfficeShell(office);
        BuildMosqueOfficeRoof(office);

        // Door is a direct child of the room: saved pose, use target and
        // full sweep all refer to this local frame. With the 2 mm margin
        // the sweep stays in Z=.9155..2.153, clear of the cabinet and chair.
        var door=FacilityManualDoor(room,"MosqueLibrary","mosque/library",new(-6.90f,0,.95f),1.20f,2.30f,0,-90);
        door.Hinge.GetNode<MeshInstance3D>("MosqueLibraryLeaf").MaterialOverride=MosqueFinish("walnut","f6dbad",.91f,.52f);
        // The hall already has its own oak casing. Only the return into
        // the office and the sign over the hall casing belong here.
        foreach (float z in new[]{.86f,2.24f})
            MosqueWood(room,"OfficeDoorJamb"+z,new(.058f,2.38f,.089f),new(-7.204f,1.19f,z));
        MosqueWood(room,"OfficeDoorLintel",new(.058f,.102f,1.475f),new(-7.204f,2.431f,1.55f));
        MosqueWood(room,"OfficeDoorTablet",new(.05f,.148f,.51f),new(-6.60f,2.71f,1.55f));
        MosquePrintedSign(room,"OfficeDoorLabel","Кабинет",new(-6.557f,2.71f,1.55f),90,.53f,"signs-main",5);
        var leafTrim=new HallTrim();
        var finish=MosqueFinish("walnut","edd1a4",.7f,.44f);
        foreach (float face in new[]{-.038f,.038f})
        {
            foreach (float z in new[]{.096f,1.104f})
                leafTrim.Add(finish,new(face,1.155f,z),new(.012f,2.06f,.056f));
            foreach (float y in new[]{.144f,.836f,2.167f})
                leafTrim.Add(finish,new(face,y,.60f),new(.012f,.056f,.955f));
        }
        leafTrim.Mount(door.Hinge,"OfficeDoorMouldings");

        BuildOfficeCabinet(office);
        BuildOfficeWorkstation(room,office);
        var board=new Node3D { Name="OfficeCorrespondence",Position=new(-8.42f,1.58f,4.068f),
            Rotation=new(0,Mathf.Pi*.5f,0) };
        office.AddChild(board);
        MosqueWood(board,"OfficeNoticeBoard",new(.031f,.71f,1.10f),Vector3.Zero);
        AddVisualBox(board,"Felt",new(.008f,.65f,1.04f),new(.018f,0,0),"546d61","cloth").MaterialOverride=HallPaint("496257");
        for (int i=0;i<3;i++)
        {
            float z=(i-1)*.317f;
            float y=i==1?.041f:-.023f;
            MosqueOfficeDocument(board,"PinnedNote"+i,new(.023f,y,z),.228f,"documents-b",i==2?3:i,pinned:true);
            DiscoveryCylinder(board,"NotePin"+i,.008f,.008f,.012f,new(.03f,y+.113f,z),"a58a4d").RotationDegrees=new(0,0,90);
        }
        office.AddChild(new Label3D { Name="OfficeNotesTitle", Text=string.Empty });
        office.AddChild(new Label3D { Name="OfficeLetterHeading", Text=string.Empty });
        var pendant = new MeshInstance3D { Name="OfficePendant",Mesh=BuildHallPendant(false),
            Position=new(-8.29f,2.90f,2.22f),CastShadow=GeometryInstance3D.ShadowCastingSetting.Off };
        office.AddChild(pendant);
        var light=new OmniLight3D { Name="OfficeWarmLight",Position=new(-8.29f,2.47f,2.22f),
            LightColor=new Color("ffe6bf"),LightEnergy=.62f,OmniRange=3.12f,LightSize=.12f,LightSpecular=.045f,ShadowEnabled=true };
        office.AddChild(light); _facilityLights.Add(light);
    }

    private void BuildMosqueOfficeShell(Node3D office)
    {
        var contact=GetNode<CollisionShape3D>("Act1CoreWorldGreybox/AgentBExteriorWorld/AgentB_TerrainCollision/AgentB_TerrainFaces");
        var toOffice=office.GlobalTransform.AffineInverse()*contact.GlobalTransform;
        var faces=((ConcavePolygonShape3D)contact.Shape).GetFaces().Select(p=>toOffice*p).ToArray();
        var ground=MosqueTerrainBounds(faces,new(-9.60f,0,.11f),new(-7.175f,0,4.33f));
        float bottom=Mathf.Min(-.14f,ground.Minimum-.035f);
        FacilitySolid(office,"OfficePlinth",new(2.425f,-.08f-bottom,4.22f),
            new(-8.3875f,(bottom-.08f)*.5f,2.22f),"908878","stone");
        var floor=FacilitySolid(office,"OfficeTimberFloor",new(2.425f,.08f,4.22f),
            new(-8.3875f,-.04f,2.22f),"ae835b","wood_furniture");
        floor.MaterialOverride=MosqueFinish("walnut","ebcdaa",1.24f,.6f);
        MosqueWood(office,"OfficeDoorSill",new(.55f,.08f,1.30f),new(-6.90f,-.04f,1.55f),true);
        var ceiling=FacilitySolid(office,"OfficeCeiling",new(2.225f,.09f,3.82f),new(-8.2875f,2.945f,2.22f),"eee2cb","wood_painted_trim");
        ceiling.MaterialOverride=HallPaint("efdfc3");

        // Four pieces around a clear opening. The window node owns both the
        // thin glass and its contact, turned with the complete sash.
        const float sill=.928f, head=2.448f, centreZ=2.22f;
        void West(string name,float y0,float y1,float z0,float z1)
        {
            FacilitySolid(office,"OfficeWestWall"+name,new(.20f,y1-y0,z1-z0),
                new(-9.5f,(y0+y1)*.5f,(z0+z1)*.5f),MosqueHallPaint,"wood_painted_trim");
            var lining=AddVisualBox(office,"OfficeWallpaper"+name,new(.012f,y1-y0,z1-z0),
                new(-9.394f,(y0+y1)*.5f,(z0+z1)*.5f),"f2e7cb","paper");
            lining.MaterialOverride=MosqueFinish("wallpaper","d5d3b9",1.3f);
        }
        West("Apron",0,sill,.11f,4.33f); West("Head",head,3.046f,.11f,4.33f);
        West("Left",sill,head,.11f,1.47f); West("Right",sill,head,2.97f,4.33f);
        foreach (float sign in new[]{-1f,1f})
        {
            float z=centreZ+sign*2.01f;
            FacilitySolid(office,"OfficeGableReturn"+sign,new(2.225f,3.046f,.2f),
                new(-8.2875f,1.523f,z),MosqueHallPaint,"wood_painted_trim");
            AddVisualBox(office,"OfficeEndWallpaper"+sign,new(2.212f,2.90f,.012f),
                new(-8.281f,1.45f,z-sign*.106f),"e9d8b6","paper").MaterialOverride=MosqueFinish("wallpaper","d5d3b9",1.3f);
        }

        FacilityWindow(office,"OfficeWindow",new(-9.50f,(sill+head)*.5f,centreZ),new(1.50f,head-sill));
        var window=office.GetNode<Node3D>("OfficeWindow");
        window.Rotation=new(0,-Mathf.Pi*.5f,0);
        foreach (var piece in window.GetChildren().OfType<MeshInstance3D>())
            piece.MaterialOverride=piece.Name=="Glass" ? ExteriorMosquePane(window.GlobalBasis.Z) : HallPaint(MosqueCornicePaint);
        window.GetNode<MeshInstance3D>("Glass").CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        var trim=new HallTrim();
        var walnut=MosqueFinish("walnut","dbc095",.81f,.56f);
        var ivory=HallPaint(MosqueCornicePaint);
        var green=HallPaint(MosqueRecessPaint);
        var exterior=HallPaint(MosqueHallPaint);
        var panels=HallPaint("50756a");
        var bead=HallPaint("98a88e");
        // Finish the reveal, including the sill, on both sides of the pane.
        foreach (float side in new[]{-1f,1f})
        {
            trim.Add(ivory,new(-9.498f,1.688f,centreZ+side*.748f),new(.25f,1.536f,.044f));
            trim.Add(ivory,new(-9.649f,1.694f,centreZ+side*.797f),new(.072f,1.624f,.129f));
            trim.Add(green,new(-9.651f,1.694f,centreZ+side*.867f),new(.048f,1.64f,.026f));
            trim.Add(ivory,new(-9.369f,1.69f,centreZ+side*.774f),new(.049f,1.562f,.078f));
            trim.Add(ivory,new(-9.496f,1.688f+side*.758f,centreZ),new(.243f,.046f,1.49f));
            trim.Add(ivory,new(-9.661f,1.503f,centreZ+side*2.053f),new(.075f,3.073f,.155f));
            trim.Add(ivory,new(-9.546f,1.503f,centreZ+side*2.156f),new(.16f,3.073f,.06f));
            trim.Add(exterior,new(-8.38f,3.013f,centreZ+side*2.091f),new(2.424f,.12f,.081f));
        }
        trim.Add(ivory,new(-9.54f,2.084f,centreZ),new(.1f,.044f,1.483f));
        trim.Add(ivory,new(-9.644f,.893f,centreZ),new(.198f,.071f,1.824f));
        trim.Add(ivory,new(-9.641f,2.524f,centreZ),new(.105f,.134f,1.818f));
        trim.Add(green,new(-9.67f,2.61f,centreZ),new(.142f,.048f,1.96f));
        trim.Add(walnut,new(-9.338f,.907f,centreZ),new(.207f,.047f,1.694f));
        trim.Add(ivory,new(-9.36f,2.464f,centreZ),new(.063f,.082f,1.65f));

        // End-grain beads, skirting, low dado and the cornice. The narrow
        // panels to either side of the door stop before its inward swing.
        void Dado(Vector3 at,float length,float yaw)
        {
            var basis=new Basis(Vector3.Up,yaw);
            void Rail(Material m,float y,float h,float z,float d) =>
                trim.Add(m,at+basis*new Vector3(0,y,z),new(length,h,d),yaw);
            Rail(panels,.408f,.816f,.008f,.016f);
            Rail(walnut,.057f,.114f,.021f,.043f);
            Rail(walnut,.835f,.047f,.025f,.055f);
            Rail(bead,.786f,.026f,.019f,.029f);
            Rail(ivory,2.845f,.115f,.028f,.056f);
            Rail(walnut,2.796f,.026f,.034f,.07f);
            int divisions=Mathf.Max(1,Mathf.RoundToInt(length/.42f));
            for (int i=0;i<divisions;i++)
            {
                float x=(i+.5f)*length/divisions-length*.5f;
                trim.Add(bead,at+basis*new Vector3(x,.445f,.018f),new(.022f,.663f,.012f),yaw);
            }
        }
        Dado(new(-9.388f,0,centreZ),3.798f,Mathf.Pi*.5f);
        Dado(new(-8.28f,0,.322f),2.21f,0);
        Dado(new(-8.28f,0,4.118f),2.21f,Mathf.Pi);
        Dado(new(-7.175f,0,.566f),.49f,-Mathf.Pi*.5f);
        Dado(new(-7.175f,0,3.204f),1.82f,-Mathf.Pi*.5f);
        for (int i=1;i<15;i++)
            trim.Add(walnut,new(-9.4f+i*2.225f/15,.0005f,centreZ),new(.003f,.001f,3.82f));

        // Individual weatherboards with a lapped drip, cut at the reveals.
        using var siding=new RoofWork();
        for (int i=0;i<20;i++)
        {
            float y=i*.152f;
            void Row(Vector3 a,Vector3 b,Vector3 n) => siding.Run(a,b,n,Vector3.Up,
                (-.003f,0),(.032f,0),(.014f,.152f),(-.003f,.152f));
            foreach (float sign in new[]{-1f,1f})
            {
                float z=centreZ+sign*2.11f;
                Row(new(-9.60f,y,z),new(-7.175f,y,z),Vector3.Back*sign);
            }
            if (y+.152f<=sill || y>=head)
                Row(new(-9.60f,y,.11f),new(-9.60f,y,4.33f),Vector3.Left);
            else
            {
                Row(new(-9.60f,y,.11f),new(-9.60f,y,1.47f),Vector3.Left);
                Row(new(-9.60f,y,2.97f),new(-9.60f,y,4.33f),Vector3.Left);
            }
        }
        siding.Install(office,"OfficeLappedClapboards",MosqueHallPaint);
        trim.Mount(office,"OfficeJoinery");
    }

    // A transverse gable enters the hall below its bed mould. The two
    // valley-free slopes shed clear of the main entrance and office glass.
    private static void BuildMosqueOfficeRoof(Node3D office)
    {
        const float reach=2.28f, ridge=3.96f, slope=.370f, west=-9.775f, east=-7.155f;
        using var iron=new RoofWork(); using var edge=new RoofWork();
        using var fascia=new RoofWork(); using var paint=new RoofWork();
        using var snow=new RoofWork();
        Vector3 Point(float x,float z,float lift=0) => new(x,ridge-slope*Mathf.Abs(z)+lift,z+2.22f);
        foreach (float s in new[]{-1f,1f})
        {
            var a=Point(west,0); var b=Point(east,0);
            var c=Point(east,s*reach); var d=Point(west,s*reach);
            var t=Vector3.Back*s;
            var drop=Vector3.Down*.117f;
            iron.Face(a,b,c,d,Vector3.Up);
            fascia.Face(a+drop,b+drop,c+drop,d+drop,Vector3.Down);
            fascia.Beam(d+drop,c+drop,t*.018f,Vector3.Up*.094f);
            fascia.Beam(a+drop,d+drop,Vector3.Right*.018f,Vector3.Up*.094f);
            edge.Beam(a+drop,d+drop,Vector3.Right*.022f,Vector3.Up*.014f);
            iron.Beam(a-Vector3.Up*.017f,d-Vector3.Up*.017f,Vector3.Right*.022f,Vector3.Up*.044f);
            iron.Beam(c-Vector3.Up*.017f,d-Vector3.Up*.017f,t*.022f,Vector3.Up*.044f);
            iron.Run(b,c,Vector3.Right,Vector3.Up,(-.114f,-.004f),(-.114f,.021f),(-.086f,.05f),
                (-.079f,.188f),(-.015f,.186f),(0,-.004f));
            for (int i=1;i<6;i++)
            {
                float x=Mathf.Lerp(west,east,i/6f);
                edge.Beam(Point(x,0,.013f),Point(x,s*reach,.013f),Vector3.Right*.014f,Vector3.Up*.021f);
            }
            if (VillageSeason.Winter)
            {
                var p=Point(west,0,.086f); var q=Point(east-.073f,0,.086f);
                var r=Point(east-.073f,1.98f*s,.071f); var u=Point(west,1.83f*s,.077f);
                snow.Face(p,q,r,u,Vector3.Up);
                snow.Face(u,r,r-Vector3.Up*.08f,u-Vector3.Up*.08f,t);
                snow.Face(u,p,p-Vector3.Up*.09f,u-Vector3.Up*.09f,Vector3.Left);
            }
        }
        edge.Beam(Point(west,0),Point(east,0),Vector3.Back*.072f,Vector3.Up*.048f);
        for (int i=0;i<6;i++)
        {
            float y=3.04f+i*.138f;
            float w=(ridge-.103f-y)/slope;
            float top=Mathf.Min(y+.138f,ridge-.103f);
            float v=(ridge-.103f-top)/slope;
            Vector3 Front(float z,float h,float x) => new(x,h,z+2.22f);
            paint.Face(Front(-w,y,-9.628f),Front(w,y,-9.628f),
                Front(v,top,-9.608f),Front(-v,top,-9.608f),Vector3.Left);
            paint.Face(Front(-w,y,-9.628f),Front(w,y,-9.628f),
                Front(w,y,-9.59f),Front(-w,y,-9.59f),Vector3.Down);
        }
        fascia.Beam(new(-9.634f,3.015f,.065f),new(-9.634f,3.015f,4.375f),Vector3.Right*.042f,Vector3.Up*.052f);
        iron.Install(office,"OfficeRoof",MosqueIronColour,"roof_metal");
        edge.Install(office,"OfficeRoofStandingSeams","38675f","roof_metal");
        fascia.Install(office,"OfficeEaves",MosqueCornicePaint);
        paint.Install(office,"OfficeWestGable",MosqueHallPaint);
        if (VillageSeason.Winter) snow.Install(office,"OfficeRoofSnow","e6ebef","snow_roof");
    }

    private void BuildOfficeCabinet(Node3D office)
    {
        // Front is -Z in cabinet space. The handles face away from the
        // wall and all books have their rounded spines towards the reader.
        var cabinet=new Node3D { Name="OfficeBookcase",Position=new(-8.37f,0,.556f),Rotation=new(0,Mathf.Pi,0) };
        office.AddChild(cabinet);
        var trim=new HallTrim();
        var oak=MosqueFinish("walnut","f3cd98",.88f,.38f);
        var recess=MosqueFinish("walnut","cbb58e",.92f,.86f);
        var gilt=HallPaint("b99759",.58f);
        var books=new[]{ "305452","6e4235","7c714c","3f4757","695242","3e645c" };
        MosqueWood(cabinet,"Back",new(1.425f,1.95f,.028f),new(0,1.103f,.154f),tint:"c6af8a");
        MosqueWood(cabinet,"Plinth",new(1.532f,.137f,.38f),new(0,.0685f,0),true);
        MosqueWood(cabinet,"Cornice",new(1.562f,.078f,.379f),new(0,2.104f,0),true).MaterialOverride=oak;
        trim.Add(gilt,new(0,2.061f,-.177f),new(1.51f,.009f,.012f));
        foreach (float s in new[]{-1f,1f})
        {
            MosqueWood(cabinet,"Side"+s,new(.059f,1.933f,.336f),new(s*.718f,1.101f,0),true).MaterialOverride=oak;
            float x=s*.357f;
            // Each leaf has a solid recessed lower panel and a glass upper
            // panel. The glass sits in a small rebate behind the stiles.
            foreach (float off in new[]{-.321f,.321f})
                trim.Add(oak,new(x+off,1.095f,-.173f),new(.06f,1.917f,.047f));
            foreach (float h in new[]{.171f,.58f,2.02f})
                trim.Add(oak,new(x,h,-.173f),new(.589f,.068f,.047f));
            trim.Add(recess,new(x,.37f,-.169f),new(.60f,.385f,.025f));
            trim.Add(oak,new(x,.37f,-.185f),new(.513f,.271f,.012f));
            var glass=FacilitySolid(cabinet,"GlazedDoor"+s,new(.588f,1.382f,.009f),
                new(x,1.298f,-.174f),"cbdcd1","glass");
            glass.MaterialOverride=MosqueGlazing();
            glass.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
            foreach (float h in new[]{.356f,1.816f})
                trim.Add(gilt,new(s*.713f,h,-.187f),new(.021f,.121f,.035f));
            foreach (float h in new[]{.995f,1.123f})
                trim.Add(gilt,new(s*.046f,h,-.213f),new(.024f,.023f,.041f));
            var pull=DiscoveryCylinder(cabinet,"BrassPull"+s,.01f,.01f,.16f,new(s*.046f,1.059f,-.233f),"b79250");
            pull.MaterialOverride=gilt;
        }
        for (int shelf=0;shelf<4;shelf++)
        {
            float y=.606f+shelf*.348f;
            trim.Add(oak,new(0,y-.014f,0),new(1.385f,.028f,.287f));
            for (int group=0;group<2;group++)
            {
                float x=group==0?-.652f:.07f;
                for (int i=0;i<9-(shelf+group)%3;i++)
                {
                    float width=.047f+((i+2*shelf+group)%4)*.009f;
                    float h=.232f+.017f*((i/2+shelf+3*group)%5);
                    string colour=books[(group*3+shelf+i/3)%books.Length];
                    var book=AddMosqueShelfBook(cabinet,$"OfficeBook{group}_{shelf}_{i}",
                        new(width,h,.202f),new(x+width*.5f,y,-.021f+.004f*(i%3)),colour);
                    book.SetSurfaceOverrideMaterial(1,MosqueFinish("paper","ede0bf",.32f));
                    x+=width+.004f;
                }
            }
        }
        trim.Mount(cabinet,"CabinetTrim");
    }

    private void BuildOfficeWorkstation(Node3D room, Node3D office)
    {
        var desk=new Node3D { Name="MosqueImamDesk", Position=new(-8.596f,0,3.669f) };
        room.AddChild(desk);
        var polished=MosqueFinish("walnut","f2cea1",.81f,.32f);
        var oil=MosqueFinish("walnut","e8c69f",.87f,.62f);
        var brass=HallPaint("b99050",.64f);
        var trim=new HallTrim();
        MosqueWood(desk,"Top",new(1.40f,.052f,.742f),new(0,.76f,0),true).MaterialOverride=polished;
        trim.Add(oil,new(0,.691f,.28f),new(1.262f,.091f,.059f));
        trim.Add(oil,new(-.61f,.691f,0),new(.059f,.091f,.581f));
        trim.Add(oil,new(.455f,.083f,.01f),new(.337f,.166f,.502f));
        trim.Add(brass,new(0,.747f,-.371f),new(1.343f,.005f,.002f));
        using var legs=new RoofWork();
        foreach (float z in new[]{-.28f,.28f})
            legs.Turn(new(-.61f,0,z),12,(0,.032f),(.032f,.037f),(.068f,.026f),(.487f,.039f),
                (.511f,.05f),(.544f,.052f),(.57f,.039f),(.604f,.047f),(.734f,.047f));
        legs.Install(desk,"TurnedDeskLegs","926842").MaterialOverride=oil;
        MosqueWood(desk,"DrawerPedestal",new(.40f,.608f,.593f),new(.455f,.43f,.01f),true).MaterialOverride=oil;
        for (int i=0;i<3;i++)
        {
            float y=.235f+i*.192f;
            trim.Add(polished,new(.455f,y,-.300f),new(.366f,.176f,.027f));
            trim.Add(oil,new(.455f,y,-.316f),new(.312f,.12f,.008f));
            foreach (float x in new[]{.392f,.518f}) trim.Add(brass,new(x,y,-.333f),new(.019f,.021f,.031f));
            trim.Add(brass,new(.455f,y,-.346f),new(.145f,.014f,.014f));
        }
        trim.Mount(desk,"DeskJoinery");
        var pad=AddVisualBox(desk,"WritingPad",new(.74f,.005f,.585f),new(-.057f,.7885f,-.02f),"38544b","cloth");
        pad.MaterialOverride=HallPaint("31483f");
        var notebook=AddVisualBox(room,"MosqueImamNotebook",new(.316f,.016f,.247f),
            desk.Position+new Vector3(-.193f,.799f,-.054f),"d6c7a5","paper");
        notebook.MaterialOverride=MosqueFinish("paper","ffffff",.30f);
        MosqueOfficeDocument(desk,"OpenNotebookLeft",new(-.266f,.8076f,-.054f),.14f,"documents-a",0);
        MosqueOfficeDocument(desk,"OpenNotebookRight",new(-.12f,.8076f,-.054f),.14f,"documents-a",2);
        for (int i=0;i<3;i++)
            MosqueOfficeDocument(desk,"Letters"+i,new(.407f,.7866f+i*.0015f,.172f),.144f,"documents-a",i==2?1:3,i*3-3);
        MosqueOfficeDocument(desk,"OfficeExpenseSheet",new(-.56f,.7866f,-.133f),.176f,"documents-a",2,-7);
        MosqueOfficeDocument(desk,"MosqueNikahBlank",new(.15f,.7916f,-.079f),.226f,"nikah-blank",yaw:-2);
        FacilityRod(desk,"Pencil",new(-.112f,.795f,-.228f),new(.043f,.795f,-.25f),.0037f,"976642");

        var cup=new MosqueBookSurface();
        var china=new Vector3(-.562f,.786f,.165f);
        HallTurning(cup,china,20,(0,0),(.04f,0),(.073f,.009f),(.073f,.014f),(.043f,.01f),(0,.009f));
        HallTurning(cup,china,20,(0,.009f),(.031f,.009f),(.042f,.077f),(.044f,.093f),
            (.04f,.093f),(.038f,.077f),(.028f,.018f),(0,.018f));
        for (int i=0;i<9;i++)
        {
            Vector3 Handle(int step) => china+new Vector3(.034f+.024f*Mathf.Sin(step*Mathf.Pi/9),
                .054f+.022f*Mathf.Cos(step*Mathf.Pi/9),0);
            HallStrut(cup,Handle(i),Handle(i+1),.004f);
        }
        var porcelain=new ArrayMesh();
        cup.Commit(porcelain,"Porcelain",HallPaint("eee5ce",.055f));
        desk.AddChild(new MeshInstance3D { Name="TeaCup",Mesh=porcelain });
        DiscoveryCylinder(desk,"Tea",.036f,.036f,.002f,china+Vector3.Up*.069f,"744024");

        // Upholstered chair, with an open back and raked head rail. The
        // clear strip from its right side to the doorway exceeds a metre.
        var chair=new Node3D { Name="OfficeChair", Position=new(-8.535f,0,2.77f), RotationDegrees=new(0,-8,0) };
        office.AddChild(chair);
        MosqueWood(chair,"Seat",new(.467f,.051f,.458f),new(0,.414f,0),true);
        var cushion=AddVisualBox(chair,"WovenSeat",new(.455f,.06f,.445f),new(0,.4695f,0),"507066","cloth");
        cushion.Mesh=MosqueJoineryBox(new(.455f,.06f,.445f),.027f);
        cushion.MaterialOverride=MosqueFinish("bookcloth","b5cbb4",.36f,.94f);
        var joinery=new HallTrim();
        foreach (float s in new[]{-1f,1f})
        {
            foreach (float z in new[]{-.187f,.187f})
                joinery.Add(oil,new(s*.189f,.197f,z),new(.038f,.394f,.038f));
            joinery.Add(oil,new(s*.189f,.196f,0),new(.026f,.027f,.374f));
            MosqueWood(chair,"BackPost"+s,new(.039f,.521f,.042f),new(s*.195f,.684f,-.244f),
                rotation:new(.096f,0,0));
        }
        joinery.Mount(chair,"ChairJoinery");
        MosqueWood(chair,"Back",new(.433f,.135f,.039f),new(0,.896f,-.267f),true).MaterialOverride=polished;
        MosqueWood(chair,"LowerRail",new(.385f,.058f,.034f),new(0,.679f,-.242f));
        BuildOfficeLamp(desk,brass);
    }

    private void BuildOfficeLamp(Node3D desk, Material brass)
    {
        var baseAt=new Vector3(.551f,.786f,-.123f);
        var shadeAt=baseAt+new Vector3(-.157f,.368f,.012f);
        var bronze=new MosqueBookSurface();
        var enamel=new MosqueBookSurface();
        var lining=new MosqueBookSurface();
        HallTurning(bronze,baseAt,24,(0,0),(.095f,0),(.094f,.014f),(.084f,.022f),(.056f,.025f),
            (.047f,.041f),(.025f,.055f),(.013f,.064f),(.013f,.347f),(.024f,.353f),(.023f,.371f),(0,.384f));
        HallStrut(bronze,baseAt+Vector3.Up*.364f,shadeAt+Vector3.Up*.076f,.011f);
        HallTurning(bronze,shadeAt,24,(.132f,-.044f),(.136f,-.037f),(.133f,-.031f),(.122f,-.031f));
        HallTurning(bronze,shadeAt,16,(.034f,.059f),(.027f,.079f),(.019f,.087f),(0,.088f));
        HallTurning(enamel,shadeAt,24,(.132f,-.036f),(.122f,.004f),(.093f,.043f),
            (.065f,.061f),(.034f,.067f),(0,.067f));
        HallTurning(lining,shadeAt,24,(0,.033f),(.086f,.021f),(.127f,-.04f));
        var lamp=new ArrayMesh();
        bronze.Commit(lamp,"Brass",brass);
        enamel.Commit(lamp,"GreenEnamel",new StandardMaterial3D { AlbedoColor=new Color("174c40"),Roughness=.19f });
        lining.Commit(lamp,"ShadeLining",new StandardMaterial3D { AlbedoColor=new Color("ffdfac"),
            EmissionEnabled=true,Emission=new Color("ffdca1"),EmissionEnergyMultiplier=.85f });
        desk.AddChild(new MeshInstance3D { Name="DeskLampShade",Mesh=lamp,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
        var light=new OmniLight3D { Name="DeskPool",Position=shadeAt-Vector3.Up*.085f,
            LightColor=new Color("ffdfa6"),LightEnergy=.26f,OmniRange=.91f,LightSize=.079f,LightSpecular=.19f };
        desk.AddChild(light); _facilityLights.Add(light);
    }
}
