using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private const string ArrivalTimetableDocument = "urman.chapter1:document/arrival-stop-timetable";
    private Label3D? _arrivalTimetable;

    private void BuildArrivalBusStop()
    {
        var arrival = GetNode<Node3D>("Act1CoreWorldGreybox/Arrival");
        var stop = new Node3D { Name = "ArrivalBusStop",
            Position = new(3.70f, AgentBAct1HeightField.CollisionGround(3.70f, 6.35f), 6.35f) };
        arrival.AddChild(stop);
        stop.SetMeta("settlementPoiId", "POI-ARRIVAL-STOP");
        stop.SetMeta("sourceKey", "act1/arrival/bus-stop");
        stop.SetMeta("presentationRole", "ordinary rural stop beside the existing arrival bench");
        stop.SetMeta("documentId", ArrivalTimetableDocument);
        var galvanizedPost = FacilitySolid(stop, "GalvanizedPost", new(.085f, 2.76f, .085f),
            new(0, 1.38f, -.055f), "79837f", "metal");
        const string galvanizedBaseColorPath =
            "res://assets/textures/realism_20260929/galvanized_zinc_source_v1_basecolor.png";
        if (!PainterlyMaterialLibrary.SuppressTextureLoadsForHeadlessTests
            && ResourceLoader.Exists(galvanizedBaseColorPath)
            && ResourceLoader.Load<Texture2D>(galvanizedBaseColorPath) is { } galvanizedBaseColor
            && PainterlyMaterialLibrary.ForColor("79837f", "zinc_sheet") is ShaderMaterial zincSource)
        {
            // This named post is authored as galvanized; keep its finish scoped to
            // this instance, and project the existing half-metre zinc tile in mesh
            // space so the low exposed section reads as one physical sheet finish.
            var zincMaterial = (ShaderMaterial)zincSource.Duplicate();
            zincMaterial.ResourceName = "ArrivalStop_GalvanizedPost_M01";
            zincMaterial.SetShaderParameter("albedo_texture", galvanizedBaseColor);
            zincMaterial.SetShaderParameter("has_albedo_texture", true);
            zincMaterial.SetShaderParameter("texture_scale", new Vector2(2f, 2f));
            zincMaterial.SetShaderParameter("local_floor_texture", true);
            zincMaterial.SetShaderParameter("authored_uv_texture", false);
            // The quiet source tile carries only faint dull oxidation; do not add
            // the generic zinc-sheet wear mask or its bottom-wear gradient here.
            zincMaterial.SetShaderParameter("has_wear_mask", false);
            zincMaterial.SetShaderParameter("wear_bottom_gain", 0f);
            galvanizedPost.MaterialOverride = zincMaterial;
        }
        AddVisualBox(stop, "PostCap", new(.10f, .025f, .10f), new(0, 2.775f, -.055f), "b0b5ae", "metal");
        FacilitySolid(stop, "BusSign", new(.56f, .68f, .035f), new(0, 2.42f, .012f), "294d72", "metal");
        AddVisualBox(stop, "WhiteSignField", new(.44f, .53f, .009f), new(0, 2.43f, .035f), "e1e0cb", "metal");
        AddVisualBox(stop, "BusSilhouette", new(.29f, .19f, .006f), new(0, 2.43f, .042f), "263b44", "metal");
        for (var window = 0; window < 3; window++)
            AddVisualBox(stop, "BusWindow" + window, new(.063f, .073f, .006f), new(-.09f + window * .09f, 2.46f, .048f), "dedeca", "metal");
        foreach (var x in new[] { -.09f, .09f })
        {
            var wheel = DiscoveryCylinder(stop, "BusWheel" + x, .036f, .036f, .007f, new(x, 2.315f, .045f), "263b44");
            wheel.RotationDegrees = new(90, 0, 0);
        }
        FacilitySolid(stop, "SettlementNameBoard", new(1.48f, .245f, .035f), new(0, 1.94f, .012f), "31534d", "metal");
        stop.AddChild(new Label3D { Name = "SettlementName", Text = SettlementRegistry.VillageName,
            Position = new(0, 1.94f, .034f), FontSize = 46, PixelSize = .0027f,
            OutlineSize = 0, Shaded = true, DoubleSided = false, Modulate = Color.FromHtml("eae4d2") });
        FacilitySolid(stop, "TimetableCase", new(.76f, 1.09f, .058f), new(0, 1.235f, .012f), "666c62", "metal");
        AddVisualBox(stop, "TimetablePaper", new(.69f, 1.02f, .012f), new(0, 1.235f, .047f), "d8cfb4", "paper");
        _arrivalTimetable = new Label3D { Name = "PrintedTimetable", Position = new(0, 1.235f, .056f),
            FontSize = 25, PixelSize = .00093f, Width = 680, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            OutlineSize = 0, Shaded = true, DoubleSided = false, Modulate = Color.FromHtml("353e38") };
        stop.AddChild(_arrivalTimetable);
        foreach (var x in new[] { -.313f, .313f }) foreach (var y in new[] { .78f, 1.69f })
            AddVisualBox(stop, "PaperPin" + x + "_" + y, new(.019f, .019f, .014f), new(x, y, .061f), "6c786e", "metal");
        if (VillageSeason.Winter)
            AddSettledPowder(stop, "CaseSnowLip", new(0, 1.78f, .016f), new(.78f, .035f, .088f), 1.4f);
        var target = FacilityTarget("ArrivalStopTimetable", "urman.chapter1:interaction/arrival-stop-timetable",
            "Прочитать расписание и объявления", stop, new(0, 1.235f, .075f), new(.72f, 1.02f, .025f));
        target.DocumentId = ArrivalTimetableDocument;
        if (VillageSeason.Winter) DressArrivalShelter(stop);
    }

    // Rounded lip over a narrow support. Densely sample both ends, where
    // the powder turns under, and close the underside above the slat gaps.
    internal static void AddSettledPowder(Node3D owner, string name, Vector3 contact, Vector3 size, float phase)
    {
        const int columns = 22, rows = 10;
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i <= columns; i++)
        for (int j = 0; j <= rows; j++)
        {
            float x = -Mathf.Cos(Mathf.Pi * i / columns);
            float z = -Mathf.Cos(Mathf.Pi * j / rows);
            float end = Mathf.SmoothStep(.84f, 1f, Mathf.Abs(x));
            float rim = Mathf.SmoothStep(.55f, 1f, Mathf.Abs(z));
            float crown = Mathf.Sqrt(Mathf.Max(0f, (1f - end) * (1f - rim)));
            float depth = .79f + .11f * Mathf.Sin(6f*x + 1.7f*z + phase)
                + .06f * Mathf.Cos(14f*x - 3f*z) + .04f * z;
            float px = x * size.X * .5f;
            float pz = z * size.Z * .5f * (1f - .19f * end + .025f * Mathf.Sin(x * 17f + phase));
            tool.SetUV(new(px, pz));
            tool.AddVertex(new(px, size.Y * crown * depth - .003f, pz));
        }
        // Separate vertices keep the downward normals off the visible rim.
        const int baseIndex = (columns + 1) * (rows + 1);
        for (int i = 0; i <= columns; i++)
        {
            float x = -Mathf.Cos(Mathf.Pi * i / columns);
            float end = Mathf.SmoothStep(.84f, 1f, Mathf.Abs(x));
            float px = x * size.X * .5f;
            float depth = size.Z * .5f * (1f - .19f * end + .025f * Mathf.Sin(x * 17f + phase));
            for (int side = -1; side <= 1; side += 2)
            {
                tool.SetUV(new(px, side * depth));
                tool.AddVertex(new(px, -.003f, side * depth));
            }
        }
        void Face(int a, int b, int c)
        {
            tool.AddIndex(a);
            tool.AddIndex(b);
            tool.AddIndex(c);
        }
        for (int i = 0; i < columns; i++)
        {
            var start = i * (rows + 1);
            for (int j = 0; j < rows; j++)
            {
                var a = start + j;
                var b = a + rows + 1;
                Face(a, b, b + 1);
                Face(a, b + 1, a + 1);
            }
            var bottom = baseIndex + i * 2;
            Face(bottom, bottom + 1, bottom + 3);
            Face(bottom, bottom + 3, bottom + 2);
        }
        tool.GenerateNormals();
        var cap = new MeshInstance3D
        {
            Name = name, Position = contact, Mesh = tool.Commit(),
            MaterialOverride = PainterlyMaterialLibrary.ForColor("eef2f6", "snow_ground")
        };
        cap.SetMeta("visualOnly", true);
        owner.AddChild(cap);
    }

    // Sleeve the shelter over the steel back uprights of village_bench.glb.
    // Reproduce SlattedBench's fitting and half-turn, not the seat footprint.
    // No posts through the slats, new ground contacts or changes to the lane.
    private static void DressArrivalShelter(Node3D stop)
    {
        var frame = new Node3D { Name = "ShelterFabrication" };
        stop.AddChild(frame);
        var enamel = RuralPropMaterials.Surface("steel","285457");
        var trim = RuralPropMaterials.Surface("metal","baad88");
        var frost = new StandardMaterial3D { AlbedoColor=new("ebf2ff"), Roughness=.85f };
        var roof = (StandardMaterial3D)enamel.Duplicate();
        roof.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        const float left=.34f, right=2.27f;
        const int sections=16;
        const float center=4.9f-3.70f, spacing=.77f*1.8f/1.9f;
        const float near=center-spacing, far=center+spacing;
        const float postZ=6.1f-6.35f+(.311f+.05f)*.42f/.48f;
        float socketY=AgentBAct1HeightField.CollisionGround(4.9f,6.1f)-stop.Position.Y+.87f*.53f/.46f;
        static Vector3 Arch(float x,float t) => new(x,2.38f+.25f*Mathf.Sin(Mathf.Pi*t),.16f-1.42f*t);
        void Rail(string name, Vector3 a, Vector3 b, float radius, Material paint)
            => RuralPropGeometry.Tube(frame,name,a,b,radius,paint,8);
        foreach (float x in new[] {near,far})
        {
            // Offset above the sleeves to keep the village name visible.
            Rail("TubularPost",new(x,socketY,postZ),new(x,1.36f,postZ),.031f,enamel);
            Rail("Offset",new(x,1.35f,postZ),new(x,1.66f,-.09f),.031f,enamel);
            Rail("UpperPost",new(x,1.65f,-.09f),new(x,2.43f,-.09f),.031f,enamel);
            Rail("Sleeve",new(x,socketY-.062f,postZ),new(x,socketY+.085f,postZ),.038f,trim);
            Rail("Bracket",new(x,1.99f,-.09f),new(x,2.43f,-.76f),.021f,enamel);
            Rail("Tie",new(x,2.43f,postZ),new(x,2.43f,-1.16f),.021f,enamel);
            Rail("Collar",new(x,1.96f,-.09f),new(x,2.03f,-.09f),.044f,trim);
        }
        foreach (float x in new[] {left,near,far,right})
        for (int j=0;j<sections;j++)
            Rail("Hoop",Arch(x,j/(float)sections),Arch(x,(j+1f)/sections),.022f,enamel);
        foreach (float t in new[] {0f,1f})
            Rail("RolledLip",Arch(left,t),Arch(right,t),.029f,trim);

        // One bent painted sheet, then a soft drift tapering into the
        // rolled lip at the edges. Both use the same arch as the ribs.
        foreach (bool snow in new[] {false,true})
        {
            using var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            Vector3 Point(int i,int j)
            {
                float u=i/24f, t=j/(float)sections;
                float edge=Math.Min(Math.Min(u,1-u),Math.Min(t,1-t));
                var p=Arch(Mathf.Lerp(left,right,u),t);
                if (!snow) return p;
                float soft = Mathf.SmoothStep(0,.15f,edge);
                p.Y+=.006f+soft*(.099f+.024f*Mathf.Sin(u*10+t*4)+.011f*Mathf.Sin(t*19-u*17));
                return p;
            }
            void Vertex(Vector3 p)
            {
                tool.SetUV(new(p.X,p.Z));
                tool.AddVertex(p);
            }
            for (int i=0;i<24;i++)
            for (int j=0;j<sections;j++)
            {
                var a=Point(i,j); var b=Point(i+1,j);
                var c=Point(i+1,j+1); var d=Point(i,j+1);
                Vertex(a); Vertex(d); Vertex(c);
                Vertex(a); Vertex(c); Vertex(b);
            }
            tool.Index();
            tool.GenerateNormals();
            if (!snow) tool.GenerateTangents();
            RuralPropGeometry.Part(frame,snow?"WindCrust":"BentSheet",tool.Commit(),Vector3.Zero,snow?frost:roof);
        }
        // Suspend the same 36-part enamel lantern used at the tea tables.
        // Bail is 332 mm above the foot in summer_lantern.forma.
        var hook = new Vector3(center,2.43f,-.32f);
        Rail("LampRail",new(near,2.43f,hook.Z),new(far,2.43f,hook.Z),.018f,enamel);
        Rail("LampHanger",hook,hook-Vector3.Up*.16f,.006f,trim);
        stop.AddChild(new MeshInstance3D { Name="ArrivalAwning", Mesh=BakeTeaModel(frame), VisibilityRangeEnd=69 });
        const string model = "res://assets/generated/summer_lantern.glb";
        if (!ResourceLoader.Exists(model) || ResourceLoader.Load<PackedScene>(model) is not { } scene) return;
        var lamp=scene.Instantiate<Node3D>();
        stop.AddChild(lamp);
        lamp.GetNode<MeshInstance3D>("Flame").MaterialOverride=new StandardMaterial3D
        { AlbedoColor=new("ffe5a7"),EmissionEnabled=true,Emission=new("ffae4e"),EmissionEnergyMultiplier=3.1f };
        lamp.GetNode<MeshInstance3D>("Globe").MaterialOverride=
            new ShaderMaterial { Shader=new Shader { Code=TeaGlassShader } };
        var bottom=hook-Vector3.Up*(.16f+.332f);
        stop.AddChild(new MeshInstance3D { Name="WaitingLantern", Mesh=BakeTeaModel(lamp), Position=bottom,
            VisibilityRangeEnd=42, CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
        stop.AddChild(new OmniLight3D { Name="TimetableGlow", Position=bottom+Vector3.Up*.11f,
            LightColor=new("ffb866"),LightEnergy=1.86f,OmniRange=3.65f,OmniAttenuation=1.12f,
            ShadowEnabled=false,DistanceFadeEnabled=true,DistanceFadeBegin=17,DistanceFadeLength=10 });
    }

    private void FinalizeArrivalBusStop()
    {
        if (_arrivalTimetable is null || _runtimeBridge is null) return;
        var source = _runtimeBridge.RequireDocument(ArrivalTimetableDocument).BodyMarkdown;
        var plain = source.Replace("**", string.Empty, StringComparison.Ordinal)
            .Replace("#", string.Empty, StringComparison.Ordinal).Trim();
        _arrivalTimetable.Text = plain;
        _arrivalTimetable.SetMeta("contentOwner", ArrivalTimetableDocument);
        LayoutStopPrint(_arrivalTimetable, plain);
    }

    // Keep the readable street sheet and the full interaction on the same
    // document. If an edition changes format, retain its plain transcription.
    private static void LayoutStopPrint(Label3D paper, string plain)
    {
        var lines = plain.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        paper.Position = new(0, 1.235f, .056f);
        paper.PixelSize = .00093f;
        paper.Width = 680;
        foreach (var child in paper.GetChildren())
            if (child is Label3D oldLine) oldLine.Visible = false;
        if (lines.Length < 7 || lines[1].Length > 40 || plain.Length > 900) return;
        var rows = new (string Direction, string Times)[2];
        for (int i = 0; i < rows.Length; i++)
        {
            var line = lines[2 + i];
            var split = line.IndexOf(": ", StringComparison.Ordinal);
            if (split is <= 0 or > 31) return;
            var times = line[(split + 2)..].TrimEnd('.');
            var clocks = times.Split('·', StringSplitOptions.TrimEntries);
            if (clocks.Length != 3 || !Array.TrueForAll(clocks, clock =>
                System.TimeOnly.TryParseExact(clock, "HH:mm", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out _))) return;
            rows[i] = (line[..split], string.Join(" · ", clocks));
        }

        // The centre of the printed sheet is the origin. All sizes are
        // relative to the 69 x 102 cm case and its four corner pins.
        // Keep the entire signed-off notice in the lower half, including
        // the snow clearance and chimney notices. Enlarge departures above.
        const float noticeOffset = -.247f;
        paper.Position += Vector3.Up * noticeOffset;
        paper.PixelSize = .00055f;
        paper.Width = 1140;
        void Print(string id, string text, float y, int size, string ink)
        {
            var label = paper.GetNodeOrNull<Label3D>(id);
            if (label is null)
            {
                label = new Label3D { Name = id, Position = new(0, y - noticeOffset, 0),
                    FontSize = size, PixelSize = .00093f, Width = 680,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart, OutlineSize = 0,
                    Shaded = true, DoubleSided = false, Modulate = Color.FromHtml(ink),
                    VisibilityRangeEnd = 16f };
                paper.AddChild(label);
            }
            label.Text = text;
            label.Visible = true;
        }
        Print("Heading", lines[1], .42f, 32, "2c5048");
        for (int i = 0; i < rows.Length; i++)
        {
            Print("Direction" + i, rows[i].Direction, .334f - i * .183f, 34, "3b453e");
            Print("Service" + i, rows[i].Times, .257f - i * .183f, 58, i == 0 ? "204a45" : "813c28");
        }
    }
}
