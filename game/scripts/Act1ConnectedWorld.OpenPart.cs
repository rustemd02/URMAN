using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>Street construction and clearance of unowned scenery on the near bank.</summary>
public partial class Act1ConnectedWorld
{
    internal static District OpenPartPlot() => VillagePlan.Current.Open;

    /// <summary>Unified walk and drive surface for the open part; the paved square
    /// owns every road fragment inside PlazaRect.</summary>
    private static void AddOpenPartStreets(Node3D core, FarBankRoad[] approaches)
    {
        var root = new Node3D { Name = "OpenPartStreets" };
        root.SetMeta("plotOwner", AgentBAct1Layout.OpenPartPlotPath);
        core.AddChild(root);
        var roads = new List<FarBankRoad>(OpenPartPlot().Roads)
        {
            new("main-axis", "tukay", AgentBAct1Layout.MainRoadAxis, 4.5f),
            new("fap-bridge-approach", "urman", FapToNearDeckAxis(), 3.8f),
            new("walk-house-path", "tukay", AgentBAct1Layout.HousePathAxis, 1.15f),
            new("plaza-drive", "urman", AgentBAct1Layout.PlazaDriveAxis, 4.0f),
            new("walk-plaza-loop", "urman", AgentBAct1Layout.PlazaWalkAxis, 2.4f)
        };
        roads.AddRange(ArrivalPaths.All);
        roads.AddRange(approaches);
        DrawVillageLanes(root, "OpenPartStreet_", roads);
    }

    // Older optional scenery is imported with the exterior kits. Collect only
    // unowned members, preserving interactive families and the authored plots.
    // The survey, not a second approximation of every road, owns the clearances.
    private void ClearOpenPartOfLegacyPresentation()
    {
        if (OpenPartPlot().Lots.Length == 0) return;
        var clearLots = OpenPartPlot().Lots.Where(lot => lot.Kind == "parcel").ToArray();
        static bool OnStreet(Vector2 p) => AgentBAct1HeightField.IsVillageRoadAt(p.X, p.Y, .4f);
        static bool OnParcel(Vector2 p) => AgentBAct1HeightField.InsideHouseholdClearance(p);
        string? LotAt(Vector2 p) => AgentBAct1Layout.InsidePlaza(p) ? "plaza"
            : clearLots.FirstOrDefault(lot => lot.Contains(p))?.Id;
        var targets = new List<(InteractionTarget Target, Vector2 Point, bool Owned)>();
        var candidates = new List<(Node3D Node, bool Foliage)>();
        var keepNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "AuthoredWorldDirector", "AgentB_TerrainCollision", "AgentB_TerrainRoadKit", "SettlementAddressPresentation",
            "VillageMosqueComplex", "SovkhozSquare", "TamaraFenceQuest", "VillageRavine", "RavineFarBank",
            "OpenPartStreets", "Act1NpcPresentation", "CarryCoordinator", "babay-abi-house",
            "FapExterior", "fap-clinic-yard", "VillageForestGorge", "ZiratMemoryField",
            "VillageVehicles", "PolicePost", "PoliceParking", "FarBankPublic_police"
        };
        var stack = new Stack<(Node Node, bool Keep, bool Foliage, bool Owned)>();
        stack.Push((this, false, false, false));
        while (stack.TryPop(out var item))
        {
            var (node, keep, foliage, owned) = item;
            var name = node.Name.ToString();
            owned |= name is "AuthoredWorldDirector" or "SettlementAddressPresentation";
            if (node is InteractionTarget target && target.IsInsideTree())
                targets.Add((target, new(target.GlobalPosition.X, target.GlobalPosition.Z), owned));
            if (node is Node3D retired && retired.HasMeta(KitPlacementTakeover.RetiredMeta))
            {
                KitPlacementTakeover.Retire(retired);
                continue;
            }
            keep |= node is InteractionTarget or CharacterBody3D or VehicleBody3D or CarryableProp
                || keepNames.Contains(name) || name.StartsWith("Babai", StringComparison.Ordinal)
                || node.HasMeta("placementOwner");
            if (!keep)
            {
                foliage |= name.Contains("Foliage", StringComparison.Ordinal) || name.Contains("Tree", StringComparison.Ordinal)
                    || name.Contains("Birch", StringComparison.Ordinal) || name.Contains("Conifer", StringComparison.Ordinal)
                    || name.Contains("Shrub", StringComparison.Ordinal);
                if (node is MeshInstance3D or CollisionShape3D or MultiMeshInstance3D)
                    candidates.Add(((Node3D)node, foliage));
            }
            for (var i = node.GetChildCount() - 1; i >= 0; i--)
                stack.Push((node.GetChild(i), keep, foliage, owned));
        }
        bool Clears(bool foliage, Vector2 p) => OnStreet(p)
            || (foliage ? OnParcel(p) || AgentBAct1Layout.InsidePlaza(p) : LotAt(p) is not null);
        var nearTarget = new List<string>();
        bool NearTarget(Node node, Vector2 p)
        {
            var nearby = false;
            foreach (var target in targets)
                if (target.Point.DistanceSquaredTo(p) < 1.6f * 1.6f) { nearby = true; break; }
            if (!nearby) return false;
            nearTarget.Add(System.FormattableString.Invariant($"{node.GetPath()}@{p.X:0.0},{p.Y:0.0}"));
            return true;
        }

        int hidden = 0, shapes = 0, instances = 0;
        foreach (var (node, foliage) in candidates)
        {
            if (node is MeshInstance3D { Mesh: { } source } mesh && mesh.IsVisibleInTree())
            {
                var box = mesh.GlobalTransform * source.GetAabb();
                if (box.Size.LengthSquared() > 40f * 40f) continue;
                var centre = box.GetCenter();
                var p = new Vector2(centre.X, centre.Z);
                if (!Clears(foliage, p) || NearTarget(mesh, p)) continue;
                HidePresentationNode(mesh);
                hidden++;
            }
            else if (node is CollisionShape3D { Disabled: false } shape
                && shape.Shape is not (ConcavePolygonShape3D or HeightMapShape3D))
            {
                var p = new Vector2(shape.GlobalPosition.X, shape.GlobalPosition.Z);
                if (!Clears(foliage, p) || NearTarget(shape, p)) continue;
                shape.Disabled = true;
                shapes++;
            }
            else if (node is MultiMeshInstance3D { Multimesh: { } mm } multi)
            {
                var count = mm.VisibleInstanceCount < 0 ? mm.InstanceCount : mm.VisibleInstanceCount;
                for (var i = 0; i < count; i++)
                {
                    var t = mm.GetInstanceTransform(i);
                    var at = multi.GlobalTransform * t.Origin;
                    if (!Clears(true, new(at.X, at.Z))) continue;
                    // Plant indices also identify matching contacts and seasonal instances.
                    // Preserve them across this pass even when a stem is retired.
                    mm.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.One * .0001f), t.Origin + Vector3.Down * 40f));
                    instances++;
                }
            }
        }
        foreach (var (target, p, owned) in targets)
        {
            if (owned) continue;
            var street = OnStreet(p);
            if (street || OnParcel(p))
                GD.Print(System.FormattableString.Invariant(
                    $"open-part-conflict|{target.GetPath()}|{p.X:0.0}|{p.Y:0.0}|{(street ? "street" : "parcel " + LotAt(p))}"));
        }
        foreach (var item in nearTarget.Distinct().Take(60)) GD.Print("open-part-kept-near-interaction|" + item);
        GD.Print($"act1-open-part-clear: hiddenMeshes={hidden} disabledShapes={shapes} sunkInstances={instances} keptNearInteraction={nearTarget.Count}");
    }
}
