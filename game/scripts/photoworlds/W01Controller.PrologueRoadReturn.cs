using System;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private const float RoadChoiceAt = 34f;
    private readonly bool[] _roadChoiceNoticed = new bool[2];

    private void BuildPrologueRoadReturn(Node3D owner)
    {
        var (along, across) = PrologueStopAxes();
        var basis = new Basis(new Vector3(along.X, 0f, along.Y), Vector3.Up,
            new Vector3(across.X, 0f, across.Y));
        foreach (var side in new[] { -1f, 1f })
        {
            var distance = side * RoadChoiceAt;
            var postAt = StopPoint(StopRoadNear - .65f + PrologueRoadBend(distance), distance);
            var post = RuralPropGeometry.Block(owner, "BendReflector" + side,
                new Vector3(.10f, .90f, .12f), postAt + Vector3.Up * .45f,
                RuralPropMaterials.Surface("wood", "bfc4c7"));
            post.Basis = basis;
            RuralPropGeometry.Block(owner, "BendReflectorBand" + side,
                new Vector3(.115f, .15f, .135f), postAt + Vector3.Up * .70f,
                RuralPropMaterials.Surface("metal", "706453"));
        }
    }

    private void ProcessPrologueRoadChoice(Vector2 feet)
    {
        if (_loop != Loop.Door || !InsidePrologueRoadContinuation(feet)) return;
        var (_, across) = PrologueStopAxes();
        var distance = (feet - new Vector2(PrologueTrailNodes[0].X, PrologueTrailNodes[0].Z)).Dot(across);
        var side = distance < 0f ? 0 : 1;
        if (_roadChoiceNoticed[side] || Math.Abs(distance) < RoadChoiceAt - 2f) return;
        _roadChoiceNoticed[side] = true;
        ShowNightmareThought("За поворотом сугробы по пояс. К тропе надо от остановки.", 4);
    }
}
