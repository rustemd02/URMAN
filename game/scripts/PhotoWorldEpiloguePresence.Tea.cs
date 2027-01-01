using System;
using Godot;

namespace Urman.Godot;

public partial class PhotoWorldEpiloguePresence
{
    private Action? _putTeaBack;
    private Vector3 _familyTeaCentre;
    private Vector3 FamilyTeaPoint => _putTeaBack is null
        ? _teaCup!.GlobalPosition + Vector3.Up * .028f : ToGlobal(_familyTeaCentre);

    private void SetFamilyTea(bool seated)
    {
        if (!seated)
        {
            _putTeaBack?.Invoke();
            _putTeaBack = null;
            return;
        }
        if (_putTeaBack is not null || GetParent() is not StyleBenchmarkZone home
            || _teaCup is not { } cup
            || home.GetNodeOrNull<MeshInstance3D>("TeaSurface") is not { } tea
            || home.GetNodeOrNull<MeshInstance3D>("TeaTablecloth") is not { } cloth
            || home.GetNodeOrNull<MeshInstance3D>("TeaService") is not { Mesh: ArrayMesh original } service
            || home.GetNodeOrNull<Node3D>("GeneratedHouseInteriorAct1")?.FindChild(
                "HouseInterior_TableTray_LOD0", true, false) is not MeshInstance3D { MaterialOverride: ShaderMaterial tray })
            return;

        // MansurDesk bakes the right setting and the fruit into one room-space
        // surface. Only the cup, tea and saucer are within 9 cm of this seat.
        var saucer = tray.GetShaderParameter("saucer").AsVector3();
        var right = new Vector3(1.219f, cloth.Position.Y, -2.036f);
        using var arrays = original.SurfaceGetArrays(0);
        var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        for (int i = 0; i < points.Length; i++)
            if (Mathf.Abs(points[i].X - saucer.X) < .09f && Mathf.Abs(points[i].Z - saucer.Z) < .09f)
                points[i] += right - saucer;
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        var served = new ArrayMesh();
        served.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        service.Mesh = served;
        tray.SetShaderParameter("saucer", right);

        // Leave the ledger, album, photograph and phone where the player
        // last saw them. Turn the left handle towards the seated reader.
        var oldCup = cup.Transform;
        var oldTea = tea.Position;
        var shift = new Vector3(-.95f - cup.Position.X, 0f, -2.004f - cup.Position.Z);
        cup.Position += shift;
        cup.RotateY(Mathf.DegToRad(-156f));
        tea.Position += shift;
        var rightTea = right + Vector3.Up * .086f;
        _familyTeaCentre = tea.Position.Lerp(rightTea, .5f);

        var steam = new Node3D { Name = "FamilyCupSteam" };
        AddChild(steam);
        if (home.GetNodeOrNull<MeshInstance3D>("ArrivalTeaSteam")?.Mesh is QuadMesh { Material: { } vapour })
        {
            var wisp = new QuadMesh { Size = new(.132f, .163f), Material = vapour };
            foreach (var surface in new[] { tea.Position, rightTea })
                steam.AddChild(new MeshInstance3D
                {
                    Mesh = wisp, Position = surface + Vector3.Up * (wisp.Size.Y * .5f),
                    Transparency = .42f, VisibilityRangeEnd = 6f,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
        }
        _putTeaBack = () =>
        {
            steam.Visible = false;
            steam.QueueFree();
            cup.Transform = oldCup;
            tea.Position = oldTea;
            service.Mesh = original;
            tray.SetShaderParameter("saucer", saucer);
        };
    }
}
