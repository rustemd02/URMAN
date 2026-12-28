using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // One wide flight up towards the garden, two narrower returns to the front corridor.
    // The white casting at every step and the glossy continuous black rail follow the school photos.
    private void BuildSchoolStairs(Node3D school, StaticBody3D body, Material parquet)
    {
        const float half = 2.72f, centre = 1.20f, front = 2.82f, rear = -2.28f, upper = 3.80f, landing = upper / 2;
        const float gymX = 7.8f, gymZ = 2.9f, run = front - rear, reach = half - centre;
        const int steps = 14;
        const float going = run / steps, rise = landing / steps, railHeight = 1.035f;
        var cream = Mat("f3ebd8", "wall_institution");
        var enamel = RuralPropMaterials.Surface("enamel", "ff752e");
        var iron = new StandardMaterial3D { AlbedoColor = new("fff9ed"), Roughness = .46f };
        var gloss = new StandardMaterial3D { AlbedoColor = new("201c1a"), Roughness = .18f, ClearcoatEnabled = true, Clearcoat = .42f };

        void Floor(string name, float left, float right, float back, float near)
        {
            var size = new Vector2(right-left, near-back);
            var pos = new Vector3((left+right)*.5f, upper, (back+near)*.5f);
            SSlab(school, name+"Slab", new(size.X,.20f,size.Y), pos-Vector3.Up*.10f, cream);
            var boards = CivicSurfaceLibrary.Floor(school, name+"Parquet", size, pos+Vector3.Up*.002f);
            boards.MaterialOverride = parquet;
            if (left >= half) boards.Layers |= GalleryReflectionSource;
        }
        Floor("SchoolUpperWest", -SchoolPlan.HalfX, -half, -SchoolPlan.HalfZ, SchoolPlan.HalfZ);
        Floor("SchoolUpperLink", -half, half, front, SchoolPlan.HalfZ);
        Floor("SchoolUpperEast", half, gymX, -SchoolPlan.HalfZ, SchoolPlan.HalfZ);
        Floor("SchoolUpperGymSide", gymX, SchoolPlan.HalfX, gymZ, SchoolPlan.HalfZ);

        var hall = new Node3D { Name = "SchoolGrandStair" };
        school.AddChild(hall);
        var landingCentre = new Vector3(0, landing, (rear-SchoolPlan.HalfZ)*.5f);
        var depth = SchoolPlan.HalfZ + rear;
        SBox(hall, body, "HalfLanding", new(half*2,landing,depth), landingCentre-Vector3.Up*landing*.5f, cream);
        // Dark square tiles with a single pale border, continuing beneath the plant stands.
        var border = new List<Transform3D>();
        var tiles = new List<Transform3D>();
        const int across = 16, along = 8;
        var tile = RuralPropGeometry.ChamferBox(new(2*half/across-.002f,.012f,depth/along-.002f),.001f);
        for (int i=0; i<across; i++)
        for (int j=0; j<along; j++)
        {
            var inset = Math.Min(Math.Min(i,across-1-i), Math.Min(j,along-1-j));
            var pos = new Vector3(-half+(i+.5f)*2*half/across, landing-.004f, rear-(j+.5f)*depth/along);
            (inset==1 ? border : tiles).Add(new(Basis.Identity,pos));
        }
        ClubInstances(hall,"LandingSlate",tile,tiles,RuralPropMaterials.Surface("ceramic","423c39"));
        ClubInstances(hall,"LandingBorder",tile,border,RuralPropMaterials.Surface("ceramic","f6e5c4"));

        // Vertical end faces meet the adjoining flat floors exactly. A single smooth
        // contact per flight keeps the capsule clear of the individual rounded nosings.
        void Wedge(string name, float x, float width, float frontY, float rearY, float bottom)
        {
            var points = new List<Vector3>();
            foreach (var side in new[] { -.5f, .5f })
            {
                points.Add(new(x+width*side,bottom,front));
                points.Add(new(x+width*side,bottom,rear));
                points.Add(new(x+width*side,frontY,front));
                points.Add(new(x+width*side,rearY,rear));
            }
            body.AddChild(new CollisionShape3D { Name=name, Shape=new ConvexPolygonShape3D { Points=points.ToArray() } });
        }
        Wedge("CentreRamp",0,2*centre,0,landing,-.05f);
        var centreTreads = new List<Transform3D>();
        var wingTreads = new List<Transform3D>();
        var ironwork = new List<Transform3D>();
        var slope = Mathf.Atan2(landing,run);
        var length = Mathf.Sqrt(run*run+landing*landing);
        var midZ = (front+rear)*.5f;
        for (var i=0; i<steps; i++)
        {
            var y = (i+.5f)*rise;
            centreTreads.Add(new(Basis.Identity,new(0,y,front-(i+.5f)*going)));
            foreach (var side in new[] { -1, 1 })
                wingTreads.Add(new(Basis.Identity,new(side*(centre+reach*.5f),y+landing,rear+(i+.5f)*going)));
        }
        ClubInstances(hall,"OrangeSteps",RuralPropGeometry.ChamferBox(new(2*centre,rise,going+.008f),.006f),centreTreads,enamel);
        ClubInstances(hall,"OrangeReturns",RuralPropGeometry.ChamferBox(new(reach,rise,going+.008f),.006f),wingTreads,enamel);
        SBox(hall,null,"LowerCarriage",new(2*centre,.21f,length),new(0,landing*.5f-.12f,midZ),cream,new(Mathf.RadToDeg(slope),0,0));

        var casting = SchoolBaluster();
        var bend = RuralPropGeometry.CeramicSweep("SchoolRailTurn",[
            new(0,0,.041f),new(.074f,0,.041f),new(.112f,.013f,.041f),
            new(.132f,.055f,.041f),new(.112f,.097f,.041f),new(.074f,.11f,.041f),new(0,.11f,.041f)]);
        // The plastered walls under the side runs close the solid volumes of
        // the two returns. The shallow arch spans the central entrance below the link.
        var cheek = StairFabric(1,1,(u,v)=>new(0,(landing+u*landing-.15f)*v,rear+u*run));
        var plaster = new StandardMaterial3D { AlbedoColor=new("f5ead2"), Roughness=.85f,
            CullMode=BaseMaterial3D.CullModeEnum.Disabled };
        var arch = StairFabric(30,2,(u,v) =>
        {
            float t = u*2-1;
            return new(t*centre,upper-.185f-(.095f+.46f*t*t)*v,front);
        });
        RuralPropGeometry.Part(hall,"EntranceArch",arch,Vector3.Zero,plaster);
        var soffit = StairFabric(30,1,(u,v)=>
        {
            float t = u*2-1;
            return new(t*centre,upper-.28f-.46f*t*t,front+.18f*v);
        });
        RuralPropGeometry.Part(hall,"ArchLining",soffit,Vector3.Zero,plaster);
        RuralPropGeometry.Part(hall,"ArchReturn",arch,Vector3.Back*.18f,plaster);
        foreach (var side in new[] { -1,1 })
        {
            var x = side*centre;
            var wingX = side*(centre+reach*.5f);
            Wedge("ReturnRamp"+side,wingX,reach,upper,landing,-.05f);
            Wedge("ReturnGuard"+side,x,.13f,upper+railHeight,landing+railHeight,0);
            // Close the under-stair volume at the same face as the solid ramp.
            SBox(hall,null,"StairWing"+side,new(reach,upper-.18f,.18f),new(wingX,(upper-.18f)*.5f,front-.09f),cream);
            SBox(hall,null,"StairWingBase"+side,new(reach,.145f,.045f),new(wingX,.073f,front+.022f),Mat("604435","wood_furniture"));
            SBox(hall,null,"ReturnCarriage"+side,new(reach,.21f,length),new(wingX,landing*1.5f-.12f,midZ),cream,new(-Mathf.RadToDeg(slope),0,0));
            RuralPropGeometry.Part(hall,"PlasterWing",cheek,new Vector3(x+side*.012f,0,0),plaster);
            foreach (var returning in new[] { false,true })
            {
                float railX = x + side*(returning ? .055f : -.055f);
                float fromY = returning ? landing : 0;
                float fromZ = returning ? rear : front;
                float dir = returning ? 1 : -1;
                // The rail rises half a step above the collision plane to meet the
                // centres of the actual treads. The two castings at the turn share a cap.
                for (int i=0;i<steps;i++)
                    ironwork.Add(new(new Basis(Vector3.Up,Mathf.Pi*.5f),new(railX,fromY+(i+1)*rise,fromZ+dir*(i+.5f)*going)));
                var start = new Vector3(railX,fromY+railHeight+rise*.5f,fromZ);
                var end = start+new Vector3(0,landing,dir*run);
                RuralPropGeometry.Tube(hall,"BlackRail",start,end,.041f,gloss);
                // Smooth rounded starts and returns at the landing.
                if (!returning)
                {
                    var terminal = RuralPropGeometry.CeramicSweep("SchoolRailFoot",[
                        new(-.028f,.011f,.041f),new(.02f,-.008f,.041f),new(.095f,-.025f,.041f),
                        new(.138f,-.06f,.041f),new(.14f,-.117f,.039f),new(.105f,-.146f,.03f),new(.08f,-.136f,.002f)]);
                    RuralPropGeometry.Part(hall,"Volute",terminal,start,gloss,new(0,-90,0));
                    var turn = RuralPropGeometry.Part(hall,"Turn",bend,end,gloss);
                    turn.Basis = new Basis(Vector3.Forward, side*Vector3.Right, side*Vector3.Down);
                    var post = RuralPropGeometry.Lathe("SchoolNewel",[
                        new(0,0),new(.075f,0),new(.075f,.045f),new(.046f,.084f),new(.042f,.16f),new(.032f,.19f),
                        new(.031f,.79f),new(.055f,.84f),new(.042f,.9f),new(.035f,1.055f),new(0,1.055f)],12);
                    RuralPropGeometry.Part(hall,"Newel",post,new(railX,0,front+.05f),iron);
                }
            }
        }
        body.AddChild(new CollisionShape3D { Name="HeadGuard",Position=new(0,upper+.55f,front+.03f),
            Shape=new BoxShape3D { Size=new(centre*2+.16f,1.1f,.1f) } });
        for (int i=0;i<12;i++)
            ironwork.Add(new(Basis.FromScale(new Vector3(1,1+rise*.5f/railHeight,1)),
                new(-centre+(i+.5f)*centre/6,upper,front+.03f)));
        ClubInstances(hall,"WhiteCastBalusters",casting,ironwork,iron);
        RuralPropGeometry.Tube(hall,"HeadRail",new(-centre-.071f,upper+railHeight+rise*.5f,front+.03f),
            new(centre+.071f,upper+railHeight+rise*.5f,front+.03f),.041f,gloss);
        BuildSchoolLanding(hall,body,landing);
        StairLighting(hall);
    }

    private static ArrayMesh SchoolBaluster()
    {
        // A single casting repeated along the rake. Mirror the volutes around
        // the spindle, keeping the holes through the metal open even up close.
        using var s = new SurfaceTool();
        s.Begin(Mesh.PrimitiveType.Triangles);
        int index = 0;
        void Curl(Vector3[] profile, int side)
        {
            const int around = 6;
            for (int i=0;i<profile.Length;i++)
            {
                var point = profile[i];
                var tangent = profile[Math.Min(i+1,profile.Length-1)] - profile[Math.Max(0,i-1)];
                var normal = new Vector3(-tangent.Y,side*tangent.X,0).Normalized();
                for (int j=0;j<=around;j++)
                {
                    float angle = Mathf.Tau*j/around;
                    var n = normal*Mathf.Cos(angle)+Vector3.Back*Mathf.Sin(angle);
                    s.SetNormal(n);
                    s.AddVertex(new Vector3(side*point.X,point.Y,0) + point.Z*n);
                    if (i>0 && j>0)
                    {
                        int prev = index-around-1;
                        s.AddIndex(prev-1); s.AddIndex(index-1); s.AddIndex(index);
                        s.AddIndex(prev-1); s.AddIndex(index); s.AddIndex(prev);
                    }
                    index++;
                }
            }
        }
        Curl([new(0,0,.046f),new(0,.034f,.046f),new(0,.055f,.023f),new(0,.10f,.029f),
            new(0,.17f,.011f),new(0,.44f,.012f),new(0,.475f,.026f),new(0,.50f,.012f),
            new(0,.83f,.012f),new(0,.87f,.027f),new(0,.89f,.019f),new(0,1.005f,.017f),new(0,1.035f,.034f)],1);
        foreach (var side in new[] {-1,1})
        {
            Curl([new(0,.072f,.017f),new(.038f,.105f,.014f),new(.046f,.144f,.011f),
                new(.022f,.21f,.010f),new(.042f,.262f,.011f),new(.069f,.302f,.012f),
                new(.068f,.362f,.011f),new(.047f,.392f,.012f),new(.028f,.373f,.015f),
                new(.032f,.342f,.013f)],side);
            Curl([new(0,.47f,.014f),new(.022f,.43f,.013f),new(.055f,.414f,.011f),
                new(.08f,.365f,.012f),new(.08f,.31f,.011f),new(.051f,.265f,.012f),
                new(.023f,.27f,.010f),new(.026f,.302f,.014f)],side);
            Curl([new(0,.482f,.014f),new(.035f,.525f,.012f),new(.066f,.553f,.012f),
                new(.067f,.704f,.011f),new(.04f,.751f,.014f),new(0,.776f,.014f)],side);
            Curl([new(0,.585f,.013f),new(.034f,.579f,.012f),new(.032f,.676f,.010f),
                new(0,.706f,.016f)],side);
            Curl([new(0,.756f,.014f),new(.04f,.80f,.012f),new(0,.868f,.012f)],side);
        }
        return s.Commit();
    }

    private static void BuildSchoolLanding(Node3D hall, StaticBody3D body, float height)
    {
        // Three pairs of pleated curtains on each tier.
        var linen = new StandardMaterial3D { AlbedoColor=new("ebdcc2"), Roughness=.85f,
            CullMode=BaseMaterial3D.CullModeEnum.Disabled, RimEnabled=true, Rim=.14f };
        var brass = RuralPropMaterials.Surface("brass");
        foreach (var upper in new[] { false, true })
        {
            var top = upper ? 7.03f : 4.26f;
            var drop = upper ? 1.91f : 2.19f;
            var folds = StairFabric(40,20,(u,v) =>
            {
                var width = .145f + .56f*Mathf.Pow(Mathf.Max(0,1-v/.61f),1.6f) + .105f*Mathf.Max(0,v-.61f)*2;
                return new(.73f-width*u,-v*drop+.018f*v*Mathf.Sin(u*17),
                    .037f*Mathf.Cos(9*Mathf.Pi*u-.4f*v)+.02f*Mathf.Sin(v*5.2f));
            });
            var band = StairFabric(48,20,(u,v) =>
            {
                var sag = 4*u*(1-u);
                var length = .37f+.54f*sag;
                return new((u-.5f)*1.47f,-length*v,
                    .12f + .055f*v*sag + .027f*Mathf.Sin(21*u*Mathf.Pi)*(1-v)
                        + .024f*Mathf.Cos(9*v*Mathf.Pi)*v);
            });
            var pairs = new List<Transform3D>();
            var swags = new List<Transform3D>();
            foreach (float x in new[] { -1.72f,0f,1.72f })
            {
                var pos = new Vector3(x,top,-SchoolPlan.HalfZ+.22f);
                RuralPropGeometry.Tube(hall,"CurtainRod",pos-Vector3.Right*.78f,pos+Vector3.Right*.78f,.019f,brass,10);
                foreach (var side in new[] { -1,1 })
                {
                    var anchor = pos+Vector3.Right*(side*.72f);
                    RuralPropGeometry.Tube(hall,"RodBracket",anchor,anchor+Vector3.Forward*.22f,.012f,brass,8);
                    pairs.Add(new(Basis.FromScale(new Vector3(side,1,1)),pos));
                }
                swags.Add(new(Basis.Identity,pos-Vector3.Up*.01f));
            }
            ClubInstances(hall,"DrawnCurtains",folds,pairs,linen);
            ClubInstances(hall,"Swags",band,swags,linen);
        }
        // Low painted stands leave the centre of the tiled half-landing clear.
        var pot = RuralPropGeometry.Lathe("LandingPlanter",[
            new(0,0),new(.096f,0),new(.10f,.013f),new(.131f,.20f),new(.141f,.205f),
            new(.14f,.237f),new(.124f,.237f),new(.12f,.215f),new(0,.215f)],20);
        var leaf = StairFabric(6,9,(u,v) =>
            new Vector3(.057f*(u*2-1)*Mathf.Sin(Mathf.Pi*v),.26f*v-.29f*v*v-.016f*Mathf.Abs(u*2-1),.29f*v));
        var foliage = new StandardMaterial3D { AlbedoColor=new("517039"), Roughness=.58f, CullMode=BaseMaterial3D.CullModeEnum.Disabled };
        var leaves = new List<Transform3D>();
        var footPaint = RuralPropMaterials.Surface("steel","c8c0ab");
        foreach (var side in new[] { -1,1 })
        {
            var plinth = new Vector3(side*1.52f,height+.075f,-SchoolPlan.HalfZ+.44f);
            SBox(hall,null,"PotStand",new(1.86f,.04f,.41f),plinth,Mat("946536","wood_furniture"));
            foreach (var dx in new[] { -.79f,0,.79f })
                SBox(hall,null,"StandFoot",new(.06f,.055f,.37f),plinth+new Vector3(dx,-.047f,0),footPaint);
            body.AddChild(new CollisionShape3D { Name="LandingPlants", Position=plinth+Vector3.Up*.115f,
                Shape=new BoxShape3D { Size=new(1.86f,.38f,.41f) } });
            for (int i=0;i<4;i++)
            {
                var at = plinth+new Vector3((i-1.5f)*.456f,.02f,0);
                var scale = .84f+.12f*((i+side+2)%4);
                var surface = RuralPropMaterials.Surface("ceramic",new[]{"f6eee1","ab4130","45537b","faf7ea"}[(i+side+1)%4]);
                RuralPropGeometry.Part(hall,"Planter",pot,at,surface).Scale=Vector3.One*scale;
                var soil = at+Vector3.Up*.216f*scale;
                RuralPropGeometry.Tube(hall,"Soil",soil-Vector3.Up*.005f,soil,.117f*scale,Mat("382617","soil"),16);
                var top = soil+Vector3.Up*(.27f+.32f*(i%2));
                RuralPropGeometry.Tube(hall,"Stem",soil,top,.009f,foliage,8);
                for (int j=0;j<12;j++)
                {
                    var yaw = (i*3+j)*2.39996f;
                    var pitch = -.15f-.51f*(j%3);
                    var basis = new Basis(Vector3.Up,yaw)*new Basis(Vector3.Right,pitch);
                    leaves.Add(new(basis*Basis.FromScale(Vector3.One*(scale-.025f*j)),soil.Lerp(top,(j+1)/12f)));
                }
            }
        }
        ClubInstances(hall,"LandingLeaves",leaf,leaves,foliage);
    }

    private static ArrayMesh StairFabric(int nx, int ny, Func<float,float,Vector3> point)
    {
        using var s = new SurfaceTool();
        s.Begin(Mesh.PrimitiveType.Triangles);
        for (int j=0; j<=ny; j++)
        for (int i=0; i<=nx; i++)
        {
            float u = (float)i/nx, v = (float)j/ny;
            s.SetUV(new(u,v));
            s.AddVertex(point(u,v));
            if (i==0 || j==0) continue;
            int k = j*(nx+1)+i;
            s.AddIndex(k-nx-2); s.AddIndex(k-nx-1); s.AddIndex(k);
            s.AddIndex(k-nx-2); s.AddIndex(k); s.AddIndex(k-1);
        }
        s.GenerateNormals();
        return s.Commit();
    }
}
