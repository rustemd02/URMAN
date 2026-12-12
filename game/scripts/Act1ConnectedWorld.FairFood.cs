using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private static void FairFood(Node3D stall, int id)
    {
        // Coordinates below are measured from the top of the counter.
        static Vector3 At(float x, float y, float z) => new(x, .90f + y, z);
        var wood = RuralPropMaterials.Surface("plywood");
        var china = RuralPropMaterials.Surface("ceramic", "faf3e6");
        var brass = RuralPropMaterials.Surface("brass");
        var iron = RuralPropMaterials.Surface("steel", "45595d");
        var glaze = RuralPropMaterials.Surface("ceramic", "30676b");
        var sphere = new SphereMesh { Radius = 1, Height = 2, RadialSegments = 10, Rings = 5 };
        var colors = new System.Collections.Generic.Dictionary<string, StandardMaterial3D>();
        StandardMaterial3D Food(string tint)
        {
            if (!colors.TryGetValue(tint, out var mat))
                colors[tint] = mat = new StandardMaterial3D { AlbedoColor = new Color(tint), Roughness = .62f };
            return mat;
        }

        void Oval(string name, Vector3 pos, Vector3 radii, Material finish, float yaw = 0)
        {
            var part = RuralPropGeometry.Part(stall, name, sphere, pos, finish, new(0, yaw, 0));
            part.Scale = radii;
        }
        void Box(string name, Vector3 pos, Vector3 size, Material finish) =>
            RuralPropGeometry.Block(stall, name, size, pos, finish, .003f);
        void Round(string name, Vector3 pos, float r, float height, Material finish) =>
            RuralPropGeometry.Tube(stall, name, pos, pos + Vector3.Up * height, r, finish, 16);

        void Jar(float x, float z, float scale, Material contents, Material lid)
        {
            var pos = At(x, 0, z);
            var glass = RuralPropGeometry.Lathe("FairPreserves", [
                new(0,0), new(.053f,0), new(.059f,.008f), new(.06f,.025f),
                new(.06f,.128f), new(.056f,.141f), new(.044f,.15f), new(.044f,.16f)
            ], 16);
            RuralPropGeometry.Part(stall, "Preserves", glass, pos, contents).Scale = Vector3.One * scale;
            Round("RolledLid", pos + Vector3.Up * (.156f * scale), .048f * scale, .014f * scale, lid);
            Round("GlassHeel", pos + Vector3.Up * (.008f * scale), .0595f * scale, .006f * scale, contents);
        }

        void Tray(float x)
        {
            Box("CrateBottom", At(x,.01f,.36f), new(.58f,.02f,.49f), wood);
            foreach (int side in new[] { -1, 1 })
            {
                Box("EndBoard", At(x + side * .28f,.075f,.36f), new(.02f,.11f,.49f), wood);
                foreach (float y in new[] { .04f, .092f })
                    Box("Rail", At(x,y,.36f + side * .235f), new(.54f,.04f,.02f), wood);
            }
        }

        void Fruit(float x, string light, string dark, bool apples)
        {
            Tray(x);
            for (int layer = 0; layer < 2; layer++)
            for (int row = 0; row < 4 - layer; row++)
            for (int col = 0; col < 5 - layer; col++)
            {
                int n = row * 5 + col + layer * 7;
                var pos = At(x + (col - 2 + layer * .5f) * .104f,
                    .066f + layer * .067f, .36f + (row - 1.5f + layer * .5f) * .106f);
                Oval(apples ? "Apple" : "Tomato", pos, new(.052f,.047f,.05f),
                    Food(n % 3 == 1 ? light : dark), n * 37);
                if (layer == 0) continue;
                RuralPropGeometry.Tube(stall, "Stem", pos + Vector3.Up * .04f,
                    pos + new Vector3(.009f,.061f,0), .0025f, wood, 5);
                if (n % 2 == 0)
                    Oval("Leaf", pos + new Vector3(.018f,.05f,0), new(.025f,.004f,.012f), Food("557335"), n * 29);
            }
        }

        // Reuse the household tea service. Flatten the single-level models
        // before the stall's material pass so the handles and taps batch too.
        void Unpack(Node3D model)
        {
            foreach (MeshInstance3D part in model.GetChildren())
            {
                var pose = model.Transform * part.Transform;
                part.Reparent(stall, false);
                part.Transform = pose;
            }
            model.Free();
        }

        switch (id)
        {
            case 0:
                foreach (float x in new[] { -.79f, -.44f })
                {
                    var p = At(x,0,.255f);
                    var churn = RuralPropGeometry.Lathe("FairMilkCan", [
                        new(0,0), new(.134f,0), new(.14f,.02f), new(.133f,.03f),
                        new(.133f,.31f), new(.128f,.34f), new(.092f,.38f), new(.092f,.422f)
                    ], 24);
                    RuralPropGeometry.Part(stall, "MilkCan", churn, p, china);
                    Round("CanLid", p + Vector3.Up * .42f, .10f, .018f, iron);
                    for (int side = -1; side <= 1; side += 2)
                        Box("LidPost", p + new Vector3(side * .04f,.449f,0), new(.012f,.026f,.018f), iron);
                    Box("Grip", p + Vector3.Up * .466f, new(.092f,.012f,.018f), iron);
                }
                foreach (float x in new[] { -.09f, .254f, .598f })
                for (int i = 0; i < (x < 0 ? 3 : 2); i++)
                {
                    Round("Cheese", At(x,.092f * i,.235f), .152f,.092f, Food("f1bd56"));
                    Round("Rind", At(x,.092f * i + .009f,.235f), .153f,.074f, Food("d99132"));
                }
                Box("ButterBoard", At(.29f,.011f,.548f), new(1.05f,.022f,.24f), wood);
                for (int i = 0; i < 5; i++)
                    Box("Butter", At(-.094f + i * .192f,.057f,.548f), new(.166f,.07f,.13f), Food("ffe399"));
                break;

            case 1:
                for (int i = 0; i < 7; i++)
                    Jar(-.825f + .22f*i,.194f,1.56f, Food(i < 4 ? "aa5011" : "e29823"), brass);
                for (int i = 0; i < 9; i++)
                    Jar(-.856f + .16f*i,.456f,1.04f, Food(i < 5 ? "ecab39" : "874318"), china);
                Box("CombBoard", At(.745f,.012f,.385f), new(.46f,.024f,.49f), wood);
                for (int i = 0; i < 3; i++)
                {
                    Box("CappedHoneycomb", At(.74f,.052f,.23f + .156f*i), new(.346f,.056f,.137f), Food("ffcd67"));
                    for (int j = 0; j < 11; j++)
                        Round("OpenCell", At(.60f + .027f*j,.08f,.23f + .156f*i + Mathf.Sin(j)*.028f),
                            .011f,.002f, Food("b2641a"));
                }
                break;

            case 2:
                Fruit(-.64f,"f35528","bc3122",false);
                Tray(0);
                for (int i = 0; i < 12; i++)
                    Oval("Cucumber", At((i % 3 - 1)*.142f,.061f + i / 6 * .072f,.25f + i / 3 % 2 * .219f),
                        new(.046f,.042f,.105f), Food(i % 3 == 0 ? "699044" : "325737"), i * 19 % 35 - 17);
                foreach (float z in new[] { .174f,.502f })
                {
                    var p = At(z < .3f ? .548f : .756f,.125f,z);
                    for (int i = 0; i < 10; i++)
                    {
                        float a = i * Mathf.Tau / 10;
                        Oval("PumpkinLobe", p + new Vector3(Mathf.Sin(a),0,Mathf.Cos(a)) * .092f,
                            new(.056f,.125f,.084f), Food("e58321"), Mathf.RadToDeg(a));
                    }
                    RuralPropGeometry.Tube(stall, "PumpkinStalk", p + Vector3.Up*.08f,
                        p + new Vector3(.018f,.17f,0), .014f, Food("657036"), 8);
                }
                break;

            case 3:
                foreach (float x in new[] { -.64f, 0, .64f })
                {
                    Tray(x);
                    for (int i = 0; i < 4; i++)
                    {
                        var p = At(x + (i % 2 - .5f)*.255f,.103f,.36f + (i / 2 - .5f)*.216f);
                        Oval("Loaf", p, new(.126f,.084f,.106f), Food(x < 0 ? "914723" : "cf762a"));
                        for (int cut = -1; cut <= 1; cut++)
                            Oval("SplitCrust", p + new Vector3(.05f*cut,.081f - .008f*Mathf.Abs(cut),0),
                                new(.01f,.006f,.042f), Food("f2bb6d"), -26);
                    }
                }
                break;

            case 4:
                Fruit(-.64f,"e88936","b82b25",true);
                Fruit(0,"dcca47","96ac3f",true);
                for (int i = 0; i < 9; i++)
                    Jar(.45f + i%3*.193f,.15f + i/3*.202f,1.39f - i/3*.19f,
                        Food(i % 3 == 0 ? "542034" : "952935"), i % 2 == 0 ? brass : glaze);
                break;

            case 5:
                // Household enamelware, bowls nested by size and matching mugs.
                var basin = RuralPropGeometry.Lathe("FairEnamelBowl", [
                    new(0,0), new(.093f,0), new(.123f,.028f), new(.162f,.122f),
                    new(.156f,.122f), new(.118f,.033f), new(.088f,.008f), new(0,.008f)
                ],24);
                for (int i = 0; i < 5; i++)
                for (int j = 0; j <= i % 3 + 1; j++)
                {
                    var p = At(-.76f + i*.38f,j*.042f,.218f);
                    RuralPropGeometry.Part(stall,"EnamelBowl",basin,p,i % 2 == 0 ? china : glaze);
                    RuralPropGeometry.Part(stall,"RolledRim", RuralPropGeometry.Lathe("FairBowlRim", [
                        new(.159f,.115f),new(.165f,.118f),new(.165f,.123f),new(.155f,.123f),new(.154f,.116f)
                    ],24),p,iron);
                }
                for (int i = 0; i < 8; i++)
                    Unpack(RuralPropModels.Cup(stall,"Cup",At(-.805f + i*.23f,0,.544f)));
                break;

            case 13:
                Unpack(RuralPropModels.Samovar(stall,"Samovar",At(-.653f,0,.245f)));
                Unpack(RuralPropModels.Teapot(stall,"TeaPot",At(-.174f,0,.203f)));
                for (int i = 0; i < 5; i++)
                {
                    var p = At(-.813f + .204f*i,0,.548f);
                    Round("Saucer",p,.084f,.009f,china);
                    Unpack(RuralPropModels.Cup(stall,"TeaCup",p + Vector3.Up*.009f));
                    Round("Tea",p + Vector3.Up*.064f,.039f,.002f,Food("8c4616"));
                }
                foreach (float x in new[] { .35f,.755f })
                {
                    var p = At(x,0,.36f);
                    Round("Platter",p,.19f,.017f,china);
                    RuralPropGeometry.Part(stall, "HoneyCake", RuralPropGeometry.Lathe("FairHoneyCake", [
                        new(.155f,.017f), new(.153f,.052f), new(.133f,.095f),
                        new(.104f,.128f), new(.06f,.154f), new(0,.166f)
                    ], 16), p, Food("cb7925"));
                    for (int i = 0; i < 105; i++)
                    {
                        float a = i * 2.4f, t = i / 105f, r = .153f * Mathf.Sqrt(1-t*t);
                        Oval("ChakChak", p + new Vector3(Mathf.Cos(a)*r,.027f+.139f*t,Mathf.Sin(a)*r),
                            new(.028f,.013f,.012f), Food(i % 3 == 0 ? "e99f32" : "ffc65a"), i*61);
                    }
                }
                break;
        }
    }
}
