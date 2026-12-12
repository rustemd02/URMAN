using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>
/// Заречье, the far-bank quarter. Households are generic
/// authored parcels in <see cref="AgentBAct1HeightField.FarBankPlotPath"/> (built by
/// AuthoredWorldDirector with their addresses); this part draws the quarter's streets,
/// the green with its well and the four public buildings named in the same plot.
/// </summary>
public partial class Act1ConnectedWorld
{
    internal readonly NpcWalkSurface NpcStreets = new();

    internal sealed record FarBankRoad(string Id, string Street, Vector2[] Points, float Width)
    {
        public double TerrainHalfWidth { get; init; } = Width * .5;
        public bool FootOnly => Id.StartsWith("walk-", StringComparison.Ordinal);
    }

    internal sealed record FarBankPublic(string Id, string Label, Vector3 Position, float Yaw, Vector2 Size);

    internal static (FarBankRoad[] Roads, FarBankPublic[] Buildings, Vector3 Green) FarBankPlot()
    {
        var district = VillagePlan.Current.Far;
        return (district.Roads, district.Buildings, district.Green);
    }

    // The opening bridge owns the whole ramp, including its endpoint at
    // eight metres. Both the road mesh and the graph stop on that same edge.
    private static Vector2[] FapToNearDeckAxis()
        => [.. AgentBAct1Layout.FapBranchAxis, .. AgentBAct1Layout.BridgeApproachAxis[1..^2],
            RavineBridgeApproach[^1]];

    private static FarBankRoad? FarBankBridgeApproach(FarBankRoad[] roads)
    {
        var north = roads.First(road => road.Id == "yar-north");
        var end = new Vector2(RavineCentreX(RavineBridgeZ) + 8f, RavineBridgeZ);
        var landing = north.Points[0];
        return end.DistanceTo(landing) < .001f ? null
            : new("ravine-east-landing", north.Street, [end, landing], Mathf.Min(3.2f, north.Width));
    }

    private static void AddFarBankQuarter(Node3D farBank)
    {
        var (roads, buildings, _) = FarBankPlot();
        var unified = new List<FarBankRoad>(roads) { VillagePlan.Current.WellWalk };
        if (FarBankBridgeApproach(roads) is { } approach) unified.Add(approach);
        DrawVillageLanes(farBank, "FarBankStreet_", unified);
        foreach (var building in buildings) AddFarBankPublicBuilding(farBank, building);
    }

    /// <summary>A small one-storey public building: plastered walls on a plinth, a pitched
    /// roof, a porch with its door toward the street and a painted name board. Solid
    /// collision covers the walls; the board is presentation only.</summary>
    private static void AddFarBankPublicBuilding(Node3D parent, FarBankPublic spec)
    {
        var (width, depth) = (spec.Size.X, spec.Size.Y);
        var ground = new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) }
            .Select(c => new Vector3(spec.Position.X, 0, spec.Position.Z)
                + new Basis(Vector3.Up, Mathf.DegToRad(spec.Yaw)) * new Vector3(c.Item1 * width * .5f, 0, c.Item2 * depth * .5f))
            .Select(p => AgentBAct1HeightField.CollisionGround(p.X, p.Z)).ToArray();
        var floor = ground.Max() + .3f;
        var building = new Node3D
        {
            Name = "FarBankPublic_" + spec.Id.Replace("far-", ""),
            Position = new Vector3(spec.Position.X, floor, spec.Position.Z),
            RotationDegrees = new Vector3(0, spec.Yaw, 0)
        };
        building.SetMeta("publicRole", spec.Label);
        building.SetMeta("plotOwner", AgentBAct1HeightField.FarBankPlotPath);
        parent.AddChild(building);
        if (spec.Id != "far-police")
        {
            AddFarBankWorkshop(building, spec, floor - ground.Min() + .25f);
            return;
        }

        // The police owner replaces this exact shell and disables its first shape.
        const string wall = "b9c3c9", trim = "e8ecee", roofColour = "4f5b61";
        const float height = 3.1f;
        var plinth = floor - ground.Min() + .25f;
        AddVisualBox(building, "Plinth", new(width + .3f, plinth, depth + .3f), new(0, -plinth * .5f, 0), "7d786f", "stone_foundation");
        AddVisualBox(building, "Walls", new(width, height, depth), new(0, height * .5f, 0), wall, "plaster");
        AddVisualPitchedRoof(building, "Roof", width, depth, height, Mathf.Min(width, depth) * .28f, .45f, roofColour);
        AddRoofSnowCap(building, "RoofSnow", width, depth, height, Mathf.Min(width, depth) * .28f, .45f);
        var front = depth * .5f;
        // Windows on the front, either side of the door; the door faces the street (+Z).
        foreach (var x in new[] { -width * .3f, width * .3f })
        {
            AddVisualBox(building, "WindowFrame" + x, new(1.3f, 1.3f, .08f), new(x, 1.7f, front + .04f), trim, "wood_painted_trim");
            AddVisualBox(building, "WindowGlass" + x, new(1.1f, 1.1f, .09f), new(x, 1.7f, front + .05f), "37424c", "frost_window");
        }
        AddVisualBox(building, "Door", new(1.1f, 2.1f, .08f), new(0, 1.05f, front + .05f), "5b4636", "wood");
        // Porch at floor level, then ordinary 17 cm steps down to the actual ground in front.
        var porchDepth = 1.5f;
        var porchHeight = floor - ground.Min() + .3f;
        AddVisualBox(building, "Porch", new(2.6f, porchHeight, porchDepth), new(0, -porchHeight * .5f, front + porchDepth * .5f), "8c877d", "stone_foundation");
        var foot = building.ToGlobal(new Vector3(0, 0, front + porchDepth + 1.2f));
        var drop = floor - (float)AgentBAct1HeightField.CollisionGround(foot.X, foot.Z);
        var steps = drop < .05f ? 0 : Mathf.CeilToInt(drop / .17f);
        // Where a visitor stands before climbing: just past the lowest tread.
        building.SetMeta("porchFoot", building.ToGlobal(new Vector3(0, 0, front + porchDepth + .34f * steps + .6f)));
        var stepShapes = new List<(Vector3 Size, Vector3 At)>();
        for (var i = 0; i < steps; i++)
        {
            var top = -drop + (i + 1) * drop / (steps + 1);
            var run = .34f * (steps - i);
            var size = new Vector3(2.2f, top + drop + .3f, run);
            var at = new Vector3(0, top - size.Y * .5f, front + porchDepth + run * .5f);
            AddVisualBox(building, $"PorchStep{i}", size, at, "8c877d", "stone_foundation");
            stepShapes.Add((size, at));
        }
        AddVisualBox(building, "Canopy", new(2.8f, .1f, 1.4f), new(0, 2.5f, front + .7f), "e6ebef", "snow_roof");
        // Reuse the inventory's ImageGen W05 painted-wood material on the board;
        // exact lettering stays separate (see the far_bank_signs.md passport).
        AddVisualBox(building, "NameBoard", new(Mathf.Min(width - .6f, 3.2f), .62f, .06f), new(0, 2.85f, front + .07f), trim, "wood_painted_trim");
        var label = new Label3D
        {
            Name = "NameBoardText", Text = spec.Label.ToUpperInvariant(), FontSize = 64, PixelSize = .0045f,
            Modulate = new Color(.16f, .17f, .2f), Position = new Vector3(0, 2.85f, front + .105f), DoubleSided = false,
            OutlineSize = 0, Width = 640, AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        building.AddChild(label);
        AddVisualBox(building, "PoliceStripe", new(width + .01f, .22f, depth + .01f), new(0, 2.25f, 0), "2f5d9a", "plaster");

        var body = new StaticBody3D { Name = "FarBankPublicBody", CollisionLayer = 1, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(width, height, depth) }, Position = new(0, height * .5f, 0) });
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(width + .3f, plinth, depth + .3f) }, Position = new(0, -plinth * .5f, 0) });
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(2.6f, porchHeight, porchDepth) }, Position = new(0, -porchHeight * .5f, front + porchDepth * .5f) });
        foreach (var (size, at) in stepShapes)
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = at });
        building.AddChild(body);
    }

}
