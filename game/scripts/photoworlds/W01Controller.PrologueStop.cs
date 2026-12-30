using System;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    // ---- Staging, in metres along (u) and across (v) the first stretch of the trail -----------
    private const float StopRoadNear = 2.4f;
    private const float StopRoadFar = 8.4f;
    private const float StopLeaveAt = 8.9f;       // past the far edge of the road: the rule is broken
    private const float StopLampEnergy = 1.8f;
    private const float StopLampFillEnergy = .32f;
    private const float StopShelterFillEnergy = .28f;
    private const float StopRoadReach = 62f;      // how far the road is drawn each way

    internal const string PrologueMittenKey = "prologue/blue-mitten";

    private Node3D? _stop;
    private SpotLight3D? _stopLamp;
    private OmniLight3D? _stopLampFill, _stopShelterFill;
    private StandardMaterial3D? _stopBulb;
    private bool _stopLeft, _walkLearned;
    // Keep each hint tied to what the player can already see or hear. Changing
    // the key resets disclosure even when two beats share the same quest.
    internal RuntimeBridge.PhotoWorldHintProjection StopJournalHint(bool branchMoved)
    {
        if (_coach is not null)
            return new("prologue-coach", "Кто встретит меня в деревне?",
                "В телефоне осталась переписка с бабаем.",
                "Дождитесь остановки.");
        if (branchMoved)
            return new("prologue-exit", "Кто звал меня по имени?",
                "В сторожке никого. От порога в лес тянутся свежие следы.",
                "Идите по следам до поляны.");
        return _loop switch
        {
            Loop.Crossing when _phoneReachedAt >= 0 => new("prologue-call", "Как он дозвонился?",
                "Сети нет, а на экране имя бабая.",
                "Прислушайтесь к голосу."),
            Loop.Crossing => new("prologue-phone", "Теперь звонит между сторожкой и дорогой.",
                "От порога тянется новая цепочка следов. В снегу что-то светится.",
                "Идите по следам к телефону в снегу."),
            Loop.Receiver or Loop.Echo when _echoBeat < 2 => new("prologue-radio", "Кто открыл дверь?",
                "Из сторожки доносится голос. Внутри горит шкала приёмника.",
                "Подойдите к приёмнику на столе."),
            Loop.Echo => new("prologue-echo", "Кто там, у меня за спиной?",
                "Свет падает со стороны порога.",
                "Обернитесь к двери."),
            Loop.Escape => new("prologue-branch", "Куда он пошёл?",
                "Свежие следы огибают угол со стороны окна.",
                "Выйдите и сверните налево по следам."),
            _ => new("prologue-hut", "Где бабай обещал меня встретить?",
                "От скамейки через дорогу идут следы. Между деревьями видно окно.",
                "Идите по следам к сторожке.")
        };
    }

    private static (Vector2 Along, Vector2 Across) PrologueStopAxes()
    {
        var nodes = PrologueTrailNodes;
        var along = new Vector2(nodes[1].X - nodes[0].X, nodes[1].Z - nodes[0].Z).Normalized();
        return (along, new Vector2(-along.Y, along.X));
    }

    internal bool OnPrologueStopRoad(Vector3 worldFeet)
    {
        if (_stop is not { } stop || !GodotObject.IsInstanceValid(stop) || !stop.IsVisibleInTree()
            || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.IsW01PresentationDeferred || bridge.ActiveSceneId != PrologueSceneId
            || _forestWorldGuardSessionIdentity is not { } session || !ReferenceEquals(session, bridge.SessionIdentity))
            return false;

        var (along, across) = PrologueStopAxes();
        var offset = ToLocal(worldFeet) - PrologueTrailNodes[0];
        var point = new Vector2(offset.X, offset.Z);
        var v = point.Dot(across);
        var u = point.Dot(along) - PrologueRoadBend(v);
        return Mathf.Abs(v) <= StopRoadReach && u is >= StopRoadNear and <= StopRoadFar;
    }

    /// <summary>A point of the stop set in controller-local space, on the ground plus a lift.</summary>
    private static Vector3 StopPoint(float u, float v, float lift = 0f)
    {
        var (along, across) = PrologueStopAxes();
        var origin = new Vector2(PrologueTrailNodes[0].X, PrologueTrailNodes[0].Z);
        var point = origin + along * u + across * v;
        return new Vector3(point.X, ForestGroundHeight(point.X, point.Y) + lift, point.Y);
    }

    /// <summary>Where the forest must keep clear: the stop, its light and the road through the trees.</summary>
    private static bool InsidePrologueStopClearing(Vector2 point)
    {
        var (along, across) = PrologueStopAxes();
        var offset = point - new Vector2(PrologueTrailNodes[0].X, PrologueTrailNodes[0].Z);
        var u = offset.Dot(along);
        var v = offset.Dot(across);
        if (u > StopRoadNear - 2.2f && u < StopRoadFar + 1.6f && Mathf.Abs(v) < StopRoadReach + 30f) return true;   // the road
        if (u > -4f && u < -.5f && v > -8.2f && v < -5f) return true; // clearance around the opening camera
        return u > -7.5f && u <= StopRoadNear && Mathf.Abs(v) < 7f;                                   // the stop
    }

    // ---- Build ---------------------------------------------------------------------------------

    private void BuildPrologueStop(Node3D owner)
    {
        var stop = new Node3D { Name = "PrologueBusStop" };
        stop.SetMeta("presentationOnly", true);
        owner.AddChild(stop);
        _stop = stop;
        var (along, across) = PrologueStopAxes();
        var along3 = new Vector3(along.X, 0f, along.Y);
        var across3 = new Vector3(across.X, 0f, across.Y);

        // The road: packed snow with two ruts, running off into the dark both ways.
        using (var surface = new SurfaceTool())
        {
            ShaderMaterial RoadSnow(string tint, string family)
            {
                // Keep this lamp's matte snow response local; the shared daytime
                // family and its winded-snow normal maps stay unchanged.
                var material = (ShaderMaterial)PainterlyMaterialLibrary.ForColor(tint, family).Duplicate();
                material.SetShaderParameter("snow_texture_contrast", .16f);
                material.SetShaderParameter("snow_sparkle", 0f);
                material.SetShaderParameter("snow_roughness_range", new Vector2(.88f, .97f));
                material.SetShaderParameter("roughness_value", .94f);
                material.SetShaderParameter("specular_value", 0f);
                material.SetShaderParameter("road_glaze", false);
                material.SetShaderParameter("snow_relief_scale", .3f);
                return material;
            }
            surface.Begin(Mesh.PrimitiveType.Triangles);
            void Strip(float from, float to, float lift, bool wheelTrack)
            {
                var rows = Mathf.Max(1, Mathf.CeilToInt((to - from) / 1f));
                Vector3 RoadPoint(float u, float v)
                {
                    // Both wheel tracks follow the same steering line.
                    if (wheelTrack) u += .13f * Mathf.Sin(v * .16f) + .045f * Mathf.Sin(v * .63f);
                    return StopPoint(u, v, lift);
                }
                for (var row = 0; row < rows; row++)
                for (var v = -StopRoadReach; v < StopRoadReach; v += 1.25f)
                {
                    var u0 = Mathf.Lerp(from, to, (float)row / rows); var u1 = Mathf.Lerp(from, to, (row + 1f) / rows);
                    var a = RoadPoint(u0, v); var b = RoadPoint(u1, v);
                    var c = RoadPoint(u1, v + 1.25f); var d = RoadPoint(u0, v + 1.25f);
                    foreach (var point in new[] { a, b, c, a, c, d })
                    {
                        const float sample = .25f;
                        var dx = ForestGroundHeight(point.X + sample, point.Z) - ForestGroundHeight(point.X - sample, point.Z);
                        var dz = ForestGroundHeight(point.X, point.Z + sample) - ForestGroundHeight(point.X, point.Z - sample);
                        surface.SetNormal(new Vector3(-dx, 2f * sample, -dz).Normalized());
                        surface.SetUV(new Vector2(point.X, point.Z) * .3f);
                        surface.AddVertex(point);
                    }
                }
            }
            surface.SetMaterial(RoadSnow("b8bbbc", "snow_road"));
            // The shared trample field may lower this ribbon by 5 cm. Keep a
            // positive gap above the undeformed imported ground even then.
            Strip(StopRoadNear, StopRoadFar, .08f, false);
            var roadMesh = surface.Commit();
            surface.Clear();
            surface.Begin(Mesh.PrimitiveType.Triangles);
            surface.SetMaterial(RoadSnow("a3a9ad", "snow_trampled"));
            Strip(StopRoadNear + 1.42f, StopRoadNear + 1.78f, .092f, true);
            Strip(StopRoadFar - 1.78f, StopRoadFar - 1.42f, .092f, true);
            surface.Commit(roadMesh);
            stop.AddChild(new MeshInstance3D
            {
                Name = "Road", Mesh = roadMesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        BuildPrologueRoadReturn(stop);

        // The shelter sits beside the road, leaving the first view open to the far side.
        var shelter = new Node3D { Name = "Shelter", Position = StopPoint(-1.9f, -3.5f) };
        shelter.Basis = Basis.LookingAt(-along3, Vector3.Up); // local +Z looks across the road at the forest
        stop.AddChild(shelter);
        var concrete = PainterlyMaterialLibrary.ForColor("7f8a8c", "plaster");
        var paint = PainterlyMaterialLibrary.ForColor("5f8088", "plaster");
        var snowMaterial = PainterlyMaterialLibrary.ForColor("e8edf2", "snow_roof");
        var shelterBody = new StaticBody3D { Name = "ShelterBody", CollisionLayer = 1, CollisionMask = 0 };
        shelter.AddChild(shelterBody);
        MeshInstance3D Piece(Node3D parent, string name, Vector3 size, Vector3 at, Material material, bool solid = false)
        {
            var piece = new MeshInstance3D { Name = name, Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = material };
            parent.AddChild(piece);
            if (solid) shelterBody.AddChild(new CollisionShape3D
            {
                Name = name + "Contact", Position = at, Shape = new BoxShape3D { Size = size }
            });
            return piece;
        }
        Piece(shelter, "BackWall", new(3.5f, 2.35f, .14f), new(0f, 1.17f, -.55f), paint, solid: true);
        Piece(shelter, "BackWallBand", new(3.52f, .5f, .15f), new(0f, .25f, -.55f), concrete);
        Piece(shelter, "Side-1.68", new(.14f, 2.35f, 1.6f), new(-1.68f, 1.17f, -.2f), paint, solid: true);
        Superorganism.Paint(shelter, new(-1.604f, 1.5f, .06f), 90, 4, .94f, "ЭТО\nСУПЕРОРГАНИЗМ");
        Superorganism.Note(shelter, new(1.25f, 1.24f, -.477f), new(0, 0, -5), .53f,
            "Не садись в последний.\nОн уже в первом.", "Я сел один.\nБилетов пробили два.");
        // The shelter is open towards the road.
        Piece(shelter, "Side1.68", new(.14f, 2.35f, 1.15f), new(1.68f, 1.17f, -.55f), paint, solid: true);
        Piece(shelter, "Roof", new(4.0f, .12f, 2.3f), new(0f, 2.41f, -.05f), concrete, solid: true);
        if (VillageSeason.Winter)
        {
            Act1ConnectedWorld.AddSettledPowder(shelter, "RoofSnow", new(0, 2.47f, -.05f), new(4.14f, .27f, 2.43f), .45f);
            Act1ConnectedWorld.AddSettledPowder(shelter, "BenchDrift", new(.18f, 0, -.355f), new(3.16f, .22f, .58f), 2.3f);
            // Meltwater runs off in two places, leaving the middle of the shadow clear.
            (float x, float length)[] drips = [(-1.73f,.12f), (-1.68f,.24f), (-1.61f,.07f), (-1.47f,.15f),
                (-1.43f,.09f), (.98f,.10f), (1.13f,.19f), (1.19f,.32f), (1.23f,.16f), (1.34f,.09f)];
            var ice = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = drips.Length,
                Mesh = new CylinderMesh { TopRadius = .022f, BottomRadius = .002f, Height = 1, RadialSegments = 6, Rings = 0,
                    Material = new StandardMaterial3D { AlbedoColor = new("a1c9de"), Roughness = .18f } }
            };
            for (int i = 0; i < drips.Length; i++)
            {
                var (x, length) = drips[i];
                ice.SetInstanceTransform(i, new(Basis.Identity.Scaled(new(1, length, 1)), new(x, 2.49f - length * .5f, 1.106f)));
            }
            shelter.AddChild(new MultiMeshInstance3D { Name = "EaveIcicles", Multimesh = ice,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        RuralPropModels.SlattedBench(shelter, "Bench", Vector3.Zero, 0, 2.5f, .49f, .40f);
        shelterBody.AddChild(new CollisionShape3D
        {
            Name = "BenchSeatContact", Position = new(0, .46f, 0),
            Shape = new BoxShape3D { Size = new(2.5f, .06f, .4f) }
        });
        if (VillageSeason.Winter) BuildBenchSnow(shelter, snowMaterial);
        _stopShelterFill = new OmniLight3D
        {
            Name = "ShelterBounce", Position = new Vector3(0f, 1.5f, .35f), LightColor = new Color(1f, .9f, .75f),
            LightEnergy = StopShelterFillEnergy, OmniRange = 3.2f, ShadowEnabled = false, LightSpecular = 0f
        };
        shelter.AddChild(_stopShelterFill);
        // The stop sign: a plate with the letter every such stop carries.
        var signAt = StopPoint(1.2f, 2.9f);
        var pole = new MeshInstance3D
        {
            Name = "SignPole", Mesh = new CylinderMesh { TopRadius = .03f, BottomRadius = .03f, Height = 2.7f, RadialSegments = 8 },
            Position = signAt + Vector3.Up * 1.35f, MaterialOverride = PainterlyMaterialLibrary.ForColor("6c7375", "metal")
        };
        stop.AddChild(pole);
        var plate = new Node3D { Name = "SignPlate", Position = signAt + Vector3.Up * 2.45f };
        plate.Basis = Basis.LookingAt(-across3, Vector3.Up);
        stop.AddChild(plate);
        Piece(plate, "Plate", new(.5f, .42f, .02f), Vector3.Zero, PainterlyMaterialLibrary.ForColor("c9a53a", "metal"));
        plate.AddChild(new Label3D
        {
            Text = "А", Position = new Vector3(0f, 0f, .012f), FontSize = 96, PixelSize = .0032f,
            Modulate = new Color(.08f, .08f, .08f), OutlineSize = 0, Shaded = true
        });

        // The only lamp for kilometres.
        var lampFoot = StopPoint(-.4f, -1.56f);
        var lampPole = new MeshInstance3D
        {
            Name = "LampPole", Mesh = new CylinderMesh { TopRadius = .05f, BottomRadius = .075f, Height = 5.6f, RadialSegments = 10 },
            Position = lampFoot + Vector3.Up * 2.8f, MaterialOverride = PainterlyMaterialLibrary.ForColor("5f6668", "metal")
        };
        stop.AddChild(lampPole);
        var poleBody = new StaticBody3D { Name = "StopPoleContacts", CollisionLayer = 1, CollisionMask = 0 };
        stop.AddChild(poleBody);
        foreach (var post in new[] { pole, lampPole })
        {
            var cylinder = (CylinderMesh)post.Mesh;
            poleBody.AddChild(new CollisionShape3D
            {
                Name = $"{post.Name}Contact", Position = post.Position,
                Shape = new CylinderShape3D { Radius = cylinder.BottomRadius, Height = cylinder.Height }
            });
        }
        var head = lampFoot + Vector3.Up * 5.55f - across3 * .68f + along3 * .5f;
        var arm = new MeshInstance3D
        {
            Name = "LampArm", Mesh = new BoxMesh { Size = new Vector3(.06f, .06f, .9f) },
            MaterialOverride = PainterlyMaterialLibrary.ForColor("5f6668", "metal")
        };
        stop.AddChild(arm);
        arm.Position = (lampFoot + Vector3.Up * 5.55f + head) * .5f;
        arm.Basis = Basis.LookingAt((head - (lampFoot + Vector3.Up * 5.55f)).Normalized(), Vector3.Up);
        _stopBulb = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, .9f, .72f), EmissionEnabled = true,
            Emission = new Color(1f, .82f, .57f), EmissionEnergyMultiplier = 2f
        };
        stop.AddChild(new MeshInstance3D
        {
            Name = "LampBulb", Mesh = new SphereMesh { Radius = .1f, Height = .14f, RadialSegments = 10, Rings = 5 },
            Position = head - Vector3.Up * .06f, MaterialOverride = _stopBulb,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        _stopLamp = new SpotLight3D
        {
            Name = "StopLamp", Position = head - Vector3.Up * .12f, RotationDegrees = new Vector3(-90f, 0f, 0f),
            LightColor = new Color(1f, .87f, .67f), LightEnergy = StopLampEnergy,
            SpotRange = 13f, SpotAngle = 58f, SpotAngleAttenuation = 1.6f, SpotAttenuation = 1f,
            ShadowEnabled = true, ShadowBias = .06f, ShadowBlur = 1.6f, ShadowOpacity = .65f, LightSpecular = .03f,
            DistanceFadeEnabled = true, DistanceFadeBegin = 70f, DistanceFadeShadow = 36f, DistanceFadeLength = 14f
        };
        stop.AddChild(_stopLamp);
        _stopLampFill = new OmniLight3D
        {
            Name = "StopLampFill", Position = head - Vector3.Up * .5f, LightColor = new Color(1f, .9f, .75f),
            LightEnergy = StopLampFillEnergy, OmniRange = 9f, ShadowEnabled = false, LightSpecular = .09f
        };
        stop.AddChild(_stopLampFill);
        // Snow turning in the cone of the lamp.
        var flakes = new CpuParticles3D
        {
            Name = "LampSnow", Emitting = VillageSeason.Winter, Amount = 260, Lifetime = 4.4f, Preprocess = 4f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(4.2f, .3f, 4.2f),
            Direction = Vector3.Down, Spread = 18f, InitialVelocityMin = .5f, InitialVelocityMax = 1.1f,
            Gravity = new Vector3(.25f, -.7f, .1f), ScaleAmountMin = .6f, ScaleAmountMax = 1.5f,
            Position = head - Vector3.Up * .3f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new QuadMesh
            {
                Size = new Vector2(.05f, .05f),
                Material = new StandardMaterial3D
                {
                    AlbedoColor = new Color(.95f, .96f, 1f), AlbedoTexture = SoftDot(),
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, Roughness = 1f
                }
            }
        };
        stop.AddChild(flakes);

    }

    private static void BuildBenchSnow(Node3D shelter, Material snow)
    {
        // The slats crown at .49 m. Feather the drift into the wood and
        // leave the armrest foot (x 1.01, z .09) on the exposed front slat.
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        static Vector3 Point(int i, int j)
        {
            var x = .24f + i * .06f;
            var t = j / 6f;
            var front = .12f + .035f * Mathf.Sin(19f * x) - .12f * Mathf.SmoothStep(.78f, .96f, x);
            var z = Mathf.Lerp(-.185f, front, t);
            var bank = Mathf.SmoothStep(.24f, .82f, x) * (1f - Mathf.SmoothStep(1.05f, 1.2f, x));
            var ridge = Mathf.Sin(Mathf.Pi * t) * (1.3f - t);
            return new(x, .487f + .042f * bank * ridge, z);
        }
        void Vertex(Vector3 point)
        {
            surface.SetUV(new Vector2(point.X, point.Z));
            surface.AddVertex(point);
        }
        for (var i = 0; i < 16; i++)
        for (var j = 0; j < 6; j++)
        {
            var a = Point(i, j); var b = Point(i + 1, j);
            var c = Point(i + 1, j + 1); var d = Point(i, j + 1);
            Vertex(a); Vertex(b); Vertex(c);
            Vertex(a); Vertex(c); Vertex(d);
        }
        surface.Index();
        surface.GenerateNormals();
        shelter.AddChild(new MeshInstance3D { Name = "BenchSnow", Mesh = surface.Commit(), MaterialOverride = snow });
    }

    private void ResetPrologueStop()
    {
        Array.Clear(_roadChoiceNoticed);
        StopForestRing();
        _stopLeft = _walkLearned = false;
        if (_prologueHudOwner is { } player && GodotObject.IsInstanceValid(player)) player.ShowWalkCue(false);
        ResetPhone();
        ResetBeacons();
        if (_stopLamp is { } lamp && GodotObject.IsInstanceValid(lamp)) lamp.LightEnergy = StopLampEnergy;
        if (_stopLampFill is { } fill && GodotObject.IsInstanceValid(fill)) fill.LightEnergy = StopLampFillEnergy;
        if (_stopShelterFill is { } bounce && GodotObject.IsInstanceValid(bounce)) bounce.LightEnergy = StopShelterFillEnergy;
        if (_stopBulb is { } bulb) bulb.EmissionEnergyMultiplier = 2f;
        RemoveDepartingCoach();
    }

    // ---- Every frame ---------------------------------------------------------------------------

    private void ProcessPrologueStop(FirstPersonController player, Vector2 feet, float progress, double t)
    {
        if (_stop is null || !GodotObject.IsInstanceValid(_stop)) return;
        ProcessPrologueRoadChoice(feet);
        var (along, across) = PrologueStopAxes();
        var fromStop = feet - new Vector2(PrologueTrailNodes[0].X, PrologueTrailNodes[0].Z);
        var u = fromStop.Dot(along);
        var v = fromStop.Dot(across);

        // The bus pulls away down the road and is gone.
        if (_departingCoach is { } bus && GodotObject.IsInstanceValid(bus))
        {
            float time = (float)t;
            if (_walkedOffCoach) TickShelterSteps(WalkOffEnd+time);
            float roll = _walkedOffCoach ? 1.25f : 3.2f;
            var travelled = -3.5f + time * (roll + time * .55f);
            if (travelled > 79f) RemoveDepartingCoach();
            else
            {
                PlaceCoach(bus, travelled);
                if (_coachWheels is { } wheels)
                    foreach (var wheel in wheels)
                        wheel.Rotation = new(-(travelled+3.5f)/(float)wheel.GetMeta("roadTyreRadius"),0,0);
                if (_brakeSpill is { } spill) spill.LightEnergy = Mathf.Lerp(.34f,.11f,Mathf.SmoothStep(0,.73f,time));
                _departingMotor?.SetState(VehicleKind.Niva, true, roll + 1.1f*time, .35f, false, Mathf.Lerp(890,1550,Mathf.SmoothStep(0,1.2f,time)));
            }
        }

        TickStopPhone(t, player.CurrentInputDevice == "gamepad");
        // A player who has already started walking needs no lesson. Leave the
        // call screen and spoken subtitles clear, even after a pause or rebind.
        if (!_walkLearned)
        {
            _walkLearned = _stopLeft || _loop != Loop.Door || u >= StopRoadNear
                || (Input.GetVector("move_left", "move_right", "move_forward", "move_backward").LengthSquared() > .1f
                    && player.Velocity.Slide(Vector3.Up).LengthSquared() > .15f);
            var teach = !_walkLearned && t >= 5 && !PhoneVisible && string.IsNullOrEmpty(player.CurrentRemark);
            var facing = GlobalBasis.Inverse() * -player.GlobalBasis.Z;
            player.ShowWalkCue(teach, new Vector2(facing.X, facing.Z).Normalized().Dot(along) > .72f);
        }
        if (!_stopLeft)
        {
            _torchOverride = 0f; // under the lamp the torch stays in his pocket
            if (_stopLamp is { } lamp && GodotObject.IsInstanceValid(lamp))
            {
                // An old sodium lamp: steady, with a nervous buzz in it.
                var buzz = _accessibility.ReducedMotion ? 1f
                    : 1f - .08f * Mathf.Abs(Mathf.Sin((float)t * 31f)) - (Mathf.Sin((float)t * 2.3f) > .985f ? .5f : 0f);
                lamp.LightEnergy = StopLampEnergy * buzz;
            }
            if (u > StopLeaveAt + PrologueRoadBend(v)) LeavePrologueStop(player);
        }
    }

    private void LeavePrologueStop(FirstPersonController player)
    {
        _stopLeft = true;
        _torchOverride = null;
        UiFoley.PlayWorld(this, _torch?.GlobalPosition ?? player.GlobalPosition + Vector3.Up, "switch", -9f, 6f, 1f);
        // Behind him the lamp gives one bright stutter and dies.
        if (_stopLamp is { } lamp && GodotObject.IsInstanceValid(lamp))
        {
            var dying = lamp.CreateTween();
            if (!_accessibility.ReducedMotion)
            {
                dying.TweenProperty(lamp, "light_energy", StopLampEnergy * 1.5f, .08);
                dying.TweenProperty(lamp, "light_energy", StopLampEnergy * .2f, .12);
                dying.TweenProperty(lamp, "light_energy", StopLampEnergy * .9f, .1);
            }
            dying.TweenProperty(lamp, "light_energy", 0f, .5);
        }
        foreach (var glow in new[] { _stopLampFill, _stopShelterFill })
            if (glow is not null && GodotObject.IsInstanceValid(glow))
                glow.CreateTween().TweenProperty(glow, "light_energy", 0f, .8);
        if (_stopBulb is { } bulb)
            GetTree().CreateTimer(.8).Timeout += () => bulb.EmissionEnergyMultiplier = 0f;
    }
}
