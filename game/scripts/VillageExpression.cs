using Godot;

namespace Urman.Godot;

// Clips drive posture, this layer articulates just the nearby face.
// Shape names and bone names come from village_people and village_face_rig.
internal partial class VillageExpression : Node
{
    private MeshInstance3D _face = null!, _eyes = null!;
    private AnimationPlayer _player = null!;
    private Skeleton3D _rig = null!;
    private float _time, _wait, _talk, _worry;
    private double _elapsed;
    private int _head, _jaw, _left, _right;
    private Vector2 _gaze;
    private bool _child, _alsu, _active;

    public VillageExpression() { }

    internal VillageExpression(MeshInstance3D face, MeshInstance3D eyes, AnimationPlayer player,
        uint seed, bool child, bool alsu)
    {
        Name = "VillageExpression";
        _face = face;
        _eyes = eyes;
        _player = player;
        _rig = face.GetNode<Skeleton3D>(face.Skeleton);
        _head = _rig.FindBone("Head");
        _jaw = _rig.FindBone("Face_jaw");
        _left = _rig.FindBone("Face_risorius03_L");
        _right = _rig.FindBone("Face_risorius03_R");
        _time = (seed % 157) * .029f;
        _wait = 3.28f + (seed % 71) * .033f;
        _child = child;
        _alsu = alsu;
        ProcessPriority = 5;
    }

    private void Articulate(float opening, float smile)
    {
        if (_jaw >= 0)
            _rig.SetBonePoseRotation(_jaw, new Quaternion(Vector3.Right, opening * .116f));
        void Corner(int index, float side)
        {
            if (index < 0) return;
            var rest = _rig.GetBoneRest(index).Origin;
            _rig.SetBonePosePosition(index, rest + new Vector3(side * .0014f, .00086f, 0) * smile);
        }
        Corner(_left, 1);
        Corner(_right, -1);
    }

    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (_elapsed < .033 || !GodotObject.IsInstanceValid(_face)
            || !GodotObject.IsInstanceValid(_eyes) || !GodotObject.IsInstanceValid(_rig)) return;
        var dt = Mathf.Min(.1f, (float)_elapsed);
        _elapsed = 0;
        var camera = GetViewport().GetCamera3D();
        if (camera == null || !_face.IsVisibleInTree()
            || camera.GlobalPosition.DistanceSquaredTo(((Node3D)GetParent()).GlobalPosition) > 100f)
        {
            // Keep a distant person from freezing mid-word or mid-blink.
            if (_active)
            {
                Articulate(0, 0);
                for (int i = 0; i < 8; i++) _face.SetBlendShapeValue(i, 0);
                for (int i = 0; i < 7; i++) _eyes.SetBlendShapeValue(i, 0);
                _active = false;
                _talk = _worry = 0;
                _gaze = Vector2.Zero;
            }
            _elapsed = -.33;
            return;
        }

        _active = true;
        _time += dt;
        var clip = _player.CurrentAnimation.ToString();
        _talk = Mathf.MoveToward(_talk, clip.EndsWith("_Talk", StringComparison.Ordinal) ? 1f : 0f, dt*6);
        _worry = Mathf.MoveToward(_worry, clip.EndsWith("_Tension", StringComparison.Ordinal) ? 1f : 0f, dt*2);
        var blink = 1 - Mathf.SmoothStep(.017f,.098f,Mathf.Abs(_time % _wait - .12f));
        var voice = _talk * Mathf.Clamp(.34f + .31f*Mathf.Sin(21*_time) + .27f*Mathf.Sin(13*_time), 0, 1);
        var warmth = (1-_worry) * ((_child ? .066f : _alsu ? .26f : .09f)
            + .036f*Mathf.Sin(1.64f*_time) + .20f*_talk);
        Articulate(voice, warmth);
        var closure = Mathf.Lerp(_child ? .128f : _alsu ? .092f : .055f, 1f, blink);
        _face.SetBlendShapeValue(0, closure);
        _face.SetBlendShapeValue(1, voice);
        _face.SetBlendShapeValue(2, warmth);
        _face.SetBlendShapeValue(3, _worry);
        _face.SetBlendShapeValue(4, voice * Mathf.Max(0, Mathf.Sin(8.7f*_time)));
        _face.SetBlendShapeValue(5, (_talk-voice) * Mathf.Max(0, Mathf.Sin(16*_time)) * .53f);
        _face.SetBlendShapeValue(6, voice * Mathf.Max(0, -Mathf.Sin(8.7f*_time)));
        _face.SetBlendShapeValue(7, (.12f*warmth + .24f*_worry) * (1-blink));

        // Keep walkers looking along their route. During a conversation
        // follow a nearby listener within the natural range of eye travel.
        var aim = new Vector2(.08f*Mathf.Sin(2.16f*_time), .034f*Mathf.Sin(1.32f*_time));
        if (_head >= 0 && _talk > 0)
        {
            var head = _rig.GlobalTransform * _rig.GetBoneGlobalPose(_head);
            var view = head.AffineInverse() * camera.GlobalPosition - new Vector3(0,.105f,.045f);
            if (view.Z > .2f)
                aim += new Vector2(Mathf.Clamp(3.2f*view.X/view.Z, -.62f,.62f),
                    Mathf.Clamp(4f*view.Y/view.Z, -.55f,.5f)) * _talk;
        }
        _gaze = _gaze.Lerp(aim, 1-Mathf.Exp(-14f*dt));
        _eyes.SetBlendShapeValue(0, closure);
        _eyes.SetBlendShapeValue(1, Mathf.Max(0, _gaze.X));
        _eyes.SetBlendShapeValue(2, Mathf.Max(0, -_gaze.X));
        _eyes.SetBlendShapeValue(3, Mathf.Max(0, _gaze.Y));
        _eyes.SetBlendShapeValue(4, Mathf.Max(0, -_gaze.Y));
        _eyes.SetBlendShapeValue(5, warmth);
        _eyes.SetBlendShapeValue(6, _worry);
    }
}
