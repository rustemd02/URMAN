using Godot;

namespace Urman.Godot;

public partial class W04Controller
{
    private void BuildHillBirch()
    {
        var source = _world.GetNode<StaticBody3D>("C00BankBirch");
        var sprays = source.GetNode<MultiMeshInstance3D>("SummerSprays").Multimesh;
        var shade = (ShaderMaterial)sprays.Mesh.SurfaceGetMaterial(0).Duplicate();
        shade.SetShaderParameter("shade", new Color("142c27"));
        shade.SetShaderParameter("sun", new Color("668047"));

        void Plant(string name, float x, float z, float yaw, float lean, float height, bool background = false)
        {
            // Yaw turns the fork around the unchanged axis of the leaning cylinder.
            var birch = (StaticBody3D)source.Duplicate(0);
            birch.Name = name;
            birch.Transform = new Transform3D(
                new Basis(Vector3.Back, Mathf.DegToRad(lean)) * new Basis(Vector3.Up, Mathf.DegToRad(yaw)),
                new Vector3(x, CommonGroundHeightAt(x, z) - .20f, z));
            var stretch = new Vector3(1f, height, 1f);
            var far = birch.GetNode<MeshInstance3D>("BirchFar");
            far.Scale *= stretch;
            if (far.Mesh.SurfaceGetMaterial(0) is StandardMaterial3D imported)
            {
                var bark = (StandardMaterial3D)imported.Duplicate();
                bark.AlbedoColor *= new Color(background ? "687975" : "98a5ac");
                far.MaterialOverride = bark;
            }
            if (birch.GetNodeOrNull<MeshInstance3D>("BirchNear") is { } near)
            {
                near.Scale = far.Scale;
                near.MaterialOverride = far.MaterialOverride;
                if (background) far.VisibilityRangeBegin = near.VisibilityRangeEnd = 11f;
            }

            // Keep the two downhill tips open against the sky. Reuse three
            // overlapping sprays for the shaded scrub around each root.
            var leaves = birch.GetNode<MultiMeshInstance3D>("SummerSprays");
            var crown = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = sprays.Mesh,
                InstanceCount = sprays.InstanceCount
            };
            var toLocal = birch.Transform.AffineInverse();
            for (int i = 0; i < crown.InstanceCount; i++)
            {
                var tip = sprays.GetInstanceTransform(i).Scaled(stretch);
                if (i is 1 or 3 or 4)
                {
                    var (offset, span) = i switch
                    {
                        1 => (new Vector2(1f, -.35f), new Vector3(2.15f, 1.82f, 1.92f)),
                        3 => (new Vector2(-.22f, -.78f), new Vector3(1.9f, 1.26f, 1.65f)),
                        _ => (new Vector2(-.76f, .34f), new Vector3(1.33f, .88f, 1.54f))
                    };
                    var p = new Vector2(x, z) + offset.Rotated(Mathf.DegToRad(yaw));
                    var root = new Vector3(p.X, CommonGroundHeightAt(p.X, p.Y) + span.Y * .27f, p.Y);
                    tip = toLocal * new Transform3D(new Basis(Vector3.Up, 2.4f * i).ScaledLocal(span), root);
                }
                else if (!background && i is 5 or 6)
                    tip.Basis = tip.Basis.ScaledLocal(Vector3.One * .63f);
                crown.SetInstanceTransform(i, tip);
            }
            leaves.Multimesh = crown;
            leaves.MaterialOverride = shade;
            _world.AddChild(birch);
        }

        // Looking downhill towards -Z, the low forks lead in from the left.
        // Keep the house and the lower bank clear even at the west edge of C05.
        Plant("C05HillBirch", -9f, 92f, -167f, -7f, 1f);
        Plant("C05SlopeBirch", -11.9f, 89.3f, 36f, 5f, 1.04f, background: true);
        Plant("C05HollowBirch", -10.1f, 81.4f, 110f, 4f, .83f, background: true);
    }
}
