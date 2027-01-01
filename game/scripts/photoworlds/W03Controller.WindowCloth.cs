using Godot;

namespace Urman.Godot;

public partial class W03Controller
{
    // The household linen stays folded on the sill in every save.
    private static void BuildWindowLinen(Node3D shelf)
    {
        const int across = 48, down = 60, stride = across + 1;
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        static float Wrinkle(float u, float v) =>
            .72f * Mathf.Sin(33f * u + 1.8f * v + .85f * Mathf.Sin(9f * u - 3f * v))
            + .28f * Mathf.Sin(51f * u - 2.4f * v);
        for (var row = 0; row <= down; row++)
        for (var col = 0; col <= across; col++)
        {
            float u = col / (float)across, v = row / (float)down;
            float wave = Wrinkle(u, v);
            int i = row * stride + col;
            var yarn = row switch
            {
                3 or 54 or 55 => new Color(.52f, .105f, .064f),
                5 or 57 => new Color(.44f, .22f, .136f),
                0 or down => new Color(.74f, .65f, .54f),
                _ => Colors.White
            };
            surface.SetColor(yarn * (1f - .16f * Mathf.Max(wave, 0f)));
            surface.SetUV(new Vector2(u, v * 1.04f));
            surface.AddVertex(OnShelf(row, u, wave) - shelf.Position);
            if (row == 0 || col == 0) continue;
            surface.AddIndex(i - stride - 1); surface.AddIndex(i - 1); surface.AddIndex(i);
            surface.AddIndex(i - stride - 1); surface.AddIndex(i); surface.AddIndex(i - stride);
        }
        surface.GenerateNormals();
        surface.GenerateTangents();
        var linen = (StandardMaterial3D)RuralPropMaterials.Surface("cloth", "cebea2").Duplicate();
        linen.VertexColorUseAsAlbedo = true;
        RuralPropGeometry.Part(shelf, "WovenWindowCloth", surface.Commit(), Vector3.Zero, linen);

        Vector3 OnShelf(int row, float u, float wave)
        {
            // Trace the linen from the bottom layer, round two soft bends,
            // then over the front edge at Z = -0.435 m.
            float a = Mathf.Pi * .25f;
            (float height, float depth) = row switch
            {
                <= 10 => (0f, .245f + .016f * row),
                <= 14 => (.011f * (1f - Mathf.Cos((row - 10) * a)), .405f + .011f * Mathf.Sin((row - 10) * a)),
                <= 24 => (.022f, .405f - .016f * (row - 14)),
                <= 28 => (.033f - .011f * Mathf.Cos((row - 24) * a), .245f - .011f * Mathf.Sin((row - 24) * a)),
                <= 40 => (.044f, .245f + .016f * (row - 28)),
                <= 42 => (.020f + .024f * Mathf.Cos((row - 40) * a), .437f + .024f * Mathf.Sin((row - 40) * a)),
                _ => (.020f - .017f * (row - 42), .461f)
            };
            float loose = Mathf.Max(0, row - 42) / 18f;
            return new Vector3(.80f * u - .371f + .012f * Mathf.Sin(row * .15f + u),
                shelf.Position.Y + height + .0024f * wave + .018f * loose * Mathf.Sin(u * 7f),
                -depth + .006f * Mathf.Sin(9f * u) - loose * (.015f + .023f * wave));
        }
    }
}
