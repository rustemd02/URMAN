using Godot;
using System;
using System.Linq;

namespace Urman.Godot;

public partial class MilashMarket
{
    private Label3D _customerTotal = null!, _customerItem = null!, _paymentStatus = null!;
    private Node3D _card = null!, _cardLeds = null!, _paper = null!, _receiptCode = null!;
    private StandardMaterial3D _beltRubber = null!;
    private AudioStreamPlayer3D _beltDrive = null!, _feedMotor = null!;
    private float _cardTime, _paperFeed;
    private string[] _printRows = [];
    private int _printed;
    private Font? _tillFont;

    private static MeshInstance3D TillPart(Node3D owner, string name, Vector3 pos, Vector3 size,
        Material finish, float radius = .004f) =>
        RuralPropGeometry.Block(owner, name, size, pos, finish, radius);

    private Label3D TillText(Node3D owner, Vector3 at, string text, float pixels, Color colour, bool top = false)
    {
        var label = new Label3D
        {
            Name = "Print", Text = text, Position = at, RotationDegrees = new(top ? -90 : 0, 180, 0), FontSize = 32,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            PixelSize = pixels, OutlineSize = 0, Modulate = colour, DoubleSided = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 9f
        };
        if (_tillFont != null) label.Font = _tillFont;
        owner.AddChild(label);
        return label;
    }

    private void BuildTillCabinet(Node3D owner, Material steel, Material dark, Material ivory)
    {
        const string font = "res://assets/fonts/PT_Sans-Web-Bold.ttf";
        if (ResourceLoader.Exists(font)) _tillFont = ResourceLoader.Load<Font>(font);
        var pine = RuralPropMaterials.Surface("steel", "287158");
        var red = TillFinish("96273b", .36f);
        var joint = TillFinish("101518", .66f);
        var details = new ShellBatch();
        var foot = RuralPropMaterials.Surface("zinc", "d1dad5");
        // Adjustable feet have distinct rubber pads, stems and lock collars.
        foreach (float x in new[] { 1.414f, 2.226f, 3.065f, 3.875f })
        foreach (float z in new[] { 3.054f, 3.446f })
        {
            details.Rod(dark, new(x, 0, z), new(x, .024f, z), .041f);
            details.Rod(steel, new(x, .024f, z), new(x, .099f, z), .016f);
            details.Rod(foot, new(x, .057f, z), new(x, .075f, z), .028f);
        }
        TillPart(owner, "ServiceFrame", new(2.65f,.45f,3.25f), new(2.64f,.754f,.52f), joint);
        TillPart(owner, "FootPlate", new(2.65f,.145f,3.25f), new(2.65f,.107f,.552f), foot);
        for (int i = 0; i < 4; i++)
        {
            float x = 1.657f + .662f * i;
            TillPart(owner, "PowderCoat", new(x,.511f,3.25f), new(.656f,.624f,.569f), pine, .008f);
            foreach (float s in new[] { -1, 1 })
            {
                foreach (float y in new[] { .236f, .708f })
                {
                    var screw = new Vector3(x + s * .293f, y, 2.964f);
                    details.Rod(steel, screw, screw + Vector3.Forward * .003f, .006f);
                    details.Box(joint, screw + Vector3.Forward * .0032f, new(.007f,.0016f,.0006f), s * .53f);
                }
                details.Box(steel, new(x + s * .315f,.516f,2.964f), new(.004f,.572f,.003f));
            }
        }
        for (int k = 0; k < 10; k++)
        {
            var p = new Vector3(3.64f,.257f + k * .016f,2.963f);
            details.Box(joint, p, new(.27f,.008f,.004f));
            details.Box(pine, p + new Vector3(0,.005f,-.004f), new(.274f,.006f,.009f), pitch: -.34f);
        }
        TillPart(owner, "TrolleyBumper", new(2.65f,.463f,2.956f), new(2.674f,.075f,.037f), dark, .015f);
        foreach (float y in new[] { .447f, .479f })
            details.Box(joint, new(2.65f, y, 2.937f), new(2.63f,.004f,.002f));
        TillPart(owner, "IvoryApron", new(2.65f,.763f,2.96f), new(2.665f,.048f,.017f), ivory);
        details.Box(red, new(2.65f,.726f,2.959f), new(2.66f,.007f,.014f));
        details.Box(TillFinish("ef9a32",.5f),new(2.65f,.713f,2.955f),new(2.66f,.014f,.012f));
        TillPart(owner, "CounterTop", new(2.65f,.8525f,3.25f), new(2.7f,.055f,.60f), steel, .011f);
        TillPart(owner, "EdgeGasket", new(2.65f,.822f,3.25f), new(2.683f,.011f,.589f), dark);
        TillPart(owner, "CheckoutPlaque", new(2.319f,.613f,2.955f), new(.55f,.164f,.018f), ivory, .008f);
        TillPart(owner, "RowanRed", new(2.319f,.613f,2.945f), new(.537f,.151f,.006f), red);
        TillText(owner, new(2.319f,.613f,2.940f), "МИЛӘШ № 001", .00196f, new Color("fff3d3"));
        for (int i = 0; i < 2; i++)
        {
            float z = 3.045f + i * .41f;
            TillPart(owner, "SteelGuide", new(2.225f,.896f,z), new(1.79f,.032f,.014f), steel);
            details.Box(dark, new(2.225f,.890f,z + (i == 0 ? -.009f : .009f)), new(1.75f,.011f,.006f));
            for (int j = 0; j < 8; j++)
            {
                var stud = new Vector3(1.416f + .232f * j,.911f,z);
                details.Rod(joint, stud, stud + Vector3.Up * .002f, .003f);
            }
        }
        foreach (var x in new[] { 1.337f, 3.105f })
            details.Rod(steel, new(x,.88f,3.057f), new(x,.88f,3.443f), .013f);
        details.Mount(owner, "Fittings");
        _beltRubber = (StandardMaterial3D)RuralPropMaterials.Surface("rubber", "f7f7f7").Duplicate();
        TillPart(owner, "RubberConveyor", new(2.225f,.8865f,3.25f), new(1.746f,.013f,.395f), _beltRubber);
        for (int i = 0; i < _beltSeams.Length; i++)
            _beltSeams[i] = TillPart(owner, "VulcanisedJoin", new(1.35f + .35f*i,.8935f,3.25f),
                new(.004f,.001f,.39f), dark);
        _divider = TillPart(owner, "Divider", new(1.445f,.913f,3.25f), new(.044f,.04f,.369f),
            TillFinish("ffbc1d", .32f), .009f);
        foreach (float s in new[] { -1, 1 })
            TillPart(_divider, "RubberEnd", new(0,0,s * .18f), new(.0445f,.0405f,.012f), dark);
        var dividerPrint = TillText(_divider, new(0,.0206f,0), "КИЛӘСЕ САТЫП АЛУЧЫ", .00051f, new Color("25281e"), true);
        dividerPrint.RotationDegrees = new(-90, 90, 0);
        // Keep the entire key on the steel lip so that the divider clears it.
        TillPart(owner, "SwitchFlange", new(1.51f,.895f,2.996f), new(.155f,.03f,.105f), steel, .008f);
        TillPart(owner, "SwitchSeal", new(1.51f,.912f,2.996f), new(.144f,.02f,.10f), dark, .008f);
        _greenKey = TillPart(owner, "GreenKey", new(1.51f,.933f,2.996f), new(.119f,.027f,.084f),
            ShellGlow("11cc59", .84f), .01f);
        TillPart(owner, "BeltSticker", new(1.728f,.881f,2.994f), new(.229f,.002f,.065f), ivory);
        TillText(owner, new(1.728f,.883f,2.994f), "ТАСМАНЫ КАБЫЗУ", .00063f, new Color("154633"), true);
    }

    private void BuildTillScanner(Node3D owner, Material steel, Material dark, Material glass)
    {
        var lens = TillFinish("0e1e25", .15f);
        var light = ShellGlow("cf301d", .21f);
        var scan = new ShellBatch();
        TillPart(owner, "ScannerGasket", new(ScanX,.885f,3.25f), new(.248f,.01f,.399f), dark);
        TillPart(owner, "ScannerSteel", new(ScanX,.89f,3.25f), new(.24f,.006f,.388f), steel);
        TillPart(owner, "OpticalBed", new(ScanX,.892f,3.25f), new(.178f,.003f,.266f), lens);
        // Recessed slit and lens below the front of the glass, in the same
        // physical coordinate frame as the moving optical plane.
        scan.Box(steel, new(ScanX,.8937f,3.126f), new(.073f,.0006f,.009f));
        scan.Box(lens, new(ScanX,.894f,3.126f), new(.064f,.0004f,.005f));
        scan.Rod(light, new(ScanX-.016f,.8943f,3.126f), new(ScanX+.016f,.8943f,3.126f), .00065f);
        foreach (float s in new[] { -1, 1 })
        foreach (float t in new[] { -1, 1 })
        {
            var screw = new Vector3(ScanX + s*.103f,.892f,3.25f + t*.17f);
            scan.Rod(dark, screw, screw + Vector3.Up*.0015f, .0045f);
            scan.Box(steel, screw + Vector3.Up*.0017f, new(.005f,.0006f,.001f));
        }
        TillPart(owner, "ScannerGlass", new(ScanX,.8942f,3.25f), new(.184f,.0013f,.274f), glass);
        BuildOpticalPlane(owner);
        // A low upright reader at the operator side, clear of the tallest pack.
        TillPart(owner, "ScannerHead", new(ScanX,.971f,3.494f), new(.217f,.181f,.085f), dark, .016f);
        TillPart(owner, "OpticalRecess", new(ScanX,.98f,3.45f), new(.183f,.099f,.012f), lens);
        foreach (float x in new[] { -.058f, 0, .058f })
        {
            scan.Rod(steel, new(ScanX+x,.98f,3.445f), new(ScanX+x,.98f,3.441f), .022f);
            scan.Rod(lens, new(ScanX+x,.98f,3.441f), new(ScanX+x,.98f,3.439f), .0185f);
            scan.Rod(light, new(ScanX+x,.98f,3.439f), new(ScanX+x,.98f,3.4375f), .007f);
        }
        TillPart(owner, "ReaderGlass", new(ScanX,.98f,3.436f), new(.182f,.098f,.002f), glass);
        _scanFlash = TillPart(owner, "ReadIndicator", new(ScanX,1.043f,3.450f), new(.081f,.006f,.003f),
            ShellGlow("41ed78", 1.4f));
        _scanFlash.Visible = false;
        scan.Mount(owner, "Diodes");
        var display = new Node3D { Name = "CustomerDisplay", Position = new(2.708f,1.321f,3.491f),
            RotationDegrees = new(9,0,0) };
        owner.AddChild(display);
        RuralPropGeometry.Tube(owner, "Pedestal", new(2.708f,.88f,3.491f), new(2.708f,1.313f,3.491f), .016f, steel);
        RuralPropGeometry.Tube(owner, "PoleFoot", new(2.708f,.88f,3.491f), new(2.708f,.916f,3.491f), .041f, dark);
        TillPart(display, "VfdShell", Vector3.Zero, new(.386f,.145f,.062f), dark, .014f);
        TillPart(display, "VfdTrim", new(0,0,-.031f), new(.361f,.122f,.005f), steel);
        TillPart(display, "Filter", new(0,0,-.034f), new(.352f,.113f,.005f), TillFinish("071a1a",.2f));
        _customerItem = TillText(display, new(0,.027f,-.038f), "МИЛӘШ    •    КАССА 01", .00074f, new Color("8adda6"));
        _customerTotal = TillText(display, new(0,-.021f,-.038f), "0 сум", .00152f, new Color("bdffcf"));
        TillPart(display, "Acrylic", new(0,0,-.04f), new(.349f,.11f,.001f), glass);
    }

    private static readonly Vector3 LaserOrigin = new(ScanX,.8951f,3.126f);
    private MeshInstance3D _scanFan = null!;
    private ShaderMaterial _scanLine = null!;

    private void BuildOpticalPlane(Node3D owner)
    {
        // The translucent sheet only shows the faint in-air scatter. The bright
        // line is drawn on the package mesh, including pale paper and glossy white labels.
        using var triangle = new SurfaceTool();
        triangle.Begin(Mesh.PrimitiveType.Triangles);
        triangle.SetColor(new Color(1,.055f,.012f,.16f));
        triangle.AddVertex(Vector3.Zero);
        triangle.SetColor(new Color(1,.025f,.008f,.035f));
        triangle.AddVertex(new(-1,1,0));
        triangle.AddVertex(new(1,1,0));
        _scanFan = new MeshInstance3D
        {
            Name = "ScannerPulse", Visible = false, Mesh = triangle.Commit(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            }
        };
        owner.AddChild(_scanFan);
        _scanLine = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode unshaded, blend_mix, depth_draw_never, shadows_disabled;
            uniform vec4 plane_local;
            varying float distance_to_plane;
            void vertex() {
                distance_to_plane = dot(plane_local, vec4(VERTEX, 1.0));
            }
            void fragment() {
                float d = abs(distance_to_plane);
                float aa = max(0.0004, fwidth(distance_to_plane));
                float line = 1.0 - smoothstep(0.0007, 0.0007 + aa, d);
                float glow = 1.0 - smoothstep(0.0, 0.005, d);
                ALBEDO = vec3(1.0, 0.035, 0.009);
                EMISSION = vec3(0.55, 0.012, 0.004) * line;
                ALPHA = 0.82 * line + 0.17 * glow;
            }
            """ } };
    }

    private void SweepLaser(Purchase item, float fraction)
    {
        var mesh = (MeshInstance3D)item.Pack;
        var centre = mesh.Transform * item.Cargo.Center;
        var span = (mesh.Basis * item.Cargo.Size).Abs();
        float t = Mathf.SmoothStep(0,1,fraction);
        var aim = new Vector3(ScanX, centre.Y + (.62f * t - .31f) * span.Y,
            centre.Z - .31f * span.Z);
        var beam = aim - LaserOrigin;
        var normal = Vector3.Right.Cross(beam).Normalized();
        var local = mesh.Basis.Transposed() * normal;
        _scanLine.SetShaderParameter("plane_local", new Vector4(local.X, local.Y, local.Z,
            normal.Dot(mesh.Position - LaserOrigin)));
        if (!_scanFan.Visible) mesh.MaterialOverlay = _scanLine;
        _scanFan.Transform = new(new Basis(Vector3.Right * (span.X * .47f),beam,normal),LaserOrigin);
        _scanFan.Visible = true;
    }

    private void BuildTillPayment(Node3D owner, Material steel, Material dark, Material glass)
    {
        var trim = new ShellBatch();
        var socket = new Vector3(2.95f,.89f,3.00f);
        TillPart(owner, "TerminalFoot", socket, new(.124f,.02f,.088f), dark, .008f);
        trim.Rod(steel, socket, socket + Vector3.Up*.116f, .015f);
        trim.Rod(dark, socket + Vector3.Up*.081f, new(2.95f,1.056f,3.036f), .022f);
        var body = new Node3D { Name = "CardReader", Position = new(2.95f,1.065f,2.994f),
            RotationDegrees = new(31,0,0) };
        owner.AddChild(body);
        var key = TillFinish("535f69", .46f);
        var black = TillFinish("101416", .36f);
        var green = ShellGlow("41cd78", .52f);
        var yellow = TillFinish("e1ab23", .36f);
        var red = TillFinish("cf3541", .38f);
        TillPart(body, "Terminal", Vector3.Zero, new(.17f,.238f,.059f), dark, .017f);
        TillPart(body, "Gasket", new(0,0,-.023f), new(.165f,.23f,.017f), black, .008f);
        TillPart(body, "DisplayBezel", new(0,.049f,-.031f), new(.151f,.097f,.007f), key);
        TillPart(body, "LCD", new(0,.049f,-.035f), new(.141f,.086f,.005f), ShellGlow("163034", .35f));
        _bill = TillText(body, new(0,.055f,-.039f), "0 сум", .00086f, new Color("eeffea"));
        _paymentStatus = TillText(body, new(0,.024f,-.039f), "МИЛӘШ", .00039f, new Color("b0edbd"));
        TillPart(body, "LCDGlass", new(0,.049f,-.04f), new(.141f,.086f,.001f), glass);
        var keypad = new ShellBatch();
        var numerals = new[] { "1","2","3","×", "4","5","6","<", "7","8","9","", "•","0","00","" };
        for (int i = 0; i < numerals.Length; i++)
        {
            if (i == 15) continue;
            var at = new Vector3(.0525f - i%4*.035f,-.019f - i/4*.023f - (i == 11 ? .0115f : 0),-.035f);
            var ink = i switch { 3 => red, 7 => yellow, 11 => green, _ => key };
            TillPart(body, "Keycap", at, new(.03f, i == 11 ? .042f : .019f, .012f), ink);
            if (i != 11) TillText(body, at + Vector3.Forward*.0065f, numerals[i], .00044f, Colors.White);
            else
            {
                var mark = at + Vector3.Forward*.0066f;
                keypad.Box(black, mark + Vector3.Right*.003f, new(.008f,.002f,.001f), .78f);
                keypad.Box(black, mark + new Vector3(-.0038f,.0024f,0), new(.014f,.002f,.001f), -.86f);
            }
        }
        // Chip slot with an exposed lip and a contactless antenna mark above.
        keypad.Box(key, new(0,-.107f,-.032f), new(.108f,.011f,.006f));
        keypad.Box(black, new(0,-.107f,-.035f), new(.097f,.005f,.003f));
        for (int i = 0; i < 3; i++)
        {
            Vector3 Arc(float a) => new(-.046f - (.006f+.004f*i)*Mathf.Cos(a), .078f + (.006f+.004f*i)*Mathf.Sin(a), -.039f);
            for (int j = -3; j < 3; j++)
                keypad.Rod(green, Arc(j*.257f), Arc((j+1)*.257f), .0008f);
        }
        keypad.Mount(body, "PinPad");
        _cardLeds = new Node3D { Name = "ReadOK", Visible = false };
        body.AddChild(_cardLeds);
        var lights = new ShellBatch();
        for (int i = 0; i < 4; i++) lights.Bead(green, new(.047f-i*.013f,.079f,-.039f), new(.003f,.002f,.001f));
        lights.Mount(_cardLeds, "Ready");
        _card = new Node3D { Name = "ContactlessPayment", Visible = false };
        body.AddChild(_card);
        TillPart(_card, "DebitCard", Vector3.Zero, new(.086f,.054f,.0015f), TillFinish("276b61",.36f));
        TillPart(_card, "Chip", new(.027f,.002f,-.001f), new(.013f,.011f,.0007f), TillFinish("dcb768",.31f,.68f));
        TillText(_card, new(-.013f,-.013f,-.0014f), "ИДЕЛ", .00031f, Colors.White);
        // Strain-relieved, ribbed power loom down to a grommet in the lip.
        var start = new Vector3(3.018f,1.059f,3.023f);
        var end = new Vector3(3.11f,.883f,2.99f);
        Vector3 Lead(float u) => start.BezierInterpolate(new(3.128f,1.084f,3.015f), new(3.11f,.96f,2.985f), end, u);
        for (int i = 0; i < 28; i++)
        {
            trim.Rod(dark, Lead(i/28f), Lead((i+1)/28f), .0045f);
            trim.Rod(black, Lead(i/28f), Lead((i+.4f)/28f), .0055f);
        }
        trim.Rod(dark, end, end + Vector3.Up*.012f, .014f);
        trim.Mount(owner, "PaymentLoom");
        _paymentRay = Target(owner, "payment", "Оплатить", new(2.95f,1.058f,2.965f), new(.219f,.282f,.146f), PressBelt);
    }

    private void BuildThermalPrinter(Node3D owner, Material steel, Material dark, Material ivory, Material glass)
    {
        var black = TillFinish("11191c", .43f);
        var printer = new Node3D { Name = "ThermalPrinter", Position = new(3.606f,.881f,3.027f) };
        owner.AddChild(printer);
        TillPart(printer, "Base", new(0,.044f,0), new(.202f,.088f,.148f), dark, .011f);
        TillPart(printer, "CoverSeam", new(0,.086f,0), new(.196f,.006f,.143f), black);
        TillPart(printer, "Cutter", new(0,.104f,-.044f), new(.194f,.039f,.056f), dark, .01f);
        var bits = new ShellBatch();
        bits.Rod(ivory, new(-.069f,.101f,.027f), new(.069f,.101f,.027f), .031f);
        bits.Rod(steel, new(-.086f,.101f,.027f), new(.086f,.101f,.027f), .01f);
        foreach (float s in new[] { -1f, 1f })
            TillPart(printer, "SpoolBearing", new(.083f*s,.106f,.026f), new(.023f,.047f,.079f), dark, .011f);
        TillPart(printer, "RollWindow", new(0,.11f,.026f), new(.149f,.057f,.082f), glass, .018f);
        bits.Box(black, new(0,.124f,-.044f), new(.147f,.004f,.012f));
        for (int i = -18; i <= 18; i++)
            bits.Box(steel, new(i*.0036f,.125f,-.05f), new(.0025f,.0025f,.001f), .7854f);
        for (int i = -7; i <= 7; i++)
            bits.Box(black, new(i*.007f,.037f,-.074f), new(.003f,.023f,.002f));
        bits.Bead(ShellGlow("25ef71", .77f), new(.072f,.058f,-.074f), new(.004f,.004f,.002f));
        bits.Box(steel, new(-.071f,.054f,-.075f), new(.026f,.014f,.005f));
        bits.Mount(printer, "PaperRoll");
        TillText(printer, new(0,.104f,-.074f), "ЧЕК", .00051f, Colors.White);
        _receipt = new Node3D { Name = "PaperReceipt", Position = new(0,.126f,-.044f), RotationDegrees = new(14,0,0) };
        printer.AddChild(_receipt);
        _paper = TillPart(_receipt, "ThermalStock", Vector3.Zero, new(.117f,.18f,.0009f), TillFinish("fffaf0", .94f));
        _receiptText = TillText(_receipt, Vector3.Zero, "", .00024f, new Color("252722"));
        _receiptText.VerticalAlignment = VerticalAlignment.Top;
        _receiptCode = new Node3D { Name = "TicketMark" };
        _receipt.AddChild(_receiptCode);
        var stripes = new ShellBatch();
        for (int i = 0; i < 36; i++)
            stripes.Box(black, new(.0385f - i*.0022f,.013f,-.00075f), new(i%3 == 0 ? .0017f : .00083f,.012f,.0002f));
        stripes.Mount(_receiptCode, "Code");
        _receiptRay = Target(owner, "receipt", "Забрать чек", new(3.606f,1.091f,3.00f), new(.18f,.21f,.09f), () =>
        {
            if (!_receipt.Visible || _paperFeed < 1f || _receiptSavePending || _tillState == TillState.Paying) return;
            if (_retrySaveOnReceipt)
            {
                _ = RetryReceiptSaveAsync();
                return;
            }
            CollectPrintedSlip();
            Hint("Чек у вас.");
        });
        _feedMotor = TillMotor(printer, "PaperFeed", new(0,.088f,0), true);
        _beltDrive = TillMotor(owner, "BeltDrive", new(2.42f,.83f,3.25f), false);
    }

    private void CollectPrintedSlip()
    {
        HideSlip();
        UiFoley.PlayWorld(this, _receipt.GlobalPosition, "paper_open");
        // Collecting a previous receipt must not erase the next order's total.
        if (_tillState == TillState.Shopping) ShowTillIdle();
    }

    private static AudioStreamPlayer3D TillMotor(Node3D owner, string name, Vector3 at, bool paper)
    {
        const int rate = 22050;
        int length = paper ? rate * 2 / 3 : rate * 3;
        var bytes = new byte[2*length];
        for (int i=0; i<length; i++)
        {
            double t = (double)i / rate;
            double wave = paper
                ? (.48 + .52 * Math.Sin(Math.Tau * 28 * t)) * (Math.Sin(Math.Tau*747*t) + .36*Math.Sin(Math.Tau*1481*t))
                    * Math.Min(1, (length-i)/550d)
                : Math.Sin(Math.Tau*102*t) * (.8 + .17*Math.Sin(Math.Tau*7*t)) + .31*Math.Sin(Math.Tau*199*t);
            var pcm = (short)(wave * 10300);
            bytes[2*i] = (byte)pcm;
            bytes[2*i+1] = (byte)(pcm >> 8);
        }
        var audio = new AudioStreamPlayer3D
        {
            Name = name, Position = at, Bus = AudioSettingsService.SfxBus, UnitSize = 1.5f,
            MaxDistance = 5, VolumeDb = paper ? -24 : -28,
            Stream = new AudioStreamWav { MixRate = rate, Data = bytes, Format = AudioStreamWav.FormatEnum.Format16Bits }
        };
        owner.AddChild(audio);
        return audio;
    }

    private void ShowTillIdle()
    {
        _customerItem.Text = "МИЛӘШ    •    КАССА 01";
        _customerTotal.Text = _bill.Text = "0 сум";
        _paymentStatus.Text = "МИЛӘШ";
        _cardLeds.Visible = false;
    }

    private static string TillLine(int id)
    {
        var name = MilashStock.Get(id).Name;
        return (name.Length > 14 ? name[..13] + "…" : name) + "   " + ItemPrice(id) + " сум";
    }

    private void PrintSlip(int[] ids, int total)
    {
        _printRows = ["МИЛӘШ № 001", "----------------------", .. ids.Select(TillLine),
            "----------------------", $"БАРЛЫГЫ    {total} сум", "ТҮЛӘНДЕ", "РӘХМӘТ!"];
        _printed = 0;
        _paperFeed = 0;
        _receiptText.Text = "";
        _receiptCode.Visible = false;
        _receipt.Visible = true;
        FeedSlip(.001f);
        if (DisplayServer.GetName() != "headless") _feedMotor.Play();
    }

    private void FeedSlip(float dt)
    {
        _paperFeed = Mathf.Min(1, _paperFeed + 1.5f * dt);
        float length = (.041f + .0106f * _printRows.Length) * _paperFeed;
        _paper.Scale = new(1, length / .18f, 1);
        _paper.Position = Vector3.Up * (.5f * length);
        _receiptText.Position = new(0, length - .004f, -.0012f);
        int lines = Mathf.Clamp(Mathf.FloorToInt((length - .004f) / .0106f), 0, _printRows.Length);
        if (_printed != lines)
        {
            _printed = lines;
            _receiptText.Text = string.Join("\n", _printRows, 0, lines);
        }
        if (_paperFeed >= 1)
        {
            _receiptCode.Visible = true;
            _receiptRay.SetPresentationEnabled(_tillState != TillState.Paying);
        }
    }

    private void TickTillDevices(float dt)
    {
        if (_receipt.Visible && _paperFeed < 1) FeedSlip(dt);
        if (_cardTime <= 0) return;
        _cardTime = Mathf.Max(0, _cardTime - dt);
        float lift = 1 - Mathf.Clamp(Mathf.Min(_cardTime, .71f - _cardTime) / .22f, 0, 1);
        _card.Position = new(.025f + .067f*lift,.048f - .098f*lift,-.048f - .108f*lift);
        _card.RotationDegrees = new(4*lift, 0, -9 - 18*lift);
        _card.Visible = _cardTime > 0;
    }
}
