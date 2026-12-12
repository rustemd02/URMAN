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
        var plate = new Node3D { Name = "PoliceMainEnamelSign", Position = new(1.88f,1.84f,4.538f) };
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
        RuralPropGeometry.Block(plate, "PressedSteel", new(1.04f, .155f, .024f),
            Vector3.Zero, RuralPropMaterials.Surface("steel", "192c43"), .009f);
        plate.AddChild(new MeshInstance3D { Name = "EnamelFace", Mesh = new QuadMesh { Size = new(1.036f, .151f) },
            Position = new(0, 0, .0126f), MaterialOverride = enamel });
        PoliceSignPlate(room,"PoliceReceptionInformation","police_hours.png",new(1.88f,1.45f,4.536f),new(.49f,.41f));
        PoliceSignPlate(room,"PoliceStaffDoorPlate-1","police_staff.png",new(-2.30f,2.49f,-.829f),new(.44f,.13f));
        PoliceSignPlate(room,"PoliceStoreDoorPlate1","police_store.png",new(2.30f,2.49f,-.829f),new(.44f,.13f));
        PoliceSignPlate(room,"PoliceBlankFormsPlate","police_forms.png",new(3.43f,1.41f,-.829f),new(.68f,.14f));
        PoliceSignPlate(room, "ApplicationSample", "police_form.png",
            new(4.58f,1.81f,-.764f), new(.383f,.54f), paper:true);
        PoliceSignPlate(room, "ReceptionNotice", "police_hours.png",
            new(5.04f,1.85f,-.755f), new(.427f,.36f));
        PoliceDeskPrint(room,"PoliceForms","police_form.png",new(.245f,.325f));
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

    private static void PoliceDeskPrint(Node3D room,string target,string file,Vector2 size,bool facingOfficer = false)
    {
        var surface=room.GetNode<MeshInstance3D>(target);
        var height=surface.Mesh!.GetAabb().Size.Y*.5f;
        room.AddChild(new MeshInstance3D {Name=target+"PrintedTop",Position=surface.Position+Vector3.Up*(height+.001f),
            Basis=new Basis(Vector3.Up, facingOfficer ? Mathf.Pi : 0) * new Basis(Vector3.Right, -Mathf.Pi/2),
            Mesh=new QuadMesh {Size=size},
            MaterialOverride=PolicePrintedMaterial(file,paper:true),CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
    }
}
