using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // In the dry room the tea table straddles the firewood rack. A hook rail
    // and shoe bench fit to the right of the water tank, clear of the entry.
    private void BuildBanyaChanging(Node3D bath)
    {
        var dry = new Node3D { Name = "BathAnteroom" };
        bath.AddChild(dry);
        InteriorReflectionProbes.Add(dry, "BathDressingReflection", new(0, 1.28f, 1.41f),
            new(3.83f, 2.54f, 2.04f), .85f);

        using var honey = new RoofWork();
        using var amber = new RoofWork();
        using var trim = new RoofWork();
        using var iron = new RoofWork();
        using var brass = new RoofWork();
        using var pewter = new RoofWork();
        using var damson = new RoofWork();
        using var milk = new RoofWork();
        using var blue = new RoofWork();
        var up = Vector3.Up;
        var x = Vector3.Right;
        var z = Vector3.Back;
        void Board(Vector3 a, Vector3 b, Vector3 face, int index, float h = .149f)
        {
            var set = index % 5 is 1 or 3 ? amber : honey;
            set.Run(a,b,up*(h*.5f),face*.024f,
                (-1,0),(-1,.74f),(-.935f,1),(.93f,1),(1,.74f),(1,0));
        }
        // Mitred tongue-and-groove courses stop at both jambs and sit on
        // the dry face only. Both headers start above the moving leaves.
        for(int i=0;i<17;i++)
        {
            var y = .075f + i*.15f;
            Board(new(-1.90f,y,2.4f),new(1.9f,y,2.4f),-z,i);
            Board(new(-1.9f,y,.444f),new(-1.9f,y,2.376f),x,i+1);
            Board(new(1.90f,y,.444f),new(1.9f,y,.98f),-x,i+2);
            Board(new(1.9f,y,2.23f),new(1.90f,y,2.376f),-x,i+2);
            if(i>=14) Board(new(1.90f,y,.98f),new(1.9f,y,2.23f),-x,i+2);
            Board(new(-1.9f,y,.42f),new(0,y,.42f),z,i+2);
            Board(new(1.10f,y,.42f),new(1.90f,y,.42f),z,i);
            if(i>=14) Board(new(0,y,.42f),new(1.10f,y,.42f),z,i+2);
        }
        trim.Beam(new(-.1f,2.093f,.455f),new(1.2f,2.093f,.455f),up*.064f,z*.031f);
        foreach (var jamb in new[]{-.045f,1.145f})
            trim.Beam(new(jamb,0,.455f),new(jamb,2.03f,.455f),x*.044f,z*.03f);
        foreach (var jamb in new[]{.935f,2.275f})
            trim.Beam(new(1.855f,0,jamb),new(1.855f,2.12f,jamb),z*.043f,x*.025f);
        trim.Beam(new(1.855f,2.157f,.88f),new(1.855f,2.157f,2.33f),up*.054f,x*.025f);
        foreach (var at in new[]{.467f,2.35f})
            trim.Beam(new(-1.875f,2.49f,at),new(1.875f,2.49f,at),up*.06f,z*.028f);
        foreach (var at in new[]{-1.844f,1.844f})
            trim.Beam(new(at,2.49f,.495f),new(at,2.49f,2.322f),up*.06f,x*.035f);

        var mirror = AddVisualBox(dry,"BathMirror",new(.53f,.79f,.012f),new(-.53f,1.53f,.50f),"8a9287","glass");
        mirror.MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = new("84928a"), Metallic = .84f, Roughness = .18f, MetallicSpecular = .9f
        };
        mirror.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        foreach(float side in new[]{-1f,1f})
        {
            var y=1.53f+side*.417f;
            var edge=-.53f+side*.287f;
            trim.Beam(new(-.839f,y,.482f),new(-.221f,y,.482f),up*.022f,z*.038f);
            trim.Beam(new(edge,1.135f,.482f),new(edge,1.925f,.482f),x*.022f,z*.038f);
            brass.Beam(new(-.797f,y-side*.023f,.512f),new(-.263f,y-side*.023f,.512f),up*.004f,z*.004f);
            brass.Beam(new(edge-side*.023f,1.133f,.512f),new(edge-side*.023f,1.927f,.512f),x*.004f,z*.004f);
        }

        // Stable contacts are restricted to the tabletop and seat. The lower
        // storage, taps and doorway retain their original playable clearances.
        var table=FacilitySolid(dry,"BathTeaTable",new(.65f,.046f,1.055f),new(-1.542f,.735f,1.0125f),"836149","wood_furniture");
        table.MaterialOverride=MosqueFinish("walnut","f5d6b3");
        foreach(float end in new[]{.553f,1.48f})
        {
            foreach(float leg in new[]{-1.81f,-1.272f})
                blue.Beam(new(leg,0,end),new(leg,.712f,end),x*.028f,z*.028f);
            blue.Beam(new(-1.81f,.66f,end),new(-1.272f,.66f,end),z*.017f,up*.052f);
        }
        blue.Beam(new(-1.278f,.664f,.56f),new(-1.278f,.664f,1.48f),up*.048f,x*.019f);
        using var cloth=new RoofWork();
        cloth.Face(new(-1.868f,.761f,.482f),new(-1.214f,.761f,.482f),
            new(-1.214f,.761f,1.543f),new(-1.868f,.761f,1.543f),up);
        // Weighted creases around the tablecloth's two visible edges.
        void Skirt(Vector3 start, Vector3 line, Vector3 normal, int segments)
        {
            Vector3 At(int n,float drop)
            {
                var t=(float)n/segments;
                var flare=.017f+.012f*Mathf.Cos(29*t)+.014f*Mathf.Sin(51*t);
                return start+line*t+normal*flare*drop-up*drop*(.145f+.01f*Mathf.Cos(16*t)+.051f*Mathf.Pow(t,10));
            }
            for(int i=0;i<segments;i++)
                cloth.Face(At(i,0),At(i,1),At(i+1,1),At(i+1,0),normal);
        }
        Skirt(new(-1.214f,.761f,.482f),z*1.061f,x,42);
        Skirt(new(-1.868f,.761f,1.543f),x*.654f,z,28);
        cloth.Install(dry,"BathOilcloth","e3d3b6").MaterialOverride=PainterlyMaterialLibrary.ForColor("efe3c1","cloth_table",sheltered:true);

        var thermos=new Vector3(-1.69f,.761f,1.283f);
        blue.Turn(thermos,24,(0,.067f),(.022f,.071f),(.236f,.071f),(.26f,.061f),(.264f,.048f));
        pewter.Turn(thermos,24,(0,0),(0,.073f),(.019f,.073f),(.022f,.069f));
        pewter.Turn(thermos,24,(.25f,.066f),(.269f,.067f),(.272f,.052f),(.337f,.05f),(.342f,.046f),(.342f,0));
        iron.Turn(thermos,24,(.268f,.054f),(.276f,.054f));
        foreach(float h in new[]{.06f,.212f})
            iron.Beam(thermos+z*.065f+up*h,thermos+z*.115f+up*h,up*.012f,x*.013f);
        iron.Beam(thermos+z*.115f+up*.048f,thermos+z*.115f+up*.224f,z*.012f,x*.013f);

        using var glass=new RoofWork();
        using var tea=new RoofWork();
        var tumbler=new Vector3(-1.40f,.761f,1.13f);
        glass.Turn(tumbler,14,(0,0),(0,.031f),(.099f,.04f),(.106f,.04f),(.106f,.037f),(.014f,.029f),(.014f,0));
        tea.Turn(tumbler,14,(.015f,0),(.015f,.028f),(.078f,.034f),(.078f,0));
        var honeyPot=new Vector3(-1.588f,.761f,.968f);
        glass.Turn(honeyPot,20,(0,0),(.004f,.054f),(.012f,.06f),(.088f,.06f),(.103f,.047f),(.113f,.047f));
        tea.Turn(honeyPot,20,(.006f,.049f),(.015f,.056f),(.078f,.056f),(.078f,0));
        brass.Turn(honeyPot,20,(.106f,.05f),(.12f,.05f),(.124f,.043f),(.124f,0));
        glass.Install(dry,"BathFacetedGlass","cedcd4").MaterialOverride=new StandardMaterial3D
        {
            Transparency=BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor=new Color(.83f,.94f,.99f,.27f),
            Roughness=.105f, MetallicSpecular=.89f
        };
        tea.Install(dry,"BathTea","b0500f").MaterialOverride=new StandardMaterial3D { AlbedoColor=new("9f4210"),Roughness=.19f };

        // A rubbed Bakelite case, stacked wire grille, inset tuner and dial.
        var radio=new Vector3(-1.68f,.876f,.68f);
        var shell=AddVisualBox(dry,"BathRadio",new(.127f,.208f,.325f),radio,"3d291b","wood_furniture");
        shell.Mesh=MosqueJoineryBox(new(.127f,.208f,.325f),.017f);
        shell.MaterialOverride=HallPaint("4a3125");
        foreach(var side in new[]{-1f,1f})
        {
            var end=radio+z*(side*.12f);
            iron.Beam(end-up*.115f,end-up*.1f,z*.017f,x*.039f);
            pewter.Beam(end+up*.10f,end+up*.139f,z*.006f,x*.012f);
        }
        iron.Beam(radio+up*.139f-z*.126f,radio+up*.139f+z*.126f,up*.009f,x*.012f);
        var front=radio+x*.064f;
        iron.Beam(front-z*.145f,front+z*.145f,x*.003f,up*.086f);
        for(int i=0;i<13;i++)
        {
            var at=front+up*(.018f-i*.008f)+x*.005f;
            brass.Beam(at-z*.138f,at+z*.138f,x*.002f,up*.0013f);
        }
        var scale=front+x*.005f+up*.056f;
        milk.Beam(scale-z*.134f,scale+z*.075f,x*.002f,up*.023f);
        for(int i=0;i<27;i++)
        {
            var tick=scale+z*(-.128f+i*.0076f)+x*.0025f;
            iron.Beam(tick,tick+up*(i%5==0 ? .019f : .01f),z*.0007f,x*.0007f);
        }
        damson.Beam(scale+z*.026f+x*.003f-up*.02f,scale+z*.026f+x*.003f+up*.02f,x*.001f,z*.001f);
        var knob=DiscoveryCylinder(dry,"BathTuningKnob",.025f,.028f,.022f,scale+z*.108f+x*.01f,"c29e64");
        knob.RotationDegrees=new(0,0,-90);
        knob.MaterialOverride=HallPaint("d6b570",.58f);

        var seat=FacilitySolid(dry,"BathChangingBench",new(1.226f,.055f,.38f),new(1.09f,.425f,2.174f),"ad835e","wood_furniture");
        seat.Mesh=MosqueJoineryBox(new(1.226f,.055f,.38f),.014f);
        seat.MaterialOverride=MosqueFinish("walnut","ffdab0",1.33f);
        foreach(var leg in new[]{.58f,1.60f})
        {
            trim.Beam(new(leg,0,2.174f),new(leg,.398f,2.174f),x*.028f,z*.144f);
            trim.Beam(new(leg,.22f,2.16f),new(leg+(1.09f-leg)*.39f,.373f,2.16f),z*.032f,new(leg<1 ? .015f : -.015f,-.015f,0));
        }
        trim.Beam(new(.58f,.33f,2.184f),new(1.6f,.33f,2.184f),up*.037f,z*.019f);
        trim.Beam(new(.465f,1.87f,2.35f),new(1.744f,1.87f,2.35f),up*.051f,z*.026f);
        foreach(float hook in new[]{.53f,.82f,1.10f,1.38f,1.67f})
        {
            iron.Beam(new(hook,1.88f,2.327f),new(hook,1.81f,2.24f),x*.012f,up*.011f);
            iron.Beam(new(hook,1.81f,2.24f),new(hook,1.86f,2.215f),x*.012f,up*.012f);
            brass.Turn(new(hook,1.86f,2.215f),10,(-.012f,.008f),(0,.016f),(.014f,.006f),(.015f,0));
        }
        ChangingGarments(dry,damson,brass);
        ChangingPendant(bath,iron,brass);
        ChangingRunner(dry,milk,damson,blue);
        honey.Install(dry,"DryLiningA","dfa46b").MaterialOverride=BathTimber("997b5b",.66f,0);
        amber.Install(dry,"DryLiningB","ce9764").MaterialOverride=BathTimber("917554",.63f,0);
        trim.Install(dry,"DryJoinery","70472e").MaterialOverride=BathTimber("684f36",.57f,0);
        iron.Install(dry,"ForgedHooks","30271e").MaterialOverride=HallPaint("392e25",.44f);
        brass.Install(dry,"BrassDetails","cdb37b").MaterialOverride=HallPaint("d0a360",.6f);
        pewter.Install(dry,"NickelTrim","c3bfaf").MaterialOverride=HallPaint("c3bfaf",.78f);
        damson.Install(dry,"RedStripes","b65643").MaterialOverride=HallPaint("964838");
        milk.Install(dry,"CreamStripes","ece4c9").MaterialOverride=HallPaint("e5d4b8");
        blue.Install(dry,"PaintedDetails","30645c").MaterialOverride=HallPaint("39635b",.14f);
        foreach(var mesh in FindDescendants<GeometryInstance3D>(dry)) mesh.VisibilityRangeEnd=13;
    }

    private void ChangingPendant(Node3D bath, RoofWork iron, RoofWork brass)
    {
        var at=new Vector3(0,2.18f,1.36f);
        iron.Turn(at,16,(.33f,0),(.33f,.044f),(.362f,.071f),(.37f,.071f),(.37f,0));
        iron.Turn(at,12,(.098f,.023f),(.153f,.024f),(.161f,.006f),(.336f,.006f));
        iron.Turn(at,32,(.015f,.205f),(.039f,.193f),(.111f,.048f),(.122f,.026f),(.122f,0));
        brass.Turn(at,32,(.017f,.206f),(.009f,.204f),(.011f,.2f),(.032f,.188f),(.10f,.047f),(.1f,.025f));
        brass.Turn(at,16,(.048f,.022f),(.085f,.029f),(.109f,.029f));
        using var bulb=new RoofWork();
        bulb.Turn(Vector3.Zero,20,(-.043f,0),(-.04f,.017f),(-.026f,.035f),(-.009f,.041f),
            (.008f,.041f),(.024f,.033f),(.044f,.021f),(.055f,.022f),(.055f,0));
        var opal=bulb.Install(bath,"BathChangingLampBulb","fbe7b9");
        opal.Position=at;
        opal.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        opal.MaterialOverride=new StandardMaterial3D { AlbedoColor=new("fff1c8"),EmissionEnabled=true,
            Emission=new("ffbd62"),EmissionEnergyMultiplier=3.1f,Roughness=.35f };
        var light=new OmniLight3D
        {
            Name="BathChangingLamp",Position=at-Vector3.Up*.05f,LightColor=new("ffd69e"),
            LightEnergy=1.08f,LightSize=.11f,OmniRange=3.48f,ShadowEnabled=true,
            LightSpecular=.3f,ShadowBias=.026f
        };
        bath.AddChild(light);_facilityLights.Add(light);
    }

    private static void ChangingRunner(Node3D dry,RoofWork milk,RoofWork red,RoofWork green)
    {
        // The narrow cotton runner clears the threshold. Inset coloured weft
        // strips and short tassels continue right to the exposed ends.
        AddVisualBox(dry,"BathRunner",new(2.42f,.006f,.744f),new(.271f,.004f,1.27f),
            "d5b188","carpet").MaterialOverride=PainterlyMaterialLibrary.ForColor("d5bd98","carpet",sheltered:true);
        foreach (var side in new[]{-1,1})
        {
            for(int i=0;i<8;i++)
            {
                float u=.271f+(1.196f-i*.017f)*side;
                var strip=(i%4) switch {0=>milk,1=>green,_=>red};
                strip.Beam(new(u,.008f,.898f),new(u,.008f,1.642f),Vector3.Right*(i%4==2 ? .007f : .004f),Vector3.Up*.001f);
            }
            for(int i=0;i<83;i++)
            {
                float zz=.905f+i*.0089f;
                milk.Beam(new(.271f+side*1.21f,.004f,zz),new(.271f+side*(1.243f+.012f*Mathf.Sin(7*i)),.003f,zz+.006f*Mathf.Sin(2*i)),
                    Vector3.Up*.0014f,Vector3.Back*.002f);
            }
        }
        // A pair of rubber slippers tucked underneath the seat.
        using var shoes=new RoofWork();
        foreach (var side in new[]{-1,1})
        {
            Vector3 Point(float u,float y,float v)=>new(1.13f+.084f*side+u+.14f*side*v,y,2.13f+v);
            for(int i=0;i<24;i++)
            {
                Vector3 Rim(int j,float y)
                {
                    float a=j*Mathf.Tau/24;
                    return Point(.057f*Mathf.Cos(a)*(1+.12f*Mathf.Sin(a)),y,.135f*Mathf.Sin(a));
                }
                shoes.Face(Rim(i,.003f),Rim(i+1,.003f),Rim(i+1,.021f),Rim(i,.021f),Rim(i,.003f)-Point(0,.003f,0));
                var centre=Point(0,.021f,0);
                shoes.Face(centre,Rim(i,.021f),Rim(i+1,.021f),centre,Vector3.Up);
            }
            Vector3 Band(int j,float v)
            {
                float a=j*Mathf.Pi/12;
                return Point(.058f*Mathf.Cos(a),.02f+.061f*Mathf.Sin(a),v);
            }
            for(int i=0;i<12;i++)
                shoes.Face(Band(i,.018f),Band(i+1,.018f),Band(i+1,.089f),Band(i,.089f),
                    Band(i,.018f)-Point(0,.02f,.018f));
        }
        var shoeMat=HallPaint("354241");
        shoeMat.CullMode=BaseMaterial3D.CullModeEnum.Disabled;
        shoes.Install(dry,"RubberSlides","354241").MaterialOverride=shoeMat;
    }

    private static void ChangingGarments(Node3D dry,RoofWork red,RoofWork brass)
    {
        using var towel=new RoofWork();
        using var jacket=new RoofWork();
        using var seam=new RoofWork();
        // Gather at the peg, flare at the hem. All three red stripes follow
        // the creases themselves rather than hanging in front of the towel.
        Vector3 Linen(int n,float t)
        {
            float u=n/20f-1;
            return new(1.38f+u*(.019f+.183f*Mathf.Sqrt(t))+.019f*Mathf.Sin(t*4),
                1.86f-t*(.79f+.065f*u+.017f*Mathf.Cos(u*7)),
                2.213f-.042f*t+.025f*Mathf.Sin(u*13+t*3)+.011f*Mathf.Sin(u*21+t*7));
        }
        float[] bands=[0,.05f,.19f,.43f,.65f,.786f,.804f,.839f,.871f,.906f,.923f,1];
        for(int i=0;i<40;i++)
        for(int j=1;j<bands.Length;j++)
        {
            var a=bands[j-1];var b=bands[j];
            (j is 6 or 8 or 10 ? red : towel).Face(Linen(i,a),Linen(i+1,a),Linen(i+1,b),Linen(i,b),Vector3.Forward);
        }
        towel.Install(dry,"BathDryTowel","e6d9bb").MaterialOverride=PainterlyMaterialLibrary.ForColor("f9ebce","cloth_towel",sheltered:true);
        // Uneven hanging work jacket. Sleeve axes sag inwards from the
        // shoulders and overlap the body near the pocket openings.
        void Drape(int side,params (float Height,float Axis,float Radius,float Front,float Depth)[] profile)
        {
            Vector3 Point(int i,int r)
            {
                float a=i*Mathf.Tau/28;
                var section=profile[r];
                float f=1+.09f*Mathf.Sin(6*a+.41f*r)+.05f*Mathf.Cos(9*a-.3f*r);
                return new(.82f+side*section.Axis+Mathf.Cos(a)*section.Radius*f,
                    section.Height+.017f*Mathf.Cos(3*a+side)+.014f*side,
                    section.Front+Mathf.Sin(a)*section.Depth*f);
            }
            for(int r=1;r<profile.Length;r++)
            for(int i=0;i<28;i++)
            {
                var a=(i+.5f)*Mathf.Tau/28;
                var fabric=r==profile.Length-1||r==2?seam:jacket;
                fabric.Face(Point(i,r-1),Point(i+1,r-1),Point(i+1,r),Point(i,r),
                    new(Mathf.Cos(a),0,Mathf.Sin(a)));
            }
        }
        Drape(0,(1.89f,0,.03f,2.224f,.024f),(1.835f,0,.066f,2.212f,.055f),
            (1.773f,0,.118f,2.211f,.086f),(1.70f,0,.193f,2.214f,.089f),
            (1.52f,0,.176f,2.21f,.091f),(1.345f,0,.17f,2.198f,.088f),
            (1.16f,0,.183f,2.21f,.086f),(.985f,0,.201f,2.208f,.089f),(.958f,0,.20f,2.207f,.091f));
        foreach(int side in new[]{-1,1})
            Drape(side,(1.73f,.13f,.017f,2.19f,.025f),(1.68f,.18f,.064f,2.175f,.074f),
                (1.57f,.189f,.072f,2.153f,.077f),(1.33f,.20f,.061f,2.14f,.061f),
                (1.24f,.194f,.065f,2.13f,.067f),(1.179f,.19f,.061f,2.12f,.06f),
                (1.056f,.172f,.054f,2.088f,.061f),(.997f,.171f,.055f,2.09f,.056f));
        seam.Beam(new(.815f,.98f,2.10f),new(.803f,1.775f,2.115f),Vector3.Right*.013f,Vector3.Back*.007f);
        for(int i=0;i<5;i++)
            brass.Turn(new(.808f,1.102f+.134f*i,2.098f+i*.0022f),10,(-.008f,.005f),(0,.011f),(.01f,.005f));
        jacket.Install(dry,"BathWorkJacket","453933").MaterialOverride=PainterlyMaterialLibrary.ForColor("574640","cloth",sheltered:true);
        seam.Install(dry,"BathCuffs","332d25").MaterialOverride=PainterlyMaterialLibrary.ForColor("41332f","cloth",sheltered:true);
    }
}
