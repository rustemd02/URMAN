using Godot;

namespace Urman.Godot;

public static class RuralPropModels
{
    /// <summary>VIS-051: the metric body this furniture family is built to, so the
    /// talking group can be tied to a real seated person instead of to a camera.
    /// Seat height, table crown, the reach of a resting hand and the height of a
    /// seated face above the same floor.</summary>
    public const float SeatCrownMetres = .457f;
    public const float TableCrownMetres = .765f;
    public const float HandReachMetres = .62f;
    public const float FaceAboveSeatMetres = .58f;
    public const float HandAboveSeatMetres = .20f;

    /// <summary>VIS-051: the resting place of a cup or a lamp for a person seated at
    /// <paramref name="seated"/> (a point on the room floor), on the table crown,
    /// inside the arc a resting hand actually reaches. Nothing is placed further than
    /// the forearm, so the thing reads as used rather than as studio dressing.</summary>
    public static Vector3 HandRestPoint(Vector3 seated,float yawDegrees,float forward=.45f,float side=0f)
    {
        var yaw=Mathf.DegToRad(yawDegrees);
        var dir=new Vector3(Mathf.Sin(yaw),0f,Mathf.Cos(yaw));
        var across=new Vector3(dir.Z,0f,-dir.X);
        var reach=Mathf.Clamp(forward,.10f,HandReachMetres);
        return seated+Vector3.Up*TableCrownMetres+dir*reach+across*Mathf.Clamp(side,-.35f,.35f);
    }

    /// <summary>VIS-051: does this piece actually cover the seated person's face from
    /// the guest's eye line? Only a real overlap along that line counts; a thing that
    /// merely sits behind the person is background, not an obstacle.</summary>
    public static bool CoversFace(Vector3 face,Vector3 eyeLineEnd,Aabb piece,float tolerance=.02f)
    {
        var to=eyeLineEnd-face;
        var length=to.Length();
        if(length<.01f)return false;
        to/=length;
        var centre=piece.GetCenter();
        var closest=(centre-face).Dot(to);
        if(closest<0f||closest>length)return false;
        var hit=face+to*closest;
        return Mathf.Abs(hit.X-centre.X)<piece.Size.X*.5f+tolerance
            &&Mathf.Abs(hit.Y-centre.Y)<piece.Size.Y*.5f+tolerance
            &&Mathf.Abs(hit.Z-centre.Z)<piece.Size.Z*.5f+tolerance;
    }
    private static Material M(string kind,string tint="ffffff")=>RuralPropMaterials.Surface(kind,tint);
    private static Node3D Root(Node3D parent,string name,Vector3 at,float yaw=0)
    {
        var node=new Node3D{Name=name,Position=at,RotationDegrees=new(0,yaw,0)};
        node.SetMeta("modelOwner",nameof(RuralPropModels));node.SetMeta("assetContract","TX29 metric UV / actual geometry / reused surfaces with explicit pending replacements");
        parent.AddChild(node);return node;
    }
    public static Node3D Chair(Node3D parent, string name, Vector3 at, float yaw = 0)
    {
        var r = Root(parent, name, at, yaw);
        var ply = M("plywood", "f9e3be");
        var steel = M("steel", "42655d");
        var rubber = M("rubber");
        var rivet = M("metal");
        RuralPropGeometry.Part(r, "BentPlywoodSeat", RuralPropGeometry.BowedPanel(.42f, .39f, .018f, .048f, .012f),
            new(0, SeatCrownMetres, 0), ply, new(-90, 0, 0));
        RuralPropGeometry.Part(r, "BentPlywoodBack", RuralPropGeometry.BowedPanel(.40f, .27f, .018f, .048f, .024f),
            new(0, .756f, -.20f), ply, new(-8, 0, 0));
        foreach (float x in new[] { -.17f, .17f })
        {
            // The rails touch the raised sides of the bowed seat at y=.456.
            RuralPropGeometry.Tube(r, "FrontLeg", new(x, .020f, .17f), new(x, .444f, .14f), .012f, steel, 12);
            RuralPropGeometry.Tube(r, "RearLeg", new(x, .020f, -.21f), new(x, .444f, -.16f), .012f, steel, 12);
            RuralPropGeometry.Tube(r, "SeatRail", new(x, .444f, .155f), new(x, .444f, -.166f), .012f, steel, 12);
            RuralPropGeometry.Tube(r, "BackReturn", new(x, .409f, -.164f), new(x, .433f, -.221f), .011f, steel, 12);
            RuralPropGeometry.Tube(r, "BackUpright", new(x, .429f, -.221f), new(x, .626f, -.183f), .011f, steel, 12);
            RuralPropGeometry.Tube(r, "BackMount", new(x, .625f, -.183f), new(x, .869f, -.217f), .011f, steel, 12);
            foreach (float z in new[] { .17f, -.21f })
                RuralPropGeometry.Tube(r, "RubberFoot", new(x, 0, z), new(x, .034f, z), .0155f, rubber, 12);
            foreach (float y in new[] { .67f, .83f })
            {
                float front = -.20f + (.024f * .85f * .85f + .009f) / Mathf.Cos(Mathf.DegToRad(8))
                    - (y - .756f) * Mathf.Tan(Mathf.DegToRad(8));
                RuralPropGeometry.Tube(r, "BackRivet", new(x, y, front - .024f), new(x, y, front + .002f), .006f, rivet, 10);
            }
            RuralPropGeometry.Tube(r, "SideBrace", new(x, .22f, .156f), new(x, .22f, -.186f), .009f, steel, 10);
        }
        foreach (float z in new[] { -.116f, .109f })
            RuralPropGeometry.Tube(r, "CrossBrace", new(-.17f, .436f, z), new(.17f, .436f, z), .011f, steel, 12);
        return r;
    }

    public static Node3D Desk(Node3D parent, string name, Vector3 at, float yaw, float w, float d, float h)
    {
        var r = Root(parent, name, at, yaw);
        var steel = M("steel", "46675f");
        var trim = M("wood", "99643f");
        var cap = M("rubber");
        var bolt = M("metal");
        float span = w * .5f - .075f;
        float reach = d * .5f - .085f;
        // The archive table assigns its own finish by this exact name. The police writing pad rests at h.
        RuralPropGeometry.Block(r, "LaminatedTop", new(w, .035f, d), new(0, h - .0175f, 0), M("laminate"), .007f);
        foreach (float sign in new[] { -1f, 1f })
        {
            RuralPropGeometry.Part(r, "EdgeBand", RuralPropGeometry.ChamferBox(new(w - .01f, .028f, .006f), .002f),
                new(0, h - .0175f, sign * (d * .5f - .002f)), trim);
            RuralPropGeometry.Part(r, "EndBand", RuralPropGeometry.ChamferBox(new(.006f, .028f, d - .01f), .002f),
                new(sign * (w * .5f - .002f), h - .0175f, 0), trim);
            float x = sign * span;
            foreach (float z in new[] { -reach, reach })
            {
                RuralPropGeometry.Tube(r, "SteelLeg", new(x, .022f, z), new(x, h - .046f, z), .018f, steel, 12);
                RuralPropGeometry.Tube(r, "LegCap", new(x, 0, z), new(x, .039f, z), .021f, cap, 12);
                RuralPropGeometry.Tube(r, "CountersunkBolt", new(x, h - .006f, z), new(x, h + .0004f, z), .005f, bolt, 10);
            }
            RuralPropGeometry.Tube(r, "EndBrace", new(x, .22f, -reach), new(x, .22f, reach), .014f, steel, 12);
            RuralPropGeometry.Part(r, "TopRail", RuralPropGeometry.ChamferBox(new(.039f, .034f, d - .134f), .004f),
                new(x, h - .052f, 0), steel);
        }
        // Recessed plywood apron in front of the rear uprights. Keep the centre clear for the knees.
        RuralPropGeometry.Part(r, "ModestyPanel", RuralPropGeometry.ChamferBox(new(w - .115f, .20f, .016f), .003f),
            new(0, h - .169f, -reach + .025f), M("plywood", "c6a579"));
        foreach (float x in new[] { -span, span })
            foreach (float y in new[] { h - .093f, h - .244f })
                RuralPropGeometry.Tube(r, "PanelBolt", new(x, y, -reach), new(x, y, -reach + .035f), .007f, bolt, 10);
        RuralPropGeometry.Part(r, "FrontApron", RuralPropGeometry.ChamferBox(new(2 * span - .038f, .048f, .027f), .003f),
            new(0, h - .059f, reach), steel);
        RuralPropGeometry.Tube(r, "CrossRail", new(-span, .22f, -reach), new(span, .22f, -reach), .014f, steel, 12);
        return r;
    }

    public static Node3D Stool(Node3D parent, string name, Vector3 at)
    {
        var r = Root(parent, name, at);
        var wood = M("wood", "c49972");
        var frame = M("wood", "956844");
        RuralPropGeometry.Block(r, "Seat", new(.32f, .038f, .32f), new(0, .443f, 0), wood, .015f);
        var leg = RuralPropGeometry.Lathe("tea-stool-leg",
            [new(0, 0), new(.017f, 0), new(.020f, .005f), new(.015f, .029f), new(.020f, .14f),
             new(.020f, .19f), new(.016f, .20f), new(.012f, .263f), new(.021f, .32f),
             new(.023f, .332f), new(.019f, .342f), new(.023f, .35f), new(.023f, .427f), new(0, .427f)], 12);
        foreach (float x in new[] { -.12f, .12f })
        foreach (float z in new[] { -.12f, .12f })
        {
            var foot = new Vector3(x * 1.15f, .001f, z * 1.15f);
            var axis = (new Vector3(x, .426f, z) - foot).Normalized();
            var member = RuralPropGeometry.Part(r, "TurnedLeg", leg, foot, frame);
            member.Basis = new Basis(new Quaternion(Vector3.Up, axis));
        }
        foreach (float s in new[] { -1f, 1f })
        {
            RuralPropGeometry.Part(r, "SideSkirt", RuralPropGeometry.ChamferBox(new(.021f, .06f, .218f), .003f),
                new(s * .121f, .394f, 0), frame);
            RuralPropGeometry.Part(r, "EndSkirt", RuralPropGeometry.ChamferBox(new(.218f, .06f, .021f), .003f),
                new(0, .394f, s * .121f), frame);
            RuralPropGeometry.Tube(r, "SideStretcher", new(s * .13f, .18f, -.13f), new(s * .13f, .18f, .13f), .012f, wood, 10);
            RuralPropGeometry.Tube(r, "CrossStretcher", new(-.13f, .15f, s * .132f), new(.13f, .15f, s * .132f), .012f, wood, 10);
        }
        return r;
    }

    // The source is centred on the frame. Seat boards span z=-.19..+.29,
    // crown y=.46. Keep props, snow and authored seat contacts on that plane.
    internal static Node3D SlattedBench(Node3D parent, string name, Vector3 at, float yaw,
        float width, float crown, float depth)
    {
        const string path = "res://assets/generated/village_bench.glb";
        var scene = ResourceLoader.Load<PackedScene>(path)
            ?? throw new System.InvalidOperationException("Missing bench model " + path);
        var model = scene.Instantiate<Node3D>();
        model.Name = name;
        model.RotationDegrees = new(0, yaw, 0);
        model.Scale = new(width / 1.9f, crown / .46f, depth / .48f);
        model.Position = at - model.Basis.Z * .05f;
        model.SetMeta("slattedBench", true);
        parent.AddChild(model);
        return model;
    }

    public static Node3D Bench(Node3D parent,string name,Vector3 at,float yaw=0,float width=1.8f,bool backrest=true)
    {
        if (backrest) return SlattedBench(parent, name, at, yaw, width, .475f, .42f);

        var r=Root(parent,name,at,yaw);
        var wood=M("wood");
        var steel=M("steel","546459");
        foreach(var z in new[]{-.14f,0,.14f})
            RuralPropGeometry.Block(r,"SeatPlank",new(width,.04f,.125f),new(0,.46f,z),wood,.008f);

        // A third trestle carries the long pavilion and window seats.
        var span=width*.36f;
        var supports=width>2.2f ? new[]{-span,0f,span} : new[]{-span,span};
        RuralPropGeometry.Tube(r,"TieRail",new(-span,.396f,0),new(span,.396f,0),.02f,steel);
        foreach(var x in supports)
        {
            RuralPropGeometry.Tube(r,"SeatSupport",new(x,.416f,-.19f),new(x,.416f,.19f),.024f,steel);
            foreach(var side in new[]{-1f,1f})
            {
                var foot=side*.19f;
                RuralPropGeometry.Tube(r,side<0?"RearLeg":"FrontLeg",new(x,.01f,foot),new(x,.416f,side*.14f),.023f,steel);
                RuralPropGeometry.Tube(r,"Brace",new(x,.16f,side*.17f),new(x,.396f,0),.014f,steel);
                RuralPropGeometry.Block(r,"FootPlate",new(.12f,.012f,.10f),new(x,.006f,foot),steel,.003f);
            }
            foreach(var z in new[]{-.14f,0,.14f})
                RuralPropGeometry.Tube(r,"SeatBolt",new(x,.478f,z),new(x,.483f,z),.008f,M("metal"),10);
        }
        return r;
    }
    public static Node3D Radiator(Node3D parent, string name, Vector3 at, float width = 1.1f, float yaw = 0)
    {
        var r = Root(parent, name, at, yaw);
        var enamel = M("steel", "e8e3d6");
        var union = M("metal", "978c77");
        var n = Mathf.Max(3, Mathf.RoundToInt(width / .085f));
        const float low = .075f, high = .525f;
        // The cast shoulders flare where each waterway enters the two headers.
        // Leave the channels between and behind the columns completely open.
        var column = RuralPropGeometry.Lathe("radiator-waisted-column",
            [new(.031f, -.214f), new(.032f, -.19f), new(.026f, -.165f),
             new(.023f, -.122f), new(.023f, .122f), new(.026f, .165f),
             new(.032f, .19f), new(.031f, .214f)], 12);
        var header = RuralPropGeometry.Lathe("radiator-domed-header",
            [new(0, -.081f), new(.022f, -.079f), new(.032f, -.073f),
             new(.036f, -.062f), new(.036f, .062f), new(.032f, .073f),
             new(.022f, .079f), new(0, .081f)], 12);
        for (var i = 0; i < n; i++)
        {
            var x = (i - (n - 1) * .5f) * .085f;
            RuralPropGeometry.Part(r, "SectionColumn", column, new(x, .30f, -.046f), enamel);
            RuralPropGeometry.Part(r, "SectionColumn", column, new(x, .30f, .046f), enamel);
            RuralPropGeometry.Part(r, "UpperHeader", header, new(x, high, 0), enamel, new(90, 0, 0));
            RuralPropGeometry.Part(r, "LowerHeader", header, new(x, low, 0), enamel, new(90, 0, 0));
        }

        // Upper supply and lower return are on opposite ends. The narrow end plugs
        // close the unused ports. Both risers stay inside the original lateral span.
        var left = -width * .5f - .014f;
        var right = width * .5f + .065f;
        var lowerEnd = (n - 1) * .0425f + .042f;
        foreach (var y in new[] { low, high })
            RuralPropGeometry.Tube(r, "NippleRail", new(left, y, 0), new(y == high ? right : lowerEnd, y, 0), .021f, enamel, 12);
        RuralPropGeometry.Tube(r, "BlankingPlug", new(left - .016f, high, 0), new(left + .004f, high, 0), .026f, enamel, 6);
        RuralPropGeometry.Tube(r, "BlankingPlug", new(lowerEnd - .006f, low, 0), new(lowerEnd + .009f, low, 0), .026f, enamel, 6);
        var drop = at.Y is >= .12f and <= .23f ? at.Y : .13f;
        foreach (var supply in new[] { false, true })
        {
            var x = supply ? right : left;
            var y = supply ? high : low;
            RuralPropGeometry.Tube(r, supply ? "FeedPipe" : "ReturnPipe",
                new(x, -drop, 0), new(x, y, 0), .013f, enamel, 12);
            RuralPropGeometry.Tube(r, "FloorCollar", new(x, -drop, 0), new(x, .009f - drop, 0), .021f, enamel, 12);
            RuralPropGeometry.Tube(r, "UnionNut", new(x, y - .045f, 0), new(x, y - .021f, 0), .022f, union, 6);
        }
        RuralPropGeometry.Tube(r, "ReturnElbow", new(left, low - .029f, 0), new(left, low + .019f, 0), .021f, enamel, 12);
        var valve = RuralPropGeometry.Lathe("radiator-valve-body",
            [new(.021f, -.032f), new(.027f, -.028f), new(.03f, -.014f),
             new(.03f, .009f), new(.018f, .021f), new(.018f, .03f),
             new(.009f, .033f), new(.009f, .051f)], 12);
        RuralPropGeometry.Part(r, "Valve", valve, new(right, high, 0), union, new(0, 0, -90));
        var knob = RuralPropGeometry.Lathe("radiator-handwheel",
            [new(0, .045f), new(.014f, .045f), new(.016f, .056f), new(.028f, .061f),
             new(.029f, .072f), new(.025f, .076f), new(.009f, .076f), new(0, .072f)], 12);
        RuralPropGeometry.Part(r, "ValveKnob", knob, new(right, high, 0), M("plastic", "783d32"), new(0, 0, -90));
        RuralPropGeometry.Tube(r, "SpindleBolt", new(right + .071f, high, 0), new(right + .079f, high, 0), .007f, union, 6);
        return r;
    }

    public static Node3D Cup(Node3D parent, string name, Vector3 at)
    {
        var r = Root(parent, name, at);
        var china = M("ceramic", "faf3e6");
        var glaze = M("ceramic", "30676b");
        // The garden's tea disc sits 56 mm above the foot, radius 40 mm.
        var body = RuralPropGeometry.Lathe("tea-footed-cup", [
            new(0, .003f), new(.024f, .003f), new(.025f, 0), new(.029f, 0),
            new(.030f, .004f), new(.035f, .008f), new(.039f, .016f),
            new(.042f, .034f), new(.043f, .056f), new(.045f, .071f),
            new(.044f, .074f), new(.042f, .074f), new(.041f, .072f),
            new(.0396f, .056f), new(.038f, .032f), new(.034f, .017f),
            new(.026f, .010f), new(0, .010f)
        ], 32);
        RuralPropGeometry.Part(r, "HollowCup", body, Vector3.Zero, china);
        RuralPropGeometry.Part(r, "GlazeBand", RuralPropGeometry.Lathe("cup-blue-line",
            [new(.043f, .059f), new(.0438f, .059f), new(.0444f, .063f), new(.0435f, .063f)], 32), Vector3.Zero, glaze);
        var loop = RuralPropGeometry.CeramicSweep("cup-ear", [
            new(.040f, .020f, .005f), new(.055f, .025f, .004f),
            new(.066f, .039f, .004f), new(.067f, .054f, .005f),
            new(.058f, .062f, .005f), new(.042f, .059f, .006f)
        ]);
        RuralPropGeometry.Part(r, "Handle", loop, Vector3.Zero, china);
        return r;
    }

    public static Node3D Teapot(Node3D parent, string name, Vector3 at)
    {
        var r = Root(parent, name, at);
        var china = M("ceramic", "faf3e6");
        var glaze = M("ceramic", "30676b");
        var body = RuralPropGeometry.Lathe("pot-bellied-china", [
            new(0, .003f), new(.041f, .003f), new(.043f, 0), new(.051f, 0),
            new(.052f, .006f), new(.067f, .013f), new(.080f, .027f),
            new(.088f, .046f), new(.089f, .062f), new(.083f, .083f),
            new(.071f, .099f), new(.055f, .111f), new(.051f, .117f),
            new(.052f, .122f), new(.046f, .122f), new(.045f, .108f)
        ], 36);
        RuralPropGeometry.Part(r, "PotBody", body, Vector3.Zero, china);
        RuralPropGeometry.Part(r, "GlazeBand", RuralPropGeometry.Lathe("pot-blue-line",
            [new(.053f, .113f), new(.0543f, .113f), new(.0516f, .117f), new(.052f, .119f), new(.051f, .119f)], 36), Vector3.Zero, glaze);
        RuralPropGeometry.Part(r, "Lid", RuralPropGeometry.Lathe("pot-domed-lid",
            [new(0, .121f), new(.053f, .121f), new(.054f, .124f), new(.049f, .127f),
             new(.036f, .131f), new(.017f, .134f), new(0, .134f)], 36), Vector3.Zero, china);
        RuralPropGeometry.Part(r, "LidKnob", RuralPropGeometry.Lathe("pot-knob",
            [new(.010f, .133f), new(.008f, .137f), new(.013f, .142f), new(.012f, .146f),
             new(.008f, .149f), new(0, .149f)], 18), Vector3.Zero, glaze);
        var neck = RuralPropGeometry.CeramicSweep("pouring-lip", [
            new(.068f, .043f, .023f), new(.097f, .055f, .020f),
            new(.114f, .078f, .014f), new(.126f, .104f, .011f),
            new(.137f, .115f, .012f), new(.145f, .119f, .014f)
        ], .003f);
        RuralPropGeometry.Part(r, "SpoutMouth", neck, Vector3.Zero, china);
        var loop = RuralPropGeometry.CeramicSweep("pot-ear", [
            new(-.069f, .021f, .010f), new(-.095f, .026f, .007f),
            new(-.117f, .052f, .007f), new(-.121f, .081f, .008f),
            new(-.108f, .102f, .009f), new(-.085f, .106f, .009f),
            new(-.062f, .098f, .011f)
        ]);
        RuralPropGeometry.Part(r, "Handle", loop, Vector3.Zero, china);
        return r;
    }

    public static Node3D Samovar(Node3D parent, string name, Vector3 at)
    {
        var r = Root(parent, name, at);
        var brass = M("brass");
        var wood = M("wood", "65402a");

        // Four feet bear on the square plinth. The circular firebox sits on its top.
        foreach (var x in new[] { -.07f, .07f })
        foreach (var z in new[] { -.07f, .07f })
            RuralPropGeometry.Part(r, "Foot", RuralPropGeometry.ChamferBox(new(.026f, .032f, .026f), .005f), new(x, .016f, z), brass);
        RuralPropGeometry.Part(r, "Plinth", RuralPropGeometry.ChamferBox(new(.17f, .018f, .17f), .004f), new(0, .04f, 0), brass);
        var body = RuralPropGeometry.Lathe("urn-turned-brass", [
            new(.076f, .048f), new(.079f, .052f), new(.079f, .057f), new(.065f, .062f),
            new(.061f, .074f), new(.061f, .089f), new(.069f, .092f), new(.069f, .097f),
            new(.089f, .104f), new(.112f, .121f), new(.126f, .145f), new(.134f, .18f),
            new(.135f, .225f), new(.13f, .26f), new(.116f, .293f), new(.1f, .311f),
            new(.101f, .318f), new(.113f, .321f), new(.115f, .326f), new(.11f, .33f),
            new(.103f, .331f), new(.103f, .334f), new(.114f, .336f), new(.114f, .341f),
            new(.102f, .344f), new(.092f, .351f), new(.062f, .359f), new(.049f, .359f),
            new(.046f, .364f), new(.046f, .37f), new(.037f, .375f), new(.037f, .408f),
            new(.05f, .429f), new(.054f, .432f), new(.054f, .44f), new(.049f, .44f),
            new(.047f, .433f), new(.032f, .409f), new(.032f, .343f), new(0, .343f)
        ], 36);
        // SeasonTea anchors the steam at the rolled chimney lip, exactly .44 m.
        RuralPropGeometry.Part(r, "Body", body, Vector3.Zero, brass);
        var grip = RuralPropGeometry.Lathe("urn-side-grip", [
            new(0, -.046f), new(.012f, -.046f), new(.014f, -.041f), new(.011f, -.032f),
            new(.012f, 0), new(.011f, .032f), new(.014f, .041f), new(.012f, .046f), new(0, .046f)
        ], 12);
        var knob = RuralPropGeometry.Lathe("urn-lid-knob", [
            new(.008f, 0), new(.007f, .011f), new(.013f, .017f), new(.012f, .023f), new(0, .026f)
        ], 12);
        foreach (var side in new[] { -1f, 1f })
        {
            foreach (var z in new[] { -.042f, .042f })
                RuralPropGeometry.Tube(r, "HandleBracket", new(side * .111f, .269f, z),
                    new(side * .16f, .25f, z), .007f, brass, 10);
            RuralPropGeometry.Part(r, "WoodGrip", grip, new(side * .16f, .25f, 0), wood, new(90, 0, 0));
            RuralPropGeometry.Part(r, "LidKnob", knob, new(side * .076f, .352f, 0), wood);
        }

        // A separate spindle links the cross key to the tap. Leave the mouth open below.
        RuralPropGeometry.Tube(r, "TapCollar", new(0, .14f, .113f), new(0, .14f, .132f), .022f, brass, 16);
        RuralPropGeometry.Tube(r, "Tap", new(0, .14f, .127f), new(0, .14f, .181f), .01f, brass, 14);
        RuralPropGeometry.Tube(r, "Spindle", new(0, .128f, .152f), new(0, .17f, .152f), .009f, brass, 12);
        RuralPropGeometry.Tube(r, "TapKey", new(-.025f, .169f, .152f), new(.025f, .169f, .152f), .006f, brass, 10);
        var spout = RuralPropGeometry.Lathe("urn-open-spout", [
            new(.007f, .135f), new(.007f, .11f), new(.011f, .11f), new(.011f, .115f),
            new(.009f, .119f), new(.011f, .14f), new(.008f, .147f), new(0, .149f)
        ], 16);
        RuralPropGeometry.Part(r, "TapSpout", spout, new(0, 0, .18f), brass);
        return r;
    }
}
