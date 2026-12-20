using Godot;

namespace Urman.Godot;

public static partial class VehicleVisualFactory
{
    // Original geometry; proportions informed by UMN Extension's conformation
    // reference, not copied photographs or an unlicensed downloaded model:
    // https://extension.umn.edu/agriculture/animals-and-livestock/horse/conformation-of-the-horse
    private readonly record struct LoftSection(Vector3 Centre, Vector2 Radius);
    private static LoftSection S(float y,float z,float width,float depth,float x=0)
        =>new(new(x,y,z),new(width,depth));

    /// <summary>
    /// VIS-049: the single authored point where a shaft tip meets its leather tug
    /// ring. The cart's shaft beam and the horse's harness ring are two separate
    /// batches, so both are built from this one number instead of each writing the
    /// same coordinates by hand; if they ever diverge the animal is hitched to
    /// nothing. Recorded as metadata on both roots and checked at runtime.
    /// </summary>
    internal static Vector3 ShaftTip(float side) => new(side * .456f, .85f, -2.05f);

    private static (IReadOnlyList<Node3D> Legs,Node3D Head,VehicleHorsePose Pose) BuildHorse(Node3D root)
    {
        const string coat="685342";
        var horse=new Node3D{Name="Horse"};root.AddChild(horse);
        horse.SetMeta("anatomySource","UMN Extension/conformation-of-the-horse; original authored mesh profiles");
        horse.SetMeta("physicsOwner","parent VehicleController; articulated legs are presentation only");
        horse.SetMeta("tugRingLeft",ShaftTip(-1f));
        horse.SetMeta("tugRingRight",ShaftTip(1f));
        var body=new Batch(horse,"HorseBody");
        // One contoured barrel joins the rounded croup to the deep shoulder;
        // no exposed stack of separate ellipsoids at the chest and hindquarters.
        body.Loft(new[]{S(1.29f,-.74f,.06f,.13f),S(1.28f,-.88f,.25f,.31f),
            S(1.23f,-1.12f,.34f,.37f),S(1.19f,-1.47f,.37f,.38f),
            S(1.21f,-1.80f,.35f,.40f),S(1.26f,-2.05f,.32f,.41f),
            S(1.22f,-2.25f,.25f,.33f),S(1.17f,-2.35f,.12f,.20f)},coat,"horse_coat");
        body.Loft(new[]{S(1.33f,-2.06f,.27f,.26f),S(1.51f,-2.19f,.235f,.235f),
            S(1.76f,-2.32f,.17f,.20f),S(1.95f,-2.42f,.115f,.14f),
            S(2.01f,-2.47f,.095f,.105f)},coat,"horse_coat");
        body.Loft(new[]{S(1.46f,-1.99f,.025f,.065f),S(1.64f,-2.03f,.036f,.105f),
            S(1.84f,-2.15f,.040f,.105f),S(2.02f,-2.29f,.025f,.045f)},"29271f","horse_coat",12);
        body.Loft(new[]{S(1.37f,-.78f,.052f,.058f),S(1.18f,-.60f,.057f,.068f),
            S(.88f,-.53f,.068f,.078f),S(.53f,-.57f,.074f,.068f),
            S(.34f,-.63f,.032f,.035f)},"29271f","horse_coat",12);
        // Collar, hames, girth and breeching follow the horse's actual volume.
        for(var i=0;i<32;i++)
        {
            var a=Mathf.Tau*i/32;var b=Mathf.Tau*(i+1)/32;
            Vector3 Collar(float angle)=>new(Mathf.Cos(angle)*.305f,1.26f+Mathf.Sin(angle)*.315f,-2.225f+Mathf.Sin(angle)*.07f);
            Vector3 Girth(float angle)=>new(Mathf.Cos(angle)*.361f,1.205f+Mathf.Sin(angle)*.403f,-1.81f);
            body.Beam(Collar(a),Collar(b),.027f,"382e23","leather");
            body.Beam(Girth(a),Girth(b),.019f,"352f26","leather");
        }
        foreach(var side in new[]{-1f,1f})
        {
            body.Beam(new(side*.285f,1.12f,-2.225f),new(side*.25f,1.48f,-2.18f),.018f,"8a8169","metal");
            body.Beam(new(side*.30f,1.15f,-2.21f),new(side*.456f,.922f,-2.05f),.020f,"44392a","leather");
            // Leather tug loops actually surround the wooden shaft tips.
            for(var i=0;i<20;i++)
            {
                var a=Mathf.Tau*i/20;var b=Mathf.Tau*(i+1)/20;
                var tip=ShaftTip(side);
                Vector3 Tug(float angle)=>new(tip.X+Mathf.Cos(angle)*.072f,tip.Y+Mathf.Sin(angle)*.072f,tip.Z);
                body.Beam(Tug(a),Tug(b),.012f,"44392a","leather");
            }
            body.Beam(new(side*.19f,1.66f,-1.81f),new(side*.34f,1.51f,-1.81f),.022f,"44392a","leather");
            body.Beam(new(side*.34f,1.51f,-1.81f),new(side*.465f,.835f,-1.81f),.020f,"44392a","leather");
            body.Beam(new(side*.348f,1.22f,-1.80f),new(side*.335f,1.18f,-1.02f),.018f,"44392a","leather");
            body.Beam(new(side*.335f,1.18f,-1.02f),new(side*.25f,1.15f,-.81f),.024f,"44392a","leather");
        }
        body.Loft(new[]{S(1.641f,-1.99f,.14f,.024f),S(1.65f,-1.87f,.20f,.034f),
            S(1.632f,-1.69f,.19f,.03f),S(1.624f,-1.61f,.13f,.02f)},"44392a","leather",16);
        body.Beam(new(-.25f,1.15f,-.81f),new(.25f,1.15f,-.81f),.024f,"44392a","leather");
        body.Finish();

        var head=new Node3D{Name="HorseHead",Position=new(0,1.99f,-2.48f)};horse.AddChild(head);
        BuildHorseHead(head,coat);

        var hoofShade=CreateHoofShade();
        var legs=new List<Node3D>();var bindings=new List<VehicleHorsePose.LegBinding>();
        foreach(var side in new[]{-1f,1f})foreach(var hind in new[]{false,true})
        {
            var x=side*(hind ? .235f : .225f);var z=hind ? -1.03f : -2.12f;
            var upper=hind ? .59f : .60f;const float lower=.52f;
            var hip=new Node3D{Name="HorseLeg"+legs.Count,Position=new(x,hind?1.14f:1.12f,z)};horse.AddChild(hip);
            var thigh=new Batch(hip,hind?"ThighAndHock":"ForearmAndKnee");
            // Round the upper leg past the pivot. It covers the rotating
            // cap of the cannon, whose vertices also define the contact query.
            var joint=hind ? .090f : .074f;
            thigh.Loft(new[]{S(.085f,0,hind ? .145f : .105f,hind ? .17f : .115f),
                S(-upper*.23f,0,hind ? .13f : .095f,hind ? .145f : .11f),
                S(-upper*.66f,0,.061f,.070f),S(-upper+.100f,0,.057f,joint*.86f),
                S(-upper+.053f,0,.062f,joint*.94f),S(-upper+.019f,0,.067f,joint),
                S(-upper,0,.069f,joint),S(-upper-joint*.40f,0,.063f,joint*.92f),
                S(-upper-joint*.72f,0,.048f,joint*.71f),S(-upper-joint*.93f,0,.024f,joint*.38f),
                S(-upper-joint,0,.005f,.006f)},coat,"horse_coat",14);
            thigh.Finish();
            var knee=new Node3D{Name=hind?"Hock":"Knee",Position=Vector3.Down*upper};hip.AddChild(knee);
            var cannon=new Batch(knee,"CannonAndFetlock");
            cannon.Loft(new[]{S(.026f,0,.060f,hind ? .079f : .061f),S(-.08f,0,.044f,.047f),
                S(-lower*.73f,0,.035f,.040f),S(-lower+.035f,0,.052f,.057f),
                S(-lower-.012f,0,.042f,.045f)},"554331","horse_coat",14);cannon.Finish();
            var hoof=new Node3D{Name="Hoof",Position=Vector3.Down*lower};knee.AddChild(hoof);
            var hoofMesh=new Batch(hoof,"HoofWallAndSole");
            hoofMesh.Loft(new[]{S(0,.044f,.045f,.050f),S(-.028f,.037f,.054f,.062f),
                S(-.105f,.006f,VehicleHorsePose.SoleHalfWidth,VehicleHorsePose.SoleHalfLength),
                S(-VehicleHorsePose.SoleDepth,0,VehicleHorsePose.SoleHalfWidth,VehicleHorsePose.SoleHalfLength)},
                "302d25","hoof",VehicleHorsePose.SoleSegments,crossSectionAcross:Vector3.Back);hoofMesh.Finish();
            // The hoof already follows the accepted floor normal. This short
            // projection clears the ground during the 60 mm swing.
            if(hoofShade is not null)hoof.AddChild(new Decal
            {
                Name="HoofContactShade",TextureAlbedo=hoofShade,
                Position=Vector3.Down*VehicleHorsePose.SoleDepth,
                Size=new(VehicleHorsePose.SoleHalfWidth*4f,.040f,VehicleHorsePose.SoleHalfLength*3.7f),
                DistanceFadeEnabled=true,DistanceFadeBegin=12f,DistanceFadeLength=6f
            });
            legs.Add(hip);bindings.Add(new(hip,knee,hoof,upper,lower,new(x,0,z+(hind ? .025f : -.04f)),hind));
        }
        var pose=new VehicleHorsePose{Name="SupportedHorsePose"};horse.AddChild(pose);
        pose.Configure(horse,bindings,head);
        // The cart's static lines and the two moving spans keep their exact
        // endpoints. The fittings belong to neither collision source mesh.
        var fittings=new Batch(horse,"ReinGuides");
        fittings.Loft(new[]{S(1.580f,-.97f,.130f,.021f),S(1.597f,-1.025f,.198f,.033f),
            S(1.599f,-1.083f,.198f,.035f),S(1.586f,-1.137f,.137f,.024f)},"44392a","leather",16);
        var reins=new List<Node3D>();var from=new List<Vector3>();var to=new List<Vector3>();
        foreach(var side in new[]{-1f,1f})
        {
            var rein=new Node3D{Name=side<0?"LeftRein":"RightRein"};horse.AddChild(rein);
            var strap=new Batch(rein,"ReinLeather");strap.Cylinder(.009f,1,Vector3.Zero,"3d3529","leather");strap.Finish();
            var guide=new Vector3(side*.25f,1.72f,-1.05f);
            BuildReinFittings(fittings,side,guide);
            reins.Add(rein);from.Add(guide);to.Add(new(side*.145f,-.21f,-.32f));
        }
        fittings.Finish();
        var detail=horse.GetNode<MeshInstance3D>("ReinGuides");
        detail.VisibilityRangeEnd=28f;
        detail.VisibilityRangeEndMargin=4f;
        pose.ConfigureReins(reins,from,to);
        return (legs,head,pose);
    }

    private static GradientTexture2D? CreateHoofShade()
    {
        if(DisplayServer.GetName()=="headless" || PainterlyMaterialLibrary.SuppressTextureLoadsForHeadlessTests)
            return null;
        // One small radial texture for all four feet, like the chassis shade.
        return new GradientTexture2D
        {
            Width=64,Height=64,Fill=GradientTexture2D.FillEnum.Radial,
            FillFrom=new(.5f,.5f),FillTo=new(1f,.5f),
            Gradient=new Gradient
            {
                Offsets=[0f,.46f,.78f,1f],
                Colors=[new Color("111923df"),new Color("151e2bc1"),new Color("18223366"),new Color("18223300")]
            }
        };
    }

    private static void BuildReinFittings(Batch fittings,float side,Vector3 guide)
    {
        // A broad leather stay joins the breeching and the pad over the back.
        // The line rests against the lower inside edge of the metal ring.
        fittings.Loft(new[]{S(1.178f,-1.020f,.015f,.026f,side*.334f),
            S(1.303f,-1.033f,.014f,.029f,side*.327f),S(1.433f,-1.047f,.016f,.034f,side*.281f),
            S(1.542f,guide.Z,.029f,.042f,side*.221f),S(1.589f,guide.Z,.047f,.046f,side*.200f),
            S(1.630f,guide.Z,.037f,.038f,side*.212f),S(1.670f,guide.Z,.020f,.023f,side*.238f),
            S(guide.Y-.014f,guide.Z,.013f,.014f,guide.X)},"44392a","leather",12);
        fittings.Ring(.024f,.005f,guide+Vector3.Up*.010f,"8a8169","metal");

        // Continue CartAndHarness's line over the cushion (top 1.1325 m).
        // The loose end falls over the rear edge and is pinned to the wood.
        var x=side*.185f;
        fittings.Loft(new[]{S(1.240f,.340f,.009f,.009f,side*.150f),
            S(1.232f,.361f,.010f,.008f,side*.149f),S(1.215f,.381f,.011f,.007f,side*.150f),
            S(1.184f,.395f,.011f,.007f,side*.154f),S(1.154f,.404f,.011f,.007f,side*.159f),
            S(1.141f,.414f,.011f,.007f,side*.165f),S(1.139f,.432f,.011f,.007f,side*.172f),
            S(1.133f,.449f,.011f,.007f,side*.178f),S(1.112f,.460f,.011f,.007f,side*.182f),
            S(1.070f,.467f,.011f,.007f,x),S(1.026f,.466f,.012f,.007f,x),
            S(1.014f,.466f,.009f,.006f,x)},"3d3529","leather",10);
        fittings.Disc(.008f,.020f,new(x,1.034f,.467f),"8a8169",true);
    }

    private static void BuildHorseHead(Node3D head,string coat)
    {
        var h=new Batch(head,"HeadMesh");
        // The compound head envelope uses these sections, the ear tips and
        // the corners of the mouth through the entire turn of the poll.
        h.Loft(new[]{S(.02f,.075f,.105f,.145f),S(-.035f,-.04f,.155f,.158f),
            S(-.15f,-.21f,.125f,.11f),S(-.26f,-.35f,.108f,.083f),
            S(-.30f,-.405f,.13f,.083f),S(-.315f,-.45f,.112f,.067f)},coat,"horse_coat",muzzle:true);

        // A soft split between the mobile upper lip and the smaller chin.
        h.Loft(new[]{S(-.340f,-.417f,.096f,.028f),S(-.341f,-.447f,.115f,.021f),
            S(-.343f,-.459f,.109f,.014f),S(-.344f,-.464f,.085f,.009f),
            S(-.344f,-.466f,.047f,.005f)},"473732","horse_coat",crossSectionAcross:Vector3.Down);
        h.Loft(new[]{S(-.357f,-.416f,.093f,.020f),S(-.362f,-.434f,.099f,.015f),
            S(-.363f,-.453f,.098f,.010f),S(-.362f,-.459f,.077f,.007f),
            S(-.361f,-.461f,.040f,.004f)},"473732","horse_coat",crossSectionAcross:Vector3.Down);
        h.Beam(new(-.105f,-.354f,-.46f),new(.105f,-.354f,-.46f),.004f,"211b19","dial");

        foreach(var side in new[]{-1f,1f})
        {
            // Leaf-shaped ears with a darker inner bowl above a broad root.
            h.Loft(new[]{S(.070f,.021f,.046f,.044f,side*.086f),S(.119f,.016f,.051f,.042f,side*.104f),
                S(.187f,.018f,.056f,.036f,side*.123f),S(.252f,.021f,.049f,.030f,side*.139f),
                S(.298f,.022f,.035f,.025f,side*.146f),S(.32f,.020f,.024f,.023f,side*.147f),
                S(.365f,-.002f,.004f,.005f,side*.15f)},"57412f","horse_coat",16);
            h.Loft(new[]{S(.110f,-.021f,.007f,.006f,side*.103f),S(.158f,-.011f,.031f,.014f,side*.115f),
                S(.211f,-.005f,.036f,.014f,side*.130f),S(.269f,.000f,.023f,.010f,side*.141f),
                S(.316f,.002f,.006f,.007f,side*.148f)},"392a24","horse_coat",12);

            // Lateral eye and upper lid. The cheekpiece runs behind the orbit
            // and terminates on the same bit fitting as the animated rein.
            h.Sphere(new(.027f,.025f,.035f),new(side*.140f,-.023f,-.119f),"473732","horse_coat");
            h.Sphere(new(.021f,.016f,.024f),new(side*.148f,-.024f,-.136f),"191512","dial");
            h.Sphere(new(.004f,.003f,.004f),new(side*.156f,-.018f,-.157f),"a8a99d","dial");
            h.Loft(new[]{S(-.020f,-.090f,.009f,.009f,side*.152f),S(-.007f,-.118f,.013f,.009f,side*.154f),
                S(-.008f,-.144f,.011f,.006f,side*.148f),S(-.020f,-.160f,.005f,.005f,side*.133f)},coat,"horse_coat",12);
            h.Loft(new[]{S(-.21f,-.32f,.009f,.016f,side*.145f),S(-.170f,-.246f,.007f,.014f,side*.133f),
                S(-.117f,-.152f,.007f,.014f,side*.145f),S(-.047f,-.048f,.007f,.014f,side*.155f),
                S(.054f,.014f,.007f,.014f,side*.143f),S(.117f,.057f,.007f,.014f,side*.104f)},
                "302a21","leather",10);
            h.Sphere(new(.021f,.021f,.01f),new(side*.145f,-.21f,-.32f),"a59b7e","metal");
            h.Beam(new(side*.145f,-.21f,-.32f),new(side*.112f,-.224f,-.305f),.009f,"302a21","leather");
        }
        h.HorseNoseband();
        h.Loft(new[]{S(.139f,.044f,.054f,.020f),S(.147f,-.025f,.067f,.024f),
            S(.121f,-.089f,.058f,.024f),S(.079f,-.150f,.043f,.018f,.008f),
            S(.021f,-.205f,.022f,.011f,.027f),S(-.012f,-.229f,.004f,.005f,.036f)},"29271f","horse_coat",14);
        h.Finish();
    }

    private sealed partial class Batch
    {
        private readonly record struct LoftVertex(Vector3 Point,Vector3 Normal,Vector2 Uv);

        // Smooth normals follow both the cross-section and its changing radius.
        // Every new triangle is explicitly clockwise from its outward side.
        public void Loft(IReadOnlyList<LoftSection> sections,string color,string surface,int sides=20,
            Vector3? crossSectionAcross=null,bool muzzle=false)
        {
            if(sections.Count<2)throw new ArgumentException("A contoured part needs at least two sections.");
            var points=new Vector3[sections.Count,sides];var vertices=new LoftVertex[sections.Count,sides];
            var axes=new Vector3[sections.Count];
            var acrosses=new Vector3[sections.Count];
            for(var ring=0;ring<sections.Count;ring++)
            {
                var tangent=sections[Math.Min(ring+1,sections.Count-1)].Centre-sections[Math.Max(0,ring-1)].Centre;
                axes[ring]=tangent.Normalized();var across=crossSectionAcross??axes[ring].Cross(Vector3.Right).Normalized();
                acrosses[ring]=across;
                for(var side=0;side<sides;side++)
                {
                    var angle=Mathf.Tau*side/sides;
                    points[ring,side]=sections[ring].Centre+Vector3.Right*(Mathf.Cos(angle)*sections[ring].Radius.X)
                        +across*(Mathf.Sin(angle)*sections[ring].Radius.Y);
                }
            }
            for(var ring=0;ring<sections.Count;ring++)for(var side=0;side<sides;side++)
            {
                var tangent=points[Math.Min(ring+1,sections.Count-1),side]-points[Math.Max(ring-1,0),side];
                var around=points[ring,(side+1)%sides]-points[ring,(side+sides-1)%sides];
                var normal=tangent.Cross(around).Normalized();
                if(normal.Dot(points[ring,side]-sections[ring].Centre)<0)normal=-normal;
                vertices[ring,side]=new(points[ring,side],normal,new(side/(float)sides,ring/(float)(sections.Count-1)));
            }
            var st=Get(color,surface);
            for(var ring=0;ring<sections.Count-1;ring++)for(var side=0;side<sides;side++)
            {
                var next=(side+1)%sides;
                SmoothTriangle(st,vertices[ring,side],vertices[ring+1,side],vertices[ring+1,next]);
                SmoothTriangle(st,vertices[ring,side],vertices[ring+1,next],vertices[ring,next]);
            }
            if(muzzle) HorseMuzzle(sections[^1],acrosses[^1],sides);
            foreach(var ring in new[]{0,sections.Count-1})for(var side=0;side<sides;side++)
            {
                if(muzzle && ring!=0) continue;
                var normal=Vector3.Right.Cross(acrosses[ring]).Normalized();
                if(normal.Dot(axes[ring])<0)normal=-normal;
                normal*=ring==0?-1:1;
                SmoothTriangle(st,new(sections[ring].Centre,normal,Vector2.Zero),
                    new(points[ring,side],normal,Vector2.Zero),new(points[ring,(side+1)%sides],normal,Vector2.Zero));
            }
        }

        private void HorseMuzzle(LoftSection end,Vector3 across,int sides)
        {
            // Reuse the exact edge of the final section. The soft nose swells
            // toward -Z between the bridge and the two corners of the mouth.
            const float depth=.0165f;
            LoftVertex Skin(float u,float v,float relief=0)
            {
                var point=end.Centre+Vector3.Right*(u*end.Radius.X)-across*(v*end.Radius.Y)
                    +Vector3.Forward*(depth*(1-u*u-v*v)+relief);
                var du=Vector3.Right*end.Radius.X+Vector3.Back*(2*depth*u);
                var dv=-across*end.Radius.Y+Vector3.Back*(2*depth*v);
                return new(point,dv.Cross(du).Normalized(),new Vector2(u,v)*.5f+Vector2.One*.5f);
            }
            LoftVertex Dome(float r,float angle)=>Skin(r*Mathf.Cos(angle),-r*Mathf.Sin(angle));
            var skin=Get("473732","horse_coat");
            for(var i=0;i<sides;i++)
            {
                var a=Mathf.Tau*i/sides;var b=Mathf.Tau*(i+1)/sides;
                SmoothTriangle(skin,Skin(0,0),Dome(.25f,a),Dome(.25f,b));
                for(var ring=1;ring<4;ring++)
                {
                    var r=ring*.25f;var next=r+.25f;
                    SmoothTriangle(skin,Dome(r,a),Dome(next,a),Dome(next,b));
                    SmoothTriangle(skin,Dome(r,a),Dome(next,b),Dome(r,b));
                }
            }

            var rim=Get("392a24","horse_coat");
            var opening=Get("191512","dial");
            foreach(var side in new[]{-1f,1f})
            {
                // A flared rim with an oblique, recessed opening on each side.
                LoftVertex Nostril(float r,float a,float lift)
                {
                    var x=r*Mathf.Cos(a);var y=r*Mathf.Sin(a);
                    return Skin(side*(.565f+.219f*x-.035f*y),.13f+.27f*y-.066f*x,lift);
                }
                for(var i=0;i<16;i++)
                {
                    var a=Mathf.Tau*i/16;var b=Mathf.Tau*(i+1)/16;
                    var outer=Nostril(1,a,-.001f);var nextOuter=Nostril(1,b,-.001f);
                    var lip=Nostril(.82f,a,.0028f);var nextLip=Nostril(.82f,b,.0028f);
                    SmoothTriangle(rim,outer,lip,nextLip);
                    SmoothTriangle(rim,outer,nextLip,nextOuter);
                    SmoothTriangle(opening,lip,nextLip,Nostril(0,0,.0003f));
                }
            }
        }

        public void HorseNoseband()
        {
            // Follow the cross-section between the cheek and the muzzle. A
            // straight bar through the nose only exposed its two loose ends.
            var leather=Get("302a21","leather");
            var centre=new Vector3(0,-.229f,-.311f);
            var along=new Vector3(0,-.11f,-.14f).Normalized();
            var across=along.Cross(Vector3.Right);
            Vector3 Radial(float a)=>Vector3.Right*Mathf.Cos(a)+across*Mathf.Sin(a);
            Vector3 Edge(float a,float width,float lift)=>centre+along*width+
                Vector3.Right*(Mathf.Cos(a)*(.112f+lift))+across*(Mathf.Sin(a)*(.090f+lift));
            for(var i=0;i<24;i++)
            {
                var a=Mathf.Tau*i/24;var b=Mathf.Tau*(i+1)/24;
                const float w=.013f,t=.007f;
                Face(leather,Edge(a,-w,t),Edge(b,-w,t),Edge(b,w,t),Edge(a,w,t),Radial((a+b)*.5f));
                Face(leather,Edge(a,-w,t),Edge(b,-w,t),Edge(b,-w,-t),Edge(a,-w,-t),-along);
                Face(leather,Edge(a,w,t),Edge(b,w,t),Edge(b,w,-t),Edge(a,w,-t),along);
            }
        }

        private void SmoothTriangle(SurfaceTool st,LoftVertex a,LoftVertex b,LoftVertex c)
        {
            if((b.Point-a.Point).Cross(c.Point-a.Point).Dot(a.Normal+b.Normal+c.Normal)<0)(b,c)=(c,b);
            foreach(var vertex in new[]{a,c,b})
            {
                var tangent=Vector3.Right.Slide(vertex.Normal).Normalized();
                if(tangent.LengthSquared()<.01f)tangent=vertex.Normal.Cross(Vector3.Forward).Normalized();
                st.SetNormal(vertex.Normal);st.SetTangent(new Plane(tangent,1));st.SetUV(vertex.Uv);st.AddVertex(vertex.Point);
            }
            _expectedCorners+=3;_manualCorners+=3;
        }

        private void Face(SurfaceTool st,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 outward)
        {
            if((b-a).Cross(c-a).Dot(outward)<0)(b,d)=(d,b);
            Triangle(st,a,b,c,reverseWinding:true);Triangle(st,a,c,d,reverseWinding:true);
        }
    }
}
