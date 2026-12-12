using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public static partial class StyleBenchmarkInteriorFactory
{
    // Runs on the saved interior plan, before its exterior projection is made.
    // Keep the named owners and their transforms: only their local surfaces change.
    private static void DressBabaiWingFurniture(Node3D wing)
    {
        foreach (var job in DressBabaiWingFurnitureJobs(wing)) job();
    }

    private static IEnumerable<Action> DressBabaiWingFurnitureJobs(Node3D wing)
    {
        void Fabric(string path, float radius)
        {
            var visible = wing.GetNode<MeshInstance3D>(path + "/Visible");
            var bounds = visible.Mesh.GetAabb();
            visible.Mesh = RuralPropGeometry.BevelBox(bounds.Size, radius);
        }
        yield return () =>
        {
            Fabric("Bedroom/BedMattress", .09f);
            wing.GetNode<MeshInstance3D>("Bedroom/BedQuilt/Visible").Mesh = Bedspread(1.72f,1.36f,.242f,overFoot:true);
            Fabric("Bedroom/BedQuiltBorder", .021f);
            for (var i = 0; i < 4; i++)
            {
                var pillow = wing.GetNode<MeshInstance3D>($"Bedroom/BedPillow{i}/Visible");
                pillow.Mesh = Pillow(pillow.Mesh.GetAabb().Size);
            }
        };
        yield return () =>
        {
            Fabric("Attic/AtticMattress", .07f);
            var pillow = wing.GetNode<MeshInstance3D>("Attic/AtticPillow/Visible");
            pillow.Mesh = Pillow(pillow.Mesh.GetAabb().Size);
            var quilt = wing.GetNode<MeshInstance3D>("Attic/AtticQuilt/Visible");
            quilt.Mesh = Bedspread(1.017f,1.35f,.184f,overFoot:false);
            quilt.RotationDegrees = new(0,-90,0);
            Fabric("Attic/AtticBedBlanketFold", .04f);
        };

        yield return () =>
        {
            var cradle = wing.GetNode<StaticBody3D>("Attic/AtticCradle");
            var pieces = new List<(Vector3 Size, Vector3 Centre)>();
            // All timber stays inside the original .90 x .35 x .50 envelope.
            // The floor is a real shallow bed, with open rails instead of a solid cube.
            pieces.Add((new(.82f, .035f, .42f), new(0, -.105f, 0)));
            foreach (var x in new[] { -.425f, .425f })
            foreach (var z in new[] { -.225f, .225f })
                pieces.Add((new(.05f, .35f, .05f), new(x, 0, z)));
            foreach (var z in new[] { -.225f, .225f })
            {
                pieces.Add((new(.80f, .04f, .05f), new(0, .155f, z)));
                pieces.Add((new(.80f, .04f, .05f), new(0, -.09f, z)));
                for (var i = 0; i < 7; i++)
                    pieces.Add((new(.022f, .225f, .025f), new(-.33f + i * .11f, .0325f, z)));
            }
            foreach (var x in new[] { -.425f, .425f })
            {
                pieces.Add((new(.05f, .04f, .40f), new(x, .155f, 0)));
                for (var i = 0; i < 3; i++)
                    pieces.Add((new(.025f, .225f, .022f), new(x, .0325f, -.11f + i * .11f)));
            }
            cradle.GetNode<MeshInstance3D>("Visible").Mesh = WingFurnitureTimber(pieces, .006f);
            // Retain the old contact node/name, repurpose it for the visible bed floor.
            var contact = cradle.GetNode<CollisionShape3D>("Contact");
            for (var i = 0; i < pieces.Count; i++)
            {
                var shape = i == 0 ? contact : new CollisionShape3D { Name = "RailContact" + i };
                shape.Shape = new BoxShape3D { Size = pieces[i].Size };
                shape.Position = pieces[i].Centre;
                if (i != 0) cradle.AddChild(shape);
            }
            RuralPropGeometry.Block(cradle, "CradleBedding", new(.77f, .045f, .37f), new(0, -.065f, 0),
                PainterlyMaterialLibrary.ForColor("d5cdb8", "fabric_upholstery", sheltered: true), .02f);
        };

        yield return () =>
        {
            var tv = wing.GetNode<StaticBody3D>("Attic/AtticOldTv");
            var casing = new List<(Vector3 Size, Vector3 Centre)>
            {
                (new(.50f, .42f, .32f), new(0, 0, .04f)),
                (new(.50f, .045f, .08f), new(0, .1875f, -.16f)),
                (new(.50f, .045f, .08f), new(0, -.1875f, -.16f)),
                (new(.045f, .33f, .08f), new(-.2275f, 0, -.16f)),
                (new(.065f, .33f, .08f), new(.2175f, 0, -.16f))
            };
            var tvMesh = WingFurnitureTimber(casing, .012f);
            tv.GetNode<MeshInstance3D>("Visible").Mesh = tvMesh;
            // The shell recess is shallow; use its actual surface for the fixed contact.
            tv.GetNode<CollisionShape3D>("Contact").Shape = tvMesh.CreateTrimeshShape();
            var screen = wing.GetNode<MeshInstance3D>("Attic/AtticOldTvGlass/Visible");
            screen.Mesh = RuralPropGeometry.BevelBox(new(.36f, .30f, .02f), .009f);
            screen.Position = new(-.01f, 0, .035f);
            var knob = RuralPropGeometry.Lathe("WingTvKnob", [new(0, 0), new(.018f, 0),
                new(.020f, .004f), new(.018f, .018f), new(0, .018f)], 20);
            var plastic = PainterlyMaterialLibrary.ForColor("625c50", "plastic_abs", sheltered: true);
            foreach (var y in new[] { -.09f, .035f })
                RuralPropGeometry.Part(tv, "TuningKnob" + y, knob, new(.215f, y, -.179f), plastic, new(-90, 0, 0));
        };
    }

    // Two fabric faces meet at the sewn edge. The fill compresses at the
    // corners, so the upper and lower pillows can settle into one another.
    private static ArrayMesh Pillow(Vector3 size)
    {
        const int steps = 12;
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        void Vertex(int i, int j, int side)
        {
            float u = i * (2f/steps) - 1f, v = j * (2f/steps) - 1f;
            float fullness = Mathf.Sqrt(Mathf.Max(0,(1-u*u)*(1-v*v)));
            float crease = .056f*Mathf.Cos(13f*u+v)*Mathf.Pow(v,6) + .038f*Mathf.Sin(14f*v)*Mathf.Pow(u,6);
            float seam = .012f*(u*u+v*v) + .004f*Mathf.Sin(4f*u-3f*v);
            tool.SetUV(new((u+1)*size.X*.5f,(v+1)*size.Z*.5f));
            tool.AddVertex(new(size.X*.5f*u*(.966f+.034f*v*v),
                seam + side*size.Y*.5f*fullness*(1+crease),size.Z*.5f*v*(.945f+.055f*u*u)));
        }
        foreach (var side in new[] { -1,1 })
        for (var j = 0; j < steps; j++)
        for (var i = 0; i < steps; i++)
        {
            int a = side > 0 ? i : i+1, b = side > 0 ? i+1 : i;
            Vertex(a,j,side); Vertex(b,j,side); Vertex(b,j+1,side);
            Vertex(a,j,side); Vertex(b,j+1,side); Vertex(a,j+1,side);
        }
        tool.Index();
        tool.GenerateNormals();
        return tool.Commit();
    }

    // Width runs across the mattress. The double bed has a free foot edge,
    // while the narrow quilt is tucked in behind the steel foot rail.
    private static ArrayMesh Bedspread(float width, float length, float drop, bool overFoot)
    {
        const int columns = 24, rows = 22;
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        void Vertex(int i, int j)
        {
            float u = i/(float)columns-.5f, v = Mathf.Min(j,rows)/(float)rows-.5f;
            float foot = Mathf.Max(j-rows,0)/3f;
            float side = Mathf.Max(0,Mathf.Abs(u)-.5f)*8f;
            float x = Mathf.Clamp(u,-.5f,.5f)*width;
            float z = v*length;
            float folds = Mathf.Sin(23*z+6*u)+.38f*Mathf.Sin(35*z-8*u);
            float loft = .047f + .004f*Mathf.Cos(22*x)*Mathf.Cos(22*z)+.003f*folds;
            float edge = overFoot && v > 0 ? 0f : Mathf.Pow(2f*Mathf.Abs(v),12f);
            float y = loft - edge*.095f - Mathf.Sqrt(side*side+foot*foot)*drop*(.96f+.035f*folds);
            x += Mathf.Sign(x)*side*(.022f+.011f*folds);
            z += foot*(.045f+.008f*Mathf.Cos(29*x));
            tool.SetUV(new(u*width,z));
            tool.AddVertex(new(x,y,z));
        }
        for (var j = 0; j < rows+(overFoot ? 3 : 0); j++)
        for (var i = -3; i < columns+3; i++)
        {
            Vertex(i,j); Vertex(i+1,j); Vertex(i+1,j+1);
            Vertex(i,j); Vertex(i+1,j+1); Vertex(i,j+1);
        }
        tool.Index();
        tool.GenerateNormals();
        return tool.Commit();
    }

    // Only the immutable mesh children of a single prop take part. Keep
    // indexed handle tubes separate from the unindexed lathed bodies.
    private static void BatchFixedFittings(Node3D owner)
    {
        var groups = owner.GetChildren().OfType<MeshInstance3D>().GroupBy(member =>
            (Material: member.MaterialOverride, Indexed: member.Mesh is ArrayMesh mesh && mesh.SurfaceGetArrayIndexLen(0) > 0));
        foreach (var group in groups)
        {
            if (group.Count() < 2 || group.Key.Material is not { } material) continue;
            using var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            foreach (var part in group) tool.AppendFrom(part.Mesh, 0, part.Transform);
            RuralPropGeometry.Part(owner, "FixedParts", tool.Commit(), Vector3.Zero, material);
            foreach (var part in group) part.Free();
        }
    }

    private static void HangCoat(Node3D root, string name, Vector3 at, string color, bool againstRear = false)
    {
        var coat = Prop(root, name, new(.50f,1f,.08f), at, color, "fabric_upholstery");
        var cloth = coat.GetNode<MeshInstance3D>("Visible");
        float front = againstRear ? 1f : -1f;
        float height = againstRear ? .86f : 1f;
        using var outer = new SurfaceTool();
        outer.Begin(Mesh.PrimitiveType.Triangles);
        outer.AppendFrom(RuralPropGeometry.BowedPanel(.416f,height,.069f,.085f,-front*.033f),0,Transform3D.Identity);
        var sleeve = RuralPropGeometry.BowedPanel(.133f,.70f,.073f,.054f,.006f);
        foreach (var side in new[] { -1, 1 })
            outer.AppendFrom(sleeve,0,new Transform3D(new Basis(Vector3.Back,side*.164f),new(.218f*side,height*.5f-.378f,front*.012f)));
        cloth.Mesh = outer.Commit();
        var trim = PainterlyMaterialLibrary.ForColor("3c443f","fabric_upholstery",sheltered:true);
        RuralPropGeometry.Part(coat,"FoldedCollar", RuralPropGeometry.BowedPanel(.204f,.102f,.035f,.04f,.014f),
            new(0,height*.5f-.03f,.043f*front),trim);
        RuralPropGeometry.Block(coat,"Placket",new(.025f,height-.12f,.012f),new(0,-.023f,.039f*front),trim,.004f);
        RuralPropGeometry.Tube(coat,"HangingPeg",new(0,height*.5f,-front*.078f),new(0,height*.5f,front*.027f),
            .014f, PainterlyMaterialLibrary.ForColor("5d4a38","wood_prop",sheltered:true),8);
    }

    private static void Pendant(Node3D room, string name, string cord, Vector3 at, string color, float energy,
        float range, bool shadow, float ceiling = BabaiHousePlan.Headroom)
    {
        Light(room,name,at,color,energy,range,shadow);
        var glass = RuralPropGeometry.Lathe("MilkGlassBulb", [new(0,-.044f),new(.022f,-.039f),new(.037f,-.02f),
            new(.038f,.007f),new(.021f,.034f),new(.018f,.06f),new(0,.06f)],16);
        RuralPropGeometry.Part(room,name+"Glass",glass,at,
            PainterlyMaterialLibrary.ForColor("f0e6c8","glass",sheltered:true)).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        var shade = RuralPropGeometry.Lathe("BabaiEnamelShade", [new(.024f,.14f),new(.036f,.128f),new(.047f,.086f),
            new(.104f,.069f),new(.166f,.036f),new(.186f,.009f),new(.181f,.002f),new(.16f,.03f),
            new(.098f,.061f),new(.025f,.08f),new(.024f,.14f)],24);
        RuralPropGeometry.Part(room, name+"Shade", shade, at, PainterlyMaterialLibrary.ForColor("c4b799","enamel",sheltered:true));
        var dark = PainterlyMaterialLibrary.ForColor("3e3a34","painted",sheltered:true);
        RuralPropGeometry.Tube(room,cord,at+Vector3.Up*.05f,at with { Y = ceiling },.006f,dark,8);
        RuralPropGeometry.Tube(room,name+"Socket",at+Vector3.Up*.043f,at+Vector3.Up*.145f,.022f,dark,12);
    }

    private static void BedLamp(Node3D room, string prefix, Vector3 at)
    {
        var stem = RuralPropGeometry.Lathe("BabaiTurnedLamp", [new(0,0),new(.087f,0),new(.092f,.014f),
            new(.075f,.031f),new(.045f,.043f),new(.035f,.065f),new(.051f,.119f),new(.038f,.165f),
            new(.02f,.192f),new(.018f,.272f),new(.017f,.374f),new(.024f,.381f),new(0,.395f)],16);
        RuralPropGeometry.Part(room,prefix+"Stem",stem,at,PainterlyMaterialLibrary.ForColor("73553b","wood_prop",sheltered:true));
        var shade = RuralPropGeometry.Lathe("BabaiBedShade",[new(.132f,.225f),new(.136f,.237f),new(.074f,.36f),
            new(.016f,.379f),new(.016f,.371f),new(.068f,.354f),new(.126f,.227f),new(.132f,.225f)],20);
        RuralPropGeometry.Part(room,prefix+"Shade",shade,at,PainterlyMaterialLibrary.ForColor("d8b88e","fabric_pattern",sheltered:true));
    }

    private static ArrayMesh WingFurnitureTimber(List<(Vector3 Size, Vector3 Centre)> parts, float bevel)
    {
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var part in parts)
            surface.AppendFrom(RuralPropGeometry.BevelBox(part.Size, bevel), 0,
                new Transform3D(Basis.Identity, part.Centre));
        return surface.Commit();
    }
}
