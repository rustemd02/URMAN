using System;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private const string BabaiTeaKey = "babai/kitchen-tea";
    private enum KitchenTea { Ready, Heating, Brewing, Served, Shared }

    private void BuildBabaiTea(Node3D room)
    {
        // The electric hob, loose lid and all three settings belong to this
        // kitchen. The seasonal garden samovar and the story tray stay separate.
        var kitchen = room.GetNode<Node3D>("Kitchen");
        var pot = kitchen.GetNode<Node3D>("KitchenTeapot");
        var lid = pot.GetNode<MeshInstance3D>("Lid");
        var potHome = pot.Transform;
        var lidHome = lid.Position;
        var kettleTip = new Vector3(.150f, .128f, 0);
        var potTip = new Vector3(.145f, .110f, 0);
        var counter = new Transform3D(Basis.Identity, new(-3.62f, .880f, -2.320f));
        var hotplate = new Transform3D(Basis.Identity, new(-2.400f, .9085f, -2.227f));
        var kettle = new MeshInstance3D { Name = "KitchenTeaKettle", Mesh = BabaiKettleMesh(kitchen, kettleTip),
            Transform = counter, VisibilityRangeEnd = 16f };
        kitchen.AddChild(kettle);
        var ring = RuralPropGeometry.Part(kitchen, "HotIron", RuralPropGeometry.Lathe("BabaiHotIron",
            [new(.102f,-.002f),new(.095f,.001f),new(.084f,.001f)], 24), hotplate.Origin,
            new StandardMaterial3D { AlbedoColor = new("913823"), EmissionEnabled = true, Emission = new("c74725"),
                EmissionEnergyMultiplier = .48f });
        ring.Visible = false;

        var amber = new StandardMaterial3D { AlbedoColor = new("82380f"), Roughness = .17f };
        var water = new StandardMaterial3D { AlbedoColor = new("ccdfdc"), Roughness = .12f, Metallic = .33f };
        var stream = new MeshInstance3D { Name = "Pour", Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new CylinderMesh { TopRadius = .0045f, BottomRadius = .0032f, Height = 1, RadialSegments = 8, Rings = 1 } };
        kitchen.AddChild(stream);
        var steam = new QuadMesh { Size = new(.205f, .283f),
            Material = new ShaderMaterial { Shader = new Shader { Code = SamovarSteamShader } } };
        MeshInstance3D Steam(Node3D owner, Vector3 origin)
        {
            var wisp = new MeshInstance3D { Name = "TeaSteam", Mesh = steam, Visible = false,
                Position = origin + Vector3.Up * .14f, VisibilityRangeEnd = 7f,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            owner.AddChild(wisp);
            return wisp;
        }

        var kettleSteam = Steam(kettle, kettleTip);
        var potSteam = Steam(pot, potTip);
        var cups = new Node3D[3];
        var surfaces = new MeshInstance3D[3];
        var vapour = new MeshInstance3D[3];
        var pours = new Transform3D[3];
        var teaMesh = RuralPropGeometry.Lathe("BabaiCupFill", [new(.0405f,0), new(0,0)], 20);
        var infusion = RuralPropGeometry.Part(pot, "Infusion", teaMesh, Vector3.Zero, amber);
        infusion.Scale = new(1.25f, 1, 1.25f);
        infusion.Visible = false;
        for (var i = 0; i < cups.Length; i++)
        {
            var cup = cups[i] = kitchen.GetNode<Node3D>($"KitchenCup{i}");
            surfaces[i] = RuralPropGeometry.Part(cup, "Tea", teaMesh, Vector3.Zero, amber);
            surfaces[i].Visible = false;
            vapour[i] = Steam(cup, Vector3.Up * .061f);
            pours[i] = PourPose(cup.Position + Vector3.Up * .177f, potTip, i == 0 ? -2.95f : 0f);
        }
        var myCup = cups[2];
        var cupHome = myCup.Transform;
        var mouth = potHome.Origin + Vector3.Up * .12f;
        var brewPose = PourPose(mouth + Vector3.Up * .126f, kettleTip, Mathf.Pi);
        const float boil = 4.2f, steep = 4.8f, sip = 1.95f;
        const float approach = .62f, pour = .66f, between = .54f;
        const float served = approach * 2 + pour * 3 + between * 2;

        RuntimeBridge? bridge = null;
        object? session = null;
        AudioStreamPlayer3D? voice = null;
        var stage = KitchenTea.Ready;
        var started = 0d;
        var steamUntil = 0d;
        var pending = false;
        var storyDirty = true;
        var storyReady = false;
        var painted = -1f;
        var localAction = false;
        var ray = new BoxShape3D();
        var target = new InteractionTarget { Name = "MakeKitchenTea", InteractionId = "urman.chapter1:local/" + BabaiTeaKey,
            CollisionLayer = 4, CollisionMask = 0, PresentationRepeatAvailable = () => true };
        target.AddChild(new CollisionShape3D { Name = "SurfaceRay", Shape = ray });
        target.SetMeta("runtimeStateOwner", "RuntimeBridge/world.props");
        target.SetMeta("worldPropId", BabaiTeaKey);
        target.SetMeta("facilityTarget", true);
        target.PresentationGate = CanUse;
        target.PresentationRepeat = () => _ = Use();
        kitchen.AddChild(target);
        target.SetPresentationEnabled(false);
        kitchen.AddChild(new Act1FacilityPresentation { Name = "KitchenTeaDrive", Tick = Advance, Detached = () =>
        {
            if (bridge is not null && IsInstanceValid(bridge)) bridge.RuntimeStateChanged -= InvalidateStory;
        } });

        void InvalidateStory() => storyDirty = true;

        bool InKitchen()
        {
            if (LifePlayer() is not { ModalOpen: false, SessionTransitionActive: false, VehicleControlled: false,
                IsClimbingLadder: false, HasPhotoBookGrip: false } player) return false;
            var feet = room.ToLocal(player.GlobalPosition);
            return feet.Y is > -.25f and < 1f && feet.X > BabaiHousePlan.West && feet.X < BabaiHousePlan.WashroomWest
                && feet.Z > BabaiHousePlan.Back && feet.Z < BabaiHousePlan.ZalBack;
        }

        bool CanUse() => !pending && !_facilityBusy && !storyDirty && storyReady && BabaiWindowsActive
            && bridge?.SessionIdentity is { } current && ReferenceEquals(session, current)
            && !bridge.IsPhotoWorldPresentationDeferred && !GetTree().Paused && kitchen.IsVisibleInTree()
            && _carryCoordinator is not ({ HeldItem: not null } or { ActionInProgress: true })
            && InKitchen() && LifePlayer()!.GlobalPosition.DistanceSquaredTo(target.GlobalPosition) < 2.8f * 2.8f;

        // Only a deliberate press commits. The play clock drives the entire
        // motion, including a mid-pour reload, without timer writes or a save.
        async Task Use()
        {
            if (!CanUse() || !target.PresentationEnabled || bridge?.SessionIdentity is not { } current
                || bridge.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None) return;
            var next = stage switch
            {
                KitchenTea.Heating => KitchenTea.Brewing,
                KitchenTea.Brewing => KitchenTea.Served,
                KitchenTea.Served => KitchenTea.Shared,
                _ => KitchenTea.Heating
            };
            var now = bridge.PlayTimeSeconds;
            // Taking our cup must not warm up two cold cups again.
            var warmUntil = next == KitchenTea.Shared ? steamUntil : now + 36;
            pending = true;
            try
            {
                if (!await bridge.DispatchWorldPropsAsync(new JsonArray { new JsonObject
                    { ["propId"] = BabaiTeaKey, ["stage"] = (int)next, ["started"] = now, ["steamUntil"] = warmUntil } })
                    || !IsInstanceValid(bridge) || !ReferenceEquals(current, bridge.SessionIdentity)
                    || !IsInstanceValid(kitchen) || !kitchen.IsInsideTree() || kitchen.IsQueuedForDeletion()) return;
                target.SetPresentationEnabled(false);
                Start(next, now, warmUntil, true);
            }
            finally { pending = false; }
        }

        void Start(KitchenTea next, double at, double warmUntil, bool fromPlayer)
        {
            stage = next;
            started = at;
            steamUntil = warmUntil;
            localAction = fromPlayer;
            painted = -1f;
            voice?.Stop();
            stream.MaterialOverride = stage == KitchenTea.Brewing ? water : amber;
            if (stage is KitchenTea.Heating or KitchenTea.Brewing)
            {
                target.Prompt = stage == KitchenTea.Heating ? "Заварить чай" : "Разлить чай по чашкам";
                target.Position = potHome.Origin + Vector3.Up * .075f;
                ray.Size = new(.292f, .15f, .19f);
            }
            else if (stage == KitchenTea.Served)
            {
                target.Prompt = "Выпить чаю";
                target.Position = cupHome.Origin + Vector3.Up * .052f;
                ray.Size = new(.158f, .115f, .14f);
            }
            else
            {
                target.Prompt = stage == KitchenTea.Shared ? "Снова поставить чайник" : "Поставить чайник";
                target.Position = counter.Origin + new Vector3(.021f, .119f, 0);
                ray.Size = new(.274f, .238f, .205f);
            }
        }

        void Advance(double _)
        {
            if (bridge is null && _runtimeBridge is not null)
            {
                bridge = _runtimeBridge;
                bridge.RuntimeStateChanged += InvalidateStory;
            }
            if (bridge?.SessionIdentity is not { } current || bridge.IsPhotoWorldPresentationDeferred
                || !BabaiWindowsActive || !kitchen.IsVisibleInTree())
            {
                if (target.PresentationEnabled) target.SetPresentationEnabled(false);
                if (voice is { Playing: true }) voice.Stop();
                localAction = false;
                return;
            }
            if (!ReferenceEquals(current, session))
            {
                session = current;
                storyDirty = true;
                var props = ReferenceEquals(current, _facilitySession) ? _facilityProps : bridge.SelectWorldProps();
                var saved = (int)FacilityNumber(props, BabaiTeaKey, "stage");
                Start(saved is >= 0 and <= (int)KitchenTea.Shared ? (KitchenTea)saved : KitchenTea.Ready,
                    Math.Clamp(FacilityNumber(props, BabaiTeaKey, "started"), 0, bridge.PlayTimeSeconds),
                    FacilityNumber(props, BabaiTeaKey, "steamUntil"), false);
            }
            if (storyDirty)
            {
                // In the campaign the first family tea ends before the book
                // handoff. Never offer our own place setting during that scene.
                storyReady = bridge.IsPhotoWorldsCampaign
                    ? bridge.ActiveSceneId == "urman.fullgame:scene/pw-home" && bridge.CanInspectReceivedPhotoBook
                    : bridge.ActiveSceneId == "urman.chapter1:scene/house"
                        && bridge.IsInteractionAvailable("urman.chapter1:interaction/oldpc-power");
                storyDirty = false;
            }
            var duration = stage switch
            {
                KitchenTea.Heating => boil, KitchenTea.Brewing => steep,
                KitchenTea.Served => served, KitchenTea.Shared => sip, _ => 0
            };
            var t = (float)Math.Max(0, bridge.PlayTimeSeconds - started);
            var enabled = storyReady && t >= duration;
            if (target.PresentationEnabled != enabled || (enabled && target.CollisionLayer == 0))
                target.SetPresentationEnabled(enabled);
            if (voice is { Playing: true } or { StreamPaused: true })
            {
                var paused = bridge.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None;
                if (voice.StreamPaused != paused) voice.StreamPaused = paused;
            }
            // Keep the settled table completely still. Steam is a shared
            // billboard shader. Once the kettle cools it needs one last pose.
            var cool = (float)(steamUntil - started);
            if (painted == t || (painted >= duration && (painted >= cool || t < cool))) return;
            if (localAction)
            {
                float soundAt = stage switch
                {
                    KitchenTea.Heating => .8f, KitchenTea.Brewing => .93f, KitchenTea.Served => approach,
                    _ => sip - .19f
                };
                if (painted < soundAt && t >= soundAt && t < duration && InKitchen())
                {
                    if (stage == KitchenTea.Heating) Play("kettle", hotplate.Origin);
                    else if (stage == KitchenTea.Shared) Play("cutlery", cupHome.Origin);
                    else Play("tea", potHome.Origin);
                }
                if (t >= duration)
                {
                    localAction = false;
                    if (storyReady && InKitchen() && _lifeCue?.IsPresenting != true) LifePlayer()!.NotifyTraversal(stage switch
                    {
                        KitchenTea.Heating => "Вода закипела. Заварник на столе.",
                        KitchenTea.Brewing => "Чай настоялся. Можно разливать.",
                        KitchenTea.Served => "Моя чашка у края стола.",
                        _ when _gulsinaAtHome && _gulsinaNpc is { } elder && IsInstanceValid(elder) && elder.IsVisibleInTree()
                            => "«И мне? Спасибо, балам!» — отзывается әби.",
                        _ => "Две чашки оставлю для бабая и әби."
                    });
                }
            }
            Paint(t, t < cool && LifePlayer()?.ReducedMotion != true);
            painted = t;
        }

        void Play(string clip, Vector3 position)
        {
            if (DisplayServer.GetName() == "headless") return;
            var path = "res://assets/audio/act1/village_life/" + clip + ".wav";
            if (!ResourceLoader.Exists(path)) return;
            if (voice is null)
            {
                AudioSettingsService.EnsureBuses();
                voice = new AudioStreamPlayer3D { Name = "KitchenTeaSound", Bus = AudioSettingsService.SfxBus,
                    VolumeDb = -10, MaxDb = -9, UnitSize = 1.4f, MaxDistance = 5, MaxPolyphony = 1 };
                kitchen.AddChild(voice);
            }
            voice.Position = position;
            voice.PitchScale = stage == KitchenTea.Served ? .81f : 1f;
            voice.Stream = ResourceLoader.Load<AudioStream>(path);
            voice.StreamPaused = false;
            voice.Play();
        }

        void Paint(float t, bool warm)
        {
            var heating = stage == KitchenTea.Heating;
            var brewing = stage == KitchenTea.Brewing;
            var serving = stage == KitchenTea.Served;
            var shared = stage == KitchenTea.Shared;
            ring.Visible = heating && t >= .94f && t < boil;
            kettleSteam.Visible = warm && heating && t > 2.45f;
            potSteam.Visible = warm && brewing && t >= 2.5f;
            // Pass in front of the raised sink instead of lifting the bail
            // through the west sash. Its lowest moving rail starts at 1.222 m.
            kettle.Transform = heating ? Travel(counter, hotplate, t / .94f, .072f, .365f) : counter;
            pot.Transform = potHome;
            lid.Position = lidHome;
            myCup.Transform = cupHome;
            stream.Visible = false;
            infusion.Visible = false;
            if (brewing)
            {
                const float fill = .95f, stop = 2.45f;
                // Lift the real lid, set it down behind the pot, then replace
                // it. Its authored origin is on the table, 125 mm below its lip.
                var lift = Step(t / .65f) - Step((t - stop) / .77f);
                lid.Position += new Vector3(0, .135f * Mathf.Sin(Mathf.Pi * lift) - .125f * lift, -.167f * lift);
                kettle.Transform = t < stop ? Travel(hotplate, brewPose, t / fill, .18f, .38f)
                    : Travel(brewPose, counter, (t - stop) / 1.15f, .20f);
                var level = .042f + .070f * Step((t - fill) / (stop - fill));
                infusion.Visible = t > fill && lift > 0;
                infusion.Position = Vector3.Up * level;
                Flow(potHome.Origin + Vector3.Up * level, .246f - level, t - fill, stop - fill);
            }
            if (serving)
            {
                pot.Transform = Travel(potHome, pours[0], t / approach, .095f);
                for (var i = 0; i < cups.Length; i++)
                {
                    var offset = t - approach - i * (pour + between);
                    if (offset < 0) break;
                    if (offset <= pour)
                    {
                        var level = .014f + .047f * Step(offset / pour);
                        Flow(cups[i].Position + Vector3.Up * level, .177f - level, offset, pour);
                        break;
                    }
                    var last = i == cups.Length - 1;
                    pot.Transform = Travel(pours[i], last ? potHome : pours[i + 1],
                        (offset - pour) / (last ? approach : between), .094f);
                }
            }
            var drink = shared ? Step((t - .55f) / .72f) : 0f;
            if (shared && t < sip)
            {
                var lift = Step(t / .62f) - Step((t - 1.27f) / (sip - 1.27f));
                myCup.Position += new Vector3(.045f, .218f, .084f) * lift;
                myCup.RotateObjectLocal(Vector3.Right, .39f * Mathf.Sin(Mathf.Pi * drink));
            }
            for (var i = 0; i < cups.Length; i++)
            {
                var level = serving ? Step((t - approach - i * (pour + between)) / pour)
                    : shared ? (i == 2 ? 1f - drink : 1f) : 0f;
                surfaces[i].Visible = level > 0;
                surfaces[i].Position = Vector3.Up * (.014f + .047f * level);
                vapour[i].Visible = warm && level > .8f;
            }
        }

        void Flow(Vector3 surface, float gap, float time, float length)
        {
            if (time <= 0 || time >= length) return;
            var top = gap * Step((length - time) / .063f);
            var bottom = gap * (1f - Step(time / .068f));
            stream.Position = surface + Vector3.Up * ((top + bottom) * .5f);
            stream.Scale = new(1f, Mathf.Max(.0005f, top - bottom), 1f);
            stream.Visible = true;
        }

        static float Step(float t) => Mathf.SmoothStep(0f, 1f, t);
        static Transform3D Travel(Transform3D from, Transform3D to, float t, float height, float forward = 0)
        {
            if (t <= 0f) return from;
            if (t >= 1f) return to;
            var pose = from.InterpolateWith(to, Step(t));
            pose.Origin += new Vector3(0, height, forward) * Mathf.Sin(Mathf.Pi * t);
            return pose;
        }

        static Transform3D PourPose(Vector3 outlet, Vector3 tip, float yaw)
        {
            var basis = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Back, -1.05f);
            return new Transform3D(basis, outlet - basis * tip);
        }
    }

    private static ArrayMesh BabaiKettleMesh(Node3D kitchen, Vector3 tip)
    {
        var source = new Node3D { Name = "EnamelKettleParts" };
        kitchen.AddChild(source);
        var enamel = PainterlyMaterialLibrary.ForColor("ba4935", "enamel", sheltered: true);
        var steel = PainterlyMaterialLibrary.ForColor("b8afa0", "metal", sheltered: true);
        var grip = PainterlyMaterialLibrary.ForColor("342f2b", "plastic_abs", sheltered: true);
        RuralPropGeometry.Part(source, "Body", RuralPropGeometry.Lathe("BabaiEnamelKettle",
            [new(0,0), new(.075f,0), new(.086f,.006f), new(.096f,.028f), new(.098f,.072f),
                new(.086f,.110f), new(.060f,.128f), new(.056f,.133f), new(.056f,.136f), new(0,.136f)], 28),
            Vector3.Zero, enamel);
        RuralPropGeometry.Part(source, "Rim", RuralPropGeometry.Lathe("BabaiKettleRim",
            [new(.055f,.131f),new(.059f,.132f),new(.059f,.136f),new(.054f,.137f)], 28), Vector3.Zero, steel);
        RuralPropGeometry.Part(source, "Lid", RuralPropGeometry.Lathe("BabaiKettleLid",
            [new(.055f,.136f), new(.052f,.140f), new(.027f,.146f), new(0,.147f)], 24), Vector3.Zero, enamel);
        RuralPropGeometry.Part(source, "Knob", RuralPropGeometry.Lathe("BabaiKettleKnob",
            [new(.008f,.145f), new(.008f,.154f), new(.018f,.157f), new(.016f,.168f), new(0,.169f)], 16),
            Vector3.Zero, grip);
        var foot = new Vector3(.075f, .046f, 0);
        var length = foot.DistanceTo(tip);
        var spout = RuralPropGeometry.Part(source, "Spout", RuralPropGeometry.Lathe("BabaiKettleSpout",
            [new(.033f,0), new(.023f,length * .62f), new(.017f,length), new(.014f,length), new(.020f,0)], 16),
            foot, enamel);
        spout.Quaternion = new Quaternion(Vector3.Up, (tip - foot).Normalized());
        // A wire bail across the shoulders. The black grip clears the lid,
        // and its highest point stays below the opening west sash at rest.
        static Vector3 Bail(int i)
        {
            var a = Mathf.Pi * i / 12;
            return new Vector3(0, .087f + .137f * Mathf.Sin(a), .094f * Mathf.Cos(a));
        }
        for (var i = 0; i < 12; i++)
        {
            var handle = i is >= 4 and < 8;
            RuralPropGeometry.Tube(source, "Bail", Bail(i), Bail(i + 1), handle ? .012f : .004f, handle ? grip : steel, 8);
        }
        return BakeTeaModel(source);
    }
}
