using Godot;
using static Urman.Godot.RuralPropMaterials;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // All parts share the counter's frame so the fair can batch the finishes.
    private static void FairCraft(Node3D stall, int id)
    {
        const float top = .90f;
        int n = 0;
        void Box(string name, Vector3 at, Vector3 size, Material mat, float edge = .003f, float yaw = 0) =>
            RuralPropGeometry.Part(stall, name + n++, edge >= .009f
                ? RuralPropGeometry.BevelBox(size, edge)
                : RuralPropGeometry.ChamferBox(size, edge), at, mat, new(0, yaw, 0));
        void Bar(string name, Vector3 a, Vector3 b, float r, Material mat, int sides = 10) =>
            RuralPropGeometry.Tube(stall, name + n++, a, b, r, mat, sides);
        void Disc(string name, Vector3 at, float radius, float height, Material mat) =>
            Bar(name, at, at + Vector3.Up * height, radius, mat, 28);
        void Turn(string name, Vector3 p, Material mat, Vector2[] profile, float tilt = 0) =>
            RuralPropGeometry.Part(stall, name + n++, RuralPropGeometry.Lathe("Fair" + name, profile, 24),
                p, mat, new(tilt, 0, 0));

        var wood = Surface("wood");
        var light = Surface("plywood");
        var cream = Surface("plastic", "fff5da");
        var blue = Surface("plastic", "487894");
        var red = Surface("plastic", "bb5041");
        var gold = Surface("brass");
        var dark = Surface("rubber");
        var inks = new[] { blue, red, cream, Surface("plastic", "649672") };

        if (id == 6)
        {
            // Dried flower spikes splay above the constricted neck of each crock.
            var stem = Surface("cloth", "81914c");
            var blooms = new[] { Surface("cloth", "af80bc"), Surface("cloth", "ffd552"), Surface("cloth") };
            for (int i = 0; i < 5; i++)
            {
                var p = new Vector3((i - 2) * .39f, top, .19f + .07f * (i % 2));
                Turn("Crock", p, Surface(i % 2 == 0 ? "earthenware" : "ceramic"),
                    [new(0,0), new(.08f,0), new(.122f,.12f), new(.115f,.17f), new(.075f,.22f),
                     new(.086f,.24f), new(.068f,.24f), new(.06f,.20f), new(0,.18f)]);
                for (int j = 0; j < 17; j++)
                {
                    float a = j * 2.4f + i;
                    var axis = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    var start = p + Vector3.Up * .19f;
                    var end = start + axis * (.034f + .008f * j) + Vector3.Up * (.43f - .009f * j + .025f * ((i+j)%3));
                    Bar("Stem", start, end, .003f, stem, 5);
                    Bar("Spike", end.Lerp(start, .19f), end, .012f, blooms[i%3], 7);
                    var fork = start.Lerp(end, .47f);
                    Bar("Leaf", fork, fork + axis * .064f + Vector3.Up * .045f, .01f, stem, 5);
                }
                var jar = new Vector3(p.X, top, .55f);
                Disc("TeaTin", jar, .082f, .14f, inks[i%4]);
                Disc("RolledLid", jar + Vector3.Up * .14f, .087f, .014f, gold);
            }
        }
        else if (id == 7)
        {
            var wool = new[] { Surface("cloth","b54355"), Surface("cloth","479394"),
                Surface("cloth","ffcf69"), Surface("cloth","f6edd1"), Surface("cloth","52648d") };
            for (int i = 0; i < 5; i++)
            {
                float x = .39f * (i-2);
                int count = 2 + i * 2 % 3;
                for (int j = 0; j < count; j++)
                    Box("Fold", new(x, top + .038f + .076f*j, .335f), new(.345f,.076f,.51f),
                        wool[(i+j)%5], .026f, j%2 == 0 ? -3 : 3);
                float y = top + count * .076f;
                Box("Scarf", new(x,y+.012f,.44f), new(.315f,.024f,.60f), wool[i], .009f);
                Box("Drape", new(x,y*.5f+.34f,.732f), new(.315f,y-.68f,.024f), wool[i], .009f);
                for (int j = 0; j < 3; j++)
                    Box("Stripe", new(x,.737f+j*.028f,.745f), new(.31f,j==1?.024f:.009f,.004f), wool[(i+2)%5], .001f);
                for (int j = -7; j <= 7; j++)
                    Bar("Fringe", new(x+j*.02f,.685f,.732f), new(x+j*.021f,.614f+.009f*(j%3),.741f),
                        .005f, wool[i], 5);
            }
        }
        else if (id == 8)
        {
            for (int i = -2; i <= 2; i++)
            {
                float x = i * .396f;
                var mat = i%2 == 0 ? light : wood;
                Turn("TurnedVase", new(x,top,.18f), mat,
                    [new(0,0),new(.095f,0),new(.095f,.023f),new(.073f,.04f),new(.122f,.146f),
                     new(.113f,.19f),new(.054f,.27f),new(.049f,.35f),new(.075f,.38f),new(.074f,.395f),
                     new(.043f,.395f),new(.035f,.34f),new(0,.25f)]);
                Disc("Collar", new(x,top+.329f,.18f), .055f,.012f, i%2 == 0 ? wood : light);
                for (int j = 0; j < (i%2 == 0 ? 2 : 1); j++)
                    Turn("Bowl", new(x,top+j*.055f,.51f), mat,
                        [new(0,0),new(.08f,0),new(.14f,.061f),new(.167f,.132f),new(.15f,.132f),
                         new(.127f,.073f),new(.073f,.023f),new(0,.023f)]);
            }
        }
        else if (id == 9)
        {
            var art = FairTexture("res://assets/textures/fair_school.png");
            Vector3 StringPoint(float x) => new(x, 1.84f + .08f*x*x, -.64f);
            for (int j = -5; j < 5; j++)
                Bar("Twine", StringPoint(j*.22f), StringPoint((j+1)*.22f),.005f,light,6);
            for (int j = 0; j < 4; j++)
            {
                float x = (j-1.5f)*.51f;
                var sheet = new MeshInstance3D
                {
                    Name = "PupilDrawing" + j, Position = StringPoint(x) + new Vector3(0,-.134f,.006f),
                    Rotation = new(0,0,Mathf.Atan(.16f*x)),
                    Mesh = new QuadMesh { Size = new(.445f,.297f) },
                    MaterialOverride = new StandardMaterial3D
                    {
                        AlbedoTexture = art, Roughness = 1, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                        Uv1Scale = new(.492f,.492f,1),
                        Uv1Offset = new(.004f + j%2*.5f,.004f + j/2*.5f,0)
                    }
                };
                stall.AddChild(sheet);
                foreach (float dx in new[]{-.145f,.145f})
                    Box("ClothesPeg", StringPoint(x+dx)+new Vector3(0,.01f,.019f),new(.019f,.072f,.025f),light);
            }
            // Pupils sell little painted houses made of offcuts. Each roof
            // has a different pitch and every window is glued on by hand.
            for (int i = 0; i < 7; i++)
            {
                float x = (i - 3) * .278f;
                float h = .15f + (i*5 % 3)*.035f;
                float z = .15f + (i%2)*.08f;
                Box("House", new(x,top+h/2,z),new(.209f,h,.18f),inks[i%4]);
                float pitch = 27 + i%3 * 6;
                foreach (int side in new[] {-1,1})
                {
                    float rise = Mathf.Tan(Mathf.DegToRad(pitch))*.055f;
                    RuralPropGeometry.Block(stall,"PaperRoof",new(.153f,.014f,.215f),
                        new(x+side*.055f,top+h+rise,z),inks[(i+1)%4],.002f,new(0,0,-side*pitch));
                    Box("Window",new(x+side*.065f,top+h*.63f,z+.094f),new(.044f,.054f,.008f),light);
                }
                Box("Door",new(x,top+.051f,z+.094f),new(.045f,.102f,.008f),wood);
            }
            for (int i = 0; i < 5; i++)
            {
                float x = (i-2)*.33f;
                Box("LeafCard",new(x,top+.006f,.51f),new(.215f,.012f,.167f),cream);
                for (int j=-2;j<=2;j++)
                    Bar("PressedLeaf",new(x,top+.019f,.55f),new(x+j*.036f,top+.019f,.453f+j*j*.013f),
                        .011f,inks[(i+1)%2+1],6);
            }
            Box("CoinBox",new(.93f,top+.07f,.53f),new(.202f,.14f,.157f),wood);
            Box("Slot",new(.93f,top+.142f,.53f),new(.08f,.005f,.012f),dark);
            for (int i=0;i<4;i++) Disc("Coin",new(.85f+i*.049f,top,.662f),.018f,.004f,gold);
        }
        else if (id == 10)
        {
            Box("Cabinet",new(0,1.017f,.33f),new(.58f,.234f,.51f),wood,.017f);
            foreach (float y in new[] {.92f,1.119f})
                Box("Trim",new(0,y,.33f),new(.61f,.031f,.54f),light);
            Disc("Platter",new(0,1.134f,.37f),.176f,.019f,gold);
            Disc("Shellac",new(0,1.153f,.37f),.17f,.005f,dark);
            Disc("Label",new(0,1.158f,.37f),.047f,.002f,red);
            Disc("Pin",new(0,1.16f,.37f),.006f,.012f,gold);
            Disc("ArmPivot",new(.21f,1.134f,.19f),.026f,.095f,gold);
            Bar("Arm",new(.21f,1.225f,.19f),new(.116f,1.181f,.417f),.012f,gold);
            Disc("Pickup",new(.116f,1.158f,.417f),.019f,.027f,gold);
            var elbow = new Vector3(-.12f,1.39f,.128f);
            Bar("Riser",new(-.12f,1.134f,.128f),elbow,.039f,gold);
            Turn("Horn",elbow,gold,[new(.04f,0),new(.055f,.12f),new(.102f,.23f),new(.189f,.33f),
                new(.295f,.39f),new(.298f,.405f),new(.282f,.405f),new(.177f,.338f),new(.09f,.236f),
                new(.044f,.122f),new(.029f,0)],54);
            foreach (float x in new[] {-.68f,.68f})
            {
                for (int j = 0; j < 9; j++)
                    Box("Sleeve",new(x,top+.007f+.014f*j,.388f),new(.355f,.014f,.355f),inks[j%4],.002f,j%3*5);
                Disc("Record",new(x,1.026f,.388f),.166f,.006f,dark);
                Disc("Label",new(x,1.032f,.388f),.05f,.002f,blue);
            }
        }
        else if (id == 11)
        {
            for (int i = -2; i <= 2; i++)
            {
                float x = .39f*i;
                for (int j = 0; j < (i%2 == 0 ? 2 : 1); j++)
                {
                    var p = new Vector3(x,1.01f+j*.22f,.211f);
                    Box("Parcel",p,new(.338f,.22f,.327f),light);
                    Box("Tape",p,new(.046f,.222f,.329f),blue);
                    Box("AddressSlip",p+new Vector3(.087f,.024f,.165f),new(.098f,.073f,.003f),cream,.001f);
                }
                Box("Letters",new(x,.945f,.546f),new(.23f,.09f,.155f),cream);
                Box("String",new(x,.945f,.546f),new(.008f,.093f,.158f),wood);
                Box("Stamp",new(x-.087f,.992f,.497f),new(.034f,.004f,.041f),inks[(i+2)%4],.001f);
            }
        }
        else if (id == 12)
        {
            Box("AidCase",new(0,1.105f,.28f),new(.61f,.41f,.254f),red,.025f);
            foreach (float x in new[]{-.115f,.115f})
            {
                Box("HandlePost",new(x,1.346f,.28f),new(.025f,.08f,.041f),dark);
                Box("Latch",new(x,1.279f,.408f),new(.049f,.052f,.014f),gold);
            }
            Box("Grip",new(0,1.384f,.28f),new(.256f,.035f,.041f),dark);
            foreach (int sign in new[]{-1,1})
            {
                for (int j=0;j<4;j++)
                {
                    float x=sign*(.437f+j*.15f);
                    Disc("Bottle",new(x,top,.22f),.062f,.197f,blue);
                    Disc("BottleLabel",new(x,.934f,.22f),.063f,.104f,cream);
                    Disc("Cap",new(x,1.097f,.22f),.042f,.044f,cream);
                    var roll = new Vector3(x,top,.49f);
                    Turn("Gauze",roll,Surface("cloth"),[new(.023f,0),new(.066f,0),new(.066f,.149f),
                        new(.023f,.149f),new(.023f,0)]);
                }
            }
        }
    }
}
