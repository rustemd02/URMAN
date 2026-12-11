using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    internal const float MinaretGalleryHeight = 9.60f;
    private static readonly Vector3 MinaretCentre = new(3.83f, 0, -2.00f);

    private void BuildMosqueAccessibleMinaret()
    {
        var room = _mosqueRoom!;
        var stair = new MosqueSpiralStair { Name = "MosqueMinaretAccess", Position = MinaretCentre };
        room.AddChild(stair);
        stair.SetMeta("presentationRole",
            "plank-clad octagonal village minaret after the Bolshaya Elga / Moksha published type: framed timber shaft, open railed azanchi lantern with its own skirt roof, slender sheet-metal tent and crescent; no glazed belfry, no white church trim");
        stair.SetMeta("riseMetres", .16f);
        stair.SetMeta("goingMetres", .236f);
        stair.SetMeta("clearFlightWidth", .835f);
        stair.SetMeta("sameLaneVerticalClearance", 3.12f);
        stair.SetMeta("shaftDiameterMetres", 2.60f);
        stair.SetMeta("shaftAcrossFlatsMetres", 2.40f);
        stair.SetMeta("stairPolicy",
            "riser .16 m within the .22 m controller allowance (FirstPersonController.MaximumStepHeight); walking-radius going .236 m; same-lane headroom 3.12 m above the 1.8 m capsule; handrail and baluster line stays at r=1.245 m; no ramp or teleporter");
        stair.SetMeta("lanternType",
            "open azanchi arcade: .92 m parapet, timber balusters and corner posts, own skirt roof, drum, 2.34 m tent base and crescent");
        const int count = 60, perTurn = 20;
        const float rise = .16f, inner = .16f, outer = 1.225f, walkingRadius = .75f;
        using var nosing = new RoofWork();
        using var turnings = new RoofWork();
        var angle = Mathf.Tau / perTurn;
        var anchors = new global::Godot.Collections.Array<Vector3>();
        // A straight entry is clear now that the washroom is on the lower floor.
        anchors.Add(stair.ToGlobal(new(-.20f, .035f, 1.70f)));
        // A broad first tread allows a normal turn from the vestibule into the
        // fanned flight; it is timber and contact at the same 16cm rise.
        MinaretSectorSolid(stair, "MinaretEntryTread", inner, outer, Mathf.DegToRad(126), Mathf.Pi * .5f, rise, rise, "ac8e65", "wood_furniture");
        anchors.Add(stair.ToGlobal(new(-.194f, rise + .035f, .724f)));
        for (var i = 0; i < count; i++)
        {
            var start = Mathf.Pi * .5f - i * angle;
            var end = start - angle;
            var top = (i + 1) * rise;
            MinaretSectorSolid(stair, "MinaretTread" + i, inner, outer, start, end, top, .08f, "ac8e65", "wood_furniture");
            var radial = RoofRadial(start);
            var nose = Vector3.Up*(top-.011f);
            nosing.Run(nose+radial*.39f,nose+radial*1.221f,Vector3.Up,radial.Cross(Vector3.Up),
                (-.014f,-.015f),(.012f,-.015f),(.012f,.004f),(.006f,.013f),(-.012f,.013f));
            anchors.Add(stair.ToGlobal(new(Mathf.Cos((start + end) * .5f) * walkingRadius, top + .035f,
                Mathf.Sin((start + end) * .5f) * walkingRadius)));
            // The continuous outer handrail follows the actual helix, with posts between treads.
            var a = new Vector3(Mathf.Cos(start) * 1.245f, top + .95f - rise * .5f, Mathf.Sin(start) * 1.245f);
            var b = new Vector3(Mathf.Cos(end) * 1.245f, top + .95f + rise * .5f, Mathf.Sin(end) * 1.245f);
            // The first two treads open to the vestibule: a rail across their
            // outside edge would fence off the bottom entrance at chest height.
            if (i >= 2) MinaretContactRail(stair, "SpiralHandrail" + i, a, b);
            if (i >= 2 && i % 2 == 0)
                turnings.Turn(new(a.X, top-.08f, a.Z),8,(0,.032f),(.11f,.032f),(.14f,.02f),
                    (.36f,.019f),(.4f,.03f),(.44f,.025f),(.81f,.018f),(.84f,.03f),(.95f,.03f));
        }
        turnings.Install(stair,"HelixSpindles","decba1");
        nosing.Install(stair,"WinderLips","b58b51","metal");
        // Keep the walking lane outside the narrow inner tips of the winders.
        // At a .16 m riser the .35 m capsule reaches .294 m ahead of its centre.
        // Beside the .39 m mast its centre is >= .74 m from the axis: the
        // leading contact is at radial coordinate sqrt(.74^2-.294^2)=.679 m.
        // The innermost support ray is another .10 m inward, leaving .188 m
        // going (tan(18 degrees)*.579), beyond the controller's .18 m sample.
        // The old .16 m mast admitted a lane whose rays crossed two risers.
        const float mastRadius = .39f;
        var mast = new MeshInstance3D { Name = "SpiralTimberMast", Position = new(0, 4.80f, 0),
            Mesh = new CylinderMesh { TopRadius = mastRadius, BottomRadius = mastRadius, Height = MinaretGalleryHeight, RadialSegments = 12 },
            MaterialOverride = PainterlyMaterialLibrary.ForColor("80674c", "wood_furniture") };
        stair.AddChild(mast);
        var mastBody = new StaticBody3D { Name = "SpiralTimberMastBody", Position = mast.Position, CollisionLayer = 2, CollisionMask = 0 };
        mastBody.SetMeta("collisionOwner", "act1-exterior-architecture");
        mastBody.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = mastRadius, Height = MinaretGalleryHeight } });
        stair.AddChild(mastBody); _facilityBodies.Add(mastBody);

        // Same eight contact walls and three lifted facets at the vestibule.
        // Cladding and folded collars are outside the contact planes.
        for (var side = 0; side < 8; side++)
        {
            var mid = side * Mathf.Tau / 8 + Mathf.Pi / 8;
            var bottom = side == 3 ? 2.28f : side is 1 or 2 ? 2.25f : 0f;
            var height = MinaretGalleryHeight - bottom;
            FacilitySolid(stair, "TimberShaftFacet" + side, new(1.08f, height, .10f),
                new(Mathf.Cos(mid) * 1.30f, bottom + height * .5f, Mathf.Sin(mid) * 1.30f), MosqueHallPaint, "wood_painted_trim",
                new(0, Mathf.Pi * .5f - mid, 0));
        }
        BuildMinaretStairLining(stair);
        BuildMinaretSheathing(stair);
        MosquePrintedSign(room, "MosqueMinaretAccessSign", "Минарет", new(3.83f, 2.55f, -.67f), 0, .50f, "signs-main", 4);
        var gallery = new Node3D { Name = "MosqueMinaretGallery", Position = MinaretCentre + Vector3.Up * MinaretGalleryHeight };
        room.AddChild(gallery);
        // Quarter-circle arrival platform follows the last tread. Its underside is >2.3m
        // above the preceding turn; the final rising half remains a true open stairwell.
        for (var i = 0; i < 5; i++)
            MinaretSectorSolid(gallery, "LanternLanding" + i, inner, outer, Mathf.Pi * .5f - i * angle,
                Mathf.Pi * .5f - (i + 1) * angle, 0, .08f, "ac8e65", "wood_furniture");
        gallery.SetMeta("openStairwell", "final rising half has no floor above the standing capsule");
        // The guard remains solid up to .92 m. The posts and carved
        // spandrels above it leave all eight views from the landing open.
        for (var side = 0; side < 8; side++)
        {
            var mid = side * Mathf.Tau / 8 + Mathf.Pi / 8;
            var face = RoofRadial(mid) * 1.30f;
            FacilitySolid(gallery, "LanternTimberApron" + side, new(1.08f,.92f,.10f),
                face + Vector3.Up*.46f,MosqueHallPaint,"wood_painted_trim",new(0,Mathf.Pi*.5f-mid,0));
        }
        BuildAzanchi(gallery);
        _mosqueAdhanAnchor = new Node3D { Name = "MosqueAdhanAnchor", Position = new(.53f, 0, .53f),
            Rotation = new(0, Mathf.Atan2(MosqueLocalQibla.X, MosqueLocalQibla.Z), 0) };
        gallery.AddChild(_mosqueAdhanAnchor);
        _mosqueAdhanAnchor.SetMeta("scheduleStatus", "licensed CC0 adhan recording installed 2026-10-04; validated local prayer calendar still open");
        _mosqueAdhanAnchor.SetMeta("audioPolicy", "no synthetic fallback; no unlicensed remote audio");
        var mic = new Node3D { Name = "AzanMicrophone", Position = new(.88f, 0, .56f) };
        gallery.AddChild(mic);
        FacilityRod(mic, "Stand", new(0, .04f, 0), new(0, 1.35f, 0), .013f, "626967");
        FacilityRod(mic, "Boom", new(0, 1.35f, 0), new(-.20f, 1.46f, 0), .011f, "626967");
        DiscoveryCylinder(mic, "MicrophoneHead", .027f, .025f, .11f, new(-.20f, 1.50f, 0), "303936");
        foreach (var a in new[] { 0f, Mathf.Tau / 3, Mathf.Tau * 2 / 3 })
            FacilityRod(mic, "StandFoot" + a, new(0, .04f, 0), new(Mathf.Cos(a) * .18f, .02f, Mathf.Sin(a) * .18f), .009f, "626967");
        FacilityRod(mic, "Cable", new(-.20f, 1.45f, .01f), new(0, .025f, .05f), .003f, "303936");
        mic.SetMeta("purpose", "author-requested modern microphone at the railed azanchi lantern under its skirt roof; licensed recording start/stop control");
        stair.SetMeta("walkAnchors", anchors);
        stair.SetMeta("adhanPoint", _mosqueAdhanAnchor.GlobalPosition);
        // Lamps were buried inside the opaque centre mast. Mount them in the
        // shaft at the same angle each turn, above the standing head envelope.
        for (var i = 0; i < 3; i++) FacilityLamp(stair, "MinaretStairLamp" + i,
            new(0, 2.65f + i * 3.20f, .99f), "ffe5bd", .22f, 2.20f);
    }

    private void BuildMinaretStairLining(Node3D stair)
    {
        using var field = new RoofWork();
        using var posts = new RoofWork();
        using var caps = new RoofWork();
        for (int i=0;i<8;i++)
        {
            float a = (i+.5f)*Mathf.Tau/8;
            float y0 = i==3 ? 2.28f : i is 1 or 2 ? 2.25f : .012f;
            var n = RoofRadial(a);
            var t = Vector3.Up.Cross(n);
            Vector3 P(float x,float y,float off=0) => n*(1.35f+off)+t*x+Vector3.Up*y;
            foreach (var (y,h) in new[]{(y0+.073f,.124f),(3.10f,.10f),(3.46f,.125f),(3.55f,.054f)})
                posts.Beam(P(-.571f,y,.023f),P(.571f,y,.023f),Vector3.Up*(h/2),n*.04f);
            for (int j=0;j<7;j++)
            {
                float x=(j-3)*.153f;
                field.Beam(P(x,y0+.11f,.011f),P(x,3.415f,.011f),t*.073f,n*.013f);
            }
            foreach (int side in new[]{-1,1})
            {
                posts.Beam(P(.495f*side,y0,.024f),P(.495f*side,3.46f,.024f),t*.038f,n*.04f);
                caps.Beam(P(.429f*side,y0+.187f,.032f),P(.429f*side,3.08f,.032f),t*.009f,n*.011f);
                caps.Beam(P(-.55f,3.23f+side*.112f,.035f),P(.55f,3.23f+side*.112f,.035f),n*.04f,Vector3.Up*.014f);
            }
        }
        field.Install(stair,"TowerPanelling","3d675f");
        posts.Install(stair,"TowerMoulding","85593e","wood_furniture");
        caps.Install(stair,"TowerInlay","ceac72","metal");
    }

    // Octagonal cladding follows the published rural timber type. The
    // dimensions and profile cuts belong to this fictional building.
    private static void BuildMinaretSheathing(Node3D stair)
    {
        using var paint=new RoofWork();
        using var frame=new RoofWork();
        using var trim=new RoofWork();
        var axis=Vector3.Zero;
        // A closed outer coat over the butt joints. Each board overhangs
        // the next by 16 mm. Below the roof the existing timber wall stays.
        for (int i=0;i<24;i++)
        {
            float y=5.20f+i*.166f;
            paint.Turn(axis,8,(y,1.455f),(y,1.492f),(y+.166f,1.476f));
        }
        for (int i=0;i<8;i++)
        {
            var radial=RoofRadial(i*Mathf.Pi/4);
            var tangent=Vector3.Up.Cross(radial);
            var post=radial*1.465f;
            frame.Run(post+Vector3.Up*5.20f,post+Vector3.Up*9.235f,radial,tangent,
                (-.043f,-.076f),(.018f,-.076f),(.053f,-.035f),(.053f,.035f),(.018f,.076f),(-.043f,.076f));

            var n=RoofRadial((i+.5f)*Mathf.Pi/4);
            var t=Vector3.Up.Cross(n);
            Vector3 P(float x,float y,float off=0) => n*(1.384f+off)+t*x+Vector3.Up*y;
            // Each alternating facet gets a narrow ventilated louvre with a
            // cap over the slats. A slim recessed field occupies the others.
            if (i%2==0)
            {
                frame.Face(P(-.123f,7.46f),P(.123f,7.46f),P(.123f,8.48f),P(-.123f,8.48f),n);
                for (int j=0;j<10;j++)
                {
                    float y=7.46f+.10f*j;
                    paint.Run(P(-.114f,y),P(.114f,y),n,Vector3.Up,
                        (.002f,.098f),(.007f,.108f),(.052f,.024f),(.048f,.006f));
                }
                foreach (float x in new[]{-.132f,.132f})
                    trim.Beam(P(x,7.43f,.022f),P(x,8.50f,.022f),n*.049f,t*.024f);
                trim.Beam(P(-.175f,7.44f,.024f),P(.175f,7.44f,.024f),n*.07f,Vector3.Up*.026f);
                trim.Beam(P(-.166f,8.49f,.024f),P(.166f,8.49f,.024f),n*.06f,Vector3.Up*.033f);
                frame.Beam(P(-.19f,8.533f,.03f),P(.19f,8.533f,.03f),n*.074f,Vector3.Up*.016f);
            }
            else
            {
                foreach (float x in new[]{-.27f,.27f})
                    frame.Beam(P(x,7.20f),P(x,8.735f),t*.017f,n*.026f);
            }
        }
        frame.Turn(axis,8,(7.108f,1.46f),(7.13f,1.525f),(7.208f,1.525f),(7.24f,1.46f));
        trim.Turn(axis,8,(7.18f,1.515f),(7.18f,1.537f),(7.218f,1.537f),(7.24f,1.485f));
        frame.Turn(axis,8,(8.718f,1.46f),(8.752f,1.543f),(8.83f,1.543f),(8.86f,1.455f));
        trim.Turn(axis,8,(8.824f,1.515f),(8.838f,1.56f),(8.885f,1.56f),(8.91f,1.46f));
        // Brackets carry the projecting drip course, never a floating
        // second balcony outside the usable azanchi.
        for (int i=0;i<8;i++)
        {
            var n=RoofRadial(i*Mathf.Pi/4);
            var t=Vector3.Up.Cross(n);
            trim.Run(n*1.49f-t*.066f,n*1.49f+t*.066f,n,Vector3.Up,
                (-.038f,8.89f),(.058f,8.89f),(.104f,9.047f),(.19f,9.13f),
                (.288f,9.167f),(.288f,9.242f),(-.038f,9.242f));
        }
        paint.Install(stair,"MosqueMinaretCrownBoards",MosqueTimberColour);
        frame.Install(stair,"MosqueMinaretCrownStiles",MosqueRecessPaint);
        trim.Install(stair,"MosqueMinaretCrownCantilevers",MosqueCornicePaint);
    }

    private static void BuildAzanchi(Node3D gallery)
    {
        using var paint=new RoofWork();
        using var trim=new RoofWork();
        using var recess=new RoofWork();
        using var metal=new RoofWork();
        using var ribs=new RoofWork();
        var o=Vector3.Zero;
        // Profile radii stop inside the 100 mm shell. None of the lower
        // courses spans the open half of the stairwell.
        recess.Turn(o,8,(-.49f,1.45f),(-.457f,1.527f),(-.413f,1.527f),(-.37f,1.66f),(-.37f,1.79f),(-.292f,1.79f));
        trim.Turn(o,8,(-.298f,1.77f),(-.298f,1.828f),(-.22f,1.828f),(-.194f,1.794f));
        metal.Turn(o,8,(-.253f,1.785f),(-.253f,1.865f),(-.194f,1.865f),(.014f,1.49f),(.048f,1.49f),(.061f,1.41f));
        recess.Turn(o,8,(.028f,1.425f),(.064f,1.511f),(.164f,1.511f),(.188f,1.451f));
        paint.Turn(o,8,(.157f,1.434f),(.157f,1.484f),(.856f,1.484f),(.856f,1.442f));
        recess.Turn(o,8,(.814f,1.46f),(.846f,1.52f),(.922f,1.52f),(.922f,1.38f));
        trim.Turn(o,8,(.917f,1.355f),(.917f,1.553f),(.965f,1.553f),(.99f,1.523f),
            (.99f,1.35f),(.924f,1.35f),(.915f,1.37f));

        for (int i=0;i<8;i++)
        {
            float corner=i*Mathf.Pi/4;
            var radial=RoofRadial(corner);
            var n=RoofRadial(corner+Mathf.Pi/8);
            var t=Vector3.Up.Cross(n);
            var post=radial*1.412f;
            // Turned posts with plinth blocks, necking and capitals.
            trim.Turn(post,8,(.962f,.094f),(1.063f,.094f),(1.085f,.079f),(1.112f,.084f),
                (1.147f,.065f),(1.918f,.060f),(1.943f,.074f),(1.977f,.074f),
                (1.994f,.061f),(2.033f,.061f),(2.108f,.109f),(2.245f,.109f));
            recess.Turn(post,8,(1.084f,.073f),(1.084f,.086f),(1.113f,.086f),(1.113f,.071f));
            Vector3 Panel(float x,float y,float depth) => n*depth+t*x+Vector3.Up*y;
            // A backed balustrade: turnings are bound into both rails.
            // Behind the turnings, the solid panel matches the collision.
            foreach (float x in new[]{-.371f,-.1855f,0f,.1855f,.371f})
                trim.Turn(Panel(x,0,1.384f),8,(.145f,.042f),(.26f,.042f),(.282f,.029f),
                    (.35f,.024f),(.49f,.054f),(.535f,.052f),(.616f,.026f),(.703f,.026f),
                    (.74f,.039f),(.864f,.039f));
            recess.Turn(radial*1.474f,8,(.04f,.068f),(.88f,.068f));
            // Cut the paired brackets beneath each header from both faces,
            // including the curved lower reveal seen by the player.
            foreach (float hand in new[]{-1f,1f})
            {
                var curve=new (float W,float Y)[] { (.522f,1.822f),(.446f,1.865f),(.427f,1.955f),
                    (.374f,2.033f),(.31f,2.08f),(.209f,2.105f),(.171f,2.147f),(0,2.178f) };
                for (int j=1;j<curve.Length;j++)
                {
                    var (a,y)=curve[j-1]; var (b,z)=curve[j];
                    var p=Panel(hand*a,y,1.349f); var q=Panel(hand*b,z,1.349f);
                    var u=Panel(hand*a,2.23f,1.349f); var v=Panel(hand*b,2.23f,1.349f);
                    var inset=n*.083f;
                    paint.Face(p,q,v,u,n);
                    paint.Face(p-inset,q-inset,v-inset,u-inset,-n);
                    trim.Face(p,q,q-inset,p-inset,Vector3.Down);
                    trim.Face(p+n*.004f,q+n*.004f,q+n*.004f+Vector3.Up*.032f,p+n*.004f+Vector3.Up*.032f,n);
                }
            }

            // Raised folds follow the arrises all the way to the ferrule.
            var tangent=Vector3.Up.Cross(radial);
            void Hip(float r0,float y0,float r1,float y1,float width)
            {
                ribs.Beam(radial*r0+Vector3.Up*y0,radial*r1+Vector3.Up*y1,
                    tangent*width,(radial*(y1-y0)+Vector3.Up*(r0-r1)).Normalized()*width);
            }
            Hip(1.864f,-.195f,1.493f,.014f,.016f);
            Hip(1.764f,2.437f,1.075f,2.802f,.016f);
            Hip(1.169f,3.226f,.974f,3.48f,.020f);
            Hip(.974f,3.48f,.054f,6.886f,.015f);
        }

        // A boarded soffit closes the crown from below. A separate little
        // hipped roof shelters the arcade, with a timber drum above.
        recess.Turn(o,8,(2.21f,1.31f),(2.21f,1.515f),(2.276f,1.515f),(2.30f,1.579f));
        trim.Turn(o,8,(2.215f,0),(2.215f,1.323f),(2.286f,1.323f),
            (2.286f,1.57f),(2.308f,1.628f),(2.308f,1.708f),(2.379f,1.708f));
        metal.Turn(o,8,(2.365f,1.685f),(2.365f,1.767f),(2.437f,1.767f),
            (2.802f,1.073f),(2.861f,1.073f),(2.861f,.965f));
        paint.Turn(o,8,(2.84f,1.012f),(3.16f,1.012f));
        for (int i=0;i<8;i++)
        {
            var n=RoofRadial(i*Mathf.Pi/4);
            var p=n*1.003f;
            trim.Beam(p+Vector3.Up*2.844f,p+Vector3.Up*3.144f,Vector3.Up.Cross(n)*.039f,n*.027f);
        }
        trim.Turn(o,8,(3.086f,1.002f),(3.116f,1.061f),(3.116f,1.125f),(3.184f,1.125f));
        metal.Turn(o,8,(3.163f,1.103f),(3.163f,1.169f),(3.226f,1.169f),
            (3.48f,.974f),(6.886f,.054f),(6.91f,0));
        foreach (float y in new[]{4.26f,5.08f,5.90f})
        {
            float r=Mathf.Lerp(.974f,.054f,(y-3.48f)/(6.886f-3.48f));
            ribs.Turn(o,8,(y,r),(y+.005f,r+.012f),(y+.033f,r+.003f),(y+.04f,r-.015f));
        }
        paint.Install(gallery,"LanternDrum",MosqueHallPaint);
        trim.Install(gallery,"MosqueMinaretCrownBalconyRail",MosqueCornicePaint);
        recess.Install(gallery,"MosqueMinaretCrownBalconyDeck",MosqueRecessPaint);
        metal.Install(gallery,"TentedRoof",MosqueIronColour,"roof_metal");
        ribs.Install(gallery,"LanternSkirtRoof","3e7065","roof_metal");
        if (VillageSeason.Winter)
        {
            using var snow=new RoofWork();
            snow.Turn(o,8,(-.165f,1.79f),(-.097f,1.79f),(.041f,1.515f),(.04f,1.428f));
            snow.Turn(o,8,(2.486f,1.65f),(2.543f,1.65f),(2.576f,1.615f),(2.869f,.995f));
            snow.Install(gallery,"MosqueMinaretCrownSnow","e6ebef","snow_roof").CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        }
        BuildMinaretFinial(gallery);
    }

    private static void BuildMinaretFinial(Node3D gallery)
    {
        using var brass=new RoofWork();
        brass.Turn(Vector3.Zero,16,(6.797f,.064f),(6.808f,.086f),(6.864f,.086f),
            (6.889f,.033f),(6.958f,.033f),(6.982f,.071f),(7.023f,.089f),(7.064f,.079f),
            (7.10f,.028f),(7.16f,.028f),(7.189f,.054f),(7.222f,.054f),
            (7.252f,.018f),(7.414f,.018f));
        // A single tapered, closed metal section, horns up. The flat face
        // looks along the entrance axis, as in the previous village model.
        const int steps=32, sides=10;
        Vector3 Point(int i,int j)
        {
            float f=2f*i/steps-1;
            float a=Mathf.DegToRad(104)*f;
            var radial=new Vector3(0,-Mathf.Cos(a),Mathf.Sin(a));
            var width=(1-f*f);
            float phi=j*Mathf.Tau/sides;
            return Vector3.Up*7.727f+radial*(.345f+.073f*width*Mathf.Cos(phi))
                +Vector3.Right*(.033f*width*Mathf.Sin(phi));
        }
        for (int i=0;i<steps;i++)
            for (int j=0;j<sides;j++)
            {
                var a=Point(i,j); var b=Point(i+1,j); var c=Point(i+1,j+1); var d=Point(i,j+1);
                var axis=(Point(i,0)+Point(i,sides/2)+Point(i+1,0)+Point(i+1,sides/2))*.25f;
                brass.Face(a,b,c,d,(a+b+c+d)*.25f-axis);
            }
        brass.Install(gallery,"MosqueMinaretCrownCrescent","d6b570","metal");
    }

    private void MinaretSectorSolid(Node3D parent, string name, float inner, float outer,
        float from, float to, float top, float thickness, string colour, string surface)
    {
        Vector3 P(float r, float a, float y) => new(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
        var points = new[] { P(inner, from, top), P(outer, from, top), P(outer, to, top), P(inner, to, top),
            P(inner, from, top-thickness), P(outer, from, top-thickness), P(outer, to, top-thickness), P(inner, to, top-thickness) };
        using var mesh = new SurfaceTool(); mesh.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var (a,b,c,d) in new[] { (3,2,1,0), (4,5,6,7), (0,1,5,4), (1,2,6,5), (2,3,7,6), (3,0,4,7) })
        {
            var normal = (points[c]-points[a]).Cross(points[b]-points[a]).Normalized();
            foreach (var n in new[] { a,b,c,a,c,d }) { mesh.SetNormal(normal); mesh.SetUV(new(points[n].X, points[n].Z)); mesh.AddVertex(points[n]); }
        }
        var tread = mesh.Commit();
        parent.AddChild(new MeshInstance3D { Name = name, Mesh = tread, MaterialOverride = PainterlyMaterialLibrary.ForColor(colour, surface) });
        var body = new StaticBody3D { Name = name + "Body", CollisionLayer = 2, CollisionMask = 0 };
        body.SetMeta("collisionOwner", "act1-exterior-architecture");
        // Preserve the exact height of the narrow radial edges under the
        // rounded player capsule. No convex-hull rounding between risers.
        var contact = new ConcavePolygonShape3D { BackfaceCollision = true };
        contact.SetFaces(tread.GetFaces());
        body.AddChild(new CollisionShape3D { Name = "Contact", Shape = contact });
        parent.AddChild(body); _facilityBodies.Add(body);
    }

    private void MinaretContactRail(Node3D parent, string name, Vector3 from, Vector3 to)
    {
        var delta = to - from;
        FacilitySolid(parent, name, new(.04f, .04f, delta.Length()), (from + to) * .5f, "d5d0b7", "wood_furniture",
            new(-Mathf.Atan2(delta.Y, new Vector2(delta.X, delta.Z).Length()), Mathf.Atan2(delta.X, delta.Z), 0));
    }
}
