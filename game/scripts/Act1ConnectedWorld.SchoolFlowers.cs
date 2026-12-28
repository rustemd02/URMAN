using Godot;
using static Urman.Godot.RuralPropGeometry;
using static Urman.Godot.RuralPropMaterials;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Both gifts from the classroom greeting share a low table beside the
    // writing desk. The taller bunch stands behind the hatbox seen from the door.
    private static void EnglishFlowers(Node3D upper, StaticBody3D body)
    {
        var table = new Node3D { Name = "EnglishFlowerStand", Position = new(7.34f, 0, 2.34f) };
        upper.AddChild(table);
        const float h = .60f;
        var wood = Surface("wood", "9c6851");
        var brass = Surface("brass");
        var leg = Lathe("EnglishPlantStandLeg", [
            new(0,0), new(.017f,0), new(.017f,.021f), new(.013f,.029f), new(.019f,.103f),
            new(.022f,.119f), new(.022f,.155f), new(.018f,.162f), new(.015f,.22f),
            new(.021f,.43f), new(.018f,.454f), new(.026f,.468f), new(.024f,.483f),
            new(.019f,.49f), new(.023f,.507f), new(.023f,.57f), new(0,.57f)], 16);
        Block(table, "OvalEdge", new(.61f,.03f,.36f), new(0,h-.015f,0), wood,.012f);
        foreach (var x in new[] { -.25f,.25f })
        foreach (var z in new[] { -.126f,.126f })
            Part(table, "TurnedLeg", leg, new(x,0,z), wood);
        AttachMemberContacts(table, body);
        foreach (var side in new[] { -1, 1 })
        {
            Block(table, "Apron", new(.464f,.059f,.018f), new(0,.54f,.126f*side), wood,.003f);
            Block(table, "SideApron", new(.018f,.059f,.216f), new(.25f*side,.54f,0), wood,.003f);
            Block(table, "ShelfRail", new(.032f,.024f,.234f), new(.25f*side,.131f,0), wood,.003f);
        }
        for (int i = -2; i <= 2; i++)
            Block(table, "Slat", new(.535f,.013f,.034f), new(0,.1495f,i*.041f), wood,.003f);

        var vase = new Vector3(.123f, h, .046f);
        Part(table, "Porcelain", Lathe("EnglishFlowerVase", [
            new(0,0),new(.057f,0),new(.059f,.007f),new(.056f,.015f),new(.061f,.027f),
            new(.078f,.069f),new(.08f,.1f),new(.074f,.131f),new(.054f,.172f),
            new(.046f,.199f),new(.046f,.215f),new(.053f,.232f),new(.053f,.237f),
            new(.048f,.237f),new(.04f,.214f),new(.041f,.196f),new(.068f,.097f),
            new(.047f,.02f),new(0,.02f)]), vase, Surface("ceramic", "d3e1dd"));
        Part(table, "VaseLip", Lathe("EnglishVaseLip", [new(.0533f,.232f),new(.0533f,.235f)]), vase, brass);
        var box = new Vector3(-.121f,h,-.036f);
        Part(table, "Hatbox", Lathe("EnglishHatbox", [
            new(0,0),new(.11f,0),new(.113f,.003f),new(.113f,.131f),new(.108f,.131f),
            new(.108f,.097f),new(0,.097f)]), box, Surface("cloth","302939"));
        var foil = Lathe("HatboxFoil", [new(.1132f,0),new(.1134f,.0006f),new(.1134f,.0031f),new(.1132f,.0037f)]);
        foreach (var y in new[] { .006f,.117f,.126f })
            Part(table, "GoldEdging", foil, box + Vector3.Up*y, brass);
        BatchSquareFurniture(table, "english:gifts");

        // Sweep curled petals, ribbed leaves, stems and the pleated florist's
        // paper into one two-sided surface. Each blossom leans with its stem.
        using var s = new SurfaceTool();
        s.Begin(Mesh.PrimitiveType.Triangles);
        int index = 0;
        void Sheet(int cols, int rows, Color baseTint, Color tipTint, Func<float,float,Vector3> point)
        {
            for (int row = 0; row <= rows; row++)
            {
                var v = (float)row / rows;
                s.SetColor(baseTint.Lerp(tipTint,v));
                for (int col = 0; col <= cols; col++, index++)
                {
                    s.AddVertex(point((float)col/cols,v));
                    if (col == 0 || row == 0) continue;
                    int prev = index-cols-1;
                    s.AddIndex(prev-1); s.AddIndex(prev); s.AddIndex(index);
                    s.AddIndex(prev-1); s.AddIndex(index); s.AddIndex(index-1);
                }
            }
        }
        static Vector3 Radial(float a) => new(Mathf.Cos(a),0,Mathf.Sin(a));
        Vector3 Wrap(float u, float v)
        {
            float a = u*Mathf.Tau;
            float crease = .009f*Mathf.Cos(15*a)+.006f*Mathf.Sin(7*a);
            float edge = .149f+.024f*Mathf.Cos(5*a)+.012f*Mathf.Sin(3*a);
            float flare = Mathf.Max(0, v-.5f)*2;
            return vase+Vector3.Up*(.206f+v*.149f+flare*(edge-.149f))
                + Radial(a)*(.031f+v*v*.12f+flare*crease);
        }
        Sheet(80, 10, new("716f75"), new("d1cec9"), Wrap);
        var ribbon = new Color("a3293b");
        var satin = new Color("e65b6c");
        Sheet(40,2,ribbon,satin,(u,v)=>Wrap(u,.36f+.10f*v)+Radial(u*Mathf.Tau)*.0012f);
        var knot = vase + new Vector3(-.057f,.268f,0);
        foreach (int side in new[] { -1,1 })
        {
            Sheet(2,16,ribbon,satin,(u,v)=>knot+new Vector3(-.017f*Mathf.Sin(v*Mathf.Pi),
                .013f*Mathf.Sin(v*Mathf.Tau)+.012f*(u-.5f), side*.051f*Mathf.Sin(v*Mathf.Pi)));
            Sheet(2,8,satin,ribbon,(u,v)=>knot+new Vector3(-.012f*Mathf.Sin(v*Mathf.Pi)-.033f*v,
                -v*(side<0 ? .112f : .087f), side*(v*.039f+u*.013f)));
        }

        var green = new Color("314b32");
        void Blossom(Vector3 root, Vector3 head, Color tint, float radius, bool daisy, float angle)
        {
            var axis = (head-root).Normalized();
            var right = axis.Cross(Vector3.Back).Normalized();
            var forward = right.Cross(axis);
            Vector3 Direction(float a) => right*Mathf.Cos(a)+forward*Mathf.Sin(a);
            Sheet(6,1,green,new("688749"),(u,v)=>root.Lerp(head,v)+Direction(u*Mathf.Tau)*.0023f);
            for (int i = 0; i < 2; i++)
            {
                var leaf = Radial(angle + i*2.35f);
                var mid = root.Lerp(head, .42f + .22f*i);
                var size = daisy ? .036f : .06f;
                Sheet(2,5,green,new("719552"),(u,v)=>
                {
                    float w = Mathf.Sin(v*Mathf.Pi);
                    return mid + size*(leaf*v+leaf.Cross(Vector3.Up)*((u-.5f)*w*.55f)
                        + Vector3.Up*(.4f*v + w*(.22f-.13f*Mathf.Abs(u-.5f))));
                });
            }
            if (daisy)
            {
                for (int i = 0; i < 12; i++)
                {
                    var ray = Direction(angle + i*Mathf.Tau/12);
                    Sheet(3,4,tint.Darkened(.24f),tint,(u,v)=>head+radius*(ray*(.1f+.89f*v)
                        + ray.Cross(axis)*((u-.5f)*.38f*Mathf.Sin(v*2.8f))
                        + axis*(.09f*Mathf.Sin(v*Mathf.Pi)+.16f*v*v)));
                }
                Sheet(12,3,new("d58328"),new("ffd960"),(u,v)=>head+radius*(
                    Direction(Mathf.Tau*u)*(.29f-.285f*v*v)+axis*(.17f*v)));
                return;
            }
            // Tight centre, five cupped petals, six opening over the rim.
            for (int i = 0; i < 14; i++)
            {
                int ring = i < 3 ? 0 : i < 8 ? 1 : 2;
                float phase = angle + i*2.4f;
                float spread = .24f+.35f*ring;
                Sheet(5,4,tint.Darkened(.57f),tint.Lightened(.045f*ring),(u,v)=>
                {
                    float t = 2*u-1;
                    float curl = .13f*Mathf.Sin(Mathf.Pi*v);
                    var dir = Direction(phase+t*(1.46f-.32f*ring)+.4f*v);
                    return head+radius*(dir*(.08f+spread*v+curl)
                        + axis*(v*(1.24f-.19f*ring-.19f*t*t)+curl-.19f));
                });
            }
        }
        for (int i = 0; i < 13; i++)
        {
            float angle = 2.4f*i, extent = Mathf.Sqrt(i/12f);
            var head = vase + Radial(angle)*(.111f*extent)
                + Vector3.Up*(.46f-.067f*extent+.009f*Mathf.Sin(i*3));
            Blossom(vase+Vector3.Up*.225f,head,new Color(i%3==0 ? "dd2834" : "be1328"),
                .035f+.003f*Mathf.Cos(i),false,angle);
            float reach = .102f*extent;
            var bloom = box+Radial(angle)*reach+Vector3.Up*(.228f-.058f*extent);
            var tint = new Color((i%4) switch { 0=>"ffc297", 1=>"fff7e2", 2=>"ed8e92", _=>"c199d0" });
            Blossom(box+Radial(angle)*(reach*.62f)+Vector3.Up*.095f,bloom,tint,.029f,i%2==1,angle);
        }
        s.GenerateNormals();
        var flowers = Part(table,"ClassBouquets",s.Commit(),Vector3.Zero,new StandardMaterial3D {
            VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true,
            Roughness = .82f, CullMode = BaseMaterial3D.CullModeEnum.Disabled });
        flowers.VisibilityRangeEnd = 15f;
        flowers.VisibilityRangeEndMargin = 2f;
    }
}
