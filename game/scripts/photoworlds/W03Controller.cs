using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

/// <summary>Physical presentation of the family courtyard inside P-HOUSE.</summary>
public partial class W03Controller : Node3D
{
    private const string HouseSceneId = "urman.fullgame:scene/pw-house";
    internal const string CourtyardAmbienceZoneId = "photoworld_house_courtyard";
    private RuntimeBridge? _bridge;
    private readonly Dictionary<CollisionObject3D, uint> _worldCollisionLayers = [];

    internal static IEnumerable<string> DynamicResourcePaths()
    {
        yield return HouseKitScenePath;
        yield return HouseForestEdgeScenePath;
        yield return YardSwardPath;
        yield return YardEarthPath;
        foreach (var path in PainterlyMaterialLibrary.DynamicResourcePaths(
            ["wood_log_uv", "wood_cut", "wood_facade", "wood_painted_trim", "roof_metal", "wood_fence_vertical",
                "wood_floor_painted", "bark_spruce"]))
            yield return path;
        foreach (var path in RuralPropMaterials.DynamicResourcePaths(["wood", "concrete", "metal", "cloth", "brass", "ceramic"]))
            yield return path;
    }

    public override void _Ready()
    {
        if (GetNodeOrNull<WorldEnvironment>("WorldEnvironment")?.Environment is { } sky)
        {
            GraphicsQuality.ApplyWinterPalette(sky);
            VillageSeason.LightPhoto(sky, GetNodeOrNull<DirectionalLight3D>("Daylight"), false);
        }
        AddToGroup("w03_presentation");
        BuildHouseWorld();
        BuildHouseGameplay();
        CollectWorldCollisionLayers(_world);
        TryBindRuntimeBridge();
        ApplyProjection();
    }

    public override void _Process(double delta)
    {
        TryBindRuntimeBridge();
        ProcessHouseWorldGuard();
        ProcessHouseGameplay(delta);
        ProcessHouseShutterAudio();
        UpdateHousePhysicalShelter();
    }

    public override void _PhysicsProcess(double delta)
    {
        ProcessHouseSpatialLinks();
    }

    public override void _ExitTree()
    {
        ExitHouseGameplay();
        ExitHouseWorldGuard();
        if (_bridge is { } bridge && GodotObject.IsInstanceValid(bridge))
            bridge.RuntimeStateChanged -= ApplyProjection;
        _bridge = null;
        _worldCollisionLayers.Clear();
    }

    private void TryBindRuntimeBridge()
    {
        if (_bridge is { } current && GodotObject.IsInstanceValid(current)) return;
        if (GetTree().GetFirstNodeInGroup("runtime_bridge") is not RuntimeBridge bridge) return;
        _bridge = bridge;
        bridge.RuntimeStateChanged += ApplyProjection;
        ApplyProjection();
    }

    internal bool? PhysicalShelterForCurrentView
    {
        get
        {
            if (_bridge is not { } bridge || !IsValidHouseWorldBridge(bridge)
                || !IsCurrentHouseWorldProjection(bridge.CurrentFullGamePhotoWorldRouteProjection(), out _)
                || _houseRoomBounds is not { } roomBounds
                || GetTree().GetFirstNodeInGroup("zone_manager") is not Main main
                || !main.IsMountedW03(this)
                || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player)
                return null;
            var listener = GetViewport().GetCamera3D() is { } camera && camera.Name == "DevViewCamera"
                ? camera : player.GetNodeOrNull<Camera3D>("Head/Camera3D");
            if (listener is null || !GodotObject.IsInstanceValid(listener)
                || !listener.IsInsideTree() || listener.IsQueuedForDeletion())
                return null;
            return roomBounds.HasPoint(_world.ToLocal(listener.GlobalPosition));
        }
    }

    private void UpdateHousePhysicalShelter()
    {
        if (PhysicalShelterForCurrentView is not { } sheltered
            || GetTree().GetFirstNodeInGroup("ambient_audio") is not AmbientAudioDirector ambience
            || ambience.CurrentZoneId != CourtyardAmbienceZoneId)
            return;
        ambience.SetPhysicalShelter(sheltered);
    }

    private void ApplyProjection()
    {
        // Standalone scene inspection keeps the authored courtyard visible.
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)) return;
        var route = bridge.CurrentFullGamePhotoWorldRouteProjection();
        var visible = route is not null
            && ReferenceEquals(route.SessionIdentity, bridge.PhotoWorldPresentationIdentity)
            && route.ActiveSceneId == HouseSceneId;
        _world.Visible = visible;
        foreach (var (body, layer) in _worldCollisionLayers)
        {
            if (!GodotObject.IsInstanceValid(body)) continue;
            if (body is InteractionTarget target) target.SetPresentationEnabled(visible);
            else body.CollisionLayer = visible ? layer : 0u;
        }
        ApplyHouseGameplayProjection(route, visible);
        ApplyHouseWorldGuardProjection(route, visible);
    }

    private void CollectWorldCollisionLayers(Node node)
    {
        if (node is CollisionObject3D body) _worldCollisionLayers.Add(body, body.CollisionLayer);
        foreach (var child in node.GetChildren()) CollectWorldCollisionLayers(child);
    }
}
