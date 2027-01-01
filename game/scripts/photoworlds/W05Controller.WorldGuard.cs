using System;
using Godot;

namespace Urman.Godot;

public partial class W05Controller
{
    private Func<Vector3, (Vector3 Position, float Ground)>? _ownedCellarGuard;
    private object? _guardSession;

    private void ProcessCellarGuard()
    {
        if (!TryCurrentCellar(out _, out var session) || !_active || !CellarFloorEnabled())
        {
            ReleaseCellarGuard();
            if (_active) ApplyProjection();
            return;
        }
        if (!ReferenceEquals(_session, session))
        {
            ApplyProjection();
            return;
        }
        EnsureCellarGuard();
    }

    private bool CellarFloorEnabled() => _world is not null && GodotObject.IsInstanceValid(_world)
        && _world.IsInsideTree() && !_world.IsQueuedForDeletion() && _world.Visible
        && GodotObject.IsInstanceValid(_floorSurface) && _floorSurface.Visible && _floorSurface.Mesh is not null
        && GodotObject.IsInstanceValid(_floorBody) && _floorBody.CollisionLayer != 0u;

    private void EnsureCellarGuard()
    {
        if (!CellarFloorEnabled() || !TryCurrentCellar(out var bridge, out var session)
            || bridge.IsPhotoWorldPresentationDeferred
            || !ReferenceEquals(bridge.SessionIdentity, session))
        {
            ReleaseCellarGuard();
            return;
        }
        _guardSession = session;
        _ownedCellarGuard ??= ClampToCellar;
        FirstPersonController.DetachedWorldGuard = _ownedCellarGuard;
    }

    private void ReleaseCellarGuard()
    {
        if (_ownedCellarGuard is not null
            && ReferenceEquals(FirstPersonController.DetachedWorldGuard, _ownedCellarGuard))
            FirstPersonController.DetachedWorldGuard = null;
        _guardSession = null;
    }

    internal static bool ContainsBoxPlacement(Vector3 position) =>
        position.X > FloorMinX && position.X < FloorMaxX
        && position.Z > FloorMinZ && position.Z < FloorMaxZ
        && !(position.X is > -14.93f and < -13.56f && position.Z is > 19.42f and < 20.58f
            && position.Y is > .65f and < .68f);

    private (Vector3 Position, float Ground) ClampToCellar(Vector3 position)
    {
        if (_guardSession is null || !TryCurrentCellar(out _, out var session)
            || !ReferenceEquals(_guardSession, session) || !CellarFloorEnabled())
            return (position, position.Y);
        var local = _world.ToLocal(position);
        // Stay inside the visible perimeter walls, including the player's capsule.
        var x = Mathf.Clamp(local.X, FloorMinX + .36f, FloorMaxX - .36f);
        var z = Mathf.Clamp(local.Z, FloorMinZ + .36f, FloorMaxZ - .36f);
        var clamped = _world.ToGlobal(new Vector3(x, local.Y, z));
        return (new Vector3(clamped.X, position.Y, clamped.Z), _world.GlobalPosition.Y);
    }
}
