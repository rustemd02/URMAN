using Godot;
using System;
using System.Collections.Generic;

namespace Urman.Godot;

public partial class MilashMarket
{
    // One stationary, isolated physics space for the only cart with shopping in it.
    // Its unrotated axes are the moving trolley's local axes. We never teleport a
    // container through a stack of dynamic bodies when steering or changing zones.
    private const uint BasketLayer = 1u << 29;
    // Keep 5 mm stationery and can seams large relative to the engine's contact
    // tolerance. Time and mass stay in seconds and kg; all lengths, linear forces,
    // gravity and velocities inside the isolated simulation use this same scale.
    private const float PhysicsScale = 6f;
    private const float BasketFloor = .423f, BasketLid = .84f;
    private Node3D? _basketSpace;
    private float _basketMass, _basketYaw, _basketGravityScale, _impactCooldown;
    private Vector3 _basketVelocity, _inertia;
    private readonly Dictionary<int, Shape3D> _basketShapes = new();

    private sealed record Cargo(RigidBody3D Body, Vector3 Center, Vector3 Size, string Sound)
    {
        internal Vector3 PreviousVelocity, ShelfNormal;
        internal Transform3D PickupStart;
        internal float Clearance, Flight, Elapsed;
        internal Transform3D Pose => new(Body.Basis, Body.Position / PhysicsScale);
        internal Transform3D PackPose => Pose.TranslatedLocal(-Center);
        internal Aabb Bounds => Pose * new Aabb(Size * -.5f, Size);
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
            Shape = new BoxShape3D { Size = size * PhysicsScale, Margin = .005f }, Transform = new(basis, at * PhysicsScale)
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
        _basketGravityScale = 9.81f * PhysicsScale / Mathf.Max(gravity, .1f);
        _basketVelocity = _cartVelocity;
        return space;
    }

    private Cargo? AddBasketBody(int id, bool dropping, int? returnSlot = null)
    {
        var space = _basketSpace ??= BuildBasketPhysics();
        var stock = MilashStock.Get(id);
        var mesh = ProductMesh(id);
        var bounds = mesh.GetAabb();
        var size = bounds.Size;
        // Give the thinnest stationery a stable contact surface even when edge-on.
        size.Z = Mathf.Max(.006f, size.Z);
        var pose = BasketDropPose(size, dropping, stock.Shape, returnSlot ?? _basket.Count);
        if (!pose.HasValue) return null;
        bool profiled = stock.Shape is "r" or "p" || id is 22 or >= 28 and <= 33 or >= 40 and <= 45 or 98 or 101 or 102 or 103;
        if (!_basketShapes.TryGetValue(id, out var shape))
        {
            // Use the physical bottle shoulders, tapered seals and can rims from
            // the same imported geometry as the visible package. Cache per SKU.
            if (profiled && mesh.CreateConvexShape() is { } hull)
            {
                var points = hull.Points;
                for (int i = 0; i < points.Length; i++)
                    points[i] = (points[i] - bounds.GetCenter()) * PhysicsScale;
                hull.Points = points;
                shape = hull;
            }
            else shape = new BoxShape3D { Size = size * PhysicsScale };
            shape.Margin = .004f;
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
            Transform = new(pose.Value.Basis, pose.Value.Origin * PhysicsScale)
        };
        body.AddChild(new CollisionShape3D { Shape = shape });
        space.AddChild(body);
        if (dropping)
        {
            float side = _basket.Count % 2 == 0 ? 1 : -1;
            body.LinearVelocity = new Vector3(.033f * side, -.24f, -.037f) * PhysicsScale;
            body.AngularVelocity = new(-.46f, .22f * side, -.25f * side);
        }
        _basketMass += body.Mass;
        return new(body, bounds.GetCenter(), size, sound);
    }

    // A save contains SKUs only. This deterministic layout is used exclusively
    // on load and to place scanned goods in the emptied trolley. Nothing gets rearranged.
    private static Vector3 BasketSlot(int i, float y) =>
        new(i % 2 == 0 ? -.099f : .099f, y, (i / 2 - 1) * .163f);

    private Transform3D? BasketDropPose(Vector3 size, bool dropping, string kind, int slot)
    {
        if (!dropping)
            return new Transform3D(Basis.Identity, BasketSlot(slot, BasketFloor + size.Y * .5f + .003f));
        Span<Aabb> pile = stackalloc Aabb[BasketLimit];
        for (int i = 0; i < _basket.Count; i++) pile[i] = _basket[i].Cargo.Bounds.Grow(.005f);

        // A bounded search for an unobstructed drop column. Keep cans and bottles
        // upright if possible. Prefer lying cards and soft, thin packets face up.
        var flat = new Basis(Vector3.Right, -Mathf.Pi * .5f);
        var sideways = new Basis(Vector3.Up, Mathf.Pi * .5f);
        bool faceUp = kind == "f" || kind == "p" && size.Z < size.Y * .38f;
        Span<Basis> options = stackalloc Basis[] { faceUp ? flat : Basis.Identity,
            faceUp ? Basis.Identity : flat, sideways, sideways * flat, new Basis(Vector3.Back, Mathf.Pi * .5f) };
        var preferred = BasketSlot(_basket.Count, 0);
        float score = float.PositiveInfinity;
        Transform3D? best = null;
        for (int turn = 0; turn < options.Length; turn++)
        {
            var facing = options[turn];
            var half = (facing * size).Abs() * .5f;
            // Keep the entire footprint inside the narrow bottom of the cage.
            float roomX = .197f - half.X, roomZ = .246f - half.Z;
            if (roomX < 0 || roomZ < 0) continue;
            for (int sample = -1; sample < 13 * 17; sample++)
            {
                float x = sample < 0 ? Mathf.Clamp(preferred.X,-roomX,roomX) : roomX * (sample % 13 - 6) / 6;
                float z = sample < 0 ? Mathf.Clamp(preferred.Z,-roomZ,roomZ) : roomZ * (sample / 13 - 8) / 8;
                var bottom = BasketFloor;
                for (int j = 0; j < _basket.Count; j++)
                {
                    var box = pile[j];
                    if (x - half.X < box.End.X && x + half.X > box.Position.X
                        && z - half.Z < box.End.Z && z + half.Z > box.Position.Z)
                        bottom = Mathf.Max(bottom, box.End.Y);
                }
                var headroom = BasketLid - bottom - 2*half.Y - .007f;
                if (headroom < .004f) continue;
                float rank = bottom + .036f * turn + .095f * (Mathf.Abs(preferred.X-x) + Mathf.Abs(preferred.Z-z));
                if (rank >= score) continue;
                score = rank;
                best = new Transform3D(facing, new Vector3(x,bottom + half.Y + Mathf.Min(.15f,headroom),z));
            }
            if (score <= BasketFloor + .035f) break;
        }
        return best;
    }

    // First clear the shelf horizontally, then arc above the wire rim.
    // The local physics body reserves the landing space until release.
    private bool CarryFromShelf(Purchase item, float dt)
    {
        var cargo = item.Cargo;
        if (cargo.Flight <= 0) return false;
        cargo.Elapsed += dt;
        float t = cargo.Elapsed / cargo.Flight;
        if (t >= 1)
        {
            cargo.Flight = 0;
            cargo.Body.Freeze = false;
            cargo.Body.LinearVelocity = new Vector3(.026f,-.27f,-.042f)*PhysicsScale;
            cargo.Body.AngularVelocity = new(-.46f,.19f,-.25f);
            return false;
        }
        var cart = _loadedTrolley!.Body.Transform;
        var end = cart*cargo.PackPose;
        var start = cargo.PickupStart;
        var a = start*cargo.Center;
        var b = end*cargo.Center;
        float across = Mathf.SmoothStep(.22f,.84f,t);
        var at = a + cargo.ShelfNormal*(cargo.Clearance * Mathf.SmoothStep(0,.27f,t));
        at = at.Lerp(b,across);
        float top = Mathf.Max(a.Y+.036f,1.02f+cargo.Size.Length()*.36f);
        at.Y = a.Y+(top-a.Y)*Mathf.SmoothStep(.23f,.58f,t) - (top-b.Y)*Mathf.SmoothStep(.76f,1,t);
        var pose = new Transform3D(start.Basis.Slerp(end.Basis,across),at);
        item.Pack.Transform = cart.AffineInverse()*pose.TranslatedLocal(-cargo.Center);
        return true;
    }

    private void SettleBasket(float dt, Vector3 velocity, float yawRate)
    {
        if (_basketSpace == null || _loadedTrolley == null) return;
        // Express translation, Euler, centrifugal and Coriolis acceleration in
        // the cart frame. Measure the turn actually allowed by the aisle sweep.
        var acceleration = _loadedTrolley.Body.Basis.Transposed() * ((velocity - _basketVelocity) / dt);
        // Filter one-tick impulses when a caster meets an obstacle, without
        // suppressing the lateral load of a sustained turn.
        _inertia = _inertia.Lerp(acceleration.LimitLength(15f), 1 - Mathf.Exp(-21 * dt));
        var omega = Vector3.Up * yawRate;
        var alpha = Vector3.Up * Mathf.Clamp((yawRate - _basketYaw) / dt, -34, 34);
        _basketVelocity = velocity;
        _basketYaw = yawRate;
        _impactCooldown -= dt;
        foreach (var item in _basket)
        {
            if (CarryFromShelf(item,dt)) continue;
            var cargo = item.Cargo;
            var body = cargo.Body;
            var v = body.LinearVelocity / PhysicsScale;
            var r = body.Position / PhysicsScale;
            var inertia = -_inertia - alpha.Cross(r) - omega.Cross(omega.Cross(r)) - 2f * omega.Cross(v);
            if (inertia.LengthSquared() > .015f)
                body.ApplyCentralForce(inertia.LimitLength(12f) * (body.Mass * PhysicsScale));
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
        _basketVelocity = _inertia = Vector3.Zero;
        _basketMass = _basketYaw = _impactCooldown = 0;
    }
}
