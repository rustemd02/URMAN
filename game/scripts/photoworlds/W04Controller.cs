using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

/// <summary>Physical presentation and locally owned gameplay for P-COMMON.</summary>
public partial class W04Controller : Node3D
{
    private const string CommonSceneId = "urman.fullgame:scene/pw-common";
    private const string BankCurrentPath = "res://assets/audio/act1/foley/river_piles.wav";
    private WorldFoleyPlayer? _bankCurrent;
    private bool _bankCurrentUnavailable;
    private RuntimeBridge? _bridge;
    private readonly Dictionary<CollisionObject3D, uint> _worldCollisionLayers = [];

    internal static IEnumerable<string> DynamicResourcePaths()
    {
        yield return KaraForestKitPath;
        yield return CommonBirchPath;
        yield return HouseKitPath;
        yield return ValleyPineAtlasPath;
        yield return ValleyWillowPath;
        yield return CommonSwardPath;
        yield return CommonEarthPath;
        yield return CommonBankEarthPath;
        if (ResourceLoader.Exists(BankCurrentPath)) yield return BankCurrentPath;
        foreach (var source in CommonCaptionSources) yield return source.ImagePath;
    }

    public override void _Ready()
    {
        if (GetNodeOrNull<WorldEnvironment>("WorldEnvironment")?.Environment is { } sky)
        {
            GraphicsQuality.ApplyWinterPalette(sky);
            VillageSeason.LightPhoto(sky, GetNodeOrNull<DirectionalLight3D>("Daylight"), false);
        }
        AddToGroup("w04_presentation");
        BuildCommonWorld();
        BuildCommonGameplay();
        CollectWorldCollisionLayers(_world);
        TryBindRuntimeBridge();
        ApplyProjection();
    }

    public override void _Process(double delta)
    {
        TryBindRuntimeBridge();
        ProcessCommonWorldGuard();
        UpdateBankCurrent();
        ProcessCommonGameplay(delta);
        ProcessCommonObservationInput();
    }

    private void UpdateBankCurrent()
    {
        if (_bankCurrentUnavailable) return;
        if (_bankCurrent is { } playing && IsInstanceValid(playing) && !playing.IsQueuedForDeletion())
        {
            if (_world.IsVisibleInTree()) return;
            playing.Cancel();
            playing.QueueFree();
            _bankCurrent = null;
            return;
        }

        // A load or a trip to the menu clears world sounds even if this same
        // landscape is reused. Start only once the player is back in it.
        if (!_world.IsVisibleInTree() || IsQueuedForDeletion()
            || _bridge is not { IsPhotoWorldPresentationDeferred: false } || !HasCurrentCommonRoute()
            || MainMenuUi.AnyUndismissed(GetTree())
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController { SessionTransitionActive: false })
            return;
        if (DisplayServer.GetName() == "headless"
            || AudioSettingsService.LoadSound(BankCurrentPath) is not AudioStreamWav source)
        {
            _bankCurrentUnavailable = true;
            return;
        }

        // W02 owns the shared recording. Loop this copy at the prepared seam.
        var current = (AudioStreamWav)source.Duplicate();
        current.LoopBegin = 0;
        current.LoopEnd = Mathf.RoundToInt((float)(current.GetLength() * current.MixRate));
        current.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        AudioSettingsService.EnsureBuses();
        _bankCurrent = new WorldFoleyPlayer
        {
            Name = "BankCurrent", Stream = current, Bus = AudioSettingsService.AmbienceBus,
            // The shallows facing C00. Linear falloff leaves only the meadow
            // on both uphill paths, well before the first observation.
            Position = new Vector3(3f, RiverLevel, -16.5f), PanningStrength = .55f,
            AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled,
            VolumeDb = -7.5f, MaxDistance = 36f
        };
        _world.AddChild(_bankCurrent);
        UiFoley.StartWorldPlayer(_bankCurrent, freeOnFinish: false);
    }

    public override void _ExitTree()
    {
        ExitCommonGameplay();
        ExitCommonWorldGuard();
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

    private void ApplyProjection()
    {
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)) return;
        var route = bridge.CurrentFullGamePhotoWorldRouteProjection();
        var visible = route is not null
            && ReferenceEquals(route.SessionIdentity, bridge.PhotoWorldPresentationIdentity)
            && route.ActiveSceneId == CommonSceneId;
        _world.Visible = visible;
        foreach (var (body, layer) in _worldCollisionLayers)
        {
            if (!GodotObject.IsInstanceValid(body)) continue;
            if (body is InteractionTarget target) target.SetPresentationEnabled(visible);
            else body.CollisionLayer = visible ? layer : 0u;
        }
        ApplyCommonGameplayProjection(route, visible);
        ApplyCommonWorldGuardProjection(route, visible);
    }

    private void CollectWorldCollisionLayers(Node node)
    {
        if (node is CollisionObject3D body) _worldCollisionLayers.Add(body, body.CollisionLayer);
        foreach (var child in node.GetChildren()) CollectWorldCollisionLayers(child);
    }
}
