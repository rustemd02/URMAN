using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Geometry is in the yard parcel's frame. The old contact names, opening
    // sizes and threshold datum still own the saved door and pane interactions.
    private void BuildBanyaShell(Node3D bath, float footingDepth)
    {
        FacilitySolid(bath, "BathStoneFoundation", new(4.18f, footingDepth, 5.18f), new(0, -footingDepth * .5f - .015f, 0), "67665b", "stone");
        UseLocalBathTimber(FacilitySolid(bath, "BathFloor", new(4, .06f, 5), new(0, -.03f, 0), "5a4634", "wood_bath_light"));
        FacilitySolid(bath, "BathCeiling", new(4, .10f, 5), new(0, 2.60f, 0), "2c231b", "wood");
        FacilitySolid(bath, "BathWestWall", new(.20f, 2.60f, 5), new(-2, 1.30f, 0), "3a2e24", "wood");
        FacilitySolid(bath, "BathFrontWall", new(4, 2.60f, .20f), new(0, 1.30f, 2.5f), "3a2e24", "wood");
        FacilitySolid(bath, "BathEastWallBack", new(.20f, 2.60f, 3.48f), new(2, 1.30f, -.76f), "3a2e24", "wood");
        FacilitySolid(bath, "BathEastWallFront", new(.20f, 2.60f, .27f), new(2, 1.30f, 2.365f), "3a2e24", "wood");
        FacilitySolid(bath, "BathEastDoorLintel", new(.20f, .48f, 1.25f), new(2, 2.36f, 1.605f), "3a2e24", "wood");
        FacilitySolid(bath, "BathRearBelowWindow", new(4, 1.50f, .20f), new(0, .75f, -2.5f), "3a2e24", "wood");
        FacilitySolid(bath, "BathRearAboveWindowHigh", new(4, .435f, .20f), new(0, 2.3825f, -2.5f), "3a2e24", "wood");
        FacilitySolid(bath, "BathVentWallLeft", new(.54f, .24f, .20f), new(-1.73f, 2.045f, -2.5f), "3a2e24", "wood");
        FacilitySolid(bath, "BathVentWallRight", new(1.515f, .24f, .20f), new(-.3825f, 2.045f, -2.5f), "3a2e24", "wood");
        FacilitySolid(bath, "BathRearWindowLeft", new(2.375f, .425f, .20f), new(-.8125f, 1.7125f, -2.5f), "3a2e24", "wood");
        FacilitySolid(bath, "BathRearWindowRight", new(1.075f, .665f, .20f), new(1.4625f, 1.8325f, -2.5f), "3a2e24", "wood");
        FacilitySolid(bath, "BathRearWindowHeader", new(.55f, .215f, .20f), new(.65f, 2.0575f, -2.5f), "3a2e24", "wood");
        FacilityWindow(bath, "BathWindow", new(.65f, 1.725f, -2.49f), new(.55f, .45f));
        var glazing = bath.GetNode<MeshInstance3D>("BathWindow/Glass");
        glazing.MaterialOverride = new StandardMaterial3D {
            AlbedoColor=new(.44f,.60f,.66f,.49f), Roughness=.36f,MetallicSpecular=.19f,
            Transparency=BaseMaterial3D.TransparencyEnum.Alpha,CullMode=BaseMaterial3D.CullModeEnum.Disabled };
        UseLocalBathTimber(FacilitySolid(bath, "BathPartitionLeft", new(2, 2.55f, .14f), new(-1, 1.275f, .35f), "4b3b2c", "wood_bath_light"));
        UseLocalBathTimber(FacilitySolid(bath, "BathPartitionRight", new(.90f, 2.55f, .14f), new(1.55f, 1.275f, .35f), "4b3b2c", "wood_bath_light"));
        UseLocalBathTimber(FacilitySolid(bath, "BathPartitionLintel", new(1.10f, .50f, .14f), new(.55f, 2.30f, .35f), "4b3b2c", "wood_bath_light"));

        using var joinery = new RoofWork();
        using var trim = new RoofWork();
        using var tin = new RoofWork();
        using var iron = new RoofWork();
        using var snow = new RoofWork();
        using var rafters = new RoofWork();
        using var sheet = new RoofWork();
        using var check = new RoofWork();
        var x = Vector3.Right;
        var y = Vector3.Up;
        var z = Vector3.Back;
        void Block(RoofWork finish, Vector3 centre, Vector3 dimensions)
        {
            var half = dimensions * .5f;
            finish.Beam(centre-y*half.Y, centre+y*half.Y, x*half.X, z*half.Z);
        }

        // Two separate log runs interlock half a course apart. The cut faces
        // meet the actual lintels and jambs instead of spanning the apertures.
        BanyaCrowns(bath, check);
        foreach (int side in new[] {-1,1})
        {
            Block(rafters, new(2*side,2.59f,0), new(.26f,.14f,5.51f));
            Block(rafters, new(0,2.59f,2.5f*side), new(4.46f,.14f,.26f));
            Block(joinery, new(2*side,.016f,0), new(.24f,.105f,5.35f));
            Block(joinery, new(0,.014f,2.5f*side), new(4.26f,.094f,.24f));

            // Deep two-colour casing, rebate and return boards at the tiny
            // wash window. All new trim stays outside the glazing sightline.
            Block(joinery,new(.65f+side*.31f,1.725f,-2.588f),new(.073f,.524f,.14f));
            Block(trim,new(.65f+side*.334f,1.725f,-2.658f),new(.086f,.55f,.036f));
            Block(trim,new(.65f,1.725f+side*.27f,-2.601f),new(.797f,.087f,.158f));
            Block(joinery,new(.65f,1.725f+side*.315f,-2.647f),new(.863f,.03f,.175f));
            Block(iron,new(-1.30f+side*.194f,2.044f,-2.61f),new(.058f,.328f,.115f));
        }
        Block(tin,new(.65f,2.068f,-2.648f),new(.896f,.022f,.214f));
        Block(iron,new(-1.30f,1.9f,-2.595f),new(.422f,.045f,.116f));
        foreach (float at in new[] { .91f, 2.30f })
        {
            Block(joinery,new(2.086f,1.082f,at),new(.175f,2.164f,.14f));
            Block(trim,new(2.178f,1.057f,at),new(.033f,2.114f,.122f));
            Block(trim,new(2.20f,1.057f,at+(at<1 ? .045f : -.045f)),new(.019f,2.114f,.018f));
        }
        Block(trim,new(2.103f,2.176f,1.605f),new(.209f,.112f,1.56f));
        Block(joinery,new(2.131f,2.251f,1.605f),new(.196f,.048f,1.61f));
        Block(iron,new(2.043f,.007f,1.605f),new(.286f,.014f,1.25f));

        // Plank gables at the ends of the loft. Cut each board at the roof
        // pitch. The narrow dark gaps are backed by the continuous sheathing.
        const float ridge=3.81f, pitch=.422f, reach=2.96f, overhang=2.404f;
        float Height(float depth) => ridge - pitch*Mathf.Abs(depth);
        foreach (int end in new[] {-1,1})
        {
            Vector3 G(float d,float h,float inset=0) => new(end*(2.08f-inset),h,d);
            rafters.Face(G(-2.56f,2.62f,.046f),G(2.56f,2.62f,.046f),
                G(0,ridge,.046f),G(0,ridge,.046f),x*end);
            for (int i=-16; i<16; i++)
            {
                float a=i*.16f+.002f, b=(i+1)*.16f-.002f;
                joinery.Face(G(a,2.635f),G(b,2.635f),G(b,Height(b)),G(a,Height(a)),x*end);
            }
            Block(rafters,G(0,2.68f),new(.13f,.106f,5.20f));
            Block(iron,G(0,3.239f,-.012f),new(.034f,.32f,.46f));
            foreach(int s in new[]{-1,1})
                Block(trim,G(s*.25f,3.24f,-.035f),new(.06f,.38f,.04f));
            for(int j=0;j<6;j++)
                Block(trim,G(0,3.084f+j*.061f,-.051f),new(.081f,.028f,.472f));
        }
        Block(rafters,new(0,3.71f,0),new(4.776f,.17f,.142f));
        foreach (int side in new[] {-1,1})
        {
            Vector3 P(float at,float d,float lift=0) => new(at,Height(d)+lift,d*side);
            var normal=(y+z*side*pitch).Normalized();
            var along=(z*side-y*pitch).Normalized();
            // The metal has real trapezoidal flutes. Narrow returns catch
            // highlights at grazing angles without a separate rib material.
            for(int i=0;i<32;i++)
            {
                var a=-overhang+2*overhang*i/32;
                var b=-overhang+2*overhang*(i+1)/32;
                void Flute(float l,float h,float r,float k) =>
                    sheet.Face(P(l,0,h),P(r,0,k),P(r,reach,k),P(l,reach,h),normal);
                Flute(a,0,a+.015f,.024f);
                Flute(a+.015f,.024f,a+.036f,.024f);
                Flute(a+.036f,.024f,a+.051f,0);
                Flute(a+.051f,0,b,0);
            }
            joinery.Beam(P(-overhang,reach*.5f,-.04f),P(overhang,reach*.5f,-.04f),
                normal*.032f,along*reach*.5f*Mathf.Sqrt(1+pitch*pitch));
            foreach(float at in new[]{-2.37f,-2f,-1.34f,-.67f,0,.67f,1.34f,2f,2.37f})
                rafters.Beam(P(at,0,-.116f),P(at,reach,-.116f),x*.041f,normal*.048f);
            foreach(float at in new[]{-overhang,overhang})
                trim.Beam(P(at,0,-.041f),P(at,reach,-.041f),x*.027f,normal*.105f);
            Block(trim,P(0,reach,-.064f),new(4.849f,.16f,.05f));
            tin.Beam(P(-2.445f,.088f,.045f),P(2.445f,.088f,.045f),normal*.012f,along*.111f);
            if(VillageSeason.Winter)
            {
                snow.Beam(P(-overhang,reach*.5f,.081f),P(overhang,reach*.5f,.081f),
                    normal*.052f,along*reach*.5f*Mathf.Sqrt(1+pitch*pitch));
                snow.Beam(P(-overhang,reach,.072f),P(overhang,reach,.072f),normal*.052f,along*.037f);
            }
        }
        var flue = new Vector3(-1.58f,Height(-1.31f),-1.31f);
        tin.Beam(flue-x*.24f+y*.043f,flue+x*.24f+y*.043f,(z+y*pitch)*.257f,(y-z*pitch)*.013f);
        tin.Turn(flue,16,(-.033f,.168f),(.163f,.14f),(.216f,.103f),(.222f,.096f));

        // A cantilevered roof shelters the FULL 2.12 m landing, including
        // the route around the open door tip. Its two knee braces are on
        // the solid piers, never posts on the lower tread or the bypass.
        // The rotated wood-store roof reaches z=1.06 at its outer
        // corner. Start the flashing beyond it and splay the first brace
        // from the solid jamb; the walking deck begins at z=1.18.
        const float start = 2.08f, stop = 4.165f, fall = .136f;
        Vector3 Lean(float outX,float d,float h=0) => new(outX,2.707f-fall*(outX-start)+h,d);
        var leanN=(y+x*fall).Normalized();
        foreach(float d in new[] {1.197f,1.50f,1.80f,2.10f,2.40f,2.72f})
            rafters.Beam(Lean(start,d,-.097f),Lean(stop,d,-.097f),z*.046f,leanN*.063f);
        foreach(float d in new[]{.868f,2.698f})
        {
            Block(rafters,new(2.188f,2.259f,d),new(.113f,.681f,.113f));
            var a=new Vector3(2.19f,1.958f,d);
            var b=Lean(3.622f,d < 1f ? 1.212f : d,-.145f);
            joinery.Beam(a,b,z*.047f,(b-a).Cross(z).Normalized()*.05f);
            foreach (var at in new[] {a,b})
            {
                iron.Beam(at-z*.059f,at+z*.059f,x*.013f,y*.013f);
                Block(iron,at+z*.052f,new(.06f,.061f,.009f));
                Block(iron,at-z*.052f,new(.06f,.061f,.009f));
            }
        }
        // A single beam bears on both braces and carries the six tails.
        rafters.Beam(Lean(3.622f,1.155f,-.187f),Lean(3.622f,2.782f,-.187f),x*.056f,y*.051f);
        using var lime = new RoofWork();
        Block(trim,Lean(stop,1.961f,-.085f),new(.078f,.168f,1.70f));
        Block(lime,Lean(stop+.041f,1.961f,-.041f),new(.015f,.033f,1.70f));
        foreach (var d in new[]{1.136f,2.786f})
        {
            trim.Beam(Lean(start,d,-.087f),Lean(stop,d,-.087f),z*.03f,leanN*.082f);
            lime.Beam(Lean(start,d,-.041f),Lean(stop+.04f,d,-.041f),z*.034f,leanN*.017f);
        }
        // Visible underside of the porch: individual tongue-and-groove
        // lengths; no floating board ends between the two edge rafters.
        for(int i=0;i<16;i++)
        {
            float d=1.136f+(i+.5f)*.103125f;
            joinery.Beam(Lean(start,d,-.03f),Lean(stop,d,-.03f),z*.050f,leanN*.025f);
        }
        sheet.Beam(Lean(start,1.961f),Lean(stop+.058f,1.961f),z*.825f,leanN*.008f);
        for(int i=0;i<=16;i++)
        {
            float d=1.136f+i*.103125f;
            sheet.Beam(Lean(start,d,.016f),Lean(stop+.058f,d,.016f),z*.013f,leanN*.012f);
        }
        // Turn down the edge; return it towards the boards so rain drops
        // clear of the fascia and the outer side of the stair.
        tin.Run(Lean(stop+.054f,1.12f),Lean(stop+.054f,2.802f),x,y,
            (-.033f,.013f),(.011f,.013f),(.011f,-.048f),(.001f,-.049f),(.001f,0),(-.033f,0));
        // Two painted jambs meet the existing header. No member crosses the
        // moving panel or changes the area used for the interaction ray.
        foreach (var d in new[]{.872f,2.338f})
        {
            Block(lime,new(2.202f,1.064f,d),new(.016f,2.10f,.033f));
            Block(lime,new(2.216f,2.17f,d),new(.034f,.084f,.09f));
        }
        // Sawn jamb returns and a folded zinc drip above the washing pane.
        // Clad only the stationary timber around the glass and clear the vent.
        foreach (var sign in new[] {-1f,1f})
        {
            Block(lime,new(.65f+sign*.351f,1.725f,-2.682f),new(.036f,.519f,.025f));
            Block(lime,new(.65f,1.725f+sign*.266f,-2.692f),new(.743f,.041f,.029f));
        }
        var sill=new Vector3(.65f,1.35f,-2.73f);
        joinery.Beam(sill-x*.47f,sill+x*.47f,(z+y*.12f)*.123f,(y-z*.12f)*.028f);
        tin.Beam(sill-x*.49f+y*.035f,sill+x*.49f+y*.035f,(z+y*.12f)*.146f,(y-z*.12f)*.009f);
        lime.Install(bath,"BathPorchPinstripe","d7c6a2","wood_painted_trim");
        if(VillageSeason.Winter)
        {
            snow.Beam(Lean(start,1.961f,.065f),Lean(stop+.08f,1.961f,.065f),z*.842f,leanN*.041f);
            Block(snow,new(.65f,2.103f,-2.695f),new(.875f,.057f,.114f));
            Block(snow,sill+y*.069f,new(.912f,.044f,.201f));
            snow.Install(bath,"BathRoofSettledSnow","e0eaed","snow_roof");
        }

        FitBathFooting(bath, footingDepth);
        BuildBathDryingFrame(joinery, rafters, iron, tin);
        // Rolled rings and an apron on the existing flue. Keep the cap and
        // the smoke outlet at their authored height.
        foreach (var at in new[] {3.55f,3.825f})
            tin.Turn(new(-1.58f,at,-1.31f),16,(-.016f,.092f),(-.01f,.111f),(.01f,.111f),(.016f,.092f));

        // Hooks for the two drying whisks just outside the active door arc.
        Block(joinery,new(2.144f,1.892f,.594f),new(.043f,.084f,.482f));
        foreach(float d in new[]{.44f,.74f})
        {
            iron.Beam(new(2.15f,1.871f,d),new(2.214f,1.871f,d),y*.006f,z*.006f);
            iron.Beam(new(2.214f,1.871f,d),new(2.22f,1.910f,d),x*.006f,z*.006f);
        }
        var lamp = new Vector3(2.52f,2.309f,1.604f);
        iron.Turn(lamp,16,(.068f,0),(.068f,.028f),(.14f,.029f),(.14f,.008f),(.285f,.006f));
        tin.Turn(lamp,22,(.051f,.137f),(.06f,.137f),(.104f,.039f),(.104f,.026f));
        var bulb = new MeshInstance3D
        {
            Name="BathPorchBulb",Position=lamp,
            Mesh=new SphereMesh {Radius=.048f,Height=.146f,RadialSegments=12,Rings=6},
            MaterialOverride=new StandardMaterial3D { AlbedoColor=new("fff0ca"),EmissionEnabled=true,
                Emission=new("ffcd77"),EmissionEnergyMultiplier=3.6f },
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
        };
        bath.AddChild(bulb);
        var light=new OmniLight3D {Name="BathPorchLight",Position=lamp-y*.089f,LightColor=new("ffbf76"),
            OmniRange=3.25f, LightEnergy=1.68f, LightSpecular=.3f, OmniAttenuation=1.23f,
            ShadowEnabled=false, DistanceFadeEnabled=true, DistanceFadeBegin=12, DistanceFadeLength=10};
        bath.AddChild(light);
        _facilityLights.Add(light);

        sheet.Install(bath,"BathMetalRoof","30504b","roof_metal");
        tin.Install(bath,"BathZincFlashing","666d68","metal");
        joinery.Install(bath,"BathEavesAndGable","806447","wood");
        rafters.Install(bath,"BathRafters","4c352a","wood");
        trim.Install(bath,"BathTealCasing","36615b","wood_painted_trim");
        iron.Install(bath,"BathIronwork","302e25","metal");
        check.Install(bath,"BathHeartChecks","392a21","wood").VisibilityRangeEnd=16;
        bath.GetParent().GetNode<AgentBAct1ExteriorLayer>("AgentBExteriorWorld").ReconcileBuildingFoliage(bath);
    }

    private static void FitBathFooting(Node3D bath, float depth)
    {
        // Break the single dark foundation into staggered courses. The
        // 4.18 × 5.18 m original body backs all the joints. Stop the skin
        // before the stairs on the east so their contacts remain exposed.
        using var grey = YardSurface();
        using var russet = YardSurface();
        var rows = Math.Max(1, Mathf.RoundToInt(depth / .214f));
        var height = depth / rows;
        void Course(float yaw, float halfSpan, float plane, bool entry)
        {
            var axes = new Basis(Vector3.Up, yaw);
            for (var row = 0; row < rows; row++)
            {
                var min = entry ? -.947f : -halfSpan;
                var k = row;
                while (min < halfSpan - .001f)
                {
                    var next = min + .412f + .07f * (k % 3);
                    if (k == row && row % 2 == 1) next -= .19f;
                    if (halfSpan - next < .173f) next = halfSpan;
                    var width = next - min;
                    var point = axes * new Vector3((min + next) * .5f, -.018f - (row + .5f) * height, plane + .009f);
                    WorkshopMember((k + 2 * row) % 5 == 0 ? russet : grey, point,
                        new(width - .007f, height - .009f, .036f + .004f * (k % 4)), axes, .006f);
                    min = next;
                    k++;
                }
            }
        }
        Course(0, 2.09f, 2.59f, false);
        Course(Mathf.Pi, 2.09f, 2.59f, false);
        Course(-Mathf.Pi*.5f, 2.59f, 2.09f, false);
        Course(Mathf.Pi*.5f, 2.59f, 2.09f, true);
        MountYardSurface(bath, "BathQuarryStone", grey, PainterlyMaterialLibrary.ForColor("787468", "stone_foundation"));
        MountYardSurface(bath, "BathRepairStone", russet, PainterlyMaterialLibrary.ForColor("867261", "stone_foundation"));
    }

    private static void BuildBathDryingFrame(RoofWork boards, RoofWork dark, RoofWork iron, RoofWork tin)
    {
        // The wash-house duckboards hang vertically to dry. Short stand-offs
        // keep the slats off the damp logs. Everything is under the eave and
        // on the blind wall opposite the boiler, away from the door and taps.
        var x = Vector3.Right;
        var y = Vector3.Up;
        var z = Vector3.Back;
        dark.Beam(new(-1.685f,2.104f,2.66f),new(.87f,2.104f,2.66f),y*.056f,z*.034f);
        foreach (var cx in new[] {-1.136f,-.092f})
        {
            foreach (var side in new[] {-1f,1f})
            {
                var pin = new Vector3(cx + side*.309f,2.105f,2.668f);
                iron.Beam(pin,pin+z*.119f,x*.011f,y*.012f);
                iron.Beam(pin+z*.11f,pin+z*.116f+y*.064f,x*.011f,z*.012f);
            }
            foreach (var h in new[] {.811f,1.88f,2.162f})
            {
                var beam = new Vector3(cx,h,2.729f);
                dark.Beam(beam-x*.421f,beam+x*.421f,y*.041f,z*.032f);
            }
            for (var i = -4; i <= 4; i++)
            {
                var p = new Vector3(cx+i*.094f,0,2.78f);
                boards.Run(p+y*.654f,p+y*2.235f,x*.041f,z*.019f,
                    (-1,-1),(1,-1),(1,.81f),(.91f,1),(-.91f,1),(-1,.81f));
                foreach (var h in new[]{.811f,1.88f,2.162f})
                    tin.Beam(p+y*h+z*.017f,p+y*h+z*.021f,x*.005f,y*.005f);
            }
        }
    }

    // Continuous longitudinal grain down each stem and a separate end-grain
    // disc in the UV space shared by the rest of the village's cut timber.
    private static void BanyaCrowns(Node3D bath, RoofWork checks)
    {
        using var wood = new SurfaceTool();
        using var ends = new SurfaceTool();
        wood.Begin(Mesh.PrimitiveType.Triangles);
        ends.Begin(Mesh.PrimitiveType.Triangles);
        const int facets=16;
        var up=Vector3.Up;
        void Vertex(SurfaceTool to,Vector3 position,Vector3 normal,Vector2 uv)
        {
            to.SetNormal(normal);
            to.SetUV(uv);
            to.AddVertex(position);
        }
        void Crown(int course, bool eastWest, int side, float from, float to)
        {
            var axis=eastWest ? Vector3.Right : Vector3.Back;
            var depth=up.Cross(axis);
            float phase=(eastWest?17:29)+course*5.87f+side*2.35f;
            float radius=.119f+.002f*Mathf.Cos(phase);
            // Joint centres sit 100 mm apart between adjoining sides. Sills
            // fill the lower half course on the two elevated runs.
            float centreY=course*.20f+(eastWest ? .10f : .20f);
            var centre=up*centreY+(eastWest?Vector3.Back*2.533f:Vector3.Right*2.033f)*side;
            Vector3 Low(float t) => centre + axis*t;
            Vector3 Section(float angle) => depth*(Mathf.Cos(angle)*radius)+up*(Mathf.Sin(angle)*.106f);
            Vector3 N(float angle) => (depth*(Mathf.Cos(angle)*.106f)+up*(Mathf.Sin(angle)*radius)).Normalized();
            Vector2 EndUv(float angle) => new(.5f+.49f*Mathf.Cos(angle), .5f+.49f*Mathf.Sin(angle));
            for(int i=0;i<facets;i++)
            {
                float a=i*Mathf.Tau/facets, b=(i+1)*Mathf.Tau/facets;
                var r=Section(a); var s=Section(b);
                var m=N(a); var n=N(b);
                var u=a*.122f+phase; var v=b*.122f+phase;
                Vertex(wood,Low(from)+r,m,new(u,from+.47f*phase));
                Vertex(wood,Low(to)+r,m,new(u,to+.47f*phase));
                Vertex(wood,Low(to)+s,n,new(v,to+.47f*phase));
                Vertex(wood,Low(from)+r,m,new(u,from+.47f*phase));
                Vertex(wood,Low(to)+s,n,new(v,to+.47f*phase));
                Vertex(wood,Low(from)+s,n,new(v,from+.47f*phase));
                Vertex(ends,Low(from),-axis,new(.5f,.5f));
                Vertex(ends,Low(from)+r,-axis,EndUv(a));
                Vertex(ends,Low(from)+s,-axis,EndUv(b));
                Vertex(ends,Low(to),axis,new(.5f,.5f));
                Vertex(ends,Low(to)+s,axis,EndUv(b));
                Vertex(ends,Low(to)+r,axis,EndUv(a));
            }
            void Check(float length,int sign)
            {
                var center=Low(length)+axis*(.001f*sign);
                var dir=Section(phase+sign);
                var tangent=dir.Cross(axis).Normalized()*.0031f;
                checks.Face(center+dir*.15f,center+dir*.63f+tangent,
                    center+dir*.97f,center+dir*.61f-tangent,axis*sign);
            }
            if(from < -2) Check(from,-1);
            if(to > 2.33f || eastWest && to>2) Check(to,1);
        }

        for(int i=0;i<13;i++)
        {
            float end=2.25f+.011f*Mathf.Sin(i*2.91f);
            Crown(i,true,1,-end,end);
            // Leave both openings in the rear wall, including the narrow
            // header between them. The dark core makes a recessed joint.
            float start=-end;
            if(i is 9 or 10)
            {
                Crown(i,true,-1,start,-1.49f);
                start=-1.11f;
            }
            if(i is >=7 and <=9)
            {
                Crown(i,true,-1,start,.342f);
                start=.958f;
            }
            Crown(i,true,-1,start,end);
            if(i==12) continue;
            float sideEnd=2.751f+.01f*Mathf.Cos(i*2.2f);
            Crown(i,false,-1,-sideEnd,sideEnd);
            if(i<=10)
            {
                Crown(i,false,1,-sideEnd,.961f);
                Crown(i,false,1,2.25f,sideEnd);
            }
            else Crown(i,false,1,-sideEnd,sideEnd);
        }
        void Publish(SurfaceTool surface,string name,string colour,string finish)
        {
            surface.Index();
            var mesh=new MeshInstance3D
            {
                Name=name,Mesh=surface.Commit(),
                MaterialOverride=PainterlyMaterialLibrary.ForColor(colour,finish,sheltered:true)
            };
            mesh.SetMeta("visualOnly",true);
            bath.AddChild(mesh);
        }
        Publish(wood,"BathNotchedCrown","806650","wood_log_uv");
        Publish(ends,"BathSawnEnds","a37c54","wood_cut");
    }

    private static void FitMunchaApproach(Node3D bath)
    {
        var core=bath.GetParent<Node3D>();
        // The separate approach birch landed at (3.557, 1.529) on the
        // new landing. Move its visual root before binding summer leaves.
        // Leave the photo landmark BabaiYardBirchMass and grass cells alone.
        if (core.FindChild("BabaiEbiHouseNearBirch",true,false) is Node3D tree)
        {
            var at=bath.ToLocal(tree.GlobalPosition);
            if (at.X is > 1.96f and < 4.38f && at.Z is > .97f and < 3.75f)
            {
                var next=bath.ToGlobal(new(4.96f,0,-2.62f));
                next.Y=AgentBAct1HeightField.CollisionGround(next.X,next.Z)-.04f;
                tree.GlobalPosition=next;
                tree.SetMeta("banyaLandingCleared",true);
            }
        }

        // Keep the firewood at its existing pickup point. Its independent
        // shelter was grounded in the lower yard, below head height on the
        // landing. Fit the roof and the four physical posts as one assembly.
        var shed=core.GetNode<Node3D>("Act1AuthoredExteriorKitPresentation/BabaiFirewoodShelter");
        shed.GlobalPosition-=bath.GlobalBasis.Z*.42f;
        var roof=shed.GetNode<MeshInstance3D>("Roof");
        float lift=Mathf.Max(0,2.38f-bath.ToLocal(roof.GlobalPosition).Y);
        foreach (var member in shed.GetChildren().OfType<MeshInstance3D>())
        {
            if (member.Name.ToString().StartsWith("Roof",StringComparison.Ordinal))
            {
                member.Position+=Vector3.Up*lift;
                continue;
            }
            if (member.Mesh is not BoxMesh post) continue;
            var pos=member.GlobalPosition;
            float top=pos.Y+post.Size.Y*.5f+lift;
            float bottom=AgentBAct1HeightField.CollisionGround(pos.X,pos.Z)-.04f;
            member.Mesh=new BoxMesh { Size=new(post.Size.X,top-bottom,post.Size.Z) };
            member.GlobalPosition=pos with {Y=(top+bottom)*.5f};
            PainterlyMaterialLibrary.SetGroundContact(member,bottom+.04f);
        }
        // Two rails under the sloping cover tie each pair of posts together.
        using var rails=new RoofWork();
        foreach(var x in new[]{-1.35f,1.35f})
        {
            float h=1.94f+lift+Mathf.Tan(Mathf.DegToRad(5))*x;
            rails.Beam(new(x,h,-1.2f),new(x,h,1.2f),Vector3.Right*.056f,Vector3.Up*.061f);
        }
        rails.Install(shed,"WoodStoreTieBeams","634736","wood");
    }

    private float _bathCaskTop;

    // Run after household relocation. The back left bay is clear of the vent,
    // the window observation ray, the east woodpile and both door sweeps.
    private void BuildBanyaGutter(Node3D bath)
    {
        const float cx=-1.735f, cz=-3.03f, radius=.27f;
        var centre=bath.ToGlobal(new(cx,0,cz));
        float low=float.PositiveInfinity, high=float.NegativeInfinity;
        for(int i=0;i<12;i++)
        {
            var p=centre+RoofRadial(i*Mathf.Tau/12)*radius;
            float ground=AgentBAct1HeightField.CollisionGround(p.X,p.Z)-centre.Y;
            low=Mathf.Min(low,ground);
            high=Mathf.Max(high,ground);
        }
        var x=Vector3.Right;
        var y=Vector3.Up;
        var z=Vector3.Back;
        var basePoint=new Vector3(cx,high+.075f,cz);
        _bathCaskTop=basePoint.Y+.81f;
        using var drain=new RoofWork();
        using var cask=new RoofWork();
        using var rings=new RoofWork();
        using var blocks=new RoofWork();
        foreach(float side in new[]{-1f,1f})
        {
            var p=basePoint+x*side*.155f;
            blocks.Beam(p,p+y*(low-high-.12f),x*.064f,z*.205f);
        }
        blocks.Install(bath,"BathCaskFeet","655340","wood");
        cask.Turn(basePoint,32,(0,0),(0,.262f),(.025f,.27f),(.821f,.27f),(.835f,.265f),
            (.835f,.258f),(.812f,.258f),(.70f,.258f));
        cask.Install(bath,"BathRainCask","2c6182","metal");
        foreach(float h in new[]{.023f,.27f,.565f,.826f})
            rings.Turn(basePoint+y*h,32,(-.016f,.266f),(-.009f,.279f),(.006f,.28f),(.017f,.265f));
        rings.Install(bath,"BathCaskBeads","5b5243","metal");
        var wet = DiscoveryCylinder(bath,"BathRainWater",.259f,.259f,.012f,basePoint+y*.801f,"5f7974");
        wet.MaterialOverride=VillageSeason.Winter
            ? PainterlyMaterialLibrary.ForColor("d9e3e3","snow_ground")
            : new StandardMaterial3D { AlbedoColor=new("314949"), Roughness=.105f, Metallic=.64f };
        var body=new StaticBody3D { Name="BathRainCaskBody", CollisionLayer=2,CollisionMask=0 };
        body.SetMeta("facilityContact",true);
        body.AddChild(new CollisionShape3D { Name="Contact", Position=basePoint+y*.398f,
            Shape=new CylinderShape3D { Radius=.275f,Height=.876f } });
        bath.AddChild(body);
        _facilityBodies.Add(body);

        // Gutter falls to the low socket, the downspout bends to the wall,
        // two collars hold it off the logs, the final shoe clears the rim.
        Vector3 Edge(float at) => new(at,2.489f+.008f*at,-3.043f);
        drain.Run(Edge(-2.418f),Edge(2.418f),z,y,(-.071f,.054f),(-.059f,-.015f),
            (-.033f,-.038f),(.031f,-.038f),(.075f,.038f),(.059f,.038f),
            (.023f,-.021f),(-.032f,-.021f),(-.047f,-.005f),(-.055f,.054f));
        for(int i=0;i<=8;i++)
        {
            var at=Edge(-2.36f+i*.59f);
            drain.Beam(at-y*.051f-z*.056f,at-y*.051f+z*.094f,x*.013f,y*.011f);
            drain.Beam(at-y*.051f+z*.094f,at+y*.075f+z*.094f,x*.013f,z*.008f);
        }
        var socket=Edge(cx);
        drain.Turn(socket,14,(-.114f,.049f),(-.043f,.078f),(.024f,.078f));
        var wall=new Vector3(cx,0,-2.738f);
        void Pipe(Vector3 a,Vector3 b)
        {
            var along=(b-a).Normalized();
            var across=along.Cross(x);
            for (int i=0;i<12;i++)
            {
                Vector3 R(int k) => (x*Mathf.Cos(k*Mathf.Tau/12)+across*Mathf.Sin(k*Mathf.Tau/12))*.046f;
                var r=R(i); var s=R(i+1);
                drain.Face(a+r,b+r,b+s,a+s,r+s);
            }
        }
        var upper=wall+y*2.08f;
        var lower=wall+y*(_bathCaskTop+.325f);
        Pipe(socket-y*.065f,upper-y*.028f+z*.03f);
        Pipe(upper+y*.04f,lower-y*.028f);
        Pipe(lower+y*.03f+z*.03f,basePoint+y*.93f);
        foreach(var at in new[]{upper-y*.12f,lower+y*.12f})
        {
            drain.Turn(at,12,(-.022f,.046f),(-.018f,.052f),(.018f,.052f),(.022f,.046f));
            drain.Beam(at,at+z*.123f,x*.014f,y*.013f);
        }
        drain.Install(bath,"BathRainGutter","707674","metal");
    }
}
