using Godot;

namespace Urman.Godot;

/// <summary>Small authored desktop glyphs, drawn at the UI scale without font-symbol fallbacks.</summary>
public partial class OldPcDesktopIcon : Control
{
    public string Kind { get; set; } = "files";
    public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; Resized += QueueRedraw; }
    public override void _Draw()
    {
        DrawSetTransform(Vector2.Zero, 0, Size / 48f);
        var outline = new Color("334650");
        var cream = new Color("eee9d8");
        switch (Kind)
        {
            case "mail":
                Box(3,10,42,30,"f6cf58",outline);
                DrawColoredPolygon([new(4,11),new(44,11),new(24,28)], new Color("fff3bc"));
                DrawPolyline([new(4,11),new(24,28),new(44,11)],new Color("b9761d"),2);
                DrawCircle(new(38,35),8,new Color("d64129"));
                DrawCircle(new(36,33),3,new Color("fc9460"));
                break;
            case "neighbors":
                foreach (var (x,y,c) in new[]{ (32,14,"3670dc"), (16,20,"68be38") })
                {
                    DrawCircle(new(x,y+13),11,new Color(c));
                    DrawCircle(new(x,y),9,new Color(c));
                    DrawCircle(new(x-2,y-3),4,new Color(1,1,1,.6f));
                }
                break;
            case "news":
                Box(7,4,34,40,"fffdf2",outline);
                Box(10,8,28,6,"af2f1e",outline);
                Box(10,18,12,10,"699ec3",outline);
                for (int line=18;line<42;line+=4)
                    DrawLine(new(line<30?25:10,line),new(38,line),outline,1.5f);
                break;
            case "portal":
                Box(4,8,36,36,"eac469",outline);
                Box(8,4,36,36,"fffbeb",outline);
                DrawString(ThemeDB.FallbackFont,new(13,32),"Т",HorizontalAlignment.Left,-1,31,new Color("164981"));
                Box(32,4,6,20,"c53926",outline);
                break;
            case "player":
                DrawCircle(new(24,24),21,new Color("e6f4ff"));
                DrawCircle(new(24,24),19,new Color("3b77bb"));
                DrawArc(new(24,24),16,3.55f,5.5f,18,new Color("97dcff"),3);
                DrawColoredPolygon([new(17,11),new(38,24),new(17,37)],new Color("ffac2a"));
                break;
            case "avyl":
                Box(4,29,9,13,"212636",outline); Box(35,29,9,13,"212636",outline);
                Box(8,8,32,20,"ed5524",outline); Box(11,11,26,12,"9dd6e2",outline);
                Box(4,23,40,13,"d5421b",outline); Box(16,25,16,8,"303339",outline);
                foreach(int x in new[]{10,38}) DrawCircle(new(x,29),4,new Color("fff4b1"));
                Box(2,35,44,4,"bac4ca",outline);
                break;
            case "files":
                Box(4, 5, 36, 27, "bbbfb5", outline);
                Box(8, 9, 28, 18, "346489", outline);
                DrawLine(new(11, 24), new(32, 12), new Color("91bbc5"), 3);
                Box(18, 32, 10, 5, "9da498", outline);
                Box(8, 38, 32, 5, "d4d4c5", outline);
                break;
            case "archive":
                Box(5, 11, 37, 31, "c69b49", outline);
                Box(6, 7, 17, 8, "dfbc6e", outline);
                DrawColoredPolygon([new(7, 20), new(44, 16), new(39, 42), new(5, 42)], new Color("efd08a"));
                DrawPolyline([new(7, 20), new(44, 16), new(39, 42), new(5, 42), new(7, 20)], outline, 1.5f);
                break;
            case "browser":
                DrawCircle(new(24, 24), 19, new Color("377ca3"));
                DrawArc(new(24, 24), 19, 0, Mathf.Tau, 32, outline, 1.5f);
                DrawLine(new(5, 24), new(43, 24), cream, 1.5f);
                DrawArc(new(24, 24), 11, 0, Mathf.Tau, 28, cream, 1.2f);
                DrawLine(new(24, 5), new(24, 43), cream, 1.2f);
                DrawArc(new(24, 12), 25, .40f, 2.74f, 24, new Color("9dc7d2"), 1.4f);
                break;
            case "lines":
                Box(3,3,42,42,"193353",outline);
                DrawPolyline([new(10,11),new(24,11),new(24,36),new(37,36)],new Color("73ffc1"),4);
                DrawCircle(new(10,11),6,new Color("ffd66b"));
                DrawCircle(new(37,36),6,new Color("e99566"));
                break;
            case "mosaic":
                for(int piece=0;piece<4;piece++)
                    Box(4+21*(piece%2),4+21*(piece/2),19,19,new[]{"faba25","70a836","e55528","2b89d8"}[piece],outline);
                break;
            case "pictures":
                Box(3, 8, 42, 32, "e8e3d4", outline);
                Box(7, 12, 34, 24, "7cabbc", outline);
                DrawCircle(new(32, 18), 4, new Color("f4d58b"));
                DrawColoredPolygon([new(7, 35), new(18, 21), new(27, 32), new(32, 26), new(41, 35)], new Color("426958"));
                break;
            case "trash":
                DrawColoredPolygon([new(11, 13), new(38, 13), new(34, 43), new(15, 43)], new Color("b9cccb"));
                DrawPolyline([new(11, 13), new(38, 13), new(34, 43), new(15, 43), new(11, 13)], outline, 1.5f);
                Box(9, 9, 31, 5, "d7dfd6", outline);
                Box(19, 4, 11, 5, "bac8c5", outline);
                for (var x = 18; x <= 31; x += 6) DrawLine(new(x, 18), new(x, 38), new Color("6b8b91"), 1.5f);
                break;
            case "tetris":
                Box(4, 8, 40, 26, "e8e3d4", outline);
                for (var x = 7; x <= 27; x += 7)
                for (var y = 11; y <= 25; y += 7)
                    if ((x + y) % 3 != 0) Box(x, y, 6, 6, "377ca3", outline);
                break;
            case "chat":
                Box(4, 8, 40, 26, "e8e3d4", outline);
                DrawColoredPolygon([new(12, 34), new(24, 34), new(14, 43)], new Color("e8e3d4"));
                DrawPolyline([new(12, 34), new(14, 43), new(24, 34)], outline, 1.5f);
                for (var y = 15; y <= 27; y += 6) DrawLine(new(11, y), new(37, y), new Color("91a2a0"), 1.6f);
                break;
            case "tulip":
                OldPcXp.Tulip(this, new(24, 24), 44, OldPcXp.TulipRed, OldPcXp.TulipGreen, OldPcXp.TulipGold);
                break;
            case "person":
                DrawCircle(new(24, 17), 10, new Color("92adb6"));
                DrawColoredPolygon([new(6, 44), new(9, 32), new(17, 27), new(31, 27), new(40, 32), new(43, 44)], new Color("648494"));
                break;
            default:
                Box(8, 4, 30, 39, Kind == "writer" ? "eee8d5" : "fff4cc", outline);
                Box(8, 4, 30, 6, "739faf", outline);
                for (var y = 16; y < 38; y += 6) DrawLine(new(13, y), new(31, y), new Color("91a2a0"), 1.4f);
                if (Kind == "writer")
                    DrawLine(new(33, 12), new(20, 37), new Color("b65b3b"), 4);
                break;
        }
    }
    private void Box(float x, float y, float width, float height, string fill, Color border)
    {
        var rect = new Rect2(x, y, width, height);
        DrawRect(rect, new Color(fill));
        DrawRect(rect, border, false, 1.5f);
    }
}

