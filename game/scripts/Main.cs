using Godot;
using System.Text.Json;
using Urman.Core.Narrative;
using Urman.Core.Persistence;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Main : Node3D
{
    private const string W01ScenePath = "res://scenes/photoworlds/W01/W01.tscn";
    private const string W02ScenePath = "res://scenes/photoworlds/W02/W02.tscn";
    private const string W03ScenePath = "res://scenes/photoworlds/W03/W03.tscn";
    private const string W04ScenePath = "res://scenes/photoworlds/W04/W04.tscn";
    private const string W05ScenePath = "res://scenes/photoworlds/W05/W05.tscn";
    // The shared C00–C08 panorama reaches roughly 290 m at its far edge.
    private const float W04SharedPanoramaCameraFar = 320f;
    internal const string PrologueSceneId = "urman.fullgame:scene/pw-prologue";
    internal const string NivaArrivalSceneId = "urman.fullgame:scene/pw-niva-arrival";
    private const string HomeSceneId = "urman.fullgame:scene/pw-home";
    private const string ForestSceneId = "urman.fullgame:scene/pw-forest";
    private const string RiverSceneId = "urman.fullgame:scene/pw-river";
    private const string HousePhotoSceneId = "urman.fullgame:scene/pw-house";
    private const string CommonPhotoSceneId = "urman.fullgame:scene/pw-common";
    private const string CellarPhotoSceneId = "urman.fullgame:scene/pw-cellar";
    private const string BankApproachSceneId = "urman.fullgame:scene/pw-bank-approach";
    private const string PhotoEpilogueSceneId = "urman.fullgame:scene/pw-epilogue";

    private static readonly IReadOnlyDictionary<string, string> ZoneScenes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["village_day"] = "res://scenes/zones/style_benchmark_day_street.tscn",
        ["house_old_pc"] = "res://scenes/zones/style_benchmark_house_pc.tscn",
        ["fap_clinic"] = "res://scenes/zones/chapter1_fap_clinic.tscn",
        ["zirat_road"] = "res://scenes/zones/chapter1_zirat_road.tscn",
        ["kara_urman_night"] = "res://scenes/zones/style_benchmark_kara_urman_night.tscn",
        ["fullgame_act2_house"] = "res://scenes/zones/fullgame/act2_house.tscn",
        ["fullgame_act2_river"] = "res://scenes/zones/fullgame/act2_river.tscn",
        ["fullgame_act2_mosque"] = "res://scenes/zones/fullgame/act2_mosque.tscn",
        ["fullgame_act2_council"] = "res://scenes/zones/fullgame/act2_council.tscn",
        ["fullgame_act3_archive"] = "res://scenes/zones/fullgame/act3_archive.tscn",
        ["fullgame_act3_soviet"] = "res://scenes/zones/fullgame/act3_soviet.tscn",
        ["fullgame_act3_water"] = "res://scenes/zones/fullgame/act3_water.tscn",
        ["fullgame_act4_tukay"] = "res://scenes/zones/fullgame/act4_tukay.tscn",
        ["fullgame_act4_1552"] = "res://scenes/zones/fullgame/act4_1552.tscn",
        ["fullgame_act4_pact"] = "res://scenes/zones/fullgame/act4_pact.tscn",
        ["fullgame_act5_boundary"] = "res://scenes/zones/fullgame/act5_boundary.tscn",
        ["fullgame_act5_epilogue"] = "res://scenes/zones/fullgame/act5_epilogue.tscn"
    };

    private Node3D _zoneHost = null!;
    private ColorRect? _zoneTransition;
    private Tween? _zoneTransitionTween;
    private bool _hasLoadedInitialZone;
    private Act1ConnectedWorld? _connectedWorld;
    private bool _zoneSwitchBusy;
    private RuntimeBridge? _fullGameRouteBridge;
    private object? _villageTemplateSession;
    private AuthoredWorldDirector.VisualTemplates? _villageTemplates;
    private W01Controller? _mountedW01;
    private Node3D? _mountedW02;
    private Node3D? _mountedW03;
    private Node3D? _mountedW04;
    private Node3D? _mountedW05;
    private Node3D? _w04CameraFarProfileWorld;
    private Camera3D? _w04CameraFarProfileCamera;
    private float? _w04CameraFarBeforeProfile;
    private object? _lastFullGameRouteSession;
    private string? _lastFullGameRouteScene;
    private bool _routingFullGameScene;
    private bool _preserveLoadedPhotoWorldTransform;
    private object? _loadedPhotoWorldTransformSession;

    public string ActiveZoneScenePath { get; private set; } = string.Empty;

    /// <summary>
    /// Read-only presentation diagnostic for the last compact-zone placement.
    /// It lets smoke tests prove the destination-facing contract without
    /// treating a player's subsequent mouse/gamepad look as a failure.
    /// </summary>
    public float LastSpawnYawDegrees { get; private set; }

    public Act1ConnectedWorld? ConnectedWorld => _connectedWorld;

    // Photo visits retire the entire village. The same campaign can reuse its
    // extracted catalog components without retaining a live world or full kits.
    internal AuthoredWorldDirector.VisualTemplates? VillageVisualTemplates()
    {
        if (GetParent() is not Act1DemoRoot { StudioPreviewMode: false }
            || _fullGameRouteBridge?.ProjectionSessionIdentity is not { } session) return null;
        if (!ReferenceEquals(session, _villageTemplateSession))
        {
            ReleaseVillageTemplates();
            _villageTemplateSession = session;
        }
        return _villageTemplates ??= new();
    }

    private void ReleaseVillageTemplates()
    {
        _villageTemplates?.Clear();
        _villageTemplates = null;
        _villageTemplateSession = null;
    }

    internal bool CanPreparePhotoVisit(FirstPersonController player, string worldId, string zoneId, string spawnId)
    {
        if (_fullGameRouteBridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || !bridge.TryGetPhotoVisitEntryOrigin(worldId,
                out var originZone, out var originAnchor, out var fixedSafeNode)) return false;
        var safeNode = fixedSafeNode ?? spawnId;
        return zoneId == originZone && bridge.CurrentZoneId == originZone && bridge.ActiveSceneId == HomeSceneId
            && _connectedWorld is { } world && world.ActiveZoneId == originZone
            && Act1WorldLayout.TryGetPlacement(originZone, out var placement) && placement.SpawnPoints.ContainsKey(safeNode)
            && world.TryGetWorldSpawn(originZone, safeNode, out _)
            && TryGetPhotoVisitOriginAnchor(originZone, originAnchor, out var anchor)
            && TryGetPhotoReturnStance(player, originAnchor, anchor, out _);
    }

    internal bool TryGetPhotoVisitOriginAnchor(string zoneId, string anchorId, out Node3D anchor)
    {
        anchor = null!;
        if (_connectedWorld is not { } world || world.ActiveZoneId != zoneId) return false;
        var candidate = (zoneId, anchorId) switch
        {
            ("house_old_pc", "PW_HOME_TABLE") => world.GetZoneInstance(zoneId)
                ?.GetNodeOrNull<Node3D>("PhotoWorldForestEntryTarget"),
            ("village_day", "PW_FOREST_ENTRY") => world.TryGetForestPhotoEntryAnchor(out var forestAnchor)
                ? forestAnchor : null,
            ("village_day", "PW_RIVER_ENTRY") => world
                .GetNodeOrNull<Node3D>("Act1CoreWorldGreybox/PhotoBankApproach/BankEntry"),
            ("village_day", "PW_COMMON_ENTRY") => world
                .GetNodeOrNull<Node3D>("Act1CoreWorldGreybox/PhotoBankApproach/BankReturnWitness"),
            ("village_day", "PW_HOME_PHOTO_ENTRY") => world.TryGetHousePhotoEntryAnchor(out var houseAnchor)
                ? houseAnchor : null,
            ("village_day", "PW_CELLAR_ENTRY") => world.TryGetCellarPhotoEntryAnchor(out var cellarAnchor)
                ? cellarAnchor : null,
            _ => null
        };
        if (candidate is null || !GodotObject.IsInstanceValid(candidate)
            || !candidate.IsInsideTree() || candidate.IsQueuedForDeletion())
            return false;
        anchor = candidate;
        return true;
    }

    private static bool TryGetPhotoReturnOrigin(string worldId, JsonElement ticket,
        out string zoneId, out string anchorId, out string safeNodeId)
    {
        zoneId = ticket.GetProperty("originWorldId").GetString()!;
        anchorId = ticket.GetProperty("originAnchorId").GetString()!;
        safeNodeId = ticket.GetProperty("originSafeNode").GetString()!;
        return (zoneId == "house_old_pc" && anchorId == "PW_HOME_TABLE")
            || (worldId == "W01" && zoneId == "village_day" && anchorId == "PW_FOREST_ENTRY"
                && safeNodeId == "pw-forest-approach")
            || (worldId == "W03" && zoneId == "village_day" && anchorId == "PW_HOME_PHOTO_ENTRY"
                && safeNodeId == "from_house")
            || (worldId == "W05" && zoneId == "village_day" && anchorId == "PW_CELLAR_ENTRY"
                && safeNodeId == "from_house")
            || (zoneId == "village_day" && safeNodeId == "pw-bank-approach"
                && ((worldId == "W02" && anchorId == "PW_RIVER_ENTRY")
                    || (worldId == "W04" && anchorId == "PW_COMMON_ENTRY")));
    }

    private static bool PhotoVisitPoseHasSupport(FirstPersonController player, Vector3 position, bool allowCrouched = false)
    {
        if (allowCrouched ? !player.CanCrouchAt(position) : !player.CanStandAt(position)) return false;
        var from = player.GlobalTransform;
        from.Origin = position + Vector3.Up * .03f;
        using var contact = new KinematicCollision3D();
        return player.TestMove(from, Vector3.Down * .20f, contact, .001f, true, 4)
            && contact.GetCollisionCount() > 0 && contact.GetNormal().Dot(Vector3.Up) >= .7f;
    }

    internal async Task<bool> CompletePhotoVisitProjectionAsync(
        object session, string worldId, JsonElement? originTicket = null, bool completedBankReturn = false,
        bool allowCrouchedPhotoPose = false)
    {
        if (worldId is not ("W01" or "W02" or "W03" or "W04" or "W05")) return false;
        var bridge = _fullGameRouteBridge;
        bool Current() => GodotObject.IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion()
            && bridge is not null && GodotObject.IsInstanceValid(bridge)
            && ReferenceEquals(session, bridge.SessionIdentity) && !bridge.IsPhotoBookProjectionDeferred;
        if (!Current()) return false;
        if (originTicket is { } returnTicket)
        {
            if (bridge!.ActiveSceneId != HomeSceneId
                || !TryGetPhotoReturnOrigin(worldId, returnTicket, out var originZone, out _, out var originSpawn)
                || !Act1WorldLayout.TryGetPlacement(originZone, out var originPlacement)
                || !originPlacement.SpawnPoints.ContainsKey(originSpawn)) return false;
            // Aborted preparations no longer have an active visit. The passed
            // ticket still owns their exact outside destination before a frame
            // can project the generic logical home route.
            if (!IsMountedZone(originZone) || bridge.CurrentZoneId != originZone
                || bridge.CurrentSpawnPointId != originSpawn)
                SwitchZone(originZone, originSpawn);
        }
        else ReconcileFullGameScenePresentation();
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        if (!Current()) return false;
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        if (!Current()) return false;
        if (originTicket is not null)
        {
            await bridge!.ProjectPhysicalWorldAsync();
            if (!Current()) return false;
        }
        if (GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player) return false;
        if (completedBankReturn)
        {
            if (worldId != "W04" || bridge!.ActiveSceneId != BankApproachSceneId
                || _connectedWorld is not { ActiveZoneId: "village_day" } bankWorld
                || bridge.CurrentZoneId != "village_day" || bridge.CurrentSpawnPointId != "pw-bank-approach"
                || !IsMountedZone("village_day") || ActiveZoneScenePath != ZoneScenes["village_day"]
                || !PhotoVisitPoseHasSupport(player, player.GlobalPosition)) return false;

            // Only the first live C08 exit faces Alsu. Keep the shared pile-inspection
            // spawn and restored views intact, and leave the downward glance to the player.
            if (player.SessionTransitionActive && bankWorld.GetNodeOrNull<Marker3D>(
                    "Act1CoreWorldGreybox/PhotoBankApproach/AlsuMeeting") is { } meeting)
            {
                var subject = meeting.GlobalPosition;
                if (meeting.GetNodeOrNull<Marker3D>("../LeafWitness") is { } leaf)
                    subject = subject.Lerp(leaf.GlobalPosition, .57f);
                var direction = subject - player.GlobalPosition;
                LastSpawnYawDegrees = Mathf.RadToDeg(Mathf.Atan2(-direction.X, -direction.Z));
                player.RotationDegrees = player.RotationDegrees with { Y = LastSpawnYawDegrees };
            }
            return true;
        }
        if (originTicket is not { } ticket)
        {
            var targetMounted = worldId switch
            {
                "W01" => bridge!.ActiveSceneId == ForestSceneId && IsMountedW01() && ActiveZoneScenePath == W01ScenePath,
                "W02" => bridge!.ActiveSceneId == RiverSceneId && IsMountedW02() && ActiveZoneScenePath == W02ScenePath,
                "W03" => bridge!.ActiveSceneId == HousePhotoSceneId && IsMountedW03() && ActiveZoneScenePath == W03ScenePath,
                "W04" => bridge!.ActiveSceneId == CommonPhotoSceneId && IsMountedW04() && ActiveZoneScenePath == W04ScenePath,
                "W05" => bridge!.ActiveSceneId == CellarPhotoSceneId && IsMountedW05() && ActiveZoneScenePath == W05ScenePath,
                _ => false
            };
            return targetMounted && PhotoVisitPoseHasSupport(player, player.GlobalPosition, allowCrouchedPhotoPose);
        }

        if (!TryGetPhotoReturnOrigin(worldId, ticket, out var zone, out var anchorId, out var safeNode)) return false;
        if (bridge!.ActiveSceneId != HomeSceneId || _connectedWorld is not { } world
            || world.ActiveZoneId != zone || !Act1WorldLayout.TryGetPlacement(zone, out var placement)
            || !placement.SpawnPoints.ContainsKey(safeNode) || !world.TryGetWorldSpawn(zone, safeNode, out var fallback)) return false;
        var position = ticket.GetProperty("position");
        var original = new Vector3(position.GetProperty("x").GetSingle(), position.GetProperty("y").GetSingle(), position.GetProperty("z").GetSingle());
        var originalSafe = TryGetPhotoVisitOriginAnchor(zone, anchorId, out var anchor)
            && anchor.GlobalPosition.DistanceSquaredTo(original) <= 36f
            && PhotoVisitPoseHasSupport(player, original);
        if (!originalSafe && !PhotoVisitPoseHasSupport(player, fallback.Position)) return false;
        var chosen = originalSafe ? original : fallback.Position;
        player.ApplyPortableTransform(new PlayerTransform(new(chosen.X, chosen.Y, chosen.Z),
            new(ticket.GetProperty("pitch").GetDouble(), originalSafe ? ticket.GetProperty("rotationY").GetSingle() : fallback.YawDegrees, 0)));
        if (!originalSafe) player.NotifyTraversal("Вернулся к безопасному месту рядом.");
        if (AtmosphereProfiles.AppliedProfileId != ticket.GetProperty("originProfileId").GetString()) return false;
        if (GetTree().GetFirstNodeInGroup("ambient_audio") is not AmbientAudioDirector audio) return false;
        var snapshot = ticket.GetProperty("originAudioSnapshot");
        return audio.TryRestorePhotoAmbience(
            snapshot.GetProperty("zoneId").GetString()!,
            snapshot.GetProperty("spawnPointId").GetString(),
            snapshot.GetProperty("physicalSheltered").GetBoolean(),
            snapshot.GetProperty("stemId").GetString()!);
    }

    [Export]
    public string InitialZoneId { get; set; } = "village_day";

    [Export]
    public string InitialSpawnPointId { get; set; } = "arrival";

    /// <summary>
    /// Presentation-only transition used by the Act 1 demo. Full-game scenes
    /// keep the default false value until their own transition contract exists.
    /// </summary>
    [Export]
    public bool EnableZoneTransitionFade { get; set; }

    /// <summary>
    /// Opt-in presentation mode for connected Act I zones. The full-game
    /// entrypoint enables it only for arrival and home routes that reuse them.
    /// </summary>
    [Export]
    public bool EnableAct1ConnectedWorld { get; set; }

    /// <summary>Routes committed PhotoWorlds scenes to their existing physical presentation.</summary>
    [Export]
    public bool EnableFullGamePhotoWorldRouting { get; set; }

    // Only the title-menu host opts in before AddChild. Standalone scenes and
    // capture/smoke callers still bootstrap and validate their real world.
    internal bool DeferInitialPhotoWorldForMenu { get; set; }
    internal bool DeferInitialVillageForMenu { get; set; }

    public override void _Ready()
    {
        ConfigureInteractiveFrameCapture();
        AddToGroup("zone_manager");
        _zoneHost = GetNode<Node3D>("ZoneHost");
        if (EnableZoneTransitionFade)
        {
            BuildZoneTransitionOverlay();
        }

        if (EnableFullGamePhotoWorldRouting)
        {
            AttachFullGameRouteBridge();
            if (_fullGameRouteBridge is { IsPhotoWorldsCampaign: true } bridge)
            {
                if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
                    player.SetSessionTransition(true);
                if (!DeferInitialPhotoWorldForMenu || !bridge.TryPrepareInitialPhotoWorldMenu(this))
                    bridge.BeginPhotoWorldBootstrap(this);
            }
            else
                ReconcileFullGameScenePresentation();
        }
        else
        {
            // New Game and Continue both mount the requested zone via SwitchZone.
            if (DeferInitialVillageForMenu && EnableAct1ConnectedWorld
                && GetNodeOrNull<RuntimeBridge>("RuntimeBridge") is { } demo
                && demo.TryPrepareInitialVillageMenu(this)) return;
            if (EnableAct1ConnectedWorld)
                EnsureConnectedWorld();
            SwitchZone(InitialZoneId, InitialSpawnPointId);
        }
        GD.Print(_fullGameRouteBridge is { InitialMenuAwaitingWorld: true }
            ? "УРМАН title menu prepared; physical world awaits the player's selection."
            : EnableFullGamePhotoWorldRouting && _fullGameRouteBridge is { IsPhotoWorldsCampaign: true }
                ? "УРМАН PhotoWorld bootstrap started; waiting for physical presentation."
                : "УРМАН Godot vertical slice ready: Painterly Low-Poly / first person");
    }

    public override void _ExitTree()
    {
        ReleaseVillageTemplates();
        _street = null;
        _streetRequest = null;
        _streetResources.Clear();
        CancelStagedArrival();
        RestoreW04CameraFar();
        InvalidatePhotoScenePreload();
        if (_fullGameRouteBridge is { } bridge && GodotObject.IsInstanceValid(bridge))
            bridge.RuntimeStateChanged -= OnFullGameRuntimeStateChanged;
        _fullGameRouteBridge = null;
        _mountedW01 = null;
        _mountedW02 = null;
        _mountedW03 = null;
        _mountedW04 = null;
        _mountedW05 = null;
    }

    internal static bool IsKnownZone(string zoneId) => ZoneScenes.ContainsKey(zoneId);

    /// <summary>
    /// Ordinary compact-zone travel captures the departing physical companion
    /// through the existing runtime before disposing her presentation. Load,
    /// new game and explicit review fixtures already own their snapshot and
    /// continue to use the synchronous projection below.
    /// </summary>
    public async Task<bool> SwitchZoneAsync(string zoneId, string spawnPointId)
    {
        if (_zoneSwitchBusy || !ZoneScenes.ContainsKey(zoneId)) return false;
        var bridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
        var session = bridge?.SessionIdentity;
        if (bridge is null || session is null) return false;
        _zoneSwitchBusy = true;
        var player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        LoadingScreenUi? loading = null;
        try
        {
            player?.SetSessionTransition(true);
            // Both sides of the house door are already mounted. A loading
            // card here lasted just one frame, between the porch and the hall.
            var homeDoor = _street is null && _connectedWorld is { } mounted
                && (mounted.ActiveZoneId, zoneId) is ("village_day", "house_old_pc") or ("house_old_pc", "village_day");
            if (!homeDoor && DisplayServer.GetName() != "headless")
            {
                loading = LoadingScreenUi.Show(this, "Смена локации", "Готовим новое место в деревне");
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            var retiringWorld = _connectedWorld is { } currentWorld && !Act1WorldLayout.ContainsZone(zoneId)
                ? currentWorld
                : null;
            if (retiringWorld?.VehicleFleet is { } fleet
                && !await fleet.FlushForSaveAsync()) return false;
            if (retiringWorld is not null
                && (!ReferenceEquals(retiringWorld, _connectedWorld)
                    || !ReferenceEquals(session, bridge.SessionIdentity))) return false;
            if (retiringWorld is not null && !await retiringWorld.FlushFacilitiesForSaveAsync()) return false;
            if ((_connectedWorld is null || retiringWorld is not null)
                && AlsuStreetWalkPresentation.SessionOwner(GetTree()) is { } companion
                && !await companion.FlushForSaveAsync()) return false;
            if (!IsInsideTree() || IsQueuedForDeletion() || !ReferenceEquals(session, bridge.SessionIdentity))
                return false;
            // Only the live walk through the front door owns this first look.
            // A load or a return from a print projects its own camera pose.
            var faceGulsina = zoneId == "house_old_pc" && spawnPointId == "entry"
                && bridge.CurrentZoneId == "village_day" && !bridge.IsPhotoWorldSaveRestoreInProgress
                && bridge.IsInteractionAvailable("urman.fullgame:interaction/pw-arrival-tea-talk");
            var fromStreet = _street is not null;
            if (fromStreet && !await PrepareConnectedWorldAsync(zoneId,
                    () => IsInstanceValid(bridge) && ReferenceEquals(bridge.SessionIdentity, session))) return false;
            SwitchZoneCore(zoneId, spawnPointId, faceGulsina);
            if (fromStreet) await bridge.ProjectPhysicalWorldAsync();
            return bridge.CurrentZoneId == zoneId && bridge.CurrentSpawnPointId == spawnPointId;
        }
        finally
        {
            if (loading is { } screen && GodotObject.IsInstanceValid(screen)) screen.Hide();
            if (player is { } controller && GodotObject.IsInstanceValid(controller))
                controller.SetSessionTransition(bridge.NeedsPhysicalRecovery);
            _zoneSwitchBusy = false;
        }
    }

    public void SwitchZone(string zoneId, string spawnPointId) =>
        SwitchZoneCore(zoneId, spawnPointId, faceGulsina: false);

    private void SwitchZoneCore(string zoneId, string spawnPointId, bool faceGulsina)
    {
        if (!ZoneScenes.TryGetValue(zoneId, out var scenePath))
        {
            GD.PushError($"Unknown zone {zoneId}.");
            return;
        }

        if (EnableFullGamePhotoWorldRouting
            && GetTree().GetFirstNodeInGroup("runtime_bridge") is RuntimeBridge deferredBridge
            && deferredBridge.IsW01PresentationDeferred)
        {
            if (deferredBridge.IsPhotoWorldSaveRestoreInProgress)
            {
                _preserveLoadedPhotoWorldTransform = true;
                _loadedPhotoWorldTransformSession = deferredBridge.ProjectionSessionIdentity;
            }
            return;
        }

        if (EnableAct1ConnectedWorld && Act1WorldLayout.ContainsZone(zoneId))
            EnsureConnectedWorld();
        else
            RetireConnectedWorld();

        if (_connectedWorld is not null)
        {
            if (!_connectedWorld.TryGetWorldSpawn(zoneId, spawnPointId, out var connectedSpawn))
            {
                GD.PushError($"Connected Act I world has no mapped spawn '{zoneId}@{spawnPointId}'; transition aborted.");
                return;
            }

            _connectedWorld.SetActiveLogicalZone(zoneId);
            ActiveZoneScenePath = scenePath;
            if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController connectedPlayer)
            {
                var yaw = connectedSpawn.YawDegrees;
                if (faceGulsina && _connectedWorld.GetZoneInstance(zoneId) is { } room)
                {
                    var direction = room.ToGlobal(StyleBenchmarkInteriorFactory.GulsinaAnchor) - connectedSpawn.Position;
                    yaw = Mathf.RadToDeg(Mathf.Atan2(-direction.X, -direction.Z));
                }
                connectedPlayer.ApplyZoneSpawn(connectedSpawn.Position, yaw);
                LastSpawnYawDegrees = yaw;
            }

            if (GetTree().GetFirstNodeInGroup("runtime_bridge") is RuntimeBridge connectedBridge)
                connectedBridge.SetWorldLocation(zoneId, spawnPointId);

            if (GetTree().GetFirstNodeInGroup("ambient_audio") is AmbientAudioDirector connectedAmbience)
            {
                if (_connectedWorld.PhysicalShelterForCurrentView is { } sheltered)
                    connectedAmbience.SetZone(zoneId, spawnPointId, sheltered);
                else
                    connectedAmbience.SetZone(zoneId, spawnPointId);
            }

            if (_hasLoadedInitialZone)
            {
                PlayZoneTransition();
            }

            _hasLoadedInitialZone = true;
            ManagedHeap.Quiesce();
            GD.Print($"zone-loaded: {zoneId}@{spawnPointId} connected-world={_connectedWorld.PersistentInstanceIdentity}");
            return;
        }

        var packed = ResourceLoader.Load<PackedScene>(scenePath);
        if (packed is null)
        {
            GD.PushError($"Zone scene is missing: {scenePath}.");
            return;
        }

        // QueueFree retires the old zone at the end of the frame. Its companion
        // must stop participating in contact tests before the new one projects.
        AlsuStreetWalkPresentation.SessionOwner(GetTree())?.DisableContactForZoneDisposal();
        if (EnableFullGamePhotoWorldRouting
            && GetTree().GetFirstNodeInGroup("runtime_bridge") is RuntimeBridge restoringBridge
            && restoringBridge.IsPhotoWorldSaveRestoreInProgress)
        {
            _preserveLoadedPhotoWorldTransform = true;
            _loadedPhotoWorldTransformSession = restoringBridge.ProjectionSessionIdentity;
        }
        _mountedW01 = null;
        _mountedW02 = null;
        _mountedW03 = null;
        _mountedW04 = null;
        _mountedW05 = null;
        foreach (var child in _zoneHost.GetChildren())
            RetireWorldPresentation(child);

        var zone = packed.Instantiate<Node3D>();
        if (zone is FullGameZone fullGameZone)
        {
            fullGameZone.ZoneId = zoneId;
        }

        _zoneHost.AddChild(zone);
        RinatPresencePresentation.AttachCompact(zone, zoneId);
        ActiveZoneScenePath = scenePath;
        if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
        {
            var spawn = SpawnTransform(zoneId, spawnPointId);
            player.ApplyZoneSpawn(spawn.Position, spawn.YawDegrees);
            LastSpawnYawDegrees = spawn.YawDegrees;
        }

        if (GetTree().GetFirstNodeInGroup("runtime_bridge") is RuntimeBridge bridge)
        {
            bridge.SetWorldLocation(zoneId, spawnPointId);
        }

        if (GetTree().GetFirstNodeInGroup("ambient_audio") is AmbientAudioDirector ambience)
        {
            ambience.SetZone(zoneId, spawnPointId, physicalShelter: false);
        }

        if (_hasLoadedInitialZone)
        {
            PlayZoneTransition();
        }

        _hasLoadedInitialZone = true;
        ManagedHeap.Quiesce();
        GD.Print($"zone-loaded: {zoneId}@{spawnPointId}");
    }

    internal Act1ConnectedWorld? PrepareLegacyBabaiSaveWorld()
    {
        if (EnableAct1ConnectedWorld) EnsureConnectedWorld();
        return _connectedWorld;
    }

    private void EnsureConnectedWorld()
    {
        if (_connectedWorld is not null) return;
        RetireBeforeVillageBuild();
        _connectedWorld = new Act1ConnectedWorld
        {
            Name = Act1WorldLayout.ConnectedWorldRootName
        };
        _zoneHost.AddChild(_connectedWorld);
        _streetResources.Clear();
        // Godot reports exceptions from _Ready to the log instead of
        // propagating them through AddChild. Never use a partial spawn map.
        if (!_connectedWorld.IsBuilt)
        {
            RetireConnectedWorld();
            throw new InvalidOperationException("The connected village did not finish building.");
        }
    }

    private void RetireBeforeVillageBuild()
    {
        RetireStreet();
        if (_arrivalStageSession is not null) CancelStagedArrival();
        // The build has a default logical zone before it has a published
        // environment or a spawn. Even a return to the same bank needs both.
        ActiveZoneScenePath = string.Empty;

        AlsuStreetWalkPresentation.SessionOwner(GetTree())?.DisableContactForZoneDisposal();
        _mountedW01 = null;
        _mountedW02 = null;
        _mountedW03 = null;
        _mountedW04 = null;
        _mountedW05 = null;
        foreach (var child in _zoneHost.GetChildren())
            RetireWorldPresentation(child);
    }

    // RuntimeStateChanged may arrive during dispatch. Reserve presentation
    // until the committed return has a complete physical village to switch to.
    internal async Task<bool> PreparePhotoReturnAsync(Func<Task<bool>> dispatch, Func<bool> current,
        Action<Act1ConnectedWorld.VillageStage>? reportStage = null)
    {
        if (_routingFullGameScene || !IsInsideTree() || !current()) return false;
        _routingFullGameScene = true;
        try
        {
            if (!await dispatch() || !current() || !IsInstanceValid(this) || !IsInsideTree()) return false;
            if (_fullGameRouteBridge?.ActiveSceneId is not (HomeSceneId or BankApproachSceneId)) return false;
            return await PrepareConnectedWorldAsync("village_day", current, reportStage);
        }
        finally
        {
            _routingFullGameScene = false;
        }
    }

    internal async Task RebuildSeasonAsync(RuntimeBridge bridge, FirstPersonController player)
    {
        var pose = player.CapturePortableTransform();
        var zone = bridge.CurrentZoneId;
        var spawn = bridge.CurrentSpawnPointId;
        RetireConnectedWorld();
        // Wait until the old physics bodies and group members are gone.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SwitchZone(zone, spawn);
        player.ApplyPortableTransform(pose);
        await bridge.ProjectPhysicalWorldAsync();
    }

    private void RetireConnectedWorld()
    {
        if (_connectedWorld is not { } retiringWorld) return;
        var alsu = AlsuStreetWalkPresentation.SessionOwner(GetTree());
        // The owner can outlive this world for the deferred-free frame. Mark its
        // street support unavailable before disposing the actual collision world;
        // loaded exact poses remain pending until a real exterior is active again.
        alsu?.SetZonePresentation(retiringWorld.ActiveZoneId, exterior: false);
        alsu?.DisableContactForZoneDisposal();
        _connectedWorld = null;
        RetireWorldPresentation(retiringWorld);
    }

    private void RetireWorldPresentation(Node retiringRoot)
    {
        // Restore the exact player-camera range before the old W04 world leaves.
        // The mounted-world fields are cleared before some retirement loops, so
        // bind this profile to the actual instance rather than `_mountedW04`.
        if (ReferenceEquals(retiringRoot, _w04CameraFarProfileWorld))
            RestoreW04CameraFar();

        // Visibility does not unregister a WorldEnvironment. Release only the
        // retiring nodes' bindings now, before the replacement enters the same
        // World3D; QueueFree otherwise keeps the old environment until frame end.
        if (retiringRoot is WorldEnvironment rootEnvironment)
            rootEnvironment.Environment = null;
        foreach (var child in retiringRoot.FindChildren("*", nameof(WorldEnvironment), true, false))
            if (child is WorldEnvironment environment) environment.Environment = null;
        if (retiringRoot is Node3D oldWorld) oldWorld.Visible = false;
        retiringRoot.QueueFree();
    }

    private void AttachFullGameRouteBridge()
    {
        var bridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
        if (ReferenceEquals(_fullGameRouteBridge, bridge)) return;
        if (_fullGameRouteBridge is { } previous && GodotObject.IsInstanceValid(previous))
            previous.RuntimeStateChanged -= OnFullGameRuntimeStateChanged;
        _fullGameRouteBridge = bridge;
        if (_fullGameRouteBridge is { } current)
            current.RuntimeStateChanged += OnFullGameRuntimeStateChanged;
    }

    private void OnFullGameRuntimeStateChanged()
    {
        if (!EnableFullGamePhotoWorldRouting || !IsInsideTree()) return;
        AttachFullGameRouteBridge();
        if (_villageTemplates is not null && !ReferenceEquals(_villageTemplateSession, _fullGameRouteBridge?.ProjectionSessionIdentity))
            ReleaseVillageTemplates();
        ReconcileFullGameScenePresentation();
    }

    internal bool PhotoRouteAwaitingPlacement(object session, string? sceneId)
    {
        if (sceneId == NivaArrivalSceneId && TryGetStagedArrivalSaveTransform(session, out _)) return false;
        if (sceneId is not (NivaArrivalSceneId or BankApproachSceneId or PhotoEpilogueSceneId)) return false;
        if (!ReferenceEquals(_lastFullGameRouteSession, session) || _lastFullGameRouteScene != sceneId) return true;
        return sceneId switch
        {
            NivaArrivalSceneId => _fullGameRouteBridge is not { CurrentZoneId: "village_day", CurrentSpawnPointId: "arrival" }
                || !IsMountedZone("village_day"),
            BankApproachSceneId => _fullGameRouteBridge is not { CurrentZoneId: "village_day", CurrentSpawnPointId: "pw-bank-approach" }
                || !IsMountedZone("village_day"),
            _ => _fullGameRouteBridge is not { CurrentZoneId: "house_old_pc" } || !IsMountedZone("house_old_pc")
        };
    }

    internal bool MountLoadedNivaArrival()
    {
        SwitchZone("village_day", "arrival");
        return IsMountedZone("village_day");
    }

    private void ReconcileFullGameScenePresentation()
    {
        if (_routingFullGameScene || !EnableFullGamePhotoWorldRouting || !IsInsideTree()) return;
        AttachFullGameRouteBridge();
        if (_fullGameRouteBridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.CurrentFullGamePhotoWorldRouteProjection() is not { } projection
            || !ReferenceEquals(projection.SessionIdentity, bridge.SessionIdentity))
            return;

        _routingFullGameScene = true;
        try
        {
            if (ReserveStagedArrival(projection, bridge)) return;
            if (ConsumeNivaPassengerExit(projection, bridge)) return;
            if (TryMountPhotoScene(projection, bridge)) return;

            var targetZone = projection.ActiveSceneId == PhotoEpilogueSceneId
                ? "house_old_pc"
                : projection.ActiveSceneId is NivaArrivalSceneId or BankApproachSceneId
                ? "village_day"
                : bridge.CurrentZoneId == "house_old_pc" ? "house_old_pc" : "village_day";
            var targetSpawn = projection.ActiveSceneId == BankApproachSceneId
                ? "pw-bank-approach"
                : targetZone == "house_old_pc"
                ? (bridge.CurrentZoneId != targetZone || string.IsNullOrWhiteSpace(bridge.CurrentSpawnPointId)
                    ? "entry" : bridge.CurrentSpawnPointId)
                : projection.ActiveSceneId == HomeSceneId && bridge.CurrentZoneId == "village_day"
                    ? (string.IsNullOrWhiteSpace(bridge.CurrentSpawnPointId) ? "arrival" : bridge.CurrentSpawnPointId)
                    : "arrival";
            if (projection.ActiveSceneId == HomeSceneId)
            {
                var visit = bridge.SelectRuntimeState().GetProperty("photoworlds").GetProperty("visits").GetProperty("active");
                if (visit.ValueKind == JsonValueKind.Object && visit.GetProperty("status").GetString() == "returning"
                    && TryGetPhotoReturnOrigin(visit.GetProperty("worldId").GetString()!, visit.GetProperty("returnTicket"),
                        out var originZone, out _, out var originSpawn))
                {
                    targetZone = originZone;
                    targetSpawn = originSpawn;
                }
            }

            // Home and bank share the connected village. Rebuild it when
            // returning from a detached photo world or changing the requested
            // physical location.
            var needsZonePresentation = !IsMountedZone(targetZone)
                || bridge.CurrentZoneId != targetZone
                || bridge.CurrentSpawnPointId != targetSpawn;
            // Looking over the rail changes the story location in the same village.
            // A live inspection must not respawn the player facing away from the boards.
            if (needsZonePresentation && projection.ActiveSceneId == BankApproachSceneId
                && _lastFullGameRouteScene == HomeSceneId && ReferenceEquals(_lastFullGameRouteSession, projection.SessionIdentity)
                && bridge.CurrentZoneId == targetZone && IsMountedZone(targetZone)
                && _connectedWorld?.GetNodeOrNull<PhotoBankApproachPresence>(
                    "Act1CoreWorldGreybox/PhotoBankApproach/PhotoBankApproachPresence") is { } bank
                && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController viewer
                && viewer.IsOnFloor() && bank.AtPilesStance(viewer) && !bridge.PhotoWorldFactObserved("winter_piles_inspected"))
                bridge.SetWorldLocation(targetZone, targetSpawn);
            else if (needsZonePresentation)
                SwitchZone(targetZone, targetSpawn);

            if (!IsMountedZone(targetZone) || bridge.CurrentZoneId != targetZone
                || bridge.CurrentSpawnPointId != targetSpawn) return;
            // A loaded bank slot can already have the correct player spawn.
            // Its sole Alsu still needs staging if the save predates her bank pose.
            if (projection.ActiveSceneId == BankApproachSceneId)
                AlsuStreetWalkPresentation.SessionOwner(GetTree())?.StagePhotoBankMeeting();
            _hasLoadedInitialZone = true;

            _preserveLoadedPhotoWorldTransform = false;
            _loadedPhotoWorldTransformSession = null;
            _lastFullGameRouteSession = projection.SessionIdentity;
            _lastFullGameRouteScene = projection.ActiveSceneId;
        }
        finally
        {
            _routingFullGameScene = false;
        }
    }

    private void MountW01(RuntimeBridge.FullGamePhotoWorldRouteProjection projection, RuntimeBridge bridge)
    {
        var isForestEpisode = projection.ActiveSceneId == ForestSceneId;
        var entryAnchorId = isForestEpisode ? "F10" : "F00";
        var alreadyMounted = IsMountedW01();
        var routeSceneChanged = !string.Equals(_lastFullGameRouteScene, projection.ActiveSceneId, StringComparison.Ordinal);
        var sameSession = ReferenceEquals(_lastFullGameRouteSession, projection.SessionIdentity);

        if (alreadyMounted)
        {
            var mountedWorld = _mountedW01!;
            if (isForestEpisode) mountedWorld.PrepareForestEpisode();
            if ((routeSceneChanged || !sameSession)
                && !(_preserveLoadedPhotoWorldTransform
                    && ReferenceEquals(_loadedPhotoWorldTransformSession, projection.SessionIdentity)))
            {
                var resolved = ResolveEntryAnchor(mountedWorld, entryAnchorId, "F00");
                PlacePlayerAtW01Entry(mountedWorld, resolved);
            }
            _preserveLoadedPhotoWorldTransform = false;
            _loadedPhotoWorldTransformSession = null;
            SetW01Ambience();
            _hasLoadedInitialZone = true;
            _lastFullGameRouteSession = projection.SessionIdentity;
            _lastFullGameRouteScene = projection.ActiveSceneId;
            return;
        }

        var packed = TakePreparedPhotoScene(projection.ActiveSceneId) ?? ResourceLoader.Load<PackedScene>(W01ScenePath);
        if (packed is null)
        {
            GD.PushError($"Full-game W01 presentation is missing: {W01ScenePath}.");
            return;
        }

        var world = packed.Instantiate<W01Controller>();
        world.BuildForestEpisodeOnReady = isForestEpisode;
        var resolvedAnchorId = entryAnchorId;
        if (world.GetNodeOrNull<Node3D>($"Anchors/{entryAnchorId}") is null)
        {
            // Named fallback instead of an unnamed/zero spawn: the default
            // entry anchor is the verified safe node for this world.
            const string fallbackAnchorId = "F00";
            if (entryAnchorId != fallbackAnchorId
                && world.GetNodeOrNull<Node3D>($"Anchors/{fallbackAnchorId}") is not null)
            {
                GD.PushWarning($"Full-game W01 presentation has no authored Anchors/{entryAnchorId} entry point; "
                    + $"using named fallback Anchors/{fallbackAnchorId}.");
                resolvedAnchorId = fallbackAnchorId;
            }
            else
            {
                world.Free();
                GD.PushError($"Full-game W01 presentation has no authored Anchors/{entryAnchorId} entry point.");
                return;
            }
        }

        RetireConnectedWorld();
        AlsuStreetWalkPresentation.SessionOwner(GetTree())?.DisableContactForZoneDisposal();
        _mountedW02 = null;
        _mountedW03 = null;
        _mountedW04 = null;
        _mountedW05 = null;
        foreach (var child in _zoneHost.GetChildren())
            RetireWorldPresentation(child);
        _zoneHost.AddChild(world);
        _mountedW01 = world;
        ActiveZoneScenePath = W01ScenePath;

        var preserveLoadedTransform = _preserveLoadedPhotoWorldTransform
            && ReferenceEquals(_loadedPhotoWorldTransformSession, projection.SessionIdentity);
        var placeAtEntry = !preserveLoadedTransform
            && (_lastFullGameRouteSession is null
                || (sameSession && routeSceneChanged)
                || (!sameSession && bridge.CurrentZoneId == "village_day"
                    && bridge.CurrentSpawnPointId == "arrival"));
        _preserveLoadedPhotoWorldTransform = false;
        _loadedPhotoWorldTransformSession = null;
        if (placeAtEntry)
            PlacePlayerAtW01Entry(world, resolvedAnchorId);
        SetW01Ambience();

        _lastFullGameRouteSession = projection.SessionIdentity;
        _lastFullGameRouteScene = projection.ActiveSceneId;
        if (_hasLoadedInitialZone)
            PlayZoneTransition();
        _hasLoadedInitialZone = true;
        ManagedHeap.Quiesce();
        GD.Print($"fullgame-scene-loaded: {projection.ActiveSceneId} physical=W01 entry={resolvedAnchorId}");
    }

    private static string ResolveEntryAnchor(Node3D world, string entryAnchorId, string fallbackAnchorId)
    {
        if (world.GetNodeOrNull<Node3D>($"Anchors/{entryAnchorId}") is not null)
            return entryAnchorId;
        if (entryAnchorId != fallbackAnchorId
            && world.GetNodeOrNull<Node3D>($"Anchors/{fallbackAnchorId}") is not null)
        {
            GD.PushWarning($"Full-game presentation has no authored Anchors/{entryAnchorId} entry point; "
                + $"using named fallback Anchors/{fallbackAnchorId}.");
            return fallbackAnchorId;
        }
        return entryAnchorId;
    }

    private bool IsMountedZone(string zoneId)
    {
        if (!ZoneScenes.TryGetValue(zoneId, out var path) || ActiveZoneScenePath != path) return false;
        if (EnableAct1ConnectedWorld && Act1WorldLayout.ContainsZone(zoneId))
            return _connectedWorld?.ActiveZoneId == zoneId;
        return !IsMountedW01() && !IsMountedW02() && !IsMountedW03() && !IsMountedW04() && !IsMountedW05();
    }

    private void SetW01Ambience()
    {
        if (GetTree().GetFirstNodeInGroup("ambient_audio") is not AmbientAudioDirector ambience) return;
        ambience.SetZone("photoworld_forest", subKey: null, physicalShelter: false);
        if (GetTree().GetFirstNodeInGroup("photo_exposure") is LoadingScreenUi print)
            print.HoldForestWind(ambience);
    }

    private bool IsMountedW01() => _mountedW01 is { } world
        && GodotObject.IsInstanceValid(world) && !world.IsQueuedForDeletion()
        && ReferenceEquals(world.GetParent(), _zoneHost);

    private void MountW02(RuntimeBridge.FullGamePhotoWorldRouteProjection projection, RuntimeBridge bridge)
    {
        const string entryAnchorId = "R00";
        var alreadyMounted = IsMountedW02();
        var routeSceneChanged = !string.Equals(_lastFullGameRouteScene, projection.ActiveSceneId, StringComparison.Ordinal);
        var sameSession = ReferenceEquals(_lastFullGameRouteSession, projection.SessionIdentity);

        if (alreadyMounted)
        {
            if ((routeSceneChanged || !sameSession)
                && !(_preserveLoadedPhotoWorldTransform
                    && ReferenceEquals(_loadedPhotoWorldTransformSession, projection.SessionIdentity)))
            {
                var resolved = ResolveEntryAnchor(_mountedW02!, entryAnchorId, "R08");
                PlacePlayerAtW01Entry(_mountedW02!, resolved);
            }
            _preserveLoadedPhotoWorldTransform = false;
            _loadedPhotoWorldTransformSession = null;
            SetW02Ambience();
            _hasLoadedInitialZone = true;
            _lastFullGameRouteSession = projection.SessionIdentity;
            _lastFullGameRouteScene = projection.ActiveSceneId;
            return;
        }

        var packed = TakePreparedPhotoScene(projection.ActiveSceneId) ?? ResourceLoader.Load<PackedScene>(W02ScenePath);
        if (packed is null)
        {
            GD.PushError($"Full-game W02 presentation is missing: {W02ScenePath}.");
            return;
        }

        var world = packed.Instantiate<Node3D>();
        var resolvedPlacementEntryNodeId = entryAnchorId;
        if (world.GetNodeOrNull<Node3D>($"Anchors/{entryAnchorId}") is null)
        {
            const string fallbackAnchorId = "R08";
            if (world.GetNodeOrNull<Node3D>($"Anchors/{fallbackAnchorId}") is null)
            {
                world.Free();
                GD.PushError($"Full-game W02 presentation has no authored Anchors/{entryAnchorId} entry point or named fallback Anchors/{fallbackAnchorId}.");
                return;
            }

            GD.PushWarning($"Full-game W02 presentation has no authored Anchors/{entryAnchorId} entry point; "
                + $"using named fallback Anchors/{fallbackAnchorId}.");
            resolvedPlacementEntryNodeId = fallbackAnchorId;
        }

        RetireConnectedWorld();
        AlsuStreetWalkPresentation.SessionOwner(GetTree())?.DisableContactForZoneDisposal();
        _mountedW01 = null;
        _mountedW03 = null;
        _mountedW04 = null;
        _mountedW05 = null;
        foreach (var child in _zoneHost.GetChildren())
            RetireWorldPresentation(child);
        _zoneHost.AddChild(world);
        _mountedW02 = world;
        ActiveZoneScenePath = W02ScenePath;

        var preserveLoadedTransform = _preserveLoadedPhotoWorldTransform
            && ReferenceEquals(_loadedPhotoWorldTransformSession, projection.SessionIdentity);
        var placeAtEntry = !preserveLoadedTransform
            && (_lastFullGameRouteSession is null
                || (sameSession && routeSceneChanged)
                || (!sameSession && bridge.CurrentZoneId == "village_day"
                    && bridge.CurrentSpawnPointId == "arrival"));
        _preserveLoadedPhotoWorldTransform = false;
        _loadedPhotoWorldTransformSession = null;
        if (placeAtEntry)
            PlacePlayerAtW01Entry(world, resolvedPlacementEntryNodeId);
        SetW02Ambience();

        _lastFullGameRouteSession = projection.SessionIdentity;
        _lastFullGameRouteScene = projection.ActiveSceneId;
        if (_hasLoadedInitialZone)
            PlayZoneTransition();
        _hasLoadedInitialZone = true;
        GD.Print($"fullgame-scene-loaded: {projection.ActiveSceneId} physical=W02 entry={resolvedPlacementEntryNodeId}");
    }

    private bool IsMountedW02() => _mountedW02 is { } world
        && GodotObject.IsInstanceValid(world) && !world.IsQueuedForDeletion()
        && ReferenceEquals(world.GetParent(), _zoneHost);

    private void SetW02Ambience()
    {
        if (GetTree().GetFirstNodeInGroup("ambient_audio") is not AmbientAudioDirector ambience) return;
        // The summer print has its own current. Leave the later river scene on its original bed.
        ambience.SetZone("fullgame_act2_river", subKey: "W02", physicalShelter: false);
    }

    private void MountW03(RuntimeBridge.FullGamePhotoWorldRouteProjection projection, RuntimeBridge bridge)
    {
        const string entryAnchorId = "H00";
        const string fallbackAnchorId = "PW_HOME_PHOTO_ENTRY";
        var alreadyMounted = IsMountedW03();
        var routeSceneChanged = !string.Equals(_lastFullGameRouteScene, projection.ActiveSceneId, StringComparison.Ordinal);
        var sameSession = ReferenceEquals(_lastFullGameRouteSession, projection.SessionIdentity);

        if (alreadyMounted)
        {
            if ((routeSceneChanged || !sameSession)
                && !(_preserveLoadedPhotoWorldTransform
                    && ReferenceEquals(_loadedPhotoWorldTransformSession, projection.SessionIdentity)))
            {
                var resolved = ResolveEntryAnchor(_mountedW03!, entryAnchorId, fallbackAnchorId);
                PlacePlayerAtW01Entry(_mountedW03!, resolved);
            }
            _preserveLoadedPhotoWorldTransform = false;
            _loadedPhotoWorldTransformSession = null;
            SetW03Ambience();
            _hasLoadedInitialZone = true;
            _lastFullGameRouteSession = projection.SessionIdentity;
            _lastFullGameRouteScene = projection.ActiveSceneId;
            return;
        }

        var packed = TakePreparedPhotoScene(projection.ActiveSceneId) ?? ResourceLoader.Load<PackedScene>(W03ScenePath);
        if (packed is null)
        {
            GD.PushError($"Full-game W03 presentation is missing: {W03ScenePath}.");
            return;
        }

        var world = packed.Instantiate<Node3D>();
        var resolvedAnchorId = ResolveEntryAnchor(world, entryAnchorId, fallbackAnchorId);
        if (world.GetNodeOrNull<Node3D>($"Anchors/{resolvedAnchorId}") is null)
        {
            world.Free();
            GD.PushError($"Full-game W03 presentation has no authored Anchors/{entryAnchorId} entry point or named fallback Anchors/{fallbackAnchorId}.");
            return;
        }

        RetireConnectedWorld();
        AlsuStreetWalkPresentation.SessionOwner(GetTree())?.DisableContactForZoneDisposal();
        _mountedW01 = null;
        _mountedW02 = null;
        _mountedW04 = null;
        _mountedW05 = null;
        foreach (var child in _zoneHost.GetChildren())
            RetireWorldPresentation(child);
        _zoneHost.AddChild(world);
        _mountedW03 = world;
        ActiveZoneScenePath = W03ScenePath;

        var preserveLoadedTransform = _preserveLoadedPhotoWorldTransform
            && ReferenceEquals(_loadedPhotoWorldTransformSession, projection.SessionIdentity);
        var placeAtEntry = !preserveLoadedTransform
            && (_lastFullGameRouteSession is null
                || (sameSession && routeSceneChanged)
                || (!sameSession && bridge.CurrentZoneId == "village_day"
                    && bridge.CurrentSpawnPointId == "arrival"));
        _preserveLoadedPhotoWorldTransform = false;
        _loadedPhotoWorldTransformSession = null;
        if (placeAtEntry)
            PlacePlayerAtW01Entry(world, resolvedAnchorId);
        SetW03Ambience();

        _lastFullGameRouteSession = projection.SessionIdentity;
        _lastFullGameRouteScene = projection.ActiveSceneId;
        if (_hasLoadedInitialZone)
            PlayZoneTransition();
        _hasLoadedInitialZone = true;
        GD.Print($"fullgame-scene-loaded: {projection.ActiveSceneId} physical=W03 entry={resolvedAnchorId}");
    }

    internal bool IsMountedW03(Node3D? expectedWorld = null) => _mountedW03 is { } world
        && GodotObject.IsInstanceValid(world) && !world.IsQueuedForDeletion()
        && ReferenceEquals(world.GetParent(), _zoneHost)
        && (expectedWorld is null || ReferenceEquals(world, expectedWorld));

    private void SetW03Ambience()
    {
        if (GetTree().GetFirstNodeInGroup("ambient_audio") is not AmbientAudioDirector ambience) return;
        var sheltered = _mountedW03 is W03Controller house
            && house.PhysicalShelterForCurrentView == true;
        ambience.SetZone(W03Controller.CourtyardAmbienceZoneId, subKey: null, physicalShelter: sheltered);
    }

    private void MountW04(RuntimeBridge.FullGamePhotoWorldRouteProjection projection, RuntimeBridge bridge)
    {
        const string entryAnchorId = "C00";
        const string fallbackAnchorId = "PW_COMMON_ENTRY";
        var alreadyMounted = IsMountedW04();
        var routeSceneChanged = !string.Equals(_lastFullGameRouteScene, projection.ActiveSceneId, StringComparison.Ordinal);
        var sameSession = ReferenceEquals(_lastFullGameRouteSession, projection.SessionIdentity);

        if (alreadyMounted)
        {
            if ((routeSceneChanged || !sameSession)
                && !(_preserveLoadedPhotoWorldTransform
                    && ReferenceEquals(_loadedPhotoWorldTransformSession, projection.SessionIdentity)))
            {
                var resolved = ResolveEntryAnchor(_mountedW04!, entryAnchorId, fallbackAnchorId);
                PlacePlayerAtW01Entry(_mountedW04!, resolved);
            }
            _preserveLoadedPhotoWorldTransform = false;
            _loadedPhotoWorldTransformSession = null;
            SetW04Ambience();
            _hasLoadedInitialZone = true;
            _lastFullGameRouteSession = projection.SessionIdentity;
            _lastFullGameRouteScene = projection.ActiveSceneId;
            ApplyW04CameraFar(_mountedW04!);
            return;
        }

        var packed = TakePreparedPhotoScene(projection.ActiveSceneId) ?? ResourceLoader.Load<PackedScene>(W04ScenePath);
        if (packed is null)
        {
            GD.PushError($"Full-game W04 presentation is missing: {W04ScenePath}.");
            return;
        }

        var world = packed.Instantiate<Node3D>();
        var resolvedAnchorId = ResolveEntryAnchor(world, entryAnchorId, fallbackAnchorId);
        if (world.GetNodeOrNull<Node3D>($"Anchors/{resolvedAnchorId}") is null)
        {
            world.Free();
            GD.PushError($"Full-game W04 presentation has no authored Anchors/{entryAnchorId} entry point or named fallback Anchors/{fallbackAnchorId}.");
            return;
        }

        RetireConnectedWorld();
        AlsuStreetWalkPresentation.SessionOwner(GetTree())?.DisableContactForZoneDisposal();
        _mountedW01 = null;
        _mountedW02 = null;
        _mountedW03 = null;
        _mountedW05 = null;
        foreach (var child in _zoneHost.GetChildren())
            RetireWorldPresentation(child);
        _zoneHost.AddChild(world);
        _mountedW04 = world;
        ActiveZoneScenePath = W04ScenePath;

        var preserveLoadedTransform = _preserveLoadedPhotoWorldTransform
            && ReferenceEquals(_loadedPhotoWorldTransformSession, projection.SessionIdentity);
        var placeAtEntry = !preserveLoadedTransform
            && (_lastFullGameRouteSession is null
                || (sameSession && routeSceneChanged)
                || (!sameSession && bridge.CurrentZoneId == "village_day"
                    && bridge.CurrentSpawnPointId == "arrival"));
        _preserveLoadedPhotoWorldTransform = false;
        _loadedPhotoWorldTransformSession = null;
        if (placeAtEntry)
            PlacePlayerAtW01Entry(world, resolvedAnchorId);
        ApplyW04CameraFar(world);
        SetW04Ambience();

        _lastFullGameRouteSession = projection.SessionIdentity;
        _lastFullGameRouteScene = projection.ActiveSceneId;
        if (_hasLoadedInitialZone)
            PlayZoneTransition();
        _hasLoadedInitialZone = true;
        GD.Print($"fullgame-scene-loaded: {projection.ActiveSceneId} physical=W04 entry={resolvedAnchorId}");
    }

    private bool IsMountedW04() => _mountedW04 is { } world
        && GodotObject.IsInstanceValid(world) && !world.IsQueuedForDeletion()
        && ReferenceEquals(world.GetParent(), _zoneHost);

    private void ApplyW04CameraFar(Node3D world)
    {
        if (!GodotObject.IsInstanceValid(world) || world.IsQueuedForDeletion()) return;
        var camera = CurrentPlayerHeadCamera();
        if (camera is null) return;

        if (ReferenceEquals(_w04CameraFarProfileWorld, world)
            && ReferenceEquals(_w04CameraFarProfileCamera, camera)
            && _w04CameraFarBeforeProfile is { } originalFar)
        {
            // Same-world reconciliation must keep the original snapshot; reading
            // `camera.Far` here would mistake the temporary profile value for base.
            camera.Far = Math.Max(originalFar, W04SharedPanoramaCameraFar);
            return;
        }

        RestoreW04CameraFar();
        _w04CameraFarProfileWorld = world;
        _w04CameraFarProfileCamera = camera;
        _w04CameraFarBeforeProfile = camera.Far;
        camera.Far = Math.Max(camera.Far, W04SharedPanoramaCameraFar);
    }

    private Camera3D? CurrentPlayerHeadCamera()
    {
        if (GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || !GodotObject.IsInstanceValid(player) || !player.IsInsideTree() || player.IsQueuedForDeletion()
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { } camera
            || !GodotObject.IsInstanceValid(camera) || !camera.IsInsideTree() || camera.IsQueuedForDeletion())
            return null;
        return camera;
    }

    private void RestoreW04CameraFar()
    {
        var camera = _w04CameraFarProfileCamera;
        var originalFar = _w04CameraFarBeforeProfile;
        _w04CameraFarProfileWorld = null;
        _w04CameraFarProfileCamera = null;
        _w04CameraFarBeforeProfile = null;
        if (camera is { } && GodotObject.IsInstanceValid(camera) && !camera.IsQueuedForDeletion()
            && originalFar is { } far)
            camera.Far = far;
    }

    private void SetW04Ambience()
    {
        if (GetTree().GetFirstNodeInGroup("ambient_audio") is not AmbientAudioDirector ambience) return;
        ambience.SetZone("photoworld_common", subKey: null, physicalShelter: false);
    }

    private void MountW05(RuntimeBridge.FullGamePhotoWorldRouteProjection projection, RuntimeBridge bridge)
    {
        const string entryAnchorId = "B00";
        const string fallbackAnchorId = "PW_CELLAR_ENTRY";
        var alreadyMounted = IsMountedW05();
        var routeSceneChanged = !string.Equals(_lastFullGameRouteScene, projection.ActiveSceneId, StringComparison.Ordinal);
        var sameSession = ReferenceEquals(_lastFullGameRouteSession, projection.SessionIdentity);

        if (alreadyMounted)
        {
            if ((routeSceneChanged || !sameSession)
                && !(_preserveLoadedPhotoWorldTransform
                    && ReferenceEquals(_loadedPhotoWorldTransformSession, projection.SessionIdentity)))
            {
                var resolved = ResolveEntryAnchor(_mountedW05!, entryAnchorId, fallbackAnchorId);
                PlacePlayerAtW01Entry(_mountedW05!, resolved);
            }
            _preserveLoadedPhotoWorldTransform = false;
            _loadedPhotoWorldTransformSession = null;
            SetW05Ambience();
            _hasLoadedInitialZone = true;
            _lastFullGameRouteSession = projection.SessionIdentity;
            _lastFullGameRouteScene = projection.ActiveSceneId;
            return;
        }

        var packed = TakePreparedPhotoScene(projection.ActiveSceneId) ?? ResourceLoader.Load<PackedScene>(W05ScenePath);
        if (packed is null)
        {
            GD.PushError($"Full-game W05 presentation is missing: {W05ScenePath}.");
            return;
        }

        var world = packed.Instantiate<Node3D>();
        var resolvedAnchorId = ResolveEntryAnchor(world, entryAnchorId, fallbackAnchorId);
        if (world.GetNodeOrNull<Node3D>($"Anchors/{resolvedAnchorId}") is null)
        {
            world.Free();
            GD.PushError($"Full-game W05 presentation has no authored Anchors/{entryAnchorId} entry point or named fallback Anchors/{fallbackAnchorId}.");
            return;
        }

        RetireConnectedWorld();
        AlsuStreetWalkPresentation.SessionOwner(GetTree())?.DisableContactForZoneDisposal();
        _mountedW01 = null;
        _mountedW02 = null;
        _mountedW03 = null;
        _mountedW04 = null;
        foreach (var child in _zoneHost.GetChildren())
            RetireWorldPresentation(child);
        _zoneHost.AddChild(world);
        _mountedW05 = world;
        ActiveZoneScenePath = W05ScenePath;

        var preserveLoadedTransform = _preserveLoadedPhotoWorldTransform
            && ReferenceEquals(_loadedPhotoWorldTransformSession, projection.SessionIdentity);
        var placeAtEntry = !preserveLoadedTransform
            && (_lastFullGameRouteSession is null
                || (sameSession && routeSceneChanged)
                || (!sameSession && bridge.CurrentZoneId == "village_day"
                    && bridge.CurrentSpawnPointId == "arrival"));
        _preserveLoadedPhotoWorldTransform = false;
        _loadedPhotoWorldTransformSession = null;
        if (placeAtEntry)
            PlacePlayerAtW01Entry(world, resolvedAnchorId);
        SetW05Ambience();

        _lastFullGameRouteSession = projection.SessionIdentity;
        _lastFullGameRouteScene = projection.ActiveSceneId;
        if (_hasLoadedInitialZone)
            PlayZoneTransition();
        _hasLoadedInitialZone = true;
        GD.Print($"fullgame-scene-loaded: {projection.ActiveSceneId} physical=W05 entry={resolvedAnchorId}");
    }

    private bool IsMountedW05() => _mountedW05 is { } world
        && GodotObject.IsInstanceValid(world) && !world.IsQueuedForDeletion()
        && ReferenceEquals(world.GetParent(), _zoneHost);

    private void SetW05Ambience()
    {
        if (GetTree().GetFirstNodeInGroup("ambient_audio") is not AmbientAudioDirector ambience) return;
        // W05 is an indoor cellar; reuse the existing warm sheltered house bed.
        ambience.SetZone("fullgame_act2_house", subKey: null, physicalShelter: true);
    }

    private void PlacePlayerAtW01Entry(Node3D world, string anchorId)
    {
        if (world.GetNodeOrNull<Node3D>($"Anchors/{anchorId}") is not { } anchor)
        {
            GD.PushError($"Full-game W01 presentation has no authored Anchors/{anchorId} entry point.");
            return;
        }
        if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
        {
            player.ApplyZoneSpawn(anchor.GlobalPosition, anchor.GlobalRotationDegrees.Y);
            LastSpawnYawDegrees = anchor.GlobalRotationDegrees.Y;
        }
    }

    private void BuildZoneTransitionOverlay()
    {
        var layer = new CanvasLayer
        {
            Name = "Act1ZoneTransition",
            Layer = 80
        };
        layer.AddToGroup("act1_demo_transition");
        AddChild(layer);
        _zoneTransition = new ColorRect
        {
            Name = "Fade",
            Color = new Color(0.008f, 0.012f, 0.011f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorRight = 1f,
            AnchorBottom = 1f,
            GrowHorizontal = Control.GrowDirection.Both,
            GrowVertical = Control.GrowDirection.Both
        };
        layer.AddChild(_zoneTransition);
    }

    private void PlayZoneTransition()
    {
        if (_zoneTransition is null || !GodotObject.IsInstanceValid(_zoneTransition))
        {
            return;
        }

        // UIUX-010: reduced motion replaces the animated transition with an
        // instant cut; the overlay clears immediately.
        if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController { ReducedMotion: true })
        {
            _zoneTransitionTween?.Kill();
            _zoneTransitionTween = null;
            _zoneTransition.Color = new Color(0.008f, 0.012f, 0.011f, 0f);
            return;
        }

        _zoneTransitionTween?.Kill();
        _zoneTransition.Color = new Color(0.008f, 0.012f, 0.011f, 0.68f);
        _zoneTransitionTween = CreateTween();
        _zoneTransitionTween.TweenProperty(
            _zoneTransition,
            "color",
            new Color(0.008f, 0.012f, 0.011f, 0.18f),
            0.12f).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        _zoneTransitionTween.TweenProperty(
            _zoneTransition,
            "color",
            new Color(0.008f, 0.012f, 0.011f, 0f),
            0.42f).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
    }

    private readonly record struct SpawnTransformData(Vector3 Position, float YawDegrees);

    private static SpawnTransformData SpawnTransform(string zoneId, string spawnPointId) => (zoneId, spawnPointId) switch
    {
        // Godot yaw 0 faces -Z. These Act 1 destinations deliberately face
        // the next route landmark rather than preserving the doorway-facing
        // direction from the previous compact zone.
        // The connected world's house door (x≈-26) lies beyond this compact
        // street's 42 m ground, so a player spawned there fell until recovered.
        // Leave the house from the street's own west porch step instead, facing
        // the street (+Z) through the gap between the step and the x=-8.8 fence.
        ("village_day", "from_house") => new(new Vector3(-9.15f, 0.05f, -0.3f), 180f),
        ("village_day", "from_forest") => new(new Vector3(1.8f, 0.05f, -12.5f), 180f),
        // Review spawn in front of the village mosque gate (debug zone jump).
        ("village_day", "mosque") => new(new Vector3(-40f, 0.05f, -34f), 265f),
        ("house_old_pc", _) => new(new Vector3(0, 0.05f, 3.8f), 0f),
        ("fap_clinic", _) => new(new Vector3(0, 0.05f, 4.8f), 0f),
        ("zirat_road", _) => new(new Vector3(0, 0.05f, 16.5f), 0f),
        ("kara_urman_night", _) => new(new Vector3(0, 0.05f, 12), 0f),
        ("fullgame_act2_house", _) => new(new Vector3(0, 0.05f, 8), 0f),
        ("fullgame_act2_river", _) => new(new Vector3(0, 0.05f, 8), 0f),
        ("fullgame_act2_mosque", _) => new(new Vector3(0, 0.05f, 8), 0f),
        ("fullgame_act2_council", _) => new(new Vector3(0, 0.05f, 8), 0f),
        ("fullgame_act3_archive", _) => new(new Vector3(0, 0.05f, 8), 0f),
        ("fullgame_act3_soviet", _) => new(new Vector3(0, 0.05f, 8), 0f),
        ("fullgame_act3_water", _) => new(new Vector3(0, 0.05f, 8), 0f),
        ("fullgame_act4_tukay", _) => new(new Vector3(0, 0.05f, 8), 0f),
        ("fullgame_act4_1552", _) => new(new Vector3(0, 0.05f, 8), 0f),
        ("fullgame_act4_pact", _) => new(new Vector3(0, 0.05f, 8), 0f),
        ("fullgame_act5_boundary", _) => new(new Vector3(0, 0.05f, 8), 0f),
        ("fullgame_act5_epilogue", _) => new(new Vector3(0, 0.05f, 8), 0f),
        _ => new(new Vector3(0, 0.05f, 9), 0f)
    };
}
