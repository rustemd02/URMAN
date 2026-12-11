using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private readonly record struct BabaiClipVertex(Vector3 Position, Vector3 Normal, Vector2 Uv, Color Color)
    {
        public BabaiClipVertex Between(BabaiClipVertex other, float t) => new(Position.Lerp(other.Position, t),
            Normal.Lerp(other.Normal, t).Normalized(), Uv.Lerp(other.Uv, t), Color.Lerp(other.Color, t));
    }

    // Subtract an axis-aligned opening in the supplied frame. Polygon clipping
    // keeps the original perimeter, materials and interpolated UVs; dropping
    // intersecting triangles wholesale would destroy long boards beside a hole.
    internal static void CutBabaiMeshOpening(MeshInstance3D instance, Node3D frame, Aabb opening)
        => CutBabaiMeshOpenings(instance, frame, [opening]);

    // Process a whole elevation in one CPU pass. Rebuilding the mesh after
    // every window repeatedly copied untouched log courses through Godot.
    private static void CutBabaiMeshOpenings(MeshInstance3D instance, Node3D frame, Aabb[] openings)
    {
        if (openings.Length == 0) return;
        var source = instance.Mesh ?? throw new System.InvalidOperationException("Window source mesh is missing.");
        var transform = instance.GetParent() is null ? instance.Transform
            : frame.GlobalTransform.AffineInverse() * instance.GlobalTransform;
        var result = new ArrayMesh();
        for (var section = 0; section < source.GetSurfaceCount(); section++)
        {
            using var arrays = source.SurfaceGetArrays(section);
            var positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            Vector3[] normals = arrays[(int)Mesh.ArrayType.Normal].VariantType == Variant.Type.Nil ? [] : arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            Vector2[] uvs = arrays[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.Nil ? [] : arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            Color[] colors = arrays[(int)Mesh.ArrayType.Color].VariantType == Variant.Type.Nil ? [] : arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            int[] indices = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ? [] : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            using var surface = new SurfaceTool(); surface.Begin(Mesh.PrimitiveType.Triangles);
            var emitted = 0;
            BabaiClipVertex Vertex(int offset)
            {
                var index = indices.Length > 0 ? indices[offset] : offset;
                return new(positions[index], normals.Length > index ? normals[index] : Vector3.Up,
                    uvs.Length > index ? uvs[index] : Vector2.Zero, colors.Length > index ? colors[index] : Colors.White);
            }
            void Emit(BabaiClipVertex v)
            {
                surface.SetNormal(v.Normal); surface.SetUV(v.Uv); surface.SetColor(v.Color);
                surface.AddVertex(v.Position);
                emitted++;
            }
            void Clip(int first, BabaiClipVertex a, BabaiClipVertex b, BabaiClipVertex c)
            {
                var pa = transform * a.Position;
                var pb = transform * b.Position;
                var pc = transform * c.Position;
                var min = pa.Min(pb).Min(pc);
                var max = pa.Max(pb).Max(pc);
                for (var index = first; index < openings.Length; index++)
                {
                    var opening = openings[index];
                    var start = opening.Position;
                    var end = opening.End;
                    if (max.X < start.X || max.Y < start.Y || max.Z < start.Z
                        || min.X > end.X || min.Y > end.Y || min.Z > end.Z) continue;
                    var polygon = new List<BabaiClipVertex>(6) { a, b, c };
                    for (var plane = 0; plane < 6 && polygon.Count >= 3; plane++)
                    {
                        var axis = plane / 2;
                        var minimum = plane % 2 == 0;
                        var limit = minimum ? start[axis] : end[axis];
                        if (minimum ? min[axis] >= limit : max[axis] <= limit) continue;
                        float Distance(BabaiClipVertex v) => minimum
                            ? (transform * v.Position)[axis] - limit : limit - (transform * v.Position)[axis];
                        var inside = new List<BabaiClipVertex>(6);
                        var outside = new List<BabaiClipVertex>(6);
                        for (var edge = 0; edge < polygon.Count; edge++)
                        {
                            var v = polygon[edge]; var next = polygon[(edge + 1) % polygon.Count];
                            var d = Distance(v); var dn = Distance(next);
                            (d >= 0 ? inside : outside).Add(v);
                            if ((d >= 0) != (dn >= 0))
                            {
                                var crossing = v.Between(next, d / (d - dn));
                                inside.Add(crossing); outside.Add(crossing);
                            }
                        }
                        // A surviving fragment can still span another opening.
                        for (var i = 1; i + 1 < outside.Count; i++)
                            Clip(index + 1, outside[0], outside[i], outside[i+1]);
                        polygon = inside;
                    }
                    return;
                }
                Emit(a); Emit(b); Emit(c);
            }
            var count = indices.Length > 0 ? indices.Length : positions.Length;
            for (var offset = 0; offset + 2 < count; offset += 3)
                Clip(0, Vertex(offset), Vertex(offset+1), Vertex(offset+2));
            if (emitted == 0) continue;
            surface.Index();
            surface.Commit(result);
            result.SurfaceSetMaterial(result.GetSurfaceCount() - 1, source.SurfaceGetMaterial(section));
        }
        instance.Mesh = result;
        instance.SetMeta("realWindowOpening", true);
    }
}
