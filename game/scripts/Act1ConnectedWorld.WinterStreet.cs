using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    internal Vector3[] StreetVehicles { get; private set; } = [];
    // This sector is never published as a finished connected world. The regular
    // loader still owns the fleet, settlements, interiors and save restoration.
    internal void MountWinterStreet(PackedScene geometry, RuntimeBridge bridge)
    {
        if (!DeferBuildOnReady || _buildStarted || !Act1WorldLayout.TryGetPlacement("village_day", out var village))
            throw new InvalidOperationException("The arrival sector requires an empty world.");
        using var naming = InvariantNameScope();
        SetProcess(false);
        ActiveZoneId = village.ZoneId;
        foreach (var job in BuildLogicalPlacementJobs(village)) job();
        var zone = (StyleBenchmarkZone)_zoneInstances[village.ZoneId];
        foreach (var environment in _environmentsByZone[village.ZoneId]) environment.Node.Environment = null;
        var core = new Node3D { Name = "Act1CoreWorldGreybox" };
        AddChild(core);
        core.AddChild(new Node3D { Name = "Arrival" });
        core.AddChild(new Node3D { Name = "MainStreet" });
        var street = geometry.Instantiate<Node3D>();
        if (street.HasMeta("parking")) StreetVehicles = street.GetMeta("parking").AsVector3Array();
        core.AddChild(street);
        PainterlyMaterialLibrary.BindStreetMaterials(street);
        if (street.HasMeta(LanternRow.CacheKey))
        {
            // Capture flattens world transforms into street-local coordinates.
            var row = new LanternRow { Name = "WinterHouseLights" };
            street.AddChild(row);
            foreach (var point in street.GetMeta(LanternRow.CacheKey).AsVector3Array())
                row.AddLamp(point);
            row.PrepareLights();
        }
        var people = StageStreetPeople();
        var rinat = GeneratedCharacterKitDressing.Attach(people, "rinat", "Rinat",
            new(-1.5f, AgentBAct1HeightField.CollisionGround(-1.5f, -3.8f), -3.8f));
        rinat.RotationDegrees = new(0, 12, 0);

        // Only use the live logical zone's interaction bodies. Its isolated
        // benchmark buildings and flat terrain have been replaced by the final
        // contacts and dressing from the actual connected-world pass.
        foreach (var visual in FindDescendants<VisualInstance3D>(zone)) visual.Visible = false;
        foreach (var body in FindDescendants<PhysicsBody3D>(zone))
            if (body is not InteractionTarget) body.CollisionLayer = body.CollisionMask = 0;
        foreach (var remote in new[] { "RoadToFap", "TimurHazratNpc" })
            zone.GetNodeOrNull<InteractionTarget>(remote)?.SetPresentationEnabled(false);
        SuppressLegacySignInteraction();
        zone.FitHouseDoorToLeaf(street.GetNode<MeshInstance3D>("HouseLeaf"));
        BuildAct1ExteriorDiscoveries(street.GetNode<Node3D>("Well"));
        BuildArrivalBusStop();
        _runtimeBridge = bridge;
        bridge.RuntimeStateChanged += UpdateAct1ExteriorDiscoveries;
        TreeExiting += () =>
        {
            if (IsInstanceValid(bridge)) bridge.RuntimeStateChanged -= UpdateAct1ExteriorDiscoveries;
        };
        FinalizeArrivalBusStop();
        foreach (var target in FindDescendants<InteractionTarget>(zone))
            if (target.HasMeta("discoverySlug"))
                target.Prompt = bridge.ResolveText("urman.chapter1:text/discover-" + target.GetMeta("discoverySlug").AsString());
        UpdateAct1ExteriorDiscoveries();

        var exterior = new AgentBAct1ExteriorLayer { Name = "AgentBExteriorWorld" };
        core.AddChild(exterior);
        exterior.StartStreetWeather();
        TuneConnectedAct1Atmosphere(core, true, village.ZoneId, false, false, animate: false);
        exterior.PrepareSnowTrampleSurfaces(this);
    }
}

public partial class AgentBAct1ExteriorLayer
{
    internal void StartStreetWeather()
    {
        BuildEnvironment();
        BuildSnow();
        BuildWindStreaks();
        _snowTrample = new SnowTrampleField { Name = "AgentBSnowTrample" };
        AddChild(_snowTrample);
        _built = true;
        SetExteriorPresentationEnabled(true);
    }
}
