using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private static readonly Dictionary<string,StandardMaterial3D> PoliceSignMaterials=new();
    private static Dictionary<string,Rect2>? _policeSignImageRegions;

    private static Rect2 PoliceSignImageRegion(string file)
    {
        if(_policeSignImageRegions is null)
        {
            using var doc=System.Text.Json.JsonDocument.Parse(global::Godot.FileAccess.GetFileAsString(
                "res://content/world/act1_police_signs_imagegen.v1.json"));
            _policeSignImageRegions=new(StringComparer.Ordinal);
            foreach(var row in doc.RootElement.GetProperty("assets").EnumerateArray())
            {
                var uv=row.GetProperty("uvRegion").EnumerateArray().Select(x=>x.GetSingle()).ToArray();
                _policeSignImageRegions.Add(row.GetProperty("file").GetString()!,new(uv[0],uv[1],uv[2],uv[3]));
            }
        }
        return _policeSignImageRegions[file];
    }

    private static StandardMaterial3D PolicePrintedMaterial(string file,bool paper=false,bool vinyl=false)
    {
        var key=file+":"+paper+":"+vinyl;
        if(PoliceSignMaterials.TryGetValue(key,out var saved))return saved;
        var source=ResourceLoader.Load<Texture2D>("res://assets/textures/police_signage_imagegen_v1/"+file)
            ??throw new InvalidOperationException("Missing police sign artwork: "+file);
        using var image=source.GetImage();
        if(image.IsCompressed())image.Decompress();
        image.GenerateMipmaps();
        var region=PoliceSignImageRegion(file);
        var material=new StandardMaterial3D
        {
            AlbedoTexture=ImageTexture.CreateFromImage(image), Roughness=paper ? .94f:.42f,
            MetallicSpecular=paper ? .08f:.32f,
            CullMode=paper ? BaseMaterial3D.CullModeEnum.Disabled:BaseMaterial3D.CullModeEnum.Back,
            TextureFilter=BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            Uv1Scale=new(region.Size.X,region.Size.Y,1),
            Uv1Offset=new(region.Position.X,region.Position.Y,0),
            Transparency=vinyl?BaseMaterial3D.TransparencyEnum.Alpha:BaseMaterial3D.TransparencyEnum.Disabled,
            AlphaScissorThreshold=.35f
        };
        material.SetMeta("printAspect",image.GetWidth()*region.Size.X/(image.GetHeight()*region.Size.Y));
        material.SetMeta("artworkOrigin","built-in ImageGen; Cyrillic lettering is part of generated image");
        PoliceSignMaterials[key]=material;
        return material;
    }

    private static Node3D PoliceSignPlate(Node3D parent,string name,string file,Vector3 at,Vector2 size,
        float yaw=0,bool paper=false)
    {
        var artwork=PolicePrintedMaterial(file,paper);
        if(!paper)size.Y=size.X/(float)artwork.GetMeta("printAspect").AsDouble();
        var root=new Node3D {Name=name,Position=at,RotationDegrees=new(0,yaw,0)};
        parent.AddChild(root);
        var thickness=paper ? .0003f:.018f;
        RuralPropGeometry.Block(root,"Backing",new(size.X,size.Y,thickness),Vector3.Zero,
            RuralPropMaterials.Surface(paper?"plywood":"steel",paper?"d4cebf":"afb3ad"),paper ? .00003f:.004f);
        if(paper)
            CivicSurfaceLibrary.Paper(root,"PrintedFace",size-Vector2.One*.001f,
                new(0,0,thickness*.5f+.0005f),artwork,curl:.0015f);
        else
            root.AddChild(new MeshInstance3D {Name="PrintedFace",Position=new(0,0,thickness*.5f+.0008f),
                Mesh=new QuadMesh {Size=size-Vector2.One*.005f},MaterialOverride=artwork,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
        var radius=paper ? .002f:Math.Min(.006f,size.Y*.025f);
        var inset=paper ? .012f:Math.Min(.025f,size.Y*.16f);
        foreach(var x in new[]{-1f,1f})foreach(var y in new[]{-1f,1f})
        {
            if(paper&&y<0)continue;
            var p=new Vector3(x*(size.X*.5f-inset),y*(size.Y*.5f-inset),thickness*.5f+.002f);
            root.AddChild(new MeshInstance3D {Name="Fastener"+x+"_"+y,Position=p,Rotation=new(Mathf.Pi*.5f,0,0),
                Mesh=new CylinderMesh {TopRadius=radius,BottomRadius=radius,Height=.002f,RadialSegments=12},
                MaterialOverride=RuralPropMaterials.Surface("zinc","b5b9b5"),
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
            if(!paper)root.AddChild(new MeshInstance3D {Name="ScrewSlot"+x+"_"+y,
                Position=p+Vector3.Back*.0016f,Rotation=new(0,0,.45f),
                Mesh=new BoxMesh {Size=new(radius*1.35f,.0008f,.0003f)},
                MaterialOverride=new StandardMaterial3D {AlbedoColor=new Color("454b4e"),Roughness=.8f},
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
        }
        root.SetMeta("signagePolicy","printed Cyrillic artwork on a fixed physical plate; bevelled edge and real fasteners; no floating text or billboard");
        return root;
    }

    private static void BuildPoliceSignage(Node3D room)
    {
        foreach(var label in room.FindChildren("*",nameof(Label3D),true,false).OfType<Label3D>())
            if(label.Name=="NameBoardText"||label.Name.ToString().StartsWith("Police",StringComparison.Ordinal))label.Visible=false;
        room.GetNode<MeshInstance3D>("NameBoard").Visible = false;
        var plate = new Node3D { Name = "PoliceMainEnamelSign" };
        room.AddChild(plate);
        // Original enamel artwork includes its own brass edging and four fasteners.
        // Sample only the rectangular face of the unmodified 2172 x 724 source.
        var enamel = new StandardMaterial3D
        {
            AlbedoTexture = ResourceLoader.Load<Texture2D>(
                "res://assets/textures/police_signage_imagegen_v1/district_enamel.png")
                ?? throw new InvalidOperationException("District enamel sign texture missing"),
            Uv1Offset = new(28f / 2172, 212f / 724, 0),
            Uv1Scale = new(2116f / 2172, 298f / 724, 1),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            Roughness = .38f, MetallicSpecular = .22f
        };
        RuralPropGeometry.Block(plate, "PressedSteel", new(3.54f, .52f, .046f),
            Vector3.Zero, RuralPropMaterials.Surface("steel", "192c43"), .009f);
        plate.AddChild(new MeshInstance3D { Name = "EnamelFace", Mesh = new QuadMesh { Size = new(3.53f, .51f) },
            Position = new(0, 0, .024f), MaterialOverride = enamel });
        PoliceSignPlate(room,"PoliceReceptionInformation","police_hours.png",new(1.8f,1.73f,4.548f),new(.58f,.483f));
        PoliceSignPlate(room,"PoliceReceptionEnamelSign","police_reception.png",new(-3.09f,2.71f,.471f),new(1.35f,.2475f));
        // Plates follow the rebuilt plan: everything hangs on the lobby face of the one partition.
        const float face=.468f;
        PoliceSignPlate(room,"PoliceStaffDoorPlate-1","police_staff.png",new(-5.15f,2.38f,face),new(.38f,.10f));
        PoliceSignPlate(room,"PoliceStaffDoorPlate1","police_store.png",new(3.65f,2.38f,face),new(.38f,.10f));
        PoliceSignPlate(room,"PoliceBlankFormsPlate","police_forms.png",new(4.95f,1.4f,face),new(.56f,.124f));
        PoliceSignPlate(room,"PoliceFilesCabinetPlate","police_files.png",new(-4.95f,1.6f,-7.288f),new(.72f,.158f));
        PoliceSignPlate(room, "ApplicationSample", "police_form.png",
            new(2.47f, 1.84f, .505f), new(.38f, .54f), paper: true);
        foreach (var (x, text) in new[]
        {
            (2.05f, "ПРИЁМ\n\nОбратитесь\nк участковому\nза стойкой."),
            (2.89f, "ЗАЯВЛЕНИЕ\n\nБланки и ручка\nна столе\nсправа.")
        })
        {
            RuralPropGeometry.Block(room, "NoticeSheet", new(.38f, .54f, .002f),
                new(x, 1.84f, .503f), new StandardMaterial3D { AlbedoColor = new Color("e0d9c4") }, 0);
            room.AddChild(new Label3D { Name = "NoticeInk", Text = text, FontSize = 42, PixelSize = .00095f,
                OutlineSize = 0, DoubleSided = false, Shaded = true, Modulate = new Color("303841"),
                Position = new(x, 1.84f, .506f) });
        }
        PoliceDeskPrint(room,"PoliceForms","police_form.png",new(.245f,.325f));
        PoliceDeskPrint(room,"PolicePaperStack","police_form.png",new(.215f,.295f));
        PoliceDeskPrint(room,"PoliceLedger","police_ledger.png",new(.294f,.362f));
        foreach(var label in room.FindChildren("DistrictDoorLettering*",nameof(Label3D),true,false).OfType<Label3D>())
        {
            label.Visible=false;
            var lettering=PolicePrintedMaterial("police_car.png",vinyl:true);
            var aspect=(float)lettering.GetMeta("printAspect").AsDouble();
            var size=aspect>1.28f/.15f?new Vector2(1.28f,1.28f/aspect):new Vector2(.15f*aspect,.15f);
            var decal=new MeshInstance3D {Name="PoliceDoorVinyl"+label.Name,
                Mesh=VehicleVisualFactory.DistrictBand(Mathf.Sign(label.Position.X),size,.008f),
                MaterialOverride=lettering,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off};
            label.GetParent().AddChild(decal);
        }
    }

    private static void PoliceDeskPrint(Node3D room,string target,string file,Vector2 size)
    {
        var surface=room.GetNode<MeshInstance3D>(target);
        var height=surface.Mesh!.GetAabb().Size.Y*.5f;
        room.AddChild(new MeshInstance3D {Name=target+"PrintedTop",Position=surface.Position+Vector3.Up*(height+.001f),
            Rotation=new(-Mathf.Pi*.5f,0,0),Mesh=new QuadMesh {Size=size},
            MaterialOverride=PolicePrintedMaterial(file,paper:true),CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
    }
}
