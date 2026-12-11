using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    internal const string MosqueCarpetTexturePath = MosqueWarmMaterials + "carpet-albedo.png";
    private const float MosqueCarpetThickness = .002f;

    private MeshInstance3D BuildMosquePrayerMatField(Node3D room)
    {
        var timber = room.GetNode<MeshInstance3D>("MosqueTimberFloor");
        var floorTop = timber.Position.Y + timber.Mesh.GetAabb().End.Y;
        var q = MosqueLocalQibla.Normalized();
        var across = new Vector3(-q.Z,0,q.X);
        var fabric = new StandardMaterial3D
        {
            AlbedoTexture = MosqueTexture(MosqueCarpetTexturePath),
            AlbedoColor = new Color("789a96"), Roughness = .97f, MetallicSpecular = .10f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        // Each two-millimetre support is paired with its own visible floor.
        // No hidden carpet or contact bridges the basement stairwell.
        MeshInstance3D Field(string suffix)
        {
            var deck = room.GetNode<MeshInstance3D>("MosqueTimberFloor"+suffix);
            var bounds = deck.Transform * deck.Mesh.GetAabb();
            float x0 = bounds.Position.X, z0 = bounds.Position.Z, x1 = bounds.End.X, z1 = bounds.End.Z;
            var carpet = FacilitySolid(room, "MosquePrayerCarpet" + suffix,
                new(bounds.Size.X, MosqueCarpetThickness, bounds.Size.Z),
                new(deck.Position.X, floorTop+MosqueCarpetThickness*.5f, deck.Position.Z), "4b6257", "fabric");
            carpet.MaterialOverride = MosqueFinish("bookcloth", "748e84", .9f);
            carpet.SetMeta("carpetFloorRect", new Rect2(x0,z0,x1-x0,z1-z0));
            carpet.SetMeta("carpetTopMetres", floorTop+MosqueCarpetThickness);
            carpet.SetMeta("qiblaBearingDegrees", MosqueQiblaBearingDegrees);
            carpet.SetMeta("textureUpDirection", q);
            carpet.SetMeta("presentationRole","woven floor with separate prayer rugs aligned to the existing qibla");
            using var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            foreach (var corner in new Vector2[] { new(x0,z0),new(x1,z0),new(x1,z1),new(x0,z0),new(x1,z1),new(x0,z1) })
            {
                var point = new Vector3(corner.X,floorTop+.0029f,corner.Y);
                tool.SetNormal(Vector3.Up);
                // The four quiet weft bands line up with the three loose rows.
                tool.SetUV(new(point.Dot(across)/5.72f,(-point.Dot(q)+1.50f)/5.72f));
                tool.AddVertex(point-carpet.Position);
            }
            var surface = new MeshInstance3D { Name = "MosquePatternedCarpetSurface", Mesh = tool.Commit(),
                MaterialOverride = fabric, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            surface.SetMeta("textureConsumer",MosqueCarpetTexturePath);
            surface.SetMeta("textureUpDirection",q);
            surface.SetMeta("textureTileMetres",new Vector2(5.72f,5.72f));
            carpet.AddChild(surface);
            return carpet;
        }
        var main = Field("");
        Field("Library");
        Field("East");

        // The commissioned two-cell textile already includes the woven arch,
        // edge binding and flower border. Map one complete cell to each rug.
        var art = MosqueTexture("res://assets/textures/civic/mosque_prayer_carpet_v2_albedo.png");
        var shades = new List<Material>();
        foreach (var tint in new[] { "efdbba", "e1d7c6", "d2ccad", "fff0cf" })
            shades.Add(new StandardMaterial3D { AlbedoTexture = art, AlbedoColor = new Color(tint),
                Roughness = .98f, MetallicSpecular = .09f, TextureRepeat = false,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic });
        var cloth = new[] { PrayerRugMesh(0), PrayerRugMesh(1) };
        var threads = new List<Transform3D>();
        void Rug(string name, float x, float z, int cell, int shade)
        {
            var pose = new Transform3D(new Basis(Vector3.Up, Mathf.Atan2(-q.X,-q.Z)),new(x,floorTop+.003f,z));
            var rug = new MeshInstance3D { Name=name, Transform=pose, Mesh=cloth[cell],
                MaterialOverride=shades[shade], CastShadow=GeometryInstance3D.ShadowCastingSetting.Off };
            room.AddChild(rug);
            rug.SetMeta("qiblaLocalDirection",q);
            foreach (var end in new[] { -1f, 1f })
            for (int i=0; i<36; i++)
            {
                var length = .028f + .006f*Mathf.Sin(3.41f*i);
                threads.Add(pose * MosqueBoxTransform(new(-.42f+i*.024f,.0009f,end*(.648f+length*.5f)),
                    new(.009f,.0018f,length),.08f*Mathf.Cos(i*1.76f)));
            }
        }
        for (int row=0; row<3; row++)
        for (int column=0; column<6; column++)
            Rug($"MosquePrayerRug{row}_{column}",-4.30f+column*1.05f,-.78f+row*1.43f,column%2,(column+row*2)%3);
        Rug("MosqueImamPrayerRug",-.55f,-2.20f,0,3);
        MosqueBatch(room,"ShortWovenFringe",threads,MosqueFinish("paper","c2a776",.28f));
        main.SetMeta("individualPrayerRugs",19);
        return main;
    }

    private static ArrayMesh PrayerRugMesh(int cell)
    {
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 Point(float u,float v) => new((u-.5f)*.90f,.004f,(v-.5f)*1.30f);
        void Vertex(float u,float v)
        {
            tool.SetNormal(Vector3.Up);
            tool.SetUV(new((u+cell)*.5f,v));
            tool.AddVertex(Point(u,v));
        }
        // UV origin is at the head (-Z). Neither axis mirrors when tiled.
        Vertex(0,0); Vertex(1,0); Vertex(1,1);
        Vertex(0,0); Vertex(1,1); Vertex(0,1);
        var corners = new Vector2[]{ new(0,0),new(1,0),new(1,1),new(0,1) };
        for (int i=0; i<4; i++)
        {
            var a = corners[i]; var b = corners[(i+1)%4];
            var left = Point(a.X,a.Y); var right = Point(b.X,b.Y);
            var down = Vector3.Down*.004f;
            tool.SetNormal(Vector3.Up.Cross(right-left).Normalized());
            foreach (var p in new[] { left,left+down,right+down,left,right+down,right })
            {
                tool.SetUV(new Vector2((cell+.01f)*.5f,.5f));
                tool.AddVertex(p);
            }
        }
        return tool.Commit();
    }
}
