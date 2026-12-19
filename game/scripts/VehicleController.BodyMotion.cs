using System;
using Godot;

namespace Urman.Godot;

/// <summary>
/// Presentation-only body motion of the Niva: the shell rolls out of a corner,
/// squats under throttle, dives under the brake and rides the bumps on soft
/// springs, while the wheels stay on the ground. No physics, save or collision
/// role: the kinematic owner and its hull never see these angles.
/// </summary>
public partial class VehicleController
{
    // Tuning. Angles are radians per (m/s²); springs are stiffness / damping.
    private const float BodyRollPerLateralG = .0075f;
    private const float BodyRollMax = .055f;
    private const float BodyPitchPerForwardG = .0075f;
    private const float BodyPitchMax = .04f;
    private const float BodySpring = 85f;
    private const float BodyDamping = 8.5f;
    private const float BodyHeaveSpring = 120f;
    private const float BodyHeaveDamping = 9f;
    private const float BodyBumpHeight = .011f;
    private const float BodyPivotHeight = .36f;
    private const float DriverViewFollow = .55f;

    private float _bodyRoll, _bodyRollRate, _bodyPitchAngle, _bodyPitchRate, _bodyHeave, _bodyHeaveRate;
    private float _bodyLastSpeed;
    private Vector3[]? _wheelRest;
    private bool _suspensionAtRest;
    private readonly float[] _roadHeight = new float[4], _roadTarget = new float[4];
    private Transform3D _roadSamplePose, _restingShell;
    private float _roadAge;
    private bool _roadSampled;

    // Sample the physical surface, including bridge decks, in chassis space.
    // Never use the previously animated hub positions as the next ray origins.
    private bool FollowRoad(Vector3[] hubs, float delta, out Vector3 tilt)
    {
        tilt = Vector3.Zero;
        if (delta <= 0 || hubs.Length != 4)
        {
            _roadSampled = false;
            Array.Clear(_roadHeight);
            return false;
        }
        var pose = GlobalTransform;
        _roadAge += delta;
        if (!_roadSampled || (pose != _roadSamplePose && (_roadAge >= .08f || Speed == 0f)))
        {
            _roadSamplePose = pose;
            _roadSampled = true;
            _roadAge = 0f;
            var excluded = PlacementExcluded();
            using var excludedOwner = (global::Godot.Collections.Array)excluded;
            using var ray = PhysicsRayQueryParameters3D.Create(Vector3.Zero, Vector3.Down, CollisionMask);
            ray.Exclude = excluded;
            var space = GetWorld3D().DirectSpaceState;
            var minY = Mathf.Cos(FloorMaxAngle);
            for (var i = 0; i < hubs.Length; i++)
            {
                var radius = VehicleWheelGeometry.TreadOuterRadius(hubs[i].Y);
                var contact = pose * (hubs[i] - Vector3.Up * (radius + SafeMargin));
                ray.From = contact + Vector3.Up * .09f;
                ray.To = contact - Vector3.Up * .28f;
                using var hit = space.IntersectRay(ray);
                _roadTarget[i] = hit.Count != 0 && hit["normal"].AsVector3().Y >= minY
                    ? Mathf.Clamp(hit["position"].AsVector3().Y - contact.Y, -.12f, .035f) : 0f;
            }
        }
        var settled = true;
        var centre = (hubs[0] + hubs[1] + hubs[2] + hubs[3]) * .25f;
        float rise = 0, xy = 0, zz = 0, xx = 0, yz = 0;
        for (var i = 0; i < hubs.Length; i++)
        {
            var h = Mathf.MoveToward(_roadHeight[i], _roadTarget[i], .85f * delta);
            _roadHeight[i] = h;
            settled &= h == _roadTarget[i];
            var arm = hubs[i] - centre;
            rise += h;
            xy += arm.X * h;
            yz += arm.Z * h;
            xx += arm.X * arm.X;
            zz += arm.Z * arm.Z;
        }
        // The rectangular axle layout has orthogonal pitch and roll axes.
        tilt = new(-Mathf.Atan(yz / Mathf.Max(zz, .001f)), rise * .25f, Mathf.Atan(xy / Mathf.Max(xx, .001f)));
        return settled;
    }

    /// <summary>Degrees the driver's view leans with the shell (roll, pitch).</summary>
    private Vector2 DriverViewLean => Driver is { ReducedMotion: true }
        ? Vector2.Zero
        : Definition.Kind == VehicleKind.Motorcycle
        ? new(-Mathf.RadToDeg(_motorcycleLean) * DriverViewFollow, 0f)
        : new(Mathf.RadToDeg(_bodyRoll) * DriverViewFollow, Mathf.RadToDeg(_bodyPitchAngle) * DriverViewFollow);

    private Transform3D NivaBodyTransform(float delta)
    {
        if (Definition.Kind != VehicleKind.Niva) return Transform3D.Identity;
        if (_wheelRest is null)
        {
            _wheelRest = new Vector3[_visualWheels.Length];
            for (var index = 0; index < _visualWheels.Length; index++) _wheelRest[index] = _visualWheels[index].Position;
        }
        // A placed, settled car already has all four hubs at their rest offsets.
        if (delta > 0 && _suspensionAtRest && Speed == 0f && GlobalTransform == _roadSamplePose)
            return _restingShell;
        var roadSettled = FollowRoad(_wheelRest, delta, out var road);
        if (delta <= 0)
        {
            // Placement and restore are discontinuities, not sudden braking.
            _bodyLastSpeed = Speed;
            _bodyRoll = _bodyPitchAngle = _bodyHeave = 0f;
            _bodyRollRate = _bodyPitchRate = _bodyHeaveRate = 0f;
        }
        else
        {
            var dt = Math.Min(delta, .05f);
            var yawRate = _mechanics?.YawRate ?? -Speed / Definition.WheelBase * Mathf.Tan(_steering);
            var lateral = yawRate * Speed;
            var forward = Mathf.Clamp((Speed - _bodyLastSpeed) / dt, -12f, 12f);
            _bodyLastSpeed = Speed;
            var rollTarget = Mathf.Clamp(-lateral * BodyRollPerLateralG, -BodyRollMax, BodyRollMax);
            var pitchTarget = Mathf.Clamp(forward * BodyPitchPerForwardG, -BodyPitchMax, BodyPitchMax);
            // Road texture: two incommensurate waves over distance, louder with speed.
            var pace = Mathf.Clamp(Math.Abs(Speed) / 5f, 0f, 1f);
            var heaveTarget = (Mathf.Sin(TotalTravelMetres * 1.7f) * .6f + Mathf.Sin(TotalTravelMetres * 4.3f + 1.1f) * .4f)
                * BodyBumpHeight * pace;
            pitchTarget += Mathf.Sin(TotalTravelMetres * 2.6f) * .004f * pace;
            Spring(ref _bodyRoll, ref _bodyRollRate, rollTarget, BodySpring, BodyDamping, dt);
            Spring(ref _bodyPitchAngle, ref _bodyPitchRate, pitchTarget, BodySpring, BodyDamping, dt);
            Spring(ref _bodyHeave, ref _bodyHeaveRate, heaveTarget, BodyHeaveSpring, BodyHeaveDamping, dt);
        }
        _suspensionAtRest = roadSettled && Speed == 0f &&
            Math.Abs(_bodyRoll) + Math.Abs(_bodyPitchAngle) + Math.Abs(_bodyHeave) < .00001f &&
            Math.Abs(_bodyRollRate) + Math.Abs(_bodyPitchRate) + Math.Abs(_bodyHeaveRate) < .0001f;
        if (_suspensionAtRest)
        {
            _bodyRoll = _bodyPitchAngle = _bodyHeave = 0f;
            _bodyRollRate = _bodyPitchRate = _bodyHeaveRate = 0f;
        }
        var rotation = new Basis(Vector3.Right, _bodyPitchAngle + road.X) * new Basis(Vector3.Back, _bodyRoll + road.Z);
        var pivot = new Vector3(0f, BodyPivotHeight, 0f);
        var body = new Transform3D(rotation, pivot - rotation * pivot + Vector3.Up * (_bodyHeave + road.Y));
        if (_suspensionAtRest) _restingShell = body;
        // Wheels are children of the shell; put them back on the road.
        var inverse = body.AffineInverse();
        // The rigid wheel envelope rides above the road by SafeMargin.
        // Take up that clearance in the displayed suspension, in chassis
        // space before cancelling shell roll. Keep the physics pivots fixed.
        var tyreDrop = Vector3.Down * SafeMargin;
        for (var index = 0; index < _visualWheels.Length; index++)
            _visualWheels[index].Position = inverse * (_wheelRest[index] + tyreDrop
                + Vector3.Up * (_roadSampled ? _roadHeight[index] : 0f));
        return body;
    }

    private static void Spring(ref float value, ref float rate, float target, float stiffness, float damping, float dt)
    {
        rate += ((target - value) * stiffness - rate * damping) * dt;
        value += rate * dt;
    }
}
