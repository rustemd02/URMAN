using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // One static silhouette on the western backdrop, outside the terrain collider.
    private static void AddTelevisionTower(Node3D core)
    {
        const float x = AgentBAct1HeightField.MinX - 23f, z = 66f;
        var mast = new Node3D { Name = "DistantTelevisionTower",
            Position = new(x, BackdropGroundHeight(x,z) - 1.5f, z) };
        core.AddChild(mast);
        using var steel = new SurfaceTool();
        steel.Begin(Mesh.PrimitiveType.Triangles);
        using var tube = new CylinderMesh { TopRadius = 1, BottomRadius = 1, Height = 1,
            RadialSegments = 6, Rings = 0, CapTop = false, CapBottom = false };
        void Beam(Vector3 a, Vector3 b, float radius)
        {
            var basis = new Basis(new Quaternion(Vector3.Up, a.DirectionTo(b)))
                * Basis.FromScale(new Vector3(radius, a.DistanceTo(b), radius));
            steel.AppendFrom(tube, 0, new Transform3D(basis, (a+b)*.5f));
        }
        static Vector3 Corner(int tier, int leg)
        {
            float r = .69f + 3.8f * Mathf.Pow(1 - tier/10f, 1.6f);
            return new Vector3(r, tier*6.7f, 0).Rotated(Vector3.Up, leg*Mathf.Tau/3f);
        }
        for (int i = 0; i < 10; i++)
        for (int j = 0; j < 3; j++)
        {
            var foot = Corner(i,j);
            var head = Corner(i+1,j);
            Beam(foot, head, .165f);
            Beam(head, Corner(i+1,j+1), .11f);
            Beam(foot, Corner(i+1,j+1), .085f);
            if (i < 5) Beam(head, Corner(i,j+1), .085f);
        }
        Beam(Vector3.Up*65, Vector3.Up*78, .28f);
        foreach (float y in new[] { 53.6f, 66.8f })
            Beam(Vector3.Up*y, Vector3.Up*(y+.72f), y < 60 ? 2.2f : 1.55f);
        mast.AddChild(new MeshInstance3D { Name = "Lattice", Mesh = steel.Commit(),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("574c46"), Roughness = .83f },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        mast.AddChild(new MeshInstance3D { Name = "RedBeacon", Position = Vector3.Up*78.3f,
            Mesh = new SphereMesh { Radius = .48f, Height = 1.15f, Rings = 5, RadialSegments = 10 },
            MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = """
                shader_type spatial;
                render_mode unshaded, fog_disabled;
                void fragment() {
                    float pulse = smoothstep(.08,.84,sin(TIME * 2.6));
                    ALBEDO = vec3(1.,.009,.003) * (1.3 + pulse*3.);
                }
                """ } }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }
}
