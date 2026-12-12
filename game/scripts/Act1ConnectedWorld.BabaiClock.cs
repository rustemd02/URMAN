using System;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private const string BabaiClockKey = "babai/hall-clock";

    private void BuildBabaiClock(Node3D room)
    {
        var hall = room.GetNode<Node3D>("Hall");
        var face = hall.GetNode<Node3D>("HallClockFace");
        // Positive Z points out of the dial. Keep the existing case, glass,
        // hand meshes and collision. Only the visible pendulum parts move.
        var dial = new Node3D { Name = "HallClockMovement", Position = face.Position, Rotation = Vector3.Up * Mathf.Pi };
        hall.AddChild(dial);
        var key = DressBabaiClock(dial);
        var pendulum = new Node3D { Name = "Escapement", Position = new(0, -.32f, 0) };
        dial.AddChild(pendulum);
        foreach (var part in new[] { "PendulumRod", "Pendulum" })
        {
            var mesh = hall.GetNode<MeshInstance3D>(part + "/Visible");
            mesh.Name = part;
            mesh.Reparent(pendulum, keepGlobalTransform: true);
        }

        Node3D Hand(string name, float depth)
        {
            var pivot = new Node3D { Name = name + "Arbor", Position = Vector3.Back * depth };
            dial.AddChild(pivot);
            var hand = hall.GetNode<MeshInstance3D>(name);
            hand.Reparent(pivot, false);
            hand.Transform = new(Basis.Identity, Vector3.Up * (hand.GetAabb().Size.Y * .5f));
            return pivot;
        }
        var hour = Hand("HourHand", .019f);
        var minute = Hand("MinuteHand", .030f);
        var second = new Node3D { Name = "SweepArbor", Position = Vector3.Back * .037f };
        dial.AddChild(second);
        RuralPropGeometry.Tube(second, "SweepHand", new(0, -.023f, 0), new(0, .097f, 0), .0016f,
            PainterlyMaterialLibrary.ForColor("934730", "metal", sheltered: true), 6);

        var target = new InteractionTarget { Name = "HallClockUse", InteractionId = "urman.chapter1:local/" + BabaiClockKey,
            Prompt = "Завести часы ключом", Position = new(0, -.50f, .033f), CollisionLayer = 4, CollisionMask = 0 };
        target.AddChild(new CollisionShape3D { Name = "SurfaceRay", Shape = new BoxShape3D { Size = new(.38f, 1.45f, .08f) } });
        target.SetMeta("runtimeStateOwner", "RuntimeBridge/world.props");
        target.SetMeta("worldPropId", BabaiClockKey);
        target.SetMeta("facilityTarget", true);
        target.PresentationRepeatAvailable = Available;
        target.PresentationGate = Available;

        // A stopped clock remembers its reading. PlayTimeSeconds already
        // excludes menus/loading and is restored alongside the prop snapshot.
        const double originalReading = (60 + 56) * 60;
        const double cycle = 12 * 60 * 60;
        RuntimeBridge? bridge = null;
        object? session = null;
        AudioStreamPlayer3D? tick = null;
        var running = false;
        var reading = originalReading;
        var woundAt = 0.0;
        var displayed = -1;
        target.PresentationRepeat = () => _ = Toggle();
        dial.AddChild(target);
        Pose(0);
        dial.AddChild(new Act1FacilityPresentation { Name = "ClockDrive", Tick = Advance, Detached = () =>
        {
            if (bridge is not null && IsInstanceValid(bridge)) bridge.RuntimeStateChanged -= Restore;
        } });

        bool Available() => BabaiWindowsActive && dial.IsVisibleInTree();
        double Elapsed(double now) => running ? Math.Max(0, now - woundAt) : 0;

        async Task Toggle()
        {
            if (_facilityBusy || bridge?.SessionIdentity is not { } current || !ReferenceEquals(current, session)
                || bridge.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None || !Available()) return;
            var now = bridge.PlayTimeSeconds;
            var wind = !running;
            var state = new JsonObject { ["propId"] = BabaiClockKey, ["running"] = wind,
                ["reading"] = (reading + Elapsed(now)) % cycle, ["woundAt"] = now };
            if (await CommitFacilityProps(new JsonArray { state }, wind ? "Часы пошли." : "Маятник остановлен.",
                key.GlobalPosition, wind ? "metal_rattle" : "wood_tap", Available)) Restore();
        }

        void Restore()
        {
            if (bridge?.ProjectionSessionIdentity is not { } current) return;
            var props = bridge.SelectWorldProps();
            var wasRunning = running;
            running = YardMechanism.Flag(props, BabaiClockKey, "running");
            reading = Math.Max(0, FacilityNumber(props, BabaiClockKey, "reading", originalReading)) % cycle;
            woundAt = FacilityNumber(props, BabaiClockKey, "woundAt", bridge.PlayTimeSeconds);
            if (!ReferenceEquals(current, session) || wasRunning != running) tick?.Stop();
            session = current;
            target.Prompt = running ? "Остановить маятник" : "Завести часы ключом";
            Pose(Elapsed(bridge.PlayTimeSeconds));
        }

        void Pose(double elapsed)
        {
            var seconds = (int)((reading + elapsed) % cycle);
            if (displayed != seconds)
            {
                displayed = seconds;
                hour.Rotation = Vector3.Forward * (Mathf.Tau * seconds / (float)cycle);
                minute.Rotation = Vector3.Forward * (Mathf.Tau * (seconds % 3600) / 3600);
                second.Rotation = Vector3.Forward * (Mathf.Tau * (seconds % 60) / 60);
            }
            // The .63 m pendulum completes a swing in 1.6 s. The bob stays
            // inside the existing .24 m opening at both extremes.
            pendulum.Rotation = Vector3.Back * (running ? .060f * Mathf.Cos((float)(elapsed % 1.6) * Mathf.Tau / 1.6f) : 0);
            if (running && elapsed < .78) key.Rotation = Vector3.Forward * (Mathf.Tau * Mathf.Ease((float)(elapsed / .78), .45f));
            else if (key.Rotation != Vector3.Zero) key.Rotation = Vector3.Zero;
        }

        void Advance(double _)
        {
            if (bridge is null && _runtimeBridge is not null)
            {
                bridge = _runtimeBridge;
                bridge.RuntimeStateChanged += Restore;
            }
            if (bridge?.SessionIdentity is not { } current || !Available())
            {
                if (tick is { Playing: true }) tick.Stop();
                return;
            }
            if (!ReferenceEquals(current, session)) Restore();
            // The connected house can be entered on foot before its logical
            // zone changes. The generic zone router clears local ray layers.
            if (target.CollisionLayer == 0) target.CollisionLayer = 4;
            if (!running) return;
            var camera = GetViewport().GetCamera3D();
            if (camera is null || camera.GlobalPosition.DistanceSquaredTo(dial.GlobalPosition) > 64
                || bridge.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None)
            {
                if (tick is { Playing: true }) tick.Stop();
                return;
            }
            var elapsed = Elapsed(bridge.PlayTimeSeconds);
            Pose(elapsed);
            var listener = dial.ToLocal(camera.GlobalPosition);
            if (listener.LengthSquared() > 3.2f * 3.2f || listener.Y is < -1.55f or > 1.09f || listener.X > .34f)
            {
                if (tick is { Playing: true }) tick.Stop();
                return;
            }
            tick ??= BabaiClockVoice(dial);
            // The village also plays this shared four-second clip as a one-shot.
            // Re-enter it at the corresponding beat without changing its loop flags.
            if (tick is { Playing: false, Stream: { } sample })
                tick.Play((float)((elapsed * tick.PitchScale) % sample.GetLength()));
        }
    }

    private static AudioStreamPlayer3D BabaiClockVoice(Node3D dial)
    {
        const string path = "res://assets/audio/act1/village_life/clock.wav";
        AudioSettingsService.EnsureBuses();
        var voice = new AudioStreamPlayer3D
        {
            Name = "ClockTick", Bus = AudioSettingsService.AmbienceBus, VolumeDb = -15, MaxDb = -13,
            UnitSize = 1.1f, MaxDistance = 3.2f, PitchScale = .5f / .8f, MaxPolyphony = 1,
            Stream = DisplayServer.GetName() != "headless" && ResourceLoader.Exists(path) ? ResourceLoader.Load<AudioStream>(path) : null
        };
        dial.AddChild(voice);
        return voice;
    }

    private static Node3D DressBabaiClock(Node3D dial)
    {
        var walnut = PainterlyMaterialLibrary.ForColor("483125", "wood_furniture_interior", sheltered: true);
        var brass = PainterlyMaterialLibrary.ForColor("bb9558", "metal", sheltered: true);
        var ink = PainterlyMaterialLibrary.ForColor("332b26", "iron", sheltered: true);
        using var moulding = new SurfaceTool();
        moulding.Begin(Mesh.PrimitiveType.Triangles);
        void Rail(Vector3 size, Vector3 at) => moulding.AppendFrom(RuralPropGeometry.ChamferBox(size, .003f), 0,
            new Transform3D(Basis.Identity, at));
        Rail(new(.448f, .046f, .36f), new(0, .335f, -.165f));
        Rail(new(.420f, .035f, .34f), new(0, .296f, -.165f));
        Rail(new(.443f, .075f, .354f), new(0, -1.51f, -.165f));
        Rail(new(.422f, .030f, .34f), new(0, -1.459f, -.165f));
        foreach (var side in new[] { -1, 1 })
            Rail(new(.039f, .805f, .036f), new(side * .139f, -.72f, .012f));
        foreach (var y in new[] { -.294f, -1.146f })
            Rail(new(.338f, .047f, .041f), new(0, y, .014f));
        RuralPropGeometry.Part(dial, "WalnutCorniceAndRails", moulding.Commit(), Vector3.Zero, walnut);

        var rim = RuralPropGeometry.Lathe("HallClockBezel", [new(.116f, -.005f), new(.141f, -.005f),
            new(.141f, .003f), new(.136f, .012f), new(.126f, .017f), new(.116f, .012f), new(.116f, -.005f)], 48);
        RuralPropGeometry.Part(dial, "RolledBrassBezel", rim, Vector3.Zero, brass, new(90, 0, 0));
        using var marks = new SurfaceTool();
        marks.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i < 60; i++)
        {
            var major = i % 5 == 0;
            var length = i % 15 == 0 ? .022f : major ? .014f : .005f;
            var rotation = new Basis(Vector3.Forward, i * Mathf.Tau / 60);
            marks.AppendFrom(RuralPropGeometry.Box(new(major ? .0055f : .0016f, length, .0015f)), 0,
                new Transform3D(rotation, rotation * new Vector3(0, .110f - length * .5f, .011f)));
        }
        RuralPropGeometry.Part(dial, "MinuteTrack", marks.Commit(), Vector3.Zero, ink);
        RuralPropGeometry.Tube(dial, "CentreBoss", Vector3.Back * .010f, Vector3.Back * .041f, .007f, brass, 12);
        var key = new Node3D { Name = "WindingKey", Position = new(0, -.201f, 0) };
        dial.AddChild(key);
        RuralPropGeometry.Tube(key, "Spindle", Vector3.Forward * .006f, Vector3.Back * .043f, .006f, brass, 10);
        var bow = RuralPropGeometry.Lathe("HallClockKeyBow", [new(.010f, -.003f), new(.016f, -.003f),
            new(.016f, .003f), new(.010f, .003f), new(.010f, -.003f)], 16);
        foreach (var side in new[] { -1, 1 })
            RuralPropGeometry.Part(key, side < 0 ? "LeftBow" : "RightBow", bow, new(side * .015f, 0, .04f), brass, new(90, 0, 0));
        return key;
    }
}
