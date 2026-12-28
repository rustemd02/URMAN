using Godot;
using Urman.Experiments.AgentBAct1;
using static Urman.Godot.RuralPropGeometry;
using static Urman.Godot.RuralPropMaterials;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // The approach from the east cuts diagonally to the porch. Keep it open:
    // the wicket belongs to the exercise yard in front of the gym. The winter
    // hare at (3.55,6.42) already has an owner in QuietCareDiscoveries.
    private void SchoolYard(Node3D school)
    {
        var yard = new Node3D { Name = "SchoolYard" };
        school.AddChild(yard);
        var body = SBody(yard,"YardContacts");
        Vector3 Ground(float x, float z)
        {
            var p = school.ToGlobal(new(x,0,z));
            p.Y = AgentBAct1HeightField.CollisionGround(p.X,p.Z);
            return school.ToLocal(p);
        }

        // Sit the bench on the centre of its two trestles. Keep the snow off
        // the nearer end, where someone might sit to tie a skate.
        var left = Ground(-7.12f,6.16f);
        var right = Ground(-5.84f,6.16f);
        var seat = new Node3D { Name = "SchoolSeat", Position = (left+right)*.5f,
            Rotation = new(0,0,Mathf.Atan2(right.Y-left.Y,1.28f)) };
        yard.AddChild(seat);
        var bench = RuralPropModels.SlattedBench(seat,"SlattedBench",Vector3.Zero,0,1.84f,.47f,.42f);
        AttachMemberContacts(bench,body);
        if (VillageSeason.Winter)
        {
            AddSettledPowder(seat,"SeatSnow",new(-.40f,.47f,0),new(1.02f,.054f,.413f),.61f);
            var ridge = new Vector3(0,.46f,-.224f)
                + new Basis(Vector3.Right,Mathf.DegToRad(-12))*new Vector3(0,.438f,.036f);
            AddSettledPowder(seat,"SnowOnBack",bench.Transform*ridge,new(1.84f,.051f,.068f),.4f);
        }

        const float line = 8.36f;
        const float latch = 6.11f, hinge = 8.15f;
        var level = Mathf.Max(Ground(latch,line).Y,Ground(hinge,line).Y);
        var iron = Surface("steel","3f5552");
        var stone = Surface("concrete","ddd5c1");
        var zinc = Surface("zinc");
        var grout = new StandardMaterial3D { AlbedoColor = new("918979"), Roughness=.93f };
        // A 380 mm square pier in alternating pinwheel bond with recessed mortar.
        using var masonry = new SurfaceTool();
        masonry.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var x in new[] { latch,hinge })
        {
            float baseY = Ground(x,line).Y-.16f;
            float foot = level+.111f;
            SBox(yard,body,"PierFoot",new(.414f,foot-baseY,.414f),new(x,(foot+baseY)*.5f,line),stone);
            SBox(yard,body,"LimeJoint",new(.37f,1.35f,.37f),new(x,foot+.675f,line),grout);
            for (var row = 0; row < 18; row++)
            for (var face = 0; face < 4; face++)
            {
                var axes = new Basis(Vector3.Up,Mathf.Pi*.5f*face);
                var shift = axes * new Vector3(row%2 == 0 ? -.065f : .065f,0,.13f);
                WorkshopMember(masonry,new Vector3(x,foot+.0375f+row*.075f,line)+shift,
                    new(.25f,.066f,.12f),axes,.003f);
            }
            Block(yard,"StoneCapital",new(.448f,.077f,.448f),new(x,foot+1.3885f,line),stone,.013f);
            Block(yard,"DripEdge",new(.457f,.019f,.457f),new(x,foot+1.4365f,line),iron,.005f);
            if (VillageSeason.Winter)
                AddSettledPowder(yard,"SnowCap",new(x,foot+1.446f,line),new(.465f,.083f,.467f),x);
        }
        Part(yard,"WhiteBrickBond",masonry.Commit(),Vector3.Zero,Surface("concrete","fff3d3"));

        // The narrow leaf is folded right back against the return. Its collision
        // follows the same hinge angle, leaving the full centre span walkable.
        void Panel(string name,Vector3 start,float span,float yaw,int bays,bool leaf)
        {
            var rail = new Node3D {Name=name,Position=start,RotationDegrees=new(0,yaw,0)};
            yard.AddChild(rail);
            var width = span/bays;
            var ironwork = leaf ? Surface("steel","496260") : iron;
            foreach (var h in new[] {.17f,.953f,1.145f})
                Block(rail,"Rail",new(span,.035f,.04f),new(span*.5f,h,0),ironwork,.005f);
            var loop = new TorusMesh {InnerRadius=.081f,OuterRadius=.093f,Rings=20,RingSegments=6};
            for (var i = 0; i <= bays; i++)
            {
                var pos = new Vector3(i*width,0,0);
                Block(rail,"Pale",new(.024f,1.056f,.024f),pos+Vector3.Up*.648f,ironwork,.003f);
                if (i == bays) break;
                Part(rail,"Roundel",loop,pos+new Vector3(width*.5f,1.049f,0),ironwork,new(90,0,0));
            }
            if (leaf)
            {
                foreach (var z in new[] { -.058f,.058f })
                {
                    var grip = new Vector3(span-.026f,.817f,z);
                    Tube(rail,"Handle",grip,grip-Vector3.Right*.126f,.012f,zinc,12);
                    Tube(rail,"Spindle",grip,new(grip.X,grip.Y,0),.018f,zinc,12);
                }
                Block(rail,"Lock",new(.107f,.154f,.054f),new(span-.038f,.784f,0),iron,.005f);
            }
            BatchSquareFurniture(rail,"school-yard-"+name);
            body.AddChild(new CollisionShape3D { Name=name+"Contact",
                Shape=new BoxShape3D { Size=new(span,1.05f,.042f) },
                Transform=rail.Transform*new Transform3D(Basis.Identity,new(span*.5f,.645f,0)) });
        }
        foreach (var end in new[] { 4.46f,10.48f })
        {
            var at = Ground(end,line);
            var h = level-at.Y+1.42f;
            SBox(yard,body,"FenceTerminal",new(.067f,h,.067f),at+Vector3.Up*(h*.5f-.16f),iron);
            Block(yard,"EndCap",new(.082f,.025f,.082f),new(end,level+1.27f,line),zinc);
        }
        Panel("LowFenceWest",new(4.46f,level,line),latch-.19f-4.46f,0,7,false);
        Panel("LowFenceEast",new(hinge+.19f,level,line),10.48f-hinge-.19f,0,10,false);
        var pintle = new Vector3(hinge-.235f,level,line+.252f);
        foreach (var h in new[] { .199f,1.089f })
        {
            var p = pintle+Vector3.Up*h;
            Tube(yard,"Hinge",p-Vector3.Up*.07f,p+Vector3.Up*.07f,.028f,zinc,14);
            Tube(yard,"HingeStrap",p,new(hinge-.139f,p.Y,line+.135f),.021f,iron,14);
        }
        Panel("OpenWicket",pintle,1.58f,-8,8,true);
        Block(yard,"Keeper",new(.045f,.149f,.077f),new(latch+.20f,level+.789f,line+.209f),zinc);

        // High and low exercise bars along the fence, clear of the route from
        // the side walk around the western end of the school to the stairs.
        const float bars = 7.92f;
        var paint = Surface("enamel","46889a");
        var collar = Surface("enamel","ef9d4a");
        var datum = Ground(9.38f,bars).Y;
        for (var i=0; i<3; i++)
        {
            float x=8.28f+1.1f*i;
            var bottom=Ground(x,bars)-Vector3.Up*.13f;
            var top=new Vector3(x,datum+(i==0 ? 1.52f : 2.26f),bars);
            Tube(yard,"ExercisePost",bottom,top,.046f,paint);
            Tube(yard,"Plug",top,top+Vector3.Up*.017f,.048f,zinc);
            Tube(yard,"Foot",bottom,bottom+Vector3.Up*.185f,.117f,stone);
            body.AddChild(new CollisionShape3D {Name="UprightContact",Position=(bottom+top)*.5f,
                Shape=new CylinderShape3D { Radius=.046f, Height=top.Y-bottom.Y }});
            if (i==2) break;
            var a=top-Vector3.Up*.083f;
            var b=a+Vector3.Right*1.1f;
            Tube(yard,"PolishedBar",a,b,.019f,zinc);
            foreach(var p in new[] {a,b}) Tube(yard,"Coupling",p-Vector3.Up*.046f,p+Vector3.Up*.046f,.054f,collar);
            body.AddChild(new CollisionShape3D {Name="BarContact",Position=(a+b)*.5f,
                Shape=new BoxShape3D { Size=new(1.1f,.038f,.038f) }});
        }
        BatchSquareFurniture(yard,"school-playground");
    }
}
