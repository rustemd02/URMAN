using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Urman.Godot;

public partial class MilashMarket : Node3D
{
    private sealed record Trolley(StaticBody3D Body, InteractionTarget Handle, Vector3 Bay, MultiMesh Wheels)
    {
        internal readonly float[] Swivel = new float[4];
        internal readonly float[] Roll = new float[4];
    }

    private sealed record Purchase(int Id, Node3D Pack, Cargo Cargo);
    private readonly List<Trolley> _trolleys = new();
    private readonly List<Purchase> _basket = new();
    private Trolley? _heldTrolley, _loadedTrolley;
    private InteractionTarget _returnItem = null!;
    private const int BasketLimit = 6;
    private static readonly Vector3 TrolleyVolume = new(.49f, .69f, .76f);
    private static readonly Vector3 TrolleyMiddle = new(0, .435f, 0);
    private static readonly Vector3[] Casters = [
        new(-.195f, .05f, -.25f), new(.195f, .05f, -.25f),
        new(-.195f, .05f, .25f), new(.195f, .05f, .25f)
    ];
    private Vector3 _cartVelocity;
    private float _cartYawRate, _groutCooldown;
    private AudioStreamPlayer3D _wheelClick = null!;
    private PhysicsShapeQueryParameters3D _cartSweep = null!;

    private void BuildCarts()
    {
        var steel = TillFinish("a3afb4", .24f, .72f);
        var grip = TillFinish("cd3d2c", .41f);
        // One instanced wire cage, reused by all four carts. All dimensions in metres.
        var wires = new List<Transform3D>();
        void Rod(Vector3 start, Vector3 end, float radius)
        {
            var axis = end - start;
            var basis = new Basis(new Quaternion(Vector3.Up, axis.Normalized()));
            wires.Add(new(basis * Basis.FromScale(new Vector3(radius, axis.Length(), radius)), (start + end) / 2));
        }
        Vector3 Edge(float x, float y, float z) => new(x * (.209f + y * .026f),
            .415f + y * .367f, z * (.259f + y * .055f));
        foreach (var s in new[] { -1f, 1f })
        {
            Rod(new(s * .195f, .134f, -.30f), new(s * .195f, .134f, .29f), .015f);
            Rod(new(s * .195f, .134f, -.14f), new(s * .195f, .92f, .358f), .014f);
            Rod(new(s * .195f, .134f, .28f), new(s * .195f, .42f, -.19f), .011f);
            Rod(new(-.195f, .134f, s * .245f), new(.195f, .134f, s * .245f), .011f);
            for (int h = 0; h <= 5; h++)
            {
                float y = h / 5f, r = h is 0 or 5 ? .006f : .0025f;
                Rod(Edge(-1, y, s), Edge(1, y, s), r);
                Rod(Edge(s, y, -1), Edge(s, y, 1), r);
            }
            for (int i = -7; i <= 7; i++)
                Rod(Edge(s, 0, i / 7f), Edge(s, 1, i / 7f), .0026f);
            for (int i = -5; i <= 5; i++)
                Rod(Edge(i / 5f, 0, s), Edge(i / 5f, 1, s), .0026f);
        }
        for (int i = -5; i <= 5; i++) Rod(Edge(i / 5f, 0, -1), Edge(i / 5f, 0, 1), .0035f);
        for (int i = -6; i <= 6; i++) Rod(Edge(-1, 0, i / 6f), Edge(1, 0, i / 6f), .003f);
        var wireMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new CylinderMesh { TopRadius = 1, BottomRadius = 1, Height = 1, RadialSegments = 7, Rings = 0 },
            InstanceCount = wires.Count
        };
        for (int i = 0; i < wires.Count; i++) wireMesh.SetInstanceTransform(i, wires[i]);

        var castorPiece = new CylinderMesh { TopRadius = 1, BottomRadius = 1, Height = 1, RadialSegments = 16, Rings = 0 };
        var wheelFinish = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = .59f };
        var volume = new BoxShape3D { Size = TrolleyVolume };
        _cartSweep = new PhysicsShapeQueryParameters3D { Shape = volume, CollisionMask = 3, Margin = .002f };
        _wheelClick = new AudioStreamPlayer3D { Name = "WheelOnTile", Stream = TileJointSound(),
            Bus = AudioSettingsService.SfxBus, UnitSize = 1.5f, MaxDistance = 6f, MaxPolyphony = 2 };
        AddChild(_wheelClick);
        for (int i = 0; i < 4; i++)
        {
            var bay = new Vector3(-3.67f + .635f * i, 0, 3.06f);
            var cart = new StaticBody3D { Name = $"Cart{i + 1}", Position = bay, CollisionLayer = 2, CollisionMask = 0 };
            AddChild(cart);
            cart.AddChild(new CollisionShape3D { Name = "BasketContact", Shape = volume, Position = TrolleyMiddle });
            cart.AddChild(new MultiMeshInstance3D { Name = "GalvanisedWire", Multimesh = wireMesh, MaterialOverride = steel });
            var wheels = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true,
                Mesh = castorPiece, InstanceCount = 4 * WheelParts };
            for (int j = 0; j < wheels.InstanceCount; j++)
                wheels.SetInstanceColor(j, new Color((j % WheelParts) switch
                    { 0 => "262922", 2 => "3d4646", 3 => "b53020", _ => "a0abaf" }));
            cart.AddChild(new MultiMeshInstance3D { Name = "SwivelCasters", Multimesh = wheels, MaterialOverride = wheelFinish });
            var handle = new Vector3(0, .92f, .358f);
            RuralPropGeometry.Tube(cart, "RowanHandle", handle - Vector3.Right * .235f, handle + Vector3.Right * .235f, .023f, grip);
            int index = i;
            var ray = Target(cart, $"cart-{i}", "Взять тележку", handle, new(.50f, .18f, .16f), () => TakeCart(_trolleys[index]));
            var trolley = new Trolley(cart, ray, bay, wheels);
            _trolleys.Add(trolley);
            AnimateCasters(trolley, cart.Transform, 0);
        }
        _returnItem = Target(this, "cart-return", "Вернуть последний товар", Vector3.Zero, new(.40f, .15f, .48f), ReturnLastProduct);
        _returnItem.SetPresentationEnabled(false);
    }

    private void TakeCart(Trolley cart)
    {
        if (_heldTrolley == cart) { ReleaseCart(); return; }
        if (_loadedTrolley != null && _loadedTrolley != cart)
        {
            Hint("В другой тележке уже есть продукты. Возьмите её за ручку.");
            return;
        }
        if (GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator { HeldItem: not null })
        {
            Hint("Сначала освободите руки.");
            return;
        }
        ReleaseCart();
        _heldTrolley = cart;
        if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
        {
            // Handle contact is tested separately in cart space. Starting a sweep
            // with the pusher's capsule touching it must not block forward motion.
            var skip = new global::Godot.Collections.Array<Rid> { cart.Body.GetRid(), player.GetRid() };
            using var skipOwner = (global::Godot.Collections.Array)skip;
            _cartSweep.Exclude = skip;
        }
        cart.Handle.Prompt = "Отпустить тележку";
        UiFoley.PlayWorld(this, cart.Handle.GlobalPosition, "metal_rattle", -22f, 5f, 1f);
        Hint("Подойдите к полке и выберите товар. Чтобы отпустить тележку, нажмите на ручку.");
    }

    private void ReleaseCart()
    {
        if (_heldTrolley is not { } cart) return;
        cart.Handle.Prompt = cart == _loadedTrolley ? "Взять свою тележку" : "Взять тележку";
        _cartVelocity = Vector3.Zero;
        _cartYawRate = 0;
        _heldTrolley = null;
    }

    private bool TryAddToCart(int id)
    {
        if (_tillState != TillState.Shopping) { Hint("Сначала завершите покупку на кассе."); return false; }
        if (_heldTrolley is null) { Hint("Возьмите тележку за красную ручку у входа."); return false; }
        if (_basket.Count >= BasketLimit) { Hint("Тележка полная. Верните последний товар или подойдите к кассе."); return false; }
        PutInBasket(_heldTrolley, id, dropping: true);
        Hint($"{ItemTitle(id)} · {ItemPrice(id)} ₽. В тележке на {BasketTotal()} ₽.");
        return true;
    }

    private void PutInBasket(Trolley cart, int id, bool dropping = false)
    {
        var pack = Product(id);
        cart.Body.AddChild(pack);
        var cargo = AddBasketBody(id, dropping);
        pack.Transform = cargo.PackPose;
        _basket.Add(new(id, pack, cargo));
        _loadedTrolley = cart;
        _returnItem.Transform = cart.Body.Transform.TranslatedLocal(Vector3.Up * .78f);
        _returnItem.Prompt = "Вернуть на полку — " + ItemTitle(id);
        _returnItem.SetPresentationEnabled(true);
    }

    private void ReturnLastProduct()
    {
        if (_tillState != TillState.Shopping || _basket.Count == 0) return;
        var last = _basket[^1];
        _basket.RemoveAt(_basket.Count - 1);
        RemoveBasketBody(last.Cargo);
        last.Pack.QueueFree();
        if (_basket.Count == 0)
        {
            if (_loadedTrolley != _heldTrolley && _loadedTrolley != null) _loadedTrolley.Handle.Prompt = "Взять тележку";
            _loadedTrolley = null;
            _returnItem.SetPresentationEnabled(false);
        }
        else _returnItem.Prompt = "Вернуть на полку — " + ItemTitle(_basket[^1].Id);
        CartChanged();
        Hint($"{ItemTitle(last.Id)} снова на полке. В тележке на {BasketTotal()} ₽.");
    }

    private int[] CartItems() => _tillState == TillState.Paying ? [] : _basket.Select(p => p.Id).ToArray();

    private void LoadCart(int[] ids)
    {
        ResetCheckout();
        foreach (int id in ids.Take(BasketLimit)) PutInBasket(_trolleys[0], id);
        if (_loadedTrolley is not null) _loadedTrolley.Handle.Prompt = "Взять свою тележку";
    }

    // One tyre, metal hub, eccentric recess, coloured hub cap and upright per
    // wheel, animated as a single draw. Travel is measured at each swivel pin:
    // inside wheels turn more slowly on a bend and reverse when backing up.
    private const int WheelParts = 5;
    private static readonly Basis WheelAxle = new(Vector3.Back, -Mathf.Pi / 2);
    private void AnimateCasters(Trolley cart, Transform3D before, float dt)
    {
        static bool CrossedJoint(Vector3 a, Vector3 b) =>
            // Same grid origin and pitch as ShellFinishes.
            Mathf.FloorToInt((a.X + 4.19f) / (8.38f / 16)) != Mathf.FloorToInt((b.X + 4.19f) / (8.38f / 16))
            || Mathf.FloorToInt((a.Z + 4.49f) / (9.14f / 18)) != Mathf.FloorToInt((b.Z + 4.49f) / (9.14f / 18));
        var after = cart.Body.Transform;
        var local = after.Basis.Transposed();
        for (int i = 0; i < Casters.Length; i++)
        {
            var pivot = Casters[i];
            var oldPoint = before * pivot;
            var point = after * pivot;
            var travel = local * (point - oldPoint);
            var length = travel.Length();
            if (length > .0001f)
            {
                var wanted = Mathf.Atan2(-travel.X, -travel.Z);
                var turn = Mathf.AngleDifference(cart.Swivel[i], wanted);
                if (Mathf.Abs(turn) > Mathf.Pi * .5f) turn -= Mathf.Sign(turn) * Mathf.Pi;
                cart.Swivel[i] += Mathf.Clamp(turn, -16 * dt, 16 * dt);
                if (_groutCooldown <= 0 && length > .13f * dt && CrossedJoint(oldPoint, point)
                    && DisplayServer.GetName() != "headless")
                {
                    _wheelClick.Position = point;
                    _wheelClick.VolumeDb = -29 + Mathf.Min(8, length / dt * 3) + _basket.Count * .35f;
                    _wheelClick.PitchScale = 1.03f + i * .036f - _basket.Count * .022f;
                    _wheelClick.Play();
                    _groutCooldown = .065f;
                }
            }
            var fork = new Basis(Vector3.Up, cart.Swivel[i]);
            cart.Roll[i] = Mathf.Wrap(cart.Roll[i] + travel.Dot(fork.Z) / .05f, -Mathf.Pi, Mathf.Pi);
            var spin = fork * new Basis(Vector3.Right, cart.Roll[i]);
            void Piece(int index, Basis basis, Vector3 at, float radius, float width) =>
                cart.Wheels.SetInstanceTransform(i * WheelParts + index,
                    new(basis * Basis.FromScale(new Vector3(radius, width, radius)), at));
            Piece(0, spin * WheelAxle, pivot, .05f, .031f);
            Piece(1, spin * WheelAxle, pivot, .032f, .034f);
            Piece(2, spin * WheelAxle, pivot + spin.Y * .021f, .0055f, .035f);
            Piece(3, spin * WheelAxle, pivot, .012f, .038f);
            Piece(4, fork, pivot + Vector3.Up * .068f, .013f, .044f);
        }
    }

    private static AudioStreamWav TileJointSound()
    {
        // Two soft impulses of a rubber wheel on the edges of a recessed joint.
        const int rate = 22050;
        var pcm = new byte[rate / 5 * 2];
        var random = new Random(41);
        for (int i = 0; i < pcm.Length / 2; i++)
        {
            var t = (double)i / rate;
            var edge = t < .016 ? t : t - .016;
            var rubber = Math.Sin(t * Math.Tau * 164) * Math.Exp(-t * 39);
            var bearing = Math.Sin(t * Math.Tau * 834) * Math.Exp(-t * 27);
            var click = (random.NextDouble() - .5) * Math.Exp(-edge * 180);
            var sample = (short)(rubber * 11500 + bearing * 2300 + click * 14800);
            pcm[i * 2] = (byte)sample;
            pcm[i * 2 + 1] = (byte)(sample >> 8);
        }
        return new AudioStreamWav { MixRate = rate, Format = AudioStreamWav.FormatEnum.Format16Bits, Data = pcm };
    }

    private void MoveCart(float dt, FirstPersonController player, Vector3 feet)
    {
        if (dt <= 0) return;
        dt = Mathf.Min(dt, .05f);
        _groutCooldown -= dt;
        if (_heldTrolley is not { } held)
        {
            SettleBasket(dt, Vector3.Zero, 0);
            return;
        }
        var cart = held.Body;
        var flat = new Vector3(feet.X, 0, feet.Z);
        var fromPlayer = cart.Position - flat;
        if (Math.Abs(feet.Y) > 1 || Math.Abs(feet.X) > 4.15f || Math.Abs(feet.Z) > 4.45f
            || fromPlayer.LengthSquared() > 1.8f * 1.8f || Input.IsActionJustPressed("carry_place"))
        {
            ReleaseCart();
            Hint("Тележка осталась на месте.");
            return;
        }
        var load = _tillState == TillState.Shopping
            ? .3f * _basket.Count / BasketLimit + .7f * Mathf.Min(1, _basketMass / 5f) : 0;
        player.HoldPaceScale(.85f - .15f * load);
        var before = cart.Transform;
        var dir = GlobalBasis.Inverse() * -player.GlobalBasis.Z;
        var heading = Mathf.Atan2(-dir.X, -dir.Z);
        var yaw = cart.Rotation.Y;
        var yawError = Mathf.AngleDifference(yaw, heading);
        var maxRate = 3.55f - load * .83f;
        _cartYawRate = Mathf.MoveToward(_cartYawRate, Mathf.Clamp(yawError * 8, -maxRate, maxRate), (23f - load * 7f) * dt);
        var turnLimit = Mathf.Min(.067f, Mathf.Abs(_cartYawRate * dt));
        var orientation = new Basis(Vector3.Up, yaw + Mathf.Clamp(yawError, -turnLimit, turnLimit));

        // Move along an arc around the pusher rather than cutting across the
        // capsule when the player turns sharply. Damped tracking preserves the
        // small overrun of a loaded basket without slowing the camera.
        var radial = Mathf.Atan2(-fromPlayer.X, -fromPlayer.Z);
        var orbit = radial + Mathf.Clamp(Mathf.AngleDifference(radial, heading), -.34f, .34f);
        var gap = flat - new Basis(Vector3.Up, orbit).Z * .92f - cart.Position;
        var walking = GlobalBasis.Inverse() * player.Velocity;
        walking.Y = 0;
        var oldVelocity = _cartVelocity;
        var desired = (gap * 10 + walking * .74f).LimitLength(4.5f);
        var speed = oldVelocity.MoveToward(desired, (21f - 6f * load) * dt);
        var move = (speed * dt).LimitLength(.13f);
        if (move.LengthSquared() > 1e-9f || Mathf.Abs(yawError) > .0001f)
        {
            var step = SweepTrolley(before, orientation, move, flat, player.BodyRadius);
            TryCartImpact(before, move, step, speed);
            cart.Transform = step;
            _cartVelocity = (step.Origin - before.Origin) / dt;
            if (step != before) AnimateCasters(held, before, dt);
            if (held == _loadedTrolley && _tillState == TillState.Shopping)
                _returnItem.Transform = step.TranslatedLocal(Vector3.Up * .78f);
        }
        else _cartVelocity = Vector3.Zero;
        var actualTurn = before.Basis.Z.SignedAngleTo(cart.Basis.Z, Vector3.Up);
        SettleBasket(dt, _cartVelocity, actualTurn / dt);
    }

    private Transform3D SweepTrolley(Transform3D start, Basis desired, Vector3 motion, Vector3 feet, float playerRadius)
    {
        var space = GetWorld3D().DirectSpaceState;
        var query = _cartSweep;
        var half = TrolleyVolume * .5f;
        float Clearance(Basis turn, Vector3 centre)
        {
            var d = (turn.Transposed() * (feet - centre)).Abs() - half;
            return new Vector2(Mathf.Max(d.X, 0), Mathf.Max(d.Z, 0)).Length();
        }
        var currentGap = Clearance(start.Basis, start.Origin);
        bool Clear(Basis turn, Vector3 at)
        {
            var extent = turn.X.Abs() * half.X + turn.Z.Abs() * half.Z;
            if (Mathf.Abs(at.X) + extent.X > 4.14f || Mathf.Abs(at.Z) + extent.Z > 4.44f) return false;
            // Contact left by MoveAndSlide may be tighter than the target
            // gap. Allow the wheels to roll away from it, never into it.
            if (Clearance(turn, at) < Mathf.Min(currentGap - .00001f, playerRadius + .01f)) return false;
            query.Motion = Vector3.Zero;
            query.Transform = GlobalTransform * new Transform3D(turn, at + TrolleyMiddle);
            var hit = space.IntersectShape(query, 1);
            using var owner = (global::Godot.Collections.Array)hit;
            return hit.Count == 0;
        }
        // At most 3.84 degrees per tick. Test the corner arc as well as the
        // endpoint, then sweep the full oriented volume through the translation.
        var basis = desired;
        if (!Clear(basis, start.Origin) ||
            (!basis.IsEqualApprox(start.Basis) && !Clear(start.Basis.Slerp(basis, .5f), start.Origin)))
            basis = start.Basis;
        Vector3 Slide(Vector3 shift)
        {
            if (shift.LengthSquared() < 1e-9f) return Vector3.Zero;
            query.Transform = GlobalTransform * new Transform3D(basis, start.Origin + TrolleyMiddle);
            query.Motion = GlobalBasis * shift;
            var fractions = space.CastMotion(query);
            if (fractions.Length < 2) return Vector3.Zero;
            var travel = shift * fractions[0];
            return Clear(basis, start.Origin + travel) ? travel : Vector3.Zero;
        }
        var step = Slide(motion);
        if ((step - motion).LengthSquared() > 1e-8f)
        {
            var x = Slide(new(motion.X, 0, 0));
            var z = Slide(new(0, 0, motion.Z));
            if (x.LengthSquared() > step.LengthSquared()) step = x;
            if (z.LengthSquared() > step.LengthSquared()) step = z;
        }
        return new(basis, start.Origin + step);
    }
}
