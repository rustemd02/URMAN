using Godot;

namespace Urman.Godot;

/// <summary>Physical, scene-local light sources for the forest loop. The
/// light comes from objects that have fallen or been left on the trail.</summary>
public partial class W01Controller
{
    private Node3D? _prologueBeaconSet;
    private SpotLight3D? _crossingBeaconLight, _shoulderBeaconLight;
    private StandardMaterial3D? _crossingBeaconLens, _shoulderBeaconLens;
    private Vector3 _shoulderBeaconSwitch;
    private bool _beaconShoulderActive;

    /// <summary>Build both lamps once; phase changes only switch their real lights.</summary>
    private void BuildBeacons(Node3D owner)
    {
        if (_prologueBeaconSet is { } existing && GodotObject.IsInstanceValid(existing)) return;
        var set = _prologueBeaconSet = new Node3D { Name = "ProloguePhysicalBeacons" };
        set.SetMeta("presentationOnly", true);
        owner.AddChild(set);

        var iron = PainterlyMaterialLibrary.ForColor("303438", "metal");
        var wornIron = PainterlyMaterialLibrary.ForColor("625f52", "metal");
        var brass = PainterlyMaterialLibrary.ForColor("9b7745", "metal");
        var wood = PainterlyMaterialLibrary.ForColor("594938", "wood_facade");
        var blueCloth = PainterlyMaterialLibrary.ForColor("405d73", "cloth");
        var snow = PainterlyMaterialLibrary.ForColor("e3eaf0", "snow_roof");
        var print = PainterlyMaterialLibrary.ForColor("718496", "snow_roof");
        var glass = new StandardMaterial3D
        {
            AlbedoColor = new Color("463e32"), EmissionEnabled = true,
            Emission = new Color("ffc86b"), EmissionEnergyMultiplier = .06f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };

        MeshInstance3D Cylinder(Node3D parent, string name, float radius, float height, Vector3 at, Material material, int sides = 16)
        {
            var part = new MeshInstance3D
            {
                Name = name, Position = at,
                Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = height, RadialSegments = sides },
                MaterialOverride = material
            };
            parent.AddChild(part);
            return part;
        }
        MeshInstance3D Ball(Node3D parent, string name, Vector3 at, Vector3 scale, Material material)
        {
            var part = new MeshInstance3D
            {
                Name = name, Position = at, Scale = scale,
                Mesh = new SphereMesh { Radius = .5f, Height = 1f, RadialSegments = 16, Rings = 8 },
                MaterialOverride = material
            };
            parent.AddChild(part);
            return part;
        }
        MeshInstance3D Board(Node3D parent, string name, Vector3 size, Vector3 at, Material material, Vector3? rotation = null)
        {
            var part = new MeshInstance3D
            {
                Name = name, Position = at, Rotation = rotation ?? Vector3.Zero,
                Mesh = RuralPropGeometry.BevelBox(size, .01f), MaterialOverride = material
            };
            parent.AddChild(part);
            return part;
        }
        SpotLight3D LampLight(Node3D parent, string name, Vector3 origin, Vector3 target, Color tint, float energy)
        {
            var light = new SpotLight3D
            {
                Name = name, Position = origin, Visible = false, LightColor = tint,
                LightEnergy = energy, SpotRange = 19f, SpotAngle = 39f,
                SpotAngleAttenuation = .82f, SpotAttenuation = .68f,
                LightSpecular = .08f, ShadowEnabled = true, ShadowBias = .055f, ShadowBlur = 1.8f
            };
            light.Basis = Basis.LookingAt((target - origin).Normalized(), Vector3.Up);
            parent.AddChild(light);
            return light;
        }

        // First lamp: a battered electric hand lamp lies in the shoulder snow,
        // lens aimed across the route. The body and its bent wire guard touch down.
        var tangent = (PrologueRoutePoint(28f, 0f) - PrologueRoutePoint(26f, 0f)).Normalized();
        var across = Vector3.Up.Cross(tangent).Normalized();
        var crossingAt = PrologueRoutePoint(27f, 2.1f);
        crossingAt.Y = ForestGroundHeight(crossingAt.X, crossingAt.Z) + .005f;
        var crossingTarget = PrologueRoutePoint(28.7f, -.7f, .02f);
        var crossing = new Node3D { Name = "LanternInCrossingSnow" };
        set.AddChild(crossing);
        // The long body points down its own -Z axis toward the trail.
        var crossingLensAt = crossingAt + Vector3.Up * .11f;
        var beamDir = (crossingTarget - crossingLensAt).Normalized();
        var lampBasis = Basis.LookingAt(beamDir, Vector3.Up) * Basis.FromEuler(new Vector3(-Mathf.Pi / 2f, 0f, 0f));
        var housing = Cylinder(crossing, "HandLampEnamelHousing", .105f, .43f, crossingAt + beamDir * .12f + Vector3.Up * .11f, iron, 20);
        housing.Basis = lampBasis;
        var nose = Cylinder(crossing, "WornBrassRim", .113f, .045f, crossingAt + beamDir * .34f + Vector3.Up * .11f, brass, 20);
        nose.Basis = lampBasis;
        var rear = Cylinder(crossing, "BatteryCap", .11f, .035f, crossingAt - beamDir * .095f + Vector3.Up * .11f, wornIron, 20);
        rear.Basis = lampBasis;
        var lens = Ball(crossing, "AmberGlassLens", crossingAt + beamDir * .37f + Vector3.Up * .11f, new Vector3(.16f, .16f, .075f), glass);
        lens.Quaternion = Basis.LookingAt(beamDir, Vector3.Up).GetRotationQuaternion();
        _crossingBeaconLens = (StandardMaterial3D)glass.Duplicate();
        lens.MaterialOverride = _crossingBeaconLens;
        // A rigid bail follows the housing, even where the trail curves across it.
        var gripSide = Vector3.Up.Cross(beamDir).Normalized() * .065f;
        var gripUp = beamDir.Cross(gripSide).Normalized();
        var gripBack = crossingLensAt + gripUp * .078f;
        var gripTop = crossingLensAt + gripUp * .16f + beamDir * .04f;
        var gripFront = crossingLensAt + beamDir * .31f + gripUp * .078f;
        foreach (var side in new[] { -gripSide, gripSide })
        {
            RuralPropGeometry.Tube(crossing, "BailMount", gripBack + side, gripTop + side, .009f, brass, 8);
            RuralPropGeometry.Tube(crossing, "BailRail", gripTop + side, gripFront + side, .009f, brass, 8);
        }
        RuralPropGeometry.Tube(crossing, "CarryGrip", gripTop - gripSide, gripTop + gripSide, .014f, wornIron, 8);
        // Six compressed pairs arrive at the lamp; the long narrow trough records
        // the heavy object being dragged before it was dropped in the snow.
        var prints = new Node3D { Name = "PairedPressedFootprints" };
        set.AddChild(prints);
        for (var pair = 0; pair < 6; pair++)
        {
            var z = 2.45f - pair * .43f;
            foreach (var side in new[] { -.105f, .105f })
            {
                var at = crossingAt - tangent * z + across * side;
                at.Y = ForestGroundHeight(at.X, at.Z) - .008f;
                var depression = Ball(prints, $"PressedBoot_{pair}_{side}", at, new Vector3(.115f, .022f, .24f), print);
                depression.Quaternion = Basis.LookingAt(tangent, Vector3.Up).GetRotationQuaternion();
                var rimAt = at + Vector3.Up * .014f;
                var lip = Ball(prints, $"SnowLip_{pair}_{side}", rimAt, new Vector3(.132f, .014f, .26f), snow);
                lip.Quaternion = Basis.LookingAt(tangent, Vector3.Up).GetRotationQuaternion();
            }
        }
        var rutStart = crossingAt - tangent * 2.75f - across * .33f;
        var rutEnd = crossingAt - tangent * .14f - across * .12f;
        rutStart.Y = ForestGroundHeight(rutStart.X, rutStart.Z) + .012f;
        rutEnd.Y = ForestGroundHeight(rutEnd.X, rutEnd.Z) + .012f;
        var rut = Ball(prints, "NarrowDragFurrow", (rutStart + rutEnd) * .5f - Vector3.Up * .014f,
            new Vector3(.085f, .013f, rutStart.DistanceTo(rutEnd)), print);
        rut.Quaternion = Basis.LookingAt(rutEnd-rutStart, Vector3.Up).GetRotationQuaternion();
        // Keep shadow-casting emitters beyond the convex lens and the brass rim.
        var crossingSource = lens.Position + beamDir * .065f;
        _crossingBeaconLight = LampLight(crossing, "HandLampSpotlight", crossingSource, crossingTarget,
            new Color("ffd18a"), 2.35f);
        // Second lamp is the same battered pattern, fixed to a roadside stake.
        // Blue cloth tied below it catches the light before the player sees its source.
        var shoulderCenter = HutTrailPoint(.34f);
        var shoulderTangent = (HutTrailPoint(.37f) - HutTrailPoint(.31f)).Normalized();
        var shoulderAcross = Vector3.Up.Cross(shoulderTangent).Normalized();
        var shoulderAt = shoulderCenter + shoulderAcross * 2.05f;
        shoulderAt.Y = ForestGroundHeight(shoulderAt.X, shoulderAt.Z);
        var shoulderTarget = shoulderCenter - shoulderAcross * .5f + shoulderTangent * .9f;
        shoulderTarget.Y = ForestGroundHeight(shoulderTarget.X, shoulderTarget.Z) + .035f;
        var shoulder = new Node3D { Name = "LanternOnBlueClothStake" };
        set.AddChild(shoulder);
        // A split, weather-darkened stake and an old diagonal brace show how it stays up.
        var stake = Cylinder(shoulder, "SplitFenceStake", .055f, 1.63f, shoulderAt + Vector3.Up * .81f, wood, 10);
        stake.RotationDegrees = new Vector3(1.5f, 0f, -.8f);
        Board(shoulder, "StakeFootBrace", new Vector3(.43f, .06f, .07f), shoulderAt + Vector3.Up * .18f, wornIron,
            new Vector3(0f, 0f, Mathf.Pi / 2f));
        Board(shoulder, "StakeShortBrace", new Vector3(.48f, .055f, .07f), shoulderAt + Vector3.Up * .58f + shoulderAcross * .11f,
            wood, new Vector3(0f, 0f, -.34f));
        Board(shoulder, "BlueClothKnot", new Vector3(.18f, .09f, .12f), shoulderAt + Vector3.Up * 1.02f, blueCloth,
            new Vector3(.08f, -.2f, .1f));
        Board(shoulder, "BlueClothTailLong", new Vector3(.12f, .38f, .025f), shoulderAt + Vector3.Up * .81f + shoulderAcross * .1f,
            blueCloth, new Vector3(.12f, -.1f, -.12f));
        Board(shoulder, "BlueClothTailShort", new Vector3(.11f, .23f, .025f), shoulderAt + Vector3.Up * .89f - shoulderAcross * .11f,
            blueCloth, new Vector3(-.12f, .17f, .24f));
        RuralPropGeometry.Tube(shoulder, "ClothTieLoop", shoulderAt + Vector3.Up * 1.01f - shoulderAcross * .1f,
            shoulderAt + Vector3.Up * 1.01f + shoulderAcross * .1f, .018f, blueCloth, 8);

        var shoulderAxis = shoulderAt + Vector3.Up * 1.4f;
        var shoulderDir = (shoulderTarget - shoulderAxis).Normalized();
        // The second body keeps the same model details; a low loop and bracket bolt it to the stake.
        var shoulderHousing = Cylinder(shoulder, "HandLampEnamelHousing", .105f, .43f,
            shoulderAxis + shoulderDir * .12f, iron, 20);
        shoulderHousing.Basis = Basis.LookingAt(shoulderDir, Vector3.Up) * Basis.FromEuler(new Vector3(-Mathf.Pi / 2f, 0f, 0f));
        var shoulderNose = Cylinder(shoulder, "WornBrassRim", .113f, .045f,
            shoulderAxis + shoulderDir * .34f, brass, 20);
        shoulderNose.Basis = shoulderHousing.Basis;
        var shoulderLensMaterial = (StandardMaterial3D)glass.Duplicate();
        _shoulderBeaconLens = shoulderLensMaterial;
        var shoulderLens = Ball(shoulder, "AmberGlassLens", shoulderAxis + shoulderDir * .37f,
            new Vector3(.16f, .16f, .075f), shoulderLensMaterial);
        shoulderLens.Quaternion = Basis.LookingAt(shoulderDir, Vector3.Up).GetRotationQuaternion();
        RuralPropGeometry.Tube(shoulder, "StakeLampClamp", shoulderAt + Vector3.Up * 1.31f - shoulderAcross * .13f,
            shoulderAt + Vector3.Up * 1.31f + shoulderAcross * .13f, .018f, wornIron, 10);
        _shoulderBeaconSwitch = shoulderAt + Vector3.Up * 1.13f + shoulderAcross * .08f;
        var shoulderSource = shoulderLens.Position + shoulderDir * .065f;
        _shoulderBeaconLight = LampLight(shoulder, "StakeLampSpotlight", shoulderSource, shoulderTarget,
            new Color("ffd18a"), 2.15f);
    }

    /// <summary>Light only the prop that belongs to the current loop beat.</summary>
    private void TickBeacons(bool crossing, bool shoulder, double age)
    {
        if (_prologueBeaconSet is not { } set || !GodotObject.IsInstanceValid(set)) return;
        if (shoulder && !_beaconShoulderActive)
            UiFoley.PlayWorld(this, ToGlobal(_shoulderBeaconSwitch), "sound_mood/tv_switch", -12f, 9f, .75f);

        _beaconShoulderActive = shoulder;
        var rise = Mathf.SmoothStep(0f, .72f, (float)age);
        var settle = !_accessibility.ReducedMotion && age < .24
            ? .7f + .3f * Mathf.Abs(Mathf.Sin((float)age * 22f)) : 1f;
        var power = rise * settle;
        if (_crossingBeaconLight is { } first)
        {
            first.Visible = crossing;
            first.LightEnergy = 2.35f * power;
        }
        if (_shoulderBeaconLight is { } second)
        {
            second.Visible = shoulder;
            second.LightEnergy = 2.15f * power;
        }
        var glow = Mathf.Lerp(.06f, 1.1f, power);
        if (_crossingBeaconLens is { } firstLens) firstLens.EmissionEnergyMultiplier = crossing ? glow : .06f;
        if (_shoulderBeaconLens is { } secondLens) secondLens.EmissionEnergyMultiplier = shoulder ? glow : .06f;
    }

    private void ResetBeacons()
    {
        _beaconShoulderActive = false;
        if (_crossingBeaconLight is { } first && GodotObject.IsInstanceValid(first)) first.Visible = false;
        if (_shoulderBeaconLight is { } second && GodotObject.IsInstanceValid(second)) second.Visible = false;
        if (_crossingBeaconLens is { } firstLens && GodotObject.IsInstanceValid(firstLens)) firstLens.EmissionEnergyMultiplier = .06f;
        if (_shoulderBeaconLens is { } secondLens && GodotObject.IsInstanceValid(secondLens)) secondLens.EmissionEnergyMultiplier = .06f;
    }
}
