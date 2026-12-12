using Godot;

namespace Urman.Godot;

/// <summary>
/// Close-range tooling for Mansur's desktop. Coordinates in mm, measured from
/// the tablecloth below the CRT. Keep the imported nodes (including the movable
/// keyboard), their pivots, LOD ranges and ownership. No new collision objects.
/// </summary>
internal static class BabaiComputer
{
    private const string Ivory = "e8dfc2", Abs = "c9bc97", Grey = "9c9986", Ink = "393c38",
        Seam = "625e50", White = "f5f0d8", Green = "93e068", Teal = "376872";

    public static void Install(Node3D oldPc)
    {
        var zone = oldPc.GetParent<Node3D>();
        // The tea tray starts at X=.520. Leave the entire cable (outermost
        // point .644) on the cloth and out of the tray and its tea parcel.
        const float shift = -.16f;
        oldPc.Position += Vector3.Right * shift;
        var desk = StyleBenchmarkInteriorFactory.PcAnchor with { X = shift, Y = .894f };
        var finish = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true,
            Roughness = .62f, MetallicSpecular = .29f };

        void Replace(MeshInstance3D part, Action<Press> form, Material? material = null)
        {
            var tooling = new Press();
            form(tooling);
            var toPart = part.GlobalTransform.AffineInverse() * zone.GlobalTransform *
                new Transform3D(Basis.FromScale(Vector3.One * .001f), desk);
            part.Mesh = tooling.Bake(toPart);
            part.MaterialOverride = material ?? finish;
        }

        MeshInstance3D Part(string id) => (MeshInstance3D)oldPc.FindChild($"OldPc_{id}_LOD0", true, false);
        Replace(Part("Crt"), Monitor);
        Replace(Part("Glass"), Glass, Phosphor());
        Replace(Part("LabelPlate"), MonitorControls);
        Replace(Part("Tower"), Tower);
        Replace(Part("TowerPanel"), Fascia);
        Replace(Part("DriveSlot"), Drives);
        Replace(Part("PowerButton"), Switch);
        Replace(Part("Keyboard"), Keyboard);
        if (zone.GetNodeOrNull<MeshInstance3D>("Mouse") is { } mouse)
        {
            mouse.Scale = Vector3.One;
            Replace(mouse, Mouse);
        }
    }

    private static void Monitor(Press p)
    {
        p.Up();
        p.Slab(0, 15, 0, 333, 265, 22, 53, Grey);
        p.Slab(0, 15, 17, 319, 250, 12, 49, Abs);
        p.Slab(0, 15, 29, 225, 180, 39, 82, Seam);
        p.Front();
        // Deep funnel with a stepped shell joint and a continuous recessed bezel.
        var tail = Press.Rim(0, 265, -312, 298, 271, 32);
        var shoulder = Press.Rim(0, 281, -102, 574, 428, 30);
        var joint = Press.Rim(0, 281, 88, 609, 444, 28);
        p.Cap(tail, Grey, back: true);
        p.Join(tail, shoulder, Abs);
        p.Join(shoulder, joint, "d7cba8");
        var gasket = Press.Rim(0, 281, 94, 609, 444, 28);
        var bezel = Press.Rim(0, 281, 94, 620, 454, 30);
        p.Join(joint, gasket, Seam);
        p.Join(gasket, bezel, Abs);
        var lip = Press.Rim(0, 281, 151, 620, 454, 30);
        var face = Press.Rim(0, 281, 162, 603, 437, 25);
        var opening = Press.Rim(0, 303, 162, 528, 358, 23);
        p.Join(bezel, lip, Ivory);
        p.Join(lip, face, "efe5c8");
        p.Join(face, opening, Ivory);
        p.Join(opening, Press.Rim(0, 303, 142, 498, 332, 24), Grey);
        p.Join(Press.Rim(0, 303, 142, 498, 332, 24), Press.Rim(0, 303, 130, 490, 324, 21), Ink);
        // Long, flush cooling louvres follow the slope of the casing.
        for (int i = -20; i <= 20; ++i)
        {
            float x = i * 12;
            p.Quad(new(x-3, 497, -69), new(x-3, 503.4f, 64),
                new(x+3, 503.4f, 64), new(x+3, 497, -69), Seam);
        }
        foreach (int side in new[] { -1, 1 })
            for (int row = 0; row < 15; row++)
            {
                float y = 322 + 8 * row;
                var a = new Vector3(side*291.4f, y, -64);
                var b = new Vector3(side*302.4f, y, 55);
                var d = Vector3.Up * (4 * side);
                p.Quad(a, a+d, b+d, b, Seam);
            }
    }

    private static void Glass(Press p)
    {
        // Curved tube. The perimeter extends under the inner mask.
        var last = Press.Rim(0, 303, 135, 501, 335, 24);
        for (int i = 1; i < 13; ++i)
        {
            float t = 1 - i / 13f;
            var next = Press.Rim(0, 303, 160 - 25*t*t, 501*t, 335*t, 24*t);
            p.Join(last, next, White);
            last = next;
        }
        p.Cap(last, White);
    }

    private static ShaderMaterial Phosphor() => new()
    {
        Shader = new Shader { Code = """
            shader_type spatial;
            varying vec2 uv_face;
            void vertex() {
                uv_face = UV;
            }
            void fragment() {
                vec2 q = uv_face;
                float r = dot(q,q);
                vec3 glass = mix(vec3(.042,.087,.089),vec3(.008,.015,.020),smoothstep(.20,1.72,r));
                vec2 w = q + vec2(.64,-.56) + VIEW.xy*.24;
                w.x += .13*w.y + .08*r;
                float window = 1. - smoothstep(.16,.29,max(abs(w.x),.75*abs(w.y)));
                window *= smoothstep(.008,.035,min(abs(w.x),abs(w.y)));
                ALBEDO = glass;
                EMISSION = glass*.29 + vec3(.12,.17,.18)*window + vec3(.018,.021,.022)*max(q.y,0.);
                ROUGHNESS = .27;
                SPECULAR = .21;
            }
            """ }
    };

    private static void MonitorControls(Press p)
    {
        p.Slab(0, 93, 162, 123, 24, 3, 4, Seam);
        p.Slab(0, 93, 165, 117, 18, 2, 3, Ink);
        // Small pressed sunset emblem, no invented manufacturer.
        for (int i = 0; i < 4; i++)
            p.Slab(0, 87+4*i, 167, 47-i*i*3, 2, 1, .6f, i==0 ? "d6af57" : Ivory);
        for (int i = 0; i < 5; i++)
        {
            int x = 119 + 21*i;
            p.Slab(x, 88, 162, 18, 10, 2, 4, Seam);
            p.Slab(x, 88, 164, 15, 8, 3, 3, Abs);
            p.Slab(x, 100, 162, 6, 2, 1, .8f, Grey);
        }
        p.Slab(262, 92, 162, 38, 38, 2, 18, Seam);
        p.Slab(262, 92, 164, 32, 32, 5, 15, Abs);
        p.Slab(231, 91, 162, 9, 5, 2, 2, Green);
        for (int i = 0; i < 22; i++)
            p.Slab(-262+i*6, 91, 162, 3, 21, 1, 1, Grey);
    }

    private static void Tower(Press p)
    {
        foreach (int x in new[] { 397, 548 })
            p.Slab(x, 8, -208, 43, 16, 334, 5, Seam);
        p.Slab(472, 246, -255, 227, 464, 375, 9, "c4bda9");
        p.Slab(472, 246, 119, 222, 459, 8, 8, Seam);
        p.Slab(472, 246, 126, 234, 464, 41, 18, Abs);
        for (int row = 0; row < 13; row++)
        {
            float y = 94 + row * 9;
            foreach (int x in new[] { 358, 586 })
            {
                var a = new Vector3(x, y, -176);
                var b = new Vector3(x, y, -48);
                var d = Vector3.Up * (x < 472 ? -4 : 4);
                p.Quad(a,a+d,b+d,b, Seam);
            }
        }
    }

    private static void Fascia(Press p)
    {
        p.Slab(472, 247, 166, 218, 449, 8, 17, Ivory);
        p.Slab(472, 373, 174, 178, 135, 2, 4, Seam);
        p.Slab(472, 236, 174, 174, 120, 4, 17, Grey);
        p.Slab(472, 236, 178, 165, 111, 3, 15, "bfb9a6");
        for (int i = 0; i < 10; i++)
        {
            int width = 126 + i * 4;
            p.Slab(472, 46+i*9, 174, width, 5, 1, 2, Seam);
            p.Slab(472, 44+i*9, 175, width, 2, 1, .8f, White);
        }
        // Blue foil badge with a dog-eared corner.
        p.Slab(407, 153, 174, 32, 33, 1, 2, Teal);
        p.Slab(407, 146, 175, 27, 8, 1, 1, White);
        p.Slab(405, 159, 175, 17, 10, 1, 4, "84b7c8");
        for (int i = 0; i < 2; i++)
        {
            p.Slab(513+i*24, 151, 174, 19, 9, 2, 1, Ink);
            p.Slab(513+i*24, 153, 176, 14, 2, 1, .6f, Grey);
        }
    }

    private static void Drives(Press p)
    {
        p.Slab(472, 415, 176, 172, 44, 5, 2, "cfc8af");
        p.Slab(472, 422, 181, 155, 23, 2, 4, Seam);
        p.Slab(472, 422, 183, 151, 20, 2, 3, Ivory);
        p.Slab(405, 401, 181, 7, 7, 2, 3, Ink);
        p.Slab(423, 401, 181, 15, 5, 2, 2, Seam);
        p.Slab(510, 401, 181, 6, 3, 1, 1, "789259");
        p.Slab(538, 401, 181, 24, 7, 4, 2, Abs);
        p.Slab(472, 371, 176, 172, 39, 4, 2, Ivory);
        p.Slab(472, 328, 176, 172, 40, 4, 2, Abs);
        p.Slab(472, 332, 180, 122, 11, 2, 2, Ink);
        p.Slab(472, 334, 182, 114, 5, 2, 1, Seam);
        p.Slab(523, 317, 180, 17, 9, 6, 2, Grey);
        p.Slab(418, 317, 180, 9, 4, 1, 1, "4c7656");
    }

    private static void Switch(Press p)
    {
        p.Slab(472, 238, 181, 63, 63, 3, 31, Seam);
        p.Slab(472, 238, 184, 54, 54, 3, 26, Ink);
        p.Slab(472, 238, 187, 46, 46, 7, 22, "b4aca0");
        for (int i = 2; i < 23; i++)
        {
            float a = i * Mathf.Tau / 24;
            p.Slab(472+11*Mathf.Sin(a), 238+11*Mathf.Cos(a), 194, 3, 3, 1, 1, Ink);
        }
        p.Slab(472, 248, 194, 3, 14, 1, 1, Ink);
        p.Slab(422, 238, 181, 9, 9, 2, 4, Green);
        p.Slab(522, 238, 181, 9, 9, 2, 4, "b75c43");
        p.Slab(522, 215, 181, 12, 12, 3, 5, Seam);
    }

    // Rows of 3 x 5 dots stamped directly onto the key tops.
    private const string Legends = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private static readonly int[] Dots =
    [
        0x7b6f,0x2c97,0x73e7,0x73cf,0x5bc9,0x79cf,0x79ef,0x7249,0x7bef,0x7bcf,
        0x2bed,0x6bae,0x7927,0x6b6e,0x79a7,0x79a4,0x796f,0x5bed,0x7497,
        0x126a,0x5bad,0x4927,0x5fed,0x5f7d,0x7b6f,0x7be4,0x7b7b,0x7bad,
        0x79cf,0x7492,0x5b6f,0x5b6a,0x5bfd,0x5aad,0x5a92,0x72a7
    ];

    private static void Keyboard(Press p)
    {
        p.Up();
        p.Slab(0, -315, 0, 517, 201, 12, 12, Grey);
        p.Slab(0, -315, 11, 516, 200, 12, 11, Abs);
        p.Slab(0, -315, 22, 511, 195, 4, 10, Ivory);
        p.Slab(-87, -332, 26, 315, 108, 1, .4f, Seam);
        p.Slab(202, -332, 26, 87, 108, 1, .4f, Seam);
        const float unit = 20.5f;
        void Key(float x, float y, float width, char ch, bool modifier = false, float height = 1)
        {
            var c = modifier ? "b8b298" : ch is 'A' or 'S' or 'E' or '0' ? "e4d7b1" : White;
            var w = unit * width - 1.3f;
            var h = unit * height - 1.3f;
            var foot = Press.Rim(x, y, 26, w, h, 2, 1);
            var head = Press.Rim(x, y+.6f, 39, w-4, h-4, 2, 1);
            p.Join(foot, head, modifier ? Grey : Abs);
            p.Cap(head, c);
            int index = Legends.IndexOf(ch);
            if (index >= 0)
            {
                for (int i = 0; i < 15; i++)
                    if ((Dots[index] & (1 << i)) != 0)
                        p.Mark(x-1-i%3*1.35f, y+i/3*1.35f, 39.3f, 1.38f, 1.38f, Ink);
                if (char.IsLetter(ch)) p.Mark(x+4, y-3, 39.3f, 3, 1.6f, "a25847");
            }
            else if (ch != ' ') p.Mark(x, y+1, 39.3f, width>1 ? 9 : 5, 2, Seam);
        }

        string[] rows = ["*1234567890--", "QWERTYUIOP---", "ASDFGHJKL--", "ZXCVBNM---"];
        float[] left = [0,1.5f,1.75f,2.25f];
        for (int row = 0; row < rows.Length; row++)
        {
            float y = -291 - row * unit;
            float x = -241;
            if (left[row]>0) Key(x+left[row]*unit/2, y, left[row], '-', true);
            x += left[row]*unit;
            foreach (char ch in rows[row])
            {
                Key(x+unit/2, y, 1, ch);
                x += unit;
            }
            float remaining = 15-left[row]-rows[row].Length;
            Key(x+remaining*unit/2, y, remaining, '-', true);
        }
        float cursor = -241;
        foreach (float width in new[] {1.5f,1.25f,1.25f,6.25f,1.25f,1,1,1.5f})
        {
            Key(cursor+width*unit/2,-373,width,width>5 ? ' ' : '-', width<5);
            cursor += width*unit;
        }
        Key(-231,-253,1,'-',true);
        for (int i = 0; i < 12; i++)
            Key(-191 + i*unit+i/4*10,-253,1,'-',i/4!=1);
        for (int i = 0; i < 3; i++)
        {
            float x = 93+i*unit;
            foreach (float y in new[] {-253f,-291,-311.5f,-373}) Key(x,y,1,'-',true);
            p.Slab(180+i*21,-253,26,10,5,1,2,i==0 ? Green : Seam);
            for (int row = 0; row < 3; row++)
                Key(171+i*unit,-311.5f-row*unit,1,(char)('7'+i-row*3));
        }
        Key(93+unit,-352.5f,1,'-',true);
        for (int i = 0; i < 4; i++) Key(171+i*unit,-291,1,'-',true);
        Key(171+unit/2,-373,2,'0');
        Key(171+2*unit,-373,1,'-');
        Key(171+3*unit,-321.75f,1,'-',true,2);
        Key(171+3*unit,-362.75f,1,'-',true,2);
    }

    private static void Mouse(Press p)
    {
        p.Up();
        // Front edge at Z = -2.235, clear of the album starting at -2.2125.
        p.Slab(454,-335,0,257,220,4,19,Ink);
        p.Slab(454,-335,4,253,216,2,18,Teal);
        p.Slab(454,-335,6,244,207,1,16,"355563");
        var last = Press.Rim(460,-344,7,67,109,32);
        foreach (var (z,w,h,y) in new[] { (16,75,119,-344), (22,76,118,-344),
                     (34,69,105,-345), (46,47,63,-358), (50,24,31,-362) })
        {
            var rim = Press.Rim(460,y,z,w,h,w*.47f);
            p.Join(last,rim,z==22 ? Seam : z<22 ? Grey : Ivory);
            last = rim;
        }
        p.Cap(last, Ivory);
        p.Slab(460,-317,31,3,44,9,1,Seam);
        p.Slab(460,-322,39,11,24,6,5,Ink);
        p.Slab(460,-322,44,7,18,4,3,Grey);
        p.Front();
        // Keep the coil outside the feet of the tower, running round its right side.
        Vector3[] path = [new(460,22,293),new(463,13,270),new(477,7,253),
            new(504,4,240),new(577,4,235),new(612,4,222),new(633,4,192),
            new(641,4,10),new(635,4,-164),new(612,12,-260),new(585,39,-286),
            new(524,76,-278),new(509,107,-252)];
        for (int i = 1; i < path.Length; ++i)
        {
            var a = path[i-1];
            var b = path[i];
            var frame = new Basis(new Quaternion(Vector3.Back, a.DirectionTo(b)));
            Vector3[] Loop(Vector3 center) => Enumerable.Range(0,8).Select(j =>
                center+frame * new Vector3(Mathf.Cos(j*Mathf.Tau/8),Mathf.Sin(j*Mathf.Tau/8),0)*3).ToArray();
            p.Join(Loop(a),Loop(b),Grey);
        }
    }

    // One colour-buffered surface per original part, including all keys and vents.
    private sealed class Press
    {
        private readonly List<Vector3> _points = [];
        private readonly List<Vector3> _normals = [];
        private readonly List<Color> _colors = [];
        private readonly List<int> _indices = [];
        private readonly Dictionary<string,Color> _inks = [];
        private bool _up;
        public void Up() => _up = true;
        public void Front() => _up = false;
        public static Vector3[] Rim(float x,float y,float z,float w,float h,float r,int steps=4)
        {
            var ring = new Vector3[4*(steps+1)];
            int at = 0;
            for (int i=0; i<4; i++)
            {
                float cx = x + (i is 0 or 3 ? 1 : -1)*(w/2-r);
                float cy = y + (i<2 ? 1 : -1)*(h/2-r);
                for (int j=0; j<=steps; j++)
                {
                    float angle = (i+j/(float)steps)*Mathf.Pi*.5f;
                    ring[at++] = new(cx+r*Mathf.Cos(angle),cy+r*Mathf.Sin(angle),z);
                }
            }
            return ring;
        }

        public void Slab(float x,float y,float z,float w,float h,float depth,float r,string ink)
        {
            int steps = r>10 ? 5 : r>3 ? 2 : 1;
            var rear = Rim(x,y,z,w,h,r,steps);
            var front = Rim(x,y,z+depth,w,h,r,steps);
            Cap(rear,ink,true);
            Join(rear,front,ink);
            Cap(front,ink);
        }

        public void Mark(float x,float y,float z,float w,float h,string ink)
        {
            Quad(new(x-w/2,y-h/2,z), new(x+w/2,y-h/2,z),
                new(x+w/2,y+h/2,z), new(x-w/2,y+h/2,z), ink);
        }

        public void Join(Vector3[] a,Vector3[] b,string ink)
        {
            for (int i=0; i<a.Length; i++)
            {
                int next = (i+1)%a.Length;
                Quad(a[i],a[next],b[next],b[i],ink);
            }
        }

        public void Cap(Vector3[] ring,string ink,bool back=false)
        {
            int start = _points.Count;
            foreach (var v in ring) Vertex(v,back ? Vector3.Forward : Vector3.Back,ink);
            for (int i=2; i<ring.Length; ++i)
                Triangle(start,start+i-(back?1:0),start+i-(back?0:1));
        }

        public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,string ink)
        {
            var normal = (b-a).Cross(d-a).Normalized();
            int start = _points.Count;
            Vertex(a,normal,ink); Vertex(b,normal,ink);
            Vertex(c,normal,ink); Vertex(d,normal,ink);
            Triangle(start,start+2,start+1);
            Triangle(start,start+3,start+2);
        }

        private void Triangle(int a,int b,int c)
        {
            _indices.Add(a); _indices.Add(b); _indices.Add(c);
        }

        private void Vertex(Vector3 point,Vector3 normal,string ink)
        {
            if (!_inks.TryGetValue(ink,out var color)) _inks[ink] = color = Color.FromHtml(ink);
            _points.Add(_up ? new(point.X,point.Z,-point.Y) : point);
            _normals.Add(_up ? new(normal.X,normal.Z,-normal.Y) : normal);
            _colors.Add(color);
        }

        public ArrayMesh Bake(Transform3D transform)
        {
            var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _points.Select(v=>transform*v).ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = _points.Select(v=>new Vector2(v.X/250,(v.Y-303)/167)).ToArray();
            arrays[(int)Mesh.ArrayType.Index] = _indices.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
            return mesh;
        }
    }
}
