using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W03Controller
{
    private const float HousePassageHalfWidth = 0.72f;
    private const float HousePassageHalfDepth = 1.65f;
    private const float HousePassageGroundTolerance = 0.48f;
    private const float HousePassageExitSweepDistance = 0.36f;
    private const float HousePassageSideEpsilon = 0.05f;
    private const float HouseViewMaximumDistance = 12f;

    private readonly record struct HouseLinkFrame(Node3D Frame, Node3D Other, int PairIndex, bool IsEntry);

    private readonly KinematicCollision3D _housePassageSweep = new();
    private readonly List<HouseLinkFrame> _houseLinkFrames = [];
    private readonly global::Godot.Collections.Array<Rid> _houseViewRayExclusions = new();
    private Node3D? _houseAppleWitness;
    private Node3D? _houseChairWitness;
    private CollisionObject3D? _houseAppleWitnessCollider;
    private CollisionObject3D? _houseChairWitnessCollider;
    private object? _houseTraversalSession;
    private int _lastHouseViewAttempt = -1;
    private int _houseTrackedFrame = -1;
    private int _housePreviousPlaneSide;
    private bool _houseViewDispatching;
    private int _houseViewDispatchGeneration;
    private bool _houseSpatialMissingMarkerWarningSent;

    internal bool TryGetHouseDoorObjectiveTarget(object? session, Vector3 playerPosition, int targetPair,
        out Vector3 point, out string label, out bool inspectionPoint)
    {
        point = default;
        label = string.Empty;
        inspectionPoint = false;
        if (session is null || _bridge is not { } bridge || !IsValidHouseWorldBridge(bridge)
            || !ReferenceEquals(session, bridge.SessionIdentity) || bridge.ActiveSceneId != HouseSceneId
            || _houseLinkFrames.Count != 4)
            return false;

        // Keep both views accessible inside the orchard, including on Continue.
        HouseLinkFrame? nearest = null;
        HouseLinkFrame? requested = null;
        var distance = float.PositiveInfinity;
        foreach (var binding in _houseLinkFrames)
        {
            if (!GodotObject.IsInstanceValid(binding.Frame)) continue;
            if (!binding.IsEntry && binding.PairIndex == targetPair) requested = binding;
            var offset = playerPosition - binding.Frame.GlobalPosition;
            var horizontalDistance = offset.X * offset.X + offset.Z * offset.Z;
            if (horizontalDistance >= distance) continue;
            nearest = binding;
            distance = horizontalDistance;
        }
        if (nearest is { IsEntry: false } garden && requested is { } other)
        {
            var gate = bridge.PhotoWorldFactObserved(garden.PairIndex == 0 ? DoorLeftFactId : DoorRightFactId)
                ? other : garden;
            if (InsideGardenView(gate.Frame, playerPosition)
                && _houseAppleWitness is { } apple && GodotObject.IsInstanceValid(apple)
                && _houseChairWitness is { } chair && GodotObject.IsInstanceValid(chair))
            {
                point = (apple.GlobalPosition + chair.GlobalPosition) * .5f;
                label = "Стул под яблоней";
                inspectionPoint = true;
            }
            else
            {
                // Lead to the side of the open gate, outside its transfer plane.
                point = gate.Frame.ToGlobal(new Vector3(gate.PairIndex == 0 ? 1.25f : -1.25f, 0, 2.25f));
                label = gate.PairIndex == 0 ? "У синей калитки" : "У белой калитки";
            }
            return true;
        }

        // The street window and porch sit right against the facade. Clear
        // the porch first, then follow the authored bend on the target side.
        var position = ToLocal(playerPosition);
        var route = HouseWalkRoutes[targetPair];
        var apron = route[3];
        var bend = route[4];
        const float arrivalTolerance = .22f;
        if (position.Z < route[1].Y - .7f || position.Z > route[2].Y + .48f
            || position.X < HouseWalkRoutes[0][4].X || position.X > HouseWalkRoutes[1][4].X
            || (targetPair == 0 ? position.X <= bend.X + arrivalTolerance : position.X >= bend.X - arrivalTolerance))
            return false;

        var destination = position.Z > apron.Y + arrivalTolerance ? new Vector2(position.X, apron.Y) : bend;
        point = ToGlobal(new Vector3(destination.X, HouseGroundHeightAt(destination.X, destination.Y), destination.Y));
        label = "Дорожка вдоль дома";
        return true;
    }

    private void BuildHouseSpatialLinks()
    {
        _houseLinkFrames.Clear();
        var h02 = GetNodeOrNull<Node3D>("W03World/H02PassageFrame");
        var h02Exit = GetNodeOrNull<Node3D>("W03World/H02PassageExitFrame");
        var h03 = GetNodeOrNull<Node3D>("W03World/H03PassageFrame");
        var h03Exit = GetNodeOrNull<Node3D>("W03World/H03PassageExitFrame");
        _houseAppleWitness = GetNodeOrNull<Node3D>("W03World/H04AppleTreeWitness");
        _houseChairWitness = GetNodeOrNull<Node3D>("W03World/H04GardenChairWitness");

        if (h02 is not null && h02Exit is not null)
        {
            _houseLinkFrames.Add(new HouseLinkFrame(h02, h02Exit, 0, true));
            _houseLinkFrames.Add(new HouseLinkFrame(h02Exit, h02, 0, false));
        }
        if (h03 is not null && h03Exit is not null)
        {
            _houseLinkFrames.Add(new HouseLinkFrame(h03, h03Exit, 1, true));
            _houseLinkFrames.Add(new HouseLinkFrame(h03Exit, h03, 1, false));
        }

        _houseAppleWitnessCollider = _houseAppleWitness is null ? null : FindHouseCollisionAncestor(_houseAppleWitness);
        _houseChairWitnessCollider = _houseChairWitness is null ? null : FindHouseCollisionAncestor(_houseChairWitness);
        if (_houseLinkFrames.Count != 4 || _houseAppleWitness is null || _houseChairWitness is null)
        {
            if (!_houseSpatialMissingMarkerWarningSent)
            {
                GD.PushWarning("W03 spatial links need H02/H03 entry and landing frames plus both H04 composition witness markers.");
                _houseSpatialMissingMarkerWarningSent = true;
            }
        }
    }

    private void ProcessHouseSpatialLinks()
    {
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("runtime_bridge"), bridge)
            || bridge.SessionIdentity is not { } session
            || bridge.CurrentFullGamePhotoWorldRouteProjection() is not { ActiveSceneId: HouseSceneId } route
            || !ReferenceEquals(route.SessionIdentity, session)
            || _houseLinkFrames.Count != 4)
        {
            ResetHouseDoorObservationSession(null);
            ResetHousePassageTracking();
            return;
        }

        if (!ReferenceEquals(_houseTraversalSession, session))
            ResetHouseDoorObservationSession(session);

        if (HouseActionModalOpen()
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || !GodotObject.IsInstanceValid(player)
            || player.VehicleControlled || player.IsClimbingLadder || !player.IsOnFloor())
        {
            ResetHousePassageTracking();
            return;
        }

        TryObserveHouseDoorView(bridge, session, player);

        for (var index = 0; index < _houseLinkFrames.Count; index++)
        {
            var binding = _houseLinkFrames[index];
            if (!GodotObject.IsInstanceValid(binding.Frame) || !GodotObject.IsInstanceValid(binding.Other)) continue;
            var local = binding.Frame.GlobalTransform.AffineInverse() * player.GlobalTransform;
            if (Math.Abs(local.Origin.X) > HousePassageHalfWidth
                || Math.Abs(local.Origin.Y) > HousePassageGroundTolerance
                || Math.Abs(local.Origin.Z) > HousePassageHalfDepth)
            {
                if (_houseTrackedFrame == index) ResetHousePassageTracking();
                continue;
            }

            var distance = local.Origin.Z;
            if (_houseTrackedFrame != index)
            {
                _houseTrackedFrame = index;
                _housePreviousPlaneSide = HousePassagePlaneSide(distance);
                return;
            }

            var previousSide = _housePreviousPlaneSide;
            var currentSide = HousePassagePlaneSide(distance);
            if (currentSide == 0) return;

            _housePreviousPlaneSide = currentSide;
            var crossedForward = previousSide < 0 && currentSide > 0;
            var crossedReverse = previousSide > 0 && currentSide < 0;
            if (!crossedForward && !crossedReverse) return;

            var crossingDirection = currentSide > previousSide ? 1f : -1f;
            TraverseHouseLink(player, binding, local, crossingDirection, bridge, session);
            return;
        }

        if (_houseTrackedFrame >= 0) ResetHousePassageTracking();
    }

    private void TraverseHouseLink(
        FirstPersonController player,
        HouseLinkFrame binding,
        Transform3D localPlayer,
        float crossingDirection,
        RuntimeBridge bridge,
        object session)
    {
        var projection = bridge.CurrentFullGamePhotoWorldRouteProjection();
        if (!ReferenceEquals(bridge.SessionIdentity, session)
            || projection is not { ActiveSceneId: HouseSceneId }
            || !ReferenceEquals(projection.SessionIdentity, session)
            || HouseActionModalOpen())
        {
            ResetHousePassageTracking();
            return;
        }

        var destinationTransform = binding.Other.GlobalTransform * localPlayer;
        var destinationMotion = binding.Other.GlobalBasis.Z.Normalized()
            * crossingDirection * HousePassageExitSweepDistance;
        if (player.TestMove(destinationTransform, destinationMotion, _housePassageSweep, .001f, false, 4))
        {
            // Keep the portal uncommitted if the landing is blocked.
            ResetHousePassageTracking();
            return;
        }

        var relativeVelocity = binding.Frame.GlobalBasis.Orthonormalized().Inverse() * player.Velocity;
        var destinationVelocity = binding.Other.GlobalBasis.Orthonormalized() * relativeVelocity;
        player.ApplyTraversalTransform(destinationTransform, destinationVelocity);
        // The transfer preserves local Z. Keep the landing side so only a
        // real crossing of the dead band can send us back, even on a short step.
        _houseTrackedFrame = _houseLinkFrames.FindIndex(candidate => candidate.Frame == binding.Other);
        _housePreviousPlaneSide = HousePassagePlaneSide(localPlayer.Origin.Z);
    }

    private static bool InsideGardenView(Node3D gate, Vector3 feet)
    {
        // Both landing frames point into the orchard. The two sight lines
        // stay on opposite sides of the chair, including after a saved game.
        var local = gate.ToLocal(feet);
        return Math.Abs(local.X) <= 3.2f && local.Z is >= 0f and <= 5.2f;
    }

    private void TryObserveHouseDoorView(RuntimeBridge bridge, object session, FirstPersonController player)
    {
        if (_houseViewDispatching) return;
        var pair = -1;
        foreach (var gate in _houseLinkFrames)
        {
            if (gate.IsEntry || !GodotObject.IsInstanceValid(gate.Frame)
                || !InsideGardenView(gate.Frame, player.GlobalPosition)) continue;
            pair = gate.PairIndex;
            break;
        }
        if (pair != _lastHouseViewAttempt) _lastHouseViewAttempt = -1;
        if (pair < 0 || pair == _lastHouseViewAttempt
            || !bridge.PhotoWorldFactObserved(ShutterFactId)
            || bridge.PhotoWorldFactObserved(pair == 0 ? DoorLeftFactId : DoorRightFactId)
            || _houseAppleWitness is not { } apple || !GodotObject.IsInstanceValid(apple)
            || _houseChairWitness is not { } chair || !GodotObject.IsInstanceValid(chair)
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true } camera)
            return;

        var eye = camera.GlobalPosition;
        if (eye.DistanceTo(apple.GlobalPosition) > HouseViewMaximumDistance
            || eye.DistanceTo(chair.GlobalPosition) > HouseViewMaximumDistance)
            return;

        if (!_houseViewRayExclusions.Contains(player.GetRid()))
        {
            _houseViewRayExclusions.Clear();
            _houseViewRayExclusions.Add(player.GetRid());
        }

        var space = GetWorld3D().DirectSpaceState;
        if (!HouseWitnessFramedAndVisible(camera, apple.GlobalPosition, _houseAppleWitnessCollider, space)
            || !HouseWitnessFramedAndVisible(camera, chair.GlobalPosition, _houseChairWitnessCollider, space))
            return;

        if (bridge.PhotoWorldFactObserved(pair == 0 ? DoorRightFactId : DoorLeftFactId)
            && !bridge.PhotoWorldFactObserved(TwoViewsFactId))
            _twoViewsRemarkSession = session;
        _lastHouseViewAttempt = pair;
        _houseViewDispatching = true;
        var generation = ++_houseViewDispatchGeneration;
        DispatchHouseDoorObservationAsync(bridge, session, pair, generation);
    }

    private bool HouseWitnessFramedAndVisible(
        Camera3D camera, Vector3 point, CollisionObject3D? expectedCollider, PhysicsDirectSpaceState3D space)
    {
        if (!camera.IsPositionInFrustum(point)) return false;

        using var ray = PhysicsRayQueryParameters3D.Create(
            camera.GlobalPosition, point, 3u, _houseViewRayExclusions);
        using var hit = space.IntersectRay(ray);
        if (hit.Count == 0) return true;
        return expectedCollider is not null
            && hit["collider"].AsGodotObject() is CollisionObject3D actual
            && ReferenceEquals(actual, expectedCollider);
    }

    private static CollisionObject3D? FindHouseCollisionAncestor(Node node)
    {
        for (Node? current = node; current is not null; current = current.GetParent())
            if (current is CollisionObject3D collision) return collision;
        return null;
    }

    private async void DispatchHouseDoorObservationAsync(
        RuntimeBridge bridge, object session, int pair, int generation)
    {
        var factId = pair == 0 ? DoorLeftFactId : DoorRightFactId;
        var interactionId = pair == 0 ? DoorLeftInteractionId : DoorRightInteractionId;
        var committed = false;
        try
        {
            committed = await bridge.DispatchInteractionAsync(interactionId);
        }
        catch (Exception error)
        {
            GD.PushWarning($"W03 doorway observation {interactionId} failed: {error.Message}");
        }

        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return;
        if (generation != _houseViewDispatchGeneration) return;
        _houseViewDispatching = false;
        if (!GodotObject.IsInstanceValid(bridge)
            || !ReferenceEquals(bridge.SessionIdentity, session)
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("runtime_bridge"), bridge))
        {
            ResetHouseDoorObservationSession(null);
            return;
        }

        var projection = bridge.CurrentFullGamePhotoWorldRouteProjection();
        if (committed && projection is { ActiveSceneId: HouseSceneId }
            && ReferenceEquals(projection.SessionIdentity, session)
            && bridge.PhotoWorldFactObserved(factId))
        {
            if (!bridge.PhotoWorldFactObserved(pair == 0 ? DoorRightFactId : DoorLeftFactId))
            {
                PlayGardenView(secondView: false);
                if (!bridge.IsPhotoWorldPresentationDeferred && !HouseActionModalOpen()
                    && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
                    player.ShowRemark("Айдар", pair == 0
                        ? "Яблоня справа… А на снимке слева."
                        : "Вот так и на снимке. Яблоня слева от стула.");
            }
            TryDispatchHouseTwoViews();
        }
    }

    private void ResetHouseDoorObservationSession(object? session)
    {
        if (session is not null && ReferenceEquals(_houseTraversalSession, session)) return;
        _houseViewDispatchGeneration++;
        _houseTraversalSession = session;
        _lastHouseViewAttempt = -1;
        _houseViewDispatching = false;
        _houseViewRayExclusions.Clear();
        _twoViewsDispatching = false;
        _twoViewsDispatchSession = null;
        _twoViewsRemarkSession = null;
    }

    private void ResetHousePassageTracking()
    {
        _houseTrackedFrame = -1;
        _housePreviousPlaneSide = 0;
    }

    private static int HousePassagePlaneSide(float distance) =>
        distance > HousePassageSideEpsilon ? 1 : distance < -HousePassageSideEpsilon ? -1 : 0;

    private void ExitHouseSpatialLinks()
    {
        _houseViewDispatchGeneration++;
        _housePassageSweep.Dispose();
        _houseLinkFrames.Clear();
        _houseViewRayExclusions.Clear();
        _houseAppleWitness = null;
        _houseChairWitness = null;
        _houseAppleWitnessCollider = null;
        _houseChairWitnessCollider = null;
        _houseTraversalSession = null;
        _lastHouseViewAttempt = -1;
        _houseTrackedFrame = -1;
        _housePreviousPlaneSide = 0;
        _houseViewDispatching = false;
    }
}
