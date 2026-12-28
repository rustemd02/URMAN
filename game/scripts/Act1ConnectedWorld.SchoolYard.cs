using Godot;
using Urman.Experiments.AgentBAct1;
using static Urman.Godot.RuralPropGeometry;
using static Urman.Godot.RuralPropMaterials;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // At z=16, y=1.2 the line to the bottom of the lettering must
    // clear the snowy ridge. The frame still ends below the stone sill.
    private const float SchoolSignHeight=4.106f;
    private const float SchoolSignOffset=.265f;

    // Winter photograph e538684_1. The little roof projects over the landing
    // and the two lanterns hang outside the posts, clear of the door leaves.
    private static void SchoolPortico(Node3D school)
    {
        const float front=SchoolPlan.Depth*.5f, depth=1.58f, half=1.84f;
        const float ridge=3.35f, eave=2.69f, postX=1.34f, postZ=1.18f;
        var porch=new Node3D { Name="SchoolPortico",Position=Vector3.Back*front };
        school.AddChild(porch);
        var body=school.GetNode<StaticBody3D>("SquareBuildingBody");
        var iron=Surface("steel","273f41");
        var verdigris=Surface("steel","365a59");
        var gilt=Surface("brass","d6a461");
        var stone=Surface("concrete","b7aa91");
        var zinc=Surface("zinc","a0aaab");
        var glass=OfficeGlow("ffcc78",2.4f);
        var angle=Mathf.Atan2(ridge-eave,half);
        var slope=half/Mathf.Cos(angle);
        Block(porch,"SignBacking",new(2.242f,.705f,.07f),new(0,SchoolSignHeight,SchoolSignOffset-.059f),iron,.009f);
        foreach(float x in new[]{-.87f,.87f})
            Block(porch,"SignBracket",new(.061f,.56f,.18f),new(x,SchoolSignHeight,.09f),iron,.006f);
        Block(porch,"RidgeRoll",new(.092f,.071f,depth+.045f),new(0,ridge+.041f,depth/2),zinc,.017f);
        Block(porch,"Tie",new(3.43f,.085f,.085f),new(0,2.64f,depth-.075f),iron,.009f);
        Block(porch,"GoldLine",new(3.42f,.011f,.012f),new(0,2.642f,depth-.03f),gilt,.003f);
        Tube(porch,"KingPost",new(0,2.67f,depth-.075f),new(0,ridge,depth-.075f),.021f,iron);

        // The large and small scrolls spring from the same tie. The mirrored
        // halves are proper rotations so their winding stays outward.
        var scroll=CeramicSweep("SchoolScroll",
        [
            new(.20f,.22f,.021f), new(.15f,.27f,.014f), new(.18f,.34f,.014f),
            new(.29f,.35f,.014f), new(.35f,.25f,.015f), new(.30f,.13f,.016f),
            new(.17f,.11f,.016f), new(.064f,.23f,.016f), new(.088f,.40f,.016f),
            new(.28f,.47f,.016f), new(.59f,.27f,.017f), new(.85f,.065f,.017f),
            new(1.02f,.075f,.014f), new(1.04f,.157f,.014f), new(.97f,.18f,.013f),
            new(.94f,.132f,.02f)
        ]);
        foreach(int s in new[]{-1,1})
        {
            var rotation=new Vector3(0,0,-s*Mathf.RadToDeg(angle));
            var centre=new Vector3(s*half/2,(ridge+eave)/2,depth/2);
            Vector3 normal=new(s*Mathf.Sin(angle),Mathf.Cos(angle),0);
            Block(porch,"StandingSeamRoof",new(slope,.063f,depth),centre,verdigris,.006f,rotation);
            foreach(float z in new[]{.16f,.60f,1.04f,1.48f})
                Block(porch,"Fold",new(slope,.032f,.018f),centre+normal*.042f+Vector3.Back*(z-depth/2),zinc,.004f,rotation);
            if(VillageSeason.Winter)
                Block(porch,"Snow",new(slope+.013f,.062f,depth+.015f),centre+normal*.061f,
                    PainterlyMaterialLibrary.ForColor("e6ebef","snow_roof"),.019f,rotation);
            foreach(float z in new[]{.16f,postZ,depth-.075f})
                Block(porch,"Rafter",new(slope,.087f,.076f),centre-normal*.073f+Vector3.Back*(z-depth/2),iron,.006f,rotation);
            Part(porch,"Scroll",scroll,new(0,2.64f,depth-.075f),iron,new(0,s<0?180:0,0));
            Tube(porch,"Strap",new(s*.45f,2.68f,depth-.075f),new(s*.45f,3.10f,depth-.075f),.012f,iron,10);
            Tube(porch,"TieBolt",new(s*postX,2.64f,depth-.038f),new(s*postX,2.64f,depth-.011f),.026f,gilt,8);

            var post=new Vector3(s*postX,0,postZ);
            var size=new Vector3(.135f,2.65f,.135f);
            Block(porch,"Post",size,post+Vector3.Up*1.325f,iron,.011f);
            body.AddChild(new CollisionShape3D { Name="PorchSupport"+s,
                Position=porch.Position+post+Vector3.Up*1.325f, Shape=new BoxShape3D { Size=size } });
            Block(porch,"Shoe",new(.23f,.27f,.23f),post+Vector3.Up*.135f,stone,.01f);
            foreach(float y in new[]{.296f,2.53f,2.592f})
                Block(porch,"Collar",new(.166f,.034f,.166f),post+Vector3.Up*y,gilt,.006f);
            Block(porch,"Capital",new(.21f,.09f,.21f),post+Vector3.Up*2.628f,iron,.008f);
            Block(porch,"Runner",new(.11f,.112f,depth-.102f),new(s*postX,2.714f,(depth+.102f)/2),iron,.007f);
            Tube(porch,"Knee",post+Vector3.Up*2.12f,post+new Vector3(0,2.69f,-.58f),.031f,iron);

            var at=new Vector3(s*1.646f,2.313f,depth-.075f);
            Tube(porch,"Chain",at+Vector3.Up*.175f,at+Vector3.Up*.30f,.013f,iron,10);
            Block(porch,"Hood",new(.31f,.054f,.31f),at+Vector3.Up*.171f,iron,.016f);
            Block(porch,"Crown",new(.159f,.069f,.159f),at+Vector3.Up*.219f,iron,.016f);
            Block(porch,"Lantern",new(.199f,.309f,.199f),at,glass,.012f);
            Block(porch,"Foot",new(.255f,.044f,.255f),at-Vector3.Up*.168f,iron,.009f);
            Tube(porch,"Finial",at-Vector3.Up*.19f,at-Vector3.Up*.24f,.027f,gilt,10);
            foreach(int x in new[]{-1,1})
            foreach(int z in new[]{-1,1})
            {
                var c=at+new Vector3(x*.102f,0,z*.102f);
                Tube(porch,"GlazingBar",c-Vector3.Up*.16f,c+Vector3.Up*.16f,.011f,iron,8);
            }
            porch.AddChild(new OmniLight3D { Name="LanternPool",Position=at+Vector3.Down*.21f,
                LightColor=new("ffc681"),LightEnergy=.88f,LightSpecular=.3f,OmniRange=2.78f,
                DistanceFadeEnabled=true,DistanceFadeBegin=21f,DistanceFadeLength=6f,ShadowEnabled=false });
        }
        BatchSquareFurniture(porch,"school:portico");
    }

    // The three lights in the school album (e538684_1 and _2). Suspend them
    // inside the reveal, between the glass and the sill's room-facing edge.
    // Each draw cord changes its own window, visible from both the stair and yard.
    private void SchoolWindowLights(Node3D upper,List<Opening> openings)
    {
        var bulb=new BoxMesh { Material=new ShaderMaterial { Shader=new Shader { Code=WinterFixtureShader } } };
        var halo=new QuadMesh { Material=new ShaderMaterial { Shader=new Shader { Code=WinterHaloShader } } };
        var cord=Surface("cloth","983721");
        var dark=Surface("steel","394744");
        var brass=Surface("brass");
        var wood=Surface("wood","b56630");
        int index=0;
        foreach(var frame in openings.Where(o=>o.Sill>SchoolPlan.Level && Mathf.Abs(o.X)<3).OrderBy(o=>o.X))
        {
            var unit=new Node3D { Name="WindowLights"+index,Position=new(frame.X,0,SchoolPlan.HalfZ) };
            upper.AddChild(unit);
            float sill=frame.Sill-SchoolPlan.Level, head=sill+frame.Height-.05f;
            float radius=frame.Width*.5f-.105f;
            const float wireZ=.086f;
            var strand=new WinterLightCell();
            var cable=new Color(.074f,.052f,.036f,0);
            var sockets=new List<int>();
            // A low arch between two clips. The side strands fall almost to
            // the sill, while the central ones draw apart to frame the village.
            Vector3 Top(float t)=>new(radius*t,head-.285f*t*t,wireZ);
            void Lead(Vector3 a,Vector3 b)
            {
                var axis=a.DirectionTo(b);
                var pose=new Basis(Vector3.Back.Cross(axis)*.008f,axis*(a.DistanceTo(b)+.003f),Vector3.Forward*.008f);
                strand.Parts.Add((new Transform3D(pose,(a+b)*.5f),cable));
            }
            for(int i=-8;i<8;i++) Lead(Top(i/8f),Top((i+1)/8f));
            foreach(int s in new[]{-1,1})
            {
                var end=Top(s);
                Tube(unit,"Clip",end,end+Vector3.Right*(s*.074f),.012f,dark,8);
                for(int row=0;row<3;row++)
                {
                    float start=.17f+row*.36f;
                    var a=Top(s*start);
                    var b=new Vector3(s*radius*(.37f+row*.291f),sill+.22f+(2-row)*.124f,wireZ);
                    var mid=a.Lerp(b,.5f)+Vector3.Left*s*.044f;
                    Lead(a,mid);
                    Lead(mid,b);
                    for(int i=0;i<11;i++)
                    {
                        float t=i*.1f;
                        var p=t<.5f?a.Lerp(mid,t*2):mid.Lerp(b,t*2-1);
                        var tint=(i+row)%3==0 ? new Color(1,.41f,.112f) : new Color(1,.70f,.316f);
                        sockets.Add(strand.Parts.Count);
                        strand.Box(p,Vector3.Right,new(.029f,.048f,.029f),tint);
                        strand.Halos.Add((new Transform3D(Basis.FromScale(Vector3.One*.228f),p),tint));
                    }
                }
            }
            Block(unit,"CentreClip",new(.036f,.056f,.114f),new(0,head,.05f),dark,.004f);
            strand.Publish(unit,bulb,strand.Parts,"WireAndGlass");
            strand.Publish(unit,halo,strand.Halos,"Highlights");
            var mesh=unit.GetNode<MultiMeshInstance3D>("WireAndGlass").Multimesh;
            var highlights=unit.GetNode<MultiMeshInstance3D>("Highlights");
            var top=new Vector3(-radius,head,-.082f);
            Block(unit,"PullSwitch",new(.09f,.087f,.076f),top,dark,.012f);
            Tube(unit,"Mount",top,top+Vector3.Back*.087f,.021f,brass,12);
            const float handleY=1.38f;
            var handle=new Vector3(top.X,handleY,top.Z);
            var pull=new Node3D { Name="Pull",Position=handle };
            unit.AddChild(pull);
            var stringEnd=top-handle;
            // The loose end travels through the switch housing.
            Tube(pull,"Cord",Vector3.Zero,stringEnd+Vector3.Up*.031f,.005f,cord,8);
            Tube(pull,"Ferrule",Vector3.Zero,Vector3.Up*.05f,.015f,brass,12);
            Part(pull,"Pear",Lathe("WindowPull",[
                new(0,-.077f),new(.028f,-.07f),new(.038f,-.045f),new(.036f,-.023f),
                new(.021f,.005f),new(.021f,.017f),new(0,.017f)],18),Vector3.Zero,wood);
            Tube(pull,"Pin",new(0,-.043f,-.041f),new(0,-.043f,.041f),.009f,brass,12);
            var action=FacilityTarget("PullLights"+index,"urman.chapter1:local/square/school/window-lights-"+index,
                "Погасить огоньки в окне",unit,handle+Vector3.Up*.082f,new(.265f,.536f,.16f));
            action.PresentationRepeatAvailable=()=>FacilityExteriorActive;
            action.SetPresentationEnabled(true);
            bool on=true;
            Tween? move=null;
            action.PresentationRepeat=()=>
            {
                if(move is not null && move.IsValid() && move.IsRunning()) return;
                on=!on;
                foreach(int socket in sockets)
                    mesh.SetInstanceColor(socket,on ? strand.Parts[socket].Tint : new Color(.29f,.22f,.13f,0));
                highlights.Visible=on;
                action.Prompt=on ? "Погасить огоньки в окне" : "Зажечь огоньки в окне";
                UiFoley.PlayWorld(pull,pull.GlobalPosition,"button",-14,3f,1.3f);
                if(LifePlayer()?.ReducedMotion==true) return;
                move=pull.CreateTween().SetTrans(Tween.TransitionType.Sine);
                move.TweenProperty(pull,"position:y",handleY-.068f,.12);
                move.TweenProperty(pull,"position:y",handleY,.22);
            };
            index++;
        }
    }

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
