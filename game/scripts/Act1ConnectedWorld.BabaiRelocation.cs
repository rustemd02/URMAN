using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>
/// Relayout v3, stage 5 (author 2026-10-01/02: «дом бабая вывести к дороге, чтобы прямо на
/// дороге стоял»; «на территории дедушки очень много хозпостроек — все снеси»).
/// The yard is authored by many builders in its old frame, deep behind the street. Once
/// they have all run, the household is carried as one rigid body by
/// <see cref="BabaiRelocation"/>: the house with its interior, the bath, the workshop, gates,
/// fences, yard props, the interactions standing in the yard and their collision. The ground
/// under the new footprint is the old yard's own ground (see AgentBAct1HeightField.Ground),
/// so its anchors share one datum. The entrance aligns to the final approach path,
/// the bath sits at the back, and the watching-forms fragment stands beyond the fence.
/// </summary>
public partial class Act1ConnectedWorld
{
    private static readonly string[] BabaiRelocationSkipped =
    [
        "AgentB_TerrainRoadKit", "AgentB_TerrainCollision", "AgentB_PlantedFoliage", "AuthoredWorldDirector",
        "SettlementAddressPresentation", "StreetFrontages", "VillageVehicles", "VillageForestGorge", "VillageRavine",
        "SovkhozSquare", "OpenPartStreets", "RavineFarBank",
        "KaraForestEdge", "TamaraFenceQuest", "MainStreetSnowBanks",
    ];

    private void RelocateBabaiHousehold()
    {
        foreach (var job in RelocateBabaiHouseholdJobs()) job();
    }

    private IEnumerable<Action> RelocateBabaiHouseholdJobs()
    {
        var core = GetNode<Node3D>("Act1CoreWorldGreybox");
        var kit = core.GetNode<Node3D>("Act1AuthoredExteriorKitPresentation");
        var transform = BabaiRelocation.Transform;
        var moved = new List<Node3D>();
        var cleared = 0;
        void Move(Node3D node)
        {
            // PrepareHousehold also selects roots by name before Skipped runs.
            // The street gate is already in its final frame with its latch and contacts.
            if (node.HasMeta("babaiRelocated")) return;
            node.GlobalTransform = transform * node.GlobalTransform;
            node.SetMeta("babaiRelocated", true);
            moved.Add(node);
        }
        bool Skipped(Node node)
        {
            var name = node.Name.ToString();
            return BabaiRelocationSkipped.Contains(name) || name.Contains("Neighbor", StringComparison.Ordinal)
                || node is MultiMeshInstance3D || node.HasMeta("babaiRelocated")
                || node is CollisionShape3D { Shape: ConcavePolygonShape3D or HeightMapShape3D } && !node.HasMeta("authoredSourceMesh");
        }
        static bool OwnInside(Node3D node, Dictionary<Shape3D, Aabb> shapeBounds)
        {
            static bool AllCornersInside(Aabb box)
            {
                if (box.Size.LengthSquared() > 40f * 40f) return false;
                var first = box.Position;
                var last = box.End;
                return BabaiRelocation.InsideOldYard(first.X, first.Z, .6f)
                    && BabaiRelocation.InsideOldYard(first.X, last.Z, .6f)
                    && BabaiRelocation.InsideOldYard(last.X, first.Z, .6f)
                    && BabaiRelocation.InsideOldYard(last.X, last.Z, .6f);
            }

            if (node is CollisionShape3D { Shape: { } shape } collision && shape is not HeightMapShape3D)
            {
                // Shared shapes have one local envelope, but every placement has its own transform.
                if (!shapeBounds.TryGetValue(shape, out var local))
                {
                    if (shape is BoxShape3D boxShape)
                    {
                        var size = boxShape.Size;
                        local = new Aabb(-size * .5f, size);
                    }
                    else local = shape.GetDebugMesh().GetAabb();
                    shapeBounds.Add(shape, local);
                }
                return AllCornersInside(collision.GlobalTransform * local);
            }
            if (node is VisualInstance3D visual && node is not Light3D)
                return AllCornersInside(visual.GlobalTransform * visual.GetAabb());
            var origin = node.GlobalPosition;
            return BabaiRelocation.InsideOldYard(origin.X, origin.Z);
        }
        static bool OwnOnNewPlot(Node3D node)
        {
            if (node is VisualInstance3D visual && node is not Light3D)
            {
                var box = visual.GlobalTransform * visual.GetAabb();
                if (box.Size.Length() > 40f) return false;
                var centre = box.GetCenter();
                return BabaiRelocation.OutsideNewYard(centre.X, centre.Z) <= Mathf.Min(4f, box.Size.Length() * .25f + .3f);
            }
            var origin = node.GlobalPosition;
            return BabaiRelocation.OutsideNewYard(origin.X, origin.Z) <= .3f;
        }

        IEnumerable<Action> PrepareHousehold()
        {
            // The west-boundary kit anchor remains available to Studio. Retire
            // the obsolete rail before moving the bathhouse and its woodpile.
            foreach (var path in new[] { "BabaiYardAuthoredFence", "BabaiYardAuthoredShed", "DistantPerimeterParcels/PerimeterWestStreetShed",
                         "DistantPerimeterParcels/BabaiEastDepthParcel", "BabaiYardAuthoredParcels/BabaiYardWestDepthBanyaYardParcel" })
                yield return () =>
                {
                    if (kit.GetNodeOrNull(path) is not { } outbuilding) return;
                    if (path == "BabaiYardAuthoredFence")
                    {
                        if (FindDescendants<InteractionTarget>(outbuilding).Any())
                            throw new InvalidOperationException("The obsolete yard fence carries gameplay.");
                        SetMeta("banyaYardStrandedFenceRetired", true);
                    }
                    HidePresentationNode(outbuilding);
                    outbuilding.SetMeta("suppressionReason", "relayout v3 stage 5: babai yard keeps only house, bath, workshop and firewood");
                };
            // MakeInteractionBox attaches these two ray targets directly to
            // the village. No traversal of every mesh and NPC is necessary.
            foreach (var name in new[] { "Discovery_shed-loft-roofline", "Discovery_underdeck-rattle" })
                yield return () =>
                {
                    if (_zoneInstances["village_day"].GetNodeOrNull<InteractionTarget>(name) is { } target)
                        RetireInteraction(target, "the loft barn was removed with the other outbuildings");
                };
            yield return () => Move(_zoneInstances["house_old_pc"]);
            foreach (var root in core.GetChildren().OfType<Node3D>().Concat(kit.GetChildren().OfType<Node3D>()))
            {
                var name = root.Name.ToString();
                if ((name.StartsWith("Babai", StringComparison.Ordinal) || name is "YardRepairCorner" or "WatchingFormsPilot" or "RearYardGate")
                    && !name.Contains("Neighbor", StringComparison.Ordinal) && name != "BabaiYardAuthoredParcels")
                    yield return () => Move(root);
            }
            if (core.GetNodeOrNull<Node3D>("HouseExteriorApproach") is { } approach)
                foreach (var root in approach.GetChildren().OfType<Node3D>().Where(n => n.Name.ToString().StartsWith("Babai", StringComparison.Ordinal)
                             && !n.Name.ToString().Contains("Neighbor", StringComparison.Ordinal)))
                    yield return () => Move(root);
        }

        // A resumable depth-first equivalent of the original recursive Inside.
        // Each eligible node reads GetChildren once. Drop the old-plot shape
        // cache and dispose native arrays on completion or cancellation.
        IEnumerable<Action> CacheBounds(Node[] roots, Dictionary<Node, bool> cache, bool newPlot)
        {
            var frames = new Stack<(Node Node, global::Godot.Collections.Array<Node> Children, int Next, bool Result)>();
            var shapeBounds = newPlot ? null : new Dictionary<Shape3D, Aabb>();
            void Push(Node node)
            {
                if (cache.ContainsKey(node)) return;
                if (Skipped(node) || newPlot && node is (InteractionTarget or RuntimeBridge))
                { cache[node] = false; return; }
                var own = node is Node3D spatial && (newPlot ? OwnOnNewPlot(spatial) : OwnInside(spatial, shapeBounds!));
                if (node.GetChildCount() == 0) { cache[node] = own; return; }
                frames.Push((node, node.GetChildren(), 0, own));
            }
            try
            {
                foreach (var root in roots)
                {
                    yield return () => Push(root);
                    while (frames.Count > 0)
                        yield return () =>
                        {
                            for (var work = 0; work < 128 && frames.Count > 0; work++)
                            {
                                var frame = frames.Pop();
                                if (frame.Next >= frame.Children.Count)
                                {
                                    cache[frame.Node] = frame.Result;
                                    ((global::Godot.Collections.Array)frame.Children).Dispose();
                                    continue;
                                }
                                var child = frame.Children[frame.Next];
                                if (!cache.TryGetValue(child, out var childInside))
                                {
                                    frames.Push(frame);
                                    Push(child);
                                    continue;
                                }
                                if (!childInside && child is Node3D) frame.Result = false;
                                frame.Next++;
                                frames.Push(frame);
                            }
                        };
                }
            }
            finally
            {
                shapeBounds?.Clear();
                foreach (var frame in frames) ((global::Godot.Collections.Array)frame.Children).Dispose();
            }
        }

        IEnumerable<Action> VisitCached(Node[] roots, Dictionary<Node, bool> cache, bool clear)
        {
            var pending = new Stack<Node>();
            for (var index = roots.Length - 1; index >= 0; index--) pending.Push(roots[index]);
            while (pending.Count > 0)
                yield return () =>
                {
                    var wholeSubtrees = 0;
                    for (var work = 0; work < 128 && pending.Count > 0 && wholeSubtrees < 4; work++)
                    {
                        var node = pending.Pop();
                        if (Skipped(node) || clear && node is (InteractionTarget or RuntimeBridge)) continue;
                        var eligible = node is Node3D && cache.GetValueOrDefault(node)
                            && (!clear || node.GetParent() is { } parent && parent != core && parent != _zoneInstances["village_day"]);
                        if (eligible)
                        {
                            if (clear)
                            {
                                HidePresentationNode(node);
                                node.SetMeta("suppressionReason", "relayout v3 stage 5: the babai yard now stands here");
                                cleared++;
                            }
                            else Move((Node3D)node);
                            wholeSubtrees++;
                            continue;
                        }
                        if (node.GetChildCount() == 0) continue;
                        var children = node.GetChildren();
                        using var childrenOwner = (global::Godot.Collections.Array)children;
                        for (var index = children.Count - 1; index >= 0; index--) pending.Push(children[index]);
                    }
                };
        }

        foreach (var job in ProfileAuthoredBuildJobs("relocate-babai-prepare", PrepareHousehold())) yield return job;
        var roots = new Node[] { core, _zoneInstances["village_day"] }
            .Concat(GetChildren().Where(child => child.Name.ToString() is "CarryCoordinator" or "Act1People")).ToArray();
        var inside = new Dictionary<Node, bool>();
        // All old-yard bounds finish before the first selected subtree moves.
        foreach (var job in ProfileAuthoredBuildJobs("relocate-babai-old-bounds", CacheBounds(roots, inside, false))) yield return job;
        foreach (var job in ProfileAuthoredBuildJobs("relocate-babai-move", VisitCached(roots, inside, false))) yield return job;

        var bathCentre = _bathhouse!.GlobalPosition;
        for (var start = 0; start < moved.Count; start += 8)
        {
            var from = start;
            yield return () =>
            {
                for (var index = from; index < Math.Min(from + 8, moved.Count); index++)
                {
                    var node = moved[index];
                    Vector3 offset;
                    if (node.Name == "WatchingFormsPilot") offset = new(-13.5f, 0, 0);
                    else if (node == _bathhouse || node.GlobalPosition.DistanceTo(bathCentre) < 4.6f
                             || node.Name.ToString() is "BabaiFirewoodShelter" or "BabaiYardAuthoredWoodpile") offset = new(-7.5f, 0, -.5f);
                    else continue;
                    var before = node.GlobalPosition;
                    var after = before + offset;
                    var lift = AgentBAct1HeightField.CollisionGround(after.X, after.Z) - AgentBAct1HeightField.CollisionGround(before.X, before.Z);
                    node.GlobalPosition = after + Vector3.Up * lift;
                }
            };
        }
        yield return () =>
        {
            if (core.GetNodeOrNull<Node3D>("WatchingFormsPilot/YardDeadSnag") is not { } snag) return;
            var at = snag.GlobalPosition;
            snag.GlobalPosition = at with { Y = AgentBAct1HeightField.CollisionGround(at.X, at.Z) };
        };

        var newRoots = new Node[] { core, _zoneInstances["village_day"] };
        var newInside = new Dictionary<Node, bool>();
        // This second cache is deliberately rebuilt after every move/offset.
        foreach (var job in ProfileAuthoredBuildJobs("relocate-babai-new-bounds", CacheBounds(newRoots, newInside, true))) yield return job;
        foreach (var job in ProfileAuthoredBuildJobs("relocate-babai-clear", VisitCached(newRoots, newInside, true))) yield return job;

        IEnumerable<Action> FoliageJobs()
        {
            foreach (var multi in FindDescendants<MultiMeshInstance3D>(core))
            {
                if (multi.Multimesh is not { } mm) continue;
                var count = mm.VisibleInstanceCount < 0 ? mm.InstanceCount : mm.VisibleInstanceCount;
                var frame = multi.GlobalTransform;
                for (var start = 0; start < count; start += 512)
                {
                    var from = start;
                    yield return () =>
                    {
                        for (var index = from; index < Math.Min(from + 512, count); index++)
                        {
                            var pose = mm.GetInstanceTransform(index);
                            var at = frame * pose.Origin;
                            if (BabaiRelocation.OutsideNewYard(at.X, at.Z) > .5f) continue;
                            mm.SetInstanceTransform(index, new Transform3D(Basis.Identity.Scaled(Vector3.One * .0001f), pose.Origin + Vector3.Down * 40f));
                        }
                    };
                }
            }
        }
        foreach (var job in ProfileAuthoredBuildJobs("relocate-babai-foliage", FoliageJobs())) yield return job;
        // The road network owns the continuous arrival path, including
        // the gate. Do not cut its triangles again at the old plot boundary.
        yield return () =>
        {
            if (kit.GetNodeOrNull("NeighborParcels/MainStreet/ForwardWestParcel") is { } h018) HidePresentationNode(h018);
        };
        var facade = kit.GetNode<Node3D>("BabaiApproachDwellingFacade");
        yield return () =>
        {
            core.GetNode<AgentBAct1ExteriorLayer>("AgentBExteriorWorld").ReconcileBuildingFoliage(facade);
            GD.Print($"act1-babai-foliage: owners={facade.GetMeta("roofSuppressedFoliageOwners").AsStringArray().Length} contacts={facade.GetMeta("roofSuppressedFoliageContacts").AsStringArray().Length}");
        };
        yield return () => ProfileWorldBuildStep("relocate-babai-terrain-recut", () =>
            core.GetNode<AgentBAct1ExteriorLayer>("AgentBExteriorWorld").RecutOccupiedRoomTerrain(_zoneInstances["house_old_pc"], new Vector2(
                StyleBenchmarkInteriorFactory.ClearWidth * .5f, StyleBenchmarkInteriorFactory.ClearDepth * .5f)));
        // Recut restores the terrain source; the larger house cut must follow it.
        foreach (var job in ProfileAuthoredBuildJobs("relocate-babai-rebuilt-house", BuildBabaiRebuiltHouseJobs(facade)))
            yield return job;
        yield return () => FitBabaiPorchToPath();
        yield return () => BuildPhotoPlaceObservation((StyleBenchmarkZone)_zoneInstances["village_day"], core);
        yield return () =>
        {
            SetMeta("babaiRelocatedNodes", moved.Count);
            GD.Print($"act1-babai-relocation: moved={moved.Count} cleared={cleared} door=({BabaiRelocation.DoorX},{BabaiRelocation.DoorZ}) yaw+={BabaiRelocation.YawDegrees:0.00}");
            if (System.Environment.GetEnvironmentVariable("URMAN_BABAI_DEBUG") == "1")
                foreach (var node in moved) GD.Print($"act1-babai-moved: {node.GetPath()}");
        };
    }

    private static void RetireInteraction(InteractionTarget target, string reason)
    {
        target.SetMeta("connectedWorldHidden", true);
        target.SetMeta("suppressionReason", reason);
        target.Visible = false;
        target.CollisionLayer = 0;
        target.CollisionMask = 0;
    }
}
