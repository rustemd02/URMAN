using Godot;

namespace Urman.Godot;

/// <summary>Shorten the stride on the narrow winders. The player supplies
/// all forward motion. A forward gaze can follow the curve already travelled.</summary>
public partial class MosqueSpiralStair : Node3D
{
    private FirstPersonController? _player;
    private Vector3 _previousRadius;
    private Vector3 _previousLook;

    public override void _PhysicsProcess(double delta)
    {
        if (!IsVisibleInTree()) return;
        if (!IsInstanceValid(_player) || !_player!.IsInsideTree())
            _player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        if (_player is null || _player.VehicleControlled || _player.ModalOpen)
        {
            _previousRadius = Vector3.Zero;
            return;
        }
        var p = ToLocal(_player.GlobalPosition);
        var radius = new Vector3(p.X,0,p.Z);
        if (p.Y < -.05f || p.Y > Act1ConnectedWorld.MinaretGalleryHeight+.08f
            || radius.LengthSquared() > 1.32f*1.32f)
        {
            _previousRadius = Vector3.Zero;
            return;
        }
        // Transport the forward view by the angle actually walked. Never pull
        // the player along a route, recenter a free look, or turn at rest.
        var look = -_player.GlobalBasis.Z;
        if (!_player.ReducedMotion && p.Y > .09f && p.Y < Act1ConnectedWorld.MinaretGalleryHeight-.06f
            && _previousRadius != Vector3.Zero && _previousRadius.DistanceSquaredTo(radius) < .01f
            && look.Dot(_previousLook) > .99999f && Input.IsActionPressed("move_forward")
            && !Input.IsActionPressed("move_left") && !Input.IsActionPressed("move_right")
            && Mathf.Abs(look.Dot(GlobalBasis * radius.Normalized())) < .56f)
        {
            var normal = GlobalBasis * radius.Normalized();
            var across = Vector3.Up.Cross(normal);
            // Keep the walking line between mast and rail. A small inward
            // component cancels the chord error of each straight physics step.
            var aim = across * Mathf.Sign(look.Dot(across))
                + normal * Mathf.Clamp((.788f-radius.Length())*4.3f-.016f,-.2f,.2f);
            float travel = _previousRadius.SignedAngleTo(radius, Vector3.Up);
            float error = look.SignedAngleTo(aim.Normalized(),Vector3.Up);
            float turn = Mathf.Lerp(travel, error, 1f-Mathf.Exp(-9f*(float)delta));
            float limit = (float)delta*2.1f;
            if (Mathf.Abs(travel) > .0001f) _player.RotateY(Mathf.Clamp(turn,-limit,limit));
        }
        _previousLook = -_player.GlobalBasis.Z;
        _previousRadius = radius;
        // Six 23.6 cm goings per second at a normal walk. Full street speed
        // carried the capsule past the next tread when releasing on descent.
        _player.HoldPaceScale(.63f);
    }
}
