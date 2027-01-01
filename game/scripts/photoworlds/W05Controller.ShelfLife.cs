using Godot;

namespace Urman.Godot;

public partial class W05Controller
{
    private static void DressCellarShelf(StaticBody3D shelf, bool boxSide)
    {
        // Same vessels as the kitchen and dairy stall. Their profiles start at the foot.
        var jar = RuralPropGeometry.Lathe("FairPreserves", [new(0,0), new(.053f,0), new(.059f,.008f),
            new(.06f,.025f), new(.06f,.128f), new(.056f,.141f), new(.044f,.15f), new(.044f,.16f)], 16);
        var lid = RuralPropGeometry.Lathe("CellarJarLid", [new(.044f,.156f), new(.048f,.156f),
            new(.048f,.166f), new(.046f,.17f), new(0,.17f)], 16);
        var jug = RuralPropGeometry.Lathe("BabaiCreamJug", [new(0,0), new(.059f,0), new(.084f,.09f),
            new(.052f,.157f), new(.05f,.195f), new(.062f,.205f), new(.055f,.209f), new(.044f,.19f), new(.046f,.151f)], 20);
        var dish = RuralPropGeometry.Lathe("BabaiSoupDish", [new(0,0), new(.071f,0), new(.126f,.044f),
            new(.123f,.049f), new(.066f,.008f), new(0,.008f)], 20);
        var tub = RuralPropGeometry.Lathe("BabaiLaundryTub", [new(0,0), new(.16f,0), new(.219f,.16f),
            new(.226f,.17f), new(.221f,.182f), new(.209f,.176f), new(.157f,.014f), new(0,.014f)], 24);
        var pail = RuralPropGeometry.Lathe("BabaiKitchenPail", [new(0,0), new(.116f,0), new(.152f,.257f),
            new(.16f,.265f), new(.15f,.27f), new(.142f,.257f), new(.11f,.008f), new(0,.008f)], 20);
        var can = RuralPropGeometry.Lathe("FairMilkCan", [new(0,0), new(.134f,0), new(.14f,.02f),
            new(.133f,.03f), new(.133f,.31f), new(.128f,.34f), new(.092f,.38f), new(.092f,.422f)], 24);
        var cap = RuralPropGeometry.Lathe("CellarCanLid", [new(.092f,.42f), new(.10f,.42f),
            new(.10f,.438f), new(.016f,.44f), new(.021f,.46f), new(0,.46f)], 20);

        using var fruit = new SurfaceTool();
        using var china = new SurfaceTool();
        using var metal = new SurfaceTool();
        using var enamel = new SurfaceTool();
        foreach (var batch in new[] { fruit, china, metal, enamel }) batch.Begin(Mesh.PrimitiveType.Triangles);
        void Set(SurfaceTool batch, Mesh mesh, int level, float x, float z, float scale = 1f, float lift = 0f) =>
            batch.AppendFrom(mesh, 0, new Transform3D(Basis.Identity.Scaled(Vector3.One * scale),
                new Vector3(boxSide ? x : -x, .48f + .88f * level + lift, z)));
        void Preserve(int level, float x, float z, float scale)
        {
            Set(fruit, jar, level, x, z, scale);
            Set(metal, lid, level, x, z, scale);
        }

        // The foot of the next plate rests on the sloping inside of the previous dish.
        void Plates(int level, float x, float z, int count)
        {
            const float step = .008f + (.071f - .066f) * (.049f - .008f) / (.123f - .066f);
            for (var i = 0; i < count; i++) Set(china, dish, level, x, z, lift: step * i);
        }

        // On the left leave z [-.13, 1.24] open all the way up, including the space for hands.
        if (boxSide)
        {
            Set(metal, pail, 0, .08f, -.54f, .93f);
            Set(enamel, tub, 0, .11f, 1.66f);
            Preserve(1, .055f, -1.61f, 1.19f);
            Preserve(1, .043f, -1.43f, 1.19f);
            Preserve(1, .24f, -1.68f, .92f);
            Preserve(1, .26f, -1.53f, .92f);
            Preserve(1, .23f, -1.33f, 1.08f);
            Set(china, jug, 1, .18f, -.78f);
            Set(china, jug, 1, .26f, -.55f, .82f);
            Plates(1, .15f, 1.69f, 5);
            Set(enamel, tub, 2, .03f, -1.12f, .87f);
        }
        else
        {
            Set(china, can, 0, .12f, -1.46f);
            Set(metal, cap, 0, .12f, -1.46f);
            Set(metal, pail, 0, .02f, -1.07f);
            Set(enamel, tub, 0, .04f, .92f, .93f);
            Plates(1, .19f, -.87f, 4);
            Set(china, jug, 1, .11f, -.55f, .94f);
            Preserve(1, .08f, .82f, 1.16f);
            Preserve(1, .05f, 1.00f, 1.16f);
            Preserve(1, .25f, .93f, .9f);
            Set(enamel, tub, 2, .02f, 1.48f);
            Plates(2, .12f, 1.92f, 3);
        }

        void Attach(SurfaceTool batch, string name, string kind, string tint)
        {
            var finish = RuralPropMaterials.Surface(kind, tint);
            batch.Index();
            if (finish.NormalTexture is not null) batch.GenerateTangents();
            RuralPropGeometry.Part(shelf, name, batch.Commit(), Vector3.Zero, finish);
        }
        Attach(fruit, "Preserves", "ceramic", boxSide ? "8c4031" : "94804a");
        Attach(china, "DairyWare", "ceramic", "efe2bf");
        Attach(metal, "Tinware", "steel", "809080");
        Attach(enamel, "WashBasins", "enamel", "82afb5");
    }
}
