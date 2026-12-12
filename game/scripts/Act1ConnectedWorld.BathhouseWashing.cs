using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // One shared wet room. Leave the line x=.55 open from the door to the
    // window, including the standing position needed to close the door again.
    private void BuildBanyaWashing(Node3D bath)
    {
        InteriorReflectionProbes.Add(bath, "BathWetReflection", new(0,1.31f,-1.06f),
            new(3.82f,2.6f,2.69f), .68f);
        using var straw = new RoofWork();
        using var amber = new RoofWork();
        using var dark = new RoofWork();
        using var scrubbed = new RoofWork();
        using var damp = new RoofWork();
        using var iron = new RoofWork();

        // Sections are swept along the grain. A real bevel takes a narrow
        // highlight from the wall lamp on the lip of every board.
        void Board(RoofWork finish, Vector3 start, Vector3 end, Vector3 wide, Vector3 thick)
        {
            float u = 1 - Mathf.Min(.36f,.004f / wide.Length());
            float v = 1 - Mathf.Min(.65f,.004f / thick.Length());
            finish.Run(start,end,wide,thick,(-u,-1),(u,-1),(1,-v),(1,v),
                (u,1),(-u,1),(-1,v),(-1,-v));
        }
        var x = Vector3.Right;
        var y = Vector3.Up;
        var z = Vector3.Back;
        void Panel(Vector3 origin, Vector3 axis, Vector3 inward, float width,
            float bottom, float top, int count, bool smoked = false)
        {
            float pitch = width/count;
            for (int i=0;i<count;i++)
            {
                var centre = origin+axis*((i+.5f)*pitch)+inward*.0095f;
                var timber = smoked ? dark : i%5 is 1 or 3 ? amber : straw;
                void Plank(RoofWork mat,float lo,float hi) =>
                    Board(mat,centre+y*lo,centre+y*hi,axis*(pitch*.5f-.001f),inward*.0095f);
                if (bottom < .47f) Plank(dark,bottom,.47f);
                Plank(timber,Mathf.Max(bottom,.47f),top);
            }
        }

        // Each opening gets its own header and sill courses. The partition
        // face stops outside the inner leaf and the west heat shield stays bare.
        Panel(new(-1.88f,0,-2.4f),x,z,.39f,0,2.53f,3,true);
        Panel(new(-1.49f,0,-2.4f),x,z,.38f,0,1.89f,3,true);
        Panel(new(-1.49f,0,-2.4f),x,z,.38f,2.20f,2.53f,3,true);
        Panel(new(-1.11f,0,-2.4f),x,z,1.475f,0,2.53f,10);
        Panel(new(.365f,0,-2.4f),x,z,.57f,0,1.49f,4);
        Panel(new(.365f,0,-2.4f),x,z,.57f,1.96f,2.53f,4);
        Panel(new(.935f,0,-2.4f),x,z,.945f,0,2.53f,7);
        Panel(new(1.9f,0,-2.4f),z,-x,2.66f,0,2.53f,19);
        Panel(new(-1.9f,0,-2.4f),z,x,.63f,0,2.53f,5,true);
        Panel(new(-1.9f,0,-.415f),z,x,.675f,0,2.53f,5,true);
        Panel(new(-1.88f,0,.28f),x,-z,1.79f,0,2.53f,12);
        Panel(new(1.17f,0,.28f),x,-z,.71f,0,2.53f,5);
        Panel(new(-.09f,0,.28f),x,-z,1.26f,2.12f,2.53f,9);
        foreach (float h in new[]{.47f,2.465f})
        {
            Board(dark,new(-1.88f,h,-2.366f),new(1.88f,h,-2.366f),y*.026f,z*.015f);
            Board(dark,new(1.866f,h,-2.35f),new(1.866f,h,.25f),y*.026f,x*.015f);
        }

        // A deep return on all four sides connects the tiny window's
        // recessed sash to the face of the aspen lining. Keep the centre
        // unobstructed for the condensation observation from the passage.
        foreach (float side in new[]{-1f,1f})
        {
            float jamb=.65f+side*.306f,head=1.725f+side*.257f;
            Board(amber,new(jamb,1.50f,-2.406f),new(jamb,1.95f,-2.406f),x*.031f,z*.046f);
            Board(amber,new(.305f,head,-2.406f),new(.995f,head,-2.406f),y*.032f,z*.046f);
            Board(dark,new(.29f,head+side*.026f,-2.353f),new(1.01f,head+side*.026f,-2.353f),y*.011f,z*.015f);
        }
        Board(scrubbed,new(.279f,1.411f,-2.361f),new(1.021f,1.411f,-2.361f),y*.025f,z*.082f);
        foreach (float at in new[]{-.29f,-1.89f})
            dark.Beam(new(-1.88f,2.50f,at),new(1.88f,2.50f,at),y*.05f,z*.072f);

        // The small duckboard stands on two runners. Its smooth shared
        // contact stops below the door's sweep, not under each individual slat.
        const float matTop = .029f;
        for(int i=0;i<9;i++)
        {
            float centre = -.278f+i*.119f;
            Board(i%3==0?amber:damp,new(centre,.019f,-2.04f),new(centre,.019f,-.946f),x*.055f,y*.010f);
        }
        foreach(float at in new[]{-1.942f,-1.04f})
            dark.Beam(new(-.33f,.0045f,at),new(.726f,.0045f,at),y*.0045f,z*.039f);
        void Support(string name,Vector3 centre,Vector3 size)
        {
            var body = new StaticBody3D { Name=name,Position=centre,CollisionLayer=2,CollisionMask=0 };
            body.AddChild(new CollisionShape3D { Name="Contact",Shape=new BoxShape3D { Size=size } });
            body.SetMeta("facilityContact",true);
            body.SetMeta("collisionOwner","act1-exterior-architecture");
            bath.AddChild(body);
            _facilityBodies.Add(body);
        }
        Support("BathDuckboard",new(.198f,matTop*.5f,-1.493f),new(1.062f,matTop,1.094f));

        // Two independent frames share their middle uprights. Upper slats
        // carry the enamel basin and coopered tub. The step below takes feet.
        foreach (float station in new[]{-2.215f,-1.26f,-.447f})
        {
            foreach(float at in new[]{1.053f,1.378f,1.804f})
                Board(dark,new(at,0,station),new(at,at<1.2f?.355f:.770f,station),x*.034f,z*.034f);
            dark.Beam(new(1.023f,.3875f,station),new(1.344f,.3875f,station),y*.0325f,z*.035f);
            dark.Beam(new(1.344f,.8025f,station),new(1.85f,.8025f,station),y*.0325f,z*.035f);
        }
        foreach(var (a,b,h,n) in new[]{(.995f,1.342f,.46f,3),(1.35f,1.87f,.875f,5)})
        {
            float pitch=(b-a)/n;
            // Keep the near corner clear of the 1.10 m door as it starts
            // to swing into the room, including the edge of its handle.
            float end=n==3?-.405f:-.19f;
            for(int i=0;i<n;i++)
            {
                float centre=a+(i+.5f)*pitch;
                Board(i==1?straw:scrubbed,new(centre,h-.02f,-2.30f),new(centre,h-.02f,end),x*(pitch*.5f-.004f),y*.02f);
            }
            Board(amber,new(a+.011f,h-.077f,-2.3f),new(a+.011f,h-.077f,end),x*.010f,y*.037f);
            Support(n==3?"BathWashBench":"BathPolokUpper",new((a+b)*.5f,h*.5f,(end-2.30f)*.5f),new(b-a,h,2.30f+end));
        }
        foreach (float h in new[]{1.18f,1.34f})
            Board(straw,new(1.829f,h,-2.30f),new(1.829f,h,-.188f),y*.056f,x*.022f);
        foreach (float at in new[]{-2.22f,-1.28f,-.27f})
            dark.Beam(new(1.866f,1.12f,at),new(1.866f,1.4f,at),x*.015f,z*.026f);

        // Soap dish on the small shelf above the backrest.
        Board(amber,new(1.785f,1.419f,-.655f),new(1.785f,1.419f,-.33f),x*.094f,y*.013f);
        var dish=AddVisualBox(bath,"BathSoapDish",new(.105f,.016f,.153f),new(1.764f,1.44f,-.49f),"74978c","enamel");
        dish.Mesh=RuralPropGeometry.InteriorBox(new(.105f,.016f,.153f),"wood_furniture");
        var soap=AddVisualBox(bath,"BathSoapBar",new(.065f,.036f,.1f),new(1.764f,1.466f,-.49f),"efddb3","paper",7);
        soap.Mesh=RuralPropGeometry.InteriorBox(new(.065f,.036f,.1f),"wood_furniture");

        WashingVessels(bath,iron,damp,scrubbed);
        WashingLamp(bath,iron);
        void Timber(RoofWork work,Node3D room,string name,string colour,float rough)
        {
            var mesh=work.Install(room,name,colour,"wood_bath_light");
            mesh.MaterialOverride=BathTimber(colour,rough,1);
            mesh.VisibilityRangeEnd=18;
        }
        Timber(straw,bath,"BathSteamRoomLining","be9f78",.58f);
        Timber(amber,bath,"BathSteamAmberBoards","b09068",.45f);
        Timber(dark,bath,"BathSteamDampPlinth","6c482e",.36f);
        Timber(scrubbed,bath,"BathPolokSlats","caa981",.32f);
        Timber(damp,bath,"BathWetFloorSlats","9a643d",.23f);
        var bands=iron.Install(bath,"BathTubHoopsAndLampCage","3c3530","metal");
        bands.MaterialOverride=new StandardMaterial3D { AlbedoColor=new("574739"),Metallic=.72f,Roughness=.36f };
        bands.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        bands.VisibilityRangeEnd=16;
    }

    private static void WashingVessels(Node3D bath,RoofWork hardware,RoofWork staves,RoofWork birch)
    {
        // Profiled, rolled lip with two separately coloured glazed faces.
        var basin = new Node3D { Name="BathWashBasin",Position=new(1.59f,.875f,-.98f) };
        bath.AddChild(basin);
        using var outer=new RoofWork();
        using var inner=new RoofWork();
        outer.Turn(Vector3.Zero,36,(0,0),(0,.143f),(.005f,.162f),(.014f,.175f),(.038f,.189f),
            (.142f,.217f),(.164f,.225f),(.171f,.233f));
        var blue=outer.Install(basin,"BathBasinBlueEnamel","466877","enamel");
        blue.MaterialOverride=new StandardMaterial3D { AlbedoColor=new("476a80"),Roughness=.23f,Metallic=.19f };
        inner.Turn(Vector3.Zero,36,(.171f,.228f),(.161f,.22f),(.14f,.212f),(.038f,.184f),
            (.018f,.168f),(.009f,.143f),(.009f,0));
        var bowl=inner.Install(basin,"Bowl","dfdecc","enamel");
        UseBathBasinEnamel(bowl);
        hardware.Turn(basin.Position,36,(.166f,.228f),(.17f,.238f),(.177f,.237f),(.18f,.232f),
            (.176f,.226f),(.17f,.225f),(.166f,.228f));

        var oak=new Node3D { Name="BathOakTub",Position=new(1.61f,.875f,-1.85f) };
        bath.AddChild(oak);
        // Twenty individual stave aprons run between the two iron hoops.
        // The narrow dark gaps open only as far as the continuous inner wall.
        staves.Turn(oak.Position,20,(0,0),(0,.165f),(.33f,.197f),(.33f,.183f),(.024f,.15f),(.024f,0));
        for(int i=0;i<20;i++)
        {
            float angle=(i+.5f)*Mathf.Tau/20;
            var r=RoofRadial(angle);
            var side=RoofRadial(angle+Mathf.Pi*.5f);
            var a=oak.Position+r*.165f;
            var b=oak.Position+r*.197f+Vector3.Up*.33f;
            var planks=i%3==0?birch:staves;
            planks.Face(a-side*.025f,a+side*.025f,b+side*.030f,b-side*.030f,r);
            planks.Face(b-side*.030f,b+side*.030f,b+side*.030f-r*.014f,b-side*.030f-r*.014f,Vector3.Up);
            if(i%10==0)
            {
                var cap=b+Vector3.Up*.045f;
                planks.Run(b,cap,side,r,(-.026f,0),(.026f,0),(.026f,-.017f),(-.026f,-.017f));
            }
        }
        foreach(float height in new[]{.056f,.259f})
        {
            float radius=.17f+height*.097f;
            var centre=oak.Position+Vector3.Up*height;
            hardware.Turn(centre,32,(-.018f,radius-.009f),(-.015f,radius),(.015f,radius+.003f),
                (.018f,radius-.006f));
            for(int i=0;i<12;i++)
            {
                var pin=centre+RoofRadial(i*Mathf.Tau/12)*(radius+.0015f);
                hardware.Turn(pin,6,(-.005f,0),(0,.0055f),(.005f,0));
            }
        }
        var wet = new StandardMaterial3D
        {
            AlbedoColor=new Color(.18f,.295f,.32f,.66f),Transparency=BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness=.105f,Metallic=.13f,MetallicSpecular=.8f
        };
        void Water(Node3D parent,float radius,float height)
        {
            using var sheet=new RoofWork();
            sheet.Turn(Vector3.Zero,36,(height+.002f,radius),(height,radius-.008f),(height,0));
            var water=sheet.Install(parent,"Water","57858b","glass");
            water.MaterialOverride=wet;
            water.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        }
        Water(oak,.17f,.241f);
        Water(basin,.193f,.078f);

        // One close-range batch of beads shrinking away from the splash.
        // On lower presets the same wet response comes from the slat material.
        if (!GraphicsQuality.Low)
        {
            using var drops=new RoofWork();
            var rng=new RandomNumberGenerator { Seed=163712 };
            foreach(var (edge,height,near) in new[]{(.999f,.46f,-.46f),(1.354f,.875f,-.26f)})
            {
                for(int n=0;n<37;n++)
                {
                    float at=rng.RandfRange(-2.218f,near);
                    float radius=rng.RandfRange(.002f,.006f);
                    var centre=new Vector3(edge+rng.RandfRange(.013f,.074f),height,at);
                    drops.Turn(centre,6,(0,radius),(.45f*radius,.84f*radius),(.74f*radius,0));
                    if(n%4==0)
                        drops.Turn(new(edge-.003f,height-.024f,at),6,(-.008f,0),(-.003f,radius),(.009f,0));
                }
            }
            var beads=drops.Install(bath,"BathBenchDroplets","cad3d9","glass");
            beads.MaterialOverride=wet;
            beads.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
            beads.VisibilityRangeEnd=3.5f;
        }

        // A carved scoop rests across the rim. Its hollow bowl is separate so
        // the owner can animate the entire ladle with a single local transform.
        var ladle=new Node3D { Name="BathTubLadle",Position=new(1.53f,1.157f,-1.817f),
            RotationDegrees=new(-13,-12,9) };
        bath.AddChild(ladle);
        using var scoop=new RoofWork();
        scoop.Turn(Vector3.Zero,24,(-.049f,0),(-.049f,.047f),(-.044f,.067f),(-.026f,.08f),
            (.04f,.092f),(.046f,.089f),(.046f,.083f),(-.019f,.072f),(-.035f,.055f),(-.035f,0));
        var handleA=new Vector3(.052f,.015f,-.052f);
        var handleB=new Vector3(.244f,.233f,-.203f);
        var normal=(handleB-handleA).Normalized();
        var axis=normal.Cross(Vector3.Up).Normalized();
        var depth=normal.Cross(axis).Normalized();
        scoop.Run(handleA,handleB,axis,depth,(-.023f,-.01f),(.023f,-.01f),(.029f,0),
            (.023f,.01f),(-.023f,.01f),(-.029f,0));
        var cup=scoop.Install(ladle,"BathTubLadleBowl","ca9659","wood_furniture");
        cup.VisibilityRangeEnd=15;
    }

    private void WashingLamp(Node3D bath,RoofWork guard)
    {
        var centre=new Vector3(1.81f,1.99f,-1.1f);
        bath.AddChild(new MeshInstance3D
        {
            Name="BathWetLampGlobe",Position=centre,
            Mesh=new SphereMesh {Radius=.076f,Height=.268f,RadialSegments=24,Rings=12},
            MaterialOverride=new StandardMaterial3D {AlbedoColor=new("ffdea3"),EmissionEnabled=true,
                Emission=new("ffbd64"),EmissionEnergyMultiplier=2.3f,Roughness=.46f},
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
        });
        // The wire cage follows an oval opal diffuser, including its two end caps.
        foreach(int sign in new[]{-1,1})
        {
            var end=centre+Vector3.Up*(sign*.135f);
            guard.Turn(end,20,(-.014f,0),(-.014f,.052f),(.012f,.052f),(.012f,0));
            guard.Beam(end,end+Vector3.Right*.07f,Vector3.Back*.034f,Vector3.Up*.009f);
        }
        foreach(float level in new[]{-.082f,0f,.082f})
        {
            float r=level==0?.089f:.076f;
            guard.Turn(centre+Vector3.Up*level,24,(-.004f,r-.008f),(-.004f,r),(.004f,r),(.004f,r-.008f),(-.004f,r-.008f));
        }
        for(int i=0;i<7;i++)
        {
            float angle=1.6f+i*.51f;
            var dir=RoofRadial(angle);
            var tangent=RoofRadial(angle+Mathf.Pi*.5f);
            Vector3 Rib(float h,float r)=>centre+Vector3.Up*h+dir*r;
            foreach(int sign in new[]{-1,1})
            {
                var mid=Rib(sign*.082f,.071f);
                guard.Beam(Rib(0,.085f),mid,tangent*.003f,dir*.003f);
                guard.Beam(mid,Rib(sign*.132f,.045f),tangent*.003f,dir*.003f);
            }
        }
        var lamp=new OmniLight3D
        {
            Name="BathShieldedWetLamp",Position=new(1.58f,1.99f,-1.10f),LightColor=new("ffd095"),
            LightEnergy=.61f,LightSpecular=.26f,OmniRange=4.2f,LightSize=.14f,
            ShadowEnabled=GraphicsQuality.Preset=="high",ShadowBias=.03f
        };
        bath.AddChild(lamp);
        lamp.AddToGroup(GraphicsQuality.SoftShadowLampGroup);
        _facilityLights.Add(lamp);

        // A broad, cool return from the high glass gives the ironwork and
        // the silhouette a readable edge even with the bulb switched off.
        var sky = new OmniLight3D {
            Name="BathWindowReturn", Position=new(.28f,1.84f,-2.14f),
            LightColor=new("98bedb"), LightEnergy=VillageSeason.IsNight(false)?.52f:.84f,
            OmniRange=3.38f, OmniAttenuation=.71f, LightSpecular=.18f, ShadowEnabled=false,
            DistanceFadeEnabled=true,DistanceFadeBegin=7,DistanceFadeLength=4 };
        bath.AddChild(sky);
        _facilityLights.Add(sky);
    }
}
