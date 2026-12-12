using Godot;

namespace Urman.Godot;

/// <summary>Replace only the yard kit's bench meshes. The original, sibling
/// seat, supports and optional back remain the handles for yard placement
/// and the parcel's subsequent triangle collision bake.</summary>
internal static class ResidentBench
{
    internal static void Fit(Node3D visual, uint seed, string siding, string paint)
    {
        var yard = visual.FindChildren("*_Yard", nameof(Node3D), true, false).OfType<Node3D>()
            .FirstOrDefault(n => n.Name.ToString().EndsWith("_Yard", StringComparison.Ordinal));
        if (yard is null) return;
        var members = yard.GetChildren().OfType<MeshInstance3D>()
            .Where(m => m.Mesh is not null && m.IsVisibleInTree()).ToArray();
        MeshInstance3D? Find(string suffix) => members.FirstOrDefault(m =>
            m.Name.ToString().EndsWith("_Yard_Bench" + suffix + "_LOD0", StringComparison.Ordinal));
        var seat = Find("Seat");
        var left = Find("Leg_00");
        var right = Find("Leg_01");
        var back = Find("Back");
        if (seat is null || left is null || right is null || seat.HasMeta("residentBench")) return;

        // Small lots shrink the exported furniture along with the fence.
        // Keep its footprint centred on the authored spot, in real metres.
        var centre = seat.ToGlobal(seat.GetAabb().GetCenter());
        centre.Y = yard.GlobalPosition.Y + .004f;
        var frame = new Transform3D(yard.GlobalBasis.Orthonormalized(), centre);
        var style = (int)((seed >> 11) % 3);
        var trestle = style == 0;
        var length = (back is null ? 1.28f : 1.46f) + .05f * ((seed >> 16) % 3);
        var span = length * .5f - (trestle ? .195f : .155f);
        var depth = trestle ? .374f : .404f;
        var framePaint = PainterlyMaterialLibrary.ForColor(siding, "wood_painted_trim");
        var trim = PainterlyMaterialLibrary.ForColor(paint, "wood_painted_trim");
        var oak = PainterlyMaterialLibrary.ForColor((seed & 128) == 0 ? "956942" : "aa8057", "wood");
        var iron = PainterlyMaterialLibrary.ForColor("49443b", "iron");
        var boards = (seed >> 4) % 3 == 0 ? framePaint : oak;
        var legs = trestle ? oak : framePaint;

        // Tops of bearers at .424, then 46 mm of wood to the sitting face.
        foreach (var (member, x) in new[] { (left, -span), (right, span) })
        {
            var end = new Joinery();
            var extension = back is null ? 0f : .08f;
            end.Add(legs, new(.092f, .068f, depth - .024f + extension), new(x, .39f, -extension * .5f));
            if (trestle)
            {
                end.Add(legs, new(.113f, .071f, depth), new(x, .0355f, 0));
                end.Add(legs, new(.089f, .285f, .177f), new(x, .2135f, 0));
            }
            else
            {
                foreach (var side in new[] { -1f, 1f })
                    end.Add(legs, new(.079f, .356f, .079f), new(x, .178f, side * .124f));
                end.Add(legs, new(.056f, .06f, .17f), new(x, .141f, 0));
            }
            end.Install(member, frame);
        }

        var top = new Joinery();
        var count = 2 + style;
        const float gap = .009f;
        var pitch = (depth + gap) / count;
        for (var i = 0; i < count; i++)
        {
            var z = (i - (count - 1) * .5f) * pitch;
            top.Add(boards, new(length, .046f, pitch - gap), new(0, .447f, z));
            foreach (var x in new[] { -span, span })
                top.Add(iron, new(.019f, .005f, .019f), new(x, .468f, z));
        }
        // A low tie between trestles or two aprons between the four legs.
        if (trestle)
            top.Add(legs, new(2 * span - .088f, .083f, .063f), new(0, .192f, 0));
        else
            foreach (var side in new[] { -1f, 1f })
                top.Add(legs, new(2 * span - .079f, .082f, .041f), new(0, .315f, side * .138f));
        top.Install(seat, frame);
        seat.SetMeta("residentBench", style);
        if (back is null) return;

        // The rear ends of the deeper bearers carry both raked uprights.
        // Build boards and their pin heads in the same reclined plane.
        var rest = new Joinery();
        var rake = new Basis(Vector3.Right, -.135f);
        var pivot = new Vector3(0, .424f, -depth * .5f - .032f);
        void Rail(Material material, Vector3 size, float x, float y, float z) =>
            rest.Add(material, size, pivot + rake * new Vector3(x, y, z), rake);
        foreach (var x in new[] { -span, span })
            Rail(legs, new(.069f, .52f, .061f), x, .257f, 0);
        if (style == 2)
        {
            foreach (var y in new[] { .164f, .419f })
                Rail(framePaint, new(2 * span + .09f, .058f, .035f), 0, y, .048f);
            for (var i = -5; i <= 5; i++)
            {
                var h = .411f - .0027f * i * i;
                Rail(trim, new(.086f, h, .027f), i * span / 5f, .12f + h * .5f, .079f);
            }
        }
        else
        {
            for (var i = 0; i < count; i++)
            {
                var y = .191f + i * .24f / (count - 1);
                Rail(i == count - 1 ? trim : boards,
                    new(length - .035f, trestle ? .149f : .095f, .036f), 0, y, .0485f);
                foreach (var x in new[] { -span, span })
                    Rail(iron, new(.021f, .021f, .007f), x, y, .067f);
            }
        }
        rest.Install(back, frame);
    }

    private sealed class Joinery
    {
        private readonly Dictionary<Material, List<Transform3D>> _pieces = new();

        public void Add(Material material, Vector3 size, Vector3 centre, Basis? orientation = null)
        {
            if (!_pieces.TryGetValue(material, out var batch)) _pieces.Add(material, batch = []);
            batch.Add(new((orientation ?? Basis.Identity) * Basis.FromScale(size), centre));
        }

        public void Install(MeshInstance3D member, Transform3D frame)
        {
            var mesh = new ArrayMesh();
            foreach (var (material, batch) in _pieces)
            {
                using var tool = new SurfaceTool();
                tool.Begin(Mesh.PrimitiveType.Triangles);
                tool.SetMaterial(material);
                foreach (var part in batch)
                    TimberHomeStyle.AppendChamferedBox(tool, part, .006f);
                tool.Index();
                tool.Commit(mesh);
            }
            member.MaterialOverride = null;
            member.Mesh = mesh;
            for (var i = 0; i < mesh.GetSurfaceCount(); i++)
                member.SetSurfaceOverrideMaterial(i, null);
            member.GlobalTransform = frame;
        }
    }
}
