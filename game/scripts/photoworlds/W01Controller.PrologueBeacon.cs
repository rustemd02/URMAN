using Godot;

namespace Urman.Godot;

/// <summary>Physical, scene-local light sources for the forest loop. The
/// light comes from objects that have fallen or been left on the trail.</summary>
public partial class W01Controller
{
    private Node3D? _prologueBeaconSet;
    private SpotLight3D? _crossingBeaconLight, _shoulderBeaconLight;
    private MeshInstance3D? _crossingBeaconBeam, _shoulderBeaconBeam;
    private MeshInstance3D? _crossingSnowBounce, _shoulderSnowBounce;
    private StandardMaterial3D? _crossingBeaconLens, _shoulderBeaconLens;
    private Vector3 _shoulderBeaconSwitch;
    private bool _beaconCrossingActive, _beaconShoulderActive;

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
        MeshInstance3D BeaconBeam(Node3D parent, string name, Vector3 from, Vector3 to, float width, Color tint)
        {
            var ray = to - from;
            var length = ray.Length();
            var material = new StandardMaterial3D
            {
                AlbedoColor = new Color(tint.R, tint.G, tint.B, .065f),
                EmissionEnabled = true, Emission = tint, EmissionEnergyMultiplier = .14f,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
            };
            var part = new MeshInstance3D
            {
                Name = name, Position = (from + to) * .5f,
                Mesh = new CylinderMesh { TopRadius = width, BottomRadius = .035f, Height = length, RadialSegments = 20, Rings = 1 },
                MaterialOverride = material, Visible = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            part.Basis = Basis.LookingAt(ray.Normalized(), Vector3.Up)
                * Basis.FromEuler(new Vector3(-Mathf.Pi / 2f, 0f, 0f));
            parent.AddChild(part);
            return part;
        }
        SpotLight3D LampLight(Node3D parent, string name, Vector3 origin, Vector3 target, Color tint, float energy)
        {
            var light = new SpotLight3D
            {
                Name = name, Position = origin, Visible = false, LightColor = tint,
                LightEnergy = energy, SpotRange = 12f, SpotAngle = 46f,
                SpotAngleAttenuation = .72f, SpotAttenuation = .55f,
                LightSpecular = .14f, ShadowEnabled = true, ShadowBias = .045f, ShadowBlur = 1.3f
            };
            light.Basis = Basis.LookingAt((target - origin).Normalized(), Vector3.Up);
            parent.AddChild(light);
            return light;
        }

        // First lamp: a battered electric hand lamp lies in the shoulder snow,
        // lens aimed across the route. The body and its bent wire guard touch down.
        var tangent = (PrologueRoutePoint(28f, 0f) - PrologueRoutePoint(26f, 0f)).Normalized();
        var across = Vector3.Up.Cross(tangent).Normalized();
        var crossingAt = PrologueRoutePoint(27f, -2.35f);
        crossingAt.Y = ForestGroundHeight(crossingAt.X, crossingAt.Z) + .055f;
        var crossingTarget = PrologueRoutePoint(27.5f, 1.1f, .06f);
        var crossingSource = crossingAt + Vector3.Up * .15f;
        var crossing = new Node3D { Name = "LanternInCrossingSnow" };
        set.AddChild(crossing);
        // The long body points down its own -Z axis toward the trail.
        var beamDir = (crossingTarget - crossingSource).Normalized();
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
        // Two parallel wire rails and a raised grip make its scale readable against snow.
        RuralPropGeometry.Tube(crossing, "BentGuardLeft", crossingAt + Vector3.Up * .21f + across * .065f,
            crossingAt + Vector3.Up * .20f + beamDir * .33f + across * .065f, .009f, brass, 8);
        RuralPropGeometry.Tube(crossing, "BentGuardRight", crossingAt + Vector3.Up * .21f - across * .065f,
            crossingAt + Vector3.Up * .20f + beamDir * .33f - across * .065f, .009f, brass, 8);
        RuralPropGeometry.Tube(crossing, "CarryGrip", crossingAt + Vector3.Up * .22f - across * .065f,
            crossingAt + Vector3.Up * .22f + across * .065f, .012f, wornIron, 8);
        // Five compressed pairs arrive at the lamp; the long narrow trough records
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
        _crossingBeaconLight = LampLight(crossing, "HandLampSpotlight", crossingSource, crossingTarget,
            new Color("ffd18a"), 2.35f);
        _crossingBeaconBeam = BeaconBeam(set, "HandLampVisibleBeam", crossingSource, crossingTarget, 1.35f, new Color("ffda9d"));
        var crossingPool = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, .76f, .39f, .18f), EmissionEnabled = true,
            Emission = new Color("ffd395"), EmissionEnergyMultiplier = .35f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        var bounceAt = crossingTarget;
        bounceAt.Y = ForestGroundHeight(bounceAt.X, bounceAt.Z) + .012f;
        _crossingSnowBounce = Ball(set, "WarmReflectionOnSnow", bounceAt, new Vector3(1.7f, .025f, 1.05f), crossingPool);
        _crossingSnowBounce.Visible = false;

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

        var shoulderSource = shoulderAt + Vector3.Up * 1.42f;
        var shoulderDir = (shoulderTarget - shoulderSource).Normalized();
        // The second body keeps the same model details; a low loop and bracket bolt it to the stake.
        var shoulderHousing = Cylinder(shoulder, "HandLampEnamelHousing", .105f, .43f,
            shoulderAt + Vector3.Up * 1.4f + shoulderDir * .12f, iron, 20);
        shoulderHousing.Basis = Basis.LookingAt(shoulderDir, Vector3.Up) * Basis.FromEuler(new Vector3(-Mathf.Pi / 2f, 0f, 0f));
        var shoulderNose = Cylinder(shoulder, "WornBrassRim", .113f, .045f,
            shoulderAt + Vector3.Up * 1.4f + shoulderDir * .34f, brass, 20);
        shoulderNose.Basis = shoulderHousing.Basis;
        var shoulderLensMaterial = (StandardMaterial3D)glass.Duplicate();
        _shoulderBeaconLens = shoulderLensMaterial;
        var shoulderLens = Ball(shoulder, "AmberGlassLens", shoulderAt + Vector3.Up * 1.4f + shoulderDir * .37f,
            new Vector3(.16f, .16f, .075f), shoulderLensMaterial);
        shoulderLens.Quaternion = Basis.LookingAt(shoulderDir, Vector3.Up).GetRotationQuaternion();
        RuralPropGeometry.Tube(shoulder, "StakeLampClamp", shoulderAt + Vector3.Up * 1.31f - shoulderAcross * .13f,
            shoulderAt + Vector3.Up * 1.31f + shoulderAcross * .13f, .018f, wornIron, 10);
        _shoulderBeaconSwitch = shoulderAt + Vector3.Up * 1.13f + shoulderAcross * .08f;
        _shoulderBeaconLight = LampLight(shoulder, "StakeLampSpotlight", shoulderSource, shoulderTarget,
            new Color("ffd18a"), 2.15f);
        _shoulderBeaconBeam = BeaconBeam(set, "StakeLampVisibleBeam", shoulderSource, shoulderTarget, 1.25f, new Color("ffda9d"));
        var shoulderPoolMaterial = (StandardMaterial3D)crossingPool.Duplicate();
        var shoulderPoolAt = shoulderTarget;
        shoulderPoolAt.Y = ForestGroundHeight(shoulderPoolAt.X, shoulderPoolAt.Z) + .012f;
        _shoulderSnowBounce = Ball(set, "StakeLampReflectionOnSnow", shoulderPoolAt,
            new Vector3(1.45f, .024f, .9f), shoulderPoolMaterial);
        _shoulderSnowBounce.Visible = false;
    }

    /// <summary>Light only the prop that belongs to the current loop beat.</summary>
    private void TickBeacons(bool crossing, bool shoulder, double age)
    {
        if (_prologueBeaconSet is not { } set || !GodotObject.IsInstanceValid(set)) return;
        if (shoulder && !_beaconShoulderActive)
            UiFoley.PlayWorld(this, ToGlobal(_shoulderBeaconSwitch), "ui_click", -7f, 5f, .9f);

        _beaconCrossingActive = crossing;
        _beaconShoulderActive = shoulder;
        if (_crossingBeaconLight is { } first)
        {
            first.Visible = crossing;
            first.LightEnergy = 2.35f * (1f + .035f * Mathf.Sin((float)age * 2.3f));
        }
        if (_shoulderBeaconLight is { } second)
        {
            second.Visible = shoulder;
            second.LightEnergy = 2.15f * (1f + .035f * Mathf.Sin((float)age * 1.9f + 1.2f));
        }
        if (_crossingBeaconBeam is { } beam) beam.Visible = crossing;
        if (_shoulderBeaconBeam is { } shoulderBeam) shoulderBeam.Visible = shoulder;
        if (_crossingSnowBounce is { } pool) pool.Visible = crossing;
        if (_shoulderSnowBounce is { } shoulderPool) shoulderPool.Visible = shoulder;
        if (_crossingBeaconLens is { } firstLens) firstLens.EmissionEnergyMultiplier = crossing ? 1.1f : .06f;
        if (_shoulderBeaconLens is { } secondLens) secondLens.EmissionEnergyMultiplier = shoulder ? 1.1f : .06f;
    }

    private void ResetBeacons()
    {
        _beaconCrossingActive = false;
        _beaconShoulderActive = false;
        if (_crossingBeaconLight is { } first && GodotObject.IsInstanceValid(first)) first.Visible = false;
        if (_shoulderBeaconLight is { } second && GodotObject.IsInstanceValid(second)) second.Visible = false;
        if (_crossingBeaconBeam is { } beam && GodotObject.IsInstanceValid(beam)) beam.Visible = false;
        if (_shoulderBeaconBeam is { } shoulderBeam && GodotObject.IsInstanceValid(shoulderBeam)) shoulderBeam.Visible = false;
        if (_crossingSnowBounce is { } pool && GodotObject.IsInstanceValid(pool)) pool.Visible = false;
        if (_shoulderSnowBounce is { } shoulderPool && GodotObject.IsInstanceValid(shoulderPool)) shoulderPool.Visible = false;
        if (_crossingBeaconLens is { } firstLens && GodotObject.IsInstanceValid(firstLens)) firstLens.EmissionEnergyMultiplier = .06f;
        if (_shoulderBeaconLens is { } secondLens && GodotObject.IsInstanceValid(secondLens)) secondLens.EmissionEnergyMultiplier = .06f;
    }
}
