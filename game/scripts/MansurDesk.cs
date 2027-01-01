using Godot;

namespace Urman.Godot;

/// <summary>Furniture dressing in house coordinates. Install after the album,
/// photograph and printer have reserved their patches. No new physics owners.</summary>
internal static class MansurDesk
{
    private const float Cloth = .894f, Tray = .960f;
    private const string Cream = "f1e4c5", Ink = "263030", Brass = "c79954", Teal = "286566";

    internal static void Install(Node3D zone)
    {
        if (zone.HasNode("MansurJoinery")) return;
        var kit = zone.GetNode<Node3D>("GeneratedHouseInteriorAct1");
        MeshInstance3D Furniture(string name) =>
            (MeshInstance3D)kit.FindChild("HouseInterior_"+name+"_LOD0", true, false);

        Joinery(zone);
        Lamp(zone);
        Papers(zone);
        Tea(zone, Furniture);
    }

    private static void Joinery(Node3D zone)
    {
        var joinery = new Node3D { Name = "MansurJoinery" };
        zone.AddChild(joinery);
        var oak = RuralPropMaterials.Surface("wood","b18a69");
        var walnut = RuralPropMaterials.Surface("wood","825b43");
        void Wood(string name, Vector3 size, Vector3 at, Material material) =>
            RuralPropGeometry.Part(joinery,name,RuralPropGeometry.ChamferBox(size,.004f),at,material);
        // Keep the knee space open. These shallow drawers fit inside the two
        // original end frames, behind the cloth's 24 cm overhang.
        var metal = new Parts();
        foreach (var side in new[]{-1,1})
        {
            float x = side*1.015f;
            Wood("DrawerCarcass"+side,new(.48f,.27f,.52f),new(x,.615f,-2.36f),walnut);
            Wood("DrawerFace"+side,new(.468f,.15f,.025f),new(x,.565f,-2.0875f),oak);
            foreach (var sign in new[]{-1,1})
                metal.Box(new(x+.065f*sign,.565f,-2.06f),new(.025f,.034f,.036f),Brass,.004f);
            metal.Box(new(x,.565f,-2.037f),new(.164f,.018f,.018f),"8e6239",.007f);
            Wood("HutchBead"+side,new(.032f,.979f,.038f),new(side*1.344f,1.45f,-3.313f),oak);
        }
        Wood("ShelfLip",new(2.96f,.042f,.035f),new(0,1.978f,-2.876f),oak);
        Wood("ShelfLowerEdge",new(2.96f,.018f,.027f),new(0,1.945f,-2.88f),walnut);
        // The backboard is flat veneer. Shallow panel moulding sits behind
        // the monitor and leaves the kettle and lamp clear of the shelf.
        foreach (var x in new[]{-.78f,.56f})
            Wood("PanelStile"+(x<0?"L":"R"),new(.046f,.978f,.024f),new(x,1.45f,-3.32f),walnut);
        Wood("PanelBase",new(2.67f,.06f,.025f),new(0,.93f,-3.319f),oak);
        Wood("PanelCrown",new(2.67f,.062f,.025f),new(0,1.907f,-3.319f),oak);
        // Second-hand hardbacks above the desk, with paper blocks and
        // rounded spines. No invented titles or pseudo-script.
        string[] cloth = ["395245","8b503b","a08b60","344654","604136","94744d"];
        float left = -.589f;
        for(int i=0;i<17;i++)
        {
            float w = .032f+.007f*(i*11%5);
            float h = .175f+.009f*(i*3%6);
            float z = -3.015f-.009f*(i*7%5);
            float cx = left+w/2;
            metal.Box(new(cx,2.08f+h/2,z-.07f),new(w-.003f,h,.149f),cloth[i%cloth.Length],.003f);
            metal.Box(new(cx,2.08f+h/2,z+.006f),new(w-.002f,h,.018f),cloth[i%cloth.Length],.006f);
            metal.Box(new(cx,2.08f+h,z-.075f),new(w-.011f,.001f,.131f),"cfb791");
            foreach (float y in new[]{2.1f,2.08f+h-.031f})
                metal.Box(new(cx,y,z+.0155f),new(w-.013f,.003f,.001f),Brass);
            left+=w;
        }
        metal.Add(joinery,"BrassPullsAndVolumes",.49f);
    }

    private static void Lamp(Node3D zone)
    {
        var anchor = new Vector3(-1.28f,Cloth,-2.99f);
        var foot = new Parts();
        foot.Turn(anchor,Ink,(0,0),(.116f,0),(.116f,.009f),(.112f,.013f),(0,.013f));
        foot.Turn(anchor,Teal,(.113f,.009f),(.114f,.021f),(.105f,.031f),(.073f,.041f),(.046f,.048f),(0,.048f));
        foot.Turn(anchor,Brass,(.111f,.023f),(.112f,.025f),(.107f,.029f));
        foot.Box(anchor+new Vector3(.052f,.041f,.058f),new(.026f,.017f,.034f),Ink,.004f);
        foot.Replace(zone,zone.GetNode<MeshInstance3D>("LampBase"),.33f);
        var stem = new Parts();
        stem.Turn(anchor,Brass,(.042f,.043f),(.042f,.058f),(.026f,.064f),(.017f,.085f),
            (.013f,.11f),(.013f,.563f),(.023f,.57f),(.024f,.594f),(0,.594f));
        stem.Turn(anchor,Teal,(.018f,.084f),(.022f,.096f),(.023f,.166f),(.017f,.22f),(.015f,.227f));
        stem.Turn(anchor,Ink,(.022f,.59f),(.028f,.603f),(.028f,.651f),(0,.651f));
        stem.Replace(zone,zone.GetNode<MeshInstance3D>("LampStem"),.32f);
        var shade = new Parts();
        shade.Turn(anchor,"245449",(.21f,.591f),(.208f,.617f),(.17f,.724f),(.146f,.756f),
            (.105f,.783f),(.055f,.796f),(.024f,.8f),(0,.8f));
        shade.Turn(anchor,"f3ce88",(0,.791f),(.1f,.775f),(.14f,.747f),(.162f,.719f),(.204f,.593f));
        shade.Turn(anchor,Brass,(.203f,.594f),(.203f,.585f),(.21f,.584f),(.213f,.589f),(.211f,.597f),(.207f,.6f));
        shade.Turn(anchor,Brass,(.034f,.797f),(.034f,.805f),(.02f,.808f),(.017f,.823f),(0,.823f));
        shade.Turn(anchor,"fff2b0",(.022f,.646f),(.043f,.683f),(.044f,.715f),(.033f,.735f),(0,.746f));
        shade.Replace(zone,zone.GetNode<MeshInstance3D>("LampShade"),.29f);
    }

    private static void Papers(Node3D zone)
    {
        // Both existing paper meshes remain the support, with a red margin
        // and a set of folded reading glasses on the open accounting page.
        var top = zone.GetNode<MeshInstance3D>("DocumentTopPage");
        top.RotationDegrees = new(0,-4,0);
        top.Position = new(-1.025f,.9365f,-2.30f);
        top.MaterialOverride = new StandardMaterial3D { AlbedoColor = new("e3d3a6"), Roughness=.85f };
        var mark = zone.GetNode<StaticBody3D>("DocumentRedMark");
        mark.Transform = top.Transform * new Transform3D(Basis.Identity,new(-.106f,.0047f,0));
        mark.GetChild<MeshInstance3D>(0).Mesh = RuralPropGeometry.Box(new(.002f,.0006f,.37f));
        var page = new Parts();
        for(int i=0;i<24;i++)
            page.Box(new(0,.0045f,-.176f+i*.015f),new(.268f,.0003f,.0008f),"7d9389");
        foreach(float x in new[]{.05f,.093f})
            page.Box(new(x,.0046f,0),new(.0007f,.0004f,.368f),"7d9389");
        var edges = new Parts();
        for(int i=0;i<6;i++)
            edges.Box(new(0,.013f-i*.005f,.23f),new(.35f,.001f,.001f),"967d5c");
        edges.Add(zone.GetNode<Node3D>("DocumentStack"),"LooseSheets",.86f);
        // Folded wire frame rests on both temples. A slim pen lies beside it.
        for(int side=-1;side<=1;side+=2)
        {
            var c = new Vector3(.033f*side,.012f,.056f);
            var rim = Enumerable.Range(0,25).Select(i=> c + new Vector3(.027f*Mathf.Cos(i*Mathf.Tau/24),0,
                .019f*Mathf.Sin(i*Mathf.Tau/24))).ToArray();
            page.Wire("5c4436",.0018f,rim);
            page.Wire("644834",.0017f,c+new Vector3(.027f*side,0,0),c+new Vector3(.032f*side,-.005f,0),
                c+new Vector3(-.06f*side,-.005f,.007f*side),c+new Vector3(-.086f*side,-.006f,.014f*side));
        }
        page.Wire(Brass,.0016f,new(-.007f,.012f,.056f),new(0,.015f,.055f),new(.007f,.012f,.056f));
        page.Wire("233e64",.005f,new(.116f,.009f,-.137f),new(.116f,.009f,.013f));
        page.Wire(Brass,.0056f,new(.116f,.009f,-.09f),new(.116f,.009f,-.094f));
        page.Wire(Brass,.0012f,new(.116f,.014f,-.132f),new(.116f,.015f,-.101f));
        page.Add(top,"RuledPaperAndGlasses",.43f);
    }

    private static void Tea(Node3D zone, Func<string,MeshInstance3D> furniture)
    {
        // ShopUses binds to this mesh's front-left corner and top. Keep its
        // origin, minimum X, maximum Z and support height. The skirt bridges
        // the former gap under the tray and the right edge ends on the cloth.
        var tray = new Parts();
        tray.Box(new(1.055f,.935f,-2.62f),new(1.07f,.05f,.68f),"67432b",.012f);
        foreach (float x in new[]{.58f,1.53f})
            tray.Box(new(x,.902f,-2.62f),new(.038f,.016f,.563f),"472f22",.005f);
        var trayBase = furniture("TableTray");
        tray.Replace(zone,trayBase,.58f);
        // Keep the raised lip out of the support bounds used by ShopUses.
        // White vertices mark the brass in this one batch of edge fittings.
        var rim = new Parts();
        foreach (float z in new[]{-2.95f,-2.29f})
        {
            rim.Box(new(1.055f,.969f,z),new(1.065f,.026f,.017f),"9e653c",.004f);
            rim.Box(new(1.055f,.977f,z+.009f),new(1.04f,.002f,.002f),"ffffff");
        }
        foreach(float x in new[]{.53f,1.58f})
        {
            rim.Box(new(x,.969f,-2.62f),new(.017f,.026f,.644f),"9e653c",.004f);
            rim.Wire("ffffff",.005f,new(x,.98f,-2.701f),new(x,1.017f,-2.696f),new(x,1.025f,-2.685f),
                new(x,1.025f,-2.555f),new(x,1.017f,-2.544f),new(x,.98f,-2.539f));
        }

        // Two separate named meshes keep the kettle's established LOD pair.
        var k = new Vector3(1.038f,Tray,-2.687f);
        var kettle = new Parts();
        kettle.Turn(k,Ink,(0,0),(.099f,0),(.106f,.009f),(.106f,.017f));
        kettle.Turn(k,"5e968d",(.102f,.011f),(.115f,.019f),(.122f,.046f),(.125f,.096f),
            (.124f,.12f),(.117f,.154f),(.101f,.191f),(.083f,.213f),(.071f,.220f),
            (.067f,.226f),(.067f,.238f),(0,.238f));
        kettle.Turn(k,Cream,(.125f,.086f),(.126f,.09f),(.126f,.098f),(.125f,.101f));
        kettle.Turn(k,Ink,(.067f,.226f),(.072f,.229f),(.072f,.238f),(.064f,.24f));
        kettle.Wire(Ink,.014f,k+new Vector3(-.097f,.056f,0),k+new Vector3(-.157f,.062f,0),
            k+new Vector3(-.174f,.070f,0),k+new Vector3(-.182f,.087f,0),k+new Vector3(-.19f,.164f,0),
            k+new Vector3(-.187f,.184f,0),k+new Vector3(-.177f,.199f,0),
            k+new Vector3(-.157f,.207f,0),k+new Vector3(-.08f,.201f,0));
        const string steel = "a8aaa0";
        kettle.Wire(steel,.017f,k+new Vector3(-.119f,.058f,0),k+new Vector3(-.134f,.060f,0));
        kettle.Wire(steel,.017f,k+new Vector3(-.089f,.202f,0),k+new Vector3(-.111f,.2035f,0));
        // The capped sweep ends below the mouth. Turn the rolled lip back
        // into the spout so the tea-dark interior has actual depth.
        var mouth = k + new Vector3(.202f,.19f,0);
        kettle.Wire("5e968d",.025f,k+new Vector3(.087f,.055f,0),k+new Vector3(.143f,.09f,0),
            k+new Vector3(.165f,.122f,0),k+new Vector3(.19f,.153f,0),k+new Vector3(.202f,.175f,0),mouth);
        kettle.Turn(mouth,"5e968d",(.024f,-.004f),(.025f,.001f),(.024f,.015f),(.025f,.019f));
        kettle.Turn(mouth,Ink,(.024f,.015f),(.027f,.018f),(.027f,.022f),(.024f,.025f),(.019f,.024f),(.018f,.021f));
        kettle.Turn(mouth,"172421",(.018f,.021f),(.017f,.004f),(0,.003f));
        kettle.Replace(zone,furniture("TableKettle"),.25f);
        var lid = new Parts();
        lid.Turn(k,"6fa59e",(0,.239f),(.074f,.239f),(.074f,.246f),(.069f,.249f),
            (.064f,.254f),(.052f,.259f),(.036f,.262f),(0,.265f));
        lid.Turn(k,steel,(.073f,.239f),(.076f,.239f),(.077f,.242f),(.076f,.245f),(.073f,.246f));
        lid.Turn(k,steel,(.021f,.263f),(.020f,.266f),(.013f,.268f),(.011f,.268f));
        lid.Turn(k,Ink,(.013f,.26f),(.012f,.272f),(.023f,.276f),(.024f,.284f),(.021f,.29f),(0,.292f));
        lid.Replace(zone,furniture("TableKettleLid"),.27f);

        var bowl = new Parts();
        var service = new Parts();
        var fruit = new Vector3(1.384f,Tray,-2.745f);
        bowl.Turn(fruit,Cream,(0,0),(.066f,0),(.068f,.011f),(.105f,.034f),(.131f,.065f),
            (.14f,.094f),(.134f,.099f),(.119f,.065f),(.082f,.03f),(0,.018f));
        bowl.Turn(fruit,Teal,(.135f,.075f),(.14f,.088f),(.141f,.092f));
        bowl.Replace(zone,furniture("TableBowl"),.34f);
        foreach(var (x,y,z,skin) in new[]{
            (-.042f,.025f,-.04f,"cb7031"),(.044f,.025f,-.037f,"a23822"),
            (-.041f,.025f,.045f,"ac4024"),(.046f,.026f,.047f,"adad42"),(.003f,.084f,0f,"be4129")})
        {
            var c = fruit + new Vector3(x,y,z);
            service.Turn(c,skin,(0,.004f),(.02f,0),(.032f,.009f),(.04f,.035f),(.039f,.055f),(.025f,.072f),(.013f,.072f),(0,.066f));
            service.Wire("5b402a",.0022f,c+new Vector3(0,.064f,0),c+new Vector3(.007f,.085f,.003f));
        }

        var place = new Vector3(1.246f,Tray,-2.423f);
        DressTray(zone,trayBase,rim.Add(zone,"TrayEdging",.36f),k,fruit,place);
        service.Turn(place,Cream,(0,0),(.045f,0),(.05f,.005f),(.085f,.015f),(.085f,.02f),(.048f,.01f),(0,.01f));
        Cup(service,place+Vector3.Up*.01f);
        const float teaLevel = .086f;
        service.Turn(place,"6d361b",(0,.084f),(.047f,.084f),(.047f,teaLevel),(0,teaLevel));
        service.Add(zone,"TeaService",.36f);
        ArrivalSteam(zone, place + Vector3.Up * teaLevel);

        var left = new Parts();
        Cup(left,new(-1.34f,Cloth,-2.62f));
        left.Replace(zone,zone.GetNode<MeshInstance3D>("TeaCup"),.31f);
        var surface = zone.GetNode<MeshInstance3D>("TeaSurface");
        surface.Mesh = new CylinderMesh { TopRadius=.047f, BottomRadius=.047f, Height=.003f, RadialSegments=32 };
        surface.Position = new(-1.34f,Cloth+.074f,-2.62f);
    }

    private static void DressTray(Node3D zone, MeshInstance3D tray, MeshInstance3D edge,
        Vector3 kettle, Vector3 bowl, Vector3 saucer)
    {
        var shader = new Shader { Code = """
            shader_type spatial;
            uniform sampler2D oak : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
            uniform mat4 to_room;
            uniform vec3 kettle;
            uniform vec3 bowl;
            uniform vec3 saucer;
            uniform float raised;
            varying vec3 p;
            void vertex() { p = (to_room * vec4(VERTEX, 1.0)).xyz; }
            void fragment() {
                vec3 stock = p - vec3(1.055, .960, -2.62);
                vec2 clearance = vec2(.535, .34) - abs(stock.xz);
                // Run the two short rails with the grain, not across it.
                vec2 uv = mix(stock.xz, stock.zx, raised * step(clearance.x, clearance.y));
                uv.y += stock.y * 1.36;
                vec3 oak_color = texture(oak, uv * vec2(.91, 1.55) + vec2(.27, .38)).rgb;
                float fibre = clamp((oak_color.r - .12) * 4.0, -.32, .35);
                float lip = min(clearance.x, clearance.y);
                float foot = length(p.xz - kettle.xz) - .099;
                float gap = min(foot, min(length(p.xz - bowl.xz) - .066, length(p.xz - saucer.xz) - .045));
                float contact = 1.0 - smoothstep(-.003, .037, min(gap, lip - .017));
                float hot = 1.0 - smoothstep(.003, .013, abs(foot - .009 + fibre * .012));
                float deck = (1.0 - raised) * smoothstep(-.009, -.002, stock.y);
                vec3 honey = oak_color * vec3(1.62, 1.56, 1.38) * (1.0 + .48 * raised);
                honey *= 1.0 - deck * (.49 * contact + hot * (.15 + fibre * .26));
                float brass = step(.9, COLOR.b);
                ALBEDO = mix(honey, vec3(.63, .37, .125) * (1.0 + .24 * fibre), brass);
                ROUGHNESS = mix(.46 + fibre * .24 + deck * hot * .12, .31 + .12 * fibre, brass);
                METALLIC = .82 * brass;
                SPECULAR = .32;
            }
            """ };
        var oak = RuralPropMaterials.Surface("wood").AlbedoTexture;
        foreach (var piece in new[] { tray, edge })
        {
            var finish = new ShaderMaterial { Shader = shader };
            finish.SetShaderParameter("oak", oak);
            finish.SetShaderParameter("raised", piece == edge ? 1f : 0f);
            finish.SetShaderParameter("to_room", zone.GlobalTransform.AffineInverse() * piece.GlobalTransform);
            finish.SetShaderParameter("kettle", kettle);
            finish.SetShaderParameter("bowl", bowl);
            finish.SetShaderParameter("saucer", saucer);
            piece.MaterialOverride = finish;
        }
    }

    private static void ArrivalSteam(Node3D zone, Vector3 surface)
    {
        if (zone.GetTree().GetFirstNodeInGroup("runtime_bridge") is not RuntimeBridge bridge
            || !bridge.IsPhotoWorldsCampaign) return;
        const float height = .225f;
        var steam = new MeshInstance3D
        {
            Name = "ArrivalTeaSteam", Visible = false, VisibilityRangeEnd = 5f,
            Position = surface + Vector3.Up * (height * .5f),
            Mesh = new QuadMesh { Size = new(.17f, height),
                Material = new ShaderMaterial { Shader = new Shader { Code = Act1ConnectedWorld.SamovarSteamShader } } },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        zone.AddChild(steam);
        // The photograph and cup are in the same close-up. Let the last wisp
        // dissipate as the album lands instead of cutting it on the handoff.
        Tween? cooling = null;
        void Refresh()
        {
            if (bridge.CurrentZoneId == "house_old_pc" && bridge.ActiveSceneId == "urman.fullgame:scene/pw-home"
                && bridge.CanShowFamilyBookOnTable)
            {
                cooling?.Kill();
                cooling = null;
                steam.Transparency = .14f;
                steam.Visible = true;
            }
            else if (steam.Visible && cooling is null)
            {
                cooling = steam.CreateTween();
                cooling.TweenProperty(steam, "transparency", 1f, 3.2);
                cooling.TweenCallback(Callable.From(() => { steam.Visible = false; cooling = null; }));
            }
        }
        bridge.RuntimeStateChanged += Refresh;
        steam.TreeExiting += () => bridge.RuntimeStateChanged -= Refresh;
        Refresh();
    }

    private static void Cup(Parts p, Vector3 c)
    {
        p.Turn(c,Cream,(0,0),(.033f,0),(.033f,.007f),(.042f,.014f),(.049f,.035f),(.052f,.082f),
            (.05f,.086f),(.047f,.084f),(.046f,.042f),(.039f,.019f),(0,.01f));
        p.Turn(c,Teal,(.052f,.066f),(.0526f,.074f));
        p.Turn(c,Brass,(.052f,.08f),(.0525f,.084f),(.049f,.0865f));
        p.Wire(Cream,.006f,c+new Vector3(.042f,.02f,0),c+new Vector3(.067f,.024f,0),
            c+new Vector3(.08f,.044f,0),c+new Vector3(.077f,.062f,0),c+new Vector3(.066f,.067f,0),c+new Vector3(.048f,.065f,0));
    }

    // One vertex-coloured mesh per material group or existing named part.
    // The sweep also handles folded wire and enamel bends without seams.
    private sealed class Parts
    {
        private readonly List<Vector3> _points = [];
        private readonly List<Vector3> _normals = [];
        private readonly List<Color> _colors = [];
        private readonly List<int> _indices = [];

        private void Vertex(Vector3 v,Vector3 n,Color c)
        {
            _points.Add(v); _normals.Add(n); _colors.Add(c);
        }

        internal void Box(Vector3 at, Vector3 size, string ink, float bevel=.0001f)
        {
            var mesh = RuralPropGeometry.ChamferBox(size,bevel);
            var arrays = mesh.SurfaceGetArrays(0);
            var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var color = new Color(ink);
            for (int i=0;i<points.Length;i++) { _indices.Add(_points.Count); Vertex(at+points[i],normals[i],color); }
        }

        internal void Turn(Vector3 c, string ink, params (float Radius,float Height)[] outline)
        {
            const int count=32;
            var color = new Color(ink);
            for(int j=0;j<outline.Length;j++)
            {
                var a = outline[Math.Max(0,j-1)];
                var b = outline[Math.Min(j+1,outline.Length-1)];
                int start = _points.Count;
                for(int i=0;i<count;i++)
                {
                    float angle = Mathf.Tau*i/count;
                    var radial = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                    var normal = radial*(b.Height-a.Height)-Vector3.Up*(b.Radius-a.Radius);
                    Vertex(c+radial*outline[j].Radius+Vector3.Up*outline[j].Height,normal.Normalized(),color);
                }
                if (j>0) Join(start,count);
            }
        }

        internal void Wire(string ink, float radius, params Vector3[] path)
        {
            const int count=10;
            var color = new Color(ink);
            var across = Vector3.Back;
            for(int j=0;j<path.Length;j++)
            {
                var tangent = path[Math.Max(0,j-1)].DirectionTo(path[Math.Min(j+1,path.Length-1)]);
                if(Mathf.Abs(across.Dot(tangent))>.97f) across=Vector3.Right;
                var forward = across.Cross(tangent).Normalized();
                across = tangent.Cross(forward);
                int start = _points.Count;
                for(int i=0;i<count;i++)
                {
                    float t = Mathf.Tau*i/count;
                    var n = across*Mathf.Cos(t)+forward*Mathf.Sin(t);
                    Vertex(path[j]+n*radius,n,color);
                }
                if(j>0) Join(start,count);
                if(j==0 || j==path.Length-1)
                {
                    for(int i=1;i<count-1;i++)
                    {
                        _indices.Add(start);
                        _indices.Add(start+i+(j==0?1:0));
                        _indices.Add(start+i+(j==0?0:1));
                    }
                }
            }
        }

        private void Join(int start,int count)
        {
            for(int i=0;i<count;i++)
            {
                int a = start+i, b = start+(i+1)%count;
                _indices.Add(a-count); _indices.Add(b); _indices.Add(a);
                _indices.Add(a-count); _indices.Add(b-count); _indices.Add(b);
            }
        }

        internal MeshInstance3D Add(Node3D parent,string name,float roughness)
        {
            var part = new MeshInstance3D { Name=name, VisibilityRangeEnd=16f, VisibilityRangeEndMargin=1f };
            parent.AddChild(part);
            Replace(parent,part,roughness);
            return part;
        }

        internal void Replace(Node3D parent, MeshInstance3D part,float roughness)
        {
            var inverse = part.GlobalTransform.AffineInverse()*parent.GlobalTransform;
            var normals = inverse.Basis.Inverse().Transposed();
            var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _points.Select(v=>inverse*v).ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.Select(v=>(normals*v).Normalized()).ToArray();
            arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = _indices.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
            part.Mesh = mesh;
            part.MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo=true, VertexColorIsSrgb=true, Roughness=roughness };
        }
    }
}
