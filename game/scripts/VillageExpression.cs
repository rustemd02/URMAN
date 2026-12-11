using Godot;

namespace Urman.Godot;

// Only nearby faces need updates. Leave clips and narrative time with the original player.
internal partial class VillageExpression : Node
{
    private MeshInstance3D _face = null!;
    private AnimationPlayer _player = null!;
    private float _time, _wait, _talk, _worry;
    private double _elapsed;

    public VillageExpression() { }

    internal VillageExpression(MeshInstance3D face, AnimationPlayer player, uint seed)
    {
        Name = "VillageExpression";
        _face = face;
        _player = player;
        _time = (seed % 157) * .029f;
        _wait = 3.28f + (seed % 71) * .033f;
    }

    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (_elapsed < .033 || !GodotObject.IsInstanceValid(_face)) return;
        var dt = Mathf.Min(.1f, (float)_elapsed);
        _elapsed = 0;
        var camera = GetViewport().GetCamera3D();
        if (camera == null || !_face.IsVisibleInTree()
            || camera.GlobalPosition.DistanceSquaredTo(((Node3D)GetParent()).GlobalPosition) > 100f)
        {
            _elapsed = -.33;
            return;
        }
        _time += dt;
        var clip = _player.CurrentAnimation.ToString();
        _talk = Mathf.MoveToward(_talk, clip.EndsWith("_Talk", StringComparison.Ordinal) ? 1f : 0f, dt*6);
        _worry = Mathf.MoveToward(_worry, clip.EndsWith("_Tension", StringComparison.Ordinal) ? 1f : 0f, dt*2);
        var blink = 1 - Mathf.SmoothStep(.017f,.098f,Mathf.Abs(_time % _wait - .12f));
        var voice = .42f + .27f*Mathf.Sin(21*_time) + .21f*Mathf.Sin(13*_time);
        _face.SetBlendShapeValue(0, Mathf.Lerp(.105f, 1f, blink));
        _face.SetBlendShapeValue(1, _talk * Mathf.Max(0,voice));
        _face.SetBlendShapeValue(2, (1-_worry)*(.22f + .36f*_talk));
        _face.SetBlendShapeValue(3, _worry);
    }
}
