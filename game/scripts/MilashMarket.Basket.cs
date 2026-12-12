using Godot;
using System.Collections.Generic;

namespace Urman.Godot;

public partial class MilashMarket
{
    // One stationary, isolated physics space for the only cart with shopping in it.
    // Its unrotated axes are the moving trolley's local axes. We never teleport a
    // container through a stack of dynamic bodies when steering or changing zones.
    private const uint BasketLayer = 1u << 29;
    private const float BasketFloor = .422f, BasketLid = .805f;
    private Node3D? _basketSpace;
    private float _basketMass, _basketYaw, _basketGravityScale, _impactCooldown;
    private Vector3 _basketVelocity;
    private readonly Dictionary<int, Shape3D> _basketShapes = new();

    private sealed record Cargo(RigidBody3D Body, Vector3 Center, Vector3 Size, string Sound)
    {
        internal Vector3 PreviousVelocity;
        internal Transform3D PackPose => Body.Transform.TranslatedLocal(-Center);
        internal Aabb Bounds => Body.Transform * new Aabb(Size * -.5f, Size);
    }

    private Node3D BuildBasketPhysics()
    {
        var space = new Node3D { Name = "BasketPhysics", TopLevel = true };
        AddChild(space);
        space.GlobalTransform = new(Basis.Identity, GlobalPosition + Vector3.Down * 50);
        var cage = new StaticBody3D
        {
            Name = "WireCage", CollisionLayer = BasketLayer, CollisionMask = BasketLayer,
            PhysicsMaterialOverride = new PhysicsMaterial { Friction = .72f, Bounce = .025f }
        };
        space.AddChild(cage);
        void Wall(Vector3 size, Vector3 at, Basis basis) => cage.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = size, Margin = .001f }, Transform = new(basis, at)
        });
        // The basket flares by 26 mm sideways and 55 mm end-to-end per side.
        // Overlap the corners. A hidden stop just over the lip catches rebounds.
        Wall(new(.58f, .08f, .78f), new(0, BasketFloor - .04f, 0), Basis.Identity);
        Wall(new(.58f, .08f, .78f), new(0, BasketLid + .04f, 0), Basis.Identity);
        foreach (float s in new[] { -1f, 1f })
        {
            Wall(new(.08f, .52f, .78f), new(.255f * s, .60f, 0),
                new Basis(Vector3.Back, -s * Mathf.Atan(.026f / .367f)));
            Wall(new(.58f, .52f, .08f), new(0, .60f, .32f * s),
                new Basis(Vector3.Right, s * Mathf.Atan(.055f / .367f)));
        }
        // The game uses a stronger gravity for the player than for groceries.
        var gravity = ProjectSettings.GetSetting("physics/3d/default_gravity", 9.81f).AsSingle();
        _basketGravityScale = 9.81f / Mathf.Max(gravity, .1f);
        _basketVelocity = _cartVelocity;
        return space;
    }

    private Cargo AddBasketBody(int id, bool dropping)
    {
        var space = _basketSpace ??= BuildBasketPhysics();
        var stock = MilashStock.Get(id);
        var mesh = ProductMesh(id);
        var bounds = mesh.GetAabb();
        var size = bounds.Size;
        // Give the thinnest stationery a stable contact surface even when edge-on.
        size.Z = Mathf.Max(.010f, size.Z);
        bool profiled = stock.Shape is "r" or "p";
        if (!_basketShapes.TryGetValue(id, out var shape))
        {
            // Use the physical bottle shoulders, tapered seals and can rims from
            // the same imported geometry as the visible package. Cache per SKU.
            shape = profiled ? mesh.CreateConvexShape() : new BoxShape3D { Size = size };
            shape.Margin = .001f;
            _basketShapes.Add(id, shape);
        }
        var (friction, bounce, damping, sound) = stock.Shape switch
        {
            "p" => (.83f, .015f, 4.1f, "paper_open"),
            "f" => (.56f, .035f, 2.8f, "paper_open"),
            "r" => (.36f, .11f, 1.15f, stock.Model.StartsWith("11-tins-", System.StringComparison.Ordinal)
                ? "metal_rattle" : "wood_tap"),
            _ => (.61f, .055f, 2.1f, "wood_tap")
        };
        var body = new RigidBody3D
        {
            Name = "Pack" + _basket.Count, CollisionLayer = BasketLayer, CollisionMask = BasketLayer,
            Mass = Mathf.Max(.01f, stock.Grams * .001f), GravityScale = _basketGravityScale,
            PhysicsMaterialOverride = new PhysicsMaterial { Friction = friction, Bounce = bounce },
            LinearDamp = damping * .24f, AngularDamp = damping, ContinuousCd = true,
            MaxContactsReported = 8, ContactMonitor = true,
            Transform = BasketDropPose(size, dropping, stock.Shape == "f")
        };
        body.AddChild(new CollisionShape3D { Shape = shape, Position = profiled ? -bounds.GetCenter() : Vector3.Zero });
        space.AddChild(body);
        if (dropping)
        {
            float side = _basket.Count % 2 == 0 ? 1 : -1;
            body.LinearVelocity = new(.055f * side, -.37f, -.07f);
            body.AngularVelocity = new(-.46f, .22f * side, -.25f * side);
        }
        _basketMass += body.Mass;
        return new(body, bounds.GetCenter(), size, sound);
    }

    // Even six of the largest stock meshes fit upright in a 2 x 3 arrangement.
    // Use this for restored carts and only as a last resort if a fallen bottle
    // and a tall stack together leave no collision-free place for an addition.
    private static Vector3 BasketSlot(int i, float y) =>
        new(i % 2 == 0 ? -.099f : .099f, y, (i / 2 - 1) * .163f);

    private Transform3D BasketDropPose(Vector3 size, bool dropping, bool flat)
    {
        float resting = BasketFloor + size.Y * .5f + .003f;
        if (!dropping) return new(Basis.Identity, BasketSlot(_basket.Count, resting));
        Span<Aabb> occupied = stackalloc Aabb[BasketLimit];
        for (int i = 0; i < _basket.Count; i++) occupied[i] = _basket[i].Cargo.Bounds.Grow(.006f);
        // Consider the actual, possibly tipped pile. Try flat goods face up.
        for (int attempt = flat ? 0 : 1; attempt <= 1; attempt++)
        {
            var facing = attempt == 0 ? new Basis(Vector3.Right, -Mathf.Pi * .5f) : Basis.Identity;
            var extent = (facing * size).Abs() * .5f;
            int slot = -1;
            float best = BasketLid - 2 * extent.Y - .004f;
            for (int i = 0; i < BasketLimit; i++)
            {
                var point = BasketSlot((i + _basket.Count) % BasketLimit, 0);
                if (Mathf.Abs(point.Z) + extent.Z > .248f) continue;
                float baseY = BasketFloor;
                for (int j = 0; j < _basket.Count; j++)
                {
                    var box = occupied[j];
                    if (point.X - extent.X < box.End.X && point.X + extent.X > box.Position.X
                        && point.Z - extent.Z < box.End.Z && point.Z + extent.Z > box.Position.Z)
                        baseY = Mathf.Max(baseY, box.End.Y);
                }
                if (baseY >= best) continue;
                best = baseY;
                slot = (i + _basket.Count) % BasketLimit;
                if (best <= BasketFloor) break;
            }
            if (slot >= 0)
                return new(facing, BasketSlot(slot, Mathf.Min(best + .212f + extent.Y, BasketLid - extent.Y - .004f)));
        }
        for (int i = 0; i < _basket.Count; i++)
        {
            var item = _basket[i];
            var cargo = item.Cargo;
            cargo.Body.Transform = new(Basis.Identity, BasketSlot(i, BasketFloor + cargo.Size.Y * .5f + .003f));
            cargo.Body.LinearVelocity = cargo.Body.AngularVelocity = cargo.PreviousVelocity = Vector3.Zero;
            item.Pack.Transform = cargo.PackPose;
        }
        return new(Basis.Identity, BasketSlot(_basket.Count, BasketLid - size.Y * .5f - .004f));
    }

    private void SettleBasket(float dt, Vector3 velocity, float yawRate)
    {
        if (_basketSpace == null || _loadedTrolley == null || _tillState != TillState.Shopping) return;
        // Express translation, Euler, centrifugal and Coriolis acceleration in
        // the cart frame. Measure the turn actually allowed by the aisle sweep.
        var acceleration = _loadedTrolley.Body.Basis.Transposed() * ((velocity - _basketVelocity) / dt);
        var omega = Vector3.Up * yawRate;
        var alpha = Vector3.Up * Mathf.Clamp((yawRate - _basketYaw) / dt, -34, 34);
        _basketVelocity = velocity;
        _basketYaw = yawRate;
        _impactCooldown -= dt;
        foreach (var item in _basket)
        {
            var cargo = item.Cargo;
            var body = cargo.Body;
            var v = body.LinearVelocity;
            var r = body.Position;
            var inertia = -acceleration - alpha.Cross(r) - omega.Cross(omega.Cross(r)) - 2f * omega.Cross(v);
            if (inertia.LengthSquared() > .015f)
                body.ApplyCentralForce(inertia.LimitLength(17f) * body.Mass);
            item.Pack.Transform = cargo.PackPose;
            var hit = (v - cargo.PreviousVelocity).Length();
            cargo.PreviousVelocity = v;
            if (hit < .5f || _impactCooldown > 0 || body.GetContactCount() == 0) continue;
            var level = -31f + Mathf.Min(12, hit * 4 + body.Mass * 3);
            UiFoley.PlayWorld(this, item.Pack.GlobalPosition, cargo.Sound, level, 4f, 1f);
            _impactCooldown = .105f;
        }
    }

    private void RemoveBasketBody(Cargo cargo)
    {
        if (_basket.Count == 0) { StopBasketPhysics(); return; }
        _basketMass -= cargo.Body.Mass;
        cargo.Body.QueueFree();
        _basketSpace?.RemoveChild(cargo.Body);
    }

    private void StopBasketPhysics()
    {
        if (_basketSpace == null) return;
        // Remove the entire simulation from the world immediately. A session
        // change can rebuild the saved cart before queued frees run this frame.
        _basketSpace.QueueFree();
        RemoveChild(_basketSpace);
        _basketSpace = null;
        _basketVelocity = Vector3.Zero;
        _basketMass = _basketYaw = _impactCooldown = 0;
    }
}
