using Godot;
using System.Collections.Generic;

namespace Urman.Godot;

public partial class MilashMarket
{
    // One surface per atlas for the entire shop. The holder is part of the rack,
    // the ink sits just inside its lip. UVs have a half-texel inset.
    private readonly List<PrintFace> _printQueue = [];
    private readonly StandardMaterial3D _slotRubber = TillFinish("273936", .68f);
    private sealed record PrintFace(bool Header, int Cell, Vector2 Size, Transform3D Pose);

    private void PrintCard(Node3D owner, ShellBatch parts, Vector3 position, int cell, bool header = false, float width = .278f)
    {
        float height = header ? width/9 : width*140/512;
        float rim = header ? .012f : .004f;
        parts.Box(_slotRubber, position, new(width+rim*3, height+rim*2, rim*1.6f));
        foreach (var side in new[]{-1f, 1f})
        {
            parts.Box(_rail, position + new Vector3(0,side*(height+rim)*.5f,rim*.68f),
                new(width+rim*3,rim,rim));
            if (header)
            {
                parts.Box(_rail,position+new Vector3(side*(width+rim)*.5f,0,rim*.68f),
                    new(rim,height,rim));
                parts.Bead(_rail,position+new Vector3(side*(width*.5f+.002f),0,rim),new(.006f,.006f,.004f));
            }
        }
        var pose = owner.Transform * new Transform3D(Basis.Identity,position + Vector3.Back*(rim*.84f));
        _printQueue.Add(new(header,cell,new(width,height),pose));
    }

    private static string PrintPath(bool header) =>
        "res://assets/generated/milash/" + (header ? "departments.png" : "prices.png");

    private MeshInstance3D MountPrint(bool header, Texture2D? prepared)
    {
        string name = header ? "departments" : "prices";
        string path = PrintPath(header);
        Texture2D texture;
        if (prepared is not null) texture = prepared;
        else if (ResourceLoader.Exists(path)) texture = ResourceLoader.Load<Texture2D>(path);
        else
        {
            using var pixels = Image.LoadFromFile(ProjectSettings.GlobalizePath(path));
            pixels.GenerateMipmaps();
            texture = ImageTexture.CreateFromImage(pixels);
        }
        float columns = header ? 1 : 8, rows = header ? 12 : 13;
        var pad = new Vector2(.5f/texture.GetWidth(),.5f/texture.GetHeight());
        using var graphics = new SurfaceTool();
        graphics.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var face in _printQueue)
        {
            if (face.Header != header) continue;
            var col = face.Cell % (int)columns;
            var row = face.Cell / (int)columns;
            void Vertex(int u, int v)
            {
                var uv = new Vector2((col+u)/columns,(row+v)/rows) + pad*new Vector2(1-2*u,1-2*v);
                graphics.SetUV(uv);
                graphics.SetNormal(face.Pose.Basis.Z);
                graphics.AddVertex(face.Pose * new Vector3(face.Size.X*(u-.5f),face.Size.Y*(.5f-v),0));
            }
            Vertex(0,0); Vertex(1,0); Vertex(1,1);
            Vertex(0,0); Vertex(1,1); Vertex(0,1);
        }
        var paint = new StandardMaterial3D
        {
            AlbedoTexture=texture, Roughness=.68f, MetallicSpecular=.16f, EmissionEnabled=true,
            EmissionTexture=texture, Emission=Colors.White, EmissionEnergyMultiplier=header ? .54f : .11f,
            EmissionOperator=BaseMaterial3D.EmissionOperatorEnum.Multiply,
            TextureFilter=BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        var ink = new MeshInstance3D { Name=name, Mesh=graphics.Commit(), MaterialOverride=paint,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd=header ? 24 : 14 };
        AddChild(ink);
        return ink;
    }
}
