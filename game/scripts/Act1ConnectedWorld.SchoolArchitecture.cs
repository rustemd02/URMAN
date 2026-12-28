using Godot;
using static Urman.Godot.RuralPropGeometry;
using static Urman.Godot.RuralPropMaterials;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private static StandardMaterial3D SchoolPrint(string file, float rough = .76f) => new()
    {
        AlbedoTexture = GD.Load<Texture2D>($"res://assets/school18/{file}.png"),
        Roughness = rough, TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
    };

    private static Material SchoolBrick()
    {
        var clay = SchoolPrint("brick", .91f);
        // Keep courses continuous across separate sill, pier and lintel meshes.
        clay.Uv1Triplanar = clay.Uv1WorldTriplanar = true;
        clay.Uv1Scale = Vector3.One / 2.45f;
        clay.AlbedoColor = new("ddc6be");
        return clay;
    }

    private static void SchoolMasonry(Node3D school, List<Opening> openings, Material brick)
    {
        var relief = new Node3D { Name = "BrickRelief", Position = new(0,0,SchoolPlan.Depth*.5f) };
        school.AddChild(relief);
        var limestone = Surface("concrete","deccab");
        var copper = Surface("metal","534c41");
        var red = Surface("concrete","a34931");
        var burnt = Surface("concrete","853926");
        foreach (var o in openings.Where(o=>!o.Door))
        {
            Block(relief,"DripEdge",new(o.Width+.22f,.093f,.205f),new(o.X,o.Sill-.055f,.077f),limestone,.01f,new(6,0,0));
            // Shallow segmental brick eyebrow, springing just outside the reveal.
            float half=o.Width*.5f+.056f, rise=.17f;
            float radius=(half*half+rise*rise)/(2*rise), angle=Mathf.Asin(half/radius);
            for (int i=-8;i<=8;i++)
            {
                float a=i*angle/8.5f;
                var p=new Vector3(o.X+radius*Mathf.Sin(a),o.Sill+o.Height+.129f+rise-radius*(1-Mathf.Cos(a)),.044f);
                Block(relief,"Voussoir",new(2*angle*radius/17-.004f,i==0?.294f:.22f,i==0?.155f:.109f),p,
                    i==0?limestone:i%3==0?burnt:red,.004f,new(0,0,-Mathf.RadToDeg(a)));
            }
        }
        foreach (int side in new[]{-1,1})
        {
            foreach(float axis in new[]{1.55f,11.63f})
            {
                float x=axis*side;
                Block(relief,"Pilaster",new(.48f,7.36f,.15f),new(x,3.68f,.052f),brick);
                foreach(var (y,width,depth) in new[]{(.38f,.64f,.205f),(.54f,.56f,.17f),(3.68f,.56f,.17f),(7.13f,.58f,.19f),(7.28f,.69f,.21f)})
                    Block(relief,"Course",new(width,.134f,depth),new(x,y,depth*.5f),burnt);
            }
            float pipe=side*11.257f;
            Tube(relief,"Leader",new(pipe,.45f,.13f),new(pipe,7.26f,.13f),.063f,copper);
            Tube(relief,"Shoe",new(pipe,.46f,.13f),new(pipe,.29f,.31f),.066f,copper);
            foreach(float y in new[]{.5f,2.4f,4.2f,6.3f,7.18f})
            {
                Tube(relief,"Collar",new(pipe,y,.13f),new(pipe,y+.046f,.13f),.072f,copper);
                Block(relief,"Clip",new(.094f,.04f,.091f),new(pipe,y+.02f,.04f),copper);
            }
            Block(relief,"Plinth",new(11,.26f,.075f),new(6.5f*side,.13f,.03f),burnt);
        }
        foreach(float y in new[]{3.64f,7.40f})
            Block(relief,"Stringcourse",new(24.07f,.123f,.13f),new(0,y,.045f),red);
        BatchSquareFurniture(relief,"school:front-relief");
    }

    private static void SchoolRoomPlate(Node3D owner, string title, Vector3 at)
    {
        var sign = new Node3D { Name="RoomPlate", Position=at };
        owner.AddChild(sign);
        Block(sign,"Rim",new(1.05f,.274f,.043f),Vector3.Zero,Surface("brass"));
        Block(sign,"Enamel",new(1.021f,.245f,.024f),new(0,0,.013f),Surface("enamel","224943"));
        foreach(int side in new[]{-1,1})
            Tube(sign,"Rivet",new(.487f*side,0,.021f),new(.487f*side,0,.03f),.009f,Surface("brass"),10);
        DiscoveryLabel(sign,"Title",title,new(0,0,.028f),title.Contains('\n')?.00128f:.00206f).Modulate = new("ffefcb");
        sign.SetMeta("readableText",title);
    }

    private static void SchoolPanels(FacilityDoor door)
    {
        var leaf = new Node3D { Name="WalnutJoinery" };
        door.Hinge.AddChild(leaf);
        var walnut=SchoolPrint("walnut",.43f);
        var bead=Surface("wood","74442a");
        float w=door.Width, h=door.Height;
        foreach(int side in new[]{-1,1})
        {
            // Door leaf local X is the face normal. Use fixed UVs so grain turns with the hinges.
            Part(leaf,"Veneer",new QuadMesh{Size=new(w-.006f,h-.018f)},new(side*.035f,h*.5f+.006f,w*.5f),walnut,new(0,side*90,0));
            foreach(var (y,span) in new[]{(.183f,.237f),(.475f,.165f),(.762f,.31f)})
            {
                var centre=new Vector3(.039f*side,y*h,w*.5f);
                Block(leaf,"Field",new(.012f,h*span,w-.293f),centre,walnut,.004f);
                foreach(int edge in new[]{-1,1})
                {
                    Block(leaf,"Stile",new(.029f,h*span,.037f),centre+new Vector3(0,0,edge*(w-.292f)*.5f),bead);
                    Block(leaf,"Rail",new(.029f,.039f,w-.255f),centre+Vector3.Up*(edge*h*span*.5f),bead);
                }
            }
        }
        BatchSquareFurniture(leaf,$"school:panels:{w:R}:{h:R}");
    }

    private static OmniLight3D SchoolBounce(Node3D owner, Vector3 at, float energy, float range)
    {
        var glow=new OmniLight3D { Name="ReflectedLight",Position=at,LightColor=new("ffd69e"),
            LightEnergy=energy,OmniRange=range,LightSpecular=.16f,LightSize=.24f,OmniAttenuation=1.15f,
            DistanceFadeEnabled=true,DistanceFadeBegin=15f,DistanceFadeLength=7f };
        owner.AddChild(glow);
        return glow;
    }

    private static void StairLighting(Node3D hall)
    {
        var brass=Surface("brass");
        var glass=OfficeGlow("ffdb9c",1.56f);
        foreach(int s in new[]{-1,1})
        {
            var fitting=LessonGroup(hall,"LandingSconce",new(s*2.716f,4.14f,-1.89f),-90*s);
            Tube(fitting,"Plate",new(0,0,0),new(0,0,.052f),.131f,brass);
            Tube(fitting,"Arm",new(0,0,.045f),new(0,.034f,.226f),.022f,brass);
            Tube(fitting,"Socket",new(0,.018f,.225f),new(0,.123f,.225f),.058f,brass);
            Part(fitting,"Opaline",Lathe("school-opaline",[
                new(0,0),new(.054f,0),new(.076f,.048f),new(.102f,.087f),new(.122f,.16f),
                new(.111f,.216f),new(.069f,.271f),new(0,.284f)],24),new(0,.12f,.225f),glass);
            SchoolBounce(fitting,new(0,.28f,.42f),1.78f,4.22f);
        }
        SchoolBounce(hall,new(0,3.06f,.81f),1.03f,3.62f);
        SchoolBounce(hall,new(0,5.87f,2.52f),1.27f,4.14f);
    }

    private static void StaffWorkstation(Node3D school,StaticBody3D body)
    {
        // The album remains on the original desk. Keep the centre line from
        // the door to the teacher clear even with this chair pulled out.
        var desk=RuralPropModels.Desk(school,"SecondStaffDesk",new(-11.15f,0,-2.36f),90,1.67f,.77f,.74f);
        AttachMemberContacts(desk,body);
        BatchSquareFurniture(desk,"staff:167");
        SChair(school,"StaffReadingChair",new(-10.48f,0,-2.47f),-78);
        var work=LessonGroup(desk,"Marking",new(0,.74f,0));
        var brass=Surface("brass");
        var paper=LessonPaper("fff5d9");
        var ink=Surface("steel","493833");
        foreach(var (i,roll,colour) in new[]{(0,1,"722d27"),(1,-2,"435768"),(2,4,"497564"),(3,3,"894b39")})
        {
            var stack=LessonGroup(work,"ExerciseBooks",new(-.56f,i*.035f,-.044f),roll);
            var cloth=Surface("cloth",colour);
            Block(stack,"Pages",new(.255f,.032f,.317f),new(0,.017f,0),paper,.001f);
            Block(stack,"Cover",new(.264f,.002f,.322f),new(0,.034f,0),cloth,.001f);
            Block(stack,"Back",new(.012f,.035f,.322f),new(-.127f,.0175f,0),cloth,.002f);
            Block(stack,"Label",new(.132f,.001f,.063f),new(0,.0355f,-.037f),paper,.0003f);
        }
        var pile=LessonGroup(work,"Corrections",new(0,.002f,.108f),-13);
        Block(pile,"Sheaf",new(.29f,.015f,.33f),new(0,.007f,0),paper,.001f);
        CivicSurfaceLibrary.Paper(pile,"ChildDrawing",new(.275f,.308f),new(0,.0165f,0),
            CivicSurfaceLibrary.Face("children_drawings_v1_atlas.png",2,2,2)).RotationDegrees=new(-90,0,0);
        Tube(pile,"Pen",new(.089f,.023f,.12f),new(.057f,.023f,-.025f),.005f,Surface("enamel","bd2c28"));
        var cup=new Vector3(.554f,0,-.157f);
        Part(work,"PenPot",Lathe("staff-pencil-cup",[new(0,0),new(.053f,0),new(.056f,.112f),
            new(.051f,.112f),new(.049f,.006f),new(0,.006f)],20),cup,Surface("ceramic","c7ddcd"));
        foreach(var (x,z,dy,shade) in new[]{(-.037f,-.023f,.195f,"e54f30"),(.020f,-.045f,.177f,"f2b946"),
            (.042f,.025f,.193f,"4e6987"),(-.039f,.034f,.161f,"418e68"),(.003f,.005f,.212f,"df3550")})
        {
            var tip=cup+new Vector3(x,dy,z);
            Tube(work,"Pencil",cup+new Vector3(x*.25f,.008f,z*.25f),tip,.005f,Surface("enamel",shade),6);
            Tube(work,"Lead",tip,tip+Vector3.Up*.007f,.002f,ink,6);
        }
        var key=LessonGroup(work,"SpareKey",new(.401f,.003f,.184f),34);
        Part(key,"Bow",new TorusMesh{InnerRadius=.012f,OuterRadius=.016f,Rings=20,RingSegments=8},Vector3.Zero,brass);
        Block(key,"Stem",new(.009f,.004f,.059f),new(0,0,.04f),brass,.001f);
        Block(key,"Bit",new(.012f,.004f,.013f),new(-.007f,0,.062f),brass,.001f);
        Block(key,"GreenTag",new(.031f,.005f,.071f),new(0,0,-.046f),Surface("plastic","118354"),.002f);
        Block(key,"Insert",new(.021f,.0009f,.04f),new(0,.003f,-.048f),paper,.0003f);
        Tube(work,"Cable",new(.67f,.013f,-.35f),new(.22f,.01f,-.234f),.004f,ink);
        Block(work,"Extension",new(.215f,.037f,.053f),new(.12f,.019f,-.235f),Surface("plastic","fff8ea"),.006f);
        foreach(float x in new[]{.05f,.117f,.184f})
            foreach(int s in new[]{-1,1})
                Tube(work,"Outlet",new(x+s*.009f,.037f,-.234f),new(x+s*.009f,.038f,-.234f),.003f,ink,8);
    }
}
