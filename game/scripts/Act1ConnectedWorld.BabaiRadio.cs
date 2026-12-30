using System;
using System.Linq;
using System.Text.Json;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private void BuildBabaiRadio(Node3D room)
    {
        // SeatOnChest already aligned this set with the actual lid. Its local
        // +Z is the front, including the slight pitch of the chest.
        var cabinet = room.GetNode<Node3D>("OldRadio");
        var grilleNode = cabinet.GetNode<Node3D>("RadioGrille");
        grilleNode.Position = RadioGrilleOffset;
        var (power, selector, needle, readout, lamp) = DressBabaiRadio(cabinet,
            cabinet.GetChildren().OfType<MeshInstance3D>().Single(),
            grilleNode.GetChildren().OfType<MeshInstance3D>().Single());
        var grilleOffset = new Vector3(0, .068f, .22f);
        var grille = room.ToLocal(cabinet.ToGlobal(grilleOffset));
        var origin = new Vector2(grille.X, grille.Z);
        VehicleRadioPlayer? receiver = null;
        AudioStreamPlayer3D[] speakers = [];
        var lastFilter = 0f;
        JsonElement? memory = null;
        RuntimeBridge? owner = null;
        object? session = null;
        var homeScene = false;
        Tween? tuningMotion = null;
        var powered = false;
        var tuning = false;
        var paused = false;
        var level = 0f;
        var onOff = Control("Power", -.19f, "Включить радио");
        var next = Control("Tuning", .19f, "Сменить волну");
        onOff.PresentationRepeat = () => Press(false);
        next.PresentationRepeat = () => Press(true);
        cabinet.AddChild(new Act1FacilityPresentation { Name = "ReceiverControls", Tick = Advance, Detached = () =>
        {
            if (owner is not null && IsInstanceValid(owner)) owner.RuntimeStateChanged -= RefreshRoute;
        } });

        void RefreshRoute()
        {
            if (owner is null) return;
            if (!ReferenceEquals(session, owner.ProjectionSessionIdentity)) Reset(owner.ProjectionSessionIdentity);
            homeScene = session is not null && (!owner.IsPhotoWorldsCampaign
                || owner.ActiveSceneId == "urman.fullgame:scene/pw-home");
            if (!homeScene) Release();
        }

        bool AtHome() => homeScene && BabaiWindowsActive && cabinet.IsVisibleInTree();
        static bool InHouse(Vector3 p) => p.X is > BabaiHousePlan.West and < BabaiHousePlan.East
            && p.Z is > BabaiHousePlan.Back and < BabaiHousePlan.Front && p.Y > -.25f;
        // The from_house spawn is 1.5 m past the portal, just beyond the deck.
        static bool OnPorch(Vector3 p) => p.Z >= BabaiHousePlan.Front && p.Z < BabaiHousePlan.PorchEnd + .8f
            && Mathf.Abs(p.X - StyleBenchmarkInteriorFactory.DoorX) < 1.55f && p.Y is > -1.2f and < 1.2f;

        bool CanReach() => AtHome() && LifePlayer() is { ModalOpen: false } player
            && player.GlobalPosition.DistanceSquaredTo(cabinet.GlobalPosition) <= 12
            && InHouse(room.ToLocal(player.GlobalPosition)) && cabinet.ToLocal(player.GlobalPosition).Z > .21f;

        InteractionTarget Control(string action, float x, string prompt)
        {
            var target = new InteractionTarget
            {
                Name = "Radio" + action, InteractionId = "urman.chapter1:local/babai/radio/" + action.ToLowerInvariant(),
                Position = new(x, -.012f, .245f), CollisionLayer = 4, CollisionMask = 0, Prompt = prompt,
                PresentationRepeatAvailable = AtHome, PresentationGate = CanReach
            };
            target.AddChild(new CollisionShape3D { Name = "SurfaceRay", Shape = new BoxShape3D { Size = new(.38f, .32f, .086f) } });
            cabinet.AddChild(target);
            return target;
        }

        bool Quiet(RuntimeBridge bridge, FirstPersonController player) =>
            (player.ModalOpen && !IsRestingAtHome(player)) || player.SessionTransitionActive || player.VehicleControlled || _lifeCue?.IsPresenting == true
            || bridge.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None;

        void Press(bool tune)
        {
            if (_runtimeBridge is not { SessionIdentity: { } current } bridge || !ReferenceEquals(session, current)
                || !CanReach() || LifePlayer() is not { } player || Quiet(bridge, player) || (tune && tuning)) return;
            // The same validated station manifests, recording permissions and
            // two-voice programme player as the Niva, with an independent dial.
            if (receiver is null)
            {
                receiver = new VehicleRadioPlayer { Name = "HomeReceiver", Position = grilleOffset };
                cabinet.AddChild(receiver);
                speakers = receiver.GetChildren().OfType<AudioStreamPlayer3D>().ToArray();
                lastFilter = 0;
                foreach (var speaker in speakers)
                {
                    // The far end of the kitchen worktop is about 13 m away
                    // via the doorway. Leave headroom for native distance fade.
                    speaker.AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance;
                    speaker.UnitSize = 2.25f;
                    speaker.MaxDistance = 18f;
                    speaker.MaxDb = -10;
                    speaker.AttenuationFilterCutoffHz = 5200;
                    speaker.AttenuationFilterDb = -9;
                }
                receiver.Restore(memory);
                receiver.SetVolume(0);
            }
            UiFoley.PlayWorld(this, (tune ? selector : power).GlobalPosition, "ui_click", -19, 3.5f, .9f);
            if (tune)
            {
                // With power off the pointer can still travel, in silence.
                tuning = true;
                if (level <= 0) ChangeStation(receiver);
                return;
            }
            powered = !powered;
            tuning = false;
            if (powered && receiver.PlayableSegmentCount == 0)
            {
                player.NotifyTraversal("На этой волне нет сигнала.");
                Release();
                return;
            }
            if (powered) receiver.SetEnabled(true);
            ProjectDial();
            player.NotifyTraversal(powered ? receiver.Display : "Радио выключено.");
        }

        void ChangeStation(VehicleRadioPlayer radio)
        {
            tuning = false;
            radio.NextStation();
            if (radio.PlayableSegmentCount == 0)
            {
                LifePlayer()?.NotifyTraversal("На этой волне нет сигнала.");
                Release();
                return;
            }
            LifePlayer()?.NotifyTraversal(powered ? radio.Display : radio.Display + " · Радио выключено.");
            if (powered) ProjectDial();
            else Release();
        }

        void ProjectDial()
        {
            var station = receiver?.StationIndex ?? 0;
            var fraction = station / (float)Math.Max(1, (receiver?.StationCount ?? 2) - 1);
            var position = Mathf.Lerp(-.082f, .082f, fraction);
            var angle = Mathf.Lerp(1.05f, -1.05f, fraction);
            lamp.EmissionEnergyMultiplier = powered ? .58f : 0;
            readout.Text = powered ? receiver!.Tuning.Replace('.', ',') + " МГц" : "";
            onOff.Prompt = powered ? "Выключить радио" : "Включить радио";
            power.Rotation = Vector3.Back * (powered ? -.5f : 1.1f);
            if (tuningMotion is { } motion && IsInstanceValid(motion)) motion.Kill();
            if (receiver is null || LifePlayer()?.ReducedMotion == true)
            {
                needle.Position = needle.Position with { X = position };
                selector.Rotation = Vector3.Back * angle;
                return;
            }
            tuningMotion = cabinet.CreateTween().SetParallel().SetTrans(Tween.TransitionType.Sine);
            tuningMotion.TweenProperty(needle, "position:x", position, .25);
            tuningMotion.TweenProperty(selector, "rotation:z", angle, .25);
        }

        float RoomTransmission(VehicleRadioPlayer radio, Vector3 listener, bool porch)
        {
            // Keep a single pair of voices. In an adjoining room the apparent
            // source lies behind the aperture at the full, bent path length.
            // Moving it directly onto the sill would amplify it at the door.
            var ear = new Vector2(listener.X, listener.Z);
            var apparent = origin;
            var filter = 0f;
            var gain = 1f;
            if (listener.Z < BabaiHousePlan.ZalBack)
            {
                const float left = BabaiHousePlan.KitchenDoor - BabaiHousePlan.KitchenDoorWidth * .5f;
                var t = (BabaiHousePlan.ZalBack - origin.Y) / (ear.Y - origin.Y);
                var aperture = new Vector2(Mathf.Clamp(Mathf.Lerp(origin.X, ear.X, t),
                    left, left + BabaiHousePlan.KitchenDoorWidth), BabaiHousePlan.ZalBack);
                var blend = Mathf.SmoothStep(0, .95f, BabaiHousePlan.ZalBack - listener.Z);
                var path = origin.DistanceTo(aperture) + ear.DistanceTo(aperture);
                var bend = Mathf.Clamp((path - origin.DistanceTo(ear)) / 3, 0, 1);
                var direction = ear.DirectionTo(origin).Lerp(ear.DirectionTo(aperture), blend).Normalized();
                apparent = ear + direction * Mathf.Lerp(ear.DistanceTo(origin), path, blend);
                filter = blend * (.46f + .40f * bend);
                gain = 1 - filter * .18f;
            }
            else if (porch || (listener.X < BabaiHousePlan.LobbyEast && listener.Z > BabaiHousePlan.LobbyBack))
            {
                var passage = new Vector2(BabaiHousePlan.LobbyAxis, BabaiHousePlan.LobbyBack);
                var door = new Vector2(StyleBenchmarkInteriorFactory.DoorX, BabaiHousePlan.Front - .12f);
                var path = origin.DistanceTo(passage);
                if (porch)
                {
                    // Through the closed timber leaf and only over the landing.
                    var edge = 1 - Mathf.SmoothStep(BabaiHousePlan.PorchEnd - .2f, BabaiHousePlan.PorchEnd + .8f, listener.Z);
                    var side = 1 - Mathf.SmoothStep(1.05f, 1.55f, Mathf.Abs(listener.X - door.X));
                    gain = .31f * edge * side;
                    filter = 1;
                    apparent = ear + ear.DirectionTo(door) * (path + passage.DistanceTo(door) + ear.DistanceTo(door));
                }
                else
                {
                    var blend = Mathf.SmoothStep(0, .85f, listener.Z - BabaiHousePlan.LobbyBack);
                    var direction = ear.DirectionTo(origin).Lerp(ear.DirectionTo(passage), blend).Normalized();
                    apparent = ear + direction * Mathf.Lerp(ear.DistanceTo(origin), path + ear.DistanceTo(passage), blend);
                    filter = blend * .58f;
                    gain = 1 - filter * .42f;
                }
            }

            if (filter > 0) radio.GlobalPosition = room.ToGlobal(new(apparent.X, grille.Y, apparent.Y));
            else if (lastFilter > 0) radio.Position = grilleOffset;
            if (Mathf.Abs(lastFilter - filter) > .005f || (filter == 0) != (lastFilter == 0))
            {
                foreach (var speaker in speakers)
                {
                    speaker.AttenuationFilterCutoffHz = Mathf.Lerp(5200, 1250, filter);
                    speaker.AttenuationFilterDb = Mathf.Lerp(-9, -21, filter);
                }
                lastFilter = filter;
            }
            return gain;
        }

        void Advance(double delta)
        {
            if (owner is null && _runtimeBridge is { } attached)
            {
                owner = attached;
                owner.RuntimeStateChanged += RefreshRoute;
                RefreshRoute();
            }
            if (owner is not { } bridge) return;
            if (!ReferenceEquals(session, bridge.ProjectionSessionIdentity)) RefreshRoute();
            if (!AtHome() || bridge.SessionIdentity is null)
            {
                Release();
                return;
            }
            // The open door can be crossed before the logical zone changes.
            // Routing clears these two local ray layers on a zone switch.
            if (onOff.CollisionLayer == 0) onOff.CollisionLayer = 4;
            if (next.CollisionLayer == 0) next.CollisionLayer = 4;
            if (receiver is null) return;
            if (LifePlayer() is not { } player) { Release(); return; }
            var local = room.ToLocal(player.GlobalPosition);
            var porch = OnPorch(local);
            if (!porch && !InHouse(local)) { Release(); return; }
            var quiet = local.Y >= BabaiHousePlan.Headroom || Quiet(bridge, player)
                || (local.Z < BabaiHousePlan.ZalBack ? local.X >= BabaiHousePlan.WashroomWest : local.X < BabaiHousePlan.ZalWest);
            if (paused != quiet)
            {
                paused = quiet;
                receiver.SetPaused(paused);
                if (paused)
                {
                    level = 0;
                    receiver.SetVolume(0);
                    // The player's native gain update is suspended while paused.
                    foreach (var speaker in speakers) speaker.VolumeDb = -80;
                }
            }
            if (paused) return;
            // Fade the old voice fully before NextStation changes its stream.
            // The programme player itself ramps in the incoming recording.
            level = Mathf.MoveToward(level, powered && !tuning ? .56f : 0, (float)delta * 3.2f);
            // The body stays on the floor when seated. Locate the sound
            // relative to the active eye while keeping the foot-based limits.
            var listener = _restView is { } view && IsRestingAtHome(player)
                ? room.ToLocal(view.GlobalPosition) : local;
            receiver.SetVolume(level * RoomTransmission(receiver, listener, porch));
            if (level > 0) return;
            if (!powered) Release();
            else if (tuning) ChangeStation(receiver);
        }

        void Release()
        {
            if (receiver is null) return;
            powered = tuning = paused = false;
            level = 0;
            receiver.SetEnabled(false);
            // Session-local only. Retain the phase on both waves without
            // checkpointing an optional dial turn or auto-starting on load.
            memory = JsonSerializer.SerializeToElement(receiver.Capture());
            ProjectDial();
            receiver.QueueFree();
            receiver = null;
            speakers = [];
        }

        void Reset(object? current)
        {
            Release();
            session = current;
            memory = null;
            ProjectDial();
        }
    }

    internal static readonly Vector3 RadioGrilleOffset = new(0, .068f, .214f);

    // The set in the woods shares the cabinet, but has no station player or controls.
    internal static (Node3D Power, Node3D Selector, Node3D Needle, Label3D Readout, StandardMaterial3D Lamp)
        DressBabaiRadio(Node3D cabinet, MeshInstance3D caseMesh, MeshInstance3D fabric)
    {
        var walnut = PainterlyMaterialLibrary.ForColor("69442f", "wood_furniture_interior", sheltered: true);
        var brass = PainterlyMaterialLibrary.ForColor("b38d55", "metal", sheltered: true);
        var bakelite = PainterlyMaterialLibrary.ForColor("362d27", "plastic_abs", sheltered: true);
        caseMesh.Mesh = RuralPropGeometry.BevelBox(new(.78f, .36f, .42f), .023f);
        caseMesh.MaterialOverride = walnut;
        fabric.Mesh = RuralPropGeometry.ChamferBox(new(.683f, .136f, .018f), .004f);
        fabric.MaterialOverride = PainterlyMaterialLibrary.ForColor("5e4834", "fabric_upholstery", sheltered: true);

        using var trim = new SurfaceTool();
        trim.Begin(Mesh.PrimitiveType.Triangles);
        void Strip(Vector3 size, Vector3 at) => trim.AppendFrom(RuralPropGeometry.Box(size), 0, new Transform3D(Basis.Identity, at));
        for (var i = 0; i < 9; i++) Strip(new(.66f, .003f, .005f), new(0, .014f + i * .0135f, .225f));
        foreach (var side in new[] { -1, 1 })
        {
            Strip(new(.71f, .007f, .01f), new(0, .068f + side * .069f, .221f));
            Strip(new(.013f, .14f, .01f), new(side * .344f, .068f, .221f));
            Strip(new(.454f, .005f, .008f), new(0, -.083f + side * .054f, .223f));
        }
        for (var i = 0; i <= 40; i++)
            Strip(new(.002f, i % 5 == 0 ? .022f : .012f, .002f), new(-.205f + i * .01025f, -.115f, .227f));
        RuralPropGeometry.Part(cabinet, "WovenGrilleAndScale", trim.Commit(), Vector3.Zero, brass);
        var lamp = new StandardMaterial3D { AlbedoColor = new Color("282721"), Roughness = .28f,
            EmissionEnabled = true, Emission = new Color("a9561e"), EmissionEnergyMultiplier = 0 };
        RuralPropGeometry.Block(cabinet, "DialGlass", new(.452f, .107f, .018f), new(0, -.083f, .216f), lamp, .005f);
        var readout = DiscoveryLabel(cabinet, "Frequency", "", new(0, -.064f, .229f), .00073f);
        readout.Modulate = new Color("fff0b0");
        readout.Shaded = false;
        var needle = RuralPropGeometry.Block(cabinet, "TuningNeedle", new(.004f, .038f, .003f),
            new(-.082f, -.112f, .23f), PainterlyMaterialLibrary.ForColor("e2663d", "enamel", sheltered: true), .0007f);

        Node3D Knob(string name, float x, float angle)
        {
            var axis = new Node3D { Name = name, Position = new(x, -.082f, .214f), Rotation = Vector3.Back * angle };
            cabinet.AddChild(axis);
            var wheel = RuralPropGeometry.Lathe("BabaiRadioWheel", [new(0, -.005f), new(.048f, -.005f),
                new(.048f, .008f), new(.043f, .013f), new(.041f, .048f), new(.036f, .052f), new(0, .052f)], 28);
            RuralPropGeometry.Part(axis, "Bakelite", wheel, Vector3.Zero, bakelite, new(90, 0, 0));
            RuralPropGeometry.Block(axis, "Pointer", new(.004f, .022f, .003f), new(0, .022f, .053f), brass, .0007f);
            return axis;
        }
        return (Knob("PowerKnob", -.298f, 1.1f), Knob("StationKnob", .298f, 1.05f), needle, readout, lamp);
    }
}
