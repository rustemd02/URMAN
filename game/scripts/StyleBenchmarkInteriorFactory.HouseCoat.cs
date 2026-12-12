using Godot;

namespace Urman.Godot;

public static partial class StyleBenchmarkInteriorFactory
{
    private static ArrayMesh? _hangingCoat;

    internal static void HangHouseCoat(Node3D hook) =>
        HangingCoat(hook, "HouseThresholdMutedCoat", Vector3.Zero, "516466");

    private static MeshInstance3D HangingCoat(Node3D hook, string name, Vector3 at, string color)
    {
        var garment = RuralPropGeometry.Part(hook, name, _hangingCoat ??= CutHouseCoat(), at,
            PainterlyMaterialLibrary.ForColor(color, "fabric_upholstery", sheltered:true));
        garment.VisibilityRangeEnd = 18;
        return garment;
    }

    // One hanging garment, with a folded neck, shoulders and two limp sleeves.
    // The three tubes share the same hanging axis for the cloth controller.
    private static ArrayMesh CutHouseCoat()
    {
        using var cloth = new SurfaceTool();
        cloth.Begin(Mesh.PrimitiveType.Triangles);
        const int slices = 24;
        void RingPair(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uv, Vector2 step)
        {
            void Vertex(Vector3 point, float u, float v)
            {
                cloth.SetUV(uv + step * new Vector2(u, v));
                cloth.AddVertex(point);
            }
            Vertex(a, 0, 0); Vertex(b, 1, 0); Vertex(c, 1, 1);
            Vertex(a, 0, 0); Vertex(c, 1, 1); Vertex(d, 0, 1);
        }

        // X is along the peg rail. Positive Z faces the entrant. The cloth
        // folds forward as it leaves the shelf and clears the apron behind.
        void Panel(int side, int rows)
        {
            Vector3 Point(int i, int j)
            {
                float t = j / (float)rows;
                float phi = i * Mathf.Tau / slices;
                var (sin, cos) = MathF.SinCos(phi);
                float ripple = Mathf.Sin(6 * phi + 1.4f * t) + .38f * Mathf.Cos(9 * phi - 4 * t);
                if (side == 0)
                {
                    float spread = Mathf.SmoothStep(0,.17f,t);
                    float radius = .034f + .116f * spread + .025f * t - .013f * Mathf.Sin(Mathf.Pi * t);
                    float depth = .014f + .031f * spread + .014f * t;
                    float lay = .010f + .065f * spread + .022f * t;
                    return new((radius + .009f * ripple * t) * sin,
                        -.987f * t - .016f * ripple * t + .008f * Mathf.Cos(2 * phi) * spread,
                        lay + (depth + .014f * ripple * spread) * cos);
                }
                float elbow = Mathf.Sin(Mathf.Pi * t);
                float x = side * (.117f + .052f * t + .037f * elbow);
                float cuff = .044f - .012f * t + .003f * Mathf.Sin(21 * t);
                return new(x + cuff * sin, -.139f - .624f * t + side * .016f * cos,
                    .077f + .074f * t + .016f * elbow + (cuff + .003f * ripple) * cos);
            }
            var uvStep = new Vector2((side == 0 ? .78f : .27f) / slices, (side == 0 ? .99f : .63f) / rows);
            for (int j = 0; j < rows; j++)
            for (int i = 0; i < slices; i++)
                RingPair(Point(i,j), Point(i+1,j), Point(i+1,j+1), Point(i,j+1), new(i*uvStep.X,j*uvStep.Y), uvStep);
        }
        Panel(0,20);
        Panel(-1,13);
        Panel(1,13);
        cloth.Index();
        cloth.GenerateNormals();
        return cloth.Commit();
    }
}
