using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

// Each meadow shares one opaque, root-shaded tuft mesh across all of its
// clumps. Vary height, heading and pigment per instance, without contacts.
internal sealed class SummerVerge
{
    private readonly List<(Transform3D Placement, Color Tint)> _tufts = new();

    internal void Add(Random random, Vector3 root, float height, float dry)
    {
        var width = .12f + height * .64f;
        var basis = Basis.Identity.Rotated(Vector3.Up, random.NextSingle() * Mathf.Tau)
            .Scaled(new Vector3(width, height, width));
        var color = new Color(.32f, .52f, .17f).Lerp(new Color(.96f, .72f, .29f), dry);
        _tufts.Add((new Transform3D(basis, root - Vector3.Up * .035f), color));
    }

    internal void Plant(Node3D world, string name)
    {
        if (_tufts.Count == 0) return;
        using var grass = new SurfaceTool();
        grass.Begin(Mesh.PrimitiveType.Triangles);
        var random = new Random(476);
        for (var blade = 0; blade < 11; blade++)
        {
            var axis = Vector2.FromAngle(blade * 2.4f);
            var lean = new Vector3(axis.X, 0, axis.Y);
            var root = lean * random.NextSingle() * .54f;
            var side = new Vector3(axis.Y, 0, -axis.X) * (.034f + random.NextSingle() * .033f);
            var rise = Vector3.Up * (.56f + .44f * random.NextSingle());
            var stem = root + rise * .57f + lean * .10f;
            var tip = root + rise + lean * .54f + Vector3.Right * .14f;
            grass.SetNormal((Vector3.Up + lean * .8f).Normalized());
            var start = blade * 5;
            grass.SetColor(new Color(.18f, .23f, .12f));
            grass.AddVertex(root - side);
            grass.AddVertex(root + side);
            grass.SetColor(new Color(.64f, .68f, .44f));
            grass.AddVertex(stem - side * .6f);
            grass.AddVertex(stem + side * .6f);
            grass.SetColor(Colors.White);
            grass.AddVertex(tip);
            foreach (var v in new[] { 0, 1, 2, 2, 1, 3, 2, 3, 4 }) grass.AddIndex(start + v);
        }

        var instances = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true, Mesh = grass.Commit(), InstanceCount = _tufts.Count
        };
        for (var i = 0; i < _tufts.Count; i++)
        {
            instances.SetInstanceTransform(i, _tufts[i].Placement);
            instances.SetInstanceColor(i, _tufts[i].Tint);
        }
        world.AddChild(new MultiMeshInstance3D
        {
            Name = name, Multimesh = instances,
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true, Roughness = .96f, MetallicSpecular = 0f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }
}
