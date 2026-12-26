using Godot;

namespace Urman.Godot;

/// <summary>Physical, scene-local light sources for the forest loop. The
/// light comes from objects that have fallen or been left on the trail.</summary>
public partial class W01Controller
{
    private Node3D? _prologueBeaconSet;
    private SpotLight3D? _crossingBeaconLight;
    private Node3D? _crossingLamp;
    private Vector3 _lampPivot, _lampRest;
    private OmniLight3D? _phoneSnowBounce;
    private StandardMaterial3D? _crossingBeaconLens, _lostPhoneDisplay;
    private Label3D? _lostCaller;
    private double _lostPhoneReadAt = -1;
    private Camera3D? _keypadView, _keypadReturn;
    private Transform3D _keypadViewStart;
    private string HutRadioCaption => _accessibility.Subtitles
        ? _accessibility.AudioDescriptions ? "[Радио в сторожке] «Айдар…»" : "Из сторожки — «Айдар…»"
        : _accessibility.AudioDescriptions ? "[Из сторожки сквозь треск радио зовут Айдара]" : string.Empty;
    private static Vector3 LostPhonePoint => PrologueRoutePoint(28.7f, -.7f, .022f);

    private void BuildBeacons(Node3D owner)
    {
        if (_prologueBeaconSet is { } existing && GodotObject.IsInstanceValid(existing)) return;
        var set = _prologueBeaconSet = new Node3D { Name = "ProloguePhysicalBeacons" };
        set.SetMeta("presentationOnly", true);
        owner.AddChild(set);

        var iron = PainterlyMaterialLibrary.ForColor("303438", "metal");
        var wornIron = PainterlyMaterialLibrary.ForColor("625f52", "metal");
        var brass = PainterlyMaterialLibrary.ForColor("9b7745", "metal");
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
                LightEnergy = energy, SpotRange = 8.5f, SpotAngle = 24f,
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
        var crossingTarget = LostPhonePoint;
        var crossing = _crossingLamp = new Node3D { Name = "LanternInCrossingSnow" };
        set.AddChild(crossing);
        // The long body points down its own -Z axis toward the trail.
        var crossingLensAt = crossingAt + Vector3.Up * .11f;
        var beamDir = (crossingTarget - crossingLensAt).Normalized();
        var lampBasis = Basis.LookingAt(beamDir, Vector3.Up) * Basis.FromEuler(new Vector3(-Mathf.Pi / 2f, 0f, 0f));
        // Settle the metal against a compressed lip instead of balancing it
        // above the terrain displaced by the snow shader.
        var drift = Ball(set,"PowderAgainstCase",crossingAt + beamDir*.075f - Vector3.Up*.042f,
            new(.45f,.215f,.78f),snow);
        drift.Quaternion = Basis.LookingAt(beamDir,Vector3.Up).GetRotationQuaternion();
        var contact = Ball(set,"CaseImprint",crossingAt + beamDir*.09f + Vector3.Up*.029f,
            new(.245f,.082f,.54f),print);
        contact.Quaternion = drift.Quaternion;
        var housing = Cylinder(crossing, "HandLampEnamelHousing", .105f, .43f, crossingAt + beamDir * .12f + Vector3.Up * .11f, iron, 20);
        housing.Basis = lampBasis;
        var nose = Cylinder(crossing, "WornBrassRim", .113f, .045f, crossingAt + beamDir * .34f + Vector3.Up * .11f, brass, 20);
        nose.Basis = lampBasis;
        var rear = Cylinder(crossing, "BatteryCap", .11f, .035f, crossingAt - beamDir * .095f + Vector3.Up * .11f, wornIron, 20);
        rear.Basis = lampBasis;
        _lampPivot = rear.Position;
        _lampRest = beamDir;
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
        // A shorter stride and a planted pair where the walker set the lamp down.
        var prints = new Node3D { Name = "PairedPressedFootprints" };
        set.AddChild(prints);
        var soles = new List<Transform3D>();
        foreach (var (back, side, yaw) in new[] {
            (2.76f, .12f, .13f), (2.17f, -.10f, -.07f), (1.62f, .13f, .08f),
            (1.10f, -.09f, -.12f), (.62f, .16f, .21f), (.48f, -.14f, -.28f) })
            soles.Add(BootPose(crossingAt - tangent * back + across * side,
                tangent.Rotated(Vector3.Up, yaw), 1f));
        AddBootPrints(prints, soles, false);
        // Keep shadow-casting emitters beyond the convex lens and the brass rim.
        var crossingSource = lens.Position + beamDir * .065f;
        _crossingBeaconLight = LampLight(crossing, "HandLampSpotlight", crossingSource, crossingTarget,
            new Color("ffd18a"), 2.35f);
        // Face up, with the keypad nearest the porch. The top rests on a little
        // bank of snow, so the LCD is tilted towards a walker following the call.
        var towardsHut = (HutTrailPoint(1f) - crossingTarget).Slide(Vector3.Up).Normalized();
        var phone = new Node3D
        {
            Name = "LostKeypadPhone", Position = crossingTarget,
            Basis = Basis.LookingAt(-towardsHut, Vector3.Up) * new Basis(Vector3.Right, .185f)
        };
        set.AddChild(phone);
        Ball(phone, "SnowUnderEarpiece", new(0,-.021f,-.049f), new(.068f,.032f,.082f), snow);
        var shell = new StandardMaterial3D { AlbedoColor = new("172332"), Roughness = .58f };
        var bezel = new StandardMaterial3D { AlbedoColor = new("adb4af"), Roughness = .45f, Metallic = .33f };
        var rubber = new StandardMaterial3D { AlbedoColor = new("394558"), Roughness = .87f };
        Board(phone, "BatteryCover", new(.071f,.023f,.156f), Vector3.Zero, shell);
        Board(phone, "AluminiumTrim", new(.069f,.006f,.152f), new(0,.01f,0), bezel);
        Board(phone, "Faceplate", new(.067f,.007f,.15f), new(0,.013f,0), shell);
        Board(phone, "Earpiece", new(.022f,.002f,.003f), new(0,.017f,-.065f), rubber);
        var display = _lostPhoneDisplay = new StandardMaterial3D
        {
            AlbedoColor = new("192d2c"), EmissionEnabled = true, Emission = new("bcf3c7"),
            EmissionEnergyMultiplier = 0f, Roughness = .41f, MetallicSpecular = .06f
        };
        Board(phone, "MonochromeLCD", new(.057f,.002f,.046f), new(0,.017f,-.034f), display);
        _lostCaller = new Label3D
        {
            Name = "IncomingCaller", Text = "Айдар", Font = UrmanUiTheme.BodyBoldFont,
            FontSize = 64, PixelSize = .00026f, OutlineSize = 0, Modulate = new Color("112529"),
            Position = new(0,.0186f,-.034f), RotationDegrees = new(-90f,0,0),
            Visible = false, DoubleSided = false
        };
        phone.AddChild(_lostCaller);
        Board(phone, "Answer", new(.017f,.004f,.01f), new(-.021f,.017f,0),
            new StandardMaterial3D { AlbedoColor = new("387f56") });
        Board(phone, "HangUp", new(.017f,.004f,.01f), new(.021f,.017f,0),
            new StandardMaterial3D { AlbedoColor = new("be534a") });
        Board(phone, "Rocker", new(.019f,.0045f,.014f), new(0,.017f,0), bezel);
        for (var row = 0; row < 4; row++)
        for (var col = -1; col <= 1; col++)
        {
            var keyAt = new Vector3(col * .0205f, .017f, .016f + row * .014f);
            Board(phone, "RubberKey", new(.017f,.0045f,.011f), keyAt, rubber);
            // Small markings only need to draw during a close inspection.
            phone.AddChild(new Label3D
            {
                Text = "123456789*0#"[row * 3 + col + 1].ToString(), Font = UrmanUiTheme.BodyBoldFont,
                FontSize = 32, PixelSize = .00026f, OutlineSize = 0, Modulate = new Color("e0e5df"),
                Position = keyAt + Vector3.Up * .0026f, RotationDegrees = new(-90f, 0, 0),
                VisibilityRangeEnd = .6f, DoubleSided = false
            });
        }

        // Only real geometry catches the reflected light. No billboard or glow disc.
        _phoneSnowBounce = new OmniLight3D
        {
            Name = "LCDReflection", Visible = false, Position = new(0,.065f,-.034f),
            LightColor = new Color("98efcc"), LightSpecular = .02f, OmniRange = .82f,
            OmniAttenuation = 1.05f, ShadowEnabled = false
        };
        phone.AddChild(_phoneSnowBounce);
        // Only offer the keypad once the call on Aidar's own phone is over.
        // The small lit screen can be inspected without interrupting the walk.
        var read = new InteractionTarget
        {
            Name = "ReadKeypad", InteractionId = "urman.fullgame:local/read-keypad",
            Prompt = "Рассмотреть телефон", ShowPromptInPrologue = true,
            CollisionLayer = 4, CollisionMask = 0, PresentationRepeatAvailable = () => true,
            PresentationGate = () => _nightmareMoodApplied && !_nightmareClimax && _loop == Loop.Receiver
                && !PhoneVisible && _keypadView is null && phone.IsVisibleInTree(),
            PresentationRepeat = () =>
            {
                if (_prologueHudOwner is not { } player) return;
                _lostPhoneReadAt = _nightmareElapsed;
                if (GetViewport().GetCamera3D() is { } eyes && eyes == player.GetNodeOrNull<Camera3D>("Head/Camera3D"))
                {
                    _keypadReturn = eyes;
                    _keypadViewStart = eyes.GlobalTransform;
                    _keypadView = new Camera3D
                    {
                        Name = "ReadLostPhoneScreen", Near = .02f, Fov = 53,
                        Position = new(-.028f, .242f, .083f), RotationDegrees = new(-70f, -19f, 0)
                    };
                    phone.AddChild(_keypadView);
                    _keypadView.MakeCurrent();
                }
                // The handset can already be lowered while the call from
                // the hut is still audible. Keep both lines on the same HUD.
                var call = HutRadioCaption;
                var thought = _accessibility.AudioDescriptions || _keypadView is null
                    ? "На телефоне бабая — «Айдар»." : "Бабаев телефон…";
                var reading = call.Length != 0 && player.CurrentRemark.StartsWith(call, StringComparison.Ordinal)
                    ? $"{call}\n{thought}" : thought;
                player.ShowRemark(string.Empty, reading);
            }
        };
        phone.AddChild(read);
        read.AddChild(new CollisionShape3D
        {
            // The prologue hides the reticle. Give the same margin from
            // either end of the handset, even on the sloping snow.
            Position = new(0, .12f, 0), Shape = new SphereShape3D { Radius = .44f }
        });
    }

    // The answering beam starts on the boards in front of the player.
    // It recedes with the fresh prints. Pivot the casing, lens and spot together
    // about the battery cap, leaving the dent and loose snow where they were.
    private void FollowTracksWithLamp(float age, float rise)
    {
        if (_crossingLamp is not { } lamp || _crossingBeaconLight is not { } light) return;
        float distance = HutTrailPoint(1f).Slide(Vector3.Up).DistanceTo(LostPhonePoint.Slide(Vector3.Up));
        float walk = Mathf.Clamp((age - .52f) * (.87f / .25f) / distance, 0, 1);
        var aim = HutTrailPoint(1f).Lerp(LostPhonePoint, walk);
        aim.Y = ForestGroundHeight(aim.X, aim.Z) + .022f
            + 1.25f * (1f - Mathf.SmoothStep(.45f, 1.48f, age));
        float rest = _accessibility.ReducedMotion ? 1 : Mathf.SmoothStep(.78f, 1f, walk);
        var toward = _lampPivot.DirectionTo(aim);
        var rotation = new Basis(new Quaternion(_lampRest, toward).Slerp(Quaternion.Identity, rest));
        lamp.Transform = new Transform3D(rotation, _lampPivot - rotation * _lampPivot);
        float far = _accessibility.ReducedMotion ? 0 : 1f - Mathf.SmoothStep(0f, .85f, walk);
        light.SpotAngle = Mathf.Lerp(19f, 9f, far);
        light.SpotRange = Mathf.Lerp(7f, distance + 10f, far);
        light.LightEnergy = Mathf.Lerp(4.2f, 12f, far) * rise;
    }

    private void TickBeacons(bool crossing, double age)
    {
        if (_prologueBeaconSet is not { } set || !GodotObject.IsInstanceValid(set)) return;
        var rise = crossing ? Mathf.SmoothStep(0f, .72f, (float)age) : 0f;
        var afterglow = _loop == Loop.Receiver ? 1f-Mathf.SmoothStep(9f,12f,(float)age) : 0f;
        if (_loop == Loop.Receiver && _lostPhoneReadAt >= 0)
            afterglow = Mathf.Max(afterglow, 1f - Mathf.SmoothStep(4f, 5f, (float)(_nightmareElapsed - _lostPhoneReadAt)));
        var display = Mathf.Max(rise, afterglow);
        float beat = (float)age % RingPeriod;
        var pulse = _accessibility.ReducedMotion ? .7f : (1-Mathf.SmoothStep(1.5f,2.1f,beat))
            * (.68f+.32f*Mathf.Cos(beat*Mathf.Tau/.58f));
        if (_crossingBeaconLight is { } lamp)
        {
            lamp.Visible = crossing;
            if (crossing) FollowTracksWithLamp((float)age, rise);
            else if (_crossingLamp is { } body) body.Transform = Transform3D.Identity;
        }
        if (_crossingBeaconLens is { } glass) glass.EmissionEnergyMultiplier = .06f + 1.46f*rise;
        // The pulsing pool guides the approach. At reading distance it
        // swamps the LCD and the snow, so use the steady backlight.
        bool inspecting = _keypadView is not null;
        if (_lostPhoneDisplay is { } lcd)
            lcd.EmissionEnergyMultiplier = inspecting ? .51f : display * (1.22f + .89f * pulse);
        if (_lostCaller is { } caller) caller.Visible = display > .25f;
        if (_phoneSnowBounce is { } bounce)
        {
            bounce.Visible = display > 0;
            bounce.LightEnergy = inspecting ? .009f : display * (.064f + .17f * pulse);
        }
    }

    private void UpdateKeypadView()
    {
        if (_keypadView is not { } view) return;
        // A step or a turn is enough to put the phone back out of focus.
        // Never hold the player, move the scene prop or take over a new camera.
        if (_loop != Loop.Receiver || _nightmareElapsed - _lostPhoneReadAt >= 3.25
            || !IsInstanceValid(view) || !view.Current
            || _keypadReturn is not { } eyes || !IsInstanceValid(eyes) || !eyes.IsInsideTree()
            || eyes.GlobalPosition.DistanceSquaredTo(_keypadViewStart.Origin) > .16f * .16f
            || eyes.GlobalBasis.Z.Dot(_keypadViewStart.Basis.Z) < .99f)
            EndKeypadView();
    }

    private void EndKeypadView()
    {
        if (_keypadView is { } view && IsInstanceValid(view))
        {
            if (view.IsInsideTree() && view.Current && _keypadReturn is { } eyes
                && IsInstanceValid(eyes) && eyes.IsInsideTree()) eyes.MakeCurrent();
            view.QueueFree();
        }
        _keypadReturn = _keypadView = null;
    }

    private void ResetBeacons()
    {
        EndKeypadView();
        _lostPhoneReadAt = -1;
        TickBeacons(false, 8);
    }
}
