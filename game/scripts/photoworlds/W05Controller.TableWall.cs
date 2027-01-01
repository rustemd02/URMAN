using Godot;

namespace Urman.Godot;

public partial class W05Controller
{
    private void BuildCellarTableWall(StaticBody3D table)
    {
        // The table faces -Z. Carry its rear stiles through the worktop to
        // the toe rail, leaving the full kneehole between the original legs.
        const float worktop = .86f, sill = 1.43f, glassHeight = .56f, glassWidth = .63f;
        var paneCentre = new Vector3(-.755f, sill + glassHeight * .5f, .38f);
        Solid(table, "LimeInfill", new(1.43f, 1.22f, .086f), new(.355f, 1.47f, .365f), _plaster, .005f);
        Solid(table, "Soffit", new(2.14f, .195f, .12f), new(0, 2.9575f, .357f), _plaster, .005f);

        using var joinery = new SurfaceTool();
        joinery.Begin(Mesh.PrimitiveType.Triangles);
        using var backing = new SurfaceTool();
        backing.Begin(Mesh.PrimitiveType.Triangles);
        void Timber(Vector3 size, Vector3 at, float tilt = 0f) =>
            joinery.AppendFrom(RuralPropGeometry.ChamferBox(size, .003f), 0,
                new Transform3D(new Basis(Vector3.Right, tilt), at));
        void Boards(float left, float span, float bottom, float height, float z, int count)
        {
            float width = span / count;
            var plank = RuralPropGeometry.ChamferBox(new(width, height, .022f), .002f);
            for (int i = 0; i < count; i++)
                backing.AppendFrom(plank, 0, new Transform3D(Basis.Identity,
                    new(left + (i + .5f) * width, bottom + height * .5f, z)));
        }

        foreach (var x in new[] { -1.12f, 1.12f })
        {
            Timber(new(.10f, .74f, .064f), new(x, .37f, .412f));
            Timber(new(.10f, 1.22f, .144f), new(x, 1.47f, .372f));
            Timber(new(.10f, .195f, .144f), new(x, 2.9575f, .372f));
        }
        Timber(new(2.14f, .095f, .064f), new(0, .0475f, .412f));
        Boards(-1.07f, 2.14f, .095f, .645f, .41f, 14);
        Boards(-.36f, 1.43f, worktop, 1.22f, .419f, 10);
        Timber(new(.08f, 1.22f, .144f), new(-.40f, 1.47f, .372f));
        Timber(new(glassWidth, .09f, .144f), new(-.755f, 2.035f, .372f));
        Timber(new(glassWidth, .08f, .201f), new(-.755f, 1.39f, .3435f));
        Boards(-1.07f, glassWidth, worktop, .49f, .382f, 5);
        foreach (var x in new[] { -.86f, -.65f })
            Timber(new(.03f, glassHeight, .087f), new(x, paneCentre.Y, .38f));

        // A deep cupboard with inset panels and a boarded back, then the
        // short plaster return and cornice up to the underside of the ceiling.
        foreach (var y in new[] { 2.1125f, 2.8275f })
            Timber(new(2.36f, .065f, .375f), new(0, y, .2575f));
        foreach (var x in new[] { -1.12f, 1.12f })
            Timber(new(.10f, .65f, .336f), new(x, 2.47f, .27f));
        Boards(-1.07f, 2.14f, 2.145f, .65f, .417f, 14);
        foreach (var x in new[] { -.40f, .355f })
            Timber(new(.08f, .65f, .063f), new(x, 2.47f, .1335f));
        foreach (var y in new[] { 2.18f, 2.76f })
            Timber(new(2.14f, .07f, .036f), new(0, y, .183f));
        foreach (var x in new[] { -.755f, -.0225f, .7325f })
            backing.AppendFrom(RuralPropGeometry.ChamferBox(new(x < -.4f ? .63f : .675f, .51f, .026f), .003f),
                0, new Transform3D(Basis.Identity, new(x, 2.47f, .178f)));
        Timber(new(2.36f, .065f, .18f), new(0, 3.0875f, .355f));

        // The small return at the foot of each pull sits flush with its recessed panel.
        var pull = RuralPropGeometry.Lathe("CellarCupboardPull", [
            new(0, 0), new(.018f, 0), new(.018f, .004f), new(.008f, .007f),
            new(.008f, .018f), new(.019f, .024f), new(.020f, .032f),
            new(.015f, .038f), new(0, .041f)
        ], 12);
        using var handles = new SurfaceTool();
        handles.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var x in new[] { -.515f, .24f, .47f })
            handles.AppendFrom(pull, 0, new Transform3D(new Basis(Vector3.Right, -Mathf.Pi * .5f), new(x, 2.29f, .165f)));
        var brass = handles.Commit();
        RuralPropGeometry.Part(table, "CupboardPulls", brass, Vector3.Zero, RuralPropMaterials.Surface("brass"));
        table.AddChild(new CollisionShape3D { Name = "PullContact", Shape = brass.CreateTrimeshShape() });

        foreach (var top in new[] { 1.28f, 1.74f })
        {
            Timber(new(1.32f, .038f, .252f), new(.355f, top - .019f, .196f));
            foreach (var x in new[] { -.185f, .895f })
            {
                Timber(new(.065f, .235f, .038f), new(x, top - .1555f, .303f));
                Timber(new(.05f, .216f, .04f), new(x, top - .108f, .214f), -Mathf.Pi * .25f);
            }
        }
        var wood = joinery.Commit();
        RuralPropGeometry.Part(table, "ShelfJoinery", wood, Vector3.Zero, _darkWood);
        table.AddChild(new CollisionShape3D { Name = "JoineryContact", Shape = wood.CreateTrimeshShape() });
        var boards = backing.Commit();
        RuralPropGeometry.Part(table, "RecessedBoarding", boards, Vector3.Zero, _wood);
        table.AddChild(new CollisionShape3D { Name = "BoardingContact", Shape = boards.CreateTrimeshShape() });

        var linen = RuralPropMaterials.Surface("curtain", "d2beaa");
        Solid(table, "LinenFold", new(.31f, .026f, .196f), new(.67f, 1.293f, .186f), linen, .012f);
        Solid(table, "LinenReturn", new(.297f, .024f, .185f), new(.664f, 1.318f, .18f), linen, .011f);
        var pot = RuralPropModels.Teapot(table, "ShelfTeapot", new(.02f, 1.74f, .19f));
        var glaze = RuralPropMaterials.Surface("ceramic", "316268");
        var trim = RuralPropMaterials.Surface("ceramic", "d5c3a0");
        foreach (var child in pot.GetChildren())
            if (child is MeshInstance3D part)
                part.MaterialOverride = part.Name.ToString() is "GlazeBand" or "LidKnob" ? trim : glaze;
        RuralPropGeometry.AttachMemberContacts(pot, table);

        // Sample only the garden inside each pane of the 1800 x 1200 print.
        // The projecting sill, jambs and mullions above remain physical from both sides.
        var print = JournalUi.PhotoBookFrontTexture("P-CELLAR");
        var glass = new StandardMaterial3D
        {
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = .43f, MetallicSpecular = .14f,
            AlbedoTexture = print, AlbedoColor = new Color("686962"),
            EmissionEnabled = true, EmissionTexture = print, Emission = new Color("fff9ed"),
            EmissionOperator = BaseMaterial3D.EmissionOperatorEnum.Multiply,
            EmissionEnergyMultiplier = print is null ? .47f : .65f
        };
        using var panes = new SurfaceTool();
        panes.Begin(Mesh.PrimitiveType.Triangles);
        void Pane(int i, float u0, float u1)
        {
            void Corner(int right, int bottom)
            {
                panes.SetNormal(Vector3.Forward);
                panes.SetUV(new Vector2((right == 0 ? u0 : u1) / 1800f, (4f + 122f * bottom) / 1200f));
                panes.AddVertex(paneCentre + new Vector3((.5f - (i + right) / 3f) * glassWidth,
                    (.5f - bottom) * glassHeight, 0));
            }
            Corner(0, 0); Corner(1, 0); Corner(1, 1);
            Corner(0, 0); Corner(1, 1); Corner(0, 1);
        }
        Pane(0, 1282, 1354);
        Pane(1, 1399, 1465);
        Pane(2, 1505, 1545);
        RuralPropGeometry.Part(table, "GardenLight", panes.Commit(), Vector3.Zero, glass);
        table.AddChild(new CollisionShape3D { Name = "PaneContact", Position = paneCentre,
            Shape = new BoxShape3D { Size = new(glassWidth, glassHeight, .012f) } });
    }
}
