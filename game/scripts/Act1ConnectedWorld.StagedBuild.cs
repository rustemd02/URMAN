using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    public bool DeferBuildOnReady { get; set; }

    internal enum VillageStage { Interiors, Roads, Square, Houses, Yards, Transport, Season }

    internal IEnumerable<Action> BuildJobs(Action<VillageStage>? reportStage = null)
    {
        if (_buildStarted) yield break;
        _buildStarted = true;
        // A new physical village replaces all previous path and collider owners.
        // Keeping their names would silently discard the new world's exclusions.
        SnowReliefStandard.Clear();
        yield return () =>
        {
            PersistentInstanceIdentity = GetInstanceId().ToString(CultureInfo.InvariantCulture);
            SetMeta("worldOwner", nameof(Act1ConnectedWorld));
            SetMeta("persistentInstanceIdentity", PersistentInstanceIdentity);
            SetMeta("persistentPolicy", "built-once; Main.SwitchZone never frees this node");
            SetMeta("visualOnlyPolicy", VisualOnlyPolicy);
            SetMeta("worldSpacePlacementPolicy", "fixed deterministic child origins; connected root remains stable across logical transitions");
        };
        reportStage?.Invoke(VillageStage.Interiors);
        // Instantiated nodes keep meshes alive, not their source PackedScene.
        // Keep the shared kits through the last consumer in the catalogue.
        var streetKits = new List<PackedScene>(3);
        foreach (var placement in Act1WorldLayout.Placements)
            foreach (var job in BuildLogicalPlacementJobs(placement, streetKits)) yield return job;
        yield return () => BuildConnectorPresentation();
        yield return () =>
        {
            // Keep the legacy framing builders available as rollback/source code,
            // but do not materialize their global presentation root in the main
            // connected-world path. Act1CoreWorldGreybox is the sole global visual
            // owner; route, collision, interaction and RuntimeBridge owners above
            // remain unchanged.
            _dwellingThresholdPlacements = 0;
        };
        yield return () => _dwellingThresholdWorst = 0f;
        yield return () => _dwellingThresholdWorstPlacement = string.Empty;
        reportStage?.Invoke(VillageStage.Roads);
        foreach (var job in ProfileAuthoredBuildJobs("core", BuildCoreWorldJobs(streetKits))) yield return job;
        yield return () => AlignFapClinicArchitecture();
        yield return () =>
        {
            GetNode<AgentBAct1ExteriorLayer>("Act1CoreWorldGreybox/AgentBExteriorWorld")
            .ExcludeOccupiedRoomTerrain(_zoneInstances["house_old_pc"], new Vector2(
                StyleBenchmarkInteriorFactory.ClearWidth * .5f,
                StyleBenchmarkInteriorFactory.ClearDepth * .5f), fitBabaiYard: true);
        };
        yield return () =>
        {
            GetNode<AgentBAct1ExteriorLayer>("Act1CoreWorldGreybox/AgentBExteriorWorld")
            .RegisterWeatherShelter(_zoneInstances["house_old_pc"],
                new Vector3(BabaiHousePlan.CentreX, 3.70f, BabaiHousePlan.CentreZ),
                new Vector3(BabaiHousePlan.Width*.5f+.2f, 3.8f, BabaiHousePlan.Depth*.5f+.2f), windowView: true);
        };
        yield return () => BuildAct1NpcStaging();
        yield return () => BuildAct1InteriorDiscoveries();
        yield return BuildBabaiDominoes;
        yield return () => BuildAct1ExteriorDiscoveries();
        yield return () => BuildArrivalBusStop();
        yield return () => BuildFapServiceExploration();
        yield return () => BuildRoadsideDiscoveries();
        yield return () => BuildAct1YardDiscoveries();
        yield return () => BuildAct1QuietCareDiscoveries();
        yield return () => BuildAct1OptionalDiscoveries();
        yield return () => BuildAct1CulvertVerandaDiscoveries();
        yield return () => BuildBabaiYardSideGateExploration();
        yield return () => BuildCarryables(GetNode<Node3D>("Act1CoreWorldGreybox"));
        yield return () => BuildAct1KaraOptionalDiscoveries();
        yield return () => BuildAct1BypassDiscoveries();
        yield return () => BuildAct1ImageDiscoveries();
        yield return () => BuildRinatRoadsidePresentation();
        yield return () => BuildWatchingFormsPilot(GetNode<Node3D>("Act1CoreWorldGreybox"));
        reportStage?.Invoke(VillageStage.Square);
        foreach (var job in BuildSovkhozSquareJobs(GetNode<Node3D>("Act1CoreWorldGreybox"))) yield return job;
        yield return () => BuildRearYardGate(GetNode<Node3D>("Act1CoreWorldGreybox"));
        if (VillageSeason.Winter) yield return BuildSchoolYardHare;
        yield return () => ConfigureInvestigationRevisits();
        yield return () => BuildOpeningSleep();
        foreach (var job in BuildMosqueInteriorJobs()) yield return job;
        foreach (var job in ProfileAuthoredBuildJobs("mosque-exterior", MosqueExteriorJobs()))
            yield return job;
        yield return () => BuildBathhouse();
        yield return () => BuildPublicBuildings();
        foreach (var job in BuildPolicePostJobs()) yield return job;
        yield return () => DetailDistrictOffice(_policePost!);
        yield return () => BuildFapPlate();
        yield return () => BuildPlateFaces();
        yield return () => RepairStandaloneZiratFenceJunction();
        yield return () => HideOverlappingStructures();
        yield return () => RelocateOverlappingHouses();
        yield return () => ComposeBabaiYard();
        reportStage?.Invoke(VillageStage.Houses);
        foreach (var job in ProfileAuthoredBuildJobs("authored", BuildAuthoredWorldJobs())) yield return job;
        streetKits.Clear();
        yield return () => ProfileWorldBuildStep("clear-open", ClearOpenPartOfLegacyPresentation);
        reportStage?.Invoke(VillageStage.Yards);
        foreach (var job in ProfileAuthoredBuildJobs("relocate-babai", RelocateBabaiHouseholdJobs())) yield return job;
        yield return SeatBathhouseInYard;
        yield return () =>
        {
            // Relocation rebuilds the base field to fill the old house footprint.
            // Publish the other occupied cuts against that final terrain.
            ExcludePolicePostTerrain();
        };
        foreach (var job in ProfileAuthoredBuildJobs("central-mosque-ground", PrepareCentralMosqueGroundJobs()))
            yield return job;
        yield return () => ExcludeMosqueHallTerrain();
        yield return () => BuildAct1LanternDetails();
        yield return () => BuildHouseExteriorView();
        yield return () =>
        {
            ((StyleBenchmarkZone)_zoneInstances["village_day"]).FitHouseDoorToLeaf(
            FindDescendants<MeshInstance3D>(GetNode<Node3D>(
                "Act1CoreWorldGreybox/Act1AuthoredExteriorKitPresentation/BabaiApproachDwellingFacade"))
                .Single(mesh => mesh.Name == "HeroHouse_StreetDoorClosed_LOD0"));
        };
        yield return () => BindYardSnagWithHollows(GetNode<Node3D>("Act1CoreWorldGreybox"));
        yield return () => ProfileWorldBuildStep("storage", BuildCozyBabaiStorage);
        yield return () => FinishYardJoinery(GetNode<Node3D>("Act1CoreWorldGreybox"));
        foreach (var job in ProfileAuthoredBuildJobs("market", BuildMilashMarketJobs())) yield return job;
        yield return () => BuildShopUses();
        foreach (var job in ProfileAuthoredBuildJobs("canteen", BuildCanteenJobs())) yield return job;
        yield return () => ProfileWorldBuildStep("canteen-parking",
            () => BuildCanteenParking(GetNode<Node3D>("Act1CoreWorldGreybox/Ashkhana")));
        yield return () => ProfileWorldBuildStep("clear-gorge", ClearGorgeOfLegacyPresentation);
        foreach (var job in ProfileAuthoredBuildJobs("addresses", BuildAddressRegistryJobs())) yield return job;
        yield return () => DressClinicAndCouncil();
        yield return () => FinishServiceDetails();
        // One fence system along the real lot lines replaces every older yard fence.
        foreach (var job in ProfileAuthoredBuildJobs("timber-fences", RebuildYardFenceJobs(VillagePlan.Current.Lots)))
            yield return job;
        yield return () => ComposeCleanVillageYards();
        yield return () =>
        {
            // Snow banks flank the street shoulder; built after the address
            // registry and the final yard fences so every addressed door walk and
            // the gates that actually stand break the shoulder (audit 2026-10-05,
            // F1/F2; VIS-079). Built before the fences, they broke at the retired
            // frontage gates instead.
            if (VillageSeason.Winter) ProfileWorldBuildStep("snow-banks", () => AddMainStreetSnowBanks(GetNode<Node3D>("Act1CoreWorldGreybox")));
        };
        yield return () =>
        {
            // Tamara Gennadievna's breakable plot fence, boards and people.
            BuildTamaraFenceQuest();
        };
        yield return () => AddressRead += RememberReadAddress;
        reportStage?.Invoke(VillageStage.Transport);
        foreach (var job in BuildAct1VehicleJobs()) yield return job;
        yield return () => BuildResidentParking();
        yield return () =>
        {
            // Parallel lane (docs/production/parallel_lanes_2026-10-01.md): mechanics and
            // mini-games add their world content in Act1ConnectedWorld.MechanicsLane.cs only.
            BuildMechanicsLane();
        };
        yield return () =>
        {
            foreach (var placement in Act1WorldLayout.Placements)
            {
                if (_interactionsByZone.ContainsKey(placement.ZoneId)) continue;
                var zone = _zoneInstances[placement.ZoneId];
                _interactionsByZone.Add(
                    placement.ZoneId,
                    FindDescendants<InteractionTarget>(zone)
                        .Where(target => !target.HasMeta("connectedWorldHidden"))
                        .Select(target => new InteractionBinding(
                            target,
                            // Availability may already have set the live layer to zero.
                            // Restore the authored ray/physics layer, not a layer-1 guess.
                            target.ActiveCollisionLayer,
                            target.CollisionMask))
                        .ToArray());
            }
        };
        yield return () => AttachRuntimeBridge();
        yield return () =>
        {
            // First photo entries use the final relocated world geometry. Their
            // presentation remains owned by this connected world and its session.
            BuildForestPhotoEntry();
        };
        yield return () => BuildCellarPhotoEntry();
        yield return () => UpdateAct1NpcStaging();
        yield return () => UpdateAct1Discoveries();
        yield return () => ConnectorCount = Act1WorldLayout.Connectors.Count;
        yield return () => SetMeta("logicalZoneInstanceCount", LogicalZoneInstanceCount);
        yield return () => SetMeta("placementCount", PlacementCount);
        yield return () => SetMeta("placementIds", string.Join('|', PlacementIds));
        yield return () => SetMeta("zoneIds", string.Join('|', Act1WorldLayout.ZoneIds));
        yield return () =>
        {
            SetMeta("zoneInstanceIds", string.Join('|', _zoneInstances.Values.Select(
            instance => instance.GetInstanceId().ToString(CultureInfo.InvariantCulture))));
        };
        yield return () => SetMeta("connectorCount", ConnectorCount);
        yield return () => SetMeta("connectorIds", string.Join('|', Act1WorldLayout.Connectors.Select(connector => connector.ConnectorId)));
        yield return () => SetMeta("connectorsVisualOnly", ConnectorsAreVisualOnly);
        yield return () => SetMeta("connectorTraversalSurfacesCollidable", ConnectorTraversalSurfacesAreCollidable);
        yield return () => SetMeta("connectorTraversalCollisionCount", ConnectorTraversalCollisionCount);
        yield return () => SetMeta("activeZoneId", string.Empty);
        yield return () => SetMeta("activeWorldEnvironmentCount", 0);
        yield return () => SetMeta("activeDirectionalLightCount", 0);
        yield return () => SetMeta("activeLightCount", 0);
        yield return () => SetMeta("activeInteractionTargetCount", 0);
        yield return () => SetActiveLogicalZone(ActiveZoneId.Length == 0 ? "village_day" : ActiveZoneId);
        // The first zone's suppressions must precede every contact pass.
        foreach (var job in ProfileAuthoredBuildJobs("kit-blockers", BuildAuthoredKitBlockerJobs()))
            yield return job;
        yield return () => FinalizeStandaloneZiratFenceContacts();
        yield return () => FinalizeFacilityContacts();
        yield return () => FinalizePublicBuildingContacts();
        yield return () => FinalizeArrivalBusStop();
        yield return () => BuildZiratFamily();
        // Preserve source geometry through contacts, then let the frame budget
        // interrupt the presentation pass between dwellings.
        reportStage?.Invoke(VillageStage.Season);
        foreach (var job in ProfileAuthoredBuildJobs("variant-a-presentation", GraftPrivateVariantAPbrJobs()))
            yield return job;
        yield return () => GraftH049OutbuildingPbr();
        yield return () => GraftPrivateVariantBOutbuildingPbrFamily();
        yield return () => GraftPrivateVariantCOutbuildingPbrFamily();
        yield return () => BuildWinterLights();
        yield return () => VillageSeason.ClearSnowLayers(this);
        yield return () => BuildSeasonDetails();
        // These callbacks originally ran deferred after Build set IsBuilt.
        // In particular VillagePa fixtures explicitly require that flag.
        if (DeferBuildOnReady) yield return () => IsBuilt = true;
        yield return () => { if (DeferBuildOnReady) DisableBlockersUnderHiddenPresentation(); else CallDeferred(nameof(DisableBlockersUnderHiddenPresentation)); };
        yield return () => { if (DeferBuildOnReady) ReapplyLogicalZonePresentationSuppressions(); else CallDeferred(nameof(ReapplyLogicalZonePresentationSuppressions)); };
        yield return () => { if (DeferBuildOnReady) DressDeferredPaintedWindowSurrounds(); else CallDeferred(nameof(DressDeferredPaintedWindowSurrounds)); };
        yield return () => { if (DeferBuildOnReady) SuppressLegacySignInteraction(); else CallDeferred(nameof(SuppressLegacySignInteraction)); };
        yield return () => { if (DeferBuildOnReady) ReconcileAddressSignsAfterFrontages(); else CallDeferred(nameof(ReconcileAddressSignsAfterFrontages)); };
        if (DeferBuildOnReady)
        {
            foreach (var job in BuildVillageHouseholdJobs()) yield return job;
        }
        else yield return () => CallDeferred(nameof(BuildVillageHouseholds));
        yield return () => RegisterFacilityPrecipitationShelters();
        if (VillageSeason.Winter) yield return () => ProfileWorldBuildStep("snow-trample-bind", () =>
            GetNode<AgentBAct1ExteriorLayer>("Act1CoreWorldGreybox/AgentBExteriorWorld").PrepareSnowTrampleSurfaces(this));
        if (DeferBuildOnReady && !_studioPreview)
            foreach (var job in ProfileAuthoredBuildJobs("snow-relief", ClipSnowReliefJobs())) yield return job;
        yield return () => IsBuilt = true;
    }

    internal void ActivateStagedBuild()
    {
        if (!IsBuilt) throw new InvalidOperationException("Cannot publish an incomplete connected world.");
        AddToGroup("act1_connected_world");
        AuthoredWorld?.ActivateAfterBuild();
    }

    private IEnumerable<Action> BuildLogicalPlacementJobs(Act1WorldLayout.ZonePlacement placement,
        List<PackedScene>? streetKits = null)
    {
        PackedScene packed = null!;
        Node3D zone = null!;
        try
        {
        yield return StyleBenchmarkZone.HouseBuildJob(placement.ZoneId + "/scene-load", () =>
        {
        packed = ResourceLoader.Load<PackedScene>(placement.ScenePath)
            ?? throw new InvalidOperationException($"Connected Act I zone is missing: {placement.ScenePath}.");
        });
        yield return StyleBenchmarkZone.HouseBuildJob(placement.ZoneId + "/scene-instantiate", () =>
        {
        zone = packed.Instantiate<Node3D>()
            ?? throw new InvalidOperationException($"Connected Act I zone did not instantiate: {placement.ZoneId}.");

        zone.Name = placement.PlacementId;
        zone.Position = placement.Origin;
        zone.SetMeta("logicalZoneId", placement.ZoneId);
        zone.SetMeta("placementId", placement.PlacementId);
        zone.SetMeta("scenePath", placement.ScenePath);
        zone.SetMeta("worldOrigin", placement.Origin);
        zone.SetMeta("presentationOwner", nameof(Act1ConnectedWorld));
        zone.SetMeta("interactionOwnership", "existing InteractionTarget nodes");
        zone.SetMeta("runtimeStateOwnership", "RuntimeBridge");
        if (zone is StyleBenchmarkZone { ZoneKind: StyleBenchmarkZone.BenchmarkKind.HouseOldPc } house)
            house.DeferHouseBuildOnReady = true;
        });
        yield return StyleBenchmarkZone.HouseBuildJob(placement.ZoneId + "/add-child-ready", () =>
        {
            // The passenger drive already holds this kit. On a cold return,
            // retain it before the clinic's _Ready extracts the interior.
            if (placement.ZoneId == "fap_clinic" && streetKits is not null && DeferBuildOnReady && !_studioPreview
                && !ResourceLoader.HasCached(FapClinicKitScenePath)
                && ResourceLoader.Load<PackedScene>(FapClinicKitScenePath) is { } clinic)
                streetKits.Add(clinic);
            AddChild(zone);
            // Capture before the scheduler clears pending WorldEnvironments.
            // The resource binding must survive the subsequent house-content jobs.
            var environments = FindDescendants<WorldEnvironment>(zone)
                .Select(environment => new EnvironmentBinding(environment,
                    environment.Environment ?? throw new InvalidOperationException(
                        $"Act I zone has an empty WorldEnvironment: {placement.ZoneId}.")))
                .ToArray();
            _environmentsByZone.Add(placement.ZoneId, environments);
        });
        if (zone is StyleBenchmarkZone { ZoneKind: StyleBenchmarkZone.BenchmarkKind.HouseOldPc } stagedHouse)
            foreach (var job in stagedHouse.BuildHouseOldPcJobs()) yield return job;
        yield return StyleBenchmarkZone.HouseBuildJob(placement.ZoneId + "/register", () =>
        {
        _zoneInstances.Add(placement.ZoneId, zone);

        ApplyLogicalZonePresentationSuppressions(zone, placement.ZoneId);

        if (zone is StyleBenchmarkZone village && placement.ZoneId == "village_day")
            village.MakeInteractionBox("TimurHazratNpc", new(.65f, 1.8f, .5f), new(-3.8f, .9f, -19f),
                "506058", "urman.chapter1:interaction/route-to-mosque", "Поговорить с Тимуром хәзрәтом",
                dialogueId: "urman.chapter1:dialogue/timur_restraint");

        _lightsByZone.Add(
            placement.ZoneId,
            FindDescendants<Light3D>(zone)
                .Where(light => !light.HasMeta("connectedWorldHidden"))
                .ToArray());
        });
        }
        finally
        {
            // Cancellation can occur between Instantiate and AddChild. An
            // unparented scene is not covered by the pending world's QueueFree.
            if (zone is not null && GodotObject.IsInstanceValid(zone) && zone.GetParent() is null)
                zone.Free();
        }
    }

    private IEnumerable<Action> BuildCoreWorldJobs(List<PackedScene> streetKits)
    {
        Node3D? importedRoot = null;
        PackedScene packed = null!;
        try
        {
            yield return () =>
            {
                packed = ResourceLoader.Load<PackedScene>(VillageExteriorKitScenePath)
                    ?? throw new InvalidOperationException(
                        $"Act I village exterior neighbor parcel kit is missing: {VillageExteriorKitScenePath}.");
                if (DeferBuildOnReady && !_studioPreview) streetKits.Add(packed);
            };
            // Cancellation can happen after the instantiate job and before
            // validation. Own the detached source from the first yield.
            yield return () =>
            {
                importedRoot = packed.Instantiate<Node3D>()
                    ?? throw new InvalidOperationException(
                        $"Act I village exterior neighbor parcel kit did not instantiate: {VillageExteriorKitScenePath}.");
            };
            yield return () =>
            {
                var root = importedRoot ?? throw new InvalidOperationException("The staged village kit was not prepared.");
                _activeVillageExteriorKitRoot = RequireVillageKitRoot(root);
            };
            var core = new Node3D { Name = "Act1CoreWorldGreybox" };
            yield return () =>
            {
                core.SetMeta("presentationOnly", true);
                core.SetMeta("visualOnly", true);
                core.SetMeta("layerRole", "complete Act I first-person spatial envelope");
                core.SetMeta(
                    "collisionPolicy",
                    "visual zones have no collision; AgentBExteriorWorld owns explicitly tagged terrain/architecture traversal collision");
                core.SetMeta("traversalCollisionOwner", "AgentBExteriorWorld");
                core.SetMeta("navigationPolicy", "no navigation nodes");
                core.SetMeta("interactionPolicy", "no interaction nodes");
                AddChild(core);
            };
            yield return () => BuildCoreArrival(CoreVisualZone(core, "Arrival"));
            yield return () => BuildCoreMainStreet(CoreVisualZone(core, "MainStreet"));
            yield return () => BuildCoreBabaiEbiYard(CoreVisualZone(core, "BabaiEbiYard"));
            yield return () => BuildCoreHouseExterior(CoreVisualZone(core, "HouseExteriorApproach"));
            yield return () => BuildCoreConnectiveAndReturn(CoreVisualZone(core, "ConnectiveStreetReturn"));
            yield return () => BuildCoreFapExterior(CoreVisualZone(core, "FapExterior"));
            yield return () => BuildCoreZirat(CoreVisualZone(core, "ZiratMemoryField"));
            yield return () => BuildCoreKaraForestEdge(CoreVisualZone(core, "KaraForestEdge"));
            // Distant minaret silhouette on the western skyline: identifies the
                    // Tatar village without creating a new zone (presentation-only).
                    // Relayout v3, stage 4: the mosque stands west of Мәйдан, fronting the square.
                    var mosque = AgentBAct1Layout.MosqueAnchor;
            var minaretAnchor = new Vector3(mosque.X, (float)AgentBAct1HeightField.Ground(mosque.X, mosque.Y), mosque.Y);
            yield return () => AddDistantMinaret(core, "DistantMinaretSilhouette", minaretAnchor, 1.0f);
            yield return () =>
            {
                // The author reported the bare minaret reading as a lone tower and asked
                // for a real mosque in this part of the village: the hall, dome, closed
                // entrance and courtyard wall now stand around the existing minaret.
                AddVillageMosque(core, minaretAnchor);
            };
            yield return () =>
            {
                AddVillageGorge(core);
                if (VillageSeason.Summer) AddSummerRiver(core.GetNode<Node3D>("VillageForestGorge"));
            };
            foreach (var job in BuildVillageRavineJobs(core)) yield return job;
            yield return () =>
            {
                // This is the separate full-game PhotoWorlds destination. Keep it out
                // of the original Chapter I build; in the full-game campaign its
                // physical approach is present in the village before the bank route is
                // entered.
                if (GetTree().GetFirstNodeInGroup("runtime_bridge") is RuntimeBridge bridge
                    && bridge.IsPhotoWorldsCampaign)
                    ProfileWorldBuildStep("photo-bank", () => AddPhotoBankApproach(core));
            };
            yield return () =>
            {
                // Unreachable background layers (T3): mid woodland bands and far snow
                // ridges, all beyond the walkable envelope. The near village rows that
                // used to stand here are gone: the tall Act I forest ring now closes
                // that ground, and a backdrop house left inside the ring would be the
                // one silhouette that betrays the depth behind the trees.
                AddDistantRidge(core, "BackdropFarRidgeWest",
                    new Vector3(-240f, (float)AgentBAct1HeightField.Ground(-240f, -60f), -60f), 220f, 8f, 90f, 8f);
            };
            yield return () =>
            {
                AddDistantRidge(core, "BackdropFarRidgeEast",
                new Vector3(230f, (float)AgentBAct1HeightField.Ground(230f, -70f), -70f), 210f, 7f, 85f, -6f);
            };
            yield return () =>
            {
                AddDistantRidge(core, "BackdropFarRidgeNorth",
                new Vector3(-40f, (float)AgentBAct1HeightField.Ground(-40f, -260f), -260f), 250f, 10f, 110f, 0f);
            };
            yield return () => ProfileWorldBuildStep("backdrop-ground", () => AddBackdropGround(core));
            yield return () => AddTelevisionTower(core);
            yield return () =>
            {
                // The first connected-world pass used generic SphereMesh "faceted
                // masses" as horizon placeholders. In a first-person frame these
                // read as pale/teal walls rather than authored village silhouettes,
                // especially when the player looks down the road. Keep them in source
                // code for layout provenance, but remove every route-scale placeholder
                // from the production presentation envelope; Agent B buildings,
                // authored parcels and forest kits own the replacement silhouettes.
                foreach (var (relativePath, reason) in new (string RelativePath, string Reason)[]
                         {
                             ("Arrival/ArrivalVillageHorizonMass", "route-scale generic horizon mass replaced by authored arrival silhouettes"),
                             ("MainStreet/MainStreetDistantVillageMass", "route-scale generic wall replaced by authored main-street silhouettes"),
                             ("BabaiEbiYard/BabaiYardDistantStreetMass", "generic yard horizon wall replaced by authored yard continuation"),
                             ("HouseExteriorApproach/BabaiEbiHouseStreetMemoryMass", "generic house-memory wall replaced by authored house and neighbor parcels"),
                             ("ConnectiveStreetReturn/ReturnVillageHorizonMass", "generic return horizon wall replaced by authored return parcels"),
                             ("FapExterior/FapClinicReturnVillageMass", "generic FAP return wall replaced by authored village continuation"),
                             ("ZiratMemoryField/ZiratForestTransitionWest", "generic zirat transition mass replaced by authored forest edge"),
                             ("ZiratMemoryField/ZiratForestTransitionEast", "generic zirat transition mass replaced by authored forest edge"),
                             ("ZiratMemoryField/ZiratForestMemoryMass", "generic zirat memory wall replaced by authored distant trees and houses"),
                             ("KaraForestEdge/KaraVillageMemoryMassWest", "generic Kara village wall replaced by authored village-to-forest transition"),
                             ("KaraForestEdge/KaraVillageMemoryMassEast", "generic Kara village wall replaced by authored village-to-forest transition")
                         })
                {
                    HideCorePresentationNode(core, relativePath, reason);
                }
            };
            yield return () => core.SetMeta("genericFacetedMassSuppressionCount", 11);
            yield return () => BuildAct1WetVillageRoadKit(core);
            yield return () => BuildAct1FapClinicKit(core);
            yield return () => BuildAct1ZiratRoadsideKit(core);
            yield return () => BuildAct1KaraForestEdgeKit(core);
            yield return () => BuildAct1AuthoredExteriorKit(core);
            yield return () => BuildAct1SightlineClosurePass(core);
            if (DeferBuildOnReady && !_studioPreview)
                yield return () =>
                {
                    if (ResourceLoader.Load<PackedScene>(AgentBAct1ExteriorLayer.FoliageKitPath) is { } foliage)
                        streetKits.Add(foliage);
                };
            foreach (var job in ProfileAuthoredBuildJobs("agent-b-exterior", BuildExteriorLayerJobs(core))) yield return job;
            yield return () =>
            {
                AddDistantForestBand(core, "BackdropMidWoodlandWest",
                new Vector3(-150f, (float)AgentBAct1HeightField.Ground(-150f, -30f), -30f), 34, 8.0f, 87f, 1.15f, false);
            };
            yield return () =>
            {
                AddDistantForestBand(core, "BackdropMidWoodlandEast",
                new Vector3(120f, (float)AgentBAct1HeightField.Ground(120f, -40f), -40f), 30, 8.5f, 94f, 1.1f, false);
            };
            yield return () =>
            {
                AddDistantForestBand(core, "BackdropMidForestNorth",
                new Vector3(-70f, (float)AgentBAct1HeightField.Ground(-70f, -170f), -170f), 30, 9.0f, 2f, 1.25f, true);
            };
            yield return () =>
            {
                AddDistantForestBand(core, "BackdropFarForestNorth",
                new Vector3(-20f, 0f, -350f), 36, 9f, 0f, 1.6f, true);
            };
            foreach (var job in BindAuthoredWinterTreeJobs(core)) yield return job;
            foreach (var job in Act1DaylightPresentationJobs(core)) yield return job;
            yield return () => ReplaceKitWinterShrubs(core);
            yield return () =>
            {
                if (_studioPreview) BuildVillageLifePreviewPlacements(core);
                else BuildVillageLife(core);
            };
        }
        finally
        {
            _activeVillageExteriorKitRoot = null;
            if (importedRoot is not null && GodotObject.IsInstanceValid(importedRoot)) importedRoot.Free();
        }
    }

    private IEnumerable<Action> BuildExteriorLayerJobs(Node3D core)
    {
        var layer = new AgentBAct1ExteriorLayer { Name = "AgentBExteriorWorld" };
        yield return () => core.AddChild(layer);
        foreach (var job in layer.BuildJobs()) yield return job;
        yield return () => SuppressAgentBOverlappingRoadDecor(layer);
    }
}
