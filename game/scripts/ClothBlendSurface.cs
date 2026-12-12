using Godot;
using SurfaceArrays = Godot.Collections.Array;

namespace Urman.Godot;

// Shared by the skinned wardrobe and the room fabrics. Only the bake needs
// this scratch space. At playback the renderer just interpolates the targets.
internal sealed class ClothBlendSurface
{
    internal Vector3[] Points { get; }
    private readonly int[] _indices;
    private readonly Vector3[] _normals, _rest, _bent;
    private readonly float[] _tangents;

    internal ClothBlendSurface(SurfaceArrays source)
    {
        Points = source[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        _indices = source[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil
            ? [] : source[(int)Mesh.ArrayType.Index].AsInt32Array();
        _normals = source[(int)Mesh.ArrayType.Normal].VariantType == Variant.Type.Nil
            ? [] : source[(int)Mesh.ArrayType.Normal].AsVector3Array();
        _tangents = source[(int)Mesh.ArrayType.Tangent].VariantType == Variant.Type.Nil
            ? [] : source[(int)Mesh.ArrayType.Tangent].AsFloat32Array();
        _rest = new Vector3[Points.Length];
        _bent = new Vector3[Points.Length];
        Accumulate(Points, _rest);
    }

    private void Accumulate(Vector3[] vertices, Vector3[] areas)
    {
        // A curtain has separate front and back faces. A shirt can have
        // duplicate UV seams. Respect both by using the original topology.
        int count = _indices.Length != 0 ? _indices.Length : vertices.Length;
        for (int i = 0; i + 2 < count; i += 3)
        {
            int a = _indices.Length == 0 ? i : _indices[i];
            int b = _indices.Length == 0 ? i + 1 : _indices[i + 1];
            int c = _indices.Length == 0 ? i + 2 : _indices[i + 2];
            var area = (vertices[b] - vertices[a]).Cross(vertices[c] - vertices[a]);
            areas[a] += area;
            areas[b] += area;
            areas[c] += area;
        }
    }

    internal SurfaceArrays Fold(Vector3[] vertices)
    {
        var shape = new SurfaceArrays();
        shape.Resize((int)Mesh.ArrayType.Max);
        shape[(int)Mesh.ArrayType.Vertex] = vertices;
        if (_normals.Length == 0) return shape;

        // Rotate the authored shading frame by the change of slope. Replacing
        // normals with face averages would erase the tailor's smooth seams.
        System.Array.Clear(_bent);
        Accumulate(vertices, _bent);
        var normals = (Vector3[])_normals.Clone();
        var tangents = (float[])_tangents.Clone();
        for (var i = 0; i < vertices.Length; i++)
        {
            if (_rest[i] == _bent[i] || _rest[i].LengthSquared() < 1e-16f || _bent[i].LengthSquared() < 1e-16f)
                continue;
            var turn = new Quaternion(_rest[i].Normalized(), _bent[i].Normalized());
            normals[i] = turn * normals[i];
            if (tangents.Length == 0) continue;
            int k = i * 4;
            var along = turn * new Vector3(tangents[k], tangents[k+1], tangents[k+2]);
            tangents[k] = along.X;
            tangents[k+1] = along.Y;
            tangents[k+2] = along.Z;
            // Keep the bitangent sign in the fourth component.
        }
        shape[(int)Mesh.ArrayType.Normal] = normals;
        if (tangents.Length != 0) shape[(int)Mesh.ArrayType.Tangent] = tangents;
        return shape;
    }
}
