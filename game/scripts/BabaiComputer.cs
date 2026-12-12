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

    private const string ScreenGroup = "mansur_crt_glass";

    // Update only the wallpaper. No second viewport, no story content or personal
    // documents on the physical display, even when the player opens another slot.
    internal static void SetDesktopPhoto(Node ui, Texture2D texture)
    {
        if (!ui.IsInsideTree() || texture == null) return;
        foreach (var node in ui.GetTree().GetNodesInGroup(ScreenGroup))
            if (node is MeshInstance3D { MaterialOverride: ShaderMaterial glass })
                glass.SetShaderParameter("wallpaper", texture);
    }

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
        var tube = Part("Glass");
        Replace(tube, Glass, Phosphor());
        tube.AddToGroup(ScreenGroup);
        Replace(Part("LabelPlate"), MonitorControls);
        Replace(Part("Tower"), Tower);
        Replace(Part("TowerPanel"), Fascia);
        Replace(Part("DriveSlot"), Drives);
        Replace(Part("PowerButton"), Switch);
        Replace(Part("Keyboard"), Keyboard);
        // Keep the new pieces out of the bounds of the CRT and tower meshes.
        // The house derives its interaction shapes from those two nodes.
        var accessories = new MeshInstance3D { Name = "DesktopAudioAndLeads",
            VisibilityRangeEnd = 8, VisibilityRangeEndMargin = 1 };
        oldPc.AddChild(accessories);
        Replace(accessories, DesktopAudio);
        accessories.SetMeta("visualOnly", true);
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

    private static ShaderMaterial Phosphor()
    {
        var glass = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode unshaded;
            uniform sampler2D wallpaper : source_color, filter_linear_mipmap, repeat_disable;

            // Distances in tube space. Fade small details as the player backs
            // away, rather than undersampling a moving raster across the room.
            float rect_mask(vec2 at, vec2 extent, vec2 pixel) {
                vec2 edge = 1. - smoothstep(extent-pixel, extent+pixel, abs(at));
                return edge.x * edge.y;
            }

            void fragment() {
                vec2 q = UV;
                float r = dot(q,q);
                vec2 p = q * vec2(.525,-.533) * (1. + .04*r);
                vec2 pixel = max(fwidth(p)*.65,vec2(.0001));
                float on = rect_mask(p, vec2(.50), pixel);
                vec2 desktop = p + .5;
                vec3 rgb = texture(wallpaper, vec2(.5+p.x*.84,desktop.y)).rgb;

                // Luna taskbar, Start highlight, tray and tiny shortcuts.
                float bar = smoothstep(.44-pixel.y,.44+pixel.y,p.y);
                vec3 blue = mix(vec3(.016,.14,.67),vec3(.11,.47,1.0),exp(-abs(p.y-.445)*124.));
                rgb = mix(rgb,blue,bar);
                rgb = mix(rgb,vec3(.045,.53,.053),rect_mask(p-vec2(-.443,.47),vec2(.057,.03),pixel));
                rgb = mix(rgb,vec3(.07,.55,.92),rect_mask(p-vec2(.46,.47),vec2(.04,.03),pixel));
                vec2 grid = vec2(.084,.123);
                vec2 cell = (desktop-vec2(.055,.058))/grid;
                vec2 tile = floor(cell+.5);
                vec2 icon = (cell-tile)*grid;
                float detail = 1.-smoothstep(.004,.012,pixel.y);
                float show = detail * (1.-step(2.,tile.x)) * (1.-step(7.,tile.y));
                vec3 ink = mix(vec3(.13,.5,1.),vec3(.95,.60,.08),mod(tile.x+tile.y,2.));
                rgb = mix(rgb,ink,show*rect_mask(icon,vec2(.014,.019),pixel));
                rgb = mix(rgb,vec3(.98),show*rect_mask(icon+vec2(.003,.003),vec2(.008,.010),pixel)*.75);
                rgb = mix(rgb,vec3(.94),show*rect_mask(icon-vec2(0.,.032),vec2(.023,.002),pixel));

                float lines = 1.-smoothstep(.0012,.003,pixel.y);
                float raster = 1. - .07*lines*(1.+cos(p.y*1105.84));
                float sweep = .036*exp(-abs(fract(desktop.y-TIME*.089)-.5)*12.);
                vec3 phosphor = (rgb*vec3(.94,1.,1.04)+.008) * (raster+sweep) * (1.02-.14*r);
                vec3 dark = vec3(.005,.011,.016);
                vec2 w = q + vec2(.64,-.56) + VIEW.xy*.24;
                w.x += .13*w.y + .08*r;
                float reflection = 1. - smoothstep(.16,.29,max(abs(w.x),.75*abs(w.y)));
                reflection *= smoothstep(.008,.035,min(abs(w.x),abs(w.y)));
                ALBEDO = mix(dark,phosphor,on) + vec3(.075,.104,.14)*reflection
                    + vec3(.019,.023,.027)*max(q.y,0.);
            }
            """ } };
        glass.SetShaderParameter("wallpaper", OldPcWallpaper.LoadPhoto("res://assets/textures/mansur_summer.png"));
        return glass;
    }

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
            if (i==1 || i==4) p.Mark(x,100,163.1f,2,7,Grey);
        }
        p.Slab(262, 92, 162, 38, 38, 2, 18, Seam);
        p.Slab(262, 92, 164, 32, 32, 5, 15, Abs);
        p.Slab(262, 92, 169, 27, 27, 1, 13, Ivory);
        for (int i=2; i<=18; ++i)
        {
            float a = i*Mathf.Tau/20;
            p.Mark(262+7*Mathf.Sin(a),92+7*Mathf.Cos(a),170.3f,2,2,Seam);
        }
        p.Mark(262,98,170.3f,2,9,Seam);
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
        Stamp(p, "DVD", 425,422,185.2f,1.65f,"5c594a");
        Stamp(p, "RW", 445,422,185.2f,1.1f,"5c594a");
        Stamp(p, "48X", 521,422,185.2f,1.35f,"746c54");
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
        Stamp(p,"POWER",422,225,181.4f,1.1f,Seam);
        Stamp(p,"HDD",522,251,181.4f,1.1f,Seam);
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

    // The second row of legends is a Russian keyboard layout. Characters are
    // stamped into one mesh; no font load, per-key labels or extra draw calls.
    private const string CyrillicKeys = "QWERTYUIOP[]ASDFGHJKL;’ZXCVBNM,.~";
    private static readonly string[] RedType =
    [
        "010/101/000/101/111/101/101", "000/000/101/101/101/111/001", // Й Ц
        "000/000/101/101/011/001/110", "000/000/101/110/100/110/101", // У К
        "000/000/111/100/110/100/111", "000/000/101/101/111/101/101", // Е Н
        "000/000/111/100/100/100/100", "000/000/10101/10101/10101/10101/11111", // Г Ш
        "00000/10101/10101/10101/10101/11111/00001", "000/000/110/001/010/001/110", // Щ З
        "000/000/101/101/010/101/101", "0000/0000/1100/0100/0111/0101/0111", // Х Ъ
        "00100/00100/01110/10101/10101/01110/00100", "00000/00000/10001/10001/11101/10101/11101", // Ф Ы
        "000/000/110/101/110/101/110", "000/000/010/101/111/101/101", // В А
        "000/000/111/101/101/101/101", "000/000/111/101/111/100/100", // П Р
        "000/000/111/101/101/101/111", "0000/0000/0111/0101/0101/0101/1001", // О Л
        "00000/00110/01010/01010/01010/11111/10001", "00000/00000/10101/01110/00100/01110/10101", // Д Ж
        "000/000/110/001/011/001/110", "000/000/111/101/111/011/101", // Э Я
        "000/000/101/101/111/001/001", "000/000/111/100/100/100/111", // Ч С
        "00000/00000/10001/11011/10101/10001/10001", "0000/0000/1001/1011/1001/1101/1001", // М И
        "000/000/111/010/010/010/010", "000/000/100/100/111/101/111", // Т Ь
        "000/000/111/100/111/101/111", "00000/00000/10111/10101/11101/10101/10111", // Б Ю
        "101/000/111/100/110/100/111" // Ё
    ];

    private static void Stamp(Press p, string text, float x, float y, float z, float size, string ink)
    {
        float left = x - (text.Length - 1)*2*size;
        foreach (char ch in text)
        {
            int index = Legends.IndexOf(ch);
            if (index >= 0)
                for (int i = 0; i < 15; i++)
                    if ((Dots[index] & (1 << i)) != 0)
                        p.Mark(left+(1-i%3)*size, y+(i/3-2)*size, z, size*1.01f, size*1.01f, ink);
            left += 4*size;
        }
    }

    private static void RedGlyph(Press p, char ch, float x, float y)
    {
        int index = CyrillicKeys.IndexOf(ch);
        if (index < 0) return;
        var rows = RedType[index].Split('/');
        for (int r=0;r<rows.Length;r++)
        {
            var row = rows[r];
            for (int start=0;start<row.Length;start++)
            {
                if (row[start] != '1') continue;
                int end = start+1;
                while (end<row.Length && row[end]=='1') ++end;
                p.Mark(x+(start+end-row.Length)*.59f, y+(4-r)*1.18f,39.35f,
                    (end-start)*1.18f,1.19f,"973e29");
                start=end-1;
            }
        }
    }

    private static void Keyboard(Press p)
    {
        p.Up();
        p.Slab(0, -315, 0, 517, 201, 12, 12, Grey);
        p.Slab(0, -315, 11, 516, 200, 12, 11, Abs);
        p.Slab(0, -315, 22, 511, 195, 4, 10, Ivory);
        p.Slab(-87, -332, 26, 315, 108, 1, .4f, Seam);
        p.Slab(202, -332, 26, 87, 108, 1, .4f, Seam);
        const float unit = 20.5f;
        void Key(float x, float y, float width, char ch, bool modifier = false, float height = 1, string? label = null)
        {
            var c = modifier ? "b8b298" : ch is 'A' or 'S' or 'E' or '0' ? "e4d7b1" : White;
            var w = unit * width - 1.3f;
            var h = unit * height - 1.3f;
            var foot = Press.Rim(x, y, 26, w, h, 2, 1);
            var head = Press.Rim(x, y+.6f, 39, w-4, h-4, 2, 1);
            p.Join(foot, head, modifier ? Grey : Abs);
            p.Cap(head, c);
            if (label != null) Stamp(p,label,x,y+1,39.3f,1.06f,Ink);
            else if (CyrillicKeys.Contains(ch))
            {
                Stamp(p,ch.ToString(),x-3.5f,y+3.3f,39.3f,1.42f,Ink);
                RedGlyph(p,ch,x+3f,y-2.3f);
            }
            else if (char.IsDigit(ch)) Stamp(p,ch.ToString(),x,y+1,39.3f,1.85f,Ink);
            else if (ch != ' ') p.Mark(x, y+1, 39.3f, width>1 ? 9 : 5, 2, Seam);
            if (ch is 'F' or 'J') p.Slab(x,y-5.3f,39,5,1.5f,.5f,.4f,Abs);
        }

        string[] rows = ["~1234567890--", "QWERTYUIOP[]", "ASDFGHJKL;’", "ZXCVBNM,.-"];
        string[] first = ["", "TAB", "CAPS", "SHIFT"];
        string[] last = ["BACK","", "ENTER", "SHIFT"];
        float[] left = [0,1.5f,1.75f,2.25f];
        for (int row = 0; row < rows.Length; row++)
        {
            float y = -291 - row * unit;
            float x = -241;
            if (left[row]>0) Key(x+left[row]*unit/2, y, left[row], '-', true, label:first[row]);
            x += left[row]*unit;
            foreach (char ch in rows[row])
            {
                Key(x+unit/2, y, 1, ch);
                x += unit;
            }
            float remaining = 15-left[row]-rows[row].Length;
            Key(x+remaining*unit/2, y, remaining, '-', true, label:last[row]);
        }
        float cursor = -241;
        foreach (float width in new[] {1.5f,1.25f,1.25f,6.25f,1.25f,1,1,1.5f})
        {
            Key(cursor+width*unit/2,-373,width,width>5 ? ' ' : '-', width<5);
            cursor += width*unit;
        }
        Key(-231,-253,1,'-',true,label:"ESC");
        for (int i = 0; i < 12; i++)
            Key(-191 + i*unit+i/4*10,-253,1,'-',i/4!=1,label:"F"+(i+1));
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
        // The two button paddles slope into the palm shell.
        foreach (int side in new[] {-1,1})
        {
            float x = 460+side*15;
            var baseRing = Press.Rim(x,-321,22,29,53,9);
            var grip = Press.Rim(x,-321,42,27,51,8)
                .Select(v => v with { Z = v.Z-(v.Y+321)*.30f }).ToArray();
            p.Join(baseRing,grip,Abs);
            p.Cap(grip,White);
        }
        p.Slab(460,-318,31,11,25,12,5,Ink);
        p.Slab(460,-318,43,7,19,6,3,Grey);
        for (int i=-2; i<=2; ++i) p.Mark(460,-318+i*3,49.2f,6,1.3f,Ink);
        // Frayed edge of the pad and a worn patch under the heel of the hand.
        p.Slab(453,-422,7,84,20,.25f,9,"425e66");
        for (int i=0; i<10; ++i)
            p.Mark(357+6*i,-437,7.2f,3,1.6f,"7a8a82");
        p.Front();
        // Keep the coil outside the feet of the tower, running round its right side.
        Vector3[] path = [new(460,22,293),new(463,13,270),new(477,7,253),
            new(504,4,240),new(577,4,235),new(612,4,222),new(633,4,192),
            new(641,4,10),new(635,4,-164),new(612,12,-260),new(585,39,-286),
            new(524,76,-278),new(509,107,-252)];
        Cable(p, path, 2.4f, Grey);
    }

    private static void DesktopAudio(Press p)
    {
        // A matched pair of small horizontal PC speakers on rubber feet.
        // They fit inside the 54 mm gap under the tube, outside its plinth.
        foreach (int side in new[] {-1,1})
        {
            int x = side*241;
            foreach (int leg in new[] {-1,1}) p.Slab(x+leg*46, 2, 60, 16, 4, 97, 1, Ink);
            p.Slab(x, 26, 54, 130, 44, 107, 9, Abs);
            p.Slab(x, 26, 161, 130, 44, 3, 9, Seam);
            p.Slab(x, 26, 164, 130, 44, 13, 9, Ivory);
            p.Slab(x-side*16, 26, 177, 87, 36, 1, 8, "363832");
            foreach (int cone in new[] {-1,1})
            {
                int center = x-side*16+cone*21;
                p.Slab(center, 26, 178, 34, 34, 1, 16, "1b1b1a");
                p.Slab(center, 26, 179, 28, 28, .5f, 13, "4c5049");
                p.Slab(center, 26, 179.5f, 13, 13, .5f, 6, "282925");
            }
            for (int bar=-4; bar<=4; ++bar)
                p.Slab(x-side*16,26+bar*3.5f,180,88-bar*bar*.55f,1.5f,1,.6f,"aca889");
            if (side == 1)
            {
                p.Slab(x+44,24,177,25,25,2,12,Seam);
                p.Slab(x+44,24,179,20,20,8,9,Grey);
                p.Slab(x+44,24,187,17,17,1,8,Ivory);
                p.Mark(x+42,29,188.4f,2,6,Ink);
                p.Slab(x+29,39,177,5,4,1,1,Green);
            }
            else
            {
                p.Slab(x-44,24,177,16,16,2,7,Grey);
                p.Slab(x-44,24,179,9,9,1,4,Ink);
                p.Mark(x-44,38,177.4f,14,2,Seam);
            }
        }
        Cable(p,[new(-241,14,56),new(-241,9,27),new(-241,3,-14),new(-241,3,-162),
            new(-241,3,-208),new(-209,3,-252),new(-154,3,-272),
            new(147,3,-272),new(210,3,-226),new(231,3,-185),
            new(231,3,12),new(231,12,56)],2,Ink);
        Cable(p,[new(256,14,56),new(256,9,27),new(256,3,-14),new(256,3,-162),
            new(256,3,-208),new(288,3,-252),new(343,3,-272),
            new(359,4,-285),new(405,26,-287),new(421,62,-278),new(421,86,-254)],2,Ink);
        // Strain relief and keyboard cord returning between the right speaker
        // and the stand, then around the rear of the cabinet.
        p.Slab(134,15,201,13,11,15,3,Grey);
        Cable(p,[new(134,15,202),new(147,10,188),new(161,6,174),new(171,3,155),
            new(171,3,68),new(171,3,-88),new(178,3,-168),new(209,3,-243),
            new(268,3,-288),new(356,4,-309),new(411,17,-300),
            new(440,49,-285),new(440,90,-255)],2.6f,"a49b85");
        // VGA lead. The backs still have believable connectors if seen from
        // above. The plug on the CRT points towards the rear of the desk.
        p.Slab(71,196,-337,40,19,26,4,"394979");
        p.Slab(487,127,-281,40,19,27,4,"394979");
        Cable(p,[new(71,196,-336),new(71,187,-364),new(91,138,-389),
            new(147,60,-397),new(217,16,-389),new(288,5,-382),
            new(420,7,-367),new(472,34,-340),new(487,91,-312),
            new(487,127,-280)],4.2f,Ink);
    }

    private static void Cable(Press p, Vector3[] path, float radius, string color)
    {
        // Parallel transport keeps a common contour at each bend. A pair of
        // independent cylinders would leave bright gaps at the elbows.
        Vector3[]? previous = null;
        Vector3 axis = Vector3.Right;
        for (int i=0; i<path.Length; ++i)
        {
            var tangent = (path[Math.Min(i+1,path.Length-1)]-path[Math.Max(0,i-1)]).Normalized();
            if (Mathf.Abs(axis.Dot(tangent)) > .999f) axis = Vector3.Up;
            var perpendicular = tangent.Cross(axis).Normalized();
            axis = perpendicular.Cross(tangent);
            var ring = new Vector3[8];
            for (int j=0; j<ring.Length; ++j)
            {
                float a = j*Mathf.Tau/ring.Length;
                ring[j] = path[i]+(Mathf.Cos(a)*axis+Mathf.Sin(a)*perpendicular)*radius;
            }
            if (previous != null) p.Join(previous,ring,color);
            previous = ring;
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
