using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // The season is picked before building the village. All positions below use
    // the relocated trees, occupied houses and final gates, in world metres.
    private void BuildSeasonDetails()
    {
        if (VillageSeason.Winter || _studioPreview || AddressRegistry is not { } registry) return;
        var core = GetNode<Node3D>("Act1CoreWorldGreybox");
        var garden = new SeasonGardens { Name = "SeasonGardens" };
        core.AddChild(garden);
        garden.GlobalTransform = Transform3D.Identity;
        garden.SetMeta("presentationOnly", true);
        var layer = core.GetNode<AgentBAct1ExteriorLayer>("AgentBExteriorWorld");
        var canopy = new VillageCanopy(layer.FoliageMesh("WinterLightBirch", "village"));

        // The distant tier is resident even while the two closer tiers stream
        // in and out. Use its transform, never the corners of a birch billboard.
        foreach (var mesh in layer.GetNode<Node3D>("AgentB_PlantedFoliage")
            .FindChildren("Winter*_LOD2", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            if (!mesh.IsVisibleInTree() || !mesh.GetParent().HasMeta("plantVariant")) continue;
            canopy.LeafTree(mesh, mesh.GetParent().GetMeta("plantVariant").AsString());
        }
        foreach (var mesh in core.FindChildren("BranchSkeletonLOD2", "MeshInstance3D", true, false)
            .OfType<MeshInstance3D>())
        {
            if (!mesh.IsVisibleInTree() || !mesh.GetParent().HasMeta("winterVariant")) continue;
            canopy.LeafTree(mesh, mesh.GetParent().GetMeta("winterVariant").AsString());
        }
        foreach (var shrub in core.FindChildren("WinterShrubLOD2", "MeshInstance3D", true, false)
            .OfType<MeshInstance3D>())
            if (shrub.IsVisibleInTree()) canopy.LeafTree(shrub, "WinterBirdCherry");

        var gates = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        foreach (var gate in core.GetNode<Node3D>("YardFences").GetChildren().OfType<Node3D>())
            if (gate.HasMeta("addressId") && gate.HasMeta("inward"))
            {
                gates[gate.GetMeta("addressId").AsString()] = gate.GlobalPosition;
                canopy.Verge(gate.GlobalPosition, gate.GetMeta("inward").AsVector3(),
                    gate.GetMeta("along").AsVector3(), gate.GetMeta("clearWidth").AsSingle() * .5f);
            }

        var lots = (_builtYardLots ?? []).Where(l => l.Kind == "parcel").ToLookup(l => l.Id);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var cherry = layer.FoliageMesh("WinterLightBirdCherry_1", "village");
        var tables = new List<Transform3D>();
        foreach (var wall in FindChildren("*_Street_Wall_LOD0", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            if (wall.Mesh == null || wall.GetParent().Name == VariantAPbrMountedRootName) continue;
            Node? owner = wall.GetParent();
            while (owner != null && !owner.HasMeta("building_id")) owner = owner.GetParent();
            if (owner is not Node3D house || !house.IsVisibleInTree()
                || !registry.Buildings.TryGetValue(house.GetMeta("building_id").AsString(), out var building)
                || building.Role != "residential" || building.AddressId is not { } id
                || !gates.TryGetValue(id, out var gate) || lots[id].FirstOrDefault() is not { } lot
                || !seen.Add(id)) continue;

            var box = wall.GetAabb();
            var facade = wall.ToGlobal(new(box.GetCenter().X, box.Position.Y, box.End.Z));
            var front = wall.GlobalBasis.Z.Normalized();
            var right = Vector3.Up.Cross(front);
            var gateDepth = (gate - facade).Dot(front);
            if (gateDepth < 2.8f) continue;
            var basis = new Basis(right, Vector3.Up, front);
            var seed = TimberHomeStyle.StableHash(id);
            var gateSide = (gate - facade).Dot(right);
            var margin = box.Size.X * wall.GlobalBasis.X.Length() * .5f;
            var side = gateSide < 0 ? 1f : -1f;
            bool InsideGarden(Vector3 p, float radius)
            {
                var point = new Vector2(p.X, p.Z);
                for (int i = 0; i < lot.Corners.Length; i++)
                {
                    var a = lot.Corners[i];
                    var b = lot.Corners[(i + 1) % lot.Corners.Length];
                    if (a.DirectionTo(b).Cross(point - a) > -radius) return false;
                }
                var road = AgentBAct1HeightField.RoadInfo(p.X, p.Z);
                return road.Distance > road.HalfWidth + radius + .5;
            }

            // Work near the wall, clear of the right-hand seni door, gate
            // leaves and centre walk. A few occupied yards, not a row of cafés.
            if (VillageSeason.Cozy && (seed % 7 == 1 || id is "ADR-H032" or "ADR-H049"))
            {
                var seat = facade - right * (margin * .52f) + front * 1.18f;
                if (InsideGarden(seat, .96f) && gateDepth > 3.75f)
                    PlaceTeaTable(tables, seat, basis);
            }

            // Stagger the roadside planting; smaller bushes fill in the
            // corners between fruit trees without covering the house windows.
            var planting = facade + right * (side * (margin + .36f))
                + front * Mathf.Lerp(1.95f, gateDepth - 1.4f, VegetationHash(facade, 13));
            bool NearTable(Vector3 point, float distance) => tables.Any(t =>
            {
                var delta = point - t.Origin;
                return delta.X * delta.X + delta.Z * delta.Z < distance * distance;
            });
            if (NearTable(planting, 1.8f)) planting += front * .84f;
            if (Mathf.Abs((planting - gate).Dot(right)) < 2.15f || !InsideGarden(planting, .95f)) continue;
            if (NearTable(planting, 1.8f)) continue;
            var h = seed % 3 == 1 ? 1.32f : 3.45f + VegetationHash(facade, 37) * 1.34f;
            canopy.Plant(cherry, planting, h);
            var hedge = planting - right * side * .76f + front * .38f;
            if (InsideGarden(hedge, .56f) && !NearTable(hedge, 1.35f)) canopy.Plant(cherry, hedge, .79f);
        }

        if (_babaiNewExterior is { } shell)
        {
            var front = shell.GlobalBasis.Z.Normalized();
            var right = Vector3.Up.Cross(front);
            if (VillageSeason.Cozy)
                // Keep the stool clear of the service gap and shovel drop.
                PlaceTeaTable(tables, shell.ToGlobal(new(.45f, 0, BabaiHousePlan.WallFront + 1.48f)),
                    new Basis(right, Vector3.Up, front));
            // Low fruit bushes below the last window, beyond the porch steps.
            foreach (var x in new[] { 4.38f, 5.29f, 6.05f })
                canopy.Plant(cherry, shell.ToGlobal(new(x, 0, BabaiHousePlan.WallFront + .91f)), .74f + (x - 4f) * .19f);
        }
        canopy.Publish(garden, cherry);
        if (tables.Count > 0) BuildOutdoorTea(garden, tables);
        if (VillageSeason.Summer && !VillageSeason.Day) BuildSummerNight(garden);
        if (VillageSeason.Cozy)
        {
            AudioSettingsService.EnsureBuses();
            AddChild(new SummerCrickets { Name = "YardCrickets", Bus = AudioSettingsService.AmbienceBus });
        }
    }
}
