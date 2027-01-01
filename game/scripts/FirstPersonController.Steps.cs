using Godot;

namespace Urman.Godot;

public partial class FirstPersonController
{
    // Ordinary human risers, including the FAP's .12/.13m steps. This is a
    // collision-tested movement path; it adds no ramp or destination snap.
    internal const float MaximumStepHeight = .22f;
    internal const float StepClearance = .008f;
    private KinematicCollision3D _stepObstacle = null!;
    private KinematicCollision3D _stepSweep = null!;
    private KinematicCollision3D _stepLanding = null!;
    private global::Godot.Collections.Array<Rid> _stepRayExclude = null!;
    private ulong _lastStepFrame;
    private float _stepEyeDrop;
    private float _stepEyeSpeed;
    private float _stepBlendTime;

    private void RecordStepTravel(float rise, bool climbed)
    {
        // Use the resolved travel, including descent via floor snap. Neither
        // ordinary terrain grades nor landings after a jump start a blend.
        if (Mathf.Abs(rise) > MaximumStepHeight + StepClearance) return;
        if (climbed || Mathf.Abs(rise) > .035f) _stepBlendTime = .22f;
        if (_stepBlendTime <= 0f) return;
        _stepEyeDrop = Mathf.Clamp(_stepEyeDrop + rise, -.15f, MaximumStepHeight);
    }

    private void SmoothStepHeight(float dt)
    {
        _stepBlendTime = Mathf.Max(0f, _stepBlendTime-dt);
        if (_stepEyeDrop == 0f && _stepEyeSpeed == 0f) return;
        // Exact critically damped response. Each new riser keeps the vertical
        // velocity of the previous one, instead of restarting at a fixed speed.
        float rate = ReducedMotion ? 16f : 20f;
        float decay = Mathf.Exp(-rate * dt);
        float change = (rate * _stepEyeDrop - _stepEyeSpeed) * dt;
        _stepEyeDrop = (_stepEyeDrop + change) * decay;
        _stepEyeSpeed = (_stepEyeSpeed + rate * change) * decay;
        if ((_stepEyeDrop < 0 && IsCrouching && !CanStandAt(GlobalPosition))
            || (Mathf.Abs(_stepEyeDrop) < .00025f && Mathf.Abs(_stepEyeSpeed) < .004f))
            _stepEyeDrop = _stepEyeSpeed = 0f;
    }
    internal int StepsClimbed { get; private set; }
    internal string LastStepRejection { get; private set; } = string.Empty;
    internal ulong LastStepAttemptFrame { get; private set; }

    private void InitializeStepMotion()
    {
        _stepObstacle = new(); _stepSweep = new(); _stepLanding = new();
        _stepRayExclude = new() { GetRid() };
        // Descending the same ordinary riser uses CharacterBody's floor snap,
        // preserving its existing floor-angle limit and real contact owner.
        FloorSnapLength = Math.Max(FloorSnapLength, MaximumStepHeight);
    }

    private void ResetStepMotion()
    {
        _lastStepFrame = 0;
        _stepEyeDrop = _stepEyeSpeed = _stepBlendTime = 0;
        LastStepRejection = string.Empty;
        LastStepAttemptFrame = 0;
    }

    private bool TryWalkUpStep(float delta)
    {
        var forward = new Vector3(Velocity.X, 0, Velocity.Z) * delta;
        if (forward.LengthSquared() < .000001f || (!IsOnFloor() && Velocity.Y > .05f)
            || _stanceCapsule is null) return false;
        var from = GlobalTransform;
        // A rounded capsule can briefly classify the leading stair edge as a
        // wall. Continue only directly after a verified step with real contact.
        if (!IsOnFloor() && !(_lastStepFrame + 1 == Engine.GetPhysicsFrames()
            && TestMove(from, Vector3.Down * .025f, _stepSweep, .001f, true, 4))) return false;
        if (!TestMove(from, forward, _stepObstacle, .001f, false, 4)) return false;
        var direction = forward.Normalized();
        // A grazing side contact can be reported before the tread. Slide the
        // request along that face and sweep again, including all clearance checks.
        if (!IsSliding && _carryCoordinator is not { HeldItem: not null } and not { ActionInProgress: true }
            && _stepObstacle.GetTravel().LengthSquared() <= .001f * .001f)
        {
            for (var i = 0; i < _stepObstacle.GetCollisionCount(); i++)
            {
                var face = _stepObstacle.GetNormal(i);
                if (Mathf.Abs(face.Y) > .05f || face.Dot(direction) is not (> -.35f and < 0f)
                    || _stepObstacle.GetPosition(i).Y <= from.Origin.Y + MaximumStepHeight) continue;
                forward = forward.Slide(new Vector3(face.X, 0, face.Z).Normalized());
                Velocity = new Vector3(forward.X / delta, Velocity.Y, forward.Z / delta);
                if (!TestMove(from, forward, _stepObstacle, .001f, false, 4)) return false;
                direction = forward.Normalized();
                break;
            }
        }
        var floorNormalY = Mathf.Cos(FloorMaxAngle);
        var riser = -1;
        for (var index = 0; index < _stepObstacle.GetCollisionCount(); index++)
        {
            var normal = _stepObstacle.GetNormal(index);
            if (normal.Y < floorNormalY && normal.Dot(direction) < -.05f) { riser = index; break; }
        }
        if (riser < 0) return false;
        LastStepAttemptFrame = Engine.GetPhysicsFrames();
        LastStepRejection = "no walkable tread within step height";
        var edge = _stepObstacle.GetPosition(riser);
        // Sample inside the riser face: an input-aligned side ray can fall in
        // front of an ordinary tread when the player approaches diagonally.
        var riserNormal = _stepObstacle.GetNormal(riser);
        var treadDirection = new Vector3(-riserNormal.X, 0, -riserNormal.Z).Normalized();
        var side = new Vector3(-treadDirection.Z, 0, treadDirection.X) * Math.Min(.10f, _stanceCapsule.Radius * .3f);
        var highest = float.NegativeInfinity;
        var lowest = float.PositiveInfinity;
        // The surface itself must be walkable under both feet. A steep slope,
        // wall, thin rail or top beyond the height limit cannot become a stair.
        foreach (var depth in new[] { .04f, .18f })
        foreach (var offset in new[] { -side, Vector3.Zero, side })
        {
            var at = edge + treadDirection * depth + offset;
            using var ray = PhysicsRayQueryParameters3D.Create(
                new(at.X, from.Origin.Y + MaximumStepHeight + StepClearance, at.Z),
                new(at.X, from.Origin.Y + .015f, at.Z), CollisionMask, _stepRayExclude);
            // IntersectRay() returns a fresh caller-owned Dictionary; the ray
            // parameters are disposed above and the returned values are already
            // read into locals below, so releasing it changes no tread sample.
            using var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
            if (hit.Count == 0) { LastStepRejection = $"no tread support at {at}; feet {from.Origin}"; return false; }
            if (hit["normal"].AsVector3().Y < floorNormalY)
            { LastStepRejection = $"steep tread support {hit["normal"].AsVector3()} at {at}"; return false; }
            var height = hit["position"].AsVector3().Y - from.Origin.Y;
            highest = Math.Max(highest, height); lowest = Math.Min(lowest, height);
        }
        if (highest > MaximumStepHeight || lowest < .015f || highest - lowest > .025f)
        { LastStepRejection = $"tread height range {lowest:0.000}..{highest:0.000} at {edge}; feet {from.Origin}"; return false; }
        var up = Vector3.Up * (highest + StepClearance);
        LastStepRejection = "ceiling above the step";
        if (TestMove(from, up, _stepSweep, .001f, false, 4)) return false;
        var raised = from; raised.Origin += up;
        LastStepRejection = "body blocked beyond the riser";
        if (TestMove(raised, forward, _stepSweep, .001f, false, 4))
        {
            LastStepRejection = $"body blocked beyond riser by {(_stepSweep.GetCollider() as Node)?.GetPath()} normal {_stepSweep.GetNormal()} travel {_stepSweep.GetTravel()} raised feet {raised.Origin}";
            return false;
        }
        raised.Origin += forward;
        var down = Vector3.Down * (up.Y + .025f);
        LastStepRejection = "no physical landing";
        if (!TestMove(raised, down, _stepLanding, .001f, false, 4)) return false;
        var landed = raised.Origin + _stepLanding.GetTravel();
        var rise = landed.Y - from.Origin.Y;
        if (rise <= .001f || rise > MaximumStepHeight + StepClearance
            || _stepLanding.GetNormal().Y <= .05f) return false;
        LastStepRejection = "carried object has no clear step path";
        if (_carryCoordinator?.CanCarryThroughStep(up, forward, _stepLanding.GetTravel()) == false) return false;

        // Execute those same three swept segments with the real character.
        // Horizontal travel remains exactly the input distance for this tick.
        var walkingVelocity = Velocity;
        MoveAndCollide(up, false, .001f, false, 4);
        if (GlobalPosition.Y < from.Origin.Y + up.Y - .003f) return false;
        MoveAndCollide(forward, false, .001f, false, 4);
        MoveAndCollide(down, false, .001f, false, 4);
        Velocity = Vector3.Down * .05f;
        MoveAndSlide(); // Refresh actual floor/slide contact for saves and sound.
        Velocity = new(walkingVelocity.X, 0, walkingVelocity.Z);
        _lastStepFrame = Engine.GetPhysicsFrames();
        var actualRise = Math.Max(0, GlobalPosition.Y - from.Origin.Y);
        _head.Position -= Vector3.Up * actualRise;
        // VIS-047: the carried thing is re-seated from the eye every frame, and the
        // eye is deliberately kept level through a riser (line above). Recorded so
        // the P20 carry pair can prove the log travelled with the body and not
        // against it. No motion parameter changes here: the card forbids touching
        // head-bob without a separate reason, and there is none.
        if (_carryCoordinator?.HeldItem is { } carried)
        {
            carried.SetMeta("carryStepRiseMetres", actualRise);
            carried.SetMeta("carryStepEyeKeptLevelMetres", actualRise);
            carried.SetMeta("carryStepReducedMotion", ReducedMotion);
            carried.SetMeta("carryStepItemId", carried.ItemId);
        }
        StepsClimbed++;
        LastStepRejection = string.Empty;
        return true;
    }

    public override void _ExitTree()
    {
        _stepObstacle?.Dispose(); _stepSweep?.Dispose(); _stepLanding?.Dispose();
        ReleaseStanceProbes();
    }
}
