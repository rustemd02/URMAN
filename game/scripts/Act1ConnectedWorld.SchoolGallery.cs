using Godot;
using static Urman.Godot.RuralPropGeometry;
using static Urman.Godot.RuralPropMaterials;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Upper landing. Stop the two shallow plaster vaults at the stair hall,
    // leaving the whole height over the two return flights open.
    private const uint GalleryReflectionSource = 1u << 9;
    private const uint GalleryGlass = 1u << 14;

    private static void SchoolGallery(Node3D upper, StaticBody3D body, Node3D frontWall, Node3D eastWall)
    {
        const float span = SchoolPlan.HalfX - 2.72f;
        const float inner = SchoolPlan.CorridorZ + SchoolPlan.Partition/2;
        const float centre = (SchoolPlan.HalfZ + inner)/2;
        const float half = (SchoolPlan.HalfZ - inner)/2;
        var gallery = new Node3D { Name = "SchoolGallery" };
        upper.AddChild(gallery);
        var plaster = new StandardMaterial3D { AlbedoColor = new("f7efdf"), Roughness=.91f,
            CullMode=BaseMaterial3D.CullModeEnum.Disabled };
        var joinery = new StandardMaterial3D { AlbedoTexture=ResourceLoader.Load<Texture2D>("res://assets/school18/walnut.png"),
            Uv1Scale=new(1.05f,.69f,1), Roughness=.44f, MetallicSpecular=.27f };
        var trim = Surface("steel","fff8ea");
        var walnut = DistrictWalnut(true);
        var diffuser = OfficeGlow("fff3dc", 1.15f);
        var metal = Surface("metal");
        static float Rise(float t) => 3.125f + .566f*Mathf.Cos((t-.5f)*Mathf.Pi);
        var ceiling = StairFabric(1,36,(u,v)=>new(u*span,Rise(v),centre+half*(1-2*v)));
        var end = StairFabric(36,1,(u,v)=>new(0,Mathf.Lerp(Rise(u),3.72f,v),centre+half*(1-2*u)));
        var rib = StairFabric(1,36,(u,v)=>new((u-.5f)*.096f,Rise(v)-.027f,centre+half*(1-2*v)));
        var lip = StairFabric(36,1,(u,v)=>new(0,Rise(u)-.027f*v,centre+half*(1-2*u)));
        foreach (var side in new[] { -1, 1 })
        {
            Part(gallery,"BarrelVault",ceiling,new(side>0 ? 2.72f : -SchoolPlan.HalfX,0,0),plaster);
            Part(gallery,"VaultEnd",end,new(2.72f*side,0,0),plaster);
            foreach (float x in new[] {2.768f,5.74f,8.69f})
            {
                Part(gallery,"PlasterRib",rib,new(x*side,0,0),plaster);
                foreach (int lipSide in new[] { -1,1 })
                    Part(gallery,"RibEdge",lip,new(x*side+.048f*lipSide,0,0),plaster);
            }
            foreach (var edge in new[] { -1,1 })
            {
                float x = side*(2.72f+span*.5f);
                Block(gallery,"SpringLine",new(span,.083f,.059f),new(x,3.102f,centre+edge*(half-.0295f)),plaster);
                Block(gallery,"Cornice",new(span,.036f,.085f),new(x,3.153f,centre+edge*(half-.0425f)),plaster);
            }
            foreach (float x in new[] { 4.23f,7.22f,10.15f })
            {
                var fitting = new Vector3(x*side,3.56f,centre);
                Block(gallery,"Reflector",new(1.215f,.106f,.178f),fitting+Vector3.Up*.076f,trim);
                Block(gallery,"FrostedShade",new(1.147f,.055f,.138f),fitting,diffuser,.011f);
                foreach (int sign in new[] { -1,1 })
                    Block(gallery,"EnamelEnd",new(.031f,.07f,.146f),fitting+Vector3.Right*(.588f*sign),trim);
                gallery.AddChild(new SpotLight3D
                {
                    Name="HallLight", Position=fitting-Vector3.Up*.036f, RotationDegrees=new(-90,0,0),
                    LightColor=diffuser.Emission, LightEnergy=2.1f, LightSize=.12f, LightSpecular=.28f,
                    SpotRange=4.36f, SpotAngle=26, SpotAngleAttenuation=.65f, DistanceFadeEnabled=true,
                    DistanceFadeBegin=24, DistanceFadeLength=6
                });
            }
        }

        // Break the rub rail at each casing and at the tall mirror. The
        // benches sit against the walls, clear of the stair exits and doors.
        foreach (var (left,right) in new[] { (-11.65f,-10.01f),(-8.89f,-5.64f),(-4.52f,-2.72f),
                     (2.72f,4.89f),(6.01f,8.50f),(9.26f,11.65f) })
        {
            float length = right-left, x = (left+right)*.5f;
            Block(gallery,"ChairRail",new(.102f,length,.024f),new(x,.97f,inner+.012f),joinery,.004f,new(0,0,90));
            for (float pin=left+.10f;pin<right-.04f;pin+=.76f)
                Tube(gallery,"RailScrew",new(pin,.97f,inner+.024f),new(pin,.97f,inner+.026f),.005f,metal,8);
        }
        foreach (var (left,right) in new[] { (-11.65f,-10.01f),(-8.89f,-5.64f),(-4.52f,-2.72f),
                     (2.72f,4.89f),(6.01f,11.65f) })
            Block(gallery,"Baseboard",new(right-left,.116f,.023f),new((left+right)/2,.058f,inner+.0115f),walnut,.004f);
        BatchSquareFurniture(gallery,"school:upper-gallery");

        var seatByMirror = GalleryBench(upper,body,8.82f,4.95f,inner+.208f,5);
        GalleryBench(upper,body,-7.26f,2.60f,inner+.208f,3);
        GalleryBench(upper,body,-7.47f,3.58f,SchoolPlan.HalfZ-.208f,4);
        var seatByWindows = GalleryBench(upper,body,8.12f,3.58f,SchoolPlan.HalfZ-.208f,4);

        // These are schoolchildren's forest studies from the game's own
        // classroom atlas. The deep window light catches the inner frame bead.
        var paper = new StandardMaterial3D { AlbedoColor=new("f5edda"), Roughness=.91f };
        foreach (var (x,index) in new[] { (6.70f,0),(7.63f,1),(10.13f,2),(11.06f,3) })
        {
            var frame = GalleryFrame(gallery,x,1.646f,.695f,.855f,joinery);
            Block(frame,"Mount",new(.69f,.85f,.004f),new(0,0,.015f),paper,.001f);
            var art = CivicSurfaceLibrary.Face("children_drawings_v1_atlas.png",2,2,index);
            CivicSurfaceLibrary.Paper(frame,"Study",new(.613f,.613f),new(0,.026f,.0176f),art,.0015f);
        }
        var mirror = GalleryFrame(gallery,8.88f,1.452f,.655f,1.416f,joinery);
        var silver = new StandardMaterial3D { AlbedoColor=new("d9e3de"), Metallic=.96f, Roughness=.085f };
        var glass = Block(mirror,"SilverGlass",new(.652f,1.413f,.011f),new(0,0,.019f),silver,.005f);
        glass.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        GalleryLeafletHolder(gallery,8.262f);
        GalleryLeafletHolder(gallery,9.498f);
        CivicSurfaceLibrary.Sign(gallery,"УРМАН — балалар рәсемнәре\nЛес — рисунки детей",
            new(8.88f,2.47f,inner+.027f),0,new(1.61f,.31f));

        // The general school probe looks out from the staircase, behind this
        // wall. Capture the static corridor once, beside the glass instead.
        // Exclude the player, changing doors and the silver itself. Only the
        // glass can receive this probe, including on the Apple winter preset.
        glass.Layers = GalleryGlass;
        foreach (var source in new[] { frontWall,eastWall,seatByWindows,seatByMirror,gallery })
            foreach (var visual in FindDescendants<VisualInstance3D>(source))
                if (visual != glass && visual.Layers != 0 && visual is GeometryInstance3D or Light3D)
                    visual.Layers |= GalleryReflectionSource;
        var eye = mirror.Position + Vector3.Back*.105f;
        var centreOfBox = new Vector3(2.72f+span*.5f,1.86f,centre-.09f);
        gallery.AddChild(new ReflectionProbe
        {
            Name="GalleryWindowReflection", Position=centreOfBox, OriginOffset=eye-centreOfBox,
            Size=new(span,3.72f,2*half+.18f), MaxDistance=span, BoxProjection=true,
            Interior=false, AmbientMode=ReflectionProbe.AmbientModeEnum.Disabled,
            BlendDistance=.05f, Intensity=.81f, EnableShadows=false,
            UpdateMode=ReflectionProbe.UpdateModeEnum.Once,
            CullMask=GalleryReflectionSource, ReflectionMask=GalleryGlass
        });
    }

    private static Node3D GalleryBench(Node3D upper, StaticBody3D body, float x, float length, float z, int bays)
    {
        var seat = new Node3D { Name="GalleryBench", Position=new(x,0,z) };
        upper.AddChild(seat);
        var varnish = Surface("plywood","cf986d");
        var edge = DistrictWalnut(true);
        Block(seat,"VarnishedSeat",new(length,.041f,.365f),new(0,.4165f,0),varnish,.007f);
        Block(seat,"Stretcher",new(length-.22f,.13f,.032f),new(0,.331f,0),edge,.004f);
        for (int i=0;i<=bays;i++)
        {
            float dx=(length-.23f)*((float)i/bays-.5f);
            Block(seat,"Bearer",new(.036f,.396f,.313f),new(dx,.198f,0),varnish,.004f);
        }
        AttachMemberContacts(seat,body);
        for (int i=0;i<=bays;i++)
        foreach (int sign in new[] { -1,1 })
        {
            float dx=(length-.23f)*((float)i/bays-.5f);
            Tube(seat,"DowelCap",new(dx,.437f,sign*.109f),new(dx,.4376f,sign*.109f),.006f,edge,10);
        }
        BatchSquareFurniture(seat,"school:gallery-seat:"+bays);
        return seat;
    }

    private static Node3D GalleryFrame(Node3D owner, float x, float y, float w, float h, Material wood)
    {
        var frame = new Node3D { Name="GalleryFrame",Position=new(x,y,2.981f) };
        owner.AddChild(frame);
        var bevel = Surface("plywood","b18a69");
        Block(frame,"Backing",new(w+.05f,h+.05f,.012f),new(0,0,.006f),DistrictWalnut(),.003f);
        foreach (var sign in new[] { -1,1 })
        {
            Block(frame,"Stile",new(.052f,h+.104f,.044f),new(sign*(w/2+.026f),0,.022f),wood);
            Block(frame,"Crosspiece",new(.052f,w,.044f),new(0,sign*(h/2+.026f),.022f),wood,.008f,new(0,0,90));
            Block(frame,"OuterBead",new(.013f,h+.093f,.016f),new(sign*(w/2+.041f),0,.044f),wood,.005f);
            Block(frame,"OuterBead",new(.013f,w+.07f,.016f),new(0,sign*(h/2+.041f),.044f),wood,.005f,new(0,0,90));
            Block(frame,"InnerBead",new(.009f,h,.012f),new(sign*(w/2+.002f),0,.034f),bevel,.004f);
            Block(frame,"InnerBead",new(w,.009f,.012f),new(0,sign*(h/2+.002f),.034f),bevel,.004f);
        }
        BatchSquareFurniture(frame,"school:gallery-frame:"+w);
        return frame;
    }

    private static void GalleryLeafletHolder(Node3D owner, float x)
    {
        var rack = new Node3D { Name="WireLeafletHolder",Position=new(x,1.053f,2.98f) };
        owner.AddChild(rack);
        var wire=Surface("steel","b5bec4");
        var bolt=Surface("metal");
        foreach (var side in new[] { -1,1 })
        {
            float w=.061f*side;
            Tube(rack,"Upright",new(w,0,.017f),new(w,.976f,.017f),.003f,wire,8);
            foreach (float y in new[] {.032f,.944f})
            {
                Block(rack,"WallClip",new(.026f,.041f,.017f),new(w,y,.0085f),wire,.004f);
                Tube(rack,"ScrewHead",new(w,y,.018f),new(w,y,.022f),.006f,bolt,10);
            }
        }
        for (int i=0;i<4;i++)
        {
            float y=.051f+i*.229f;
            Tube(rack,"FrontWire",new(-.096f,y+.154f,.077f),new(.096f,y+.154f,.077f),.003f,wire,8);
            foreach (int side in new[] { -1,1 })
            {
                float w=.061f*side;
                Tube(rack,"PocketBase",new(w,y,.017f),new(w,y,.054f),.003f,wire,8);
                Tube(rack,"PocketFront",new(w,y,.054f),new(.096f*side,y+.154f,.077f),.003f,wire,8);
                Tube(rack,"SideWire",new(w,y+.154f,.017f),new(.096f*side,y+.154f,.077f),.003f,wire,8);
            }
        }
        BatchSquareFurniture(rack,"school:gallery-wire");
    }
}
