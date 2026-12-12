using System;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private BabaiCatRig? _babaiCat;

    private void BuildBabaiCat(Node3D cat)
    {
        _yardCat = cat;
        // A hidden placement or the original kit on the harvest board has
        // no local action. Only the articulated, authored cat can answer.
        if (!cat.Visible || cat.GetNodeOrNull<Node3D>("AmbientCat/CatHead/CatEyes") is not { } eyes) return;
        var ray = new InteractionTarget
        {
            Name = "BabaiCatCall", Prompt = "Подозвать кота", InteractionId = "urman.chapter1:local/babai/call-cat",
            CollisionLayer = 4, CollisionMask = 0,
            PresentationRepeatAvailable = () => ActiveZoneId == "village_day" && cat.Visible,
            PresentationGate = CanCallBabaiCat, PresentationRepeat = CallBabaiCat
        };
        ray.SetMeta("babaiRelocated", true);
        ray.AddChild(new CollisionShape3D { Name = "CoatRay", Shape = new BoxShape3D { Size = new(.38f, .43f, .61f) } });
        // VillageLife stays entirely visual. The village's normal routing pass
        // owns this separate ray-only target and clears it in other zones.
        _zoneInstances["village_day"].AddChild(ray);
        _babaiCat = new BabaiCatRig(cat, ray, eyes);
    }

    private bool CanCallBabaiCat() => _babaiCat is { Calling: false } && _yardCat is { } cat
        && OpenVillageView && cat.IsVisibleInTree()
        && _runtimeBridge?.SessionIdentity is not null && _lifeCue?.IsPresenting != true
        && !_lifeCameraIsArrivalFlyover && !GetTree().Paused
        && LifePlayer() is { ModalOpen: false, InIntro: false, VehicleControlled: false } player
        && player.GlobalPosition.DistanceSquaredTo(cat.GlobalPosition) <= 2.8f * 2.8f;

    private void CallBabaiCat()
    {
        if (!CanCallBabaiCat() || LifePlayer() is not { } player
            || _runtimeBridge?.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None) return;
        player.NotifyTraversal("Кис-кис!");
        _babaiCat!.Answer(player.GlobalPosition, !player.ReducedMotion && _lifeEvent != 1);
    }

    private void CallCatFromPorch()
    {
        if (_restView is not { Current: true } view || view.Seat != _porchSeat
            || _babaiCat is not { Calling: false } cat || _yardCat is not { } model || !model.IsVisibleInTree()
            || !IsRestingAtHome(view.Player) || _lifeCue?.IsPresenting == true || GetTree().Paused
            || _runtimeBridge?.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None) return;
        cat.Answer(view.GlobalPosition, !view.Player.ReducedMotion && _lifeEvent != 1);
    }

    private void TickBabaiCat(FirstPersonController? player, bool moving, bool presenting, bool onPorch, double delta)
    {
        if (_babaiCat is not { } cat) return;
        if (player is null || (!onPorch && ActiveZoneId != "village_day")
            || player.GlobalPosition.DistanceSquaredTo(cat.West) > 10 * 10)
        {
            cat.Leave();
            return;
        }
        if (presenting || player.InIntro || player.VehicleControlled || _lifeCameraIsArrivalFlyover
            || (!onPorch && (player.ModalOpen || !OpenVillageView)) || GetTree().Paused)
        {
            cat.Hush();
            return;
        }
        cat.Attend(onPorch ? _restView!.GlobalPosition : player.GlobalPosition, moving, (float)Math.Min(delta, .1));
    }

    private void BeginBabaiCatWalk() => _babaiCat?.BeginWalk();
    private void WalkBabaiCat(float t) => _babaiCat?.Walk(t);

    private sealed class BabaiCatRig
    {
        private const string Meow = "res://assets/audio/act1/village_life/cat.wav";
        private readonly Node3D _model, _head, _tail, _eyes;
        private readonly Basis _neck, _tailBase;
        private readonly Vector3 _eyeScale;
        private readonly InteractionTarget _ray;
        private readonly (Node3D Leg, Basis RestBasis, float Phase)[] _legs;
        private AudioStreamPlayer3D? _voice;
        private Vector3 _from, _to;
        private float _fromYaw, _toYaw, _phase, _attention, _glance;
        private float _callAge = 4, _lid = 1;
        private bool _approaching, _alert;

        internal Vector3 West { get; }
        internal bool Calling => _callAge < 4;

        internal BabaiCatRig(Node3D model, InteractionTarget ray, Node3D eyes)
        {
            _model = model;
            West = model.GlobalPosition;
            _ray = ray;
            var body = model.GetNode<Node3D>("AmbientCat");
            _head = body.GetNode<Node3D>("CatHead");
            _neck = _head.Basis;
            _tail = body.GetNode<Node3D>("CatTail");
            _tailBase = _tail.Basis;
            _eyes = eyes;
            _eyeScale = eyes.Scale;
            (Node3D, Basis, float) Leg(string name, float phase)
            {
                var joint = body.GetNode<Node3D>(name);
                return (joint, joint.Basis, phase);
            }
            _legs = [Leg("CatLegFrontL", 0), Leg("CatLegFrontR", Mathf.Pi),
                Leg("CatLegBackL", Mathf.Pi), Leg("CatLegBackR", 0)];
            Follow();
        }

        internal void Answer(Vector3 visitor, bool approach)
        {
            _callAge = 0;
            _approaching = approach;
            if (approach)
            {
                // A step towards the caller stays on the bare strip between
                // the displaced porch crate and the open leaf of the gate.
                var offset = visitor - _model.GlobalPosition;
                offset.Y = 0;
                var point = _model.GlobalPosition + offset.Normalized() * Mathf.Clamp(offset.Length() - .83f, 0, .45f);
                point.X = Mathf.Clamp(point.X, West.X, West.X + 1.4f);
                point.Z = Mathf.Clamp(point.Z, West.Z - .10f, West.Z + .17f);
                var step = point - _model.GlobalPosition;
                StartStep(point, step.LengthSquared() > .0025f ? step : offset);
            }
            if (_voice is null && ResourceLoader.Load<AudioStream>(Meow) is { } sound)
            {
                _voice = new AudioStreamPlayer3D
                {
                    Name = "Answer", Stream = sound, Position = new(0, .018f, .14f),
                    Bus = AudioSettingsService.AmbienceBus, MaxDistance = 5.5f, UnitSize = 1.6f,
                    MaxDb = -11, VolumeDb = -12, MaxPolyphony = 1, Autoplay = false
                };
                _head.AddChild(_voice);
            }
            _voice?.Play();
        }

        internal void Hush()
        {
            if (_voice is { Playing: true }) _voice.Stop();
        }

        internal void Leave()
        {
            if (!_alert && !Calling) return;
            Hush();
            if (_approaching) RestLegs();
            _approaching = false;
            _callAge = 4;
            Relax();
        }

        private void Relax()
        {
            if (!_alert) return;
            _alert = false;
            _attention = _glance = 0;
            _head.Basis = _neck;
            _tail.Basis = _tailBase;
            _eyes.Scale = _eyeScale;
            _lid = 1;
        }

        internal void Attend(Vector3 visitor, bool moving, float delta)
        {
            if (Calling) _callAge += delta;
            if (!moving)
            {
                if (_approaching) RestLegs();
                _approaching = false;
                Relax();
                return;
            }
            _alert = true;
            if (_approaching)
            {
                Step(Mathf.Min(1, _callAge / 1.9f), .31f);
                if (_callAge >= 1.9f) _approaching = false;
            }

            var local = _model.ToLocal(visitor);
            float heed = Calling ? 1 - Mathf.SmoothStep(2.75f, 4, _callAge)
                : .34f * (1 - Mathf.SmoothStep(2f, 4f, local.Length()));
            _attention = Mathf.Lerp(_attention, heed, delta * 5);
            _glance = Mathf.Lerp(_glance, Mathf.Clamp(Mathf.Atan2(local.X, local.Z), -.87f, .87f), delta * 6);
            _phase = (_phase + delta) % 40;
            var lift = .46f * _attention + .026f * Mathf.Sin(_phase * Mathf.Tau * .45f);
            _head.Basis = _neck * new Basis(Vector3.Up, _glance * _attention) * new Basis(Vector3.Right, -lift);
            var flick = .12f * Mathf.Sin(_phase * Mathf.Tau * .375f) + _attention * .29f * Mathf.Sin(_phase * Mathf.Tau * .8f);
            _tail.Basis = _tailBase * new Basis(Vector3.Up, flick) * new Basis(Vector3.Right, _attention * .39f);
            var blink = Mathf.SmoothStep(0, .104f, Mathf.Abs(_phase % 4 - 1.18f));
            var slowBlink = Mathf.SmoothStep(.07f, .31f, Mathf.Abs(_callAge - 2.16f));
            var open = Mathf.Min(blink, slowBlink);
            if (open == _lid) return;
            _lid = open;
            _eyes.Scale = _eyeScale with { Y = _eyeScale.Y * Mathf.Lerp(.05f, 1, open) };
        }

        internal void BeginWalk()
        {
            _approaching = false;
            var goal = _model.GlobalPosition.X < West.X + .7f ? West + Vector3.Right * 1.4f : West;
            StartStep(goal, goal - _model.GlobalPosition);
            _ray.Prompt = "Окликнуть кота";
        }

        internal void Walk(float t)
        {
            Step(t, .15f);
            if (t >= 1) _ray.Prompt = "Подозвать кота";
        }

        private void StartStep(Vector3 goal, Vector3 heading)
        {
            _from = _model.GlobalPosition;
            _to = goal;
            _fromYaw = _model.Rotation.Y;
            _toYaw = heading.X == 0 && heading.Z == 0 ? _fromYaw : Mathf.Atan2(heading.X, heading.Z);
        }

        private void Step(float t, float turn)
        {
            var progress = Mathf.Clamp((t - turn) / (1 - turn), 0, 1);
            // Ease the first and last tenth of travel. Step phase follows
            // distance so a short approach cannot produce a full-speed gait.
            var fraction = progress < .1f ? progress * progress / .18f
                : progress > .9f ? 1 - (1 - progress) * (1 - progress) / .18f
                : (progress - .05f) / .9f;
            var p = _from.Lerp(_to, fraction);
            _model.GlobalPosition = LifeGround(p.X, p.Z);
            _model.Rotation = Vector3.Up * Mathf.LerpAngle(_fromYaw, _toYaw, Mathf.SmoothStep(0, turn, t));
            var distance = new Vector2(p.X - _from.X, p.Z - _from.Z).Length();
            var stride = distance * Mathf.Tau / .225f;
            var swing = .255f * Mathf.SmoothStep(0, .11f, progress) * (1 - Mathf.SmoothStep(.89f, 1, progress));
            if (t < turn)
            {
                var pivot = t / turn;
                stride = pivot * Mathf.Tau * 1.5f;
                swing = .17f * Mathf.Sin(pivot * Mathf.Pi) * Mathf.Min(1, Mathf.Abs(Mathf.AngleDifference(_fromYaw, _toYaw)));
            }
            foreach (var (leg, rest, phase) in _legs)
                leg.Basis = rest * new Basis(Vector3.Right, Mathf.Sin(stride + phase) * swing);
            Follow();
        }

        private void RestLegs()
        {
            foreach (var (leg, rest, _) in _legs) leg.Basis = rest;
        }

        private void Follow() => _ray.GlobalTransform = new Transform3D(_model.GlobalBasis,
            _model.GlobalPosition + Vector3.Up * .213f);
    }
}
